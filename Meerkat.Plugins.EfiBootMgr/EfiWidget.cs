using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Plugins.EfiBootMgr.Settings;
using Meerkat.Plugins.EfiBootMgr.ViewModels;
using Meerkat.Plugins.EfiBootMgr.Views;
using Meerkat.Ssh;

namespace Meerkat.Plugins.EfiBootMgr;

/// <summary>
/// Shows the UEFI boot entries of chosen machines and restarts one of them into another entry. While it is
/// enabled, widgets that show machines offer the same for the machines it is set up for.
/// </summary>
public sealed class EfiWidget : IOverlayWidget
{
    public const string WidgetId = "efi";

    private readonly EfiBootSwitch _bootSwitch;
    private readonly EfiWidgetViewModel _viewModel;
    private readonly EfiSettingsPage _settingsPage;
    private EfiWidgetView? _view;
    private EfiHeaderView? _headerView;

    /// <summary>Meerkat creates the widget of a plugin with the services it offers; the rest is built here.</summary>
    public EfiWidget(
        IWidgetSettingsStore settingsStore,
        IOverlayState overlayState,
        IOverlayCommands overlayCommands,
        ISshClient ssh,
        MachineRegistry machines)
    {
        var settings = new EfiSettingsSource(settingsStore, machines);
        _bootSwitch = new EfiBootSwitch(settings, new EfiBootManager(ssh, machines), machines);
        _viewModel = new EfiWidgetViewModel(settings, _bootSwitch, overlayState, overlayCommands);
        _settingsPage = new EfiSettingsPage(settings, machines, overlayCommands);

        // What is offered for the machines follows the settings; the shell asks again when told.
        _bootSwitch.Changed += (_, _) => StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    // The widget has no entry in the status bar and raises no alert; this announces its machine actions.
    public event EventHandler? StatusChanged;

    public string Id => WidgetId;

    public string Title => "EFIBootMgr";

    public string Icon => "\uEDA2";

    public Control View => _view ??= new EfiWidgetView { DataContext = _viewModel };

    public Control HeaderView => _headerView ??= new EfiHeaderView { DataContext = _viewModel };

#pragma warning disable CS0618 // Meerkat still shows such a page; moving to IOverlayWidget.Settings is open.
    public IWidgetSettingsPage SettingsPage => _settingsPage;
#pragma warning restore CS0618

    public IReadOnlyList<WidgetMachineAction> GetMachineActions(WidgetMachine machine) =>
        machine.IsOnline && _bootSwitch.Offers(machine.Id) ? [BootMachineAction.For(machine, _bootSwitch)] : [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _bootSwitch.IsEnabled = true;
        _viewModel.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _viewModel.Stop();
        _bootSwitch.IsEnabled = false;
        return Task.CompletedTask;
    }
}
