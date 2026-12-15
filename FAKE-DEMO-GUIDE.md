# MediCare temporary Fake account pages

These pages are for local Development testing only. They use the existing in-memory `FakeStore` and do not create Identity users or write account data to SQL Server.

## Start the app

1. Open `MediCare.sln` in Visual Studio.
2. Set `MediCare.Web` as the Startup Project.
3. Choose the `MediCare.Web` launch profile and run with F5.
4. Open `https://localhost:7100`.

Keep the `Features:UseFake...` flags set to `true` in `src/MediCare.Web/appsettings.json`.

## Demo sign-in credentials

| Role | Email | Password |
|---|---|---|
| Patient | `ahmed@example.com` | `Patient123!` |
| Doctor | `salma@example.com` | `Doctor123!` |
| Admin | `admin@medicare.test` | `Admin123!` |
| Pending doctor | `karim@example.com` | `Karim123!` |

You can also use **Sign up** to register a new patient or doctor. The seeded pending doctor lets you test the approval flow immediately.

## Test a new doctor registration

1. Open **Sign up** and choose **Doctor**.
2. Enter the doctor's name, email, phone, password, specialization, city, consultation fee, and license number.
3. Submit the form. The new doctor is saved with `Pending` status and cannot sign in yet.
4. Sign in as Admin using the demo credentials above.
5. In **Admin Dashboard**, find the new doctor under **Pending doctor registrations** and select **Approve**.
6. Log out, then sign in using the new doctor's email and password.
7. The Doctor Dashboard displays the registration information. The doctor will also appear in Find a doctor, and **View profile** opens the public doctor profile.

## Test patient registration

1. Open **Sign up** and choose **Patient**.
2. Enter the patient details and submit.
3. Patient accounts are signed in automatically and redirected to the Patient Dashboard.

## Data behavior

All new demo accounts, approvals, and edits exist only in the singleton in-memory Fake store. They reset when the web app process restarts. Passwords are salted/hashed in the temporary Fake store, but this is not production authentication. The pages are enabled only when ASP.NET Core runs in the `Development` environment.
