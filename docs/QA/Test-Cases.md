# MediCare Test Cases (Day 9)

Owner: Natalie  
Branch Basis: `integration` / `natalie-9-10`

> **Verification Legend:**
> - **Automated (Real/SQLite):** Verified against real service implementation using in-memory SQLite (`DoctorDiscoveryServiceTests`, `AdminQueryTests`, `Ef*Tests`, etc.).
> - **Automated (Fake/Stub):** Verified using `MediCareWebFactory` (`Features:UseFake* = true`) or controller stubs.
> - **Automated (Fake Only — Real Not in `integration`):** Real EF service throws `FeatureFlags.NotReady(...)` on `integration`; tested strictly against Fake implementation.
> - **Manual Browser Check:** Requires interactive browser verification at `375px`, `768px`, and `1280px`.

---

## 1. Public Doctor Discovery & Doctor Profile

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-DISC-01` | List only Approved doctors on `/` | SQLite (`DoctorDiscoveryService`) & Smoke (`FakeStore`) | Seed Pending, Approved, Rejected, Suspended doctors; call `SearchAsync` / `GET /` | Only `Approved` doctors are returned and rendered in `.doc-card` cards | `DoctorDiscoveryServiceTests.Only_approved_doctors_are_listed` (Automated Real/SQLite) + `SmokeTests` (Automated Fake) |
| `TC-DISC-02` | Filter doctors by Name, Specialty, City, and Date | SQLite (`DoctorDiscoveryService`) | Submit `GET /?Name=...&SpecializationId=...&City=...&Date=yyyy-MM-dd` | Filters match case-insensitively; SQL wildcards (`%`, `_`, `[a-z]`) match literally; date filter returns only doctors with open slots that Cairo day | `DoctorDiscoveryServiceTests` (Automated Real/SQLite) |
| `TC-DISC-03` | Pagination preserves active filters | Smoke (`FakeStore`) | Navigate to page 2 via `_Pager` with query parameters | Query parameters (`Name`, `City`, `SpecializationId`, `Date`) remain in URL; `page=2` updates | `DoctorDiscoveryServiceTests.Results_are_sorted_by_name_and_paged` (Automated Real/SQLite) |
| `TC-DISC-04` | Empty & Error states on `/` | Controller / Service failure | Search unmatched filter or simulate discovery exception | Shows `_UiState` Empty ("No doctors match your search") or Error ("We could not load the doctors") with retry/clear link | `HomeController` + `_UiState` (Manual / Code verified) |
| `TC-DISC-05` | Doctor Profile displays details, working hours & next 7 days slots | SQLite & Smoke (`FakeStore`) | Request `GET /DoctorProfiles/Profile/1` | Returns 200; renders `.doc-arch` badge with initials, fee, location, hospital, weekly hours, and future open slots in Cairo time linking to `/Book/1?startUtc=...` | `DoctorProfilesAndMyCareTests.Doctor_profile_loads_details_and_filters_out_past_and_taken_slots`, `SmokeTests` (Automated Real/SQLite + Fake) |
| `TC-DISC-06` | Missing or unapproved doctor profile returns 404 | SQLite & Smoke (`FakeStore`) | Request `GET /DoctorProfiles/Profile/999999` or `/0` or Pending doctor | Returns HTTP 404 with friendly `_UiState` ("Doctor not found"); service throw returns 500 friendly error | `DoctorProfilesAndMyCareTests`, `SmokeTests` (Automated Real/SQLite + Fake) |

## 2. Booking & Appointments

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-BOOK-01` | Patient opens booking calendar & slots JSON | `FakeAvailabilityService` (`UseFakeAvailability = true`) | Authenticated Patient calls `GET /Book/1` and `GET /api/doctors/1/slots?start=...&end=...` | Both return 200; JSON events use Cairo local `start`/`end` and UTC `extendedProps.startUtc` | `SmokeTests.Patient_pages_and_slots_api_return_200` (Automated Fake) |
| `TC-BOOK-02` | Slots API rejects invalid date range | `SlotsApiController` | Call `GET /api/doctors/1/slots` with bad `start`/`end` | Returns HTTP 400 with `{ errorCode: "Invalid" }` | `SlotsApiController` (Code verified) |
| `TC-BOOK-03` | Patient appointments page loads | `FakeAppointmentService` (`UseFakeAppointment = true`) | Authenticated Patient calls `GET /Appointments` | Returns 200 with upcoming/history/cancelled tabs | `SmokeTests.Patient_pages_and_slots_api_return_200` (Automated Fake) |
| `TC-BOOK-04` | Non-patient roles blocked from booking & slots API | `TestAuthHandler` | Doctor or Admin requests `GET /Book/1`, `/Appointments`, `/api/doctors/1/slots` | Redirects (302) to `/Home/AccessDenied` | `AuthorizationTests.Non_patient_roles_are_denied_access_to_patient_routes` (Automated Fake) |
| `TC-BOOK-05` | Anonymous POST to `/Book/Create` or `/Appointments/Cancel/1` blocked | `TestAuthHandler` | Anonymous POST without auth or anti-forgery token | Rejected (302 to Login, 400, or 401) | `AuthorizationTests.Anonymous_post_to_state_changing_endpoints_is_blocked` (Automated Fake) |

