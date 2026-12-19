# Entity Relationship Diagram (ERD)

Owner: Ashraf. Generated from the `InitialCreate` migration as applied to SQL Server, updated for `AllowStandalonePrescriptions` (checked 18 Dec 2026).
The ASP.NET Identity tables other than `AspNetUsers` and `AspNetRoles` (claims, logins, tokens) are left out to keep it readable.

GitHub renders the diagram below. Elsewhere, paste it into <https://mermaid.live>.

```mermaid
erDiagram
    AspNetUsers ||--o| PatientProfiles : "has (Patient role)"
    AspNetUsers ||--o| DoctorProfiles : "has (Doctor role)"
    AspNetUsers ||--o{ AspNetUserRoles : "assigned"
    AspNetRoles ||--o{ AspNetUserRoles : "grants"
    AspNetUsers ||--o{ Notifications : "receives"
    AspNetUsers ||--o| NotificationPreferences : "sets"

    DoctorProfiles ||--|{ DoctorSpecializations : "practises"
    Specializations ||--o{ DoctorSpecializations : "classifies"
    DoctorProfiles ||--o{ WorkingHourEntries : "works"
    DoctorProfiles ||--o{ DoctorVacations : "takes"

    DoctorProfiles ||--o{ Appointments : "sees"
    PatientProfiles ||--o{ Appointments : "books"
    Appointments ||--o{ Payments : "is paid by"
    Appointments ||--o| MedicalRecords : "produces"

    PatientProfiles ||--o{ MedicalRecords : "owns"
    DoctorProfiles ||--o{ MedicalRecords : "writes"
    MedicalRecords ||--o{ MedicalDocuments : "attaches"
    DoctorProfiles ||--o{ Prescriptions : "signs"
    PatientProfiles ||--o{ Prescriptions : "receives"
    MedicalRecords ||--o| Prescriptions : "may issue"
    Prescriptions ||--|{ PrescriptionItems : "lists"

    AspNetUsers {
        nvarchar(450) Id PK
        nvarchar(150) FullName
        nvarchar(256) Email UK
        nvarchar PhoneNumber
        datetime2 CreatedAtUtc
    }
    AspNetRoles {
        nvarchar(450) Id PK
        nvarchar(256) Name UK "Patient, Doctor, Admin"
    }
    AspNetUserRoles {
        nvarchar(450) UserId PK, FK
        nvarchar(450) RoleId PK, FK
    }
    PatientProfiles {
        int Id PK
        nvarchar(450) UserId FK, UK
        date DateOfBirth
        nvarchar Gender
        nvarchar(5) BloodType
        nvarchar(500) Allergies
        nvarchar MedicalHistory
        bit IsActive
        datetime2 CreatedAtUtc
    }
    DoctorProfiles {
        int Id PK
        nvarchar(450) UserId FK, UK
        nvarchar(100) City
        nvarchar(150) Hospital
        nvarchar(2000) Bio
        decimal ConsultationFee
        int SlotMinutes
        int YearsExperience
        nvarchar(300) ProfileImagePath
        nvarchar LicenseNumber
        int Status "Pending, Approved, Rejected, Suspended"
        datetime2 CreatedAtUtc
    }
    Specializations {
        int Id PK
        nvarchar(100) Name UK
        bit IsActive
    }
    DoctorSpecializations {
        int DoctorId PK, FK
        int SpecializationId PK, FK
        bit IsPrimary
    }
    WorkingHourEntries {
        int Id PK
        int DoctorId FK
        int Day "DayOfWeek, unique per doctor"
        time StartTime "clinic (Cairo) time"
        time EndTime
        bit IsOff
    }
    DoctorVacations {
        int Id PK
        int DoctorId FK
        date FromDate
        date ToDate
    }
    Appointments {
        int Id PK
        nvarchar(20) BookingReference UK
        int DoctorId FK
        int PatientId FK
        datetime2 StartUtc
        datetime2 EndUtc
        int Status "Pending, Confirmed, Rejected, Cancelled, Completed"
        int Type "Consultation, FollowUp, Emergency"
        nvarchar(500) Reason
        decimal Fee
        datetime2 ReminderSentAtUtc
        nvarchar(500) CancelReason
        datetime2 CreatedAtUtc
    }
    Payments {
        int Id PK
        int AppointmentId FK
        decimal Amount
        datetime2 DueDateUtc
        datetime2 PaidAtUtc
        int Method "Cash, Card, Wallet"
        int Status "Pending, Paid, Refunded, Failed"
        int Type "ConsultationFee, Refund"
    }
    MedicalRecords {
        int Id PK
        int AppointmentId FK, UK
        int DoctorId FK
        int PatientId FK
        nvarchar(2000) Symptoms
        nvarchar(500) Diagnosis
        nvarchar(4000) TreatmentNotes
        datetime2 CreatedAtUtc
    }
    MedicalDocuments {
        int Id PK
        int MedicalRecordId FK
        nvarchar(260) FileName
        nvarchar(100) StorageKey "Blob name, never a public URL"
        nvarchar(100) ContentType
        bigint SizeBytes
        datetime2 UploadedAtUtc
    }
    Prescriptions {
        int Id PK
        nvarchar(20) Number UK
        int MedicalRecordId FK, UK "nullable; filtered unique index"
        int DoctorId FK
        int PatientId FK
        nvarchar(500) Diagnosis
        datetime2 IssuedAtUtc
        int ValidDays
        nvarchar(2000) Notes
    }
    PrescriptionItems {
        int Id PK
        int PrescriptionId FK
        nvarchar(200) Medication
        nvarchar(100) Dosage
        nvarchar(100) Frequency
        int DurationDays
    }
    Notifications {
        int Id PK
        nvarchar(450) UserId FK
        int Type
        nvarchar(200) Title
        nvarchar(1000) Body
        nvarchar Link
        bit IsRead
        datetime2 CreatedAtUtc
    }
    NotificationPreferences {
        int Id PK
        nvarchar(450) UserId FK, UK
        bit SmsEnabled
        bit EmailEnabled
        bit ReminderEnabled
        bit InAppEnabled
    }
    ClinicSettings {
        int Id PK "single row"
        nvarchar(150) ClinicName
        int DefaultSlotMinutes
        int ReminderHours
        bit SmsEnabled
        bit EmailEnabled
        bit ApproveDoctorsManually
        bit AllowDarkMode
    }
```

