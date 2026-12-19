using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// End-to-end checks for consultation mode, payment checkout and the video consultation room (all fakes).
public class BookingPaymentVideoTests : IClassFixture<MediCareWebFactory>
{
    private readonly MediCareWebFactory _factory;

    public BookingPaymentVideoTests(MediCareWebFactory factory) => _factory = factory;

    private static string AntiforgeryToken(string html)
    {
        var tag = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(tag.Success, "Antiforgery token input was not found in the page.");
        var value = Regex.Match(tag.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(value.Success, "Antiforgery token value was not found.");
        return value.Groups[1].Value;
    }

    [Fact]
    public async Task Booking_page_offers_mode_and_payment_choices()
    {
        using var client = _factory.CreateHttpsClient();
        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Book/1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Consultation mode", html);
        Assert.Contains("name=\"Mode\"", html);
        Assert.Contains("value=\"InPerson\"", html);
        Assert.Contains("value=\"Online\"", html);
        Assert.Contains("Payment method", html);
        Assert.Contains("name=\"PaymentMethod\"", html);
        Assert.Contains("value=\"Cash\"", html);
        Assert.Contains("value=\"Card\"", html);
        Assert.Contains("value=\"Wallet\"", html);
        Assert.Contains("id=\"tkmode\"", html);
        Assert.Contains("id=\"tkpay\"", html);
    }

    [Fact]
    public async Task Patient_appointments_show_mode_payment_and_action_buttons()
    {
        using var client = _factory.CreateHttpsClient();
        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Appointments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Online video", html);
        Assert.Contains("In-clinic", html);
        Assert.Contains("Join now", html);
        Assert.DoesNotContain("Join video call", html);
        Assert.Contains("/Consultations/Room/1", html);     // seeded confirmed online visit
        Assert.Contains("Wallet", html);
        Assert.Contains("/Payments/Checkout/2", html);      // seeded pending wallet payment
        Assert.Contains("Pay now", html);
    }

    [Fact]
    public async Task Patient_my_care_offers_join_now_only_for_online_upcoming_visits()
    {
        using var client = _factory.CreateHttpsClient();
        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/MyCare");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Online video", html);
        Assert.Contains("Join now", html);
        Assert.Contains("/Consultations/Room/1", html);                  // seeded confirmed online visit
        Assert.DoesNotContain("/Consultations/Room/2", html);            // seeded in-clinic visit has no Join now
    }

    [Fact]
    public async Task Video_room_has_a_fullscreen_control_and_its_client_assets()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var page = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("id=\"btn-fullscreen\"", html);
        Assert.Contains("Full screen", html);
        Assert.Contains("aria-pressed=\"false\"", html);

        var js = await client.GetAsync("/js/video-call.js");
        Assert.Equal(HttpStatusCode.OK, js.StatusCode);
        var script = await js.Content.ReadAsStringAsync();
        Assert.Contains("requestFullscreen", script);
        Assert.Contains("fullscreenchange", script);
        Assert.Contains("Exit full screen", script);
        Assert.Contains("AdmitParticipant", script);
        Assert.Contains("WaitingUpdated", script);
        Assert.Contains("Admitted", script);
        Assert.Contains("DoctorJoined", script);
        Assert.Contains("Patient waiting in the waiting room", script);

