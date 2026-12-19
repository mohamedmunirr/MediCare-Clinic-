# MediCare Test Plan (Day 9)

Owner: Natalie  
Base Branch: `integration`  
Work Branch: `natalie-9-10`  
Freeze Milestone: Day 9, 18:00 (Schema, Contracts, and Feature Freeze)

---

## 1. Objectives

Verify that the MediCare ASP.NET Core 8 MVC platform meets its functional, security, data-integrity, UI/UX, and deployment-readiness requirements on the `integration` branch without breaking shared contracts or feature-flag isolation.

## 2. Scope & Feature State on `integration`

Per `src/MediCare.Web/appsettings.json`, `src/MediCare.Web/appsettings.Development.template.json`, and `src/MediCare.Services/Registration/ServiceRegistrations.cs`, every feature has a real EF Core service and the tracked configuration selects them (`Features:UseFake* = false`). Setting a `UseFake*` flag to `true` selects that feature's in-memory Fake for local demos and tests; the integration host `MediCareWebFactory` forces all Fakes on:

| Feature Area | Service Interface(s) | Real Service(s) | Tracked `appsettings.json` flag | Test Coverage Mode |
|---|---|---|---|---|
| Doctor Discovery & Profile | `IDoctorDiscoveryService`, `IDoctorProfileService` | `DoctorDiscoveryService`, `DoctorProfileService` | `UseFakeDoctorDiscovery = false`, `UseFakeDoctorProfile = false` | Unit (SQLite) + Integration host Fake (`SmokeTests`, `AdminDoctorReviewUiTests`) |
| Availability, Booking & Payment | `IAvailabilityService`, `IAppointmentService`, `IPaymentService` | `AvailabilityService`, `AppointmentService`, `PaymentService` | `false` | Unit + Integration host Fake (booking/payment/video tests) |
| Accounts, Patients, Notifications & Clinic Settings | `IAccountService`, `IPatientService`, `INotificationService`, `IClinicSettingsService` | `IdentityAccountService`, `EfPatientService`, `EfNotificationService`, `ClinicSettingsService` | `false` | Unit (SQLite + Fake parity) + Integration host Fake (`AdminSettingsUiTests`) |
| Admin, Specializations, Doctor Review & Reports | `IAdminService`, `ISpecializationService`, `IAdminDoctorService`, `IAdminPeopleServices`, `IAdminAppointmentService`, `IReportService` | `AdminService`, `SpecializationService`, `AdminDoctorService`, `AdminPeopleServices`, `AdminAppointmentService`, `ReportService`, `ReportExporter` | `false` | Unit (SQLite) + Integration host Fake (`SmokeTests`, `AdminDoctorReviewUiTests`) |
| Doctor Clinical Services | `IWorkingHoursService`, `IMedicalRecordService`, `IPrescriptionService` | `WorkingHoursService`, `MedicalRecordService`, `PrescriptionService` | `false` | Unit SQLite/Fake (`PrescriptionServiceTests`) + Integration/Fake controller coverage; document download remains disabled pending `BUG-003` |

> **Feature-switch rule:** The tracked configuration uses the real services; tests that use `MediCareWebFactory` run with all `UseFake* = true`. No QA claim should treat a feature as "Fake only" without noting whether the test host forces the Fake implementation.

## 3. Test Levels & Infrastructure

1. **Unit & Service Tests (`tests/MediCare.Tests/`)**
   - **Discovery & Patient Portal:** `DoctorDiscoveryServiceTests` (EF Core + in-memory SQLite + `StubAvailabilityService`), `DoctorProfilesAndMyCareTests` (controller unit tests with service stubs), `PrescriptionsControllerTests`.
   - **Accounts & Notifications:** `IdentityAccountServiceTests` (incl. `ApproveDoctorsManually` and `DefaultSlotMinutes`), `FakeAccountServiceTests` (Fake parity for settings-driven signup/admin detail), `IdentitySignInRulesTests`, `EfPatientServiceTests`, `EfNotificationServiceTests` (incl. global `SmsEnabled`/`EmailEnabled` gates), `NotificationFactoryTests`, `NotificationSenderAdapterTests`, `PhoneNumberNormalizerTests`, `ProfileValidationTests`, `ClinicTimeTests`, `ReminderWorkerTests`, `ConsultationJoinNotifierTests`.
   - **Admin & Reports:** `AdminDoctorServiceTests`, `AdminDoctorDetailTests` (admin-only `AdminDoctorDetailDto` vs public DTO), `AdminPeopleServiceTests`, `AdminQueryTests` (SQLite, plus real SQL Server when `MEDICARE_TEST_SQLSERVER` is set), `ReportTests` (Cairo year/month boundaries, cancelled/rejected revenue exclusions, Cairo demographics date, controller default year), `ExportTests` (Cairo PDF/XLSX timestamps with fixed clock).
   - **Clinical, Doctor Workflow & Video:** `PrescriptionServiceTests` (real SQLite + Fake), `DoctorDashboardTests`, `DoctorPrescriptionsTests`, `ConsultationPaymentServiceTests`, `VideoRoomPolicyTests`, `VideoWaitingRoomTests`.
   - **Data & Schema Freeze:** `DbSeederTests`, `DemoDataTests`, `FakeStoreTests`, `MigrationFreezeTests` (verifies `ApplicationDbContext` matches `ApplicationDbContextModelSnapshot` and enforces max length on all custom string columns per `FR-DB-07`).

