# CGMS backend

The HTTP routes live in `src/CGMS.API/Controllers`. Each controller declares
its route prefix, and each action declares its HTTP method and route. For
example, `AdminController` handles `GET /api/admin/audit-log`. `Program.cs`
registers the controllers together with `MapControllers()`. The API binds
requests, handles sign-in cookies, and formats HTTP responses.

- `CGMS.Application/Features` holds the authentication, administration, compliance,
  grievance, reporting, and audit services and their request and response models.
- `CGMS.Application/Common` holds shared results, access scope, and the interfaces
  for persistence and password hashing.
- `CGMS.Infrastructure` implements those interfaces using EF Core, PostgreSQL,
  and ASP.NET Core Identity password hashing. Within `Persistence`, `Data` holds
  `CgmsDbContext`, `Configurations` holds the individual entity mappings, and
  `Repositories` holds the EF Core workflow store. Migrations live in `Persistence/Migrations`.
- `CGMS.Domain/Entities` groups CGMS entities by feature.

## Local PostgreSQL

From the `backend` directory, use the .NET 10 SDK and a running PostgreSQL
server. Set the connection string with ASP.NET Core user secrets. Replace
`<username>` and `<password>` with your local PostgreSQL credentials.

```powershell
dotnet user-secrets set "ConnectionStrings:Cgms" "Host=localhost;Port=5432;Database=cgms_dev;Username=<username>;Password=<password>" --project src/CGMS.API
dotnet run --project src/CGMS.API --launch-profile http
```

In Development, the API applies pending migrations before serving requests.
If the database is missing, the PostgreSQL login must have permission to create
it. For an existing database, the login needs permission to apply its schema
changes. You can also supply the connection string as the
`ConnectionStrings__Cgms` environment variable.

The application skips automatic migrations outside Development. Apply migrations
as part of deployment in those environments.

## Model changes

After changing an entity or its mapping, generate a migration from `backend`.
The Development environment argument lets the tooling read the same user secrets
as the development API.

```powershell
dotnet tool restore
dotnet ef migrations add MigrationName --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Create the Super Admin

Run this once from `backend` with the email and display name of the first
Super Admin. Enter the new account password at the hidden prompt.

```powershell
dotnet run --project src/CGMS.API --launch-profile http -- create-super-admin superadmin@gm.test "CGMS Super Admin"
```

The command applies pending Development migrations and creates the account in
`SuperAdminAccounts`. CGMS uses that table to grant the Super Admin role at sign-in.
The command exits if a Super Admin already exists. If the API is already running
and a rebuild reports locked binaries, stop it and rerun the command.

The Super Admin can send an invitation via
`POST /api/super-admin/administrator-invitation` with an `email` field and the same
CSRF header as other authenticated writes. Acceptance uses the staff invitation
endpoint and transfers the System Administrator role to the new account.

## Super Admin storage migration

The local migration chain must include `AddAdministratorInvitations` followed by
`SeparateSuperAdminAccounts`. The separation migration preserves the old Super
Admin's ID, password hash, and active status. It moves the account out of
`Users` and removes the old `UserRoles` grant. PostgreSQL rolls back the migration
if a college record still requires the old user row.

Use the shared generated migration files and snapshot when available. If your
local chain ends at `AddAdministratorInvitations` and the separation migration has
never been applied, scaffold it from `backend` using:

```powershell
dotnet ef migrations add SeparateSuperAdminAccounts --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

Add `using CGMS.Infrastructure.Persistence.Configurations;` to the new
migration. At the end of `Up`, add
`migrationBuilder.Sql(SuperAdminAccountMigration.MoveToSeparateTable);`.
At the start of `Down`, add
`migrationBuilder.Sql(SuperAdminAccountMigration.RestoreCollegeTable);`.
Then verify the migration list and apply the update.

## Sign in to the API

Use the same cookie jar for all requests. For a browser client, serve the client
and API on the same origin or use a development reverse proxy.

