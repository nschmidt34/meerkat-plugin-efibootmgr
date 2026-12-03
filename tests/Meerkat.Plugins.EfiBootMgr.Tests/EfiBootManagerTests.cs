using Meerkat.Plugins.EfiBootMgr.Boot;
using Meerkat.Ssh;

namespace Meerkat.Plugins.EfiBootMgr.Tests;

public class EfiBootManagerTests
{
    private readonly Setup _setup = new("tower");

    private SshMachine Tower => _setup.Machines.Find("tower")!;

    [Fact]
    public async Task Read_ListsTheActiveEntriesAndTheOneInUse()
    {
        var reading = await _setup.Manager.ReadAsync(Tower, CancellationToken.None);

        Assert.Null(reading.Problem);
        Assert.Equal([new BootEntry("0003", "Windows Boot Manager"), new BootEntry("0006", "ubuntu")], reading.Entries);
        Assert.Equal("0006", reading.CurrentNumber);
        Assert.Equal("PATH=\"$PATH:/usr/sbin:/sbin\" LC_ALL=C efibootmgr", Assert.Single(_setup.Ssh.Commands));
        Assert.Equal(HostKeyPolicy.Strict, _setup.Ssh.Calls[0].Policy);
        Assert.Equal("meerkat", _setup.Ssh.Calls[0].Target.User);
    }

    [Fact]
    public void Parse_TreatsNamesAsTextFromElsewhere()
    {
        var reading = EfiBootManager.Parse(
            "BootCurrent: not-a-number\n"
            + "Boot0001* bad\u001b[31m\u202ename\r\n"
            + $"Boot0002* {new string('x', 500)}\n"
            + "Boot0003* \n"
            + "Boot0003* the same number again\n"
            + "Boot00ff* lower case is not what efibootmgr writes\n"
            + "Boot12* short\n");

        Assert.Null(reading.CurrentNumber);
        Assert.Equal(["0001", "0002", "0003"], reading.Entries.Select(entry => entry.Number));
        Assert.Equal("bad [31mname", reading.Entries[0].Name);
        Assert.Equal($"{new string('x', 80)}…", reading.Entries[1].Name);
        Assert.Equal("(no name)", reading.Entries[2].Name);
    }

    [Theory]
    [InlineData(127, "sh: 1: efibootmgr: not found", "efibootmgr is not installed on this machine.")]
    [InlineData(2, "EFI variables are not supported on this system.", "This machine was not started through UEFI, so there are no boot entries.")]
    [InlineData(1, "something else", "efibootmgr failed with exit code 1.")]
    [InlineData(255, "ssh: connect to host tower port 22: Connection timed out", "Not reachable (SSH timeout). The machine may be switched off.")]
    [InlineData(255, "meerkat@tower: Permission denied (publickey).", "Authentication failed.")]
    [InlineData(0, "", "efibootmgr lists no active boot entry.")]
    public async Task Read_SaysWhyThereAreNoEntries(int exitCode, string error, string problem)
    {
        _setup.Ssh.Listed = FakeSsh.Answer(exitCode, error: error);

        var reading = await _setup.Manager.ReadAsync(Tower, CancellationToken.None);

        Assert.Empty(reading.Entries);
        Assert.Equal(problem, reading.Problem);
    }

    [Fact]
    public async Task Restart_RunsTheHelperWithTheNumberAndNothingElse()
    {
        var restart = await _setup.Manager.RestartAsync(Tower, new BootEntry("0003", "Windows $(reboot) Boot Manager"), CancellationToken.None);

        Assert.True(restart.Succeeded);
        Assert.Equal("tower restarts into Windows $(reboot) Boot Manager.", restart.Message);
        Assert.Equal("sudo -n /usr/local/sbin/meerkat-boot 0003", Assert.Single(_setup.Ssh.Commands));
    }

    [Theory]
    [InlineData("")]
    [InlineData("3")]
    [InlineData("000g")]
    [InlineData("000a")]
    [InlineData("0003\n")]
    [InlineData("00031")]
    [InlineData("0003; reboot")]
    [InlineData("$(id)")]
    public async Task Restart_NeverRunsAnythingButAFourDigitNumber(string number)
    {
        var restart = await _setup.Manager.RestartAsync(Tower, new BootEntry(number, "x"), CancellationToken.None);

        Assert.False(restart.Succeeded);
        Assert.Empty(_setup.Ssh.Commands);
    }

