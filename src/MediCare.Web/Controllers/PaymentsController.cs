using System.Globalization;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Patient-facing consultation-fee checkout. There is no live payment gateway in this release: the checkout page and
// the Pay action simulate a card/wallet payment and never collect or store card details.
[Authorize(Roles = Roles.Patient)]
public class PaymentsController : Controller
{
    private readonly IAppointmentService _appointments;
    private readonly IPaymentService _payments;
    private readonly IClinicClock _clock;

    public PaymentsController(IAppointmentService appointments, IPaymentService payments, IClinicClock clock)
    {
        _appointments = appointments;
        _payments = payments;
        _clock = clock;
    }

    [HttpGet("Payments/Checkout/{id:int}")]
    public async Task<IActionResult> Checkout(int id, CancellationToken ct)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();

        var appointment = await _appointments.GetByIdAsync(id, ct);
        if (!appointment.Success || appointment.Data is null) return NotFound();
        if (appointment.Data.PatientId != patientId.Value) return Forbid();

        var payment = await _payments.GetForAppointmentAsync(id, patientId.Value, ct);
        if (!payment.Success || payment.Data is null) return NotFound();

        var local = _clock.ToClinicTime(appointment.Data.StartUtc)
            .ToString("dddd d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        return View(new PaymentCheckoutViewModel(appointment.Data, payment.Data, local));
    }

    [HttpPost("Payments/Pay/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(int id, CancellationToken ct)
    {
        var patientId = User.GetPatientId();
        if (patientId is null) return Forbid();

        var result = await _payments.PayAsync(id, patientId.Value, ct);
        if (!result.Success)
        {
            if (result.ErrorCode == ErrorCodes.NotAllowed) return Forbid();
            if (result.ErrorCode == ErrorCodes.NotFound) return NotFound();
            TempData.Error(ErrorMessages.For(result));
            return RedirectToAction(nameof(Checkout), new { id });
        }

        TempData.Success($"Payment of {result.Data!.Amount.ToString("0.##", CultureInfo.InvariantCulture)} EGP received (demo checkout). Your appointment is now paid.");
        return Redirect($"/Book/Confirmation/{id}");
    }
}