## 3. My Care Portal (Patient Read-Only Portal)

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-CARE-01` | My Care loads KPI tiles and splits upcoming vs past visits | `FakeStore` / Stubs | Signed-in Patient calls `GET /MyCare` | Returns 200; computes Upcoming, Past, Pending, Completed counts; timestamps shown in Cairo time | `DoctorProfilesAndMyCareTests`, `SmokeTests` (Automated Fake) |
| `TC-CARE-02` | My Care filters by `scope` (`upcoming`/`past`) and `status` | Stubs / `FakeStore` | Call `GET /MyCare?scope=past&status=Completed` | Displays filtered Past table, hides Upcoming table, preserves total KPI summary counts | `DoctorProfilesAndMyCareTests.MyCare_filters_by_scope_and_status_while_preserving_summary_counts`, `SmokeTests` (Automated Fake) |
| `TC-CARE-03` | My Care renders Medical Records (read-only) & Documents | **Fake Only** (`UseFakeMedicalRecord = true`) | Seed record + document in `FakeStore`; call `GET /MyCare` | Shows diagnosis, symptoms, treatment notes, `Read-only` badge, and `.docrow` document list; Download button remains disabled pending service ownership check | `DoctorProfilesAndMyCareTests`, `SmokeTests` (Automated **Fake Only**) |
| `TC-CARE-04` | My Care isolates Medical Record & Prescription failures | Controller unit test with throwing stubs | Throw from `IMedicalRecordService` and `IPrescriptionService` while appointments succeed | Appointments and KPIs still render; Records and Prescriptions cards render isolated `_UiState` Error panels | `DoctorProfilesAndMyCareTests.MyCare_isolates_medical_record_and_prescription_failures` (Automated Stub) |
| `TC-CARE-05` | My Care denies anonymous, Doctor, and Admin access | `TestAuthHandler` | Request `GET /MyCare` as Anonymous, Doctor, or Admin | Anonymous -> 302 `/Account/Login`; Doctor/Admin -> 302 `/Home/AccessDenied` | `AuthorizationTests` (Automated Fake) |

## 4. Patient Prescriptions & HTML Print

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-RX-01` | Prescription history ordered newest-first | **Fake Only** (`UseFakePrescription = true`) | Patient calls `GET /Prescriptions` | Returns 200; lists prescriptions ordered descending by `IssuedAtUtc` in Cairo time | `PrescriptionsControllerTests.Index_orders_prescription_history_newest_first`, `SmokeTests` (Automated **Fake Only**) |
| `TC-RX-02` | Printable prescription view renders HTML sheet without PDF export | **Fake Only** (`UseFakePrescription = true`) | Patient calls `GET /Prescriptions/Print/{id}` (and `/Prescriptions/{id}`) | Returns 200; renders `.rx-sheet` with `data-ui-print` (`window.print()`) and `.noprint` chrome; does NOT contain "Download PDF" | `SmokeTests.MyCare_and_Prescription_print_render_records_documents_and_html_print_without_pdf` (Automated **Fake Only**) |
| `TC-RX-03` | Prescription Print maps service `NotFound` (404), `NotAllowed` (403), and exceptions (500) | Stub `IPrescriptionService` | Call `Print` with `id <= 0`, `NotFound`, `NotAllowed`, or thrown exception | Returns 404, 403, or 500 with friendly `_UiState` error card | `PrescriptionsControllerTests` (Automated Stub) |
| `TC-RX-04` | Prescriptions routes reject non-Patient roles | `TestAuthHandler` | Anonymous, Doctor, Admin request `/Prescriptions`, `/Prescriptions/1`, `/Prescriptions/Print/1` | Anonymous -> `/Account/Login`; Doctor/Admin -> `/Home/AccessDenied` | `AuthorizationTests` (Automated Fake) |

