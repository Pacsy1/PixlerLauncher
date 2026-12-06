# Pixler Launcher design plan

This document captures the UI plan before implementation (per `design.md`). The goal is a launcher with a clear identity: "blocky core, soft shell" — Minecraft-flavored structure without using Mojang assets.

## 1. Subject, audience, job

- **Subject:** Minecraft: Java Edition launcher.
- **Audience:** Players 12–35, including modders/modpack users managing many instances.
- **Primary job:** Launch the right instance in two clicks. Secondary: manage mods, servers, skins, and settings without friction.

## 2. Concept: "Blocky core, soft shell"

- **Game objects** (instance slots/hotbar, Play button, instance/skin icons) are chunky, square-cornered (2px radius), bevelled: light 2px top-left edge, dark 2px bottom-right edge. Pressed state inverts the bevel (sunken).
- **App chrome** (nav, panels, inputs, dialogs, settings) is calmer with consistent radii (8px inputs/buttons, 12px panels/dialogs) so blocky objects read as the interactive heart.
- **Depth:** bevels and tonal steps. Shadows only for floating layers (menus/dialogs/toasts) — and only when supported; solid fallbacks on Linux.
- **Boldness budget:** the home hero and Play button are the memorable elements. Everything else is quiet and disciplined.

### Critical review (anti-generic check)

Risk: "dark sidebar + hero card + accent button" can look like any generic dashboard. Changes made to avoid that:
- Replaced rounded "hero card" with a **full-width hero band** that feels like a game title screen, anchored by a **9-slot hotbar** (real 1-9 shortcuts). The hotbar is the signature layout element, not a card grid.
- The Play button is **bevelled and blocky** (Glowstone), not a generic pill gradient button.
- Instance selection is represented as **inventory slots** (lifted selected slot) rather than highlighted list rows.
- No gradient washes, no glassmorphism, no generic purple-on-dark SaaS palette; neutrals have a faint blue-violet tint (Deepslate family) and accents are used sparingly (Amethyst for focus/selection, Glowstone only for Play).
- Decorative elements limited: no background particles by default, no hover animations on every card, no entrance animations for every section. The one signature motion is the launch sequence.

## 3. Color tokens (Deepslate default)

All colors are named tokens in `Styles/Tokens/Colors.axaml`. No hardcoded hex in views.

| Token | Value | Use |
|---|---|---|
| `DeepslateBrush` | `#1B1D27` | app background |
| `TuffBrush` | `#252836` | panels, sidebar |
| `CobbleBrush` | `#333748` | raised surfaces, inputs, slots |
| `BoneBrush` | `#E9E6DD` | primary text |
| `AshBrush` | `#9A9DB0` | secondary text (>=4.5:1 on Tuff) |
| `AmethystBrush` | `#8F6CF2` | brand accent, selection, focus ring, links |
| `GlowstoneBrush` | `#F4B942` | Play button only + rare highlights |
| `EmeraldBrush` | `#4CC38A` | success |
| `RedstoneBrush` | `#E5534B` | error/danger |
| `LapisBrush` | `#4C8DF6` | info |

Derived tokens (also defined): `BorderSubtle`, `BorderStrong`, `BevelLight`, `BevelDark`, `SelectionBg`, `TextOnGlowstone` (`#2A1F00`/dark for contrast), `SurfaceHover`, `SurfacePressed`.

Rules:
- Accent colors never carry meaning alone (pair with icon/text).
- No gradient washes as decoration. No pure #000/#FFF.
- Neutrals keep a faint blue-violet tint.

### Built-in themes (all token-based, WCAG AA)

- **Deepslate** (default, dark): tokens as above.
- **Daylight** (light): birch/snow surfaces, dark text, deeper amethyst for contrast, Glowstone Play preserved.
- **Nether**: crimson/basalt neutrals, warm accent.
- **The End**: near-black with violet and pale yellow-green highlight.
- **Mono**: minimal, no ornament, neutral grays + single accent.

Implementation note: Milestone 1 ships Deepslate + the theme file structure; other themes are added as files in Milestone 8 but the loader/structure is designed now.

## 4. Typography

Fonts bundled in `assets/fonts/` (OFL licenses included):

- **Display/numbers:** Pixelify Sans (400/600/700) — titles, hero instance name, big numbers. Only >= 20px.
- **Body/UI:** Atkinson Hyperlegible (400/700) — default UI text.
- **Mono/logs:** JetBrains Mono (400/600).

Scale (4px-friendly, ~1.25 ratio): 12 / 14 / 16 / 20 / 28 / 40 px.
- Body 14px, line-height 1.5.
- Weights: 400 body, 600 emphasis, 700 display only.

Rules: sentence case everywhere. No ALL CAPS labels, no tracked-out eyebrows, no "→" on buttons, no middle-dot metadata strings. Max text line ~75ch.

## 5. Layout and spacing