        var css = await client.GetAsync("/css/care-extras.css");
        Assert.Equal(HttpStatusCode.OK, css.StatusCode);
        var styles = await css.Content.ReadAsStringAsync();
        Assert.Contains(".call-room.is-fullscreen", styles);
        Assert.Contains(".call-waiting", styles);
    }

    [Fact]
    public async Task Appointment_details_notification_link_redirects_owners_to_the_video_room_or_visit_list()
    {
        // Patient and doctor owners of the active online visit (#1) land in the video room.
        using var patient = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var patientDetails = await patient.As(Roles.Patient, "pat-user-1").GetAsync("/Appointments/Details/1");
        Assert.Equal(HttpStatusCode.Redirect, patientDetails.StatusCode);
        Assert.Equal("/Consultations/Room/1", patientDetails.Headers.Location!.ToString());

        using var doctor = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var doctorDetails = await doctor.As(Roles.Doctor, "doc-user-1").GetAsync("/Appointments/Details/1");
        Assert.Equal(HttpStatusCode.Redirect, doctorDetails.StatusCode);
        Assert.Equal("/Consultations/Room/1", doctorDetails.Headers.Location!.ToString());

        // An in-clinic visit sends the patient to the right tab and the doctor to the dashboard.
        var inClinicPatient = await patient.GetAsync("/Appointments/Details/2");
        Assert.Equal(HttpStatusCode.Redirect, inClinicPatient.StatusCode);
        Assert.Equal("/Appointments?tab=upcoming", inClinicPatient.Headers.Location!.ToString());

        using var doctorTwo = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var inClinicDoctor = await doctorTwo.As(Roles.Doctor, "doc-user-2").GetAsync("/Appointments/Details/2");
        Assert.Equal(HttpStatusCode.Redirect, inClinicDoctor.StatusCode);
        Assert.Equal("/Dashboard/Doctor", inClinicDoctor.Headers.Location!.ToString());

        // Other patients / doctors cannot open someone else's appointment link.
        using var otherPatient = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var deniedPatient = await otherPatient.As(Roles.Patient, "pat-user-2").GetAsync("/Appointments/Details/1");
        Assert.Equal(HttpStatusCode.Redirect, deniedPatient.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", deniedPatient.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        var deniedDoctor = await doctorTwo.GetAsync("/Appointments/Details/1");
        Assert.Equal(HttpStatusCode.Redirect, deniedDoctor.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", deniedDoctor.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        var missing = await patient.GetAsync("/Appointments/Details/999999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Joining_near_appointment_time_notifies_the_other_participant_with_a_clickable_room_link()
    {
        var store = _factory.Services.GetRequiredService<FakeStore>();
        var start = DateTime.UtcNow.AddMinutes(5);
        var appointment = new AppointmentDto(9111, "MC-009111", 1, "Dr. Salma Hassan", "Cardiology", 2, "Lisa Holloway",
            start, start.AddMinutes(30), AppointmentStatus.Confirmed, AppointmentType.Consultation, null, 450m, ConsultationMode.Online);
        lock (store.Lock) store.Appointments.Add(appointment);

        using (var scope = _factory.Services.CreateScope())
        {
            var notifier = scope.ServiceProvider.GetRequiredService<IConsultationJoinNotifier>();
            await notifier.NotifyPeerAsync(appointment, Roles.Patient);
            await notifier.NotifyPeerAsync(appointment, Roles.Doctor);
        }

        // The doctor's bell gets the patient-waiting notice with the room as its destination.
        using var doctor = _factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");
        var doctorRecent = await doctor.GetAsync("/Notifications/Recent");
        Assert.Equal(HttpStatusCode.OK, doctorRecent.StatusCode);
        var doctorJson = await doctorRecent.Content.ReadAsStringAsync();
        Assert.Contains("Patient is waiting in the video room", doctorJson);
        Assert.Contains("\"link\":\"/Consultations/Room/9111\"", doctorJson);
        var doctorRoom = await doctor.GetAsync("/Consultations/Room/9111");
        Assert.Equal(HttpStatusCode.OK, doctorRoom.StatusCode);

        // The patient gets the doctor-waiting notice pointing at the same room.
        using var patient = _factory.CreateHttpsClient();
        patient.As(Roles.Patient, "pat-user-2");
        var patientRecent = await patient.GetAsync("/Notifications/Recent");
        Assert.Equal(HttpStatusCode.OK, patientRecent.StatusCode);
        var patientJson = await patientRecent.Content.ReadAsStringAsync();
        Assert.Contains("Doctor is waiting in the video room", patientJson);
        Assert.Contains("\"link\":\"/Consultations/Room/9111\"", patientJson);
        var patientRoom = await patient.GetAsync("/Consultations/Room/9111");
        Assert.Equal(HttpStatusCode.OK, patientRoom.StatusCode);
    }

    [Fact]
    public async Task Doctor_must_confirm_a_pending_online_request_before_joining_the_video_room()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        using var doctor = factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");

        // Pending online request #3 is not joinable by the doctor yet.
        var pendingRoom = await doctor.GetAsync("/Consultations/Room/3");
        Assert.Equal(HttpStatusCode.Redirect, pendingRoom.StatusCode);
        Assert.Equal("/Dashboard/Doctor", pendingRoom.Headers.Location!.ToString());

        var dashboardRaw = await (await doctor.GetAsync("/Dashboard/Doctor")).Content.ReadAsStringAsync();
        var dashboardHtml = WebUtility.HtmlDecode(dashboardRaw);
        Assert.Contains("Confirm this appointment request before joining the video consultation.", dashboardHtml);
        Assert.DoesNotContain("/Consultations/Room/3", dashboardRaw);

        // Confirming the request opens the doctor's video room.
        var token = AntiforgeryToken(dashboardRaw);
        var confirm = await doctor.PostAsync("/Dashboard/ConfirmAppointment", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["id"] = "3"
        }));
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Equal(AppointmentStatus.Confirmed, store.Appointments.Single(a => a.Id == 3).Status);

        var confirmedRoom = await doctor.GetAsync("/Consultations/Room/3");
        Assert.Equal(HttpStatusCode.OK, confirmedRoom.StatusCode);
        var roomHtml = await confirmedRoom.Content.ReadAsStringAsync();
        Assert.Contains("data-self-role=\"Doctor\"", roomHtml);
        Assert.Contains("id=\"btn-prescribe\"", roomHtml);
        Assert.Contains("id=\"rx-panel\"", roomHtml);
        Assert.Contains("id=\"waiting-room\"", roomHtml);
        Assert.Contains("id=\"waiting-list\"", roomHtml);
        Assert.Contains("Waiting room", roomHtml);
        Assert.Contains("No one is waiting right now", roomHtml);
        Assert.Contains("Lisa Holloway", roomHtml);
        Assert.Contains("consultation-prescription.js", roomHtml);
    }

    [Fact]
    public async Task Patient_can_wait_in_a_pending_online_room_without_doctor_prescription_or_waiting_room_controls()
    {
        using var factory = new MediCareWebFactory();
        using var patient = factory.CreateHttpsClient();
        var page = await patient.As(Roles.Patient, "pat-user-2").GetAsync("/Consultations/Room/3");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("data-video-room", html);
        Assert.Contains("You are in the waiting room", html);
        Assert.Contains("The doctor will admit you to the video consultation when ready.", html);
        Assert.DoesNotContain("id=\"btn-prescribe\"", html);
        Assert.DoesNotContain("id=\"rx-panel\"", html);
        Assert.DoesNotContain("id=\"waiting-room\"", html);
        Assert.DoesNotContain("id=\"waiting-list\"", html);
    }

    [Fact]
    public async Task Video_room_allows_only_the_appointment_patient_and_doctor()
    {
        using var patient = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var patientPage = await patient.As(Roles.Patient, "pat-user-1").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.OK, patientPage.StatusCode);
        var patientHtml = await patientPage.Content.ReadAsStringAsync();
        Assert.Contains("data-video-room", patientHtml);
        Assert.Contains("data-appointment-id=\"1\"", patientHtml);
        Assert.Contains("video-call.js", patientHtml);

        using var doctor = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var doctorPage = await doctor.As(Roles.Doctor, "doc-user-1").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.OK, doctorPage.StatusCode);
        Assert.Contains("data-self-role=\"Doctor\"", await doctorPage.Content.ReadAsStringAsync());

        using var otherPatient = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var denied = await otherPatient.As(Roles.Patient, "pat-user-2").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", denied.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        using var otherDoctor = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var deniedDoctor = await otherDoctor.As(Roles.Doctor, "doc-user-2").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.Redirect, deniedDoctor.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", deniedDoctor.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        using var admin = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var deniedAdmin = await admin.As(Roles.Admin, "dev-admin").GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.Redirect, deniedAdmin.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", deniedAdmin.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        using var anonymous = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var login = await anonymous.AsAnonymous().GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.StartsWith("/Account/Login", login.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task In_person_appointment_has_no_video_room()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var response = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Consultations/Room/2");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Appointments", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Video_hub_negotiate_requires_sign_in_and_is_mapped()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var anonymous = await client.AsAnonymous().PostAsync("/hubs/video/negotiate?negotiateVersion=1", new StringContent(""));
        Assert.True(anonymous.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized);

        var signedIn = await client.As(Roles.Doctor, "doc-user-1").PostAsync("/hubs/video/negotiate?negotiateVersion=1", new StringContent(""));
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Contains("connectionToken", await signedIn.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Checkout_is_a_demo_simulation_and_is_patient_scoped()
    {
        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var wallet = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Payments/Checkout/2");
        Assert.Equal(HttpStatusCode.OK, wallet.StatusCode);
        var html = await wallet.Content.ReadAsStringAsync();
        Assert.Contains("Simulated payment gateway", html);
        Assert.Contains("Pay 300 EGP now (demo)", html);
        Assert.Contains("No real money is taken", html);
        Assert.DoesNotContain("type=\"password\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CardNumber", html, StringComparison.OrdinalIgnoreCase);

        // Cash booking: nothing to pay online.
        var cash = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Payments/Checkout/1");
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode);
        Assert.Contains("nothing to pay online", await cash.Content.ReadAsStringAsync());

        using var otherPatient = _factory.CreateHttpsClient(allowAutoRedirect: false);
        var denied = await otherPatient.As(Roles.Patient, "pat-user-2").GetAsync("/Payments/Checkout/2");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/Home/AccessDenied", denied.Headers.Location!.AbsolutePath, StringComparison.OrdinalIgnoreCase);

        var missing = await client.As(Roles.Patient, "pat-user-1").GetAsync("/Payments/Checkout/9999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Doctor_schedule_shows_mode_and_join_now_and_has_no_vacation_section()
    {
        using var doctor = _factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");

        // Seeded #1/#3 (online) are tomorrow; seeded #4 (in-clinic) is the day after, which may fall in the next week.
        var onlineWeek = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var onlinePage = await doctor.GetAsync($"/Schedule?week={onlineWeek}");
        Assert.Equal(HttpStatusCode.OK, onlinePage.StatusCode);
        var onlineHtml = await onlinePage.Content.ReadAsStringAsync();

        Assert.Contains("data-mode=\"Online\"", onlineHtml);
        Assert.Contains("is-online", onlineHtml);
        Assert.Contains("id=\"sm-mode\"", onlineHtml);
        Assert.Contains("id=\"sm-join\"", onlineHtml);
        Assert.Contains("Join now", onlineHtml);
        Assert.Contains("'/Consultations/Room/'", onlineHtml);
        Assert.DoesNotContain("Vacation days", onlineHtml);
        Assert.DoesNotContain("AddVacation", onlineHtml);
        Assert.DoesNotContain("Block these days", onlineHtml);

        var offlineWeek = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var offlinePage = await doctor.GetAsync($"/Schedule?week={offlineWeek}");
        Assert.Equal(HttpStatusCode.OK, offlinePage.StatusCode);
        Assert.Contains("data-mode=\"InPerson\"", await offlinePage.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Doctor_dashboard_and_admin_appointments_show_mode_and_join_links()
    {
        using var doctor = _factory.CreateHttpsClient();
        var doctorPage = await doctor.As(Roles.Doctor, "doc-user-1").GetAsync("/Dashboard/Doctor");
        Assert.Equal(HttpStatusCode.OK, doctorPage.StatusCode);
        var doctorHtml = await doctorPage.Content.ReadAsStringAsync();
        Assert.Contains("Online video", doctorHtml);
        Assert.Contains("Join video call", doctorHtml);
        Assert.Contains("/Consultations/Room/1", doctorHtml);
        Assert.DoesNotContain("/Consultations/Room/3", doctorHtml);  // pending online requests need confirmation first

        using var admin = _factory.CreateHttpsClient();
        var adminPage = await admin.As(Roles.Admin, "dev-admin").GetAsync("/Admin/Appointments");
        Assert.Equal(HttpStatusCode.OK, adminPage.StatusCode);
        var adminHtml = await adminPage.Content.ReadAsStringAsync();
        Assert.Contains("<th>Mode</th>", adminHtml);
        Assert.Contains("<th>Payment</th>", adminHtml);
        Assert.Contains("Online video", adminHtml);
    }

    [Fact]
    public async Task Booking_with_card_goes_to_demo_checkout_and_paying_marks_it_paid()
    {
        var store = _factory.Services.GetRequiredService<FakeStore>();
        var availability = new FakeAvailabilityService(store);
        var slots = (await availability.GetSlotsAsync(1, DateTime.UtcNow, DateTime.UtcNow.AddDays(10))).Data!;
        var slot = slots.First(s => s.Available);

        using var client = _factory.CreateHttpsClient(allowAutoRedirect: false);
        client.As(Roles.Patient, "pat-user-1");

        var bookPage = await client.GetAsync("/Book/1");
        Assert.Equal(HttpStatusCode.OK, bookPage.StatusCode);
        var token = AntiforgeryToken(await bookPage.Content.ReadAsStringAsync());

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["DoctorId"] = "1",
            ["Start"] = slot.StartUtc.ToString("O", CultureInfo.InvariantCulture),
            ["Type"] = "Consultation",
            ["Reason"] = "Online follow-up",
            ["Mode"] = "Online",
            ["PaymentMethod"] = "Card"
        });
        var created = await client.PostAsync("/Book/Create", form);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var checkoutLocation = created.Headers.Location!.ToString();
        Assert.StartsWith("/Payments/Checkout/", checkoutLocation, StringComparison.OrdinalIgnoreCase);
        var appointmentId = int.Parse(checkoutLocation.Split('/').Last(), CultureInfo.InvariantCulture);

        var checkoutPage = await client.GetAsync(checkoutLocation);
        Assert.Equal(HttpStatusCode.OK, checkoutPage.StatusCode);
        var checkoutHtml = await checkoutPage.Content.ReadAsStringAsync();
        Assert.Contains("Simulated payment gateway", checkoutHtml);
        Assert.Contains("Pay 450 EGP now (demo)", checkoutHtml);

        var payToken = AntiforgeryToken(checkoutHtml);
        var paid = await client.PostAsync($"/Payments/Pay/{appointmentId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = payToken
        }));
        Assert.Equal(HttpStatusCode.Redirect, paid.StatusCode);
        Assert.Equal($"/Book/Confirmation/{appointmentId}", paid.Headers.Location!.ToString());

        var confirmation = await client.GetAsync($"/Book/Confirmation/{appointmentId}");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        var confirmationHtml = await confirmation.Content.ReadAsStringAsync();
        Assert.Contains("Online video consultation", confirmationHtml);
        Assert.Contains("Paid", confirmationHtml);

        var appointments = await client.GetAsync("/Appointments");
        var appointmentsHtml = await appointments.Content.ReadAsStringAsync();
        Assert.Contains($"/Consultations/Room/{appointmentId}", appointmentsHtml);
        Assert.Contains("Paid · Card", appointmentsHtml);

        // The booking and the payment are stored with the patient's choices.
        var appointment = store.Appointments.Single(a => a.Id == appointmentId);
        Assert.Equal(ConsultationMode.Online, appointment.Mode);
        Assert.Equal(PaymentMethod.Card, store.Payments.Single(p => p.AppointmentId == appointmentId).Method);
        Assert.Equal(PaymentStatus.Paid, store.Payments.Single(p => p.AppointmentId == appointmentId).Status);
    }
}
