namespace MediCare.Data.Enums;

// FROZEN from 29 Nov: never change existing values, only append new ones at the end.
public enum AppointmentStatus { Pending = 0, Confirmed = 1, Rejected = 2, Cancelled = 3, Completed = 4 }
public enum AppointmentType { Consultation = 0, FollowUp = 1, Emergency = 2 }
public enum DoctorStatus { Pending = 0, Approved = 1, Rejected = 2, Suspended = 3 }
public enum NotificationType
{
    AppointmentBooked = 0, AppointmentConfirmed = 1, AppointmentRejected = 2, AppointmentCancelled = 3,
    AppointmentReminder = 4, PrescriptionReady = 5, RecordAdded = 6, DoctorApproved = 7, DoctorRejected = 8, System = 9,
    DoctorSuspended = 10,          // appended 1 Dec for admin doctor suspension
    AppointmentRescheduled = 11,   // appended from Mohamed's booking implementation
    ConsultationPatientWaiting = 12, // patient joined the video room near the appointment time (notifies the doctor)
    ConsultationDoctorWaiting = 13   // doctor joined the video room near the appointment time (notifies the patient)
}

// Added 1 Dec for the Payments tables in the database design (PaymentStatus, PaymentType lookups; Method column).
public enum PaymentStatus { Pending = 0, Paid = 1, Refunded = 2, Failed = 3 }
public enum PaymentMethod { Cash = 0, Card = 1, Wallet = 2 }
public enum PaymentType { ConsultationFee = 0, Refund = 1 }

// Appended for the visit mode: the patient chooses an in-clinic (offline) visit or an online video consultation.
public enum ConsultationMode { InPerson = 0, Online = 1 }
