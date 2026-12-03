using Avalonia.Controls;
using Meerkat.Plugins.EfiBootMgr.Settings;
using Meerkat.Plugins.EfiBootMgr.ViewModels;
using Meerkat.Plugins.EfiBootMgr.Views;

namespace Meerkat.Plugins.EfiBootMgr.Tests;

public class EfiViewTests
{
    [Fact]
    public Task NothingIsReadUntilThePageCanBeSeen() => Headless.Run(() =>
    {
        var setup = new Setup("tower");
        setup.ViewModel.Start();
        Assert.Empty(setup.Ssh.Commands);

        // Open panel, but another tab: the page is not part of it.
        setup.Overlay.Set(isVisible: true, isPanelOpen: true);
        Assert.Empty(setup.Ssh.Commands);

        var window = Headless.Show(new EfiWidgetView { DataContext = setup.ViewModel });
        Assert.Single(setup.Ssh.Commands);

        // Closed and opened again, it is read again.
        setup.Overlay.Set(isVisible: true, isPanelOpen: false);
        Assert.Single(setup.Ssh.Commands);
        setup.Overlay.Set(isVisible: true, isPanelOpen: true);
        Assert.Equal(2, setup.Ssh.Commands.Count);

        // Another tab again: opening and closing the panel does not matter to it.
        window.Content = null;
        Headless.Settle();
        setup.Overlay.Set(isVisible: true, isPanelOpen: false);
        setup.Overlay.Set(isVisible: true, isPanelOpen: true);
        Assert.Equal(2, setup.Ssh.Commands.Count);
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task ClosingThePanel_GivesUpAReading() => Headless.Run(() =>
    {
        var setup = new Setup("tower");
        setup.Ssh.Gate = new TaskCompletionSource();
        var (window, machine) = Show(setup);
        Assert.Equal("Reading the boot entries …", window.Classed<TextBlock>("state").Text);

        setup.Overlay.Set(isVisible: true, isPanelOpen: false);
        Headless.Settle();

        Assert.Equal(1, setup.Ssh.Cancelled);
        Assert.Equal(EfiMachineState.Unread, machine.State);
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task ChoosingAnEntry_AsksAndThenRestartsIntoIt() => Headless.Run(() =>
    {
        var setup = new Setup("tower");
        var (window, machine) = Show(setup);
        Assert.Equal(["Windows Boot Manager", "ubuntu"], window.All<TextBlock>().Where(text => text.Classes.Contains("entryName")).Select(text => text.Text));
        var current = Assert.Single(window.All<TextBlock>(), text => text.Classes.Contains("entryName") && text.Classes.Contains("current"));
        Assert.Equal("ubuntu", current.Text);

        // Only the other entry has the button.
        window.Click(window.ButtonWith("Restart into"));
        Assert.Equal("Restart tower into Windows Boot Manager?", window.Classed<TextBlock>("questionText").Text);
        window.Click(window.ButtonWith("Cancel"));
        Assert.Null(machine.PendingEntry);
        Assert.Single(setup.Ssh.Commands);

        window.Click(window.ButtonWith("Restart into"));
        window.Click(window.ButtonWith("Restart"));

        Assert.Equal("sudo -n /usr/local/sbin/meerkat-boot 0003", setup.Ssh.Commands[^1]);
        Assert.Equal("Restarting into Windows Boot Manager. Refresh once the machine is back up.", window.Classed<TextBlock>("state").Text);
        Assert.DoesNotContain(window.All<Button>(), button => button.IsEffectivelyVisible && button.Content as string == "Restart into");
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task RefusedRestart_IsShownUntilDismissed() => Headless.Run(() =>
    {
        var setup = new Setup("tower");
        setup.Ssh.Restarted = FakeSsh.Answer(1, error: "sudo: a password is required");
        var (window, machine) = Show(setup);

        window.Click(window.ButtonWith("Restart into"));
        window.Click(window.ButtonWith("Restart"));

        Assert.StartsWith("sudo refused", window.Classed<TextBlock>("restartProblemText").Text);
        Assert.Equal("sudo: a password is required", machine.RestartDetails);
        Assert.True(window.ButtonWith("Restart into").IsEffectivelyVisible);
        window.Click(window.Classed<Border>("restartProblem").All<Button>().Single());
        Assert.False(window.Classed<Border>("restartProblem").IsVisible);
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task MachineThatIsOff_SaysSo_AndRefreshReadsAgain() => Headless.Run(async () =>
    {
        var setup = new Setup("tower");
        setup.Ssh.Listed = FakeSsh.Answer(255, error: "ssh: connect to host tower port 22: Connection timed out");
        var (window, _) = Show(setup);
        Assert.Equal("Not reachable (SSH timeout). The machine may be switched off.", window.Classed<TextBlock>("problemText").Text);

        setup.Ssh.Listed = FakeSsh.Answer(0, FakeSsh.Listing);
        await setup.ViewModel.RefreshCommand.ExecuteAsync(null);
        Headless.Settle();

        Assert.False(window.Classed<StackPanel>("problem").IsVisible);
        Assert.True(window.ButtonWith("Restart into").IsEffectivelyVisible);
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task WithoutAChosenMachine_ThePageLeadsToTheSettings() => Headless.Run(() =>
    {
        var setup = new Setup();
        setup.ViewModel.Start();
        setup.Overlay.Set(isVisible: true, isPanelOpen: true);
        var window = Headless.Show(new EfiWidgetView { DataContext = setup.ViewModel });

        window.Click(window.ButtonWith("Settings"));

        Assert.Equal(1, setup.Overlay.SettingsOpened);
        Assert.Empty(setup.Ssh.Commands);
        setup.ViewModel.Stop();
    });

    [Fact]
    public Task SettingsPage_ChoosesAmongTheSharedMachines() => Headless.Run(() =>
    {
        var setup = new Setup("tower");
        setup.ViewModel.Start();
        var page = new EfiSettingsPage(setup.Source, setup.Machines, setup.Overlay);
        var window = Headless.Show(page.CreateView());
        var boxes = window.All<CheckBox>().ToList();
        Assert.Equal([true, false], boxes.Select(box => box.IsChecked == true));

        window.Click(boxes[1]);

        Assert.Equal(["tower", "db"], setup.Source.Current.MachineIds);
        Assert.Equal(["tower", "db-01"], setup.ViewModel.Machines.Select(machine => machine.Name));
        Assert.True(setup.Switch.Offers("db"));

        window.Click(window.All<CheckBox>().First());
        Assert.Equal(["db"], setup.Source.Current.MachineIds);
        setup.ViewModel.Stop();
    });

    private static (Window Window, EfiMachineViewModel Machine) Show(Setup setup)
    {
        setup.ViewModel.Start();
        setup.Overlay.Set(isVisible: true, isPanelOpen: true);
        var window = Headless.Show(new EfiWidgetView { DataContext = setup.ViewModel });
        return (window, setup.ViewModel.Machines[0]);
    }
}
