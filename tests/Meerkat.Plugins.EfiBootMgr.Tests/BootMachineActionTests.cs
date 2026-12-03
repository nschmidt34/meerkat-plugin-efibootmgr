using Meerkat.Abstractions;
using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Plugins.EfiBootMgr.Settings;
using Meerkat.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Plugins.EfiBootMgr.Tests;

/// <summary>The widget as Meerkat meets it: created from the services of the shell, and what it offers for a machine.</summary>
public class BootMachineActionTests
{
    private static readonly WidgetMachine Tower = new("tower", "tower", true);

    private readonly FakeStore _store = new();
    private readonly FakeSsh _ssh = new();
    private readonly FakeOverlay _overlay = new();

    [Fact]
    public Task Widget_IsCreatedFromWhatMeerkatOffersAndKeepsItsId() => Headless.Run(() =>
    {
        var widget = Create("tower");

        // The settings of the widget are stored under these; they must not change.
        Assert.Equal(("efi", "EFIBootMgr"), (widget.Id, widget.Title));
    });

    [Fact]
    public Task Action_IsOfferedOnlyWhileTheWidgetRunsForAChosenMachineThatIsOnline() => Headless.Run(async () =>
    {
        var widget = Create("tower");
        Assert.Empty(widget.GetMachineActions(Tower));

        await widget.StartAsync(CancellationToken.None);

        var action = Assert.Single(widget.GetMachineActions(Tower));
        Assert.Equal(
            ("restart-into", "Restart into …", "Restart server into another boot entry"),
            (action.Id, action.Title, action.SearchTitle));
        Assert.Empty(widget.GetMachineActions(Tower with { IsOnline = false }));
        Assert.Empty(widget.GetMachineActions(new WidgetMachine("db", "db-01", true)));
        await widget.StopAsync(CancellationToken.None);
        Assert.Empty(widget.GetMachineActions(Tower));
        Assert.Empty(_ssh.Commands);
    });

    [Fact]
    public Task ChosenEntry_IsAskedAboutAndThenRestartedInto() => Headless.Run(async () =>
    {
        var widget = Create("tower");
        await widget.StartAsync(CancellationToken.None);
        var action = widget.GetMachineActions(Tower).Single();
        Assert.Equal(("Reading the boot entries …", "Restart into"), (action.Chooser!.LoadingText, action.Chooser.ChooseText));

        var choices = await action.Chooser.Load(CancellationToken.None);

        Assert.Equal("Running ubuntu. Restart into:", choices.Text);
        var choice = Assert.Single(choices.Choices);
        Assert.Equal(new WidgetMachineChoice("0003", "Windows Boot Manager", "0003"), choice);
        Assert.Equal(
            new WidgetActionConfirmation(
                "Restart tower into Windows Boot Manager?",
                "The machine restarts now, which ends everything that runs on it. The boot order stays as it is.",
                "Restart"),
            action.Confirm!(choice));
        Assert.Equal("Asking for a restart into Windows Boot Manager …", action.RunningText!(choice));
        Assert.Single(_ssh.Commands);

        var result = await action.Run(choice, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("sudo -n /usr/local/sbin/meerkat-boot 0003", _ssh.Commands[^1]);
        Assert.All(_ssh.Calls, call => Assert.Equal(HostKeyPolicy.Strict, call.Policy));
        await widget.StopAsync(CancellationToken.None);
    });

    [Fact]
    public Task RefusedRestart_FailsWithWhatTheMachineSaid() => Headless.Run(async () =>
    {
        _ssh.Restarted = FakeSsh.Answer(1, error: "sudo: a password is required");
        var widget = Create("tower");
        await widget.StartAsync(CancellationToken.None);
        var action = widget.GetMachineActions(Tower).Single();

        var result = await action.Run(new WidgetMachineChoice("0003", "Windows Boot Manager"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.StartsWith("sudo refused", result.Message);
        Assert.Equal("sudo: a password is required", result.Detail);
        await widget.StopAsync(CancellationToken.None);
    });

    [Fact]
    public Task MachineThatDoesNotAnswer_OffersNothingToChoose() => Headless.Run(async () =>
    {
        _ssh.Listed = FakeSsh.Answer(255, error: "ssh: connect to host tower port 22: Connection timed out");
        var widget = Create("tower");
        await widget.StartAsync(CancellationToken.None);

        var choices = await widget.GetMachineActions(Tower).Single().Chooser!.Load(CancellationToken.None);

        Assert.Equal("Not reachable (SSH timeout). The machine may be switched off.", choices.Text);
        Assert.Empty(choices.Choices);
        await widget.StopAsync(CancellationToken.None);
    });

    [Fact]
    public Task WithoutAChoice_NothingIsRun() => Headless.Run(async () =>
    {
        var widget = Create("tower");
        await widget.StartAsync(CancellationToken.None);
        var action = widget.GetMachineActions(Tower).Single();

        Assert.Throws<InvalidOperationException>(() => { _ = action.Run(null, CancellationToken.None); });
        Assert.Empty(_ssh.Commands);
        await widget.StopAsync(CancellationToken.None);
    });

    [Fact]
    public Task ChangedSettings_AreAnnouncedToTheShell() => Headless.Run(async () =>
    {
        var widget = Create();
        await widget.StartAsync(CancellationToken.None);
        var told = 0;
        widget.StatusChanged += (_, _) => told++;
        var window = Headless.Show(widget.SettingsPage.CreateView());

        window.Click(window.All<Avalonia.Controls.CheckBox>().First());

        Assert.True(told > 0);
        Assert.Single(widget.GetMachineActions(Tower));
        await widget.StopAsync(CancellationToken.None);
    });

    private EfiWidget Create(params string[] chosen)
    {
        var machines = new MachineRegistry(_store, _store);
        machines.Save(new SshMachine { Id = "tower", Name = "tower", Address = "tower.example.internal", User = "meerkat" });
        machines.Save(new SshMachine { Id = "db", Name = "db-01", Address = "db-01" });
        _store.Save("efi", new EfiWidgetSettings { MachineIds = [.. chosen] });

        // As Meerkat does it for a plugin: only what the shell registers is there to be asked for.
        var services = new ServiceCollection()
            .AddSingleton<IWidgetSettingsStore>(_store)
            .AddSingleton<IOverlayState>(_overlay)
            .AddSingleton<IOverlayCommands>(_overlay)
            .AddSingleton<ISshClient>(_ssh)
            .AddSingleton(machines)
            .BuildServiceProvider();
        return ActivatorUtilities.CreateInstance<EfiWidget>(services);
    }
}
