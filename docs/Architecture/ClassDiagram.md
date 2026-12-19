# Class diagrams

Owner: Ashraf. Three views of the same code, from the bottom layer up. Only the important members are shown.
Rendered by GitHub; elsewhere paste into <https://mermaid.live>.

## 1. Domain entities (MediCare.Data/Entities)

```mermaid
classDiagram
    direction LR
    class ApplicationUser {
        +string Id
        +string FullName
        +string Email
        +string PhoneNumber
        +DateTime CreatedAtUtc
    }
    class PatientProfile {
        +int Id
        +string UserId
        +DateOnly? DateOfBirth
        +string? Gender
        +string? BloodType
        +string? Allergies
        +string? MedicalHistory
        +bool IsActive
    }
    class DoctorProfile {
        +int Id
        +string UserId
        +string City
        +decimal ConsultationFee
        +int SlotMinutes
        +DoctorStatus Status
        +string? ProfileImagePath
    }
    class Specialization {
        +int Id
        +string Name
        +bool IsActive
    }
    class DoctorSpecialization {
        +int DoctorId
        +int SpecializationId
        +bool IsPrimary
    }
    class WorkingHours {
        +int Id
        +DayOfWeek Day
        +TimeSpan StartTime
        +TimeSpan EndTime
        +bool IsOff
    }
    class DoctorVacation {
        +int Id
        +DateOnly FromDate
        +DateOnly ToDate
    }
    class Appointment {
        +int Id
        +string BookingReference
        +DateTime StartUtc
        +DateTime EndUtc
        +AppointmentStatus Status
        +AppointmentType Type
        +decimal Fee
        +DateTime? ReminderSentAtUtc
        +string? CancelReason
    }
    class Payment {
        +int Id
        +decimal Amount
        +PaymentStatus Status
        +PaymentMethod Method
        +PaymentType Type
    }
    class MedicalRecord {
        +int Id
        +string? Symptoms
        +string Diagnosis
        +string? TreatmentNotes
    }
    class MedicalDocument {
        +int Id
        +string FileName
        +string StorageKey
        +long SizeBytes
    }
    class Prescription {
        +int Id
        +string Number
        +int? MedicalRecordId
        +int DoctorId
        +int PatientId
        +string? Diagnosis
        +DateTime IssuedAtUtc
        +int ValidDays
        +string? Notes
    }
    class PrescriptionItem {
        +string Medication
        +string Dosage
        +string Frequency
        +int DurationDays
    }
    class Notification {
        +int Id
        +NotificationType Type
        +string Title
        +string Body
        +bool IsRead
    }
    class NotificationPreference {
        +bool SmsEnabled
        +bool EmailEnabled
        +bool ReminderEnabled
        +bool InAppEnabled
    }
    class ClinicSettings {
        +string ClinicName
        +int DefaultSlotMinutes
        +int ReminderHours
    }

    ApplicationUser "1" -- "0..1" PatientProfile
    ApplicationUser "1" -- "0..1" DoctorProfile
    ApplicationUser "1" -- "*" Notification
    ApplicationUser "1" -- "0..1" NotificationPreference
    DoctorProfile "1" -- "1..*" DoctorSpecialization
    Specialization "1" -- "*" DoctorSpecialization
    DoctorProfile "1" *-- "*" WorkingHours
    DoctorProfile "1" *-- "*" DoctorVacation
    DoctorProfile "1" -- "*" Appointment
    PatientProfile "1" -- "*" Appointment
    Appointment "1" -- "*" Payment
    Appointment "1" -- "0..1" MedicalRecord
    MedicalRecord "1" *-- "*" MedicalDocument
    MedicalRecord "1" *-- "0..1" Prescription
    DoctorProfile "1" -- "*" Prescription
    PatientProfile "1" -- "*" Prescription
    Prescription "1" *-- "1..*" PrescriptionItem
```

## 2. Data access: Repository and Unit of Work (MediCare.Data/Repositories)

```mermaid
classDiagram
    class IGenericRepository~T~ {
        <<interface>>
        +GetByIdAsync(id) T
        +Query(tracking) IQueryable~T~
        +AddAsync(entity)
        +Update(entity)
        +Remove(entity)
    }
    class GenericRepository~T~
    class IDoctorRepository {
        <<interface>>
        +SearchApprovedAsync(filter, page)
        +ListApprovedAsync(name, specializationId, city, limit)
        +GetWithDetailsAsync(id)
    }
    class IPatientRepository {
        <<interface>>
        +GetByUserIdAsync(userId)
    }
    class IAppointmentRepository {
        <<interface>>
        +GetForDoctorAsync(doctorId, from, to, status)
        +GetForPatientAsync(patientId, status)
        +IsSlotTakenAsync(doctorId, startUtc)
        +GetDueForReminderAsync(from, to)
    }
    class IMedicalRecordRepository {
        <<interface>>
        +GetByPatientAsync(patientId)
        +GetByAppointmentAsync(appointmentId)
    }
    class IUnitOfWork {
        <<interface>>
        +Appointments IAppointmentRepository
        +Doctors IDoctorRepository
        +Patients IPatientRepository
        +MedicalRecords IMedicalRecordRepository
        +Repository~T~() IGenericRepository~T~
        +CompleteAsync() int
    }
    class UnitOfWork
    class ApplicationDbContext

    IGenericRepository~T~ <|.. GenericRepository~T~
    IGenericRepository~T~ <|-- IDoctorRepository
    IGenericRepository~T~ <|-- IPatientRepository
    IGenericRepository~T~ <|-- IAppointmentRepository
    IGenericRepository~T~ <|-- IMedicalRecordRepository
    IUnitOfWork <|.. UnitOfWork
    UnitOfWork o-- IDoctorRepository
    UnitOfWork o-- IPatientRepository
    UnitOfWork o-- IAppointmentRepository
    UnitOfWork o-- IMedicalRecordRepository
    UnitOfWork --> ApplicationDbContext : one SaveChanges per CompleteAsync
    GenericRepository~T~ --> ApplicationDbContext
```

