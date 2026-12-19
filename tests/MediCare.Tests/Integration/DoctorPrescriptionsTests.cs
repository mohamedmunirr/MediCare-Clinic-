using System.Net;
using System.Text.RegularExpressions;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace MediCare.Tests.Integration;

// End-to-end doctor flow for prescriptions issued directly for a patient, without a visit record.
public class DoctorPrescriptionsTests
{
    private static string AntiforgeryToken(string html)
    {
        var tag = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(tag.Success, "Antiforgery token input was not found in the page.");
        var value = Regex.Match(tag.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(value.Success, "Antiforgery token value was not found.");
        return value.Groups[1].Value;
    }

    private static Dictionary<string, string> StandaloneForm(string token, string medication = "Sumatriptan") => new()
    {
        ["__RequestVerificationToken"] = token,
        ["MedicalRecordId"] = "",
        ["Diagnosis"] = "Migraine",
        ["Notes"] = "Hydrate and rest.",
        ["ValidDays"] = "30",
        ["Items[0].Medication"] = medication,
        ["Items[0].Dosage"] = "50 mg",
        ["Items[0].Frequency"] = "At onset",
        ["Items[0].DurationDays"] = "7"
    };

    [Fact]
    public async Task My_patients_and_medical_records_offer_standalone_prescription_creation()
    {
        using var factory = new MediCareWebFactory();
        using var doctor = factory.CreateHttpsClient();

        var patients = await doctor.As(Roles.Doctor, "doc-user-1").GetAsync("/MyPatients");
        Assert.Equal(HttpStatusCode.OK, patients.StatusCode);
        var patientsHtml = await patients.Content.ReadAsStringAsync();
        Assert.Contains("/DoctorPrescriptions/Create?patientId=1", patientsHtml);
        Assert.Contains("New prescription", patientsHtml);

        var records = await doctor.GetAsync("/MedicalRecords/Index?patientId=1");
        Assert.Equal(HttpStatusCode.OK, records.StatusCode);
        var recordsHtml = await records.Content.ReadAsStringAsync();
        Assert.Contains("/DoctorPrescriptions/Create?patientId=1", recordsHtml);
        Assert.Contains("Create prescription", recordsHtml);
    }

    [Fact]
    public async Task Doctor_creates_a_standalone_prescription_and_opens_its_details()
    {
        using var factory = new MediCareWebFactory();
        using var doctor = factory.CreateHttpsClient();

        var form = await doctor.As(Roles.Doctor, "doc-user-1")
            .GetAsync("/DoctorPrescriptions/Create?patientId=1");
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);

        var formHtml = await form.Content.ReadAsStringAsync();
        Assert.Contains("NO VISIT RECORD", formHtml);
        Assert.Contains("No visit record", formHtml);
        Assert.Contains("Ahmed Mansour", formHtml);
        Assert.Contains("name=\"Diagnosis\"", formHtml);
        Assert.Contains("name=\"MedicalRecordId\"", formHtml);

        var token = AntiforgeryToken(formHtml);
        var created = await doctor.PostAsync(
            "/DoctorPrescriptions/Create?patientId=1",
            new FormUrlEncodedContent(StandaloneForm(token)));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        var location = created.Headers.Location!.ToString();
        Assert.StartsWith("/DoctorPrescriptions/Details/", location);
        Assert.Contains("patientId=1", location);

        var details = await doctor.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Contains("Migraine", detailsHtml);
        Assert.Contains("Sumatriptan", detailsHtml);
        Assert.Contains("Ahmed Mansour", detailsHtml);
        Assert.Contains("Hydrate and rest.", detailsHtml);

        using var otherDoctor = factory.CreateHttpsClient();
        var forbidden = await otherDoctor.As(Roles.Doctor, "doc-user-2").GetAsync(location);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);

        // The standalone prescription reaches the patient's history and printable sheet.
        var prescriptionId = Regex.Match(location, @"/Details/(\d+)").Groups[1].Value;
        using var patient = factory.CreateHttpsClient();
        var history = await patient.As(Roles.Patient, "pat-user-1").GetAsync("/Prescriptions");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var historyHtml = await history.Content.ReadAsStringAsync();
        Assert.Contains("RX-", historyHtml);
        Assert.Contains("Migraine", historyHtml);

