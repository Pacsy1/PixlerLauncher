## Design system and visual identity (smooth, modern, rounded)

The default Avalonia/Fluent look is **not acceptable**. Every control is restyled. Target feel: a premium desktop app with soft layered surfaces, generous rounded corners, ambient color, and fluid motion. Quality references: Spotify desktop, Arc browser, Raycast, Linear, Apple Music, the Modrinth App.

**Process:** before any UI code, write `docs/design-plan.md` (tokens, wireframes, principles), critique it ("would this look the same for any generic app?"), revise, then build. Review headless screenshots of every screen before each UI commit.

### Concept: "Dusk glass"
- The app sits on an **ambient backdrop**: the selected instance's artwork, heavily blurred, darkened, and color-graded. Everything else floats above it as **soft translucent rounded surfaces**.
- **The UI tints itself to the selected instance.** The accent color, glow, and backdrop are derived from the instance's icon/panorama, so switching instances subtly recolors the whole app (morphing over 500ms). This is the one memorable idea; keep everything else calm.
- Content is organized into **floating islands**, not a flat full-bleed layout: a floating rail on the left, a floating dock at the bottom, and generous breathing room around everything.
- Avoid the generic "grid of identical cards with the same shadow" look. Use hierarchy: one big hero, a few featured items, and lists and tables where content is dense.

### Color tokens
All colors are named tokens in `Colors.axaml`. Never hardcode hex in views. Surfaces are **white/black overlays with alpha** over the ambient backdrop, so they adapt to any tint.

**Dark (default theme "Midnight"):**

| Token | Value | Use |
|---|---|---|
| `Base` | #0D0F16 | window fallback behind the backdrop |
| `Surface1` | white @ 6% | islands, panels |
| `Surface2` | white @ 9% | cards, inputs, list rows on hover |
| `Surface3` | white @ 14% | pressed, selected, raised chips |
| `Stroke` | white @ 10% (top edge 16%) | 1px borders |
| `TextPrimary` | #F4F5FA | main text |
| `TextSecondary` | white @ 64% | secondary text |
| `TextTertiary` | white @ 42% | hints (only for non-essential text) |
| `Accent` | dynamic; fallback Iris #7C6CFF | primary actions, selection, focus |
| `Success` / `Warning` / `Danger` / `Info` | #3DD6A0 / #FFB454 / #FF6B7A / #5AB0FF | status |

**Accent derivation:** extract the dominant vibrant color from the instance art (downsample to ~64px, median-cut or k-means), convert to OKLCH, clamp lightness and chroma so it keeps **≥4.5:1 contrast for text on it and ≥3:1 against surfaces**, and derive `AccentHover`, `AccentPressed`, `AccentSoft` (accent @ 18%), and `AccentGlow` (accent @ 40%). Add an "Ambient color" setting: Auto (from instance), Fixed accent, or Off.

