# Logical and physical schema

Owner: Ashraf. The ERD is in [ERD.md](ERD.md). This file has the logical model (what the data means and the rules on it)
and the physical model (the actual SQL Server tables, types, keys and indexes built by the `InitialCreate` migration).
The physical part was read from a SQL Server 2022 database created by that migration on 6 Dec 2026.

## 1. Logical schema

### Entities

| Entity | What it is | Identifier | Main attributes | Business rules |
|---|---|---|---|---|
| User | A person who can sign in (ASP.NET Identity) | UserId | full name, email, phone, password hash | Email is unique. Exactly one role: Patient, Doctor or Admin. Admins come only from the seed. Account locks for 10 minutes after 5 failed sign-ins. |
| Patient | The patient side of a Patient user | PatientId | birth date, gender, blood type, allergies, medical history, active | An inactive patient cannot sign in or book. Only the patient, their doctors and admins can see the record. |
| Doctor | The doctor side of a Doctor user | DoctorId | city, hospital, bio, fee, slot length, years of experience, photo, licence, status | Status is Pending → Approved / Rejected; Approved ↔ Suspended. Only Approved doctors are listed and bookable and can sign in. Fee > 0. |
| Specialization | A medical specialty (Cardiology, …) | SpecializationId | name, active | Name is unique (case-insensitive). Cannot be removed while a doctor uses it. |
| Doctor specialization | Links a doctor to a specialty | (DoctorId, SpecializationId) | primary flag | Each doctor has one primary specialty; reports group by it. |
| Working hours | A doctor's weekly schedule | (DoctorId, Day) | start, end, day off | Stored in clinic (Cairo) time, because a doctor works 9-5 local time all year. |
| Vacation | Days a doctor is away | VacationId | from date, to date | No slots are offered inside a vacation. |
| Appointment | A booked visit | AppointmentId, booking reference | doctor, patient, start/end (UTC), status, type, reason, fee, reminder sent, cancel reason | Status: Pending → Confirmed / Rejected; Pending or Confirmed → Cancelled; Confirmed → Completed. No two active (Pending, Confirmed, Completed) appointments for the same doctor and start time. The fee is copied from the doctor at booking time. |
| Payment | Money owed or received for a visit | PaymentId | amount, due date, paid date, method, status, type | Revenue = sum of Paid consultation payments (no online payment in this release). |
| Medical record | What happened at one visit | RecordId | symptoms, diagnosis, treatment notes | One record per appointment (enforced by a unique index), written by that appointment's doctor. Screens not built yet. |
| Medical document | A file attached to a record | DocumentId | file name, storage key, content type, size | Stored in Blob storage; the database keeps only the key. Type and size must be checked on upload (upload screen not built yet). |
| Prescription | A digital prescription for a visit or issued directly for a patient | PrescriptionId, number | issuing doctor, patient, record (optional), diagnosis, issued date, valid days, notes | At most one per visit record; standalone prescriptions have no visit record (`MedicalRecordId` is null). Printable. |
| Prescription item | One medicine on a prescription | ItemId | medication, dosage, frequency, duration | At least one per prescription. |
| Notification | An in-app message for a user | NotificationId | type, title, body, link, read | Also sent by SMS/email when the user and the clinic allow it. No medical details in SMS or email. |
| Notification preferences | A user's channel choices | UserId | SMS, email, reminders, in-app | Reminders off means no reminder on any channel. |
| Clinic settings | Clinic-wide options | single row | name, default slot, reminder hours, SMS/email on, manual doctor approval, dark mode | Slot 5-240 minutes, reminders 1-168 hours before the visit. |

### Time rule

All instants (`…Utc` columns) are stored in UTC. Doctors' working hours are stored in clinic local time. Only
`IClinicClock` converts between them (Africa/Cairo), and every screen, notification and export shows clinic time.

### Normalisation

The model is in third normal form. Specializations are their own table (not a text column on the doctor), the
doctor-specialization link carries only its own fact (`IsPrimary`), and names, emails and phones live once on the
Identity user. Two values are copied on purpose and are not redundancy: `Appointments.Fee` (the price agreed at booking
must not change when the doctor changes their fee later) and `Payments.Amount`.