| Request | Behavior |
| --- | --- |
| `GET /api/auth/csrf` | Returns a JSON `token` and sets the antiforgery cookie. |
| `POST /api/auth/sign-in` | Send `email` and `password` as JSON plus the token in the `X-CSRF-TOKEN` header. A successful response sets an HTTP-only session cookie and returns 204. |
| `GET /api/auth/me` | Returns the signed-in account and its role grants, including any department scope. |
| `GET /api/admin/roles` | Lists the seeded roles for a global System Administrator. |
| `GET /api/admin/departments` | Lists the departments available as assignment scopes. |
| `POST /api/admin/departments` | Creates a department from its `name`. Send the CSRF header. |
| `GET /api/admin/users` | Lists users and their role grants. |
| `GET /api/admin/staff-invitations` | Lists the staff invitations and their status. |
| `POST /api/admin/staff-invitations` | Sends or replaces an email invitation using `email` and an optional `departmentId`. Send the CSRF header. |
| `POST /api/admin/staff-invitations/{id}/cancel` | Cancels an unused invitation. Send the CSRF header. |
| `POST /api/auth/staff-invitations/accept` | Accepts a one-time `token` with the recipient’s `displayName` and `password`. Send the CSRF header. |
| `PUT /api/admin/users/{userId}/department` | Sets the user's department. Supply a `departmentId` or send `departmentId: null` to unassign the user. Send the CSRF header. |
| `POST /api/admin/users/{userId}/roles` | Assigns the supplied `roleId`. Use a department ID to scope the grant or send `departmentId: null` for organization-wide access. Send the CSRF header with this request. |
| `POST /api/auth/sign-out` | Fetch a new CSRF token while signed in and send it in the header. A successful response clears the session cookie and returns 204. |

The account routes return 401 for missing or failed authentication and 403
when a signed-in account lacks the required role. Department-scoped grants
appear in the account response and never satisfy a global role check. The
compliance register uses those grants to check access to individual obligations.

## University single sign-on

CGMS supports one trusted university OpenID Connect provider per deployment.
Register a confidential web application with the university and allow the exact
HTTPS redirect URI `https://<cgms-host>/api/auth/university/callback`. Route
that path through the same frontend host and proxy as the other `/api` routes.
Use the authorization code flow with PKCE. The identity provider must issue
a stable `sub` and a student eligibility claim in the ID token. A new account
also requires an `email` claim. When `email_verified` is present, it must be true.

Set these configuration keys through the deployment environment and secret store.
Leave `Enabled` unset to keep the university sign-in option hidden.

| Environment variable | Value |
| --- | --- |
| `UniversitySso__Enabled` | `true` |
| `UniversitySso__Authority` | The university provider's HTTPS discovery authority |
| `UniversitySso__Issuer` | The exact `issuer` from the provider's discovery document |
| `UniversitySso__ClientId` | The CGMS web application's client ID |
| `UniversitySso__ClientSecret` | The CGMS web application's client secret, supplied by the secret store |
| `UniversitySso__EligibilityClaim` | The ID-token claim controlled by the university, for example `roles` |
| `UniversitySso__EligibilityValue` | The exact configured claim value for eligible students, for example `CGMS.Student` |

On first sign-in, an eligible student receives a CGMS account and the existing
organization-wide `Filer` role. CGMS links the account by issuer and subject.
If the email is already in use, resolve the conflict through your account
administration process. Removing all Filer grants or deactivating the CGMS
account blocks university access. The eligibility claim is checked on every
university sign-in. Local password sign-in stays available for existing staff.
CGMS sign-out clears its own session cookie. The university session follows
the provider's sign-out policy.

Generate the migration from the existing local migration snapshot if missing.
Development applies it at startup. Apply it as part of deployment in other
environments.

```powershell
dotnet ef migrations add AddUniversitySignIn --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Compliance obligation register

A global Compliance Manager can use the register across all departments.
Department-scoped Compliance Managers can access the register in their granted
departments. Task assignees must be active users who can sign in and belong to
the obligation's department.

| Request | Behavior |
| --- | --- |
| `GET /api/compliance/register` | Lists in-scope departments, eligible assignees, obligations, and tasks. |
| `POST /api/compliance/obligations` | Creates an obligation from `departmentId`, `title`, `description`, and optional `sourceReference`. |
| `POST /api/compliance/obligations/{obligationId}/tasks` | Assigns a task from `ownerId` and an ISO date-only `dueDate` such as `2027-01-15`. |

Send the authenticated CSRF token with the POST requests.

## Owner tasks and evidence

Assign the Compliance Owner role in the task's department or organization-wide
to give an assignee access to My Tasks. The owner can move an open task to
In progress and save a progress note. Uploading evidence changes the task to
Awaiting review. Compliance Managers can download submissions from the
register for the departments they manage.

| Request | Behavior |
| --- | --- |
| `GET /api/compliance/my-tasks` | Lists the owner's tasks in their granted departments, ordered by due date. |
| `PUT /api/compliance/my-tasks/{taskId}/progress` | Saves a `note` or `null` and marks the task In progress. |
| `POST /api/compliance/my-tasks/{taskId}/evidence` | Accepts multipart `file` and optional `note`. The file can be a PDF, PNG, JPEG, or UTF-8 text file up to 5 MB. |

Send the authenticated CSRF token with writes. Uploaded files are stored with the
submission in PostgreSQL and downloaded as attachments through authorized API
routes.

For an existing checkout with the earlier local migrations, generate the evidence
migration if it is missing. The repository ignores generated migration files.

```powershell
dotnet ef migrations add AddComplianceTaskEvidence --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

