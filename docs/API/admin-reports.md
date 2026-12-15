# Admin reports API

Read-only JSON for the admin Overview charts. Admin role only. Owner: Ashraf.

| Method | Path | Returns |
|---|---|---|
| GET | `/api/admin/reports/summary` | `DashboardSummaryDto`: appointments, active doctors, patients, paid revenue, pending doctors |
| GET | `/api/admin/reports/monthly?year=2026` | 12 × `MonthlyPoint`: appointments that start in the month, paid revenue for them |
| GET | `/api/admin/reports/top-doctors?take=5` | `NamedCount[]`, all time, `take` 1-20 |
| GET | `/api/admin/reports/top-specializations?take=5` | `NamedCount[]`, all time, by the doctor's primary specialization |
| GET | `/api/admin/reports/demographics` | `DemographicsDto`: patients by gender and age band (Under 18, 18-29, 30-44, 45-59, 60+) |
| GET | `/api/admin/reports/revenue?year=2026` | `RevenueReportDto`: paid, pending, paid by specialization |

`year` defaults to the current year and must be 2000-2100 (400 otherwise).

Downloads (MVC, not JSON): `GET /Admin/Reports/export?format=pdf|xlsx&year=2026`.

## Fake or real

`Features:UseFakeReport`, `UseFakeAdmin`, `UseFakeSpecialization` and `UseFakeClinicSettings` choose the implementation
(true = Fake, the default). The real ones read SQL Server. Both share `MediCare.Services/Admin/ReportMath.cs`, and a
test checks that the real services over the seeded demo data return the same numbers as the Fakes.

Revenue rule: a payment counts as revenue when its status is Paid. The demo seed marks Completed visits Paid and
Pending/Confirmed visits Pending (`DemoData.PaymentFor`).
