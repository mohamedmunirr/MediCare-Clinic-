# UI kit

Owner: Natalie. Live reference: run the app in Development and open `/dev/ui-kit` (other environments return 404).

The class and partial names below are a stable API. Changing one needs an announcement in the group.

## Files

| File | What it holds |
|---|---|
| `wwwroot/css/ui-kit.css` | Tokens, top bar, and every `ui-*` component. Loads after `site.css`. |
| `wwwroot/js/ui-kit.js` | Sliding tab pill, theme toggle, toast, confirm modal, picker, switch, busy form. Pages still work without it. |
| `Views/Shared/_Ui*.cshtml` | One partial per component. |
| `ViewModels/UiKitModels.cs` | The models those partials take. |

Layout and spacing come from Bootstrap 5.3.3 (grid and utilities builds only, from the CDN, with integrity hashes). Use `row`, `col-*`, `g-*`, `d-flex`, `gap-*` as usual. Bootstrap components are not loaded, so use the classes below instead.

## Components

| Component | How to use it |
|---|---|
| Card | `<div class="ui-card">`. `ui-card--flat` for a tinted card. |
| KPI tile | `@await Html.PartialAsync("_UiKpi", new UiKpiModel("Label", "42", "blue", "hint"))`. Tone: `sand`, `blue`, `sky`, `caramel`. |
| Status pill | `@await Html.PartialAsync("_UiStatus", "Confirmed")`. Confirmed, Pending, Cancelled, Completed, Rejected, Approved, Suspended, Active. The text always shows. |
| Table | Wrap `<table class="tbl">` in `<div class="tw" role="region" aria-label="..." tabindex="0">` so it scrolls inside the box. Put search and filters in `ui-toolbar`. |
| Pagination | `_Pager` with `new PagerModel(page, pageSize, total)`. It keeps the other query-string values. |
| Picker panel | `_UiPicker` with `UiPickerModel(id, title, name, label, options, selected)` inside a form. The first option should be the "no filter" one with value `""`. |
| Toast | `MediCareUi.toast("Saved", { tone: "ok" })` or `{ tone: "err" }`. `TempData.Success/Error` messages become toasts automatically. |
| Modal | Put `data-ui-confirm="Message"` on a button or link. Optional: `data-ui-confirm-title`, `data-ui-confirm-ok`, `data-ui-confirm-tone="danger"`. Put it on the submit button, not on the form. |
| Switch | `_UiSwitch` with `UiSwitchModel(name, label, isOn)`. |
| Empty, loading, error | `_UiState` with `UiStateModel.Empty(...)`, `.Loading(...)` or `.Error(...)`. Use one on every page that lists data. |
| Busy form | `<form data-ui-busy>` disables the submit button and shows "Searching…" while the page reloads. |

## Theme

Colours are tokens on `:root` (`--sand`, `--paper`, `--ink`, `--blue`, `--mist`, ...). When Admin Settings → **Allow dark mode** is on, dark mode follows the system setting and the top-bar toggle overrides it with `data-theme="light|dark"` on `<html>`, remembered in `localStorage["mc.theme"]`. When **Allow dark mode** is off, the layout forces `data-theme="light"` and light `color-scheme`, omits the toggle, and does not use `mc.theme`. Never hard-code a colour in a page: use a token, so both themes work. The header brand/title use the configured `ClinicName`.

Text contrast: `--muted` is for text on cards (`--paper`) only. On the page background or tinted tiles use `--muted-2`, or the `muted` class, which now uses it.

## Rules

- Touch targets are 44px high. Use `btn`, not a bare `<a>`, for actions.
- Every input needs a `<label>`. Focus rings are on by default: do not remove them.
- No horizontal page scroll at 375, 768 and 1280. Wide content scrolls inside its own container.
- Show times with `IClinicClock.ToClinicTime(...)`, never raw UTC.
