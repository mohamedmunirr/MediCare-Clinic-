# MediCare Requirements Traceability Matrix (Day 10)

Owner: Natalie  
Branch Basis: `integration` / `natalie-9-10`

> **Accuracy Policy (`Instructions — Natalie`, Section 4):**  
> Each requirement records whether it is verified against the **Real EF Core / SQLite** implementation, **Fake / Stub** only, or **Blocked / Pending Teammate Delivery** on `integration`.

---

## 1. Functional Requirements Traceability

| Req ID | Requirement Summary | Implementation (`src/`) | Test Case(s) | Automated Test(s) | Status on `integration` |
|---|---|---|---|---|---|
| `FR-1.01` | Patient & Doctor registration, role assignment, E.164 phone & password rules | `IdentityAccountService`, `AccountController`, `ProfileValidation` | `TC-AUTH-01`, `TC-AUTH-02` | `IdentityAccountServiceTests`, `PhoneNumberNormalizerTests`, `ProfileValidationTests` | **Verified on Real (SQLite)** |
| `FR-1.02` | Doctor status gating at sign-in (`Approved` only; `Pending`/`Rejected`/`Suspended` denied) & account lockout | `IdentityAccountService`, `IDoctorProfileService.IsApprovedAsync` | `TC-AUTH-01` | `IdentitySignInRulesTests` | **Verified on Real (SQLite)** (with `FakeDoctorProfileService` in test DI; real `DoctorProfileService` exists) |
| `FR-1.03` | Patient profile read/update (DOB, gender, blood type, allergies, medical history) | `EfPatientService`, `PatientProfileController` | `TC-AUTH-02`, `TC-AUTH-04` | `EfPatientServiceTests`, `MalakAuthorizationTests` | **Verified on Real (SQLite)** + Auth Fake |
| `FR-2.01` | Public doctor search by Name, Specialization, City, Date & Pagination (Approved only) | `DoctorDiscoveryService`, `HomeController` | `TC-DISC-01`..`04` | `DoctorDiscoveryServiceTests` (SQLite), `SmokeTests` (Fake) | **Verified on Real (SQLite)** + Smoke Fake |
| `FR-2.02` | Public doctor profile with fee, location, weekly hours & next 7 days open slots in Cairo time | `DoctorDiscoveryService.GetProfileAsync`, `DoctorProfilesController`, `Views/DoctorProfiles/Profile.cshtml` | `TC-DISC-05`, `TC-DISC-06` | `DoctorDiscoveryServiceTests`, `DoctorProfilesAndMyCareTests`, `SmokeTests` | **Verified on Real (SQLite)** + Stub/Fake |
| `FR-2.03` | Availability slots in UTC range (`IAvailabilityService.GetSlotsAsync`) rendered in Cairo time for FullCalendar | `AvailabilityService`, `SlotsApiController`, `book.js` | `TC-BOOK-01`, `TC-BOOK-02` | `SmokeTests` | **Verified on Fake** (Real service in `integration`; `UseFakeAvailability = true` by default) |
| `FR-2.04` | Appointment booking, double-booking prevention, cancel & reschedule | `AppointmentService`, `AppointmentFactory`, `BookController`, `AppointmentsController`, `IX_Appointments_DoctorId_StartUtc` | `TC-BOOK-03`..`05` | `SmokeTests`, `AuthorizationTests` | **Verified on Fake** (Real service & DB unique index in `integration`; `UseFakeAppointment = true` by default) |
| `FR-2.05` | Patient read-only My Care portal (upcoming/past visits, filters, KPIs) | `MyCareController`, `MyCareViewModels`, `Views/MyCare/Index.cshtml` | `TC-CARE-01`, `TC-CARE-02`, `TC-CARE-05` | `DoctorProfilesAndMyCareTests`, `SmokeTests`, `AuthorizationTests` | **Verified on Fake / Stub** |
| `FR-3.01` | Doctor schedule, working hours & vacation blocking | `IWorkingHoursService` | — | — | **Fake Only** (`FakeWorkingHoursService`; real throws `NotReady`) |
| `FR-3.02` | Patient read-only view of Medical Records & Documents | `MyCareController`, `Views/MyCare/Index.cshtml`, `IMedicalRecordService` | `TC-CARE-03`, `TC-CARE-04` | `DoctorProfilesAndMyCareTests`, `SmokeTests` | **Verified on Fake Only** (Real `MedicalRecordService` throws `NotReady`; download disabled pending `BUG-003`) |
| `FR-3.03` | Patient Prescription history & HTML print view (`@media print`, no PDF export) | `PrescriptionsController`, `Views/Prescriptions/Index.cshtml`, `Print.cshtml` | `TC-RX-01`..`04` | `PrescriptionsControllerTests`, `SmokeTests`, `AuthorizationTests` | **Verified on Fake Only** (Real `PrescriptionService` throws `NotReady`) |
| `FR-4.01` | Notifications inbox, unread count, preferences, 24h reminders & SignalR push | `EfNotificationService`, `NotificationFactory`, `ReminderWorker`, `NotificationHub`, `NotificationsController` | `TC-AUTH-03`, `TC-AUTH-04` | `EfNotificationServiceTests`, `NotificationFactoryTests`, `NotificationSenderAdapterTests`, `ReminderWorkerTests`, `MalakAuthorizationTests` | **Verified on Real (SQLite)** + Hub Auth Fake (appointment link `/Appointments/Details/{id}` logged as `BUG-004`) |
| `FR-5.01` | Admin doctor approval/rejection/suspension, patient access control, appointment cancel | `AdminDoctorService`, `AdminPeopleServices`, `AdminAppointmentService`, `Admin*Controller` | `TC-ADM-01`, `TC-ADM-02` | `AdminDoctorServiceTests`, `AdminPeopleServiceTests`, `AdminQueryTests`, `SmokeTests`, `AuthorizationTests` | **Verified on Real (SQLite/SQL Server)** + Smoke Fake |
| `FR-5.02` | Admin analytics overview, demographics, revenue & PDF/Excel report exports | `AdminService`, `ReportService`, `ReportExporter`, `AdminOverviewController`, `AdminReportsController` | `TC-ADM-01`, `TC-ADM-02` | `ReportTests`, `ExportTests`, `AdminQueryTests`, `SmokeTests` | **Verified on Real (SQLite)** + Smoke Fake |
| `FR-5.03` | Clinic settings & specializations management | `SpecializationService`, `ClinicSettingsService`, `AdminSettingsController` | `TC-ADM-01`, `TC-ADM-02` | `AdminQueryTests`, `SmokeTests` | **Verified on Real (SQLite)** + Smoke Fake |