## 5. Authentication, Patient Profile & Notifications

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-AUTH-01` | Identity password & sign-in rules (Pending/Rejected/Suspended doctor, inactive patient, lockout) | SQLite (`IdentityAccountService`) | Test sign-in for each status and 5 failed attempts | Only Approved doctors and Active patients sign in; lockout triggers after 5 failures | `IdentityAccountServiceTests`, `IdentitySignInRulesTests` (Automated Real/SQLite) |
| `TC-AUTH-02` | Patient profile validation & E.164 phone normalization | Unit (`ProfileValidation`, `PhoneNumberNormalizer`) & SQLite (`EfPatientService`) | Submit valid/invalid gender, blood type, DOB, phone, allergies, history | Valid values normalized/saved; invalid values rejected with `ErrorCodes.Invalid` | `ProfileValidationTests`, `PhoneNumberNormalizerTests`, `EfPatientServiceTests` (Automated Real/SQLite) |
| `TC-AUTH-03` | Notifications inbox, preferences, reminder toggle & SignalR hub auth | SQLite (`EfNotificationService`) + Integration (`MalakAuthorizationTests`) | Test unread count, mark read, reminder off suppression, hub negotiate anonymous vs signed-in | Anonymous hub/unread rejected; signed-in succeeds; disabled reminders suppress `AppointmentReminder` | `EfNotificationServiceTests`, `NotificationFactoryTests`, `ReminderWorkerTests`, `MalakAuthorizationTests` (Automated Real/SQLite + Fake) |
| `TC-AUTH-04` | Anti-forgery enforced on state-changing Patient/Notification/Admin POSTs | `TestAuthHandler` | Signed-in POST without `__RequestVerificationToken` | Returns HTTP 400 Bad Request | `MalakAuthorizationTests.Signed_in_post_without_an_anti_forgery_token_is_rejected` (Automated Fake) |

## 6. Admin Operations, Reports & Schema Freeze

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-ADM-01` | Admin pages & JSON report endpoints return 200 for Admin only | Integration (`SmokeTests`, `AuthorizationTests`) | Admin calls `/Admin/Overview`, `/Admin/Doctors`, `/Admin/Patients`, `/Admin/Appointments`, `/Admin/Settings`, `/api/admin/reports/*`; Patient/Doctor call same | Admin gets 200; Patient/Doctor get 302 `/Home/AccessDenied` | `SmokeTests`, `AuthorizationTests` (Automated Fake) |
| `TC-ADM-02` | Admin queries, doctor transitions, and report math on SQLite / SQL Server | SQLite (`AdminQueryTests`, `ReportTests`, `ExportTests`) | Run real `AdminService`, `ReportService`, `SpecializationService`, `AdminDoctorService`, `AdminAppointmentService` | Accurate KPIs, monthly/revenue/demographics totals, PDF/XLSX export bytes, Cairo-time cancel notifications | `AdminQueryTests`, `AdminDoctorServiceTests`, `AdminPeopleServiceTests`, `ReportTests`, `ExportTests` (Automated Real/SQLite) |
| `TC-ADM-03` | EF Core schema freeze & max string length enforcement | Design-time SQL Server model (`MigrationFreezeTests`) | Compare `ApplicationDbContext` model against latest migration snapshot and inspect all `string` columns | Zero pending model differences; zero unbounded `nvarchar(max)` columns on app tables | `MigrationFreezeTests` (Automated Design-Time) |

## 7. UI Kit, Dev Guards, Responsive & Dark Mode

| ID | Scenario | Preconditions / Mode | Steps | Expected Result | Automated Test / Status |
|---|---|---|---|---|---|
| `TC-UI-01` | `/dev/ui-kit` and `/Dev/Role` accessible in Development, 404 in Production | `MediCareWebFactory` | Request `/dev/ui-kit` and `/Dev/Role?role=Patient` under `Development` vs `Production` | Development `/dev/ui-kit` -> 200; Production both -> 404 | `SmokeTests` (Automated) |
| `TC-UI-02` | Responsive layout at `375px`, `768px`, and `1280px` | Browser DevTools (Light & Dark) | Inspect `/`, `/DoctorProfiles/Profile/1`, `/MyCare`, `/Prescriptions`, `/Prescriptions/Print/1` | Zero horizontal page scroll; `.tw` scrolls horizontally inside container; buttons >= 44px touch height | Manual Browser Check (CSS rules verified) |
| `TC-UI-03` | Theme toggle (`data-theme="light|dark"`) & token contrast | Browser + `SmokeTests` | Toggle theme in top bar and reload page | Theme persists in `localStorage` (`mc.theme`); all cards, pills, and text maintain contrast without hard-coded colors | `SmokeTests` (`data-ui-theme-toggle`) + Manual Browser Check |
| `TC-UI-04` | Error pages (`/Error`, `/Error/404`, `/Error/403`) | Integration (`SmokeTests`) | Request error routes | Returns 500, 404, 403 with friendly message and trace id (no stack trace leaked) | `SmokeTests.Error_pages_return_expected_status_and_message` (Automated) |
