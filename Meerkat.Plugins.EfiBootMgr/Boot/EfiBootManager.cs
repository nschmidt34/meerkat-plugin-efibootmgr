using Meerkat.Ssh;
using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace Meerkat.Plugins.EfiBootMgr.Boot;

/// <summary>Reads and uses the UEFI boot menu of a machine over SSH.</summary>
public sealed class EfiBootManager(ISshClient sshClient, MachineRegistry machines)
{
    /// <summary>Listing needs no rights. Some systems keep efibootmgr outside the PATH of a command run over SSH.</summary>
    internal const string ReadCommand = "PATH=\"$PATH:/usr/sbin:/sbin\" LC_ALL=C efibootmgr";

    /// <summary>The program on the machine that may restart it; see contrib/meerkat-boot in this repository.</summary>
    internal const string HelperPath = "/usr/local/sbin/meerkat-boot";

    private const int MaximumEntries = 64;
    private const int MaximumNameLength = 80;
    private const int MaximumDetailLength = 200;
    private const int CommandNotFoundExitCode = 127;

    // What OpenSshClient answers for a call that took too long.
    private const int TimedOutExitCode = -1;

    public async Task<BootReading> ReadAsync(SshMachine machine, CancellationToken cancellationToken)
    {
        var (result, problem) = await RunAsync(machine, ReadCommand, cancellationToken);
        if (result is null)
        {
            return BootReading.Failed(problem);
        }

        if (result.ExitCode is SshFailure.ConnectionFailedExitCode or TimedOutExitCode)
        {
            return BootReading.Failed(ConnectionProblem(result.Error));
        }

        if (result.ExitCode != 0)
        {
            if (result.Error.Contains("EFI variables are not supported", StringComparison.OrdinalIgnoreCase))
            {
                return BootReading.Failed("This machine was not started through UEFI, so there are no boot entries.");
            }

            return result.ExitCode == CommandNotFoundExitCode
                ? BootReading.Failed("efibootmgr is not installed on this machine.")
                : BootReading.Failed($"efibootmgr failed with exit code {result.ExitCode}.", LastLine(result.Error));
        }

        var reading = Parse(result.Output);
        return reading.Entries.Count > 0 ? reading : BootReading.Failed("efibootmgr lists no active boot entry.");
    }

    public async Task<BootRestart> RestartAsync(SshMachine machine, BootEntry entry, CancellationToken cancellationToken)
    {
        // The only part of the command that is not fixed. Anything but four hex digits never gets there.
        if (!BootEntry.IsNumber(entry.Number))
        {
            return new BootRestart(false, "That is not the number of a boot entry; nothing was done.");
        }

        var (result, problem) = await RunAsync(machine, $"sudo -n {HelperPath} {entry.Number}", cancellationToken);
        if (result is null)
        {
            return new BootRestart(false, problem);
        }

        if (result.ExitCode == 0 || DroppedByTheRestart(result))
        {
            return new BootRestart(true, $"{machine.DisplayName} restarts into {entry.Name}.");
        }

        var details = LastLine(result.Error);
        var message = result.ExitCode switch
        {
            TimedOutExitCode => "No answer in time. Check whether the machine restarts.",
            SshFailure.ConnectionFailedExitCode => ConnectionProblem(result.Error),
            _ when IsHelperMissing(result) => $"The helper {HelperPath} is not installed on this machine.",
            _ when IsRefusedBySudo(result.Error) => "sudo refused to run the helper. Is its rule in /etc/sudoers.d installed for this user?",
            2 => "The helper did not accept the entry number.",
            3 => $"The machine has no active boot entry {entry.Number} (any more).",
            _ => $"The restart failed with exit code {result.ExitCode}.",
        };
        return new BootRestart(false, message, details);
    }

    /// <summary>Takes the active entries and the one in use from what efibootmgr prints.</summary>
    internal static BootReading Parse(string output)
    {
        var entries = new List<BootEntry>();
        string? current = null;
        foreach (var printed in output.Split('\n'))
        {
            var line = printed.TrimEnd('\r');
            if (line.StartsWith("BootCurrent:", StringComparison.Ordinal))
            {
                var number = line["BootCurrent:".Length..].Trim();
                current = BootEntry.IsNumber(number) ? number : current;
            }
            else if (line.Length >= 9 && line.StartsWith("Boot", StringComparison.Ordinal) && BootEntry.IsNumber(line[4..8]) && line[8] == '*'
                && entries.Count < MaximumEntries && entries.All(entry => entry.Number != line[4..8]))
            {
                // The path of the device follows the name after a tab.
                var name = Printable(line[9..].TrimStart(' ').Split('\t')[0], MaximumNameLength);
                entries.Add(new BootEntry(line[4..8], name.Length > 0 ? name : "(no name)"));
            }
        }

        return new BootReading(entries, current);
    }

    // The restart may take the connection down before ssh has heard how the command ended. These are the words
    // for a connection that stood and then went; one that never came about is reported differently.
    private static bool DroppedByTheRestart(SshResult result) =>
        result.ExitCode == SshFailure.ConnectionFailedExitCode
        && Lines(result.Error).Any(line =>
            (line.StartsWith("Connection to ", StringComparison.Ordinal) && line.Contains("closed by remote host", StringComparison.Ordinal))
            || line.StartsWith("client_loop: send disconnect", StringComparison.Ordinal)
            || line.StartsWith("Read from remote host ", StringComparison.Ordinal)
            || line.StartsWith("Timeout, server ", StringComparison.Ordinal));

    private static bool IsHelperMissing(SshResult result) =>
        Lines(result.Error).Any(line => line.Contains(HelperPath, StringComparison.Ordinal)
            && (line.Contains("not found", StringComparison.Ordinal) || line.Contains("No such file", StringComparison.Ordinal)));

    // sudo and sudo-rs word it differently, but both begin with their name or with "Sorry".
    private static bool IsRefusedBySudo(string error) =>
        Lines(error).Any(line => line.StartsWith("sudo", StringComparison.Ordinal) || line.StartsWith("Sorry, user ", StringComparison.Ordinal));

    private static string ConnectionProblem(string error)
    {
        var failure = SshFailure.Classify(error);
        return failure.Kind == SshFailureKind.Unreachable
            ? $"Not reachable ({Printable(failure.Message, MaximumDetailLength)}). The machine may be switched off."
            : $"{failure.Message.TrimEnd('.')}.";
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? LastLine(string text) => Lines(text).LastOrDefault() is { } line ? Printable(line, MaximumDetailLength) : null;

    /// <summary>Makes text from elsewhere one line of limited length, without anything that steers how it is drawn.</summary>
    private static string Printable(string text, int maximumLength)
    {
        var printable = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
            {
                continue;
            }

            if (printable.Length >= maximumLength)
            {
                return $"{printable.ToString().TrimEnd()}…";
            }

            printable.Append(category is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                ? " "
                : rune.ToString());
        }

        return printable.ToString().Trim();
    }

    private async Task<(SshResult? Result, string Problem)> RunAsync(SshMachine machine, string command, CancellationToken cancellationToken)
    {
        try
        {
            return (await sshClient.RunAsync(machines.GetTarget(machine), command, HostKeyPolicy.Strict, cancellationToken), string.Empty);
        }
        catch (Win32Exception)
        {
            return (null, "The OpenSSH client (ssh) was not found on this computer.");
        }
        catch (ArgumentException exception)
        {
            return (null, exception.Message);
        }
    }
}
