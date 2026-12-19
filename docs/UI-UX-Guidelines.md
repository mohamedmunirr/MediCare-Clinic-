# MediCare UI/UX Guidelines (Day 10)

Owner: Natalie  
Design Reference: `Design/medicare-final-prototype.html` (`prototype.html`)  
Component API Reference: `docs/UI-KIT.md`  
Live Gallery (Development only): `/dev/ui-kit` (returns `404` outside `Development`)

---

## 1. Visual Identity & Typography

- **Aesthetic:** Warm Editorial Clinic — soft sand gradients (`--sand` / `--sand2`), crisp paper cards (`--paper`), dark espresso ink (`--ink`), and cobalt clinical blue (`--blue`) accented with rounded **arch** frames (`.doc-arch` / `.proto-arch`) and perforated **ticket** search/booking surfaces (`.proto-ticket`).
- **Fonts:**
  - Display / Headings / Brand (`.logo`, `h1`–`h4`): `"Fraunces", Georgia, "Times New Roman", serif` (`--serif`).
  - Body / UI Controls / Tables: `Inter, system-ui, -apple-system, "Segoe UI", Roboto, Arial, sans-serif` (`--sans`).
- **Layout Framework:** Bootstrap `5.3.3` **grid and utilities only** (`bootstrap-grid.min.css` and `bootstrap-utilities.min.css` with SRI hashes in `Views/Shared/_Layout.cshtml`). Full Bootstrap CSS/JS components are **not** loaded so custom prototype components keep exact styling.

---

## 2. Design Tokens (Light & Dark Themes)

All colors must reference CSS custom properties in `wwwroot/css/ui-kit.css` (never hard-code hex values inside Razor views). The header brand and `<title>` use the clinic name configured in Admin Settings (`ClinicName`). When Admin Settings → **Allow dark mode** is on, dark mode respects `prefers-color-scheme: dark` and can be toggled manually via `[data-ui-theme-toggle]` (`data-theme="light|dark"` stored in `localStorage["mc.theme"]`). When **Allow dark mode** is off, the layout forces `data-theme="light"` and `<meta name="color-scheme" content="light">`, hides the toggle, and does not read/write `mc.theme`.

| Token | Light Mode (`:root[data-theme="light"]`) | Dark Mode (`:root[data-theme="dark"]`) | Usage |
|---|---|---|---|
| `--sand` / `--sand2` | `#F3EADB` / `#EFE2CB` | `#0C0E12` / `#0C0E12` | Page background gradient |
| `--paper` | `#FFFDF8` | `#171A20` | Elevated card & modal surface |
| `--field` | `#F7F0E2` | `#1F232B` | Form inputs, flat tiles, `.docrow` |
| `--ink` / `--on-ink` | `#3A271B` / `#FFFFFF` | `#EFF1F6` / `#15171C` | Headings & dark CTA buttons |
| `--text` | `#4A3526` | `#D5DAE6` | Primary body copy |
| `--muted` / `--muted-2` | `#8A6F5B` / `#6B5240` | `#8D97AA` / `#A3ADBF` | `--muted` on `--paper` only; `--muted-2` (`.muted`) for AA contrast everywhere |
| `--blue` / `--blue-d` | `#1F4E8C` / `#173C6D` | `#6F8BFF` / `#9DB0FF` | Primary actions, links, active states |
| `--on-blue` | `#FFFFFF` | `#0C0E12` | Text/icons on `--blue` surfaces |
| `--mist` / `--sky` | `#E3EDF8` / `#BFD6F0` | `#222A47` / `#2D3A66` | Active tab pill, confirmed pill, arches |
| `--clay` / `--caramel` | `#8A5A34` / `#C99A5B` | `#9DB0FF` / `#FDE4A4` | Eyebrow labels, accents, KPI highlights |
| `--pend` / `--pend-t` | `#F1E3C9` / `#7A4F0A` | `#A6DDFA` / `#14396B` | Pending badge background & text |
| `--err` / `--err-t` | `#F2D5C8` / `#9A3F22` | `#3A2024` / `#FF8A80` | Error/Cancelled/Rejected states |
| `--ok` | `#2F7A4F` | `#34B27F` | Positive status indicators |
| `--line` / `--latte` | `#E3D5BC` / `#D7BFA0` | `#2A3040` / `#3A4150` | Hairlines, borders, dashed dividers |
| `--c1`..`--c4`, `--bar` | `#1F4E8C`, `#6B4630`, `#C99A5B`, `#D7BFA0`, `#BFD6F0` | `#6F8BFF`, `#A6DDFA`, `#FDE4A4`, `#AAB5F8`, `#A6DDFA` | Chart.js series & bars |

