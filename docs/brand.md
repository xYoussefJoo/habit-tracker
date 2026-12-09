# Daymark: visual identity

**Daymark** is a calm, personal habit and focus tracker. The identity should feel like a quiet morning: warm paper, deep green, one small warm light. It is encouraging, never loud, and never guilt-driven.

## Mark

![Daymark mark](../web/public/icons/daymark.svg)

A stopwatch on a forest-green tile: a cream face with a sage ring, forest hands, an **amber** center, and an **amber check** finishing the day. It reads as "time, well spent".

| File | Use |
|---|---|
| `web/public/icons/daymark.svg` | Master artwork. Favicon (SVG), sidebar and login mark, manifest "any" icon |
| `web/public/icons/daymark-maskable.svg` → `maskable-512.png` | Android adaptive icon: full-bleed forest, artwork at 76% inside the 80% safe zone |
| `web/public/icons/daymark-apple.svg` → `apple-touch-icon.png` (180) | iPhone Home Screen: square tile (iOS rounds it), artwork at 88% |
| `web/public/icons/daymark-badge.svg` → `badge-96.png` | Android notification badge: single-color white silhouette (only alpha is used) |
| `icon-192.png`, `icon-512.png` | PWA install icons, rendered from the master |
| `web/app/favicon.ico` | 16/32/48 px ICO for browsers that still ask for `/favicon.ico` |

The PNGs and ICO are rendered from the SVGs with headless Chrome (exact SVG rendering, transparent background). If the artwork changes, edit the SVGs and re-render all sizes.

**Clear space:** keep at least ¼ of the mark's width empty around it. **Minimum size:** 16 px (favicon); use 28 px or more in the UI. Don't recolor, rotate, outline or add effects to the mark.

## Palette

| Role | Color | Token | Used for |
|---|---|---|---|
| **Forest** | `#315C47` | `--accent` | Primary buttons, active navigation, key actions, completed checks, chart bars, the active-session banner |
| **Cream** | `#F7F6F0` | `--bg` | Page background (cards sit on white `--surface` for gentle depth) |
| **Amber** | `#E8A15D` | `--highlight` | **Small highlights only**: the timer underline, the "running" dot, the "+N bonus" chip |
| **Sage** | `#DCE7D9` | `--sage`, `--accent-soft` | Gentle progress: progress-bar tracks, the selected-nav background, soft notices |
| **Ink** | `#202722` | `--text` | Primary text, and text placed on amber |

Supporting tokens derived from the palette, added **only for readable contrast**:

| Token | Light | Dark | Why |
|---|---|---|---|
| `--surface` | `#FFFFFF` | `#1B221E` | Card background |
| `--surface-2` | `#EFEEE6` | `#252E28` | Neutral fills (inputs, segmented controls) |
| `--muted` | `#5B655E` | `#A6B0A8` | Secondary text that still reads at ≥ 4.5:1 |
| `--border` | `#DCDDD3` | `#2E3832` | Hairlines |
| `--warn` / `--warn-soft` | `#8A5216` / `#FBEBD8` | `#F2C18F` / `#3A2C1C` | Amber, darkened or lightened so warning **text** is readable |
| `--danger` | `#B4232C` | `#F2777E` | Errors only (a status color, not part of the brand) |
| `--seq-1…4` | `#A0BDAB → #315C47` | `#375745 → #8CC4A5` | Consistency calendar: forest, light to dark |

**Dark mode** uses the same five colors adjusted for a dark background, not an inverted theme: forest is lifted to `#8CC4A5` so it reads on dark, sage becomes a deep `#26382E`, the text is cream-tinted, and amber stays `#E8A15D`.

## Surfaces and type

| Surface | Light | Dark | Used for |
|---|---|---|---|
| **Hero** (`.hero`, `--hero`) | Forest `#315C47`, cream text | deep forest `#1F3A2D` | The one most important card per screen: today's plan, the focus timer, the running-session banner, the login screen. Its progress line is **amber on a deeper-forest track** (`--hero-track`, 4.8:1). |
| **Navigation** (`--nav`) | Forest sidebar, idle items `#C5D3C8` (4.9:1), active item = cream pill with forest text (7.1:1) | `#17221C`, active = lifted-forest pill | Desktop sidebar |
| **Phone tab bar** | white, active tab = **sage pill** behind the icon + bold forest label (6:1) | dark surface, dark-sage pill | Mobile |
| **Cards** (`.card`) | white on cream, warm border + soft shadow | `#1B221E` | Lists and content |
| **Section labels** (`.section-label`) | forest-tinted `#4A6B5A` (5.5:1), small caps-style | `#9FB8A8` | "HABITS", "TASKS"… |

Buttons are **pills**: forest primary (`.btn-primary`), white outline (`.btn-outline`). On a hero surface use `.btn-hero-primary` (cream fill, forest text) and `.btn-on-hero` (outline). Unchecked circles use the `--seq-2` ring (3:1 on white, the WCAG non-text minimum).

**Type:** **Fraunces** (warm optical-size serif) for page titles, the brand name and big numbers (`h1`, `.display`), and **DM Sans** for everything else. Both are self-hosted by `next/font` at build time, so the CSP keeps `font-src 'self'` and the browser makes no requests to Google.

## Contrast (WCAG 2.x, measured)

Every text pair meets AA (≥ 4.5:1):

| Pair | Light | Dark |
|---|---|---|
| Ink text on cream page | 14.1:1 | 15.5:1 |
| Ink text on card | 15.3:1 | 14.2:1 |
| Muted text on cream / card / sage | 5.6 / 6.1 / 4.75:1 | 7.3 (card) / 5.6 (sage):1 |
| Button text on forest | 7.6:1 (white) | 8.4:1 (dark ink on lifted forest) |
| Forest as link text on cream | 7.1:1 | 8.2:1 |
| Ink text on amber chip | 7.1:1 | 7.1:1 |
| Warning text on warning fill | 5.5:1 | 8.2:1 |
| Forest progress fill vs sage track | 6.0:1 | 6.3:1 |

**The amber rule.** Amber on a light background is only about **2:1**. It's a beautiful highlight but too faint to carry meaning alone. So in light mode amber is used **only**:
- as a **fill behind ink text** (7:1), e.g. "+2 bonus", or
- as a **decoration next to a label that says the same thing**, e.g. the timer underline plus "Running", or the banner dot plus the "Paused ·" text.

Never use amber for text, icons-only buttons, or the only sign of a state. On dark backgrounds amber reaches 7.5:1, but the same rule keeps both modes consistent.

**Color is never the only signal.** Done states have a check icon and the word "Done". The bell shows the unread *number*. Calendar cells have labels, tooltips and a table view. "Nothing planned" uses a dashed outline rather than a color.

## Using the tokens

Components use roles, never hex values:

```tsx
<button className="btn-primary">        // forest + white text
<div className="h-2 rounded-full bg-sage">  // progress track
  <div className="h-full bg-accent" />     // progress fill
<span className="bg-highlight text-highlight-ink">+2 bonus</span>  // amber accent with ink text
```

Tokens live in `web/app/globals.css` (`:root` for light, `@media (prefers-color-scheme: dark)` for dark) and are exposed to Tailwind as `bg-accent`, `text-muted`, `bg-sage`, `bg-highlight`, and so on. To retheme, change the tokens, re-run the contrast check, and re-validate the calendar ramp (`validate_palette.js --ordinal`).

## Voice

Short, kind and specific. "2 to go. One at a time." · "A quiet day. Rest counts too." · "Still focusing?"
Never streaks lost, failures, or "missed".
