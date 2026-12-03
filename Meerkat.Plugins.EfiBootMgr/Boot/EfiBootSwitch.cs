using Meerkat.Plugins.EfiBootMgr.Settings;
using Meerkat.Ssh;

namespace Meerkat.Plugins.EfiBootMgr.Boot;

/// <summary>The one way to the boot entries, for the page of the widget and for the menu of a machine.</summary>
public sealed class EfiBootSwitch
{
    private readonly EfiSettingsSource _settings;
    private readonly EfiBootManager _manager;
    private readonly MachineRegistry _machines;
    private readonly HashSet<string> _restarting = [];
    private bool _isEnabled;

    public EfiBootSwitch(EfiSettingsSource settings, EfiBootManager manager, MachineRegistry machines)
    {
        _settings = settings;
        _manager = manager;
        _machines = machines;
        settings.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    /// <summary>Whether the widget runs. A disabled widget offers nothing to others either.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool Offers(string machineId) => Find(machineId) is not null;

    public Task<BootReading> ReadAsync(string machineId, CancellationToken cancellationToken) =>
        Find(machineId) is { } machine
            ? _manager.ReadAsync(machine, cancellationToken)
            : Task.FromResult(BootReading.Failed("Boot selection is not set up for this machine."));

    public async Task<BootRestart> RestartAsync(string machineId, BootEntry entry, CancellationToken cancellationToken)
    {
        if (Find(machineId) is not { } machine)
        {
            return new BootRestart(false, "Boot selection is not set up for this machine.");
        }

        if (!_restarting.Add(machineId))
        {
            return new BootRestart(false, "A restart of this machine is being asked for already.");
        }

        try
        {
            return await _manager.RestartAsync(machine, entry, cancellationToken);
        }
        finally
        {
            _restarting.Remove(machineId);
        }
    }

    private SshMachine? Find(string machineId) => IsEnabled && _settings.IsChosen(machineId) ? _machines.Find(machineId) : null;
}
