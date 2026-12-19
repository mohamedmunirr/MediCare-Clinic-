using ClosedXML.Excel;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Infrastructure;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MediCare.Services.Admin;

// Owner: Ashraf. Builds the yearly report as PDF (QuestPDF) or Excel (ClosedXML) from any IReportService, so the Fake
// and the real service export exactly what the Overview shows. Text columns are left-aligned, numbers right-aligned.
public static class ReportExporter
{
    public const string PdfContentType = "application/pdf";
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const int TopTake = 10;

    static ReportExporter()
    {
        // QuestPDF Community licence: free for students, individuals and companies under 1M USD revenue.
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // GeneratedUtc keeps its original property name; it carries the generated timestamp in Cairo clinic time for display.
    public record ReportData(int Year, DateTime GeneratedUtc, IReadOnlyList<MonthlyPoint> Monthly, IReadOnlyList<NamedCount> TopSpecializations,
        IReadOnlyList<NamedCount> TopDoctors, DemographicsDto Demographics, RevenueReportDto Revenue);

    public static string? Normalize(string? format) => format?.Trim().ToLowerInvariant() switch
    {
        "pdf" => "pdf",
        "xlsx" or "excel" => "xlsx",
        _ => null
    };

    public static async Task<ServiceResult<byte[]>> ExportAsync(IReportService reports, string format, int year, CancellationToken ct = default, IClinicClock? clock = null)
    {
        var f = Normalize(format);
        if (f is null) return ServiceResult<byte[]>.Fail(ErrorCodes.Invalid, "Choose PDF or Excel.");
        if (year is < 2000 or > 2100) return ServiceResult<byte[]>.Fail(ErrorCodes.Invalid, "Use a year between 2000 and 2100.");

        clock ??= new ClinicClock();
        var data = new ReportData(year, clock.ToClinicTime(clock.UtcNow),
            await reports.MonthlyAppointmentsAsync(year, ct),
            await reports.TopSpecializationsAsync(TopTake, ct),
            await reports.TopDoctorsAsync(TopTake, ct),
            await reports.DemographicsAsync(ct),
            await reports.RevenueAsync(year, ct));
        return ServiceResult<byte[]>.Ok(f == "pdf" ? Pdf(data) : Xlsx(data));
    }

    private static readonly string[] MonthNames = System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames;
    private static string Money(decimal v) => v.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);
    private static string Pct(int part, int total) => total == 0 ? "0%" : (100.0 * part / total).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
    private static string PctM(decimal part, decimal total) => total == 0 ? "0%" : (100m * part / total).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";

    // ---------- PDF ----------
    public static byte[] Pdf(ReportData d)
    {
        var ink = "#3A271B";
        var muted = "#8A6F5B";
        var line = "#E3D5BC";

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor(ink));

            page.Header().Column(h =>
            {
                h.Item().Text($"MediCare clinic report {d.Year}").FontSize(20).Bold();
                h.Item().Text($"Generated {d.GeneratedUtc:dd MMM yyyy HH:mm} Cairo time").FontColor(muted);
                h.Item().PaddingTop(6).LineHorizontal(1).LineColor(line);
            });