---

## 3. Shared Component Standards (`docs/UI-KIT.md`)

1. **Top Navigation Bar (`.bar`, `_Nav.cshtml`):** Clinic name from Admin Settings (`ClinicName`), role-scoped links, and the top bar's theme toggle (rendered only when Admin Settings → **Allow dark mode** is on) and notification bell (`_NotificationBell`).
2. **Cards & KPIs (`.ui-card`, `_UiKpi.cshtml`):** `30px` radius on main cards, `.ui-card--flat` (`--field`) for nested tiles. KPI tones: `blue`, `sky`, `caramel`, `sand`.
3. **Status Pills (`_UiStatus.cshtml`):** Always show status **text** alongside color and icon prefix (`✓`, `…`, `✕`, `●`) so meaning never relies on color alone.
4. **Picker Panel (`_UiPicker.cshtml`):** Native `<dialog class="ui-modal ui-picker">` with title, Reset, Close (`×`), and checked `✓` indicator; falls back to `<noscript><select>` when JavaScript is disabled.
5. **Confirm Modal (`_UiModal.cshtml`) & Toasts (`ui-kit.js`):** Destructive or status-changing actions use `data-ui-confirm="..."` on the submit button (`data-ui-confirm-tone="danger"`). `TempData.Success/Error` alerts automatically elevate to dismissible `.ui-toast` pills.
6. **Tables (`.tw` + `.tbl`):** Every data table must be wrapped in `<div class="tw" role="region" aria-label="..." tabindex="0">` so wide tables scroll inside their container without creating horizontal page scroll.
7. **Four UI States (`_UiState.cshtml`):** Every data-driven page must implement **Loading** (shimmer `.ui-skeleton` via `data-ui-loading-target`), **Empty** (clear guidance + CTA), **Error** (isolated `role="alert"` with retry link), and **Success**.

---

## 4. Responsive, Accessibility & Print Rules

- **Target Breakpoints:** `375px` (mobile), `768px` (tablet), `1280px` (desktop).
  - `html, body { overflow-x: clip; }` prevents page-level horizontal scrolling.
  - On narrow/coarse-pointer screens (`@media (pointer: coarse), (max-width: 760px)`), `.btn`, `.btn.sm`, `.btn-small`, `.ui-crumb`, and `.ui-iconbtn` enforce at least `44px` touch target height.
  - Card action rows use `d-flex flex-wrap gap-2`, and `.docrow` wraps long filenames via `overflow-wrap: anywhere`.
- **Accessibility:**
  - Skip link (`.ui-skip`) jumps directly to `#main`.
  - Visible `:focus-visible` (`2px solid var(--blue)`) must never be removed.
  - Every form input/select/textarea must have an explicit `<label>` (`for="..."`) or `aria-labelledby`.
  - Animations respect `@media (prefers-reduced-motion: reduce)`.
- **Clinic Time Display:** Always format UTC instants using `IClinicClock.ToClinicTime(...)` (Africa/Cairo) and label Cairo clinic time where helpful. Admin report years, month buckets, demographics ages and export timestamps also use Cairo clinic time.
- **Prescription Print (`@media print`):**
  - Prescriptions print cleanly in HTML (`window.print()` via `data-ui-print`) with `.noprint` hiding header, navigation, history cards, modals, and toasts, and high-contrast black-on-white overrides on `.rx-sheet`.
  - Per project specification, prescriptions do **not** offer PDF export (PDF/Excel export is reserved for Admin Reports).
