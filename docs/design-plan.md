# Pixler Launcher design plan (Dusk glass)

This plan follows the updated `design.md` ("smooth, modern, rounded / Dusk glass").

## 1. Subject, audience, job

- **Subject:** Minecraft: Java Edition launcher.
- **Audience:** Players 12–35, including modders/modpack users managing many instances.
- **Primary job:** Launch the right instance in two clicks. Secondary: manage mods, servers, skins, and settings.

## 2. Concept: "Dusk glass"

- The app sits on an ambient backdrop derived from the selected instance's art (blurred/darkened/color-graded). Surfaces float above as soft translucent rounded islands.
- The UI tints itself to the selected instance (accent/glow/backdrop derived from instance art, morphing over 500ms). Memorable idea; everything else calm.
- Floating islands: left rail, main hero island, bottom dock, generous breathing room. Not a flat full-bleed layout.
- Hierarchy over identical cards: one big hero, a few featured items, lists/tables where dense.

### Anti-generic critique

Risk: "dark blurred app with rounded cards" is common. To avoid generic output:
- The **ambient tint derived from the selected instance** is the identity hook (implemented as dynamic accent + backdrop palette per instance).
- Layout uses **floating islands + a dock** (not a full-width sidebar stuck to edge + card grid).
- The **Play button is a pill with progress fill inside it** and an accent glow — the single dominant action.
- No identical card grids for everything; dense content will use lists/tables in later milestones.
- Motion is restrained by default (Smooth preset), with one signature moment (launch sequence).

## 3. Color tokens (Midnight default)

Named tokens in `Styles/Tokens/Colors.axaml`. No hardcoded hex in views. Surfaces use white overlays with alpha over backdrop.

Dark "Midnight":
- `Base` #0D0F16
- `Surface1` white@6%, `Surface2` white@9%, `Surface3` white@14%
- `Stroke` white@10% (top edge 16%)
- `TextPrimary` #F4F5FA, `TextSecondary` white@64%, `TextTertiary` white@42%
- `Accent` dynamic fallback Iris #7C6CFF (+ Hover/Pressed/Soft/Glow)
- `Success` #3DD6A0, `Warning` #FFB454, `Danger` #FF6B7A, `Info` #5AB0FF

Accent derivation (planned service): downsample art (~64px), median-cut/k-means, convert to OKLCH, clamp for AA contrast (>=4.5:1 text on accent, >=3:1 against surfaces), derive variants. Setting: Auto/Fixed/Off.

Built-in themes (token files): Midnight (default), Cloud, Aurora, Ember, Mono. All WCAG AA.

## 4. Shape

Radii tokens: `Window 20, Island 24, Card 18, Control 12, Small 8, Pill 999`.
Concentric rule: inner radius = container radius - padding. Rounded-square icon mask (~22%).
Pixel art uses `BitmapInterpolationMode=None` with integer scaling.

## 5. Surfaces / depth (cross-platform)

No dependency on real blur. Fake glass:
- Backdrop bitmap blurred once on CPU (small render, blur, cache, scale up) — implemented progressively; initial version uses gradient backdrop + alpha surfaces.
- Islands: `Surface1` fill, 1px stroke (lighter top edge), faint top highlight, soft shadow.
- Elevation tokens: Elev1/Elev2/Elev3/GlowAccent.
- Optional Mica/Acrylic on Windows 11 behind setting; solid fallbacks.

## 6. Typography

Plus Jakarta Sans (OFL, variable; 400/600/800) for UI. JetBrains Mono for logs/code. Bundled in `assets/fonts/`.
Scale: 12/13/14/16/20/28/40/56. Body 14px line-height 1.5. Hero 40-56px 800 -2% tracking.
Sentence case, no ALL CAPS/tracked-out labels/"→"/middle dots.

## 7. Layout

4px grid. Spacing 4/8/12/16/24/32/48/64. Island padding 16-24, gaps 12, outer margin 12.
Window min 960x600, design 1280x760, usable 800x520.

- **Left rail (floating island):** 64px icon-only, tooltips; expand to 220px later. Home/Library/Discover/Skins/Servers/Settings. Selection pill slides (spring). Account avatar bottom.
- **Top area:** draggable transparent strip, window controls right, command bar center (Ctrl+K later).
- **Bottom dock (floating pill):** pinned instances as rounded-square icons (infinite, not fixed). Hover magnify later; keys 1-9 select; selected shows accent dot. "+" creates instance.
- **Home:** hero island + dock + rearrangeable widgets. Hero is anchor.

Play button: large pill, Accent fill, subtle sheen, GlowAccent shadow, AA text. States: Play / Preparing / Downloading (progress fill inside) / Launching / Running (Stop) / Error.

## 8. Motion

Presets Off/Smooth(default)/Expressive. Respect OS reduced motion; low-power mode.
Tokens 120/200/320/500ms. Easings Standard/Emphasized/Spring.
Smooth interactions: button hover lift/press scale, row hover fade, rail/dock selection slide, toggle spring, dialog scale+fade, page fade+8px slide, accent/backdrop morph 500ms, shimmer skeletons.
Expressive: staggered entrances, parallax, particles.
Signature: launch sequence.
60 FPS, transform/opacity only, pause when unfocused.

## 9. Implementation decisions for this pass

- Replace Deepslate/blocky shell with Midnight/Dusk-glass shell.
- **No preinstalled instances.** Empty state on home + dock shows only "+".
- **Infinite slots/pins:** dock is a dynamic list; "+" adds/creates; no fixed 9-slot limit. 1-9 shortcuts apply to first 9.
- **All visible buttons work:** nav switches pages, Play shows real state feedback / disabled-when-no-instance, add instance works, select pin works, settings buttons navigate, remove/unpin works.
- Keep implementation buildable and simple; fake-glass uses alpha surfaces + gradient backdrop now, blur cache/OKLCH extraction comes next milestones.
