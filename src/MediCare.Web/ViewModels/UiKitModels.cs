namespace MediCare.Web.ViewModels;

// Owner: Natalie. Models for the UI kit partials in Views/Shared/_Ui*.cshtml. See docs/UI-KIT.md.

public enum UiStateKind { Empty, Loading, Error }

// _UiState: the empty, loading and error block every page reuses.
public record UiStateModel(UiStateKind Kind, string Title, string? Message = null, string? ActionText = null, string? ActionHref = null)
{
    public static UiStateModel Empty(string title, string? message = null, string? actionText = null, string? actionHref = null) =>
        new(UiStateKind.Empty, title, message, actionText, actionHref);

    public static UiStateModel Loading(string title = "Loading", string? message = null) =>
        new(UiStateKind.Loading, title, message);

    public static UiStateModel Error(string title, string? message = null, string? actionText = "Try again", string? actionHref = null) =>
        new(UiStateKind.Error, title, message, actionText, actionHref);
}

// _UiKpi. Tone is one of: sand (default), blue, sky, caramel.
public record UiKpiModel(string Label, string Value, string Tone = "sand", string? Hint = null);

// _UiPicker: a field-like button that opens a panel with one radio list. The first option is the "no filter" choice (Value = "").
public record UiPickerOption(string Value, string Text);
public record UiPickerModel(string Id, string Title, string Name, string Label, IReadOnlyList<UiPickerOption> Options,
    string? Selected = null, string ResetText = "Reset");

// _UiSwitch: a checkbox that reads as a switch and shows its state as text.
public record UiSwitchModel(string Name, string Label, bool IsOn, string OnText = "On", string OffText = "Off", string? Id = null);
