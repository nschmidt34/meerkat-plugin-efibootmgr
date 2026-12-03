using Meerkat.Abstractions;

namespace Meerkat.Plugins.EfiBootMgr.Boot;

/// <summary>An active entry of the UEFI boot menu of a machine.</summary>
/// <param name="Number">Four hex digits, as the firmware numbers its entries.</param>
/// <param name="Name">What the machine calls it: text from elsewhere, to be shown and never to be run.</param>
public sealed record BootEntry(string Number, string Name)
{
    /// <summary>Whether the text is the number of an entry. Nothing else may ever go into a command.</summary>
    public static bool IsNumber(string? text) =>
        text is { Length: 4 } && text.All(character => character is (>= '0' and <= '9') or (>= 'A' and <= 'F'));
}

/// <summary>What reading the boot entries of a machine brought.</summary>
/// <param name="CurrentNumber">The entry the machine was started with.</param>
public sealed record BootReading(IReadOnlyList<BootEntry> Entries, string? CurrentNumber = null)
{
    /// <summary>Why there are no entries to show; null while all is well.</summary>
    public string? Problem { get; init; }

    /// <summary>What the machine said about the problem.</summary>
    public string? Details { get; init; }

    public static BootReading Failed(string problem, string? details = null) => new([]) { Problem = problem, Details = details };
}

/// <summary>How asking for a restart went.</summary>
public sealed record BootRestart(bool Succeeded, string Message, string? Details = null);

public static class BootQuestions
{
    /// <summary>What the user is asked before a machine is restarted, wherever that was chosen.</summary>
    public static WidgetActionConfirmation Restart(string machineName, BootEntry entry) => new(
        $"Restart {machineName} into {entry.Name}?",
        "The machine restarts now, which ends everything that runs on it. The boot order stays as it is.",
        "Restart");
}
