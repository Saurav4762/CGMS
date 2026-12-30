# CGMS — Compliance and Grievance Management System

CGMS helps college staff track compliance obligations and resolve student grievances. Students can file and follow a complaint using a roster ID and an emailed verification code. Staff use department-scoped accounts to handle cases and review evidence.

## Workflows

| Who | What they do |
| --- | --- |
| System administrator | Create departments, invite staff, assign roles, manage the student roster, configure category routing and deadlines, and review reports and audit history. |
| Student | Verify a college-issued roster ID with a six-digit email code, submit a complaint, track its status and read the published outcome. |
| Grievance intake officer | Acknowledge a complaint, confirm or change its category and department, and assign a case officer. |
| Case officer | Record investigation notes, propose an outcome and respond to requests for changes. |
| Grievance reviewer | Request changes or approve an outcome, share it with the student and close the case. |
| Compliance manager | Register obligations, assign tasks with due dates, review evidence and approve work or request changes. |
| Compliance owner | Update progress in My Tasks and submit supporting evidence. |

## Local development on Windows

For mobile, see the [CGMS Android setup and test guide](mobile/README.md).

Install the .NET 10 SDK, Node.js 24 with npm, PostgreSQL and Mailpit. Start PostgreSQL. For one-click startup, put `mailpit.exe` in `%LOCALAPPDATA%\CGMS\Mailpit` or make it available on `PATH`. Rider is optional.

### 1. Prepare the project

Open PowerShell in the repository root, where you can see both `backend` and `frontend`.

```powershell
npm.cmd --prefix frontend ci
Set-Location backend
dotnet tool restore
```

Run the remaining backend commands from `backend`.

### 2. Check the database migration history

The full EF Core history and model snapshot are included in
`src/CGMS.Infrastructure/Persistence/Migrations`. Apply the existing migrations
to a new database so role and workflow settings are seeded in order.

### 3. Configure PostgreSQL and create the Super Admin

Create an empty local database named `cgms_dev` owned by your PostgreSQL login, or use a login with permission to create it. Save your connection string in the API's local user secrets. At the prompt, enter the complete connection string with your own credentials.

```text
Host=localhost;Port=5432;Database=cgms_dev;Username=<your-login>;Password=<your-password>
```

```powershell
$connection = Read-Host 'CGMS PostgreSQL connection string' -AsSecureString
dotnet user-secrets set "ConnectionStrings:Cgms" ([System.Net.NetworkCredential]::new("", $connection).Password) --project src/CGMS.API
dotnet build CGMS.slnx
dotnet ef migrations list --project src/CGMS.Infrastructure --startup-project src/CGMS.API -- --environment Development
```

Apply the migrations, then run the setup command once and choose a private password at the hidden prompt. The Super Admin can invite the college administrator after signing in.

```powershell
dotnet ef database update --project src/CGMS.Infrastructure --startup-project src/CGMS.API -- --environment Development
dotnet run --project src/CGMS.API --launch-profile http -- create-super-admin superadmin@gm.test "CGMS Super Admin"
```

Development startup also applies pending migrations. A new database starts with roles and a default deadline policy. Create the departments, accounts, categories and roster entries for your own test run.

### 4. Start the application

Open [CGMS.slnx](backend/CGMS.slnx) in JetBrains Rider, select **CGMS Full Stack** and click **Run**. The profile starts the API, React development server and Mailpit. You can also run the same profile from PowerShell in `backend`.

```powershell
dotnet run --project src/CGMS.API --launch-profile "CGMS Full Stack"
```