The Development API applies the migration at startup.

## Compliance review queue

Compliance Managers can review evidence for the departments in their granted
scope. Approval records the review and marks the task Completed. Requesting
changes requires feedback and reopens the task for the owner to resubmit
evidence. My Tasks displays the latest decision and note.

| Request | Behavior |
| --- | --- |
| `GET /api/compliance/review-queue` | Lists tasks awaiting review with their latest evidence, oldest submission first. |
| `POST /api/compliance/review-queue/{taskId}/decision` | Records `evidenceId`, an `Approved` or `ChangesRequested` decision, and a `note`. Send the authenticated CSRF token. |

For a checkout with the earlier local migration files and their model snapshot,
generate the review migration when it is missing. Generated migration files are
ignored by Git. The review migration only creates `ComplianceReviews` and its
indexes. Restore the earlier files and snapshot first if EF includes existing
tables in the new migration.

```powershell
dotnet ef migrations add AddComplianceReviews --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Grievance filing and tracking

Filer accounts can submit grievances and view the public status of the cases
they filed. Organization-wide filers can leave the department unassigned.
Department-scoped filers select a department from their role grants when
submitting. Case tracking uses filer ownership so a case stays visible after
staff reroute it.

| Request | Behavior |
| --- | --- |
| `GET /api/grievances` | Lists the current filer's case references and statuses, plus eligible departments. |
| `GET /api/grievances/{reference}` | Returns the filer's submitted details and public status for that case. |
| `POST /api/grievances` | Accepts `submissionId` (UUID), `subject`, `description`, and optional `category` and `departmentId`. Send the CSRF token. The API returns a generated case reference. Retry with the same submission ID to recover the original receipt. |

## Grievance intake settings

System Administrators can create, rename, archive, and reactivate categories in
**Grievance categories**. Active categories appear in the intake picker. Intake
validates the selection before saving its current name on the case. Existing
case labels stay readable after a category is renamed or archived.

Under **Departments**, admins can save one escalation contact name and email for
each department. Use a person or team inbox. Leaving both fields blank clears
the contact. Intake queue responses include the active category list and leave
department contact details in the admin workspace.

If the local audit-log migration and its model snapshot are already present,
generate the settings migration when missing. The Development API applies it at startup.

```powershell
dotnet ef migrations add AddGrievanceIntakeSettings --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Grievance intake queue

Grievance Intake Officers see submitted and acknowledged cases in their granted
departments. Organization-wide officers can also triage unassigned cases.
After acknowledgment, assign the case to an active Case Officer whose grant
covers its department. An unassigned case can go to an organization-wide Case
Officer. Assignment records the officer and who assigned them, then moves the
case out of the intake queue.

| Request | Behavior |
| --- | --- |
| `GET /api/grievance-intake` | Lists in-scope cases waiting for intake and departments available for routing. |
| `GET /api/grievance-intake/{reference}` | Returns case details and eligible Case Officers. |
| `POST /api/grievance-intake/{reference}/acknowledge` | Marks a new case Acknowledged. |
| `PUT /api/grievance-intake/{reference}/category` | Saves `category` and `departmentId` using the supplied `previousCategory` and `previousDepartmentId` to detect changes. |
| `POST /api/grievance-intake/{reference}/assignment` | Assigns `officerId` to the acknowledged case. Include the current `departmentId`. |

Send the authenticated CSRF token with writes. Use an explicit JSON `null` for
an unassigned department or a missing previous category.

## Case officer workspace

Case Officers can open grievances with an active assignment to their account
and within their role scope. Saving a note starts the investigation. Submitting
a proposed outcome moves the grievance to Awaiting review. Investigation notes
and proposed outcomes are internal records.

