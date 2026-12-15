# MediCare Test Plan (Day 9)

Owner: Natalie  
Base Branch: `integration`  
Work Branch: `natalie-9-10`  
Freeze Milestone: Day 9, 18:00 (Schema, Contracts, and Feature Freeze)

---

## 1. Objectives

Verify that the MediCare ASP.NET Core 8 MVC platform meets its functional, security, data-integrity, UI/UX, and deployment-readiness requirements on the `integration` branch without breaking shared contracts or feature-flag isolation.

## 2. Scope & Feature State on `integration`

Per `src/MediCare.Web/appsettings.json` and `src/MediCare.Services/Registration/ServiceRegistrations.cs`, features fall into two runtime categories on `integration`:

| Feature Area | Service Interface(s) | Real Service in `integration` | Default Flag in `appsettings.json` | Test Coverage Mode |
|---|---|---|---|---|
| Doctor Discovery & Profile | `IDoctorDiscoveryService` | Yes (`DoctorDiscoveryService`) | `UseFakeDoctorDiscovery = true` | Unit (SQLite) + Integration Smoke (Fake) |
| Availability & Booking | `IAvailabilityService`, `IAppointmentService` | Yes (`AvailabilityService`, `AppointmentService`) | `UseFakeAvailability = true`, `UseFakeAppointment = true` | Unit + Integration Smoke (Fake) |
| Doctor Profile & Status | `IDoctorProfileService` | Yes (`DoctorProfileService`) | `UseFakeDoctorProfile = true` | Unit + Integration (`UseFakeDoctorProfile = false` in `appsettings.Development.template.json`) |
| Accounts, Patients & Notifications | `IAccountService`, `IPatientService`, `INotificationService` | Yes (`IdentityAccountService`, `EfPatientService`, `EfNotificationService`) | `true` in `appsettings.json`, `false` in dev template | Unit (SQLite + captured HTTP) + Integration Auth (Fake) |
| Admin, Specializations, Settings & Reports | `IAdminService`, `ISpecializationService`, `IClinicSettingsService`, `IReportService`, `IAdminDoctorService`, `IAdminPeopleServices` | Yes | `true` in `appsettings.json`, `false` in dev template | Unit & Integration (SQLite + optional SQL Server) + Smoke (Fake) |
| Working Hours | `IWorkingHoursService` | **No** (`throw FeatureFlags.NotReady("WorkingHours")`) | `UseFakeWorkingHours = true` | **Fake only** (`FakeWorkingHoursService`) |
| Medical Records & Documents | `IMedicalRecordService` | **No** (`throw FeatureFlags.NotReady("MedicalRecord")`) | `UseFakeMedicalRecord = true` | **Fake only** (`FakeMedicalRecordService` + controller stubs) |
| Prescriptions | `IPrescriptionService` | **No** (`throw FeatureFlags.NotReady("Prescription")`) | `UseFakePrescription = true` | **Fake only** (`FakePrescriptionService` + controller stubs) |

> **Critical Rule:** Features whose real EF Core implementations are not yet merged into `integration` (`IWorkingHoursService`, `IMedicalRecordService`, `IPrescriptionService`) are documented and tested strictly against their **Fake** implementations (`UseFake* = true`). No test case or traceability row claims real-DB verification for those three services.

## 3. Test Levels & Infrastructure

1. **Unit & Service Tests (`tests/MediCare.Tests/`)**
   - **Discovery & Patient Portal:** `DoctorDiscoveryServiceTests` (EF Core + in-memory SQLite + `StubAvailabilityService`), `DoctorProfilesAndMyCareTests` (controller unit tests with service stubs), `PrescriptionsControllerTests`.
   - **Accounts & Notifications:** `IdentityAccountServiceTests`, `IdentitySignInRulesTests`, `EfPatientServiceTests`, `EfNotificationServiceTests`, `NotificationFactoryTests`, `NotificationSenderAdapterTests`, `PhoneNumberNormalizerTests`, `ProfileValidationTests`, `ClinicTimeTests`, `ReminderWorkerTests`.
   - **Admin & Reports:** `AdminDoctorServiceTests`, `AdminPeopleServiceTests`, `AdminQueryTests` (SQLite, plus real SQL Server when `MEDICARE_TEST_SQLSERVER` is set), `ReportTests`, `ExportTests`.
   - **Data & Schema Freeze:** `DbSeederTests`, `DemoDataTests`, `FakeStoreTests`, `MigrationFreezeTests` (verifies `ApplicationDbContext` matches `ApplicationDbContextModelSnapshot` and enforces max length on all custom string columns per `FR-DB-07`).

2. **ASP.NET Core Integration Tests (`tests/MediCare.Tests/Integration/`)**
   - **Host:** `MediCareWebFactory` (`WebApplicationFactory<Program>`) running in-memory with `Database:MigrateOnStart = false`, `Database:SeedDemoData = false`, all `Features:UseFake* = true`, `TestAuthHandler` (`X-Test-Role` / `X-Test-User` headers), and `TestDomainClaimsTransformation` (hydrating `patient_id` / `doctor_id` claims from `FakeStore`).
   - **Smoke Tests (`SmokeTests.cs`):** Public, Dev (`/dev/ui-kit`, `/Dev/Role` blocked in Production with 404), Patient, Doctor, Admin routes, API JSON endpoints, error pages (`/Error`, `/Error/404`, `/Error/403`), prototype layout presence, and prescription HTML print without PDF export.
   - **Authorization Tests (`AuthorizationTests.cs`, `MalakAuthorizationTests.cs`):** Anonymous redirects to `/Account/Login`, cross-role denials redirecting to `/Home/AccessDenied`, SignalR `/hubs/notifications/negotiate` auth, and anti-forgery token enforcement on state-changing `POST` actions.

3. **UI, Responsive, Dark Mode & Accessibility QA**
   - Manual verification across `375px` (mobile), `768px` (tablet), and `1280px` (desktop) in both Light and Dark themes, comparing against `Design/medicare-final-prototype.html` (`prototype.html`) and `docs/UI-KIT.md`.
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
| **High / P1** | Core workflow blocked or missing integration endpoint (e.g., 404 link, `NotReady` service) | Fix if in owner's scope; otherwise log in `Bug-Reports.md` with Service + Method and notify owner. |
| **Medium / P2** | UI misalignment vs prototype, responsive/dark-mode polish, partial error handling | Fix before Day 9 Freeze or document clearly. |
| **Low / P3** | Minor copy, spacing, or non-blocking cosmetic issue | Fix if time permits. |