## Cardinality in words

| Relationship | Cardinality | Rule |
|---|---|---|
| User to PatientProfile / DoctorProfile | 1 to 0..1 | Each user has exactly one role; the matching profile is created at registration. Admins have no profile. |
| Doctor to Specialization | many to many (DoctorSpecializations) | At least one per doctor; one is marked `IsPrimary` and is the one reports use. |
| Doctor to WorkingHourEntry | 1 to 0..7 | One row per day of week (unique `DoctorId, Day`). |
| Doctor / Patient to Appointment | 1 to many | A doctor cannot hold two active appointments at the same start (filtered unique index). |
| Appointment to Payment | 1 to many | A consultation fee payment, plus a refund row if one is ever needed. |
| Appointment to MedicalRecord | 1 to 0..1 | A record belongs to exactly one visit (unique `AppointmentId`). |
| MedicalRecord to Prescription | 1 to 0..1 | At most one prescription per visit (unique filtered `MedicalRecordId`). A prescription may instead have no visit record (`MedicalRecordId` null). |
| Doctor / Patient to Prescription | 1 to many | Every prescription stores its issuing doctor and receiving patient directly, including standalone prescriptions with no visit record. |
| MedicalRecord to MedicalDocument | 1 to many | Uploaded test results, X-rays and other files. |
| User to Notification | 1 to many | In-app inbox. |
