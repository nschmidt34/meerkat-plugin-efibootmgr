# Notes for coding assistants

This project is a plugin for [Meerkat](https://github.com/dominique-boerner/meerkat) 2.x on Linux and
Windows, from one code base. Its automated tests pass on both; claim no more than that without having run
it there. Meerkat loads the assembly from its plugins folder; every public class in it that implements
`IOverlayWidget` becomes a widget. The contracts come as the packages `DominiqueBoerner.Meerkat.*` from
nuget.org, or from the source tree named by `MeerkatSource`; read their types instead of guessing them, and
`docs/building-widgets.md` of Meerkat for how they are meant to be used. See [README.md](README.md) for building and installing.
`Meerkat.Plugins.EfiBootMgr/Meerkat.Plugins.EfiBootMgr.xml` is what the plugin says about itself and its
entry in the registry of Meerkat: keep it true. `Version` in the project is what a release tag `v…` has to
name, see `.github/workflows/release.yml`.

## Commands

- `dotnet test Meerkat.Plugins.EfiBootMgr.slnx -c Release` runs the tests. They need no display and
  reach no machine.
- `dotnet build Meerkat.Plugins.EfiBootMgr/Meerkat.Plugins.EfiBootMgr.csproj -c Release -t:InstallPlugin`
  installs the plugin for the user. Do not run it, and do not end Meerkat, without being asked.

## Rules

- **One code base for Linux and Windows.** No `#if`; where the systems differ, ask `OperatingSystem.IsWindows()`
  at run time. Keep tests free of what only one system has. The plugin itself starts no program and reads no
  path of this computer: it talks SSH through the contracts of Meerkat, and what is specific to Linux runs on
  the machines it restarts.
- Only a number of four hex digits ever becomes part of a command sent to a machine; entry names are
  text from elsewhere, to be shown and never to be run. Host keys are checked strictly.
- Nothing restarts without a confirmation of the user. Never run `meerkat-boot` or anything else that
  changes a real machine while developing; test with the fake SSH client.
- The helper in `contrib/meerkat-boot` runs as root: it checks its argument itself.
- Do not change the id of the widget (`efi`) or of its machine action (`restart-into`).
- Meerkat creates the widget with the services of its shell: keep one public constructor that asks for
  those only.
- Meerkat brings the contracts, Avalonia and the toolkit; they are built against, not copied. Keep the
  output to what the plugin alone needs, and keep it the same for the same sources. Never write into the folder
  of the plugin.
