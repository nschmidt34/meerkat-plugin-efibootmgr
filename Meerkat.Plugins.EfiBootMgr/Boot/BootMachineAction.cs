using Meerkat.Abstractions;

namespace Meerkat.Plugins.EfiBootMgr.Boot;

/// <summary>
/// "Restart into …" as widgets that show machines offer it: the entries are read when it is chosen, one
/// of the others is picked and confirmed, and only then is the machine restarted.
/// </summary>
public static class BootMachineAction
{
    public const string ActionId = "restart-into";

    public static WidgetMachineAction For(WidgetMachine machine, EfiBootSwitch bootSwitch) => new()
    {
        Id = ActionId,
        Title = "Restart into …",
        SearchTitle = "Restart server into another boot entry",
        Chooser = new WidgetMachineChooser
        {
            LoadingText = "Reading the boot entries …",
            ChooseText = "Restart into",
            Load = cancellationToken => LoadAsync(machine.Id, bootSwitch, cancellationToken),
        },
        Confirm = choice => BootQuestions.Restart(machine.Name, EntryOf(choice)),
        RunningText = choice => $"Asking for a restart into {EntryOf(choice).Name} …",
        Run = (choice, cancellationToken) => RestartAsync(machine.Id, bootSwitch, EntryOf(choice), cancellationToken),
    };

    // The action has a chooser, so there is always a choice; without one nothing must happen.
    private static BootEntry EntryOf(WidgetMachineChoice? choice) =>
        choice is null ? throw new InvalidOperationException("No boot entry was chosen.") : new BootEntry(choice.Id, choice.Title);

    private static async Task<WidgetMachineChoices> LoadAsync(string machineId, EfiBootSwitch bootSwitch, CancellationToken cancellationToken)
    {
        BootReading reading;
        try
        {
            reading = await bootSwitch.ReadAsync(machineId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            reading = BootReading.Failed("The boot entries could not be read.", exception.Message);
        }

        if (reading.Problem is not null)
        {
            return new WidgetMachineChoices(reading.Problem, []) { Details = reading.Details };
        }

        List<WidgetMachineChoice> others =
        [
            .. reading.Entries.Where(entry => entry.Number != reading.CurrentNumber)
                .Select(entry => new WidgetMachineChoice(entry.Number, entry.Name, entry.Number)),
        ];
        var current = reading.Entries.FirstOrDefault(entry => entry.Number == reading.CurrentNumber);
        var running = current is null ? string.Empty : $"Running {current.Name}. ";
        return new WidgetMachineChoices(others.Count == 0 ? $"{running}There is no other active boot entry." : $"{running}Restart into:", others);
    }

    private static async Task<WidgetActionResult> RestartAsync(string machineId, EfiBootSwitch bootSwitch, BootEntry entry, CancellationToken cancellationToken)
    {
        BootRestart restart;
        try
        {
            restart = await bootSwitch.RestartAsync(machineId, entry, cancellationToken);
        }
        catch (Exception exception)
        {
            restart = new BootRestart(false, "The restart failed.", exception.Message);
        }

        return new WidgetActionResult(restart.Succeeded, restart.Message, restart.Details);
    }
}
