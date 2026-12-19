# MediCare temporary Fake account pages

These pages are for local Development testing only. They use the existing in-memory `FakeStore` and do not create Identity users or write account data to SQL Server.

## Start the app

1. Open `MediCare.sln` in Visual Studio.
2. Set `MediCare.Web` as the Startup Project.
3. Choose the `MediCare.Web` launch profile and run with F5.
4. Open `https://localhost:7100`.

The tracked `appsettings.json` uses the real EF services (`Features:UseFake... = false`). For the in-memory demo, set every `Features:UseFake...` flag (including `UseFakePayment`) to `true` in your local, untracked `src/MediCare.Web/appsettings.Development.json` or via User Secrets; do not commit local secrets.

## Demo sign-in credentials

| Role | Email | Password |
|---|---|---|
| Patient | `ahmed@example.com` | `Patient123!` |
| Doctor | `salma@example.com` | `Doctor123!` |
| Admin | `admin@medicare.test` | `Admin123!` |
| Pending doctor | `karim@example.com` | `Karim123!` |

You can also use **Sign up** to register a new patient or doctor. The seeded pending doctor lets you test the approval flow immediately. Admin pages start at `/Admin/Overview` (not the removed `/Dashboard/Admin`).

## Test a new doctor registration

1. Open **Sign up** and choose **Doctor**.
2. Enter the doctor's name, email, phone, password, specialization, city, consultation fee, and license number. The Sign Up notice shows whether approval is manual or automatic under Admin Settings.
3. With the default **Approve new doctors manually** setting on, submit the form: the new doctor is saved with `Pending` status, cannot sign in yet, and the page confirms that approval is required. (Its schedule uses the clinic's `DefaultSlotMinutes`.)
4. Sign in as Admin using the demo credentials above. The header navigates to `/Admin/Overview`; open **Doctors** (`/Admin/Doctors`).
5. Find the new doctor under the **Pending** filter (or search), select the row, review the admin-only Email / Phone / License / Bio details, and select **Approve**. The public doctor profile does not show those contact/license fields.
6. Log out, then sign in using the new doctor's email and password. (If **Approve new doctors manually** is turned off in Admin → Settings, step 3 approves and signs in the doctor immediately and redirects to `/Dashboard/Doctor`; no Pending step is shown.)
7. The Doctor Dashboard displays the registration information. The doctor will also appear in Find a doctor, and **View profile** opens the public doctor profile.

## Test patient registration

1. Open **Sign up** and choose **Patient**.
2. Enter the patient details and submit.
3. Patient accounts are signed in automatically and redirected to the home page (`/`); use **My Profile** for details and notification preferences and the header bell for notifications.

## Test admin settings

- **Settings** (`/Admin/Settings`) → **Clinic name** changes the browser title and header brand (`ClinicName`), **Default slot (minutes)** is copied to new doctor profiles/schedules, and **Reminder hours** controls reminder lead time.
- Turning **Allow dark mode** off forces the light theme, sets `color-scheme` to light, and hides the top-bar theme toggle.
- Turning **SMS notifications** or **Email notifications** off stops outbound SMS/email globally; the in-app inbox and live toast still work.
- **Home page images** accepts JPG/PNG/WEBP up to 5 MB and keeps the existing stored paths unless a new file is uploaded.

## Data behavior

All new demo accounts, approvals, and edits exist only in the singleton in-memory Fake store. They reset when the web app process restarts. Passwords are salted/hashed in the temporary Fake store, but this is not production authentication. The pages are enabled only when ASP.NET Core runs in the `Development` environment.
