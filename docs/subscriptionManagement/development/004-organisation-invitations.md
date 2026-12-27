# Organisation invitation management

Invitations let an authorised administrator offer an existing Organisation role to an email address. A recipient can inspect the offer and accept or decline it without an existing membership. An invitation cannot assign the Owner role. The API prefix is `/api/organisation-invitation`. The final path segment is also the OpenAPI operation ID.

| Verb and path segment | Application method | Access | Request and successful response |
| --- | --- | --- | --- |
| POST `create-invitation` | `CreateInvitation` | Both | Organisation ID, email and role ID. Returns the new invitation ID with 201. |
| POST `create-invitations` | `CreateInvitations` | Both | Organisation ID and an array of email and role ID pairs. Returns the number created with 201. |
| GET `get-invitation` | `GetInvitation` | Both | Invitation ID. Returns invitation details. |
| GET `get-invitations` | `GetInvitations` | Both | Organisation ID and invitation filters. Returns a page of invitations. |
| GET `get-my-invitations` | `GetUserInvitations` | Signed-in recipient | Omit user ID. Supports Organisation, status and date filters. Returns a page of invitations. |
| GET `get-user-invitations` | `GetUserInvitations` | Platform | Target user ID is required. Supports Organisation, status and date filters. Returns a page of invitations. |
| POST `validate-invitation` | `ValidateInvitation` | Anonymous | Invitation ID and token. Returns offer details, expiry and whether the recipient already has an account. |
| POST `accept-invitation` | `AcceptInvitation` | Anonymous, with optional authentication | Invitation ID, token and fields appropriate to the recipient. Returns the Organisation ID. |
| POST `decline-invitation` | `DeclineInvitation` | Anonymous | Invitation ID and token. Returns a confirmation message. |
| PATCH `revoke-invitation` | `RevokeInvitation` | Both | Invitation ID. Returns a confirmation message. |
| PATCH `resend-invitation` | `ResendInvitation` | Both | Invitation ID. Returns the invitation ID. |
| GET `get-invitation-statistics` | `GetInvitationStatistics` | Both | Organisation ID, optional role ID, active flag and dates. Returns lifecycle totals. |
| GET `get-organisation-invitations` | `GetOrganisationInvitations` | Platform | Optional Organisation, role, status, Organisation active flag, invitation active flag and dates. Returns a page of Organisations with statistics and up to ten matching invitations per Organisation. |

The versioned permission seed grants the nine management permissions to Platform Super Admin. It grants the seven Both permissions to Organisation Owner and Admin and adds matching entries to the Administration menu for each applicable role type. For Organisation access the existing permission checks and blacklists apply to the caller's selected active membership. Self-service retrieval requires an active Customer account, active Customer user type and confirmed email, and does not require membership. Platform retrieval can include historical invitations for inactive Customer accounts. Single-invitation operations check the Organisation from the stored invitation.

## Requests and responses

Example bulk request:

```json
{
  "organisationId": "c11592cd-f4fb-4b54-a41f-1aa16090cd75",
  "invitations": [
    { "email": "recipient@example.invalid", "roleId": "d274d804-804d-4c50-a385-27d91d80c0b9" }
  ]
}
```

A successful bulk response contains `data: 1`. A successful invitation response includes the invitation, Organisation and role IDs, recipient email, status, activity flag and timestamps. For example, `expiresAt` uses ISO date-time serialization, such as `2026-03-07T14:00:00+00:00`. Responses exclude the token and its hash. Invalid IDs, malformed dates and invalid collection elements produce validation errors. The service reports business failures such as an unavailable role, an existing active membership, an outstanding invitation, or an inaccessible Organisation.

For example, the query `?pageNumber=1&pageSize=10&startDate=01-03-2026&endDate=07-03-2026` requests the first page within the specified inclusive dates. Invitation lists page invitation records. The Platform catalogue pages Organisations before fetching their statistics and previews. An Organisation without matching invitations retains an empty preview and zero counts. Time-expired Pending records count as Expired. Accepted, Declined and Revoked records retain their status when the expiry date passes.

## Recipient and delivery flow

```mermaid
flowchart TD
    A[Administrator submits invitation] --> B[Validate organisation, role and recipient]
    B --> C[Commit pending invitation]
    C --> D[Queue invitation email]
    D --> E[Recipient opens invitation page]
    E --> F[Validate token and load offer]
    F --> G{Recipient decision}
    G -->|Accept| H[Verify identity or create Customer]
    H --> I[Commit assignment and accepted status]
    G -->|Decline| J[Commit declined status]
```

