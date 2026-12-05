# System View

C# (.NET 10) + GTK4/libadwaita hardware and system overview for Linux (ported
from the legacy Crystal codebase preserved on `legacy-cr`). Use English for
code, documentation, release notes and commit messages. Use conventional
commits. Default branch: `master`. Application ID: `de.magynhard.SystemView`.

## Architecture & Development

- `src/SystemView.Core/`: GTK-free domain models, read-only Linux discovery,
  CLI, export, i18n and updater. May reference `GirCore.Gio-2.0` (GLib/GIO
  D-Bus and desktop app info) but MUST NEVER reference `GirCore.Gtk-4.0` or
  `GirCore.Adw-1`, so headless CLI and unit tests work without a display server.
  - `Models/`: immutable C# records for snapshots, hardware and peripherals.
  - `Discovery/LinuxFiles.cs`: injectable read-only filesystem abstraction so
    discovery stays deterministic and testable without depending on developer
    hardware.
  - `Discovery/Inventory.cs`: OS, kernel (`uname`), CPU, mainboard, GPUs,
    drives, memory, power and runtime discovery. Installed RAM comes from
    complete cached udev module sizes, never rounded `MemTotal` or maximum
    array capacity. Deduplicate shared CPU caches across SMT.
  - `Discovery/Peripherals.cs`: monitor EDID, ALSA audio, input-device, sensor
    and video-capture metadata.
  - `Discovery/DisplayConfig.cs`: bounded read-only GNOME display state,
    numbering and primary/current-mode matching; keep preferred EDID timings
    separate.
  - `Discovery/GraphicsDiagnostics.cs`: bounded optional unprivileged graphics
    queries; verify PCI attribution, never confuse loader and physical-device
    API versions.
  - `Discovery/SubprocessRunner.cs`: bounded `System.Diagnostics.Process`
    execution with timeouts and `CancellationToken` support.
  - `Discovery/Firmware.cs`: fixed authorized `dmidecode --type 4,17` query
    via `pkexec` and CPU/RAM result parser.
  - `Discovery/RamIdentifiers.cs`, `data/ram-identifiers.json`: embedded RAM
    prefix mapping; retain only manufacturer and series, without inferring
    module generation/type.
  - `Discovery/DesktopEnvironment.cs`: active desktop identity and bounded
    GNOME Shell version query.
  - `Discovery/NetworkDiscovery.cs`: physical LAN/Wi-Fi links, bounded
    read-only NetworkManager and BlueZ queries via `Gio.DBusConnection`; keep
    IP/DNS/DHCP scoped to each interface. Never scan, connect or modify
    settings. Do not infer Bluetooth bitrate from a version number.
  - `Discovery/PrinterDiscovery.cs`: CUPS discovery via `NativeLibrary.TryLoad`
    on `libcups.so.2` inside an isolated bounded helper subprocess
    (`--system-view-list-printers`), never directly inside the GTK process.
  - `I18n/I18n.cs`: gettext integration via `[LibraryImport]` against
    `libc`/`libintl` (`setlocale`, `bindtextdomain`, `bind_textdomain_codeset`,
    `dgettext`) with `%{name}` placeholder formatting compatible with all
    existing `.po` files in `po/LINGUAS`.
  - `Json/SystemViewJsonContext.cs`: `System.Text.Json` source generator
    context (`[JsonSerializable]`) for all JSON serialization/deserialization.
  - `Updater/`: runtime detection (`AppImage`, `Flatpak`, `Native`), 24-hour
    startup cooldown (`UpdateState`), GitHub Releases API check and streaming
    downloads via `.NET HttpClient`, `SHA256` verification, atomic `$APPIMAGE`
    replacement (in-process or via `pkexec`), relaunch, and host GNOME Software
    / Discover detection for Flatpak builds.
- `src/SystemView/`: native GTK4/libadwaita GUI and application entry point.
  - `Program.cs`: entry dispatcher (CUPS helper mode, non-root GUI guard, CLI).
  - `Metadata.cs`: application identity, version and embedded GResource loader.
  - `App.cs`: `Adw.Application` setup, icon theme resource path and window
    activation; exercised directly in UI smoke tests.
  - `MainWindow.cs`, `Sections/`, `Widgets/`: imperative GTK4/libadwaita UI
    modularized by section, responsive `Adw.OverlaySplitView` with breakpoint,
    asynchronous discovery and periodic live refresh.
- `tests/SystemView.Tests/`: deterministic xUnit tests; never depend on the
  developer's hardware.
- `tests/SystemView.SmokeTests/`: Xvfb GTK4 navigation, layout, screenshot and
  refresh checks plus a real child-process discovery smoke test while the GTK
  main loop is running.

Keep discovery asynchronous on background threads (`Task.Run`) and marshal all
GTK updates back to the GTK main thread via `GLib.Functions.IdleAdd`. Refresh
preserves the current page. Missing hardware information must not prevent other
sections from loading. Show hardware facts in the UI without data-source rows
or implementation notes such as where values were read or how shared caches are
counted.

