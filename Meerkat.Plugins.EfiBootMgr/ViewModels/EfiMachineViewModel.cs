using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Ssh;

namespace Meerkat.Plugins.EfiBootMgr.ViewModels;

public enum EfiMachineState
{
    /// <summary>Not read, as the page has not been shown.</summary>
    Unread,
    Reading,
    Ready,

    /// <summary>Off, or the entries cannot be read.</summary>
    Failed,

    /// <summary>The restart is being asked for.</summary>
    AskingToRestart,
    Restarting,
}

/// <summary>A boot entry as a row of its machine.</summary>
public sealed record EfiEntryViewModel(EfiMachineViewModel Machine, BootEntry Entry, bool IsCurrent)
{
    public string Name => Entry.Name;

    public string Number => Entry.Number;

    public bool CanRestartInto => !IsCurrent;
}

public sealed partial class EfiMachineViewModel(SshMachine machine) : ObservableObject
{
    private BootEntry? _target;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(ShowsEntries))]
    private EfiMachineState _state;

    [ObservableProperty]
    private IReadOnlyList<EfiEntryViewModel> _entries = [];

    /// <summary>Why there are no entries to show.</summary>
    [ObservableProperty]
    private string? _problem;

    [ObservableProperty]
    private string? _problemDetails;

    /// <summary>Why the last restart that was asked for did not happen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRestartProblem))]
    private string? _restartProblem;

    [ObservableProperty]
    private string? _restartDetails;

    /// <summary>The entry the user is asked about before the machine restarts into it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAsking))]
    [NotifyPropertyChangedFor(nameof(Question))]
    [NotifyPropertyChangedFor(nameof(QuestionDetail))]
    private BootEntry? _pendingEntry;

    public string Id { get; } = machine.Id;

    public string Name { get; } = machine.DisplayName;

    public string Destination { get; } = machine.Destination;

    public string StatusText => State switch
    {
        EfiMachineState.Unread => "Not read yet",
        EfiMachineState.Reading => "Reading the boot entries …",
        EfiMachineState.AskingToRestart => $"Asking for a restart into {_target?.Name} …",
        EfiMachineState.Restarting => $"Restarting into {_target?.Name}. Refresh once the machine is back up.",
        _ => string.Empty,
    };

    public bool HasStatus => StatusText.Length > 0;

    public bool IsFailed => State == EfiMachineState.Failed;

    public bool ShowsEntries => State == EfiMachineState.Ready;

    public bool HasRestartProblem => RestartProblem is not null;

    public bool IsAsking => PendingEntry is not null;

    public string? Question => PendingEntry is { } entry ? BootQuestions.Restart(Name, entry).Question : null;

    public string? QuestionDetail => PendingEntry is { } entry ? BootQuestions.Restart(Name, entry).Detail : null;

    /// <summary>Whether a restart is on its way to the machine, which reading must not paint over.</summary>
    public bool IsBusy => State == EfiMachineState.AskingToRestart;

    public void BeginReading()
    {
        PendingEntry = null;
        State = EfiMachineState.Reading;
    }

    /// <summary>Forgets a reading that was given up.</summary>
    public void EndReading()
    {
        if (State == EfiMachineState.Reading)
        {
            State = EfiMachineState.Unread;
        }
    }

    public void Apply(BootReading reading)
    {
        Problem = reading.Problem;
        ProblemDetails = reading.Details;
        Entries = [.. reading.Entries.Select(entry => new EfiEntryViewModel(this, entry, entry.Number == reading.CurrentNumber))];
        State = reading.Problem is null ? EfiMachineState.Ready : EfiMachineState.Failed;
    }

    public void BeginRestart(BootEntry entry)
    {
        _target = entry;
        PendingEntry = null;
        RestartProblem = null;
        State = EfiMachineState.AskingToRestart;
    }

    public void EndRestart(BootRestart restart)
    {
        if (restart.Succeeded)
        {
            State = EfiMachineState.Restarting;
            return;
        }

        RestartDetails = restart.Details;
        RestartProblem = restart.Message;
        State = Entries.Count > 0 ? EfiMachineState.Ready : EfiMachineState.Unread;
    }
}