The link uses the existing MessageEncoder format with encoded ID and token in the frontend URL. Treat the URL as a credential. The frontend submits the raw ID and token in the request body after decoding them. A new recipient supplies names and a confirmed password. An existing signed-out recipient supplies their password and follows existing Identity lockout and multifactor rules. A signed-in recipient uses the authenticated principal, which must match the invited account. Validating the link leaves the status unchanged.

```mermaid
sequenceDiagram
    participant Admin
    participant API
    participant SQL as SQL Server
    participant Jobs as Hangfire
    participant Recipient
    Admin->>API: Create an invitation
    API->>SQL: Save hash and commit
    API->>Jobs: Queue delivery with invitation details
    Jobs-->>Recipient: Deliver View Invitation link
    Recipient->>API: Validate invitation ID and token
    API->>SQL: Read invitation and eligibility
    API-->>Recipient: Return offer details
    Recipient->>API: Accept or decline
    API->>SQL: Validate again and commit result
```

Creation, bulk creation and resend queue mail after commit. The email shows the Organisation, role and expiration as `dd-MM-yyyy HH:mm UTC`. A queue failure after commit can leave a persisted invitation awaiting resend. The background job payload contains the credential needed to build the link, so its storage and dashboard require restricted access. Audit metadata redacts token and password fields.

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Accepted: Recipient accepts
    Pending --> Declined: Recipient declines
    Pending --> Revoked: Administrator revokes
    Pending --> Expired: Expiry reached
    Pending --> Pending: Administrator resends
    Expired --> Pending: Administrator resends
```

## Database migration

Migration `20261227004131_AddOrganisationInvitationStatuses` creates the lookup, inserts the five canonical codes, and adds a nullable status foreign key column for backfill. It enforces required status and role references after backfill. The migration resolves lookup IDs by code and retains the existing token hashes, timestamps and tracker values. Organisation, role and status deletes remain restricted while invitations refer to them.

In the legacy schema, an invitation with `AcceptedAt` maps to Accepted. Active rows without `AcceptedAt` map to Pending or Expired according to `ExpiresAt` at migration time. The migration stops if a row has a missing role or is inactive without `AcceptedAt`. Establish the intended role or lifecycle state from authoritative records before applying the migration in that case. The legacy schema could not distinguish a decline from a revocation.

The downgrade checks whether each invitation status can be represented in the legacy schema before removing the status column. It rejects a downgrade that would lose a stored state, including Declined or Revoked. A permitted downgrade removes the status catalogue and its seed-history entry, restores nullable role IDs and retains invitation rows. Reapplying generates status IDs again and resolves references by code. The downgrade leaves invitation permission grants and menu entries managed by the separate versioned permission seed.

After the migration is approved, run from the repository root with the approved LocalDB database selected. The migration target is explicit.

```powershell
$env:ConnectionStrings__Nexora = 'Data Source=(localdb)\MSSQLLocalDB;Database=NexoraDb;Integrated Security=true'
$env:DatabaseInitialization__Automatic = 'false'
dotnet ef database update 20261227004131_AddOrganisationInvitationStatuses --project src/Shared/Nexora.Data --startup-project src/Shared/Nexora.Api --configuration Release
```

## Verification

Migration tests use isolated SQL Server databases and cover preservation of legacy rows and their hashes, rollback on ambiguous rows, downgrade refusal, and repeatable seeding. The generated idempotent SQL script was applied twice to an isolated LocalDB database and left five statuses and one migration history entry. The development database has zero legacy invitations as of the read-only inspection. The development migration is pending approval.

New Organisation registration creates the Customer record within the account creation transaction. The registration rejects reuse of an already registered email and the rollback checks cover Customer, user, membership, role, subscription and QR usage writes.

The SQL test checked effective expiration, counts, stable previews, empty Organisations and organisation-level pagination using 42 Organisations and 1,292 invitations. A LocalDB run took 112.5 ms end to end, including cold query compilation and materialisation. The five reader executions accounted for 64.8 ms. Those reads include the status lookup, page count, page results, grouped statistics and previews. HTTP authorisation reads are separate.

The actual aggregate plan used the invitation primary key. The preview plan used the invitation, Organisation, role and status primary keys. SQL Server performed the aggregation and per-Organisation preview selection. The service joined those bounded results in memory. The test measurement describes one LocalDB run with synthetic data.
