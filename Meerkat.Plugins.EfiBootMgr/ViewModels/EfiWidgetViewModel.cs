using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Plugins.EfiBootMgr.Settings;
using System.Collections.ObjectModel;

namespace Meerkat.Plugins.EfiBootMgr.ViewModels;

/// <summary>
/// The page of the widget. It reaches out to the machines only while the user looks at it: when it comes
/// into view and when asked to refresh. Nothing is polled.
/// </summary>
public sealed partial class EfiWidgetViewModel(
    EfiSettingsSource settingsSource,
    EfiBootSwitch bootSwitch,
    IOverlayState overlayState,
    IOverlayCommands overlayCommands) : ObservableObject
{
    private bool _isRunning;
    private bool _isAttached;
    private bool _isShown;
    private CancellationTokenSource? _reading;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private string _summary = string.Empty;

    public ObservableCollection<EfiMachineViewModel> Machines { get; } = [];

    public void Start()
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        settingsSource.Changed += OnSettingsChanged;
        overlayState.Changed += OnOverlayChanged;
        LoadMachines();
        UpdateShown();
    }

    public void Stop()
    {
        if (!_isRunning)
        {
            return;
        }

        _isRunning = false;
        settingsSource.Changed -= OnSettingsChanged;
        overlayState.Changed -= OnOverlayChanged;
        UpdateShown();
        CancelReading();
    }

    /// <summary>Told by the view: whether it is part of the panel, which it is while its tab is chosen.</summary>
    public void SetAttached(bool isAttached)
    {
        _isAttached = isAttached;
        UpdateShown();
    }

    /// <summary>Reads the entries of every machine anew.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync()
    {
        CancelReading();
        var reading = _reading = new CancellationTokenSource();
        await Task.WhenAll(Machines.Where(machine => !machine.IsBusy).Select(machine => ReadAsync(machine, reading.Token)).ToList());
    }

    private async Task ReadAsync(EfiMachineViewModel machine, CancellationToken cancellationToken)
    {
        machine.BeginReading();
        BootReading entries;
        try
        {
            entries = await bootSwitch.ReadAsync(machine.Id, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            entries = BootReading.Failed("The boot entries could not be read.", exception.Message);
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            machine.Apply(entries);
        }
    }

    [RelayCommand]
    private void Choose(EfiEntryViewModel entry)
    {
        if (entry.CanRestartInto)
        {
            entry.Machine.PendingEntry = entry.Entry;
        }
    }

    [RelayCommand]
    private void Cancel(EfiMachineViewModel machine) => machine.PendingEntry = null;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ConfirmAsync(EfiMachineViewModel machine)
    {
        if (machine.PendingEntry is not { } entry)
        {
            return;
        }

        machine.BeginRestart(entry);
        BootRestart restart;
        try
        {
            // Not to be cancelled: once the command is on its way, how it ended is worth knowing.
            restart = await bootSwitch.RestartAsync(machine.Id, entry, CancellationToken.None);
        }
        catch (Exception exception)
        {
            restart = new BootRestart(false, "The restart failed.", exception.Message);
        }

        machine.EndRestart(restart);
    }

    [RelayCommand]
    private void DismissRestartProblem(EfiMachineViewModel machine) => machine.RestartProblem = null;

    [RelayCommand]
    private void OpenSettings() => overlayCommands.OpenSettings();

    private void LoadMachines()
    {
        CancelReading();
        Machines.Clear();
        foreach (var machine in settingsSource.ChosenMachines)
        {
            Machines.Add(new EfiMachineViewModel(machine));
        }

        IsEmpty = Machines.Count == 0;
        Summary = Machines.Count == 1 ? "1 machine" : $"{Machines.Count} machines";
    }

    private void UpdateShown()
    {
        var isShown = _isRunning && _isAttached && overlayState.IsVisible && overlayState.IsPanelOpen;
        if (isShown == _isShown)
        {
            return;
        }

        _isShown = isShown;
        if (isShown)
        {
            RefreshCommand.Execute(null);
        }
        else
        {
            CancelReading();
        }
    }

    private void CancelReading()
    {
        if (_reading is null)
        {
            return;
        }

        _reading.Cancel();
        _reading.Dispose();
        _reading = null;
        foreach (var machine in Machines)
        {
            machine.EndReading();
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        LoadMachines();
        if (_isShown)
        {
            RefreshCommand.Execute(null);
        }
    }

    private void OnOverlayChanged(object? sender, EventArgs e) => UpdateShown();
}
