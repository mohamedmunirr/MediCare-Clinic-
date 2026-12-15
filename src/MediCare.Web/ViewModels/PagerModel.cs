namespace MediCare.Web.ViewModels;

// Owner: Ashraf. Input for Views/Shared/_Pager.cshtml.
public record PagerModel(int Page, int PageSize, int Total)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)Math.Max(1, PageSize)));
    public int From => Total == 0 ? 0 : (Page - 1) * PageSize + 1;
    public int To => Math.Min(Total, Page * PageSize);
}
