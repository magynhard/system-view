# Contributing

## Development setup

Building from source requires the **.NET 10 SDK**, GTK **4.12+**,
libadwaita **1.5+**, `glib-compile-resources`, GNU `gettext`, and desktop
metadata validators (`appstreamcli`, `desktop-file-validate`).

On Arch Linux / Manjaro:

```sh
sudo pacman -S --needed dotnet-sdk gtk4 libadwaita gettext hwdata \
  appstream desktop-file-utils
```

On Debian / Ubuntu 24.04 or newer:

```sh
sudo apt install libgtk-4-1 libadwaita-1-0 libglib2.0-dev-bin gettext \
  pci.ids appstream desktop-file-utils
```

Install the .NET 10 SDK separately if your distribution does not package it.
Then run:

```sh
make setup
make run
```

`make setup` restores NuGet packages. `make build` builds the solution,
`make publish` creates a standalone self-contained single-file binary at
`bin/system-view`, and `make install PREFIX="$HOME/.local"` installs it for
your user.

To start the application in English regardless of the system language:

```sh
SYSTEM_VIEW_LANGUAGE=en ./bin/system-view
```

To test the missing optional software notice and its details dialog:

```sh
SYSTEM_VIEW_TEST_MISSING_TOOLS=1 ./bin/system-view
```

This simulates missing optional tools and libraries for both the notice and the
affected features. Other hardware discovery remains available.

## Building packages

See the [packaging guide](doc/packaging.md) for building and testing AppImage
and Flatpak packages, publishing GitHub releases, and maintaining the signed
Flatpak repository.

## Checks

```sh
make test
make test-packaging
dotnet format SystemView.sln --verify-no-changes
make validate-metadata
python3 scripts/packaging.py verify
make build
make test-ui
git diff --check
```

The UI tests require Xvfb, `xvfb-run` and `dbus-run-session` and save screenshots
under `build/`. Translation catalogs are in `po/`; run `make generate_locales`
after changing translatable messages.