## 3. Business services (MediCare.Services)

Controllers depend only on these interfaces. Each interface has a Fake (in-memory, `MediCare.Services/Fakes`) and a
real implementation; a `Features:UseFakeXxx` flag picks one at start-up (see [README.md](README.md#fake-and-real-implementations)).

```mermaid
classDiagram
    direction LR
    class IAccountService { <<interface>> +RegisterPatientAsync() +RegisterDoctorAsync() +SignInAsync() +SignOutAsync() }
    class IPatientService { <<interface>> +GetProfileAsync() +UpdateProfileAsync() +SetAccessAsync() +SearchAsync() }
    class IDoctorDiscoveryService { <<interface>> +SearchAsync(filter) +GetProfileAsync(id) }
    class IDoctorProfileService { <<interface>> +GetAsync() +CreatePendingAsync() +SetStatusAsync() +IsApprovedAsync() +UpdateAsync() }
    class IAvailabilityService { <<interface>> +GetSlotsAsync(doctorId, fromUtc, toUtc) +IsSlotFreeAsync() }
    class IAppointmentService { <<interface>> +BookAsync() +CancelAsync() +RescheduleAsync() +ConfirmAsync() +RejectAsync() +CompleteAsync() +AdminCancelAsync() +GetAllAsync() }
    class IAppointmentFactory { <<interface>> +Create(request, doctor) Appointment }
    class INotificationService { <<interface>> +PublishAsync(request) +GetInboxAsync() +MarkReadAsync() +GetPreferencesAsync() }
    class INotificationFactory { <<interface>> +ForAppointment() +ForPrescription() +ForConsultationWaiting() }
    class IConsultationJoinNotifier { <<interface>> +NotifyPeerAsync(appointment, joinerRole) }
    class IRealtimeNotifier { <<interface>> +PushAsync(userId, title, body, link) }
    class ISmsSender { <<interface>> +SendAsync() }
    class IEmailSender { <<interface>> +SendAsync() }
    class IClinicClock { <<interface>> +UtcNow +ToClinicTime(utc) +ToUtc(clinicDate, time) }
    class ISpecializationService { <<interface>> +ListAsync() +AddAsync(name) +RemoveAsync(id) }
    class IClinicSettingsService { <<interface>> +GetAsync() +SaveAsync(dto) }
    class IReportService { <<interface>> +MonthlyAppointmentsAsync() +TopDoctorsAsync() +TopSpecializationsAsync() +DemographicsAsync() +RevenueAsync() }
    class IAdminService { <<interface>> +GetSummaryAsync() }
    class IAdminDoctorService { <<interface>> +ListAsync() +GetAsync() +ApplyAsync(id, action) }
    class IAdminPatientService { <<interface>> +SearchAsync() +CountsAsync() +SetAccessAsync() }
    class IAdminAppointmentService { <<interface>> +ListAsync(filter) +CancelAsync(id, reason) }

    IAppointmentService ..> IAvailabilityService
    IAppointmentService ..> IAppointmentFactory : Factory pattern
    IAppointmentService ..> INotificationService
    IAppointmentService ..> INotificationFactory : Factory pattern
    INotificationService ..> IRealtimeNotifier : SignalR
    IConsultationJoinNotifier ..> INotificationFactory
    IConsultationJoinNotifier ..> INotificationService
    INotificationService ..> ISmsSender : Twilio
    INotificationService ..> IEmailSender : SendGrid
    IAdminDoctorService ..> IDoctorProfileService
    IAdminPatientService ..> IPatientService
    IAdminAppointmentService ..> IAppointmentService
    IAdminAppointmentService ..> INotificationService
    IAvailabilityService ..> IClinicClock
    IDoctorDiscoveryService ..> IAvailabilityService
```

Real implementations: `IdentityAccountService`, `EfPatientService`, `EfNotificationService`, `NotificationFactory`,
`TwilioSmsSender`, `SendGridEmailSender` (Accounts); `DoctorDiscoveryService` (Discovery); `AvailabilityService`,
`AppointmentService`, `AppointmentFactory`, `PaymentService` (Booking/Payments); `DoctorProfileService`,
`WorkingHoursService`, `MedicalRecordService`, `PrescriptionService` (Doctors); `SpecializationService`,
`ClinicSettingsService`, `ReportService`, `AdminService`, `ReportExporter` (Admin); `AdminDoctorService`,
`AdminPatientService`, `AdminAppointmentService` (AdminManagement); `ClinicClock` (Infrastructure); `LocalFileStorage`
and `LocalImageStorage` (file/image storage). Every service also has an in-memory Fake selected with
`Features:UseFakeXxx = true`.
