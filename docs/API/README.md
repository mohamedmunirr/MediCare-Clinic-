# API and endpoint reference

Owner: Ashraf. Every URL the app serves, checked against the controllers on 6 Dec 2026. MediCare is an MVC app, so most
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
| GET | `/DoctorProfiles/Profile/{id}` | Any | Doctor profile with free slots for the next days and a Book button. |
| GET | `/Account/Login` | Any | Sign-in form. Query: `returnUrl`. |
| POST | `/Account/Login` | Any | `Email`, `Password`, `RememberMe`, `ReturnUrl`. Redirects to the role's dashboard. Locked for 10 min after 5 failures. |
| GET | `/Account/SignUp` | Any | Registration form. Query: `accountType` = `Patient` or `Doctor`. |
| POST | `/Account/SignUp` | Any | `FullName`, `Email`, `Phone` (E.164, e.g. +201001234567), `Password`, `ConfirmPassword`, patient fields (birth date, gender, blood type, allergies) or doctor fields (specialization, city, fee, licence). Doctors start Pending until an admin approves. |
| POST | `/Account/Logout` | Signed in | Signs out. |
| GET | `/Home/AccessDenied` | Any | Shown when the role is not allowed. |
| GET | `/Error`, `/Error/{statusCode}` | Any | Friendly error pages. |
| GET | `/health` | Any | `Healthy` or `Unhealthy` (plain text), for the deploy smoke check. |

## Dashboards and notifications

| Method | Path | Role | Purpose / inputs |
|---|---|---|---|
| GET | `/Dashboard` | Signed in | Redirects to the role's dashboard. |
| GET | `/Dashboard/Patient` | Patient | Next visits and shortcuts. |
| GET | `/Dashboard/Doctor` | Doctor | Doctor's day (placeholder until the doctor screens are built). |
| GET | `/Dashboard/Admin` | Admin | Summary tiles and pending doctors. |
| POST | `/Dashboard/ApproveDoctor/{id}`, `/Dashboard/RejectDoctor/{id}` | Admin | Quick approve / reject from the dashboard. |
| GET | `/Notifications/Recent` | Signed in | Latest 8 notification items plus the unread count for the header bell popover. |
| POST | `/Notifications/MarkRead` | Signed in | Form body: `id` plus anti-forgery token; marks one notification read and returns the updated unread count. |
| POST | `/Notifications/MarkAllRead` | Signed in | Anti-forgery token; marks all notifications read and returns unread count `0`. |
| GET | `/Notifications` | Signed in | Legacy compatibility redirect to the current role dashboard; there is no standalone inbox page. |
| GET | `/Notifications/Preferences` | Signed in | Legacy compatibility redirect; notification preferences are embedded in Patient My Profile. |
| POST | `/Notifications/Preferences` | Signed in | Saves `InApp`, `Email`, `Sms`, `Reminder`, and `ReturnUrl` from the My Profile form. |
| GET | `/Notifications/UnreadCount` | Signed in | JSON `{ "count": 3 }` for the header bell. |
| WS | `/hubs/notifications` | Signed in | SignalR hub. Server → client method `notify` with `{ title, body }`, sent to one user. |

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
| GET | `/Admin/Overview` | KPI tiles and Chart.js charts. Query: `year`. |
| GET | `/Admin/Reports/export?format=pdf\|xlsx&year=2026` | Downloads the report as PDF or Excel. |
| GET | `/api/admin/reports/summary` | JSON summary tiles. |
| GET | `/api/admin/reports/monthly?year=` | JSON 12 months: count and paid revenue. |
| GET | `/api/admin/reports/top-doctors?take=5` | JSON most-booked doctors (`take` 1-20). |
| GET | `/api/admin/reports/top-specializations?take=5` | JSON most-booked specialties. |
| GET | `/api/admin/reports/demographics` | JSON patients by gender and age band. |
| GET | `/api/admin/reports/revenue?year=` | JSON paid, pending, paid by specialty. |
| GET | `/Admin/Doctors` | Doctor review. Query: `status` (Pending, Approved, Rejected, Suspended), `q`, `selected`. |
| POST | `/Admin/Doctors/{id}/{action}` | `action` = `Approve`, `Reject`, `Suspend`, `Reinstate`. Wrong transitions return `InvalidState`. The doctor is notified. |
| GET | `/Admin/Patients` | Patient search. Query: `q` (name, id, MC-number or phone), `active`, `page`. |
| POST | `/Admin/Patients/{id}/access` | `grant` = `true` / `false`. Suspending ends the patient's session within a minute. |
| GET | `/Admin/Appointments` | All appointments. Query: `status`, `from`, `to` (dates), `q`, `page` (a page past the end shows the last). |
| POST | `/Admin/Appointments/{id}/cancel` | `reason` (required, ≤ 500). Only Pending or Confirmed. Patient and doctor get one notification each, in Cairo time. |
| GET | `/Admin/Settings` | Specializations and clinic settings. |
| POST | `/Admin/Settings/specializations` | `name` (unique, case-insensitive). |
| POST | `/Admin/Settings/specializations/{id}/remove` | Refused while a doctor uses it. |
| POST | `/Admin/Settings` | `ClinicName`, `DefaultSlotMinutes` (5-240), `ReminderHours` (1-168), `SmsEnabled`, `EmailEnabled`, `ApproveDoctorsManually`, `AllowDarkMode`. |

Example: `GET /api/admin/reports/summary` →

```json
{ "appointments": 427, "activeDoctors": 6, "patients": 14, "revenue": 129370.00, "pendingDoctors": 1 }
```

## Development only

| Method | Path | Purpose |
|---|---|---|
| GET | `/Dev/Role?role=Patient\|Doctor\|Admin` | Role switcher cookie for the Fake account mode. 404 outside Development. Remove before release. |
| GET | `/dev/ui-kit` | UI kit gallery. 404 outside Development. |

## Not built yet

Doctor schedule, confirm / reject screens, working hours and vacations, medical records, document upload and
download, prescriptions (`/Prescriptions/Print/{id}` is already linked from notifications), and
`/Appointments/Details/{id}`. Add them here as they land.
