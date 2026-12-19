# API and endpoint reference

Owner: Ashraf. Every URL the app serves, checked against the controllers on 19 Dec 2026. MediCare is an MVC app, so most
endpoints return HTML pages or redirect after a form post; a few return JSON for the charts and the booking calendar.
Detail for the admin reports JSON is in [admin-reports.md](admin-reports.md).

Base URL: `https://localhost:7100` locally (`http://localhost:5100`), `https://<app-name>.azurewebsites.net` on Azure.

## Conventions

- **Authentication:** ASP.NET Core Identity cookie set by `POST /Account/Login`. Without it, a protected page redirects
  to `/Account/Login?ReturnUrl=…`; a signed-in user with the wrong role is redirected to `/Home/AccessDenied`.
- **Roles:** Patient, Doctor, Admin. "Any" = anonymous allowed; "Signed in" = any role.
- **Forms:** every `POST` needs the anti-forgery token (`__RequestVerificationToken`, rendered by the Razor form).
  Posts redirect (302) back to a page and show a success or error message (Post/Redirect/Get).
- **Times:** stored and posted in UTC (ISO 8601, e.g. `2026-12-07T08:00:00.0000000Z`); shown in Cairo time.
- **Errors:** business errors come back as `ServiceResult` codes shown as friendly messages: `NotFound`, `Invalid`, `NotAllowed`,
  `InvalidState`, `SlotTaken`, `OutsideWorkingHours`, `DoctorOnVacation`, `InvalidFile`. JSON endpoints answer `400` with `{ "errorCode", "message" }`.
  Unexpected errors show `/Error` with a trace id; `404`/`403` show `/Error/{statusCode}`.

## Public and account

| Method | Path | Role | Purpose / inputs |
|---|---|---|---|
| GET | `/` | Any | Find a doctor. Query: `Name`, `SpecializationId`, `City`, `Date` (yyyy-MM-dd, doctors free that day), `Page`, `PageSize` (default 12). |
| GET | `/DoctorProfiles/Profile/{id}` | Any | Public doctor profile with free slots for the next days and a Book button. Does not expose admin-only email/phone/license/bio fields (see `/Admin/Doctors`). |
| GET | `/Account/Login` | Any | Sign-in form. Query: `returnUrl`. |
| POST | `/Account/Login` | Any | `Email`, `Password`, `RememberMe`, `ReturnUrl`. Redirects to the role's home: Admin → `/Admin/Overview`, Doctor → `/Dashboard/Doctor`, Patient → `/`. Locked for 10 min after 5 failures. |
| GET | `/Account/SignUp` | Any | Registration form. Query: `accountType` = `Patient` or `Doctor`. |
| POST | `/Account/SignUp` | Any | `FullName`, `Email`, `Phone` (E.164, e.g. +201001234567), `Password`, `ConfirmPassword`, patient fields (birth date, gender, blood type, allergies) or doctor fields (specialization, city, fee, licence). Patients are signed in immediately. Doctors start **Pending** (shown the Pending confirmation page) when Admin Settings → **Approve new doctors manually** is on; when that setting is off, the new doctor is approved immediately, signed in, and redirected to `/Dashboard/Doctor`. |
| POST | `/Account/Logout` | Signed in | Signs out. |
| GET | `/Home/AccessDenied` | Any | Shown when the role is not allowed. |
| GET | `/Error`, `/Error/{statusCode}` | Any | Friendly error pages. |
| GET | `/health` | Any | `Healthy` or `Unhealthy` (plain text), for the deploy smoke check. |

## Dashboards and notifications

| Method | Path | Role | Purpose / inputs |
|---|---|---|---|
| GET | `/Dashboard` | Signed in | Redirects to the role's home: Admin → `/Admin/Overview`, Doctor → `/Dashboard/Doctor`, Patient → `/`. |
| GET | `/Dashboard/Doctor` | Doctor | Doctor's day: up next, today's schedule, pending requests, visits by day. Online join links appear only for confirmed appointments. |
| POST | `/Dashboard/ConfirmAppointment`, `/Dashboard/RejectAppointment`, `/Dashboard/StartVisit` | Doctor | Anti-forgery form with `id` (and optional `reason` for reject). Start visit completes a confirmed appointment and redirects to `/DoctorPrescriptions/Create?patientId={patientId}`. |
| GET | `/Dashboard/Admin` | Admin | **Removed** (returns 404). Use `/Admin/Overview`; the legacy `/Dashboard/ApproveDoctor/{id}` and `/Dashboard/RejectDoctor/{id}` endpoints are also removed — use `/Admin/Doctors`. |
| GET | `/Notifications/Recent` | Signed in | Latest 8 notification items plus the unread count for the header bell popover. |
| POST | `/Notifications/MarkRead` | Signed in | Form body: `id` plus anti-forgery token; marks one notification read and returns the updated unread count. |
| POST | `/Notifications/MarkAllRead` | Signed in | Anti-forgery token; marks all notifications read and returns unread count `0`. |
| GET | `/Notifications` | Signed in | Legacy compatibility redirect to the current role dashboard; there is no standalone inbox page. |
| GET | `/Notifications/Preferences` | Signed in | Legacy compatibility redirect; notification preferences are embedded in Patient My Profile. |
| POST | `/Notifications/Preferences` | Signed in | Saves `InApp`, `Email`, `Sms`, `Reminder`, and `ReturnUrl` from the My Profile form. |
| GET | `/Notifications/UnreadCount` | Signed in | JSON `{ "count": 3 }` for the header bell. |
| WS | `/hubs/notifications` | Signed in | SignalR hub. Server → client method `notify` with `{ title, body }`, sent to one user. |

