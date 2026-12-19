using ClosedXML.Excel;
using MediCare.Services.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Fakes;
using MediCare.Services.Infrastructure;
using MediCare.Tests.Helpers;

namespace MediCare.Tests.Admin;

public class ExportTests
{
    private readonly FakeReportService _reports = new(new FakeStore(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public async Task Pdf_export_is_a_pdf()
    {
        var r = await _reports.ExportAsync("pdf", 2026);
        Assert.True(r.Success);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(r.Data!, 0, 4));
    }

    [Fact]
    public async Task Excel_export_stamps_the_generation_time_in_cairo_clinic_time()
    {
        // 22:30 UTC on 31 Dec 2026 is 00:30 on 1 Jan 2027 in Cairo.
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        var reports = new FakeReportService(new FakeStore(clock.UtcNow), clock);

        var r = await reports.ExportAsync("xlsx", 2026);

        Assert.True(r.Success, r.Message);
        using var wb = new XLWorkbook(new MemoryStream(r.Data!));
        var about = wb.Worksheet("About");
        Assert.Equal("Generated 2027-01-01 00:30 Cairo time", about.Cell(2, 1).GetString());
        Assert.DoesNotContain("UTC", about.Cell(2, 1).GetString());
    }

    [Fact]
    public async Task Exporter_honours_an_explicit_clinic_clock()
    {
        var clock = new ClinicClock(new FixedTimeProvider(new DateTime(2026, 12, 31, 22, 30, 0, DateTimeKind.Utc)), ClinicClock.FindClinicZone());
        // The report service uses the default system clock; the exporter's optional clock controls the generated timestamp.
        var reports = new FakeReportService(new FakeStore(clock.UtcNow));

        var r = await ReportExporter.ExportAsync(reports, "xlsx", 2026, default, clock);

        Assert.True(r.Success, r.Message);
        using var wb = new XLWorkbook(new MemoryStream(r.Data!));
        Assert.Equal("Generated 2027-01-01 00:30 Cairo time", wb.Worksheet("About").Cell(2, 1).GetString());
    }

    [Fact]
    public async Task Excel_export_has_every_sheet_and_matching_totals()
    {
        var r = await _reports.ExportAsync("excel", 2026);
        Assert.True(r.Success);
        using var wb = new XLWorkbook(new MemoryStream(r.Data!));
        Assert.Equal(new[] { "About", "Monthly", "Top specializations", "Top doctors", "Demographics", "Revenue" }, wb.Worksheets.Select(w => w.Name));

        var monthly = wb.Worksheet("Monthly");
        var expected = (await _reports.MonthlyAppointmentsAsync(2026)).Sum(m => m.Count);
        Assert.Equal(expected, (int)monthly.Cell(14, 2).Value.GetNumber());   // Total row after 12 months
        Assert.Equal(XLAlignmentHorizontalValues.Right, monthly.Cell(2, 3).Style.Alignment.Horizontal);
    }

    [Theory]
    [InlineData("doc", 2026)]
    [InlineData("pdf", 1999)]
    public async Task Bad_format_or_year_is_rejected(string format, int year) =>
        Assert.Equal(ErrorCodes.Invalid, (await _reports.ExportAsync(format, year)).ErrorCode);
}