Bundle all application icons as embedded GResource resources with
application-specific names (`data/system-view.gresource.xml`). Do not reference
icons from the host system's icon theme or external resources; icon appearance
must remain consistent across devices.

CPU and RAM share one unlock state for the lifetime of the window. Present
locked fields blank and disabled, using a pinned `Adw.Banner` with a primary
Unlock button; do not request authorization again on page changes or refresh.
The user-authorized additional-details action may run only the fixed read-only
`dmidecode --type 4,17` command via `pkexec`. Use numeric type IDs; combined
keyword names are not accepted by `dmidecode`. Keep the GUI unprivileged, make
authorization explicit, cancel on close/timeout and never accept arbitrary
commands or arguments. Do not read raw devices or perform mutating actions.

Keep translatable UI messages translated in every language in `po/LINGUAS`; run
`make generate_locales` after changing messages. `Directory.Build.props`
(`<Version>`) is the version source; keep the newest AppStream release in
`data/de.magynhard.SystemView.metainfo.xml` synchronized. Use English source
strings.

Relevant checks:

```sh
make build
make test
make test-packaging
make test-ui
make validate-metadata
python3 scripts/packaging.py verify
dotnet format SystemView.sln --verify-no-changes
git diff --check
```

Run `make test-ui` after UI changes; it generates screenshots under `build/`.

Packaging (`scripts/packaging.py`, `packaging/sources.json`,
`.github/workflows/linux-packages.yml`) uses SHA-256-pinned .NET 10 SDK
tarballs and NuGet packages for offline AppImage and Flatpak builds. Never
create tags, GitHub releases, or Flatpak repository publications unless
explicitly requested.

## GTK4 & Gir.Core Binding Conventions (Mandatory)

### Strictly GTK4 + latest Gir.Core — NEVER GTK3 / GtkSharp

- **ALWAYS** use the latest stable **`GirCore.Adw-1`** NuGet package (and its
  transitive `GirCore.Gtk-4.0`, `GirCore.Gio-2.0`, `GirCore.Gdk-4.0`,
  `GirCore.GLib-2.0` packages) targeting GTK4 and libadwaita 1.
- **NEVER** install, reference, or import legacy GTK3 or **GtkSharp** packages
  (`GtkSharp`, `GdkSharp`, `GLibSharp`, `AtkSharp`, `PangoSharp`, `CairoSharp`)
  or use GTK3-era APIs (`PackStart`, `PackEnd`, `Add`, `ShowAll`,
  `MessageDialog`, `Dialog.Run`, `Application.Invoke`).
- Target classic `.NET 10` (`net10.0`) without NativeAOT (`PublishAot` is not
  used).

### Golden rule for Gir.Core API lookups: do not guess

Gir.Core C# bindings map GObject APIs with specific method names, `New(...)`
factories, properties and typed `On...` events. Never guess method names from
C, Python, Crystal or GtkSharp. Inspect the actual exported types and member
signatures in the installed Gir.Core assemblies under
`~/.nuget/packages/gircore.*/0.8.1/lib/net10.0/*.dll` (for example via a quick
reflection lookup against `Adw-1.dll`, `Gtk-4.0.dll`, `Gio-2.0.dll` or
`GLib-2.0.dll`) before making fixes.

### Required conventions

1. **GTK4 + libadwaita only:** Use `box.Append(widget)`,
   `window.SetContent(widget)`, `container.SetChild(widget)` / `Child`
   properties, and `Adw.AlertDialog` instead of deprecated GTK3 APIs.
2. **Typed Gir.Core events:** Subscribe to generated C# events such as
   `app.OnActivate += ...`, `button.OnClicked += ...`,
   `listBox.OnRowSelected += ...`, `window.OnCloseRequest += ...`.
3. **Imperative UI construction:** Build widgets imperatively in modular C#
   classes under `src/SystemView/Sections/` and `src/SystemView/Widgets/`.
4. **Thread safety:** GTK4 is not thread-safe. Never touch widgets from
   `Task.Run` or thread-pool callbacks. Marshal every UI update back to the GTK
   main loop with `GLib.Functions.IdleAdd`:
   ```csharp
   GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
   {
       label.SetText(result);
       return false;
   });
   ```
5. **Compile-check after every edit:** Run `dotnet build` after every code
   change and read the full compiler diagnostics before making the next fix.
6. **Linux pseudo-files & native env vars:** Never use `File.ReadAllBytes` on
   `/sys/` or `/proc/` files (Linux reports `st_size=4096` even for shorter
   values, causing `EndOfStreamException` in .NET); read sequentially via
   `FileStream.CopyTo(MemoryStream)` as in `LinuxFiles`. Keep `GirCoreInit`
   (`GLib`/`GObject`/`Gio.Module.Initialize()`) in `SystemView.Core` so
   headless CLI and unit tests always resolve GLib/GIO shared libraries. When a
   native library (`libintl`/`libgio`) must observe an updated environment
   variable in-process, call libc `setenv(3)` in addition to
   `Environment.SetEnvironmentVariable`.