## Doctor

All `Doctor`.

| Method | Path | Role | Purpose / inputs |
|---|---|---|---|
| GET | `/MyPatients` | Doctor | Patients who have booked with the doctor; each card links to medical records and a **New prescription** standalone form. |
| GET | `/MedicalRecords/Index?patientId={id}` | Doctor | The patient's visit records and medical background; links to standalone and per-record prescription forms. |
| GET | `/DoctorPrescriptions/Create?patientId={id}` | Doctor | Standalone prescription form with no visit record (`MedicalRecordId` empty); optional `Diagnosis` up to 500 characters. |
| GET | `/DoctorPrescriptions/Create?medicalRecordId={recordId}&patientId={id}` | Doctor | Prescription form tied to one of the doctor's visit records; the diagnosis comes from the record. |
| POST | `/DoctorPrescriptions/Create?patientId={id}` | Doctor | Anti-forgery form: optional `MedicalRecordId`, `Diagnosis`, `Notes` (max 1000), `ValidDays` (1-365), `Items[i].Medication`, `Dosage`, `Frequency`, `DurationDays`. Redirects to details; with `X-Requested-With: XMLHttpRequest` (used by the in-call video room panel) returns JSON `{ success, id, number, message, detailsUrl }` or `400 { success:false, message, errors }`. |
| GET | `/DoctorPrescriptions/Details/{id}?patientId={id}` | Doctor | Printable prescription details; only the issuing doctor can open it. |

## Patient

| Method | Path | Role | Purpose / inputs |
|---|---|---|---|
| GET | `/Book/{doctorId}` | Patient | Booking page with the FullCalendar slot picker. |
| GET | `/api/doctors/{doctorId}/slots?start=…&end=…` | Patient | JSON for FullCalendar (see below). |
| POST | `/Book/Create` | Patient | `DoctorId`, `Start` (UTC ISO), `Type` (Consultation, FollowUp, Emergency), `Reason` (≤ 500). A taken slot returns `SlotTaken`. |
| GET | `/Book/Confirmation/{id}` | Patient | Booking reference and Cairo time. |
| GET | `/Appointments` | Patient | Own appointments. Query: `tab` = `upcoming` or `history`. |
| POST | `/Appointments/Cancel/{id}` | Patient | Cancels an own Pending or Confirmed appointment. |
| GET | `/Appointments/Reschedule/{id}` | Patient | Pick a new time. |
| POST | `/Appointments/Reschedule` | Patient | `AppointmentId`, `Start` (UTC ISO). Goes back to Pending. |
| GET | `/MyCare` | Patient | Visits, records and prescriptions. Query: `scope`, `status`. |
| GET | `/PatientProfile` | Patient | My profile and notification preferences. |
| POST | `/PatientProfile/Update` | Patient | Name, phone, birth date, gender, blood type, allergies, medical history. |

### Slots JSON

`GET /api/doctors/1/slots?start=2026-12-07T00:00:00Z&end=2026-12-14T00:00:00Z`

```json
[
  {
    "id": "2026-12-07T07:00:00.0000000Z",
    "title": "Available",
    "start": "2026-12-07T09:00:00",
    "end": "2026-12-07T09:30:00",
    "classNames": ["slot-free"],
    "extendedProps": { "available": true, "startUtc": "2026-12-07T07:00:00.0000000Z" }
  }
]
```

`start`/`end` are Cairo time without an offset, so the calendar shows clinic hours in any browser time zone;
`extendedProps.startUtc` is what the booking form posts. Booked slots have `"title": "Booked"` and `slot-booked`.
Bad `start`/`end` → `400 { "errorCode": "Invalid", "message": "Invalid start or end." }`.

## Admin

All `Admin` role. Admin actions are logged with the admin's user id.

