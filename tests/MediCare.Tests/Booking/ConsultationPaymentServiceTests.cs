using MediCare.Data.Enums;
using MediCare.Data.Seed;
using MediCare.Services.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Services.Implementations.Booking;
using MediCare.Services.Implementations.Payments;
using MediCare.Services.Infrastructure;
using MediCare.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Booking;

// Consultation mode + payment option: real services on in-memory SQLite and the in-memory Fakes, same rules.
public class ConsultationPaymentServiceTests
{
    private static AppointmentService CreateAppointmentService(TestDb db, StubAvailabilityService availability, FakeStore store) =>
        new(db.Db, db.Uow, availability, new FakeWorkingHoursService(store), new AppointmentFactory(),
            new FakeNotificationService(store, NullLogger<FakeNotificationService>.Instance), new NotificationFactory(),
            new ClinicClock(), NullLogger<AppointmentService>.Instance);

    private static async Task<DateTime> FindFreeSlotAsync(TestDb db, int doctorId)
    {
        var day = DateTime.UtcNow.Date.AddDays(10);
        for (var i = 0; i < 16; i++)
        {
            var slot = day.AddHours(8).AddMinutes(i * 30);
            var taken = await db.Db.Appointments.AnyAsync(a => a.DoctorId == doctorId && a.StartUtc == slot
                && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Completed));
            if (!taken) return DateTime.SpecifyKind(slot, DateTimeKind.Utc);
        }
        throw new InvalidOperationException("No free slot found for the test.");
    }

    [Fact]
    public async Task Booking_saves_mode_and_creates_pending_payment_then_pay_then_cancel_refunds()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var store = new FakeStore(DateTime.UtcNow);
        var start = await FindFreeSlotAsync(db, doctorId: 1);
        var availability = new StubAvailabilityService().Open(1, DateOnly.FromDateTime(start), start);
        var appointments = CreateAppointmentService(db, availability, store);
        var payments = new PaymentService(db.Db, new ClinicClock());

        var booked = await appointments.BookAsync(new BookAppointmentRequest(1, 1, start, AppointmentType.Consultation,
            "Video review", ConsultationMode.Online, PaymentMethod.Card));
        Assert.True(booked.Success, booked.ErrorCode);
        var appt = booked.Data!;
        Assert.Equal(ConsultationMode.Online, appt.Mode);
        Assert.Equal(AppointmentStatus.Pending, appt.Status);
        Assert.Equal(450m, appt.Fee);

        db.Db.ChangeTracker.Clear();
        var saved = await db.Db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appt.Id);
        Assert.Equal(ConsultationMode.Online, saved.Mode);
        var payment = await db.Db.Payments.AsNoTracking().SingleAsync(p => p.AppointmentId == appt.Id);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(PaymentMethod.Card, payment.Method);
        Assert.Equal(PaymentType.ConsultationFee, payment.Type);
        Assert.Equal(450m, payment.Amount);
        Assert.Equal(start, payment.DueDateUtc);
        Assert.Null(payment.PaidAtUtc);

        var fetched = await payments.GetForAppointmentAsync(appt.Id, 1);
        Assert.True(fetched.Success);
        Assert.True(fetched.Data!.CanPayOnline);

        var paid = await payments.PayAsync(appt.Id, 1);
        Assert.True(paid.Success, paid.ErrorCode);
        Assert.Equal(PaymentStatus.Paid, paid.Data!.Status);
        Assert.NotNull(paid.Data.PaidAtUtc);

        var again = await payments.PayAsync(appt.Id, 1);
        Assert.False(again.Success);
        Assert.Equal(ErrorCodes.InvalidState, again.ErrorCode);

        var cancelled = await appointments.CancelAsync(appt.Id, 1);
        Assert.True(cancelled.Success, cancelled.ErrorCode);
        db.Db.ChangeTracker.Clear();
        var refunded = await db.Db.Payments.AsNoTracking().SingleAsync(p => p.AppointmentId == appt.Id);
        Assert.Equal(PaymentStatus.Refunded, refunded.Status);
    }

    [Fact]
    public async Task Booking_rejects_an_undefined_mode_or_payment_method()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var store = new FakeStore(DateTime.UtcNow);
        var start = await FindFreeSlotAsync(db, doctorId: 1);
        var availability = new StubAvailabilityService().Open(1, DateOnly.FromDateTime(start), start);
        var appointments = CreateAppointmentService(db, availability, store);

        var badMode = await appointments.BookAsync(new BookAppointmentRequest(1, 1, start, AppointmentType.Consultation, null, (ConsultationMode)99));
        Assert.False(badMode.Success);
        Assert.Equal(ErrorCodes.Invalid, badMode.ErrorCode);

        var badPay = await appointments.BookAsync(new BookAppointmentRequest(1, 1, start, AppointmentType.Consultation, null, ConsultationMode.InPerson, (PaymentMethod)99));
        Assert.False(badPay.Success);
        Assert.Equal(ErrorCodes.Invalid, badPay.ErrorCode);
        Assert.False(await db.Db.Appointments.AnyAsync(a => a.StartUtc == start));
    }

    [Fact]
    public async Task Completing_a_cash_booking_marks_the_pending_payment_paid()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var store = new FakeStore(DateTime.UtcNow);
        var start = await FindFreeSlotAsync(db, doctorId: 2);
        var availability = new StubAvailabilityService().Open(2, DateOnly.FromDateTime(start), start);
        var appointments = CreateAppointmentService(db, availability, store);
        var payments = new PaymentService(db.Db, new ClinicClock());

        var booked = await appointments.BookAsync(new BookAppointmentRequest(2, 1, start, Reason: "Checkup"));
        Assert.True(booked.Success, booked.ErrorCode);
        var id = booked.Data!.Id;
        Assert.Equal(ConsultationMode.InPerson, booked.Data.Mode);

        var payOnline = await payments.PayAsync(id, 1);
        Assert.False(payOnline.Success);
        Assert.Equal(ErrorCodes.Invalid, payOnline.ErrorCode);   // cash is collected at the clinic

        Assert.True((await appointments.ConfirmAsync(id, 2)).Success);
        Assert.True((await appointments.CompleteAsync(id)).Success);

        db.Db.ChangeTracker.Clear();
        var row = await db.Db.Payments.AsNoTracking().SingleAsync(p => p.AppointmentId == id);
        Assert.Equal(PaymentStatus.Paid, row.Status);
        Assert.Equal(PaymentMethod.Cash, row.Method);
        Assert.NotNull(row.PaidAtUtc);
    }

    [Fact]
    public async Task Payment_service_enforces_ownership_method_and_state_on_seeded_data()
    {
        using var db = new TestDb();
        await DbSeeder.SeedAsync(db.Db, includeDemoData: true);
        var svc = new PaymentService(db.Db, new ClinicClock());

        // Seeded #2 is patient 1's pending wallet payment.
        var wallet = await svc.GetForAppointmentAsync(2, 1);
        Assert.True(wallet.Success);
        Assert.Equal(PaymentMethod.Wallet, wallet.Data!.Method);
        Assert.True(wallet.Data.CanPayOnline);

        var otherPatient = await svc.GetForAppointmentAsync(2, 2);
        Assert.False(otherPatient.Success);
        Assert.Equal(ErrorCodes.NotAllowed, otherPatient.ErrorCode);

        var notMine = await svc.PayAsync(3, 1);
        Assert.False(notMine.Success);
        Assert.Equal(ErrorCodes.NotAllowed, notMine.ErrorCode);

        var cash = await svc.PayAsync(1, 1);
        Assert.False(cash.Success);
        Assert.Equal(ErrorCodes.Invalid, cash.ErrorCode);

        var paid = await svc.PayAsync(2, 1);
        Assert.True(paid.Success, paid.ErrorCode);
        Assert.Equal(PaymentStatus.Paid, paid.Data!.Status);
        Assert.NotNull(paid.Data.PaidAtUtc);
        db.Db.ChangeTracker.Clear();
        Assert.Equal(PaymentStatus.Paid, (await db.Db.Payments.AsNoTracking().SingleAsync(p => p.AppointmentId == 2)).Status);

        var batch = await svc.GetForAppointmentsAsync(new[] { 1, 2, 6, 999 });
        Assert.Equal(3, batch.Count);
        Assert.Equal(PaymentStatus.Paid, batch[6].Status);
    }

    [Fact]
    public async Task Fake_appointment_and_payment_flow_mirrors_the_real_rules()
    {
        var store = new FakeStore(DateTime.UtcNow);
        var availability = new FakeAvailabilityService(store);
        var appointments = new FakeAppointmentService(store, availability);
        var payments = new FakePaymentService(store);

        var slots = (await availability.GetSlotsAsync(1, DateTime.UtcNow, DateTime.UtcNow.AddDays(8))).Data!;
        var slot = slots.First(s => s.Available);
        var booked = await appointments.BookAsync(new BookAppointmentRequest(1, 1, slot.StartUtc, AppointmentType.Consultation,
            "Online review", ConsultationMode.Online, PaymentMethod.Card));
        Assert.True(booked.Success, booked.ErrorCode);
        var id = booked.Data!.Id;
        Assert.Equal(ConsultationMode.Online, booked.Data.Mode);

        var pending = await payments.GetForAppointmentAsync(id, 1);
        Assert.True(pending.Success);
        Assert.Equal(PaymentStatus.Pending, pending.Data!.Status);
        Assert.Equal(PaymentMethod.Card, pending.Data.Method);
        Assert.Equal(450m, pending.Data.Amount);
        Assert.True(pending.Data.CanPayOnline);

        var paid = await payments.PayAsync(id, 1);
        Assert.True(paid.Success, paid.ErrorCode);
        Assert.Equal(PaymentStatus.Paid, paid.Data!.Status);
        Assert.False((await payments.PayAsync(id, 1)).Success);

        Assert.True((await appointments.CancelAsync(id, 1)).Success);
        var afterCancel = await payments.GetForAppointmentAsync(id, 1);
        Assert.Equal(PaymentStatus.Refunded, afterCancel.Data!.Status);
    }

    [Fact]
    public async Task Fake_cash_booking_is_collected_when_the_visit_is_completed()
    {
        var store = new FakeStore(DateTime.UtcNow);
        var availability = new FakeAvailabilityService(store);
        var appointments = new FakeAppointmentService(store, availability);
        var payments = new FakePaymentService(store);

        var slots = (await availability.GetSlotsAsync(2, DateTime.UtcNow, DateTime.UtcNow.AddDays(8))).Data!;
        var slot = slots.First(s => s.Available);
        var booked = await appointments.BookAsync(new BookAppointmentRequest(2, 1, slot.StartUtc));
        Assert.True(booked.Success, booked.ErrorCode);
        var id = booked.Data!.Id;
        Assert.Equal(ConsultationMode.InPerson, booked.Data.Mode);

        var payOnline = await payments.PayAsync(id, 1);
        Assert.False(payOnline.Success);
        Assert.Equal(ErrorCodes.Invalid, payOnline.ErrorCode);

        Assert.True((await appointments.ConfirmAsync(id, 2)).Success);
        Assert.True((await appointments.CompleteAsync(id)).Success);
        var collected = await payments.GetForAppointmentAsync(id, 1);
        Assert.Equal(PaymentStatus.Paid, collected.Data!.Status);
        Assert.Equal(PaymentMethod.Cash, collected.Data.Method);
    }
}