| Service | Local address |
| --- | --- |
| Staff sign-in | [localhost:5174](http://localhost:5174/) |
| Student grievances | [Student portal](http://localhost:5174/#student-grievances) |
| Test email | [Mailpit inbox](http://127.0.0.1:8025/) |
| API | [Development OpenAPI document](http://localhost:5038/openapi/v1.json) |

Mailpit captures local staff invitations and student verification codes over SMTP on port `1025`. Deadline notifications require the separate `DeadlineEmail` settings in the [backend guide](backend/README.md#workflow-deadlines-and-email-delivery).

Staff and student sessions expire after five minutes of inactivity. Student sessions also expire after one hour. Signing out or verifying a new code invalidates the prior student session. Restarting
the local API returns staff to sign-in and students to email verification. A
new staff sign-in opens the account's default workspace.

### Run the sample college demo

For the viva, open [CGMS.slnx](backend/CGMS.slnx) in JetBrains Rider, choose **CGMS Viva Demo** from the Run dropdown, and click **Run**. The profile starts the demo API, React and Mailpit using local PostgreSQL and the existing frontend dependencies. If another copy of the demo API is running, stop it before using this configuration.

You can also run the Windows launcher from the repository root:

```powershell
pwsh -NoProfile -File scripts/Start-CgmsDemo.ps1
```

Open [CGMS Demo](http://localhost:5176/) and choose a role under **Demo accounts**. The demo uses its own local database, `cgms_college_demo`, and includes sample grievance cases, compliance tasks, student and staff records, department settings, reports and audit history. Changes made during a demo persist in this database.

Open [Demo staff credentials](http://localhost:5176/#demo-staff) to copy the
email or password for the intake officer, case officer, grievance reviewer, or
compliance owner. Each has a grant for every department in the demo. Demo
passwords change when the API restarts.

For the student flow, open **Demo student**, enter `GM-DEMO-0007`, and retrieve the code for `student.demo@gm.test` from [Mailpit](http://127.0.0.1:8025/). The sample roster already includes this student. The demo account buttons are available on the dedicated local demo only.

### Invite the college administrator

1. Sign in as the Super Admin and send an invitation to an unused address, such as `college-admin@gm.test`.
2. Open the invitation in Mailpit and follow the link in a signed-out browser profile. Enter your name and set your password.
3. Sign in as the invited administrator. CGMS grants System Administrator access automatically. From this dashboard, invite staff and assign their department roles.

The invitation expires after 24 hours, works once, and replaces any outstanding administrator invitation. Accepting it transfers the System Administrator role from any existing administrators to the invited account. Their account records and workflow history are preserved.

## Add another organization

Sign in as the Super Admin at the root CGMS URL and open **Organizations**.
Enter a name and a URL slug such as `example-college`, then choose **Create
organization**. The API creates a separate PostgreSQL database and applies
the CGMS migrations. Select the organization when inviting its System
Administrator and open that invitation in Mailpit.

The new administrator signs in at `/org/example-college/` and sets up their
own departments, staff roles, categories and roster. Create Student Affairs
before adding roster entries. Share the organization URL with its staff
and students. Gomendra keeps its existing database and root URL.

The database configured by `ConnectionStrings:Cgms` holds the Super Admin
and organization registry. New database names are generated by CGMS on the
same PostgreSQL server under the configured PostgreSQL role. This role
needs database creation and migration privileges for provisioning. Back up
the registry along with the organization databases. If provisioning fails,
retry using the same name and slug.

In production, serve the React index at `/org/<slug>/` and proxy all
`/api/` paths to the API. Email transport settings are shared. Deadlines,
contacts, invitations and records are stored per organization. The
configured university sign-in provider applies to the original workspace.
Run this command from `backend` with the deployment configuration to apply
migrations to the root and all registered databases:

```powershell
dotnet run --project src/CGMS.API --no-launch-profile -- migrate-organizations
```

## Try the first case

1. Sign in as the first administrator. Create **Student Affairs** and **Library** under Departments.
2. Under Grievance categories, create **Library services** and set its default department to Library.
3. Invite three staff members with separate test addresses. Open each invitation in Mailpit and accept it in a signed-out browser profile. In User management, grant the intake officer, case officer and reviewer their respective roles for Library. Add Student Affairs scope if they also need to handle cases there.
4. Under Student roster, add a student with their college-issued ID and faculty. For bulk registration, fill in **Student ID**, **Name**, **Email** and **Faculty** in the Excel template, or use the [sample workbook](docs/CGMS-Sample-Student-Roster.xlsx). Format IDs as text to retain leading zeros. CGMS uses Student Affairs for new students when the selected grievance category has no routing department.
5. Open the student portal, enter the ID and retrieve the new code from Mailpit. Choose Library services and submit a complaint. Record the case reference.
6. As intake, verify the case reached Library, acknowledge it, confirm the category and assign the officer. As the officer, add an internal note and propose an outcome. As the reviewer, approve, share and close it.
7. Reopen the case as the student to verify the public outcome. As administrator, open **Reporting**, filter to Library, click **Closed**, then select **View history**.

## Try compliance tracking

Grant two staff members the Compliance Manager and Compliance Owner roles for Library. As manager, create an obligation and assign a task due in two days. As owner, open **My Tasks**, update progress and submit a small text file. As manager, review the evidence and approve it. Verify **Completed** in My Tasks and filter the audit log by **Compliance** and **Completed**.

Assignment requires an active Compliance Owner with access to the obligation's
department. Use **Reassign** in the register to transfer an open task and keep its
due date, progress and evidence. Grievance reviewers can only decide proposals
written by another officer. Under **User management**, use **View roles** to remove
a role assignment or the row menu to deactivate or reactivate staff. These access
changes appear under **Administration** in the audit log.

## Automated checks

GitHub Actions runs backend tests against a disposable PostgreSQL service and
runs frontend lint and build. To run the backend tests locally, set
`CGMS_TEST_POSTGRES` to a local connection string targeting the `postgres`
database with a role that can create databases. Use environment variables or
local secrets for credentials. The suite creates and drops a uniquely named
test database.

```powershell
dotnet test backend/CGMS.slnx
npm.cmd --prefix frontend run lint
npm.cmd --prefix frontend run build
```

## Deploy behind a reverse proxy

CGMS supports one trusted proxy hop. Set `ReverseProxy__KnownProxies__0` to the proxy's IP address as seen by the API. Additional entries can identify other proxy instances at the same hop. Leave this setting unset when clients connect directly. Use the CGMS allowlist for forwarding configuration.

Terminate HTTPS at the proxy and restrict direct access to Kestrel to the proxy. Set `AllowedHosts` to the deployed hostname. At the proxy, replace any incoming `X-Forwarded-For` and `X-Forwarded-Proto` values with the actual client address and the original request scheme. For a public-facing Nginx instance, the relevant directives inside the proxied location include:

```nginx
proxy_set_header Host $host;
proxy_set_header X-Forwarded-For $remote_addr;
proxy_set_header X-Forwarded-Proto $scheme;
```

After deployment, check that the public HTTPS sign-in works without a redirect loop and that requests from different clients are rate-limited by client address. See [ASP.NET Core reverse-proxy configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).

### PostgreSQL credential verification

Supply `ConnectionStrings__Cgms` through the deployment's secret store. If a prior credential was exposed, verify rotation on every affected PostgreSQL instance. Confirm that a new connection using the configured replacement succeeds and that a new connection using the retired credential is rejected. Record the environment and verification date without recording either credential.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| npm cannot find package.json | Run npm in `frontend`, or use `npm.cmd --prefix frontend` from the repository root. |
| PendingModelChangesWarning or missing administrator role | Check the migration folder and snapshot against your checkout. Run `dotnet ef migrations has-pending-model-changes --project src/CGMS.Infrastructure --startup-project src/CGMS.API -- --environment Development` from `backend`. |
| Staff invitation email is not configured | Select the full-stack profile. For API-only startup, configure `StaffInvitations` in [backend/README.md](backend/README.md). |
| A routed case is missing from the queue | Check the destination department and the staff member's role grants. Sign in again after changing grants. |
| Vite or the API cannot start | Check for an existing Vite process in this checkout and listeners on ports 5038, 5174, 8025 and 1025. |

## Project structure

| Directory | Responsibility |
| --- | --- |
| [CGMS.API](backend/src/CGMS.API) | Controllers, cookie authentication, authorization and development startup |
| [CGMS.Application](backend/src/CGMS.Application) | Feature services, workflow rules and shared interfaces |
| [CGMS.Domain](backend/src/CGMS.Domain) | Entities and workflow states |
| [CGMS.Infrastructure](backend/src/CGMS.Infrastructure) | EF Core mappings, PostgreSQL persistence, repositories and email delivery |
| [React frontend](frontend/src) | TypeScript pages, feature components and API clients |

From the repository root, run `dotnet build backend/CGMS.slnx`, `npm.cmd --prefix frontend run build` and `npm.cmd --prefix frontend run lint` to check a change.
