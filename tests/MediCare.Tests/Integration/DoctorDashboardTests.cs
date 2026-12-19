using System.Net;
using System.Text.RegularExpressions;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// End-to-end checks for the prototype-style doctor dashboard (all fakes, fresh store per test so counts are stable).
public class DoctorDashboardTests
{
    private static string AntiforgeryToken(string html)
    {
        var tag = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(tag.Success, "Antiforgery token input was not found in the page.");
        var value = Regex.Match(tag.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(value.Success, "Antiforgery token value was not found.");
        return value.Groups[1].Value;
    }

    [Fact]
    public async Task Doctor_dashboard_matches_the_prototype_sections()
    {
        using var factory = new MediCareWebFactory();
        using var doctor = factory.CreateHttpsClient();
        var response = await doctor.As(Roles.Doctor, "doc-user-1").GetAsync("/Dashboard/Doctor");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var raw = await response.Content.ReadAsStringAsync();
        var html = WebUtility.HtmlDecode(raw);

        // Header: date eyebrow, time-of-day greeting with surname, specialty and city.
        Assert.Contains("id=\"p-day\"", raw);
        Assert.Contains("class=\"dhead\"", raw);
        Assert.Matches(@"Good (morning|afternoon|evening), Dr\. Hassan\.", html);
        Assert.Contains("Cardiology · Mansoura", html);
        Assert.Contains("Edit profile", html);
        Assert.Contains("/Dashboard/EditDoctorProfile", raw);

        // Four KPI cards.
        Assert.Contains("Pending requests", html);
        Assert.Contains("Total patients", html);
        Assert.Contains("Avg. visit time", html);
        Assert.Contains("Visits this week", html);
        Assert.Contains("30 min", html);
        Assert.Contains("id=\"reqn\"", raw);

        // Up next card for the seeded confirmed online visit #1.
        Assert.Contains("Up next", html);
        Assert.Contains("Ahmed Mansour", html);
        Assert.Contains(">AM<", raw);
        Assert.Contains("Male", html);
        Assert.Contains("New visit", html);
        Assert.Contains("Blood type", html);
        Assert.Contains("Allergy", html);
        Assert.Contains("Penicillin", html);
        Assert.Contains("Phone", html);
        Assert.Contains("Reason for visit", html);
        Assert.Contains("Blood pressure review", html);
        Assert.Contains("Last visit:", html);
        Assert.Contains("/Consultations/Room/1", raw);
        Assert.Contains("Join video call", html);
        Assert.Contains("Start visit", html);
        Assert.Contains("Open record", html);
        Assert.Contains("/MedicalRecords/Index?patientId=1", raw);
        Assert.Contains("Online video", html);

        // Today's schedule card and its empty state.
        Assert.Contains("Schedule ·", html);
        Assert.Contains("No appointments scheduled today.", html);

        // Appointment requests: pending #3 (online) and #4 (in-clinic) with real Confirm/Reject forms.
        Assert.Contains("Appointment requests", html);
        Assert.Contains("2 new", html);
        Assert.Contains("Lisa Holloway", html);
        Assert.Contains("Diane Cruz", html);
        Assert.DoesNotContain("/Consultations/Room/3", raw);   // pending online request: confirm before joining
        Assert.Contains("action=\"/Dashboard/ConfirmAppointment\"", raw);
        Assert.Contains("action=\"/Dashboard/RejectAppointment\"", raw);
        Assert.Contains("Confirm", html);
        Assert.Contains("Reject", html);

        // Visits by day: Sun-Sat bars, today highlighted with .cur, Fri/Sat marked .off.
        Assert.Contains("Visits by day", html);
        Assert.Contains("class=\"vb\"", raw);
        Assert.Equal(7, Regex.Matches(raw, "data-h=\"").Count);
        foreach (var day in new[] { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" })
            Assert.Contains($">{day}<", raw);
        Assert.Matches("class=\"[^\"]*\\bcur\\b[^\"]*\"", raw);
        Assert.Equal(2, Regex.Matches(raw, "class=\"[^\"]*\\boff\\b[^\"]*\"").Count);
        Assert.Contains("data-h=\"12\"", raw);
    }

    [Fact]
    public async Task Doctor_dashboard_confirm_and_reject_update_requests()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        using var doctor = factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");

        var dashboard = await doctor.GetAsync("/Dashboard/Doctor");
        var html = await dashboard.Content.ReadAsStringAsync();
        var token = AntiforgeryToken(html);

        var confirm = await doctor.PostAsync("/Dashboard/ConfirmAppointment", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["id"] = "3"
        }));
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Equal("/Dashboard/Doctor", confirm.Headers.Location!.ToString());
        Assert.Equal(AppointmentStatus.Confirmed, store.Appointments.Single(a => a.Id == 3).Status);

        var afterConfirmRaw = await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync();
        var afterConfirm = WebUtility.HtmlDecode(afterConfirmRaw);
        Assert.Contains("Appointment with Lisa Holloway confirmed.", afterConfirm);
        Assert.Contains("1 new", afterConfirm);
        Assert.Contains("Diane Cruz", afterConfirm);
        Assert.Single(Regex.Matches(afterConfirmRaw, "action=\"/Dashboard/ConfirmAppointment\"").Cast<Match>());

        // Reject the remaining pending request (#4). The default reason is applied when none is sent.
        var token2 = AntiforgeryToken(afterConfirmRaw);
        var reject = await doctor.PostAsync("/Dashboard/RejectAppointment", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token2,
            ["id"] = "4",
            ["reason"] = ""
        }));
        Assert.Equal(HttpStatusCode.Redirect, reject.StatusCode);
        Assert.Equal("/Dashboard/Doctor", reject.Headers.Location!.ToString());
        Assert.Equal(AppointmentStatus.Rejected, store.Appointments.Single(a => a.Id == 4).Status);

        var afterRejectRaw = await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync();
        var afterReject = WebUtility.HtmlDecode(afterRejectRaw);
        Assert.Contains("Appointment with Diane Cruz rejected.", afterReject);
        Assert.Contains("All clear", afterReject);
        Assert.Contains("No appointment requests waiting", afterReject);
        Assert.DoesNotContain("action=\"/Dashboard/ConfirmAppointment\"", afterRejectRaw);
        Assert.DoesNotContain("action=\"/Dashboard/RejectAppointment\"", afterRejectRaw);

        // A doctor cannot act on another doctor's appointment.
        using var otherDoctor = factory.CreateHttpsClient();
        otherDoctor.As(Roles.Doctor, "doc-user-2");
        var foreign = await otherDoctor.GetAsync("/Dashboard/Doctor");
        var foreignToken = AntiforgeryToken(await foreign.Content.ReadAsStringAsync());
        var foreignConfirm = await otherDoctor.PostAsync("/Dashboard/ConfirmAppointment", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = foreignToken,
            ["id"] = "4"
        }));
        Assert.Equal(HttpStatusCode.NotFound, foreignConfirm.StatusCode);
    }

    [Fact]
    public async Task Doctor_dashboard_start_visit_completes_confirmed_appointment_and_opens_prescription()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        using var doctor = factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");

        var dashboardHtml = await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync();

        // Pending request #4 cannot be started before it is confirmed.
        var tokenPending = AntiforgeryToken(dashboardHtml);
        var pendingStart = await doctor.PostAsync("/Dashboard/StartVisit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tokenPending,
            ["id"] = "4"
        }));
        Assert.Equal(HttpStatusCode.Redirect, pendingStart.StatusCode);
        Assert.Equal("/Dashboard/Doctor", pendingStart.Headers.Location!.ToString());
        Assert.Equal(AppointmentStatus.Pending, store.Appointments.Single(a => a.Id == 4).Status);
        var pendingHtml = WebUtility.HtmlDecode(await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync());
        Assert.Contains("Confirm the appointment request before starting the visit.", pendingHtml);

        // Confirmed visit #5 is completed and sent straight to the prescription form.
        var token = AntiforgeryToken(await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync());
        var start = await doctor.PostAsync("/Dashboard/StartVisit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["id"] = "5"
        }));
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.Equal("/DoctorPrescriptions/Create?patientId=4", start.Headers.Location!.ToString());
        Assert.Equal(AppointmentStatus.Completed, store.Appointments.Single(a => a.Id == 5).Status);

        var prescriptionForm = await doctor.GetAsync(start.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, prescriptionForm.StatusCode);
        var prescriptionHtml = await prescriptionForm.Content.ReadAsStringAsync();
        Assert.Contains("Jakub Tucker", prescriptionHtml);
        Assert.Contains("NO VISIT RECORD", prescriptionHtml);
        Assert.Contains("name=\"Items[0].Medication\"", prescriptionHtml);

        // Starting an already completed visit reopens the same prescription form.
        var tokenAgain = AntiforgeryToken(await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync());
        var again = await doctor.PostAsync("/Dashboard/StartVisit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = tokenAgain,
            ["id"] = "5"
        }));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Equal("/DoctorPrescriptions/Create?patientId=4", again.Headers.Location!.ToString());

        // The separate Visit Record page was removed from the doctor flow.
        var removed = await doctor.GetAsync("/VisitRecord/Create?appointmentId=5");
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
    }
}
