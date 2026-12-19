using System.Globalization;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Mohamed. Booking page: slots list, the patient confirms on the ticket, the service books.
[Authorize(Roles = Roles.Patient)]
public class BookController : Controller
{
    private readonly IDoctorDiscoveryService _discovery;
    private readonly IAppointmentService _appointments;
    private readonly IPaymentService _payments;
    private readonly IClinicClock _clock;

    public BookController(IDoctorDiscoveryService discovery, IAppointmentService appointments, IPaymentService payments, IClinicClock clock)
    {
        _discovery = discovery;
        _appointments = appointments;
        _payments = payments;
        _clock = clock;
    }

    [HttpGet("Book/{doctorId:int}")]
    public async Task<IActionResult> Index(int doctorId, string? startUtc, CancellationToken ct)
    {
        var doctor = await _discovery.GetProfileAsync(doctorId, ct);
        if (!doctor.Success) return NotFound();
        string? prefillUtc = null;
        string? prefillWhen = null;
        if (TimeParsing.TryUtc(startUtc, out var parsedUtc) && parsedUtc > _clock.UtcNow)
        {
            prefillUtc = parsedUtc.ToString("O", CultureInfo.InvariantCulture);
            prefillWhen = _clock.ToClinicTime(parsedUtc).ToString("dddd d MMMM, HH:mm", CultureInfo.InvariantCulture);
        }
        return View(new BookViewModel(doctor.Data!, Url.Content($"~/api/doctors/{doctorId}/slots"), null, prefillUtc, prefillWhen));
    }

    [HttpPost("Book/Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BookInput input, CancellationToken ct)
    {
        var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();

        if (!ModelState.IsValid || !TimeParsing.TryUtc(input.Start, out var startUtc))
        {
            var errMsg = BookingMessages.For(ErrorCodes.Invalid);
            if (isAjax) return BadRequest(new { success = false, message = errMsg });
            TempData.Error(errMsg);
            return Redirect($"/Book/{input.DoctorId}");
        }

        var result = await _appointments.BookAsync(
            new BookAppointmentRequest(input.DoctorId, patientId.Value, startUtc, input.Type, input.Reason, input.Mode, input.PaymentMethod), ct);
        if (!result.Success)
        {
            var errMsg = ErrorMessages.For(result);
            if (isAjax) return BadRequest(new { success = false, message = errMsg });
            TempData.Error(errMsg);
            return Redirect($"/Book/{input.DoctorId}");
        }

        var booked = result.Data!;
        var localWhen = _clock.ToClinicTime(booked.StartUtc)
            .ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture);
        var modeNote = booked.Mode == ConsultationMode.Online ? " Online video consultation." : "";
        var successMsg = $"Booking received (Ref {booked.BookingReference}) \u2014 {booked.DoctorName} on {localWhen}.{modeNote} The doctor will confirm your request.";

        // Card and wallet bookings go straight to the simulated checkout; cash is paid at the clinic.
        var checkoutUrl = input.PaymentMethod is PaymentMethod.Card or PaymentMethod.Wallet
            ? Url.Action(nameof(PaymentsController.Checkout), "Payments", new { id = booked.Id })
            : null;

        if (isAjax)
        {
            return Ok(new
            {
                success = true,
                reference = booked.BookingReference,
                message = successMsg,
                redirectUrl = checkoutUrl
            });
        }

        if (checkoutUrl is not null) return Redirect(checkoutUrl);

        TempData.Success(successMsg);
        return RedirectToAction(nameof(Confirmation), new { id = booked.Id });
    }

    [HttpGet("Book/Confirmation/{id:int}")]
    public async Task<IActionResult> Confirmation(int id, CancellationToken ct)
    {
        var result = await _appointments.GetByIdAsync(id, ct);
        if (!result.Success) return NotFound();
        var patientId = User.GetPatientId();
        if (result.Data!.PatientId != patientId) return Forbid();

        PaymentDto? payment = null;
        if (patientId is int pid)
        {
            var paymentResult = await _payments.GetForAppointmentAsync(id, pid, ct);
            if (paymentResult.Success) payment = paymentResult.Data;
        }

        var local = _clock.ToClinicTime(result.Data.StartUtc).ToString("dddd d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        return View(new ConfirmationViewModel(result.Data, local, payment));
    }
}
