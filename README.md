# Pixler Launcher

Pixler Launcher is a customizable, animated, cross-platform Minecraft: Java Edition launcher built with C#/.NET and Avalonia UI.

> **Status:** early development. The project is being built incrementally and each milestone is committed separately.

## Highlights

- **Done:** foundation, design system ("Dusk glass"), shell, instances, Microsoft auth, content browsing, launch pipeline, Java management, theming, skins, servers, settings.
- **Planned:** widget-based rearrangeable home layout, plugins (C#), Discord Rich Presence, multi-language UI, auto-updater, full packaging/CI.

## Current implementation state

Implemented so far (commit-by-commit milestones):

- Solution skeleton with clean layering: `Pixler.Core`, `Pixler.Auth`, `Pixler.Content`, `Pixler.Plugins.*`, `Pixler.App`, `Pixler.Tests`.
- Avalonia app shell (MVVM via CommunityToolkit.Mvvm) with floating island rail, bottom instance dock, top bar, command palette (Ctrl+K), toasts, onboarding, dynamic theming.
- Runtime logo loading from `assets/logo.png` (with safe embedded fallback).
- OS-correct data paths with portable mode support.
- Structured logging via Serilog (console + rolling file logs).
- Microsoft account authentication: device code flow, token persistence, offline profiles, active-account switching.
- Content: Modrinth + CurseForge search, version selection, install into instances (`.mrpack` / zip mod installs).
- Launch pipeline: version manifest, library/native downloads, JVM argument build, Java auto-download, vanilla/Fabric/Quilt launching (Forge/NeoForge rejected with a clear message).

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/)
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

## Microsoft authentication setup

Pixler uses the OAuth2 device code flow against the Microsoft identity platform.

1. Register an application in the [Azure portal](https://portal.azure.com/) → **App registrations** → **New registration**.
2. Choose the **Device code flow** (or "Mobile and desktop applications" platform) and add a redirect/redirect URI such as `http://localhost` if required by your registration type.
3. Copy the **Application (client) ID**.
4. Provide it to Pixler either:
   - through the Accounts screen in the app (validated as a GUID), or
   - via the `PIXLER_MS_CLIENT_ID` environment variable, or
   - in the config file under `auth.microsoftClientId`.

Without a client ID the app shows the device-code screen only after one is configured; offline profiles can be used immediately.

## CurseForge API key setup

Pixler talks to CurseForge's API for the CurseForge source. A free API key is required:

1. Create a key on the [CurseForge developer portal](https://www.curseforge.com/developers).
2. Set it in the Pixler config file under `network.curseForgeApiKey`, or add it from the **Discover** screen when CurseForge search is used.

Modrinth needs no key.

## Content sources & supported loaders

- **Modrinth** – default content source, no API key required.
- **CurseForge** – requires a user-supplied API key; search shows a setup prompt when missing.
- **Modpacks** – imported via Modrinth `.mrpack` or CurseForge zip; install progress is reported.

Launch support:

- Vanilla, Fabric, Quilt (Fabric-family loaders).
- Forge / NeoForge: intentionally unsupported at runtime; Pixler reports a clear error instead of launching unmodified.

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

## Configuration

Runtime settings live in the OS-correct config file (`config.json`) and can be overridden with environment variables:

- `PIXLER_MS_CLIENT_ID` – Microsoft OAuth client ID.
- `PIXLER_PORTABLE` – portable mode flag.
- `PIXLER_START_PAGE` – page to open after startup (used for development/testing).

See `src/Pixler.Core/Config` for the full settings model.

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
docs/                   Documentation (design-plan, architecture)
build/                  Packaging scripts (upcoming)
```

## Development notes

- Nullable reference types enabled
- MVVM with CommunityToolkit.Mvvm
- Logging via Serilog to console + rolling files (`logs/pixler-*.log`)
- Conventional Commits (`feat:`, `fix:`, `chore:`, etc.)

## Roadmap (milestones)

1. Repo init, solution skeleton, Avalonia window loading `assets/logo.png`, DI, logging. ✅
2. Paths/data storage, config system, portable mode. ✅
3. Microsoft authentication and secure token storage. ✅
4. Version manifest, download engine, vanilla launching. ✅
5. Instances and per-instance settings, console viewer. ✅ (launch + instance management in shell)
6. Java management (auto and system). ✅
7. Fabric, Quilt, Forge, and NeoForge support. ⚠️ (Vanilla/Fabric/Quilt shipped; Forge/NeoForge rejected at runtime)
8. Theming engine and built-in themes. ✅
9. Widget-based layout system. ⬜
10. Animation system. ✅ (basic presets)
11. Plugin system, SDK, and sample plugin. ⬜
12. Modrinth and CurseForge browser, modpack import/export. ✅ (search + install shipped; key required for CurseForge)
13. Skin viewer/changer, server list and quick-join, Discord RPC. ⬜
14. i18n, then the auto-updater. ⬜
15. Packaging for all targets, CI, docs, and polish. ⬜

## Disclaimer

Pixler Launcher is not an official Minecraft product and is not approved by or associated with Mojang or Microsoft.

## License

MIT — see [LICENSE](LICENSE).
