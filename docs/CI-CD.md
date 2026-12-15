# MediCare CI/CD & Repository Workflow Guide (Day 10)

Owner (CI): Natalie  
Owner (CD): Mohamed

---

## 1. Continuous Integration (`.github/workflows/ci.yml`)

Every `push` and `pull_request` targeting `develop` or `main` runs the CI workflow on `ubuntu-latest`:

```yaml
name: ci
on:
  push:
    branches: [develop, main]
  pull_request:
    branches: [develop, main]
```

### Pipeline Stages
1. **Checkout (`actions/checkout@v4`)** with minimal read-only token (`permissions: contents: read`).
2. **Setup .NET (`actions/setup-dotnet@v4`)** pinned to `dotnet-version: "8.0.x"`.
3. **Restore:** `dotnet restore`
4. **Build:** `dotnet build --no-restore -c Release`
5. **Test:** `dotnet test --no-build -c Release` (runs all unit, integration `SmokeTests`, `AuthorizationTests`, `MalakAuthorizationTests`, and `MigrationFreezeTests` on in-memory SQLite / `FakeStore`).

### CI Rules
- **Concurrency:** `cancel-in-progress: true` per branch/PR ref so outdated runs cancel immediately.
- **Zero Secrets:** `ci.yml` never reads or requires repository secrets.
- **Keep `develop` Green:** If any PR breaks CI on `develop`, revert it immediately and fix on a feature branch.

---

## 2. Continuous Deployment (`.github/workflows/deploy.yml`)

Owner: Mohamed. Triggered automatically on `push` to `main`:

1. Checks out `main` and sets up `.NET 8.0.x`.
2. Publishes the web app: `dotnet publish src/MediCare.Web/MediCare.Web.csproj -c Release -o out`.
3. Deploys the `out` package to Azure App Service via `azure/webapps-deploy@v3` using:
   - `vars.AZURE_APP_NAME` (GitHub repository variable)
   - `secrets.AZURE_PUBLISH_PROFILE` (GitHub repository secret)
4. Runs a post-deploy **Health Check** loop (up to 5 attempts, 15s apart) against `https://${{ vars.AZURE_APP_NAME }}.azurewebsites.net/health`.

---

## 3. Secrets & Configuration Hygiene

- **Never** commit API keys, connection strings with passwords, or `appsettings.Development.json` (git-ignored).
- **Local Development Secrets:** Use `dotnet user-secrets` (`ConnectionStrings:Default`, `Notifications:SendGrid:*`, `Notifications:Twilio:*`).
- **Production Secrets:** Stored in GitHub Secrets (`AZURE_PUBLISH_PROFILE`) and Azure App Service Configuration / Azure Key Vault.
- **Development-Only Routes:** `/dev/ui-kit` and `/Dev/Role` return `404 Not Found` in `Production` (verified by `SmokeTests`).

---

## 4. Pull Request & Branching Standards

- **PR Template:** `.github/PULL_REQUEST_TEMPLATE.md` requires a summary, change type, build/test verification, and security/scope checklist.
- **Branch Naming:** `feature/<short-name>`, `bugfix/<short-name>`, `hotfix/<short-name>`.
- **Commit Format:** Conventional commits, e.g. `feat(<area>): <what>`, `fix(<area>): <what>`, `docs(<area>): <what>`.
- **Contract Changes:** Modifying an existing interface signature or DTO requires a dedicated `contract-change` PR and team sign-off.
- **Schema Freeze Gate:** `MigrationFreezeTests` runs in CI and fails the build if an EF entity/configuration is changed without an accompanying migration from the migration owner (Ashraf).
