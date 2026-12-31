using System.Collections.ObjectModel;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Plugins.EfiBootMgr.Views;

namespace Meerkat.Plugins.EfiBootMgr.Settings;

#pragma warning disable CS0618 // Meerkat still shows such a page; moving to IOverlayWidget.Settings is open.
public sealed class EfiSettingsPage : IWidgetSettingsPage
#pragma warning restore CS0618
{
    private readonly EfiSettingsSource _source;
    private readonly MachineRegistry _machines;
    private readonly IOverlayCommands _commands;
    private EfiSettingsPageViewModel? _viewModel;

    public EfiSettingsPage(EfiSettingsSource source, MachineRegistry machines, IOverlayCommands commands)
    {
        _source = source;
        _machines = machines;
        _commands = commands;

        // A machine entered while the settings are open is offered here right away.
        machines.Changed += (_, _) => _viewModel?.SetMachines(machines.Machines);
    }

    public Control CreateView()
    {
        var viewModel = new EfiSettingsPageViewModel(_source.Current, _machines.Machines, _commands.OpenMachines);
        viewModel.Changed += (_, _) => _source.Update(viewModel.ToSettings());
        _viewModel = viewModel;
        return new EfiSettingsView { DataContext = viewModel };
    }
}

/// <summary>One of the shared machines and whether it has boot selection.</summary>
public sealed partial class EfiMachineChoice(SshMachine machine, bool isChosen) : ObservableObject
{
    [ObservableProperty]
    private bool _isChosen = isChosen;

    public string Id { get; } = machine.Id;

    public string Name { get; } = machine.DisplayName;

    public string Destination { get; } = machine.Destination;
}

public sealed partial class EfiSettingsPageViewModel : ObservableObject
{
    private readonly Action _openMachines;

    [ObservableProperty]
    private bool _hasMachines;

    public EfiSettingsPageViewModel(EfiWidgetSettings settings, IReadOnlyList<SshMachine> machines, Action openMachines)
    {
        _openMachines = openMachines;
        Show(machines, [.. settings.MachineIds ?? []]);
    }

    /// <summary>Raised when the choice changed.</summary>
    public event EventHandler? Changed;

    public ObservableCollection<EfiMachineChoice> Machines { get; } = [];

    public EfiWidgetSettings ToSettings() => new() { MachineIds = [.. Machines.Where(machine => machine.IsChosen).Select(machine => machine.Id)] };

    public void SetMachines(IReadOnlyList<SshMachine> machines) => Show(machines, ToSettings().MachineIds);

    private void Show(IReadOnlyList<SshMachine> machines, IReadOnlyList<string> chosen)
    {
        Machines.Clear();
        foreach (var machine in machines)
        {
            var choice = new EfiMachineChoice(machine, chosen.Contains(machine.Id));
            choice.PropertyChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
            Machines.Add(choice);
        }

        HasMachines = Machines.Count > 0;
    }

    [RelayCommand]
    private void OpenMachinesPage() => _openMachines();
}
