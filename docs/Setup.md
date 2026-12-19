# Setup guide

Owner: Ashraf. How to run MediCare on your own machine, from the quickest demo to the full real database.

## 1. Requirements

- .NET 8 SDK (`dotnet --version` shows 8.0.x).
- For the real database: SQL Server LocalDB (Windows, comes with Visual Studio) **or** Docker (any OS).
- Optional: Visual Studio 2022 or VS Code with the C# Dev Kit.

```bash
git clone https://github.com/DEPI-grad-project/medcare.git
cd medcare
dotnet restore
dotnet tool restore          # dotnet-ef for migrations
```

## 2. Quick demo (no database)

`appsettings.json` keeps the Fakes on, so the app runs entirely in memory:

```bash
dotnet run --project src/MediCare.Web
```

Open <https://localhost:7100>. In this mode sign in with the role switcher (`/Dev/Role?role=Patient`, `Doctor` or
`Admin`) or the Fake demo accounts on the sign-in page. Data resets on every restart.

## 3. Full app on SQL Server (Demo 2 setup)

1. **Start a database.**
   - LocalDB (Windows): nothing to do, the default connection string in `appsettings.json` uses `(localdb)\MSSQLLocalDB`.
   - Docker (any OS):
     ```bash
     docker run -d --name mssql -e ACCEPT_EULA=Y -e 'MSSQL_SA_PASSWORD=Dev_Passw0rd!' -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
     dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=MediCare;User Id=sa;Password=Dev_Passw0rd!;TrustServerCertificate=True" --project src/MediCare.Web
     ```
     `Dev_Passw0rd!` is a throwaway password for your local container. Never commit a connection string with a password.
2. **Turn the real services on.** Copy the template (the copy is git-ignored):
   ```bash
   cp src/MediCare.Web/appsettings.Development.template.json src/MediCare.Web/appsettings.Development.json
   ```
   It sets `Database:MigrateOnStart` and `Database:SeedDemoData` to `true` and switches the finished features to their
   real services. To also use the real booking (needs the database), set `UseFakeDoctorDiscovery`,
   `UseFakeAvailability` and `UseFakeAppointment` to `false` together.
3. **Run.** `dotnet run --project src/MediCare.Web`. On first start the app applies the migration and seeds the demo
   data (only into an empty database).
4. **Sign in** with a seeded account. Every demo account uses the password `Demo@12345`:

   | Role | Email |
   |---|---|
   | Admin | `admin@medicare.local` |
   | Doctor (approved) | `salma.hassan@medicare.local` |
   | Doctor (pending approval) | `karim.zaki@medicare.local` |
   | Patient | `ahmed@example.com` |

To start again from a clean database: `dotnet ef database drop --project src/MediCare.Data --startup-project src/MediCare.Web --force`,
then run the app. Seeding only fills an empty database, so an existing database keeps its old demo rows until it is dropped.
More in [Database/README.md](Database/README.md).

## 4. Optional integrations

SMS and email use log-only senders unless real credentials are set in User Secrets (never in tracked JSON):

```bash
dotnet user-secrets set "Notifications:SendGrid:ApiKey" "<SENDGRID_API_KEY>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:SendGrid:FromEmail" "<VERIFIED_SENDER>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:AccountSid" "<SID>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:AuthToken" "<TOKEN>" --project src/MediCare.Web
dotnet user-secrets set "Notifications:Twilio:FromNumber" "+<NUMBER>" --project src/MediCare.Web
```

## 5. Tests

```bash
dotnet test                                    # everything, SQL tests on in-memory SQLite
MEDICARE_TEST_SQLSERVER='Server=localhost,1433;User Id=sa;Password=Dev_Passw0rd!;TrustServerCertificate=True' dotnet test
                                               # also runs the admin query tests on real SQL Server
```

GitHub Actions (`.github/workflows/ci.yml`) builds and tests every push and pull request to `develop` and `main`.

## 6. Troubleshooting

| Problem | Fix |
|---|---|
| `NotReady` exception at start-up | A `UseFakeXxx` flag is `false` for a feature with no real implementation in that build. All current features have real implementations; use `true` only to select the in-memory Fake for a demo. |
| Cannot connect to `(localdb)` on macOS / Linux | LocalDB is Windows only; use the Docker option. |
| `The Cairo time zone was not found` | Install time zone data (`apt install tzdata` on Linux). |
| Sign-in says the doctor is pending | Approve the doctor at `/Admin/Doctors` first (or turn off Admin Settings → **Approve new doctors manually** so new doctor signups are approved and signed in automatically). |
| Old demo data or an old page layout after an update | Drop the LocalDB database with the command above and run the app to reseed; then refresh the site (static assets are versioned). The site stores only `mc.theme` in localStorage and `mc.tab` in sessionStorage. |
| HTTPS certificate warning | `dotnet dev-certs https --trust`. |

## Uploaded images (doctor photos, home page banners)

Files are stored under `src/MediCare.Web/App_Data/uploads/{doctors,home}` and served at `/uploads/...`.
The folder is git-ignored. In production set `Storage:UploadsRoot` (env var `Storage__UploadsRoot`) to a folder that
survives deployments, for example `/home/uploads` on Azure App Service, otherwise a redeploy can remove the images.