        var print = await patient.GetAsync($"/Prescriptions/Print/{prescriptionId}");
        Assert.Equal(HttpStatusCode.OK, print.StatusCode);
        var printHtml = await print.Content.ReadAsStringAsync();
        Assert.Contains("Migraine", printHtml);
        Assert.Contains("Sumatriptan", printHtml);
        Assert.DoesNotContain("Download PDF", printHtml);
    }

    [Fact]
    public async Task Standalone_prescription_creation_requires_an_existing_doctor_patient_relationship()
    {
        using var factory = new MediCareWebFactory();
        using var doctor = factory.CreateHttpsClient();

        // Patient 6 has only ever booked with doctor 5.
        var response = await doctor.As(Roles.Doctor, "doc-user-1")
            .GetAsync("/DoctorPrescriptions/Create?patientId=6");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Home/AccessDenied", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Doctor_can_save_a_prescription_from_the_video_room_without_leaving_the_call()
    {
        using var factory = new MediCareWebFactory();
        using var doctor = factory.CreateHttpsClient();
        doctor.As(Roles.Doctor, "doc-user-1");

        var room = await doctor.GetAsync("/Consultations/Room/1");
        Assert.Equal(HttpStatusCode.OK, room.StatusCode);
        var roomHtml = await room.Content.ReadAsStringAsync();
        Assert.Contains("action=\"/DoctorPrescriptions/Create?patientId=1\"", roomHtml);

        var token = AntiforgeryToken(roomHtml);
        using var validRequest = new HttpRequestMessage(HttpMethod.Post, "/DoctorPrescriptions/Create?patientId=1")
        {
            Content = new FormUrlEncodedContent(StandaloneForm(token, "Amoxicillin"))
        };
        validRequest.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var created = await doctor.SendAsync(validRequest);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var json = await created.Content.ReadAsStringAsync();
        Assert.Contains("\"success\":true", json);
        Assert.Contains("\"number\":\"RX-", json);
        Assert.Contains("\"detailsUrl\":\"/DoctorPrescriptions/Details/", json);
        var detailsUrl = Regex.Match(json, "\"detailsUrl\":\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains("patientId=1", detailsUrl);

        var details = await doctor.GetAsync(detailsUrl);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Contains("Amoxicillin", detailsHtml);
        Assert.Contains("Migraine", detailsHtml);

        // Validation failures come back as JSON for the in-call panel.
        using var invalidRequest = new HttpRequestMessage(HttpMethod.Post, "/DoctorPrescriptions/Create?patientId=1")
        {
            Content = new FormUrlEncodedContent(StandaloneForm(token, medication: ""))
        };
        invalidRequest.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var invalid = await doctor.SendAsync(invalidRequest);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var invalidJson = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("\"success\":false", invalidJson);
        Assert.Contains("\"errors\":", invalidJson);
    }

    [Fact]
    public async Task Visit_linked_prescription_creation_still_uses_the_record_diagnosis()
    {
        using var factory = new MediCareWebFactory();
        var store = factory.Services.GetRequiredService<FakeStore>();
        lock (store.Lock)
        {
            store.Records.Add(new MedicalRecordDto(
                901, 8, 1, 1, "Headaches", "Tension headache", "Rest and hydration",
                DateTime.UtcNow, Array.Empty<DocumentDto>()));
        }

        using var doctor = factory.CreateHttpsClient();
        var form = await doctor.As(Roles.Doctor, "doc-user-1")
            .GetAsync("/DoctorPrescriptions/Create?medicalRecordId=901&patientId=1");
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);

        var formHtml = await form.Content.ReadAsStringAsync();
        Assert.Contains("RECORD #901", formHtml);
        Assert.Contains("Tension headache", formHtml);

        var token = AntiforgeryToken(formHtml);
        var fields = StandaloneForm(token, "Paracetamol");
        fields["MedicalRecordId"] = "901";
        fields["Diagnosis"] = "";

        var created = await doctor.PostAsync(
            "/DoctorPrescriptions/Create?patientId=1",
            new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        var details = await doctor.GetAsync(created.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Contains("Tension headache", detailsHtml);
        Assert.Contains("Paracetamol", detailsHtml);
    }
}