## 2. Physical schema (SQL Server)

- Engine: SQL Server 2022 locally (Docker or LocalDB), Azure SQL Database in production. EF Core 8 code-first.
- Enums are stored as `int` (values in [section 3](#3-enum-values)). Money is `decimal(18,2)`. Times are `datetime2`, dates `date`, times of day `time`.
- Delete behaviour: deleting a user removes their profile, notifications and preferences (cascade). Appointments,
  medical records and payments are **never** removed by a cascade (restrict), so history cannot disappear by accident.
- Double booking is blocked by the database itself, not only by code: the unique index
  `IX_Appointments_DoctorId_StartUtc` covers only active statuses, so a cancelled or rejected slot can be booked again.

Identity tables (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`,
`AspNetUserTokens`, `AspNetRoleClaims`) use the standard ASP.NET Core Identity layout. `AspNetUsers` adds two columns:
`FullName nvarchar(150) NOT NULL` and `CreatedAtUtc datetime2 NOT NULL`.

### Appointments

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| BookingReference | nvarchar(20) | no |  |
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete restrict) |
| PatientId | int | no | FK → PatientProfiles.Id (on delete restrict) |
| StartUtc | datetime2 | no |  |
| EndUtc | datetime2 | no |  |
| Status | int | no |  |
| Type | int | no |  |
| Reason | nvarchar(500) | yes |  |
| Fee | decimal(18,2) | no |  |
| Mode | int | no | default 0 (`InPerson`); added by `AddConsultationMode` |
| ReminderSentAtUtc | datetime2 | yes |  |
| CancelReason | nvarchar(500) | yes |  |
| CreatedAtUtc | datetime2 | no |  |

Indexes:

- `IX_Appointments_BookingReference` on (BookingReference) **unique**
- `IX_Appointments_DoctorId_StartUtc` on (DoctorId,StartUtc) **unique**, filtered `([Status] IN ((0), (1), (4)))`
- `IX_Appointments_PatientId` on (PatientId)
- `IX_Appointments_Status_StartUtc` on (Status,StartUtc)

### ClinicSettings

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| ClinicName | nvarchar(150) | no |  |
| DefaultSlotMinutes | int | no |  |
| ReminderHours | int | no |  |
| SmsEnabled | bit | no |  |
| EmailEnabled | bit | no |  |
| ApproveDoctorsManually | bit | no |  |
| AllowDarkMode | bit | no |  |

### DoctorProfiles

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| UserId | nvarchar(450) | no | FK → AspNetUsers.Id (on delete cascade) |
| City | nvarchar(100) | no |  |
| Hospital | nvarchar(150) | yes |  |
| Bio | nvarchar(2000) | yes |  |
| ConsultationFee | decimal(18,2) | no |  |
| SlotMinutes | int | no |  |
| YearsExperience | int | yes |  |
| ProfileImagePath | nvarchar(300) | yes |  |
| LicenseNumber | nvarchar(50) | yes | set by Day9ColumnLengths |
| Status | int | no |  |
| CreatedAtUtc | datetime2 | no |  |

Indexes:

- `IX_DoctorProfiles_Status_City` on (Status,City)
- `IX_DoctorProfiles_UserId` on (UserId) **unique**

### DoctorSpecializations

Primary key: `DoctorId, SpecializationId`

| Column | SQL type | Null | Notes |
|---|---|---|---|
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete cascade) |
| SpecializationId | int | no | FK → Specializations.Id (on delete restrict) |
| IsPrimary | bit | no |  |

Indexes:

- `IX_DoctorSpecializations_SpecializationId` on (SpecializationId)

### DoctorVacations

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete cascade) |
| FromDate | date | no |  |
| ToDate | date | no |  |

Indexes:

- `IX_DoctorVacations_DoctorId` on (DoctorId)

### MedicalDocuments

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| MedicalRecordId | int | no | FK → MedicalRecords.Id (on delete cascade) |
| FileName | nvarchar(260) | no |  |
| StorageKey | nvarchar(100) | no |  |
| ContentType | nvarchar(100) | no |  |
| SizeBytes | bigint | no |  |
| UploadedAtUtc | datetime2 | no |  |

Indexes:

- `IX_MedicalDocuments_MedicalRecordId` on (MedicalRecordId)

### MedicalRecords

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| AppointmentId | int | no | FK → Appointments.Id (on delete restrict) |
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete restrict) |
| PatientId | int | no | FK → PatientProfiles.Id (on delete restrict) |
| Symptoms | nvarchar(2000) | yes |  |
| Diagnosis | nvarchar(500) | no |  |
| TreatmentNotes | nvarchar(4000) | yes |  |
| CreatedAtUtc | datetime2 | no |  |

Indexes:

- `IX_MedicalRecords_AppointmentId` on (AppointmentId) **unique**
- `IX_MedicalRecords_DoctorId` on (DoctorId)
- `IX_MedicalRecords_PatientId_CreatedAtUtc` on (PatientId,CreatedAtUtc)

### NotificationPreferences

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| UserId | nvarchar(450) | no | FK → AspNetUsers.Id (on delete cascade) |
| SmsEnabled | bit | no |  |
| EmailEnabled | bit | no |  |
| ReminderEnabled | bit | no |  |
| InAppEnabled | bit | no |  |

Indexes:

- `IX_NotificationPreferences_UserId` on (UserId) **unique**

### Notifications

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| UserId | nvarchar(450) | no | FK → AspNetUsers.Id (on delete cascade) |
| Type | int | no |  |
| Title | nvarchar(200) | no |  |
| Body | nvarchar(1000) | no |  |
| Link | nvarchar(300) | yes | set by Day9ColumnLengths |
| IsRead | bit | no |  |
| CreatedAtUtc | datetime2 | no |  |

Indexes:

- `IX_Notifications_UserId_IsRead_CreatedAtUtc` on (UserId,IsRead,CreatedAtUtc)

### PatientProfiles

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| UserId | nvarchar(450) | no | FK → AspNetUsers.Id (on delete cascade) |
| DateOfBirth | date | yes |  |
| Gender | nvarchar(20) | yes | set by Day9ColumnLengths |
| BloodType | nvarchar(5) | yes |  |
| Allergies | nvarchar(500) | yes |  |
| MedicalHistory | nvarchar(4000) | yes | set by Day9ColumnLengths |
| IsActive | bit | no |  |
| CreatedAtUtc | datetime2 | no |  |

Indexes:

- `IX_PatientProfiles_UserId` on (UserId) **unique**

### Payments

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| AppointmentId | int | no | FK → Appointments.Id (on delete restrict) |
| Amount | decimal(18,2) | no |  |
| DueDateUtc | datetime2 | no |  |
| PaidAtUtc | datetime2 | yes |  |
| Method | int | no |  |
| Status | int | no |  |
| Type | int | no |  |

Indexes:

- `IX_Payments_AppointmentId` on (AppointmentId)
- `IX_Payments_Status_DueDateUtc` on (Status,DueDateUtc)

One consultation-fee payment (`Type = ConsultationFee`) is created with every new appointment. Cash payments are
collected at the clinic when the visit is completed; Card and Wallet payments are marked `Paid` by the patient on the
simulated demo checkout (`/Payments/Checkout/{id}`). There is no live payment gateway: no card or wallet details are
collected or stored. Cancelling or rejecting an appointment that was paid sets its payment to `Refunded`.

### PrescriptionItems

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| PrescriptionId | int | no | FK → Prescriptions.Id (on delete cascade) |
| Medication | nvarchar(200) | no |  |
| Dosage | nvarchar(100) | no |  |
| Frequency | nvarchar(100) | no |  |
| DurationDays | int | no |  |

Indexes:

- `IX_PrescriptionItems_PrescriptionId` on (PrescriptionId)

### Prescriptions

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| Number | nvarchar(20) | no |  |
| MedicalRecordId | int | yes | FK → MedicalRecords.Id (on delete cascade); null for a standalone prescription |
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete restrict); issuing doctor |
| PatientId | int | no | FK → PatientProfiles.Id (on delete restrict); receiving patient |
| Diagnosis | nvarchar(500) | yes | diagnosis snapshot; defaults to "General prescription" in output when empty |
| IssuedAtUtc | datetime2 | no |  |
| ValidDays | int | no |  |
| Notes | nvarchar(2000) | yes | set by Day9ColumnLengths |

Indexes:

- `IX_Prescriptions_DoctorId` on (DoctorId)
- `IX_Prescriptions_MedicalRecordId` on (MedicalRecordId) **unique**, filtered `[MedicalRecordId] IS NOT NULL` (at most one prescription per visit record; standalone rows do not collide)
- `IX_Prescriptions_Number` on (Number) **unique**
- `IX_Prescriptions_PatientId_IssuedAtUtc` on (PatientId, IssuedAtUtc) for patient history

Migration `20261218011640_AllowStandalonePrescriptions` made `MedicalRecordId` nullable, added `DoctorId`, `PatientId` and `Diagnosis`, and backfilled existing prescription rows from their visit record.

### Specializations

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| Name | nvarchar(100) | no |  |
| IsActive | bit | no |  |

Indexes:

- `IX_Specializations_Name` on (Name) **unique**

### WorkingHourEntries

Primary key: `Id` (identity)

| Column | SQL type | Null | Notes |
|---|---|---|---|
| Id | int | no | PK, identity |
| DoctorId | int | no | FK → DoctorProfiles.Id (on delete cascade) |
| Day | int | no |  |
| StartTime | time | no |  |
| EndTime | time | no |  |
| IsOff | bit | no |  |

Indexes:

- `IX_WorkingHourEntries_DoctorId_Day` on (DoctorId,Day) **unique**

## 3. Enum values

Frozen since 29 Nov: existing numbers never change, new values are only appended.

| Enum | Column(s) | Values |
|---|---|---|
| AppointmentStatus | Appointments.Status | 0 Pending, 1 Confirmed, 2 Rejected, 3 Cancelled, 4 Completed |
| AppointmentType | Appointments.Type | 0 Consultation, 1 FollowUp, 2 Emergency |
| ConsultationMode | Appointments.Mode | 0 InPerson, 1 Online |
| DoctorStatus | DoctorProfiles.Status | 0 Pending, 1 Approved, 2 Rejected, 3 Suspended |
| NotificationType | Notifications.Type | 0 AppointmentBooked, 1 AppointmentConfirmed, 2 AppointmentRejected, 3 AppointmentCancelled, 4 AppointmentReminder, 5 PrescriptionReady, 6 RecordAdded, 7 DoctorApproved, 8 DoctorRejected, 9 System, 10 DoctorSuspended, 11 AppointmentRescheduled, 12 ConsultationPatientWaiting, 13 ConsultationDoctorWaiting |
| PaymentStatus | Payments.Status | 0 Pending, 1 Paid, 2 Refunded, 3 Failed |
| PaymentMethod | Payments.Method | 0 Cash, 1 Card, 2 Wallet |
| PaymentType | Payments.Type | 0 ConsultationFee, 1 Refund |
| DayOfWeek (.NET) | WorkingHourEntries.Day | 0 Sunday … 6 Saturday |

## 4. Schema freeze (Day 9)

The Day 9 migration `Day9ColumnLengths` gave a maximum length to the last five text columns that were still
`nvarchar(max)`, so every text column now meets FR-DB-07:

| Column | Type | Why |
|---|---|---|
| PatientProfiles.Gender | nvarchar(20) | `ProfileValidation` allows a fixed list |
| PatientProfiles.MedicalHistory | nvarchar(4000) | matches `ProfileValidation.MaxMedicalHistoryLength` |
| DoctorProfiles.LicenseNumber | nvarchar(50) | sign-up already rejects longer values |
| Notifications.Link | nvarchar(300) | local paths only |
| Prescriptions.Notes | nvarchar(2000) | |

The only `nvarchar(max)` columns left are ASP.NET Identity's own (password hash, stamps, claims, phone number).

The schema is now frozen. `tests/MediCare.Tests/Seed/MigrationFreezeTests.cs` fails the build when an entity or
configuration changes without a migration, or when a new text column has no maximum length. If your feature needs a
schema change, ask the migration owner (Ashraf) rather than adding a migration yourself.
