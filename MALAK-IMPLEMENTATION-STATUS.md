# Malak implementation update (based on Ashraf branch)

## Included in this handoff

- Enabled ASP.NET Core Identity in `Program.cs` with `ApplicationUser`, `IdentityRole`, EF Core stores, password rules, lockout, and application cookie settings.
- Added `MediCareClaimsPrincipalFactory` so Identity sessions include the existing `patient_id` and `doctor_id` claims when the matching profile is present in SQL Server.
- Added `IdentityAccountService` for patient registration, doctor registration hand-off, password sign-in, role routing, patient active-state checks, and doctor approval checks.
- Kept Fake Account login available behind `Features:UseFakeAccount` and made the DevRole middleware leave real Identity sessions untouched.
- Added `EfPatientService` for profile lookup/update, active access, and patient search.
- Added `PatientProfileController` and the My Profile page.
- Added `EfNotificationService` for DB inbox, read/unread operations, unread count, preferences, and best-effort channel dispatch through the existing notifier/sender contracts.
- Added `INotificationFactory` and `NotificationFactory` for appointment and prescription notification payloads.
- Added the notification service, mark-read/mark-all-read actions, preferences UI embedded in My Profile, and unread-count endpoint.
- Added `appsettings.Development.template.json`; copy it to `appsettings.Development.json` locally to turn on Identity + EF Patient + EF Notifications.

## Still depends on team members

- Doctor profile persistence and status changes still use `IDoctorProfileService`. The current registration in the branch is Leqaa's Fake implementation. New doctor profiles created through Identity therefore remain in the in-memory Fake store until Leqaa supplies and registers the real EF implementation. Existing seeded doctors are present in SQL Server via Ashraf's seed and can be checked against the Fake statuses in the current Development setup.
- SignalR Hub / real `IRealtimeNotifier` implementation is Mohamed's task. The current `LogRealtimeNotifier` is retained, so inbox persistence works but live browser push is not yet active.
- Twilio and SendGrid REST adapters are included. They are selected only when their required local User Secrets are present; otherwise `LogSmsSender` and `LogEmailSender` remain active.
- ReminderWorker requires the integrated appointment upcoming/reminder-marking contract from Mohamed; the current team Integration source includes the worker and the appointment-side contract, but its end-to-end scheduled delivery still requires a live run.
- The header bell/Toast integration is shared with Natalie/Mohamed; the notification data endpoints are owned by Malak. The standalone inbox page was later removed in favor of the prototype-style bell popover.
- Authorization test helper and team-wide route verification should be completed with Natalie when her helper is ready.

## Local setup

1. Ensure SQL Server LocalDB is installed and available.
2. Copy `src/MediCare.Web/appsettings.Development.template.json` to `src/MediCare.Web/appsettings.Development.json`.
3. Review the local connection string in `appsettings.json` / User Secrets. Never commit passwords or the local Development config.
4. Run the Web project in Development. `MigrateOnStart=true` applies Ashraf's existing `InitialCreate` migration; `SeedDemoData=true` seeds Identity roles, demo users, patient/doctor rows, appointments and payment data only if the database is empty.
5. Seeded Identity accounts use `Demo@12345`:
   - Admin: `admin@medicare.local`
   - Doctor: `salma.hassan@medicare.local`
   - Patient: `ahmed@example.com`
   - Pending doctor: `karim.zaki@medicare.local`
6. New Identity registration requires an E.164 phone, e.g. `+201001234567`, and a password meeting the Identity policy (8+ characters, uppercase, lowercase, digit, non-alphanumeric).
7. Optional email/SMS provider setup (never place these values in tracked JSON):
   ```bash
   dotnet user-secrets init --project src/MediCare.Web
   dotnet user-secrets set "Notifications:SendGrid:ApiKey" "<SENDGRID_API_KEY>" --project src/MediCare.Web
   dotnet user-secrets set "Notifications:SendGrid:FromEmail" "<VERIFIED_SENDER_EMAIL>" --project src/MediCare.Web
   dotnet user-secrets set "Notifications:Twilio:AccountSid" "<TWILIO_ACCOUNT_SID>" --project src/MediCare.Web
   dotnet user-secrets set "Notifications:Twilio:AuthToken" "<TWILIO_AUTH_TOKEN>" --project src/MediCare.Web
   dotnet user-secrets set "Notifications:Twilio:FromNumber" "+<TWILIO_NUMBER>" --project src/MediCare.Web
   ```

## Migration note

