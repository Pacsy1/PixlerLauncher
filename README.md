# Pixler Launcher

Pixler Launcher is a customizable, animated, cross-platform Minecraft: Java Edition launcher built with C#/.NET and Avalonia UI.

> **Status:** early development (Milestone 1 foundation). The project is being built incrementally and each milestone is committed separately.

## Highlights (planned)

- Microsoft account authentication (device code / browser flow) with secure token storage
- Vanilla + modded instances (Fabric, Quilt, Forge, NeoForge)
- Modrinth & CurseForge browser with modpack import/export (`.mrpack`, CurseForge zips)
- Deep customization: themes, widget-based rearrangeable home layout, plugins (C#)
- Smooth, configurable animations with accessibility/reduced-motion support
- Java management (auto-download or use system Java)
- Skin viewer/changer, server list with quick-join, Discord Rich Presence
- Multi-language UI and auto-updater

## Current milestone (1): Foundation

Implemented in this commit:

- Solution skeleton with clean layering:
  - `Pixler.Core` – game/domain logic (no UI dependency)
  - `Pixler.Auth` – Microsoft/Xbox/Minecraft authentication (scaffold)
  - `Pixler.Content` – Modrinth/CurseForge/modpacks (scaffold)
  - `Pixler.Plugins.Abstractions` – plugin SDK contracts (scaffold)
  - `Pixler.Plugins` – plugin host (scaffold)
  - `Pixler.App` – Avalonia UI (MVVM)
  - `Pixler.Tests` – xUnit tests
- Avalonia desktop app shell (MVVM via CommunityToolkit.Mvvm)
- Dependency injection via `Microsoft.Extensions.DependencyInjection`
- Structured logging via Serilog (console + rolling file logs)
- OS-correct data paths with **portable mode** support
- Runtime logo loading from `assets/logo.png` (with safe embedded fallback)

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/) (latest LTS/preview available in this environment; the project targets `net10.0` and will be pinned to the latest .NET LTS for releases)
- Linux or Windows desktop environment for running the UI

## Build & run

```bash
# restore + build
dotnet build PixlerLauncher.slnx -c Debug

# run the app
dotnet run --project src/Pixler.App/Pixler.App.csproj

# run tests
dotnet test PixlerLauncher.slnx -c Debug
```

## Data locations & portable mode

Pixler stores user data in OS-correct locations:

- **Windows:** `%APPDATA%\PixlerLauncher` (config under `%APPDATA%\PixlerLauncher\config`)
- **Linux:** `$XDG_DATA_HOME/PixlerLauncher` or `~/.local/share/PixlerLauncher`  
  Config: `$XDG_CONFIG_HOME/PixlerLauncher` or `~/.config/PixlerLauncher`

### Portable mode

Portable mode keeps all data next to the executable (useful for USB drives or self-contained installs).

Enable it by either:

1. Creating an empty file named `portable.flag` next to the executable, **or**
2. Setting the environment variable `PIXLER_PORTABLE=1`

When enabled, data is stored in `./portable-data/` next to the executable.

## Branding / logo

The application loads its logo at runtime from:

```
assets/logo.png
```

(next to the executable). The same image is used as the window/taskbar icon when available.

- To replace the logo, swap `assets/logo.png` with your own PNG (keep the same name).
- If the file is missing or invalid, Pixler falls back to a built-in placeholder and **never crashes**.

The repository includes a default `assets/logo.png` used for development.

## Configuration (upcoming milestones)

These will be configurable via config file / environment variables:

- **Microsoft OAuth Client ID** (for authentication). You will need to register an Azure application (Device Code / Mobile & desktop flow) and supply the Client ID. Instructions will be added in the Auth milestone.
- **CurseForge API key** (for CurseForge content). Instructions will be added in the Content milestone.

No secrets are committed to the repository.

## Project layout

```
assets/                 Runtime assets (logo)
src/
  Pixler.Core/          Core domain/services (no UI)
  Pixler.Auth/          Authentication
  Pixler.Content/       Modrinth/CurseForge/modpacks
  Pixler.Plugins.Abstractions/  Public plugin SDK
  Pixler.Plugins/       Plugin host
  Pixler.App/           Avalonia UI app
tests/
  Pixler.Tests/         Unit tests
docs/                   Documentation (growing)
build/                  Packaging scripts (upcoming)
```

## Development notes

- Nullable reference types enabled
- MVVM with CommunityToolkit.Mvvm
- Logging via Serilog to console + rolling files (`logs/pixler-*.log`)
- Conventional Commits (`feat:`, `fix:`, `chore:`, etc.)

## Roadmap (milestones)

1. Repo init, solution skeleton, Avalonia window loading `assets/logo.png`, DI, logging. ✅ (this commit)
2. Paths/data storage, config system, portable mode.
3. Microsoft authentication and secure token storage.
4. Version manifest, download engine, vanilla launching.
5. Instances and per-instance settings, console viewer.
6. Java management (auto and system).
7. Fabric, Quilt, Forge, and NeoForge support.
8. Theming engine and built-in themes.
9. Widget-based layout system.
10. Animation system.
11. Plugin system, SDK, and sample plugin.
12. Modrinth and CurseForge browser, modpack import/export.
13. Skin viewer/changer, server list and quick-join, Discord RPC.
14. i18n, then the auto-updater.
15. Packaging for all targets, CI, docs, and polish.

## Disclaimer

Pixler Launcher is not an official Minecraft product and is not approved by or associated with Mojang or Microsoft.

## License

MIT — see [LICENSE](LICENSE).
