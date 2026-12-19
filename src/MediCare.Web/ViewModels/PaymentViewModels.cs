using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.ViewModels;

// Simulated checkout page: the appointment plus its consultation-fee payment.
public record PaymentCheckoutViewModel(AppointmentDto Appointment, PaymentDto Payment, string LocalTime);