No new entities or schema fields were introduced in this update, so Ashraf's `InitialCreate` migration is reused; no new migration was generated here.


## Independent completion added after the first handoff

- Added `Gender` as an additive DTO/request property (without changing the existing positional constructor signatures), plus patient sign-up/profile view models, EF mapping, Fake mapping, and the demographics Fake report. The `PatientProfile.Gender` column already existed in Ashraf's InitialCreate migration, so this change does not require a schema migration.
- Added Malak-owned unit tests for E.164 phone normalization, Identity patient registration, EF patient profile operations, EF notification inbox/preferences/delivery isolation, NotificationFactory payloads, and SendGrid/Twilio HTTP request construction. Provider tests use a captured HTTP handler and do not send live messages.
- Added Patient, Doctor, and Admin Activity diagrams and State diagrams in `docs/Diagrams/malak-role-activity-and-state-diagrams.md`.
- Expanded `docs/UserManual.md` and added a manual responsive QA checklist in `docs/Responsive-Review-Checklist.md`.

## Manual checks still required on the developer machine

- Run `dotnet restore MediCare.sln`, `dotnet build MediCare.sln`, and `dotnet test MediCare.sln` with the .NET 8 SDK. This environment does not have `dotnet`, so a successful compile/test run is not claimed here.
- Run the responsive checklist in a browser and record actual pass/fail evidence.
- Test actual SendGrid/Twilio delivery only after valid provider credentials and a verified sender/number are configured in User Secrets. Automated tests only verify outbound HTTP request construction.

## Current non-Malak team dependencies

- Leqaa: real EF-backed DoctorProfile persistence and status transitions.
- Mohamed: SignalR Hub / real `IRealtimeNotifier`, appointment integration required by ReminderWorker.
- Natalie: shared Layout bell/Toast integration and authorization test helper/team-wide page authorization checks.


## Third pass (gap review against Malak's 10-day plan)

Fixed / added (all independent of other team members):

- **Bug fix:** `NotificationFactory` returned no `Link`, so `NotificationFactoryTests` could not pass. Appointment notifications now link to `/Appointments/Details/{id}` and prescriptions to `/Prescriptions/Print/{id}`.
- **Reminder preference is now enforced.** `EfNotificationService` and `FakeNotificationService` skip `AppointmentReminder` entirely when the user turned reminders off. (Needed by the ReminderWorker later.)
- **Cairo time.** New `ClinicTime` helper (Africa/Cairo, then Windows "Egypt Standard Time", then UTC fallback). Used by the factory text and the Notifications inbox instead of the server's local time. When the team's shared `IClinicClock` lands, replace the body of `ClinicTime` with a call to it.
- **My Profile contains notification preferences** (as required by the plan). The form is a shared partial (`Views/Notifications/_PreferencesForm.cshtml`) embedded in My Profile with a safe local `returnUrl`; the standalone preferences view has since been removed.
- **Server-side profile validation** (`ProfileValidation`): gender and blood-type lists with canonical storage, birth date range, allergies and history length, name/city/license/fee bounds. Used by sign-up and My Profile.
- **Phone validation shows a field error** (E.164) on Sign Up and My Profile instead of a generic message.
- **Deactivated patients lose their session.** `SetAccessAsync(false)` rotates the security stamp and `Program.cs` sets `SecurityStampValidatorOptions.ValidationInterval` to 1 minute.
- Sign Up redirects an already signed-in user to the dashboard.
- New/extended tests: reminder preference, factory links and clinic-time label, security-stamp rotation, profile validation, sign-up validation, `ClinicTime`.

Shared files touched (review in a small PR): `Program.cs` (one `Configure<SecurityStampValidatorOptions>` line).

Still intentionally left because they depend on teammates:

