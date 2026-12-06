## Design system and visual identity (the UI must look excellent)

The default Avalonia/Fluent look is **not acceptable**. Every control gets restyled so the launcher has its own identity. Before writing any UI code, work in two passes: (1) write `docs/design-plan.md` containing the tokens, layout wireframes, and principles below, adapted by you where you can do better; (2) review that plan critically, asking "would this look the same for any generic app?", revise anything generic, note what you changed and why, and only then build.

### Subject, audience, job
- **Subject:** a Minecraft launcher. **Audience:** players aged roughly 12-35, plus modders and modpack fans who manage many instances. **Primary job:** get the right instance running in two clicks, then make managing mods, servers, and skins pleasant.
- The visual vocabulary comes from the game's world: voxels and block bevels, inventory slots and the hotbar, biomes and day/night light, pixel-crisp item icons. Use that vocabulary as structure, not as wallpaper.

### Concept: "Blocky core, soft shell"
- **Game objects** (instance tiles, hotbar slots, the Play button, skin and item icons) are chunky, square-cornered, and **bevelled**: a light 2px edge on the top-left, a dark 2px edge on the bottom-right, and a pressed-in state that inverts the bevel.
- **App chrome** (settings, dialogs, lists, inputs) is calmer and softer, with consistent radii, so the blocky objects stand out as the interactive heart of the app.
- **Depth comes from bevels and tonal steps, not drop shadows.** Shadows are used only for floating layers (menus, dialogs, toasts).
- **Spend boldness in one place:** the home screen hero and the Play button are the memorable elements. Everything else stays quiet and disciplined.

### Color tokens (default theme: "Deepslate")
Define all colors as named tokens in `Colors.axaml` (never hardcode hex in views).

| Token | Value | Use |
|---|---|---|
| `Deepslate` | #1B1D27 | app background |
| `Tuff` | #252836 | panels, sidebar |
| `Cobble` | #333748 | raised surfaces, inputs, slots |
| `Bone` | #E9E6DD | primary text |
| `Ash` | #9A9DB0 | secondary text (must keep ≥4.5:1 contrast on Tuff) |
| `Amethyst` | #8F6CF2 | brand accent, selection, focus ring, links |
| `Glowstone` | #F4B942 | the Play button only, plus rare highlights |
| `Emerald` / `Redstone` / `Lapis` | #4CC38A / #E5534B / #4C8DF6 | success / error / info |

Rules: accent colors never carry meaning alone (pair with an icon or text). No gradient washes as decoration. No pure #000 or #FFF. Neutral surfaces have a faint blue-violet tint, never warm cream.

Ship these built-in themes, all token-based and defined as theme files: **Deepslate** (default), **Daylight** (light, birch and snow tones, with a deeper amethyst for contrast), **Nether** (crimson and basalt), **The End** (near-black with violet and a pale yellow-green highlight), and **Mono** (minimal, no ornament). Each theme must pass WCAG AA.

### Typography
- **Display and numbers:** *Pixelify Sans* (OFL) for large titles, instance names on the hero, and big numbers (play time, RAM). Use it only at 20px and above, since it is too hard to read small.
- **Body and UI:** *Atkinson Hyperlegible* (OFL), chosen for readability at small sizes.
- **Logs and code:** *JetBrains Mono* (OFL).
- **Bundle all fonts** in `assets/fonts/` with their licenses and load them via `FontFamily` resources. Never rely on system fonts, since Linux distros differ.
- **Scale (4 sizes of hierarchy, ratio ~1.25):** 12 / 14 / 16 / 20 / 28 / 40 px. Body is 14px, line-height 1.5. Weights: 400 body, 600 emphasis, 700 only for display.
- Use sentence case everywhere. No ALL-CAPS labels, no tracked-out eyebrow text above headings, no spaced-em-dash labels, no "→" on buttons, no middle-dot metadata strings. Keep text lines under ~75 characters.

### Layout and spacing
- **4px base grid.** Allowed spacing values: 4, 8, 12, 16, 24, 32, 48. Define them as tokens (`Space.1` … `Space.7`). No magic numbers in views.
- **Radii:** game objects 2px (squared, bevelled); inputs and buttons 8px; panels and dialogs 12px; pills and toggles full. Do not apply one radius to everything.
- **Window:** minimum 960×600, designed for 1280×760, and it must still work down to 800×520. Test at 100%, 150%, and 200% scaling.
- **Navigation:** a slim left rail (72px, icons with tooltips; expands to 240px on hover or pin) with Home, Library, Discover, Skins, Servers, and Settings, with the account chip at the bottom. Content area is left-aligned, with a max content width of 1200px.

Home screen concept (ASCII wireframe, adapt as needed):
```
┌────┬──────────────────────────────────────────────────┐
│ ▣  │  [ panorama of the selected instance's biome ]   │
│ ▤  │                                                  │
│ ◈  │   Survival 1.21.4                                │
│ ◐  │   Fabric · 47 mods · played 38 h                 │
│ ☰  │                                                  │
│    │   [  ▶ Play  ]   [ Settings ]                    │
│ ⚙  │                                                  │
│    ├──────────────────────────────────────────────────┤
│ 👤 │  [1][2][3][4][5][6][7][8][9]   ← hotbar          │
└────┴──────────────────────────────────────────────────┘
```
- **The hotbar:** pinned instances appear as 9 bevelled slots at the bottom. Keys 1-9 select them (the numbers are real shortcuts, so showing them is legitimate). The selected slot lifts 4px and gets an amethyst bevel. The hero above changes to match.
- **The hero:** a slow, subtle panorama or tinted blur of the selected instance, with its name in the display font, a short factual summary line, and the Play button. Widgets from the customization system sit below or beside the hero, and the layout editor must keep this hero as the default anchor.
- **Play button:** large, Glowstone, bevelled, dark text, with a clear state machine (Play, Preparing, Downloading with progress, Launching, Running with a Stop action). It is the only Glowstone element on screen.