| Request | Behavior |
| --- | --- |
| `GET /api/grievance-cases` | Lists the officer's current assignments. |
| `GET /api/grievance-cases/{reference}` | Returns case details, investigation notes, and proposed outcomes. |
| `POST /api/grievance-cases/{reference}/notes` | Saves an investigation note from the `text` field. |
| `POST /api/grievance-cases/{reference}/outcomes` | Submits the `text` of a proposed outcome for review. |

Send the authenticated CSRF token with writes. If the local review migration and
its model snapshot are already present, generate the investigation migration
when missing. The Development API applies it at startup.

```powershell
dotnet ef migrations add AddGrievanceInvestigation --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Grievance review queue

Grievance Reviewers see proposals awaiting review in their granted departments.
Organization-wide reviewers can also review unassigned grievances. Approval
marks a grievance Resolved. Requesting changes requires feedback and returns
it to Investigating so the case officer can revise and resubmit.

| Request | Behavior |
| --- | --- |
| `GET /api/grievance-reviews` | Lists proposals awaiting review, oldest first. |
| `GET /api/grievance-reviews/{reference}` | Returns the proposal, grievance description, and internal investigation notes. |
| `POST /api/grievance-reviews/{reference}/decision` | Records `proposalId`, `approve`, and optional `feedback`. Send the authenticated CSRF token. Feedback is required when requesting changes. |

Generate the review migration from the existing local investigation migration
snapshot when the review migration is missing. The Development API applies it
at startup.

```powershell
dotnet ef migrations add AddGrievanceOutcomeReviews --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Grievance closure

Grievance Reviewers can share a filer-facing message for an approved outcome
within their access scope. The message appears in My grievances. Once the
message is shared, the reviewer can close the case. The filer can still read
the shared message and see the closure date.

| Request | Behavior |
| --- | --- |
| `GET /api/grievance-closures` | Lists resolved grievances with an approved outcome awaiting closure. |
| `GET /api/grievance-closures/{reference}` | Returns the approved proposal and any message already shared. |
| `POST /api/grievance-closures/{reference}/share` | Publishes the supplied `message` for the specified `reviewId`. |
| `POST /api/grievance-closures/{reference}/close` | Closes a grievance after the outcome for the specified `reviewId` has been shared. |

Send the authenticated CSRF token with writes. If the closure migration is
missing, generate it from the existing review migration snapshot.

```powershell
dotnet ef migrations add AddGrievanceClosure --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Workflow deadlines and email delivery

Open **Administration → Workflow deadlines** to set the compliance reminder
window, calendar time zone, and grievance acknowledgment and resolution targets.
The initial settings are 7 calendar days, UTC, 24 elapsed hours, and 168 elapsed
hours. The current grievance settings are measured from submission. Acknowledging
stops the acknowledgment alert, and approving an outcome resolves the grievance.

Task owners receive an upcoming reminder for open tasks. Once the due date
passes in the configured time zone, the obligation department's escalation
contact receives the overdue notice. Grievances that still miss an acknowledgment
or resolution target go to the case department's contact. Assign a department
with a contact to route its alerts. Email includes a task ID and due date or a
case reference, with the case content kept in CGMS.

Email is opt-in. Set `DeadlineEmail:Enabled`, `DeadlineEmail:Host`,
`DeadlineEmail:Port`, and `DeadlineEmail:Sender` using deployment configuration
or Development user secrets. Set `DeadlineEmail:Username` and
`DeadlineEmail:Password` together if the relay requires credentials. The worker
checks every 60 seconds by default. `DeadlineEmail:PollSeconds` changes the
interval. STARTTLS defaults on. `DeadlineEmail:StartTls=false` is available
for a loopback mail receiver during testing.

The admin page shows recent attempts and when the relay accepted a message.
Repeated checks skip successful deliveries for the same task due date or
grievance target. A failed attempt is eligible for retry after 15 minutes if
the item is still due. A process interruption after relay acceptance and before
the delivery record is updated can result in a repeated email with the same
message ID.

Generate the settings and delivery migration from the existing local intake
settings migration snapshot. The Development API applies it at startup.

```powershell
dotnet ef migrations add AddWorkflowDeadlineNotifications --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Admin reporting