- ReminderWorker (uses Mohamed's `GetUpcomingAsync` / `MarkReminderSentAsync`; verify the live scheduled flow in the integrated application).
- The SignalR client, Toast and bell counter are wired in `_Layout` with Natalie's UI helper and Mohamed's Hub. The 11 Dec UI revision replaces the bell link with a prototype-style dropdown and removes the standalone inbox page.
- Real `IDoctorProfileService` (Leqaa) and removing the Role Switcher after team-wide login checks.
- Authorization test cases (with Natalie's `AsRole` helper).
- Doctor suspension while signed in: handled by the doctor-status owner; patients are covered above.

Not verified here: `dotnet` is unavailable in this environment. All `.cs` files were syntax-checked with a C# parser (0 errors) but not compiled; Razor views were reviewed by hand. Run `dotnet build` and `dotnet test` before pushing.


## Fourth pass (days 6 to 10 of the plan, after the team integration)

Unblocked by the integration build: Mohamed's `NotificationHub` and `SignalRRealtimeNotifier`, the real `IAppointmentService.GetUpcomingAsync` / `MarkReminderSentAsync`, and Natalie's `window.MediCareUi.toast` and test helpers (`As`, `AsAnonymous`).

Added (no existing names, signatures, routes or contracts were changed):

- `Services/Accounts/ReminderWorker.cs` (`BackgroundService`) registered in `AddAccountsFeature`. Every 10 minutes it reads `IAppointmentService.GetUpcomingAsync(window)` (window = Clinic settings `ReminderHours`, 24 when unreadable), finds the patient's user id with `IPatientService.GetProfileAsync`, publishes `factory.ForAppointment(AppointmentReminder, ...)` through `INotificationService.PublishAsync`, then calls `MarkReminderSentAsync`. An in-memory id set prevents repeats if marking fails or the Fake appointment service (which never marks) is active. One failing appointment does not stop the others and is retried on the next pass. Config: `Reminders:Enabled`, `Reminders:IntervalMinutes`, `Reminders:InitialDelaySeconds`.
- Layout: `_NotificationBell.cshtml` (prototype-style bell popover with unread badge and latest notifications), `wwwroot/js/notifications.js` (SignalR client on `/hubs/notifications`, toast through `MediCareUi.toast`, unread count and recent items refreshed on open / every minute / tab focus / reconnect), `wwwroot/css/notifications.css`. `_Layout.cshtml` got three additions only: the stylesheet link, the bell partial, and (signed-in users only) the SignalR CDN script (cdnjs, microsoft-signalr 8.0.0) plus `notifications.js`.
- Tests: `Accounts/ReminderWorkerTests.cs`, `Accounts/IdentitySignInRulesTests.cs` (Pending / Rejected / Suspended doctor, doctor without profile, suspended patient, patient without profile, user without role, same message for wrong password and unknown email, lockout), `Integration/MalakAuthorizationTests.cs` (unread count anonymous and per role, hub negotiate anonymous and signed in, anti-forgery on state-changing notification/profile actions, signed-in redirect from Login/SignUp, bell and scripts only for signed-in pages).
- Docs: `docs/UserManual.md` now describes the bell, toast and reminders and the updated integration boundary.

Still depends on others / manual steps:

- Removing the Role Switcher (plan day 7) needs the team-wide real-login check on Leqaa's, Mohamed's, Natalie's and Ashraf's pages first. `DevRoleMiddleware` already leaves real Identity sessions untouched, so nothing blocks the removal except that check.
- `UseFakeWorkingHours`, `UseFakeMedicalRecord`, `UseFakePrescription` are Leqaa's flags and still throw `NotReady` when set to false.
- Responsive review of the Malak pages must be done in a browser with `docs/Responsive-Review-Checklist.md`.
- Live SMS/Email delivery needs real provider keys in User Secrets.
- Not compiled or run here (no `dotnet`): run `dotnet build` and `dotnet test` before pushing. If the cdnjs SignalR version is not available for you, change the version in `_Layout.cshtml` (any 8.0.x).



## Notification UI revision (11 Dec 2026)

- Replaced the standalone Notifications inbox page with a prototype-style bell popover in the shared header. The popover shows the latest 8 items, category, title, body, timestamp, unread dot/count, and supports marking one item or all items as read.
- Removed the standalone Notifications and Notification Preferences pages. Notification preferences remain embedded in Patient My Profile through `Views/Notifications/_PreferencesForm.cshtml`.
- Removed Notifications links from Patient, Doctor, and Admin navigation. The old `/Notifications` URL redirects to the current role dashboard; the old GET `/Notifications/Preferences` redirects to My Profile for patients.
- Added `/Notifications/Recent` JSON for the popover. Existing `/Notifications/UnreadCount`, SignalR client, and `PublishAsync` persistence remain in place.
- Updated integration/smoke tests and API documentation for the popover behavior.
- Manual validation still required: run `dotnet build MediCare.sln` and `dotnet test MediCare.sln`, then launch the Web project and verify the bell opens/closes, list data loads, individual/all-read actions update the badge, and My Profile preferences still save. This environment has no .NET SDK, so a successful compile/test run is not claimed here.


UI handoff (11 Dec): the notification experience is now a header popover, not a separate page. The `Views/Notifications/_PreferencesForm.cshtml` partial remains embedded in Patient My Profile.
