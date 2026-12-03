# meerkat-boot

What a machine needs so that the EFIBootMgr widget can restart it into another UEFI boot entry. Listing the
entries needs nothing but `efibootmgr`, which runs without any rights.

`meerkat-boot XXXX` sets the entry `XXXX` as the one for the next start only (`BootNext`) and restarts
at once. The boot order stays as it is. It accepts nothing but the number of an active entry. It needs
`efibootmgr`, `grep`, `logger` and systemd.

**Not verified:** a restart through this helper has not been confirmed on real hardware. Try it the first
time with access to the console of the machine.

## What installing it grants

The rule in `meerkat-boot.sudoers` is

```
meerkat ALL=(root) NOPASSWD: /usr/local/sbin/meerkat-boot
```

- The user `meerkat` may run this one script as root, **without a password**.
- Anyone who can act as that user can therefore restart the machine at any time, with no confirmation,
  while others are working on it, into **any active boot entry**. That includes network, USB or other
  removable entries if the firmware lists them as active; whoever controls what those start controls the
  machine. Look at the output of `efibootmgr` before you install the rule.
- The rule allows any arguments, as `sudo-rs` allows no patterns there. The script checks its argument
  itself.
- Whoever can change the script has root. It and its folder must be writable by root alone. On some
  Debian-based systems `/usr/local/sbin` is writable by the group `staff`; check with
  `ls -ld /usr/local/sbin /usr/local/sbin/meerkat-boot`.

Prefer an account used for nothing else, with key sign-in.

If the restart is refused after `BootNext` was set, the script clears `BootNext` again (exit code 4). If
clearing fails too, it says so (exit code 5); `sudo efibootmgr --delete-bootnext` clears it by hand. A
restart that was accepted and gets stuck or is cancelled later is not noticed, and `BootNext` then stays set.

## Installing

Read the script, then copy this folder to the machine. The rule is written for a user named `meerkat`;
put the name Meerkat signs in with there if it is another one.

```sh
sudo install -o root -g root -m 755 meerkat-boot /usr/local/sbin/meerkat-boot
sudo visudo -cf meerkat-boot.sudoers \
  && sudo install -o root -g root -m 440 meerkat-boot.sudoers /etc/sudoers.d/meerkat-boot
```

`visudo -cf` checks the rule before it is put in place; a broken file in `/etc/sudoers.d` can lock
`sudo` out.

Check without restarting anything:

```sh
sudo -l -U meerkat        # lists /usr/local/sbin/meerkat-boot
efibootmgr                # the entries Meerkat will show
```

## Removing

```sh
sudo rm /etc/sudoers.d/meerkat-boot /usr/local/sbin/meerkat-boot
```