            page.Content().PaddingTop(10).Column(c =>
            {
                c.Spacing(16);

                var totalCount = d.Monthly.Sum(m => m.Count);
                var totalRevenue = d.Monthly.Sum(m => m.Revenue);
                c.Item().Element(e => Section(e, "Monthly appointments", new[] { ("Month", false), ("Appointments", true), ("Paid revenue (EGP)", true) },
                    d.Monthly.Select(m => new[] { MonthNames[m.Month - 1], m.Count.ToString(), Money(m.Revenue) })
                        .Append(new[] { "Total", totalCount.ToString(), Money(totalRevenue) }), boldLast: true));

                var specTotal = d.TopSpecializations.Sum(x => x.Count);
                c.Item().Element(e => Section(e, "Top specializations", new[] { ("Specialization", false), ("Appointments", true), ("Share", true) },
                    d.TopSpecializations.Select(x => new[] { x.Name, x.Count.ToString(), Pct(x.Count, specTotal) })));

                c.Item().Element(e => Section(e, "Top doctors", new[] { ("Doctor", false), ("Appointments", true) },
                    d.TopDoctors.Select(x => new[] { x.Name, x.Count.ToString() })));

                c.Item().Element(e => Section(e, $"Patients by gender ({d.Demographics.Patients} patients)", new[] { ("Gender", false), ("Patients", true), ("Share", true) },
                    d.Demographics.Gender.Select(x => new[] { x.Name, x.Count.ToString(), Pct(x.Count, d.Demographics.Patients) })));

                c.Item().Element(e => Section(e, "Patients by age", new[] { ("Age band", false), ("Patients", true), ("Share", true) },
                    d.Demographics.AgeBands.Select(x => new[] { x.Name, x.Count.ToString(), Pct(x.Count, d.Demographics.Patients) })));

                c.Item().Element(e => Section(e, $"Revenue {d.Year}", new[] { ("Status", false), ("Amount (EGP)", true) },
                    new[] { new[] { "Paid", Money(d.Revenue.Paid) }, new[] { "Pending", Money(d.Revenue.Pending) } }));

                c.Item().Element(e => Section(e, "Paid revenue by specialization", new[] { ("Specialization", false), ("Paid (EGP)", true), ("Share", true) },
                    d.Revenue.BySpecialization.Select(x => new[] { x.Name, Money(x.Amount), PctM(x.Amount, d.Revenue.Paid) })));
            });

