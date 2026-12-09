# Meerkat.Plugins.EfiBootMgr

The widget "EFIBootMgr" for [Meerkat](https://github.com/dominique-boerner/meerkat), loaded as a plugin.
For a computer with more than one operating system that is used remotely: pick the system it should
start next.

- Its tab lists the active UEFI boot entries of the machines chosen in its settings and restarts one
  into another entry after a confirmation, for that start only. The boot order stays as it is.
- While it is switched on, the Server widget offers the same for an online machine: "Restart into …" in
  the menu of its card, and "Restart server into another boot entry" in the action search.
  This needs a Meerkat whose Server widget shows it, see [Requirements](#requirements).

This is a plugin of its own. It is not part of Meerkat and not affiliated with the Meerkat project or
with the efibootmgr project.

## What it can change

On a machine you chose, over SSH:

| What is run | When | Effect |
|---|---|---|
| `efibootmgr` (without rights) | When the tab comes into view, on refresh, and when "Restart into …" is chosen. Nothing is polled. | Reads only. |
| `sudo -n /usr/local/sbin/meerkat-boot XXXX` | Only after you confirmed the question. | Sets the UEFI variable `BootNext` to the entry `XXXX` and **restarts the machine at once**. |

On this computer it stores which machines you chose in the settings file of Meerkat.

The risks of a restart:

- Everything that runs on the machine ends, for every user. Nobody who is logged in is asked.
- If the system you switch to does not bring up the network and SSH, or waits at a boot menu, a disk
  password or a recovery screen, you cannot reach the machine from here, and the widget cannot bring it
  back. Have another way to its console before you use it.
- The widget reports that the restart was asked for. It does not check which system came up.
- If the restart is refused after `BootNext` was set, the helper clears it again. A restart that was
  accepted and gets stuck or is cancelled later leaves `BootNext` set: the next restart, whenever it comes,
  goes to that entry. `sudo efibootmgr --delete-bootnext` on the machine clears it.

### What the helper and its sudo rule grant

Restarting needs two files from [contrib/meerkat-boot](contrib/meerkat-boot/README.md) that **you**
install on each machine by hand, as root. The plugin installs nothing there.

The rule `meerkat ALL=(root) NOPASSWD: /usr/local/sbin/meerkat-boot` lets the user `meerkat` run that
script as root without a password. So whoever can act as that user on the machine (anyone with its
SSH key or password, any program running under it) can **at any time restart the machine into any
active boot entry**. The confirmation exists only in the widget, not on the machine. If the firmware
lists network, USB or other removable boot entries as active, those count too, and whoever controls what
they start controls the machine.

The rule allows any arguments; the only check is in the script. A user who can replace the script has
root, so the script and the folder it is in must be writable by root alone. See the
[notes there](contrib/meerkat-boot/README.md).

## Requirements

- **Meerkat 2.0.0 or later** (widget contracts 2.x); an earlier Meerkat does not load this plugin. The downloads of
  Meerkat are for Windows; on Linux it is built from source, see [Install](#install).
- **Meerkat on Linux or on Windows; the machines it restarts run Linux.** It is one plugin and one code base for
  both. On this computer the plugin does nothing but talk SSH through Meerkat, with no path and no program of its
  own; what is specific to Linux runs on the machines it restarts, and those stay Linux servers with `efibootmgr`
  whichever system Meerkat runs on. Its automated tests pass on Linux and on Windows; see
  [What is tested](#what-is-tested-and-what-is-not).
- **For what it offers on the Server tab, a Meerkat that shows it.** The plugin hands its actions for a machine to
  Meerkat through the contracts 2.0, but the Server widget of Meerkat 2.0.0 does not show them yet. The entry
  *Restart into …* and its action search entry on the Server tab appear only with a Meerkat whose Server widget does
  ([issue #46](https://github.com/dominique-boerner/meerkat/issues/46), [pull request
  #60](https://github.com/dominique-boerner/meerkat/pull/60), not merged when this was written). The plugin's own
  tab works without that.
- The .NET 10 SDK (building Meerkat itself asks for 10.0.404 or later) and `git`.
- On this computer: the OpenSSH client (`ssh`; on Windows `ssh.exe`, an optional feature of Windows), and what
  Meerkat itself needs.
- On each machine: Linux started through UEFI, an SSH server and `efibootmgr`. Listing the entries
  needs nothing more.
- On each machine that is to be restarted, also: systemd (`systemctl`), `sudo` or `sudo-rs`, `logger`,
  `grep`, a POSIX shell, and the helper with its sudo rule.
- Each machine is entered on the *Machines* page of Meerkat. Its host key has to be known already (host
  keys are checked strictly; for example, connect once with `ssh` and compare the fingerprint), and
  signing in must work without anybody typing (a key or agent, or a password stored in Meerkat).

## Build

The contracts of Meerkat come as packages from nuget.org, so this repository is all it takes:

```sh
git clone https://github.com/nschmidt34/meerkat-plugin-efibootmgr.git
cd meerkat-plugin-efibootmgr
dotnet test Meerkat.Plugins.EfiBootMgr.slnx -c Release
```

To build against a source tree of Meerkat instead, give `-p:MeerkatSource=/full/path/to/meerkat`, or put a file
`Local.props` next to this README (kept out of git):

```xml
<Project>
  <PropertyGroup>
    <MeerkatSource>/full/path/to/meerkat</MeerkatSource>
  </PropertyGroup>
</Project>
```

## Install

Meerkat itself, if you do not run it yet (the SDK it asks for is 10.0.404 or later):

```sh
git clone --branch v2.0.0 https://github.com/dominique-boerner/meerkat.git
dotnet publish meerkat/src/Meerkat.App -c Release -o ~/meerkat-app
~/meerkat-app/Meerkat
```

Then quit Meerkat (its tray menu, or `~/meerkat-app/Meerkat quit`), install the plugin from the folder of this
repository, and start Meerkat again:

```sh
dotnet build Meerkat.Plugins.EfiBootMgr/Meerkat.Plugins.EfiBootMgr.csproj -c Release -t:InstallPlugin
```

This replaces the folder `~/.local/share/Meerkat/plugins/Meerkat.Plugins.EfiBootMgr` (below
`$XDG_DATA_HOME` where that is set, or in `-p:PluginsDirectory=…`). On Windows it is the folder
`%LOCALAPPDATA%\Meerkat\plugins\Meerkat.Plugins.EfiBootMgr`; the same command installs it from a terminal there.
Meerkat itself comes from its download for Windows.

**No approval step.** Meerkat loads plugins from that folder **without asking**. The *Plugins* page of the
settings lists the plugins that were found, says why one does not work, and can switch one off or remove it.

Plugins run inside Meerkat with all your rights, and the secret store does not separate plugins from each
other. Install only what you trust.

Restarting also needs the [helper on each machine](contrib/meerkat-boot/README.md).

## Using it

1. Enter your machines on the *Machines* page of Meerkat.
2. In the settings of the widget, tick the machines that have boot selection.
3. Open the tab *EFIBootMgr*. It reads the active entries of those machines and marks the one in use.
4. *Restart into* on another entry asks first; *Restart* restarts the machine for that one start.

At most 64 entries are shown per machine, with names cut to 80 characters. Only a number of four hex
digits ever becomes part of a command; the names are only shown.

## Settings

The widget has the id `efi`. The chosen machines are stored in the settings file of Meerkat under
`WidgetSettings.efi.MachineIds`.

## What is tested and what is not

**Since the move to Meerkat 2.0.0** only this was done: the automated tests, against the packages of nuget.org
and against the source of Meerkat, on Linux and on Windows, and a trial on a virtual X server (Xvfb with
openbox, not a real desktop): the plugin, packed as a release packs it, was loaded by Meerkat built from the
tag `v2.0.0` with an empty home folder, was listed as active on the *Plugins* page and showed its tab. Nothing
was set up there: no real machine, printer or program was reached. On Windows the automated tests passed
without a change to the plugin; it was loaded into the Windows app of Meerkat 2.7.0 and showed its tab, but `ssh.exe` of
Windows did not reach a real machine from it. **Any real use
described below was before the move**, with a build against the draft pull requests that led to Meerkat's Linux
app.

- **Automated tests** use stand-ins: a fake SSH client that only writes down the commands and answers
  with made-up output, settings kept in memory, and Avalonia without a display. They reach no machine.
  The helper script and the sudo rule have no automated test.
- **Real use**: on one computer with KDE Plasma on Wayland, with a private build of that draft with further
  changes. On one real machine the tab read the boot entries.
- **Not verified**: whether a restart into another entry was ever done from the plugin on a real machine.
  Treat restarting, the helper and the sudo rule as **untried on real hardware**. The same goes for the
  actions in the Server widget, password sign-in, `sudo-rs`, other firmware and distributions, and the
  failure messages.

## No warranty

This software comes without warranty of any kind. You use it, and the helper that runs as root, at your
own risk. See [LICENSE](LICENSE).

## License

MIT, see [LICENSE](LICENSE). Parts are derived from Meerkat; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