---

## 2. Non-Functional & Architecture Requirements Traceability

| Req ID | Requirement Summary | Implementation | Test Case(s) | Automated Test(s) | Status |
|---|---|---|---|---|---|
| `FR-ARC-01..06` | Layered N-tier dependency direction (`Web` -> `Services` -> `Data`), thin controllers, `ServiceResult<T>` | `MediCare.sln`, Controllers, `ServiceRegistrations.cs` | `TC-DISC-06`, `TC-RX-03` | `DoctorProfilesAndMyCareTests`, `PrescriptionsControllerTests` | **Verified** (except `DashboardController` `FakeStore` coupling logged as `BUG-005`) |
| `FR-DB-07` | All custom SQL Server string columns define explicit max lengths; schema frozen after Day 9 | `Configurations/*`, `Day9ColumnLengths` migration | `TC-ADM-03` | `MigrationFreezeTests` | **Verified (Design-time EF Model)** |
| `NFR-SEC-01` | Role-based `[Authorize(Roles = ...)]`, `[ValidateAntiForgeryToken]` on state-changing POSTs, dev routes blocked in Production | Controllers, `DevController`, `Program.cs` | `TC-BOOK-04..05`, `TC-CARE-05`, `TC-RX-04`, `TC-AUTH-04`, `TC-UI-01` | `AuthorizationTests`, `MalakAuthorizationTests`, `SmokeTests` | **Verified (Integration)** |
| `NFR-SEC-02` | Zero secrets/API keys/connection passwords in repo or workflows | `.gitignore`, `appsettings.json`, `ci.yml`, `deploy.yml` | — | Code & config audit | **Verified** |
| `NFR-TIME-01` | Store UTC in DB; convert to Africa/Cairo via `IClinicClock.ToClinicTime` in UI/notifications/exports | `ClinicClock`, `ClinicTime`, Razor views, `SlotsApiController` | `TC-DISC-05`, `TC-CARE-01`, `TC-RX-01` | `ClinicTimeTests` | **Verified** |
| `NFR-UI-01` | Prototype design parity, UI Kit component API, Light/Dark themes, Responsive (375/768/1280), 44px touch targets, Empty/Loading/Error states | `ui-kit.css`, `ui-kit.js`, `_Ui*.cshtml`, `Views/Home`, `DoctorProfiles`, `MyCare`, `Prescriptions`, `_Layout.cshtml` | `TC-UI-01`..`04` | `SmokeTests` + Manual Browser Checklist | **Verified (Code & Smoke)**; browser viewport run documented in `docs/Responsive-Review-Checklist.md` |
| `NFR-CI-01` | Automated CI build & test on `develop`/`main` (`Release`) + CD deployment workflow | `.github/workflows/ci.yml`, `.github/workflows/deploy.yml`, `.github/PULL_REQUEST_TEMPLATE.md` | — | GitHub Actions CI | **Configured & Verified** |
