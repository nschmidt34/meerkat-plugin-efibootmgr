using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Plugins.EfiBootMgr.Settings;
using Meerkat.Plugins.EfiBootMgr.ViewModels;

namespace Meerkat.Plugins.EfiBootMgr.Tests;

internal sealed class FakeOverlay : IOverlayState, IOverlayCommands
{
    public bool IsVisible { get; private set; } = true;

    public bool IsPanelOpen { get; private set; }

    public string PanelHotkeyText => "Ctrl+Alt+M";

    public int SettingsOpened { get; private set; }

    public event EventHandler? Changed;

    public void Set(bool isVisible, bool isPanelOpen)
    {
        IsVisible = isVisible;
        IsPanelOpen = isPanelOpen;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void OpenSettings() => SettingsOpened++;

    public void OpenUrl(Uri url)
    {
    }
}

internal sealed class FakeStore : IWidgetSettingsStore, IWidgetSecretStore
{
    private readonly Dictionary<string, object> _settings = [];

    public event EventHandler? Reloaded
    {
        add { }
        remove { }
    }

    public T Load<T>(string widgetId)
        where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

    public void Save<T>(string widgetId, T settings)
        where T : class => _settings[widgetId] = settings;

    public string? Read(string key) => null;

    public void Write(string key, string secret)
    {
    }

    public void Delete(string key)
    {
    }
}

/// <summary>Answers as a machine would. Nothing is ever run: the commands are only written down.</summary>
internal sealed class FakeSsh : ISshClient
{
    /// <summary>What efibootmgr prints on a computer with two systems.</summary>
    public const string Listing =
        "BootCurrent: 0006\n"
        + "Timeout: 1 seconds\n"
        + "BootOrder: 0006,0003,0005\n"
        + "Boot0003* Windows Boot Manager\tHD(1,GPT,1b2c)/File(\\EFI\\MICROSOFT\\BOOT\\BOOTMGFW.EFI)\n"
        + "Boot0005  Hard Drive\tBBS(HD,,0x0)\n"
        + "Boot0006* ubuntu\tHD(1,GPT,1b2c)/File(\\EFI\\UBUNTU\\SHIMX64.EFI)\n";

    public List<string> Commands { get; } = [];

    public List<(SshTarget Target, HostKeyPolicy Policy)> Calls { get; } = [];

    public SshResult Listed { get; set; } = Answer(0, Listing);

    public SshResult Restarted { get; set; } = Answer(0);

    /// <summary>Set to keep calls waiting until the test lets them go.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public int Cancelled { get; private set; }

    public static SshResult Answer(int exitCode, string output = "", string error = "") => new(exitCode, output, error, TimeSpan.FromMilliseconds(20));

    public async Task<SshResult> RunAsync(SshTarget target, string command, HostKeyPolicy policy, CancellationToken cancellationToken)
    {
        Commands.Add(command);
        Calls.Add((target, policy));
        if (Gate is { } gate)
        {
            try
            {
                await gate.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled++;
                throw;
            }
        }

        return command.StartsWith("sudo ", StringComparison.Ordinal) ? Restarted : Listed;
    }

    public IAsyncEnumerable<SshOutputLine> StreamAsync(SshTarget target, string command, HostKeyPolicy policy, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task ForgetHostKeyAsync(SshTarget target, CancellationToken cancellationToken) => throw new NotSupportedException();

    public void OpenTerminal(SshTarget target) => throw new NotSupportedException();
}

/// <summary>The widget's parts as the application puts them together, on two machines of which one is chosen.</summary>
internal sealed class Setup
{
    public Setup(params string[] chosen)
    {
        Machines = new MachineRegistry(Store, Store);
        Machines.Save(new SshMachine { Id = "tower", Name = "tower", Address = "tower.example.internal", User = "meerkat" });
        Machines.Save(new SshMachine { Id = "db", Name = "db-01", Address = "db-01" });
        Store.Save("efi", new EfiWidgetSettings { MachineIds = [.. chosen] });
        Source = new EfiSettingsSource(Store, Machines);
        Manager = new EfiBootManager(Ssh, Machines);
        Switch = new EfiBootSwitch(Source, Manager, Machines) { IsEnabled = true };
        ViewModel = new EfiWidgetViewModel(Source, Switch, Overlay, Overlay);
    }

    public FakeStore Store { get; } = new();

    public FakeSsh Ssh { get; } = new();

    public FakeOverlay Overlay { get; } = new();

    public MachineRegistry Machines { get; }

    public EfiSettingsSource Source { get; }

    public EfiBootManager Manager { get; }

    public EfiBootSwitch Switch { get; }

    public EfiWidgetViewModel ViewModel { get; }
}