System Administrators can open Reporting from the admin sidebar. The dashboard
shows current task and grievance status counts, plus upcoming and overdue
deadlines for tasks awaiting owner action. The browser supplies its current
calendar date when the report opens or refreshes. Grievance figures are aggregate
counts. Resolved and Closed are counted separately.

`GET /api/admin/reporting?asOf=2026-12-16` returns the dashboard data. Supply
`asOf` as `YYYY-MM-DD` to classify deadlines. Overdue means before that date,
and the seven-day window includes that date through seven days later. Use the
optional `department` query parameter to select a department ID or `unassigned`
for grievances without a department. Set `deadlines` to `all`, `overdue`, or
`next7`, and use the one-based `page` parameter to page through deadline results.

## Workflow audit log

System Administrators can open Audit log to see who made a workflow change,
when it happened, the record reference, and changed fields. The log records
new changes from the compliance obligation and task workflows and the grievance
workflow from submission through closure. It leaves evidence files, private
notes, grievance descriptions, proposed outcomes, feedback, and filer messages
in their original workflows. Existing workflow history is not backfilled.

`GET /api/admin/audit-log` returns up to 25 events, newest entries first. Filter
by `workflow` (`compliance` or `grievance`) and an exact `reference` (case
reference or task/obligation ID). Pass the response's `nextBefore` value as the
`before` query parameter to load older events.

Generate the audit migration when it is missing from your local migration
chain. The Development API applies it on startup.

```powershell
dotnet ef migrations add AddWorkflowAuditLog --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
```

## Staff invitations

System Administrators create staff accounts through **User management → Invite staff**.
The email link lets the recipient set their own name and password. An optional department
on the invitation becomes the staff member's department when they accept. Administrators
can refresh the directory after acceptance, change the department or grant roles.
Resending replaces the old link. Links expire after 24 hours.

Configure delivery with the following settings in environment configuration or local
Development user secrets. Keep relay credentials out of source control.

| Setting | Purpose |
| --- | --- |
| StaffInvitations:Enabled | Set to true to enable invitation delivery |
| StaffInvitations:PublicOrigin | Frontend origin used in links, such as https://cgms.example.org or http://localhost:5174 for a local demo |
| StaffInvitations:Host | SMTP relay hostname |
| StaffInvitations:Port | SMTP port, defaults to 587 |
| StaffInvitations:Sender | Address shown as the sender |
| StaffInvitations:Username and StaffInvitations:Password | Optional relay credentials, configured together |
| StaffInvitations:StartTls | Defaults to true. A local loopback SMTP catcher can use false |

Invitation email has its own settings and does not enable the deadline reminder worker.

If the invitation migration is missing from the ignored local migration chain, generate
it from the latest local snapshot. The Development API applies it on startup.

    dotnet ef migrations add AddStaffInvitations --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development

If the invitations table already exists, generate the pending department change instead:

    dotnet ef migrations add AddStaffInvitationDepartment --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development

## Student roster and grievance access

System Administrators can add a student from **Student roster** by entering a name,
registered email, and department. CGMS chooses a unique random ID from 1000–9999.
No staff user, password, or role is created for the student.

Open **Submit or track a student grievance** on the sign-in page. Enter the ID and
the six-digit code delivered to the address recorded by the administrator. The code
expires after 10 minutes, is single-use, and is limited to five failed attempts.
A successful verification opens a 30-minute, browser-only student session.
Students see their own grievances and shared outcomes. The roster department is
the initial routing department. Existing sign-in-based filing still works.

Student mail reuses the SMTP relay configured in **StaffInvitations** above. For a
local demo, point that configuration at Mailpit. Student access defaults to enabled
only in Development. **StudentGrievances:Enabled** controls availability elsewhere.

Generate the pending roster migration if it is absent from the ignored local EF
migration chain. Development applies it at startup.

    dotnet ef migrations add AddStudentRosterGrievances --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development

## Grievance category routing

In Grievance categories, set a default department for each category. The API
uses that department for new submissions. Unmapped categories and submissions
left for intake use the ordinary submission department rules. Intake officers
can override the destination within their department grants. Configure intake
and case officer coverage for each destination before using it.

EF migration files are locally maintained. From backend, with the previous
model snapshot in place, generate the schema change before starting the API.

    dotnet ef migrations add LinkGrievanceCategoryDepartment --project src/CGMS.Infrastructure --startup-project src/CGMS.API --output-dir Persistence/Migrations -- --environment Development
