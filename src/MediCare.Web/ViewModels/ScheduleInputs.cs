namespace MediCare.Web.ViewModels;

public class SaveWorkingHoursInput
{
    public int SlotMinutes { get; set; } = 30;
    public List<DayHoursInput> Days { get; set; } = new();
}

public class DayHoursInput
{
    public DayOfWeek Day { get; set; }
    public bool IsOpen { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
}