            page.Footer().AlignRight().Text(t =>
            {
                t.Span("Page ").FontColor(muted);
                t.CurrentPageNumber().FontColor(muted);
                t.Span(" of ").FontColor(muted);
                t.TotalPages().FontColor(muted);
            });
        })).GeneratePdf();

        void Section(IContainer container, string title, (string Header, bool Numeric)[] cols, IEnumerable<string[]> rows, bool boldLast = false)
        {
            var list = rows.ToList();
            container.ShowEntire().Column(col =>   // never split a section's title from its table across pages
            {
                col.Item().PaddingBottom(4).Text(title).FontSize(13).Bold();
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(2.2f);   // first (text) column is wider
                        for (var i = 1; i < cols.Length; i++) cd.RelativeColumn();
                    });
                    t.Header(h =>
                    {
                        foreach (var (header, numeric) in cols)
                        {
                            var cell = h.Cell().BorderBottom(1).BorderColor(line).PaddingVertical(4).PaddingHorizontal(4);
                            (numeric ? cell.AlignRight() : cell.AlignLeft()).Text(header).FontColor(muted).SemiBold();
                        }
                    });
                    if (list.Count == 0)
                    {
                        t.Cell().ColumnSpan((uint)cols.Length).PaddingVertical(4).PaddingHorizontal(4).Text("No data").FontColor(muted);
                        return;
                    }
                    for (var r = 0; r < list.Count; r++)
                    {
                        var bold = boldLast && r == list.Count - 1;
                        for (var i = 0; i < cols.Length; i++)
                        {
                            var cell = t.Cell().BorderBottom(0.5f).BorderColor(line).PaddingVertical(3).PaddingHorizontal(4);
                            var text = (cols[i].Numeric ? cell.AlignRight() : cell.AlignLeft()).Text(list[r][i]);
                            if (bold) text.Bold();
                        }
                    }
                });
            });
        }
    }

    // ---------- Excel ----------
    public static byte[] Xlsx(ReportData d)
    {
        using var wb = new XLWorkbook();
        const string money = "#,##0.00";
        const string pct = "0.0%";

        var monthly = Sheet(wb, "Monthly", "Month", "Appointments", "Paid revenue (EGP)");
        var r = 2;
        foreach (var m in d.Monthly)
        {
            monthly.Cell(r, 1).Value = MonthNames[m.Month - 1];
            monthly.Cell(r, 2).Value = m.Count;
            monthly.Cell(r, 3).Value = m.Revenue;
            r++;
        }
        monthly.Cell(r, 1).Value = "Total";
        monthly.Cell(r, 2).FormulaA1 = $"SUM(B2:B{r - 1})";
        monthly.Cell(r, 3).FormulaA1 = $"SUM(C2:C{r - 1})";
        monthly.Row(r).Style.Font.Bold = true;
        monthly.Range(r, 1, r, 3).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        monthly.Column(3).Style.NumberFormat.Format = money;

        var specs = Sheet(wb, "Top specializations", "Specialization", "Appointments", "Share");
        Fill(specs, d.TopSpecializations.Select(x => new object[] { x.Name, x.Count, Share(x.Count, d.TopSpecializations.Sum(s => s.Count)) }));
        specs.Column(3).Style.NumberFormat.Format = pct;

        var doctors = Sheet(wb, "Top doctors", "Doctor", "Appointments");
        Fill(doctors, d.TopDoctors.Select(x => new object[] { x.Name, x.Count }));

        var demo = Sheet(wb, "Demographics", "Group", "Value", "Patients", "Share");
        Fill(demo, d.Demographics.Gender.Select(x => new object[] { "Gender", x.Name, x.Count, Share(x.Count, d.Demographics.Patients) })
            .Concat(d.Demographics.AgeBands.Select(x => new object[] { "Age band", x.Name, x.Count, Share(x.Count, d.Demographics.Patients) })));
        demo.Column(4).Style.NumberFormat.Format = pct;

        var revenue = Sheet(wb, "Revenue", "Item", "Amount (EGP)", "Share of paid");
        Fill(revenue, new[] { new object[] { "Paid", d.Revenue.Paid, "" }, new object[] { "Pending", d.Revenue.Pending, "" } }
            .Concat(d.Revenue.BySpecialization.Select(x => new object[] { "Paid · " + x.Name, x.Amount, d.Revenue.Paid == 0 ? 0 : (double)(x.Amount / d.Revenue.Paid) })));
        revenue.Column(2).Style.NumberFormat.Format = money;
        revenue.Column(3).Style.NumberFormat.Format = pct;

        foreach (var ws in wb.Worksheets)
        {
            ws.Column(1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            ws.Columns(2, ws.LastColumnUsed()!.ColumnNumber()).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            if (ws.Name == "Demographics") ws.Column(2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            ws.Row(1).Style.Font.Bold = true;
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents(8.0, 60.0);
        }

        var info = wb.Worksheets.Add("About", 1);
        info.Cell(1, 1).Value = $"MediCare clinic report {d.Year}";
        info.Cell(1, 1).Style.Font.Bold = true;
        info.Cell(1, 1).Style.Font.FontSize = 14;
        info.Cell(2, 1).Value = $"Generated {d.GeneratedUtc:yyyy-MM-dd HH:mm} Cairo time";
        info.Cell(3, 1).Value = "Top lists and demographics cover all time; monthly and revenue sheets cover the year above.";
        info.Column(1).AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();

        static double Share(int part, int total) => total == 0 ? 0 : (double)part / total;

        static IXLWorksheet Sheet(XLWorkbook wb, string name, params string[] headers)
        {
            var ws = wb.Worksheets.Add(name);
            for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
            ws.Range(1, 1, 1, headers.Length).Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#F7F0E2");
            return ws;
        }

        static void Fill(IXLWorksheet ws, IEnumerable<object[]> rows)
        {
            var r = 2;
            foreach (var row in rows)
            {
                for (var c = 0; c < row.Length; c++) ws.Cell(r, c + 1).Value = XLCellValue.FromObject(row[c]);
                r++;
            }
        }
    }
}