**Built-in themes (all token-based, all WCAG AA):** Midnight (default), Cloud (light: base #F2F3F8, white surfaces @ 70%, text #12141C, deeper accent), Aurora (deep teal and green ambient), Ember (warm dark), and Mono (no ambient color, neutral grays).

No cream/terracotta palettes, no acid-green-on-black, no decorative gradient washes. Gradients are used only for the ambient backdrop and the Play button's subtle sheen.

### Shape: rounded, concentric, consistent
- **Radii tokens:** `Radius.Window` 20, `Radius.Island` 24, `Radius.Card` 18, `Radius.Control` 12 (buttons, inputs), `Radius.Small` 8 (chips inside controls, tooltips), `Radius.Pill` full (primary Play button, toggles, tags, dock).
- **Concentric rule:** an inner element's radius = its container's radius minus the padding between them (e.g. a 24px island with 8px padding holds items with 16px radius). This is what makes nested rounding look smooth instead of off.
- Instance and app icons use a rounded-square mask with a radius of about 22% of the icon size.
- Pixel-art icons keep `BitmapInterpolationMode="None"` with integer scaling inside their rounded mask, so they stay crisp.

### Surfaces and depth (cross-platform "glass")
True backdrop blur is not reliably available across Linux compositors, so **do not depend on it**.
- **Fake glass recipe:** the backdrop bitmap is blurred **once on the CPU** (render at ~480×270, blur, cache per instance, scale up), never per frame. Islands are `Surface1` fill, a 1px `Stroke` border using a vertical gradient (lighter at the top edge, fainter at the bottom), a faint top inner highlight, and a soft shadow.
- Optional enhancements where available: Mica/Acrylic on Windows 11 via `TransparencyLevelHint`, behind a setting, with solid fallbacks otherwise.
- **Elevation tokens (soft, layered, slightly tinted, never harsh grey):**
  - `Elev1`: 0 1 2 rgba(0,0,0,.20) + 0 4 14 rgba(0,0,0,.18)
  - `Elev2`: 0 8 28 rgba(0,0,0,.28) (dialogs, menus)
  - `Elev3`: 0 18 50 rgba(0,0,0,.38) (floating dock, toasts)
  - `GlowAccent`: 0 8 32 AccentGlow (Play button only)
- Add very subtle noise (2-3% opacity) over the backdrop to prevent gradient banding.

### Typography
- **One family: Plus Jakarta Sans** (OFL, variable) for everything: 800 for display, 600 for emphasis, 400 for body. **JetBrains Mono** for logs and code. Bundle both under `assets/fonts/` with licenses; never rely on system fonts.
- **Scale:** 12 / 13 / 14 / 16 / 20 / 28 / 40 / 56. Body 14px at line-height 1.5; the hero instance name is 40-56px, weight 800, letter-spacing -2%. Keep lines under ~75 characters.
- Sentence case everywhere. No ALL-CAPS labels, no tracked-out eyebrow text, no "→" on buttons, no middle-dot strings, no spaced-em-dash labels.

### Layout and spacing
- **4px grid.** Spacing tokens: 4, 8, 12, 16, 24, 32, 48, 64. Island padding 16-24; gaps between islands 12; outer window margin 12. Be generous: when in doubt, add space.
- **Window:** minimum 960×600, designed for 1280×760, usable at 800×520, and tested at 100/150/200% scaling. Custom chrome with a transparent rounded window where supported; otherwise native decorations (a setting, with native as the default on Wayland if the custom chrome is unreliable).
- **Left rail (floating island):** 64px wide, icon-only, `Radius.Island`, icons with tooltips; expands to 220px with labels on hover or pin. Destinations: Home, Library, Discover, Skins, Servers, Settings. A **selection pill slides between items** with a spring animation. The account avatar sits at the bottom of the rail.
- **Top area:** no heavy title bar. A draggable transparent strip holds the window controls (right) and a global search/command bar (center, opens with Ctrl+K).
- **Bottom dock (floating pill):** pinned instances as rounded-square icons. Hover magnifies neighbors slightly (dock-style), keys 1-9 select, the selected one shows an accent underline dot. Plus a "+" button to create an instance.

Home wireframe:
```
╭──╮  ╭─────────────────────────────────────────────────╮
│▣ │  │  (blurred ambient art of selected instance)     │
│▤ │  │                                                 │
│◈ │  │   Survival 1.21.4                               │
│◐ │  │   Fabric, 47 mods, 38 hours played              │
│☰ │  │                                                 │
│  │  │   ( ▶  Play )  ( ⚙ )  ( ⋯ )                     │
│⚙ │  │                                                 │
│◉ │  ╰─────────────────────────────────────────────────╯
╰──╯     ╭─────────────────────────────────────────╮
         │  [▢] [▢] [▢] [▢] [▢] [▢]  [+]           │  dock
         ╰─────────────────────────────────────────╯
```
Widgets (recent worlds, news, servers, skin) live in the content area beneath or beside the hero as rounded islands, rearrangeable via the layout editor. The hero stays the default anchor.

**Play button:** a large pill, filled with `Accent` and a subtle top-to-bottom sheen, with `GlowAccent` shadow and white or dark text (whichever meets AA). States: Play, Preparing, Downloading (progress fills *inside* the button as a smooth liquid-style fill with a percentage), Launching, Running (becomes a quiet "Stop" button), and Error (Danger tint with a retry action).

### Components (restyle everything via Avalonia `ControlTheme`s)
Button (primary, secondary, ghost, danger, icon, pill), ToggleSwitch (pill with a springy thumb), CheckBox, RadioButton, Slider (rounded track, glowing thumb), TextBox (rounded, `Surface2`, accent focus ring), ComboBox, NumericUpDown, TabControl (sliding underline or pill), ListBox, TreeView, thin auto-hiding rounded ScrollBars, ToolTip, ContextMenu, Dialog (centered, `Radius.Island`, `Elev2`, dims and softly scales the backdrop), Toast (slides in at the top-right, rounded, `Elev3`), ProgressBar (rounded, animated), Tag/chip, Avatar, Skeleton.
- Each has default, hover, pressed, focused, disabled, and error states.
- **Focus ring:** 2px `Accent` with a 2px offset, always visible for keyboard users.
- **Hit targets:** at least 36×36px (40px for primary controls).
- **Icons:** one consistent set (Lucide or Phosphor, open license), 20px, 1.75px stroke, rounded caps and joins.
- Tables (mods, servers) use rows with 12px radius hover highlights, not heavy gridlines. Cards are used only where content is visual (modpacks, skins, worlds) and use `Radius.Card` with a clearly different hierarchy for featured vs. normal items.

### Motion: smooth, springy, purposeful
- **Presets:** Off, Smooth (default), Expressive. Default to Off if the OS requests reduced motion. Low-power mode disables everything non-essential.
- **Tokens:** durations 120 / 200 / 320 / 500ms. Easings: `Standard` (cubic-bezier .2,0,0,1), `Emphasized` (.3,0,0,1), and `Spring` (use Avalonia's `SpringEasing` or a spring-like cubic-bezier with slight overshoot). Use tokens only.
- **Interactions (always smooth, always on in Smooth):**
  - Buttons: hover brightens and lifts 1px, press scales to 0.98.
  - List and table rows: hover background fades in 120ms.
  - Rail selection pill, tab underline, and dock selection slide between positions with `Spring`.
  - Toggles: thumb springs, track color cross-fades.
  - Dialogs: fade + scale from 0.96 over 200ms; toasts slide and fade.
  - Page changes: 200ms fade with an 8px upward slide, with outgoing and incoming content overlapping.
  - Ambient color and backdrop: 500ms morph when the selected instance changes.
  - Loading: shimmer skeletons that match the final layout. No bare spinners except inside buttons.
- **Expressive only:** staggered list entrances (30ms steps, max 8 items), parallax on the hero backdrop, and drifting particles.
- **Signature moment, the launch sequence:** Play presses in, the progress fills inside it, the hero dims slightly and the ambient glow pulses once, and when the game window appears the launcher eases down to the tray or minimizes (per setting). This must feel excellent.
- Hold 60 FPS, animate transforms and opacity (composition animations) rather than layout, and pause animations when the window is unfocused.

### Imagery and brand
- `assets/logo.png` is used in the rail header, the window icon, and About. The layout must work with any square logo, with a graceful placeholder if missing.
- Default instance artwork: ship ~8 **original** generated gradient and pixel-style panoramas and icon presets. Let users pick any image per instance. **Never use Mojang/Microsoft assets**, textures, fonts, or the Minecraft logo. Include in About and the README: "Pixler Launcher is not an official Minecraft product and is not approved by or associated with Mojang or Microsoft."

### Copy and microcopy
- Sentence case, plain verbs, active voice. Buttons name the result ("Save changes", "Install 3 mods"). Reuse the same verb through a flow.
- Errors explain what happened and what to do, and never apologize or stay vague. Example: "Java 21 is required for this version. Pixler can download it for you."
- Empty states invite an action ("No instances yet. Create your first one.") with the relevant button.
- All strings go through i18n.

### Per-screen intent
- **Home:** hero, dock, and rearrangeable widgets.
- **Library:** grid and list toggle, grouping, tags, search, sort. Large rounded tiles showing art, name, loader, and version.
- **Instance detail:** a header with art and a Play button; tabs for Overview, Mods, Worlds, Screenshots, Logs, and Settings. The console uses the mono font with level filters and a "Copy crash report" action.
- **Discover:** Modrinth and CurseForge with a filter sidebar, a results list with icons and download counts, and an install drawer showing dependencies.
- **Skins:** a large smoothly rotating 3D viewer (inertia on drag), a library grid, and a classic/slim toggle.
- **Servers:** a list with live status, player count, and a quick-join action.
- **Settings:** searchable, grouped pages (General, Java, Appearance, Animations, Accounts, Plugins, Advanced) with a **live preview** of appearance changes.
- **Style guide (dev-only page):** every control in every state in every theme.

### Visual quality process (mandatory)
- Use `Avalonia.Headless` to render screenshots of every main screen, in every built-in theme, at 100% and 200% scaling, into `docs/screenshots/`.
- After each UI milestone: review the screenshots honestly (alignment, concentric radii, spacing rhythm, contrast, hierarchy, consistency), fix, and re-render before committing. Before finishing a screen, remove one decorative element.
- **Quality floor:** WCAG AA contrast (including with derived accents), visible focus, full keyboard navigation, no clipped text in long translations (test German), no layout shift while loading, and a solid fallback for every blur or transparency effect.
- **It looks right when:** spacing feels generous, nothing is cramped, corners nest cleanly, one thing (the hero and Play button) clearly dominates each screen, and changing instances makes the whole app subtly change color.