### Components (restyle every control via Avalonia `ControlTheme`s)
Button (primary, secondary, ghost, danger, icon), ToggleSwitch, CheckBox, RadioButton, Slider, TextBox, ComboBox, NumericUpDown, TabControl, ListBox, TreeView, ScrollViewer (thin, auto-hiding scrollbars), ToolTip, ContextMenu, Dialog, Toast, ProgressBar, and a Tag/chip. Each needs default, hover, pressed, focused, disabled, and error states.
- Focus ring: 2px Amethyst with a 2px offset, always visible for keyboard users.
- Minimum hit target: 36×36px.
- Icons: one consistent icon set (e.g. Lucide or Phosphor, open license), 20px grid, 1.5px stroke. Never mix icon styles.
- **Pixel art stays crisp:** use `RenderOptions.BitmapInterpolationMode="None"` and integer scaling for item icons, skins, and instance icons.
- Instance tiles show the icon, name, loader, and version, with a quiet play affordance on hover. Do not turn everything into identical rounded cards. Use lists, tables, and bevelled slots where they fit the content better (mods are a table, not a card grid).

### Motion (restraint over decoration)
This overrides the more maximal animation ideas above. Default to **subtle**.
- **Presets:** Off, Subtle (default), and Lively (enables the extra effects like staggered entrances, animated backgrounds, and particles). Respect the OS reduce-motion setting by defaulting to Off.
- **Motion tokens:** durations 90 / 160 / 240 / 400ms; easings `Standard` (cubic-out), `Snap` (slight overshoot for slot selection), `Gentle` (ease-in-out). All animations use these tokens only.
- **Always animate responses to the user's own action:** press and release of bevels, selection lifts, dialogs opening, toggles switching, progress filling, list items being added or removed.
- **Do not add** entrance fades or slides to every section, or hover animations on every card. Page changes use a short 160ms cross-fade only.
- **One signature moment:** the launch sequence. When the user presses Play, the button presses in, the hero dims slightly, progress runs along the button, and on game start the launcher calmly shrinks to the tray or minimizes (per setting). Make this feel excellent.
- Everything must hold 60 FPS and pause when the window is unfocused.

### Imagery and brand
- Use `assets/logo.png` for the rail, the window icon, and the about screen; the layout must work with any square logo.
- Create **original** pixel-art panoramas, block textures, and icons (procedurally generated or hand-authored). **Do not use Mojang or Microsoft assets**, textures, fonts, or the Minecraft logo. Include a clear disclaimer in About and the README: "Pixler Launcher is not an official Minecraft product and is not approved by or associated with Mojang or Microsoft."

### Copy and microcopy
- Sentence case, plain verbs, active voice. Buttons say what happens ("Save changes", "Install 3 mods", not "Submit"). Reuse the same verb through a flow (button says "Install", toast says "Installed").
- Errors say what happened and how to fix it, never apologize, and never use vague text like "Something went wrong". Example: "Java 21 is required for this version. Pixler can download it for you."
- Empty states invite an action ("No instances yet. Create your first one.") and include the relevant button.
- All strings go through the i18n system.

### Per-screen intent (brief)
- **Home:** hero, hotbar, widgets (see above).
- **Library:** all instances; grid and list toggle, grouping, search, tags.
- **Instance detail:** tabs for Overview, Mods, Worlds, Screenshots, Logs, Settings. The console uses the mono font, with filters for level and a copy-crash-report action.
- **Discover:** Modrinth and CurseForge search with a filter sidebar, a results table with icons, and an install drawer showing dependencies.
- **Skins:** big rotating viewer, a library as a slot grid, and a model toggle.
- **Servers:** ping-status list with player counts and a quick-join action.
- **Settings:** searchable, grouped pages (General, Java, Appearance, Animations, Accounts, Plugins, Advanced), with live preview for appearance changes.
- **Style guide (dev-only page):** a component gallery showing every control in every state in every theme. Build this early and use it as the visual regression check.

### Visual quality process
- Add `Avalonia.Headless` and write a test or script that **renders screenshots of every main screen** in each built-in theme at 100% and 200% scaling into `docs/screenshots/`.
- After each UI milestone: look at the screenshots, critique them honestly (spacing, alignment, contrast, hierarchy, consistency), fix issues, and re-render before committing. Before finishing a screen, remove one decorative element.
- Quality floor: AA contrast, visible focus, keyboard-navigable, scales cleanly, no clipped text in the longest translations (test with German), and no layout shift while loading (use skeletons).
- On Linux, backdrop blur and transparency may not be available on every compositor. Provide solid-color fallbacks, and offer a setting for native versus custom window decorations (native is the default on Wayland if the custom chrome is unreliable).