4px base grid. Tokens: `Space.1=4, Space.2=8, Space.3=12, Space.4=16, Space.5=24, Space.6=32, Space.7=48`.

Radii tokens:
- `Radius.Game = 2` (game objects, bevelled)
- `Radius.Input = 8` (inputs/buttons)
- `Radius.Panel = 12` (panels/dialogs)
- `Radius.Pill = 999` (pills/toggles)

Window: min 960x600, designed for 1280x760, works down to 800x520. Test at 100/150/200% scaling.

Navigation: slim left rail (72px icons + tooltips; expands to 240px on hover/pin later). Items: Home, Library, Discover, Skins, Servers, Settings; account chip at bottom. Content left-aligned, max width 1200px.

### Home screen (implemented first)

```
┌────┬──────────────────────────────────────────────────┐
│ ▣  │  [ panorama / biome-tinted hero band ]           │
│ ▤  │                                                  │
│ ◈  │   Survival 1.21.4                    (display)   │
│ ◐  │   Fabric · 47 mods · played 38 h                 │
│ ☰  │                                                  │
│    │   [  ▶ Play  ]   [ Settings ]                    │
│ 👤 │                                                  │
│ ⚙  ├──────────────────────────────────────────────────┤
│    │  [1][2][3][4][5][6][7][8][9]  pinned hotbar      │
└────┴──────────────────────────────────────────────────┘
```

- Hotbar: 9 bevelled slots, pinned instances. Keys 1-9 select (real shortcuts). Selected slot lifts 4px and gets amethyst bevel. Hero updates to match.
- Hero: subtle panorama/tinted band (original/procedural, no Mojang assets), instance name in Pixelify Sans, factual summary line, Play button. Widgets sit below/beside in later milestones; hero remains anchor.
- Play button: large, Glowstone, bevelled, dark text. States: Play / Preparing / Downloading (progress) / Launching / Running (Stop). Only Glowstone element on screen.

## 6. Components (restyle via ControlThemes)

All controls get ControlThemes: Button (primary/secondary/ghost/danger/icon), ToggleSwitch, CheckBox, RadioButton, Slider, TextBox, ComboBox, NumericUpDown, TabControl, ListBox, TreeView, ScrollViewer (thin auto-hiding), ToolTip, ContextMenu, Dialog, Toast, ProgressBar, Tag/chip. States: default/hover/pressed/focused/disabled/error.

- Focus ring: 2px Amethyst, 2px offset, always visible for keyboard.
- Min hit target 36x36px.
- Icons: one consistent set (Lucide/Phosphor, 20px, 1.5px stroke) — to be added as SVG path resources; no mixed styles.
- Pixel art crisp: `RenderOptions.BitmapInterpolationMode="None"` for item/skin/instance icons.

## 7. Motion

Defaults to Subtle. Presets: Off / Subtle (default) / Lively. Respect OS reduce-motion (default Off when set).

Tokens: durations 90/160/240/400ms; easings Standard (cubic-out), Snap (slight overshoot for slot), Gentle (ease-in-out).

Animate: press/release bevels, selection lifts, dialogs, toggles, progress fill, list add/remove. Page changes: 160ms cross-fade only.
Do not animate: entrance fades/slides for every section, hover on every card.

Signature moment: launch sequence (button presses in, hero dims slightly, progress runs along button, on start launcher minimizes to tray or minimizes per setting).

60 FPS, pause when unfocused.

## 8. Imagery and brand

- Use `assets/logo.png` for rail/window icon/about; layout works with any square logo.
- Original pixel-art/procedural panoramas & icons only. No Mojang/Microsoft assets/textures/fonts/logo.
- Disclaimer in About and README: "Pixler Launcher is not an official Minecraft product and is not approved by or associated with Mojang or Microsoft."

## 9. Copy

Sentence case, plain verbs, active voice. Specific error messages with fix. Empty states invite action. All strings through i18n system (keys from the start).

## 10. Per-screen intent

- **Home:** hero + hotbar + widgets (hero anchor).
- **Library:** all instances; grid/list toggle, grouping, search, tags.
- **Instance detail:** Overview/Mods/Worlds/Screenshots/Logs/Settings tabs.
- **Discover:** Modrinth/CurseForge search, filter sidebar, results table, install drawer.
- **Skins:** big rotating viewer, slot-grid library, model toggle.
- **Servers:** ping-status list, player counts, quick-join.
- **Settings:** searchable grouped pages with live preview for appearance.
- **Style guide (dev-only):** component gallery for visual regression.

## 11. Implementation notes / decisions

- The existing generic Milestone 1 shell is replaced by the Deepslate-themed shell/home layout in this pass. This is intentional to satisfy `design.md`.
- Fluent2Theme base is kept for control template scaffolding but overridden heavily by our tokens/ControlThemes.
- Linux: no backdrop blur dependency; solid colors. Native window decorations default (can be made configurable later).
- Screenshot render test (Avalonia.Headless) added as a follow-up test harness once screens exist; `docs/screenshots/` is created now.
