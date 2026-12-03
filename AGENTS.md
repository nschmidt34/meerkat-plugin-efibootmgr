# Notes for coding assistants

This project is a plugin for [Meerkat](https://github.com/dominique-boerner/meerkat) on Linux. Meerkat
loads the assembly from its plugins folder; every public class in it that implements `IOverlayWidget`
becomes a widget. The contracts come from the source tree of Meerkat named by `MeerkatSource`; for now
that is the branch `pr/10-machine-menu-entries-v2` of https://github.com/nschmidt34/meerkat (draft pull
requests #50 and #60 of the upstream repository, not merged). Read its types instead of guessing them,
and `docs/building-widgets.md` there for how they are meant to be used. See [README.md](README.md) for
building and installing.

## Commands

- `dotnet test Meerkat.Plugins.EfiBootMgr.slnx -c Release` runs the tests. They need no display and
  reach no machine.
- `dotnet build Meerkat.Plugins.EfiBootMgr/Meerkat.Plugins.EfiBootMgr.csproj -c Release -t:InstallPlugin`
  installs the plugin for the user. Do not run it, and do not end Meerkat, without being asked.

## Rules

- Only a number of four hex digits ever becomes part of a command sent to a machine; entry names are
  text from elsewhere, to be shown and never to be run. Host keys are checked strictly.
- Nothing restarts without a confirmation of the user. Never run `meerkat-boot` or anything else that
  changes a real machine while developing; test with the fake SSH client.
- The helper in `contrib/meerkat-boot` runs as root: it checks its argument itself.
- Do not change the id of the widget (`efi`) or of its machine action (`restart-into`).
- Meerkat creates the widget with the services of its shell: keep one public constructor that asks for
  those only.
- Meerkat brings the contracts, Avalonia and the toolkit; they are built against, not copied. Keep the
  output to what the plugin alone needs, and keep it the same for the same sources: users approve exactly
  these files. Never write into the folder of the plugin.
