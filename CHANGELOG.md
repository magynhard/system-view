# Changelog

## 0.5.1 - 2026-12-08

- **Automatic `system-view` CLI command for Flatpak & AppImage:** Automatically sets up and keeps `~/.local/bin/system-view` up to date on launch (without overwriting unmanaged files), adds a **CLI Command…** dialog in the main menu to manage user-level or system-wide (`/usr/local/bin/system-view` via `pkexec`) installation and opt-out removal, adds `--cli-command [--install [--system] | --remove] [--format=text|json]`, grants `--filesystem=~/.local/bin:create` in the Flatpak manifest, and translates all new strings across all 44 languages.

## 0.5.0 - 2026-12-05

- Port System View from Crystal to C# (.NET 10) using the latest Gir.Core GTK4 and libadwaita bindings while keeping full Linux hardware discovery, CLI, export, updater, and localization parity.

## 0.4.7 - 2026-12-03

- Fix AppImage builds overriding host GSettings schema defaults (such as distro window `button-layout` overrides for minimize/maximize/close buttons) by removing `GSETTINGS_SCHEMA_DIR` and keeping `$APPDIR/usr/share` as a fallback at the end of `XDG_DATA_DIRS`.

## 0.4.6 - 2026-12-02

- Add an in-app AppImage updater with daily background checks, an unobtrusive update banner, release notes dialog, mandatory SHA-256 verification, atomic in-place replacement (with `pkexec` fallback), and one-click restart.
- Add **Check for Updates** to the main menu (opening GNOME Software or KDE Discover directly on System View's page in Flatpak builds, or checking GitHub Releases in AppImage and native builds) plus `--check-update` and `--self-update` CLI options.
- Move the view refresh action into a dedicated header bar icon button.
- Speed up Flatpak repository publication with parallel HTTP/1.1 Keep-Alive SHA-256 verification and FTPS directory caching, and fetch `gettext.cr` from its GitHub mirror.

## 0.4.5 - 2026-11-29

- Add `--help`, `--version`, and headless `--summary` and `--details` reports in plain text or JSON.
- Keep device and network identifiers out of CLI reports unless explicitly requested. Include available CPU and memory firmware data in privileged detail reports.
- Use the same plain-text layout in the graphical copy actions and include unlocked hardware values in the copied detail report.

## 0.4.4 - 2026-11-27

- Group the sidebar into Hardware, Peripherals, and System, and rename Video to Cameras.
- Reorder the hardware summary and align content widths across detail pages.
- Clarify how to install and update System View from the signed Flatpak repository or standalone downloads.

## 0.4.3 - 2026-11-25

- Document how to install System View from the signed Flatpak repository.

## 0.4.2 - 2026-11-24

- Publish the signed Flatpak update repository under its own `/system-view/` path.
- Keep the AppImage and standalone Flatpak bundles available as direct downloads.

## 0.4.1 - 2026-11-24

- Add a signed Flatpak repository for updates through compatible software managers.
- Keep standalone Flatpak bundles and the AppImage available as direct downloads.

## 0.4.0 - 2026-11-22

- Bundle application icons for a consistent appearance across systems.
- Publish standalone Flatpak bundles for ARM64 as well as x86_64.

## 0.3.4 - 2026-11-20

- Improve repeated Disk View launches from the AppImage.
- Show the Disk View shortcut in Flatpak when its host desktop entry is available.

## 0.3.3 - 2026-11-20

- Add interface translations for 42 additional languages and localize the application metadata.
- Avoid passing System View's AppImage library and GTK paths when opening Disk View.
- Expand the README with user-facing installation and usage information.

## 0.3.2 - 2026-11-19

- Enable the authorized processor and memory details query in Flatpak using host-installed tools.
- Place custom hardware icons in the icon theme so they follow the active appearance.

## 0.3.1 - 2026-11-19

- Include OpenGL and Vulkan diagnostic tools in the Flatpak package.
- Make XWayland available for OpenGL diagnostics in Wayland sessions.
- Recognize identical duplicate Vulkan device reports when a device UUID is available.
- Add a screenshot to the AppStream metadata and clarify Flatpak installation.
- Highlight the AppImage and Flatpak downloads in the README.

## 0.3.0 - 2026-11-19

- Show missing software and installation guidance on the summary and affected
  pages, with distribution-specific package suggestions.
- Add package guidance for Arch, Debian, Ubuntu, Fedora, openSUSE and NixOS.
- Hide GNOME Settings shortcuts when the settings service is unavailable.
- Add a Disk View shortcut on the Drives page when its desktop entry is available.
- Support NixOS paths for the optional processor and memory details action.
- Document runtime requirements and move development instructions to CONTRIBUTING.md.

## 0.2.0 - 2026-11-18

- Expand the hardware overview with monitors, audio, video, input devices,
  network, Bluetooth, printers, power supplies and sensors.
- Show available live CPU and GPU readings, memory usage, battery status and
  sensor values, with manual refresh for hardware changes.
- Add drive health, boot security, runtime environment and detailed graphics
  information where reported by the system.
- Open relevant GNOME Settings panels from hardware and system sections.
- Add optional authorization for additional processor and memory details on
  native and AppImage installations.
- Improve adaptive layouts, navigation and clipboard exports, and add an option
  to start the application in English.
- Publish the first AppImage and standalone Flatpak packages.

## 0.1.0 - 2026-11-16

- Add a system overview with processor, mainboard, graphics, RAM and drive models.
- Add adaptive sidebar navigation and six initial hardware/system detail pages.
- Read Linux system information asynchronously without administrator privileges.
- Add English/German localization and a custom GNOME-style application icon.
- Adopt Disk View's pinned AppImage/Flatpak packaging and GitHub release workflow.
