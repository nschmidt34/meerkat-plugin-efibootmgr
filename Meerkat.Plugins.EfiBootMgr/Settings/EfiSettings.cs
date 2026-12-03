using Meerkat.Abstractions;
using Meerkat.Ssh;

namespace Meerkat.Plugins.EfiBootMgr.Settings;

public sealed class EfiWidgetSettings
{
    /// <summary>The machines of the shared list that have boot selection, by their id.</summary>
    public List<string> MachineIds { get; set; } = [];
}

public sealed class EfiSettingsSource
{
    private readonly IWidgetSettingsStore _store;
    private readonly MachineRegistry _machines;
    private EfiWidgetSettings? _current;

    public EfiSettingsSource(IWidgetSettingsStore store, MachineRegistry machines)
    {
        _store = store;
        _machines = machines;
        store.Reloaded += (_, _) =>
        {
            _current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        machines.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    public EfiWidgetSettings Current => _current ??= _store.Load<EfiWidgetSettings>(EfiWidget.WidgetId);

    /// <summary>The chosen machines that are still in the shared list.</summary>
    public IReadOnlyList<SshMachine> ChosenMachines => [.. Ids.Distinct().Select(_machines.Find).OfType<SshMachine>()];

    // A settings file written by hand may say null.
    private IEnumerable<string> Ids => Current.MachineIds ?? [];

    public bool IsChosen(string machineId) => Ids.Contains(machineId);

    public void Update(EfiWidgetSettings settings)
    {
        _current = settings;
        _store.Save(EfiWidget.WidgetId, settings);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
