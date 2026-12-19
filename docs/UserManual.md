# MediCare User Manual - Malak-owned scope

## 1. Development setup

1. Use the .NET 8 SDK and SQL Server LocalDB (or the team's configured SQL Server instance).
2. From `src/MediCare.Web`, copy `appsettings.Development.template.json` to `appsettings.Development.json`.
3. Check the `ConnectionStrings:Default` value in `appsettings.json`. Do not commit passwords, API keys, or the local Development file.
4. Run the Web project in the `Development` environment. With `Database:MigrateOnStart=true`, the application applies the EF migrations (including `AddConsultationMode`). With `Database:SeedDemoData=true`, the seeder creates the development roles and demo accounts/data if the database is empty.
5. `Features:UseFake...` selects each feature's implementation (`true` = in-memory Fake, `false` = EF Core real service). The tracked `appsettings.json` and `appsettings.Development.template.json` use the real services; switch individual flags to `true` in local Development when you want the in-memory demo store (`FAKE-DEMO-GUIDE.md`).

## 2. Development demo accounts

All seeded accounts use `Demo@12345` in the local Development database only:

| Role | Email | Notes |
|---|---|---|
| Admin | `admin@medicare.local` | Admin overview, doctor review, patients, appointments and settings (`/Admin/Overview`) |
| Approved Doctor | `salma.hassan@medicare.local` | Sign-in allowed (Approved status) |
| Patient | `ahmed@example.com` | Patient portal and profile |
| Pending Doctor | `karim.zaki@medicare.local` | Sign-in denied while status is Pending |

The Fake account mode has its own separate credentials documented in `FAKE-DEMO-GUIDE.md`. Do not confuse Fake credentials with Identity demo credentials.

## 3. Patient workflow

1. Open **Sign Up**, choose **Patient**, and enter name, email, international phone (`+20...`), password, date of birth, gender (optional), blood type, and allergies.
2. The server validates the submitted values, creates an Identity user, assigns the Patient role, creates a `PatientProfile`, and creates default notification preferences.
3. The patient is signed in automatically and routed to the home/doctor search page.
4. Open **My Profile** to view or update full name, phone, date of birth, gender, blood type, allergies, and medical history. The same page has a **Notification preferences** card (in-app, email, SMS, appointment reminders); all four are on by default.
5. The header **bell** opens the 8 latest notifications, lets you mark one or all as read, and opens each notification's destination link; there is no standalone inbox page (`/Notifications` redirects to your role home). Update channel preferences on **My Profile**.
6. The patient portal is read-only for medical records; it does not create or edit medical records.

### Consultation mode, payment option and video call

- When booking, the patient chooses a **consultation mode**: **In-clinic visit (Offline)** or **Online video consultation**. The mode is stored on the appointment (`Appointments.Mode`), shown on the confirmation, My appointments, the doctor dashboard and the admin appointments list, and mentions "Online video consultation" in the booking notification.
- The patient also chooses a **payment method**: **Cash at clinic**, **Card online** or **Wallet online**. Every booking creates one pending consultation-fee `Payments` row. Cash is collected when the visit is completed.
- There is **no live online payment gateway** in this release. Card and wallet use a clearly labelled **simulated demo checkout** at `/Payments/Checkout/{id}` (reachable right after booking, from the confirmation page, or with **Pay now** in My appointments). No real money is taken and no card or wallet details are collected or stored; the page has only a single **Pay … EGP now (demo)** button. Double payment is rejected.
- Cancelling or rejecting an appointment whose payment was paid marks the payment **Refunded**; rescheduling moves the pending payment's due date with the appointment.
- For an active (Pending or Confirmed) **online** appointment, the patient sees **Join now** in **My appointments** and the upcoming visits table of **My care**; the doctor sees **Join video call** in the schedule visit popup and the doctor dashboard only after confirming the appointment request. Both open `/Consultations/Room/{id}`. Only the appointment's own patient or doctor can open the room or join it (`VideoRoomPolicy`, shared with the SignalR hub); other users are denied and in-clinic, closed, or unconfirmed (doctor) appointments are sent back with a message. A patient who enters the room first waits in its **Waiting room** until the appointment's doctor admits them to the call.
- The doctor's room includes a **Waiting room** panel that lists each connected patient by name and connection with an **Admit** button; the doctor can see who is waiting and decide when to let them into the video consultation. Until admitted, the patient sees the waiting-room message and cannot send or receive WebRTC signals. Admitting the patient starts the call, removes them from the waiting list, and keeps the doctor's waiting list live for reconnects and additional waiting connections.
- The call uses SignalR signaling at `/hubs/video` (one group per appointment) and browser-to-browser WebRTC audio/video with a public STUN server. The server only relays session descriptions and ICE candidates; media does not pass through the server. The room has mute-microphone, camera on/off, **Full screen** (native browser fullscreen, with a full-window CSS fallback; the button toggles to **Exit full screen** and closes with Escape) and leave-call controls. During the call the doctor can open **Write prescription**, fill the standalone prescription panel, and save it without leaving the room (the save is submitted with `fetch`, so the video call stays connected). If camera/microphone permission is denied or no device exists, the participant can still join to watch and listen.
- When one participant joins an online consultation near its scheduled time (15 minutes before the start through 15 minutes after the visit ends), the other participant gets a **waiting in the video room** notification (patient joining notifies the doctor, doctor joining notifies the patient). The notification links straight to `/Consultations/Room/{id}`. If the other participant is already in the room no notice is sent, and repeated joins or reconnects by the same participant are collapsed for 5 minutes so the other side is not spammed.
- The payment service is selected like other features: `Features:UseFakePayment` (`true` uses the in-memory Fake, `false` uses the EF-backed `PaymentService`).

## 4. Doctor workflow

1. Open **Sign Up**, choose **Doctor**, and provide name, email, international phone, password, specialization, city, consultation fee, and license number.
2. The Identity user receives the Doctor role. The application requests a `Pending` DoctorProfile through `IDoctorProfileService` and uses the clinic's `DefaultSlotMinutes` for the new doctor's schedule.
3. If Admin Settings → **Approve new doctors manually** is on (the default), or if settings cannot be read, the registration page confirms that approval is required and shows **Pending**. The admin reviews and approves or rejects the doctor before sign-in.
4. If **Approve new doctors manually** is off, the doctor profile is approved immediately, the doctor is signed in, and the browser is redirected to `/Dashboard/Doctor`.
5. A doctor with Pending, Rejected, or Suspended status must not sign in. Only Approved doctors may enter the Doctor Dashboard. The Sign Up page notice reflects the current approval setting.
6. The Doctor Dashboard follows the MediCare prototype: date and time-of-day greeting with the doctor's surname, specialty · city, four KPI cards (**Pending requests**, **Total patients**, **Avg. visit time**, **Visits this week**), an **Up next** card (patient initials, details, blood type, allergy, phone, reason, last visit, **Join video call** for confirmed online visits, **Start visit** and **Open record**), today's schedule, **Appointment requests** with **Confirm** and **Reject** actions, and a Sun–Sat **Visits by day** chart that marks today and the doctor's off days. A pending request must be confirmed before the doctor can join its video room. **Start visit** completes a confirmed appointment and opens the standalone prescription form directly; **Open record** opens the patient's medical records; **Edit profile** stays in the dashboard header. The separate Visit Record creation step was removed while medical-record history stays read-only. Demo data keeps only 3 past appointments (#6, #7, #8) so history screens stay easy to test.
7. Doctors can issue a prescription **without a visit record**: use **New prescription** on **My Patients**, **+ Create prescription** on **Medical Records**, or **Write prescription** inside the video consultation room. The standalone form shows "NO VISIT RECORD", accepts an optional diagnosis (defaults to "General prescription"), and validates at least one medication. The doctor must already know the patient through at least one appointment; other attempts are refused. Prescriptions created from a visit record card keep the record's diagnosis and one-per-record rule. Both kinds appear in the patient's **My care** / **Prescription history** and print through the same HTML sheet.
8. Doctor profile persistence and status transitions use the real EF-backed `DoctorProfileService` when `Features:UseFakeDoctorProfile` is `false` (the default in `appsettings.json`); `true` selects the in-memory development Fake store, which resets on restart.

## 5. Admin workflow

1. Sign in using the Admin demo account; `/Dashboard` and the post-sign-in redirect take Admins to `/Admin/Overview`. The legacy `/Dashboard/Admin` page and `/Dashboard/ApproveDoctor/{id}` / `/Dashboard/RejectDoctor/{id}` actions are removed (404).
2. The top navigation has **Overview**, **Doctors**, **Patients**, **Appointments** and **Settings**.
3. **Overview (`/Admin/Overview`)** shows KPI tiles and Chart.js charts. Report years, monthly buckets and demographics ages are calculated in Cairo clinic time; `year` defaults to the current Cairo clinic year. **Export PDF / Export Excel** (`/Admin/Reports/export?format=pdf|xlsx&year=...`) downloads the same data and stamps the export with Cairo time.
4. **Doctors (`/Admin/Doctors`)** filters by All / Pending / Approved / Suspended / Rejected and search text. Selecting a doctor shows their admin-only details — email, phone, license number, hospital, experience, fee, slot length and bio — from `AdminDoctorDetailDto`; contact and license details are not exposed in the public doctor profile. The available actions depend on status: approve or reject a Pending doctor, suspend an Approved doctor, or reinstate a Suspended doctor (`InvalidState` otherwise); the doctor is notified.
5. **Patients** searches by name/id/MC-number/phone and can suspend/restore access (protected by Admin authorization and service checks; suspension ends an existing session within a minute). **Appointments** lists all visits and cancels Pending/Confirmed visits with a required reason, notifying the patient and doctor with Cairo time.
6. **Settings (`/Admin/Settings`)** manages specializations (add; remove only when no doctor uses it), clinic name (browser title and header brand), default slot minutes (used for newly registered doctors' profiles/schedules), reminder hours (appointment reminder lead time), home page hero/secondary images (JPG/PNG/WEBP up to 5 MB), and these switches:
   - **SMS notifications / Email notifications**: global delivery gates. When off, no SMS or email is sent to any patient; the in-app inbox, bell and live toast still work according to each user's preferences.
   - **Approve new doctors manually**: when on, doctor signup creates a Pending account that an Admin must approve; when off, new doctors are approved automatically and signed in to `/Dashboard/Doctor` immediately.
   - **Allow dark mode**: when off, every page is forced to the light theme and the top-bar theme toggle is hidden; saved `mc.theme` preferences are ignored while it is off.

## 6. Notifications

- `INotificationFactory` creates notification payloads for appointment and prescription events.
- `INotificationService.PublishAsync` saves the inbox item first, then attempts delivery according to saved preferences.
- A delivery failure is logged and must not cause the feature that published the notification to fail.
- If a user turns **Appointment reminders** off, `AppointmentReminder` notifications are skipped entirely (no inbox item, push, SMS or email). All other notification types follow the In-app / Email / SMS switches.
- Admin Settings' **SMS notifications** and **Email notifications** are global gates checked before outbound delivery: off means no SMS/email for any user (preferences do not override the global switch). In-app notifications and SignalR pushes are unaffected by those two switches.
- Notification text and the inbox show **Cairo (clinic) time**; the database stores UTC.
- Each notification carries a link: appointments open `/Appointments/Details/{id}` (confirmed online visits continue to `/Consultations/Room/{id}`; pending online visits route the doctor to `/Dashboard/Doctor` to confirm first; other visits open the matching appointments list or doctor dashboard), waiting-in-room notices open `/Consultations/Room/{id}` directly, and prescriptions open `/Prescriptions/Print/{id}`. Clicking a bell item marks it read and opens its link; if marking read fails, the link still opens. Clicking a live toast also opens its link.
- Email uses the SendGrid adapter when an API key and verified sender are configured; otherwise the development log sender is registered.
- SMS uses the Twilio adapter when Account SID, Auth Token, and E.164 From Number are configured; otherwise the development log sender is registered.
- Realtime delivery uses Mohamed's SignalR hub (`/hubs/notifications`) through `IRealtimeNotifier`.

### Live notifications (bell and toast)

- Every signed-in page shows a **bell** in the top bar with the number of unread notifications (it shows `99+` above 99). Selecting it opens the recent-notifications popover (latest 8 with links and mark-read actions); there is no standalone inbox page.
- The top-bar theme toggle is shown only when Admin Settings → **Allow dark mode** is on. When dark mode is disabled, the page renders with `data-theme="light"`, a light `color-scheme`, and no toggle or saved-theme lookup.
- When a new notification arrives and **In-app** is on, a short **toast** appears in the corner (title and message) and the bell number goes up immediately. Notifications with a destination show **Open →**; clicking the toast opens that page.
- The number is also refreshed when the page loads, every minute, when you return to the browser tab and after a lost connection comes back, so it stays correct even if live delivery is off or the connection drops.
- If the SignalR script cannot be loaded (for example the CDN is blocked), the bell still works through the periodic refresh; only the instant toast is missing.

### Appointment reminders

- A background worker (`ReminderWorker`) checks every 10 minutes for **confirmed** appointments that start within the clinic's **Reminder hours** (Admin, Settings; 24 hours when it cannot be read) and have not been reminded yet.
- It sends one reminder per appointment to the patient and then marks the appointment as reminded, so the patient is never reminded twice.
- The patient receives it according to their preferences: reminders must be on, then In-app / Email / SMS decide the channels. A patient with **Appointment reminders** off gets nothing.
- Optional settings: `Reminders:Enabled` (default `true`), `Reminders:IntervalMinutes` (default `10`), `Reminders:InitialDelaySeconds` (default `30`).

### Optional local provider configuration

Use .NET User Secrets. Never paste API credentials into tracked JSON files:

```bash
dotnet user-secrets init --project src/MediCare.Web
dotnet user-secrets set "Notifications:SendGrid:ApiKey" "<SENDGRID_API_KEY>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:SendGrid:FromEmail" "<VERIFIED_SENDER_EMAIL>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:AccountSid" "<TWILIO_ACCOUNT_SID>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:AuthToken" "<TWILIO_AUTH_TOKEN>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:FromNumber" "+<TWILIO_NUMBER>" --project src/MediCare.Web
```

## 7. Validation and security notes

- Phone numbers must be international E.164 numbers, for example `+201001234567`.
- Passwords in Identity must satisfy the configured policy: 8+ characters, uppercase, lowercase, digit, and non-alphanumeric character.
- Profile fields are validated on the server: gender must be Female/Male/Other, blood type one of A+, A-, B+, B-, AB+, AB-, O+, O-, birth date not in the future, allergies up to 500 characters, medical history up to 4000 characters.
- Deactivating a patient (Admin) rotates the user's security stamp; an already signed-in session is rejected within about one minute.
- Mutating MVC actions must use anti-forgery validation and appropriate role authorization.
- Patient profile access is resolved from the signed-in user's ID; users cannot choose another patient's ID to edit another profile.
- Keep the Development Fake Role Switcher only for development testing. It must not replace an authenticated Identity principal.
- The production environment must not seed development demo accounts.

## 8. Current integration boundary

The account/patient EF services, database-backed notification inbox/preferences, SendGrid/Twilio adapters, the reminder worker, the bell/toast client and the clinic settings/report services are integrated and selected by the `Features:UseFake...` switches. The tracked configuration defaults to the real EF Core services; Fakes remain available for Development demos and the integration test host. Doctor profile/working-hours/medical-record/prescription real services and admin/booking services have EF-backed implementations with Fake parity. File storage defaults to local uploads under `App_Data/uploads` (configure a persistent uploads folder in production; see `docs/Setup.md`).

## 9. Test commands

From the solution root:

```bash
dotnet restore MediCare.sln
dotnet build MediCare.sln --no-restore
dotnet test MediCare.sln --no-build
```

The unit tests use SQLite in-memory databases and a captured HTTP handler; they do not send real SMS or email and do not require provider credentials.
