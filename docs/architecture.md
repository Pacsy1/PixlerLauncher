# Architecture

## Overview

Pixler Launcher is structured as a layered .NET solution:

- **Pixler.Core** – Domain logic with no UI dependency. Contains models and services for versions, instances, launching, Java, downloads, and shared abstractions.
- **Pixler.Auth** – Microsoft/Xbox/Minecraft authentication.
- **Pixler.Content** – Modrinth/CurseForge integration and modpack import/export.
- **Pixler.Plugins.Abstractions** – Public SDK/contracts for plugins.
- **Pixler.Plugins** – Plugin host (discovery, loading, isolation, lifecycle).
- **Pixler.App** – Avalonia UI application (MVVM). Composition root (DI).
- **Pixler.Tests** – Unit tests for Core/Auth/Content.

## Principles

- UI never blocks: long-running work is async and cancellable.
- Platform-specific behavior is behind abstractions with per-OS implementations.
- User data is stored in OS-correct locations; portable mode stores data next to the executable.
- Secrets (tokens) are never logged.
- Plugins run in isolated `AssemblyLoadContext`s and failures are contained.

## Data & config

See the README for data locations. Configuration is stored as JSON in the config directory.

## Logging

Serilog writes to console and rolling log files under the logs directory. The bootstrap logger starts in `Program.Main` so startup failures are captured.

## App shell

`Pixler.App` hosts the shell (`MainWindow` + `MainWindowViewModel` implementing `IShell`) and per-page view models. Pages register navigation keys, commands, and activation behavior through the page view models under `Pixler.App/ViewModels`. Runtime services (theming, shell state, toasts) live in `Pixler.App/Services`.