    [Theory]
    [InlineData("Connection to tower.example.internal closed by remote host.")]
    [InlineData("client_loop: send disconnect: Broken pipe")]
    [InlineData("Timeout, server tower.example.internal not responding.")]
    [InlineData("Warning: something\nRead from remote host tower: Connection reset by peer")]
    public async Task Restart_TakesTheConnectionGoingDownAsTheRestart(string error)
    {
        _setup.Ssh.Restarted = FakeSsh.Answer(255, error: error);

        var restart = await _setup.Manager.RestartAsync(Tower, new BootEntry("0003", "Windows"), CancellationToken.None);

        Assert.True(restart.Succeeded);
    }

    [Theory]
    [InlineData(255, "ssh: connect to host tower port 22: Connection refused", "Not reachable (Connection refused). The machine may be switched off.")]
    [InlineData(255, "kex_exchange_identification: Connection closed by remote host", "Not reachable (kex_exchange_identification: Connection closed by remote host). The machine may be switched off.")]
    [InlineData(-1, "The connection timed out.", "No answer in time. Check whether the machine restarts.")]
    [InlineData(1, "sudo: a password is required", "sudo refused to run the helper. Is its rule in /etc/sudoers.d installed for this user?")]
    [InlineData(1, "sudo-rs: interactive authentication is required", "sudo refused to run the helper. Is its rule in /etc/sudoers.d installed for this user?")]
    [InlineData(1, "Sorry, user meerkat is not allowed to execute that.", "sudo refused to run the helper. Is its rule in /etc/sudoers.d installed for this user?")]
    [InlineData(1, "sudo: /usr/local/sbin/meerkat-boot: command not found", "The helper /usr/local/sbin/meerkat-boot is not installed on this machine.")]
    [InlineData(1, "sudo-rs: '/usr/local/sbin/meerkat-boot': command not found", "The helper /usr/local/sbin/meerkat-boot is not installed on this machine.")]
    [InlineData(2, "meerkat-boot: a boot entry number has four hex digits", "The helper did not accept the entry number.")]
    [InlineData(3, "meerkat-boot: there is no active boot entry 0003", "The machine has no active boot entry 0003 (any more).")]
    [InlineData(5, "?", "The restart failed with exit code 5.")]
    public async Task Restart_SaysWhyNothingHappened(int exitCode, string error, string message)
    {
        _setup.Ssh.Restarted = FakeSsh.Answer(exitCode, error: error);

        var restart = await _setup.Manager.RestartAsync(Tower, new BootEntry("0003", "Windows"), CancellationToken.None);

        Assert.False(restart.Succeeded);
        Assert.Equal(message, restart.Message);
    }

    [Fact]
    public async Task Switch_OffersOnlyChosenMachines_AndOnlyWhileTheWidgetRuns()
    {
        var changes = 0;
        _setup.Switch.Changed += (_, _) => changes++;

        Assert.True(_setup.Switch.Offers("tower"));
        Assert.False(_setup.Switch.Offers("db"));

        _setup.Switch.IsEnabled = false;
        Assert.False(_setup.Switch.Offers("tower"));
        var restart = await _setup.Switch.RestartAsync("tower", new BootEntry("0003", "Windows"), CancellationToken.None);

        Assert.False(restart.Succeeded);
        Assert.Empty(_setup.Ssh.Commands);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Switch_DoesNotAskTwiceAtOnce()
    {
        _setup.Ssh.Gate = new TaskCompletionSource();
        var first = _setup.Switch.RestartAsync("tower", new BootEntry("0003", "Windows"), CancellationToken.None);

        var second = await _setup.Switch.RestartAsync("tower", new BootEntry("0003", "Windows"), CancellationToken.None);
        _setup.Ssh.Gate.SetResult();

        Assert.False(second.Succeeded);
        Assert.True((await first).Succeeded);
        Assert.Single(_setup.Ssh.Commands);
    }
}