| Method | Path | Purpose / inputs |
|---|---|---|
| GET | `/Admin/Overview` | KPI tiles and Chart.js charts. Query: `year` (defaults to the current Cairo clinic year). Report years and month buckets follow Cairo clinic time. |
| GET | `/Admin/Reports/export?format=pdf\|xlsx&year=2026` | Downloads the report as PDF or Excel; `year` defaults to the current Cairo clinic year and the generated timestamp is shown in Cairo time. |
| GET | `/api/admin/reports/summary` | JSON summary tiles. |
| GET | `/api/admin/reports/monthly?year=` | JSON 12 months: count and paid revenue (Cairo clinic year/month; `year` defaults to the current Cairo year). |
| GET | `/api/admin/reports/top-doctors?take=5` | JSON most-booked doctors (`take` 1-20). |
| GET | `/api/admin/reports/top-specializations?take=5` | JSON most-booked specialties. |
| GET | `/api/admin/reports/demographics` | JSON patients by gender and age band (ages computed on the current Cairo clinic date). |
| GET | `/api/admin/reports/revenue?year=` | JSON paid, pending, paid by specialty (Cairo clinic year; cancelled/rejected visits excluded). |
| GET | `/Admin/Doctors` | Doctor review. Query: `status` (Pending, Approved, Rejected, Suspended), `q`, `selected`. The selected doctor's admin-only detail panel shows email, phone, license, hospital, experience, fee, slot length and bio from `AdminDoctorDetailDto` (not the public profile DTO). |
| POST | `/Admin/Doctors/{id}/{action}` | `action` = `Approve`, `Reject`, `Suspend`, `Reinstate`. Wrong transitions return `InvalidState`. The doctor is notified. |
| GET | `/Admin/Patients` | Patient search. Query: `q` (name, id, MC-number or phone), `active`, `page`. |
| POST | `/Admin/Patients/{id}/access` | `grant` = `true` / `false`. Suspending ends the patient's session within a minute. |
| GET | `/Admin/Appointments` | All appointments. Query: `status`, `from`, `to` (dates), `q`, `page` (a page past the end shows the last). |
| POST | `/Admin/Appointments/{id}/cancel` | `reason` (required, ≤ 500). Only Pending or Confirmed. Patient and doctor get one notification each, in Cairo time. |
| GET | `/Admin/Settings` | Specializations and clinic settings. |
| POST | `/Admin/Settings/specializations` | `name` (unique, case-insensitive). |
| POST | `/Admin/Settings/specializations/{id}/remove` | Refused while a doctor uses it. |
| POST | `/Admin/Settings` | Multipart form: `ClinicName`, `DefaultSlotMinutes` (5-240), `ReminderHours` (1-168), `SmsEnabled`, `EmailEnabled`, `ApproveDoctorsManually`, `AllowDarkMode`, optional `HeroImageFile` and `SecondaryImageFile`. Settings apply immediately: `ClinicName` is the page title/header brand; `DefaultSlotMinutes` is copied into new doctor profiles/schedules; `SmsEnabled`/`EmailEnabled` are global gates for outbound SMS/email (in-app inbox unaffected); `ApproveDoctorsManually = false` auto-approves new doctors; `AllowDarkMode = false` forces light theme and hides the toggle. |

Example: `GET /api/admin/reports/summary` →

```json
{ "appointments": 427, "activeDoctors": 6, "patients": 14, "revenue": 129370.00, "pendingDoctors": 1 }
```

## Consultations, payments and notifications

| Method | Path | Purpose |
|---|---|---|
| GET | `/Consultations/Room/{id}` | Online video consultation room. Appointment's own patient or doctor, for an active (Pending/Confirmed) online visit. The doctor must confirm a pending request first; the patient may enter the room's **Waiting room** until the doctor admits them. The doctor sees the waiting list and an **Admit** control; only admitted participants can connect WebRTC. Doctors also get the in-call **Write prescription** panel (AJAX save, call stays connected). |
| GET | `/Appointments/Details/{id}` | Destination of appointment notification links. Patient/doctor owner only; joinable online visits redirect to `/Consultations/Room/{id}`, other visits go to the matching list or `/Dashboard/Doctor` (including pending online visits for the doctor to confirm). |
| GET | `/Payments/Checkout/{id}` | Patient-owned consultation-fee checkout. Card/Wallet use the clearly labelled simulated demo checkout; no card data is collected. |
| POST | `/Payments/Pay/{id}` | Demo payment confirmation (anti-forgery); marks the pending online payment Paid. |
| POST | `/hubs/video/negotiate` | SignalR signaling hub for the video room (video is browser-to-browser WebRTC). `JoinRoom` admits the appointment's doctor as host and places a patient in the waiting room; the doctor invokes `AdmitParticipant` (doctor-only) to admit a waiting connection, after which `PeerJoined`/`Admitted`/`Offer`/`Answer`/`IceCandidate` signaling runs. `WaitingUpdated` refreshes the doctor's waiting list. Joining near the appointment time notifies the other participant with a link to the room. |
| GET | `/Notifications/Recent` | Newest bell notifications with `id`, `type`, `title`, `body`, `link`, `isRead`, `createdAtUtc`. |
| GET | `/Notifications/UnreadCount` | Unread badge count. |
| POST | `/Notifications/MarkRead`, `/Notifications/MarkAllRead` | Mark one / all notifications read (anti-forgery). |

## Development only

| Method | Path | Purpose |
|---|---|---|
| GET | `/Dev/Role?role=Patient\|Doctor\|Admin` | Role switcher cookie for the Fake account mode. 404 outside Development. Remove before release. |
| GET | `/dev/ui-kit` | UI kit gallery. 404 outside Development. |

## Known gaps

Document upload/download UI remains disabled pending the caller-ownership contract on
`IMedicalRecordService.GetDocumentAsync` (`BUG-003` in `docs/QA/Bug-Reports.md`).