2. **ASP.NET Core Integration Tests (`tests/MediCare.Tests/Integration/`)**
   - **Host:** `MediCareWebFactory` (`WebApplicationFactory<Program>`) running in-memory with `Database:MigrateOnStart = false`, `Database:SeedDemoData = false`, all `Features:UseFake* = true`, `TestAuthHandler` (`X-Test-Role` / `X-Test-User` headers), and `TestDomainClaimsTransformation` (hydrating `patient_id` / `doctor_id` claims from `FakeStore`).
   - **Smoke Tests (`SmokeTests.cs`):** Public, Dev (`/dev/ui-kit`, `/Dev/Role` blocked in Production with 404), Patient, Doctor, Admin routes (incl. `/Dashboard` → `/Admin/Overview` and removed legacy `/Dashboard/Admin` 404), API JSON endpoints, error pages (`/Error`, `/Error/404`, `/Error/403`), prototype layout presence, and prescription HTML print without PDF export.
   - **Authorization Tests (`AuthorizationTests.cs`, `MalakAuthorizationTests.cs`):** Anonymous redirects to `/Account/Login`, cross-role denials redirecting to `/Home/AccessDenied`, SignalR `/hubs/notifications/negotiate` auth, and anti-forgery token enforcement on state-changing `POST` actions.
   - **Admin Audit UI Tests (`AdminSettingsUiTests.cs`, `AdminDoctorReviewUiTests.cs`):** Configured clinic name in title/header, `AllowDarkMode = false` forcing light theme and hiding toggle/`mc.theme`, sign-up approval notice, auto-approved doctor signup signing in + redirecting to `/Dashboard/Doctor` with configured slot/license, manual signup staying Pending with sign-in denied, and Admin-only doctor review rendering email/phone/license/bio while public profile omits them.
   - **Doctor Workflow & Video Tests (`DoctorDashboardTests.cs`, `DoctorPrescriptionsTests.cs`, `BookingPaymentVideoTests.cs`):** Prototype doctor dashboard sections, standalone/tied prescriptions, booking/payment and consultation video waiting-room flow.

3. **UI, Responsive, Dark Mode & Accessibility QA**
   - Manual verification across `375px` (mobile), `768px` (tablet), and `1280px` (desktop) with `AllowDarkMode = true` (Light and Dark themes) and `AllowDarkMode = false` (forced light theme, no toggle), comparing against `Design/medicare-final-prototype.html` (`prototype.html`) and `docs/UI-KIT.md`.
   - Print check (`@media print`) on `/Prescriptions/Print/{id}`.

4. **CI Gate (`.github/workflows/ci.yml`)**
   - Automated build and test execution in `Release` configuration (`ubuntu-latest`, .NET `8.0.x`) on every `push` and `pull_request` targeting `develop` or `main`.

## 4. Entry & Exit Criteria

- **Entry Criteria (Day 9 Freeze at 18:00):**
  - Schema freeze verified by `MigrationFreezeTests`.
  - No unauthorized modifications to shared service interfaces, DTOs, or teammates' files.
- **Exit Criteria (Day 10 Handoff):**
  - `dotnet restore`, `dotnet build --no-restore -c Release`, and `dotnet test --no-build -c Release` pass with 0 warnings/errors and 0 failed/skipped tests on CI / local .NET 8 SDK.
  - All P0/P1 defects within Natalie's scope are resolved; external/teammate gaps are logged in `docs/QA/Bug-Reports.md` by Service & Method.
  - All QA documentation (`Test-Plan.md`, `Test-Cases.md`, `Bug-Reports.md`, `Requirements-Traceability.md`), `UI-UX-Guidelines.md`, `CI-CD.md`, and clean-machine `README.md` are complete.

## 5. Defect Severity Classification

| Severity | Definition | Handling |
|---|---|---|
| **Critical / P0** | Crash, security/authorization bypass, data loss, broken build/CI | Must fix immediately before merge; revert PR if CI breaks on `develop`. |
| **High / P1** | Core workflow blocked or missing integration endpoint (e.g., 404 link, an unimplemented real feature) | Fix if in owner's scope; otherwise log in `Bug-Reports.md` with Service + Method and notify owner. |
| **Medium / P2** | UI misalignment vs prototype, responsive/dark-mode polish, partial error handling | Fix before Day 9 Freeze or document clearly. |
| **Low / P3** | Minor copy, spacing, or non-blocking cosmetic issue | Fix if time permits. |
