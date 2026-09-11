# Backend Anti-Cheat Level 1

Frontend handoff (Vietnamese, request examples, retry and UI behavior): [ANTI_CHEAT_FE_INTEGRATION.md](ANTI_CHEAT_FE_INTEGRATION.md).

Implemented on the existing Assignments module. `AssignmentAttempt` remains the exam session; no new ExamSession, service registration, repository aggregate, or controller is introduced. Application contains the use case; PostgreSQL/EF locking stays in Infrastructure, as specified in STRUCTURE.md.

## Files Changed

Paths below are relative to the Backend repository.

| Layer | Files |
|---|---|
| Domain | `src/TuteClass.Domain/Entities/Assignments/AssignmentAttempt.cs`, `ExamViolation.cs`; `src/TuteClass.Domain/Enums/AttemptSubmitReasons.cs`, `ExamViolationTypes.cs` |
| Application | `src/TuteClass.Application/IRepository/IAssignmentRepository.cs`; `src/TuteClass.Application/Services/Assignments/IAssignmentService.cs`, `AssignmentService.Student.cs`, `AssignmentService.AntiCheat.cs`, `AssignmentService.AttemptTransactions.cs`; `Models/StudentAssignmentDtos.cs`, `Models/AntiCheatDtos.cs` |
| Infrastructure | `src/TuteClass.Infrastructure/Repositories/AssignmentRepository.cs`; `Persistence/Configurations/Assignments/AssignmentAttemptConfiguration.cs`, `ExamViolationConfiguration.cs`; migration, designer and model snapshot below |
| API | `src/TuteClass.API/Controllers/StudentExamsController.cs`; `Contracts/StudentExams/StudentExamContracts.cs`, `ReportViolationRequest.cs` |
| Tests | `tests/TuteClass.Application.UnitTests/Services/Assignments/AntiCheatPostgresTests.cs`; `API/Controllers/AntiCheatContractTests.cs`; `TestHelpers/AssignmentServiceFactory.cs`, `TestHelpers/LocalIntegrationSettings.cs`; existing `Services/Classes/E2EClassVerificationTests.cs`, `E2EClassSettingsVerificationTests.cs` |
| Documentation | `docs/ANTI_CHEAT_LEVEL_1.md` |

## Database Changes

- AssignmentAttempts: `ViolationCount integer NOT NULL DEFAULT 0`, nullable `SubmitReason varchar(30)`, nullable `LastViolationAt timestamptz`.
- ExamViolations: raw event plus frozen logical response receipt. Foreign key to AssignmentAttempts uses RESTRICT.
- Unique index `(AttemptId, IdempotencyKey)`.
- Index `(AttemptId, OccurredAt)`.
- Partial index `(AttemptId, IncidentId, OccurredAt) WHERE IsCounted = true`.
- No separate AttemptId index: the composite indexes already support that prefix.
- Metadata is nullable, at most 2048 characters and 2048 bytes by database constraint. This API does not accept client metadata.

## Migration

`src/TuteClass.Infrastructure/Persistence/Migrations/20260911075552_AddAttemptAntiCheatLevel1.cs`, its designer, and `ApplicationDbContextModelSnapshot.cs`.

The PostgreSQL fixture applied the complete migration chain, including this migration, to the anticheat_test database on the existing PostgreSQL instance at localhost:5434. The EF pending-model check passed. Existing application databases were not migrated during implementation.

For a deployment, apply using the normal configured environment:

```powershell
dotnet ef database update --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

Old attempts retain their status, timestamps and answers. SubmitReason remains null for historical records rather than inventing a reason.

## AssignmentAttempt Changes

The three additional persisted fields are ViolationCount, SubmitReason and LastViolationAt. SessionStatus is derived and ignored by EF:

- InProgress -> ACTIVE.
- Terminal with TIME_EXPIRED or ANTI_CHEAT_VIOLATION -> AUTO_SUBMITTED.
- Other terminal records -> SUBMITTED.

No Anti-Cheat enable/disable input exists. Every new and resumed active exam attempt uses the same server rules.

## ExamViolation

Stores Id, AttemptId, Type, IncidentId, OccurredAt (server UTC), ClientOccurredAt, Metadata and IdempotencyKey.

IsCounted distinguishes a business violation from a deduplicated or late raw report. ResultViolationCount, ResultAction, ResultSessionStatus and ResultSubmitReason preserve the exact logical response for replay. There are no student update/delete APIs or repository update/delete methods for events. Query filtering follows the parent attempt's soft deletion.

## API Added

`POST /api/student/attempts/{attemptId}/violations`

Requires Student authorization and an `Idempotency-Key` header containing a non-empty UUID.

## API Contract

```http
Idempotency-Key: 00000000-0000-0000-0000-000000000001
Content-Type: application/json
```

```json
{
  "type": "TAB_SWITCH",
  "incidentId": "00000000-0000-0000-0000-000000000002",
  "clientOccurredAt": "2026-09-11T10:20:30+07:00"
}
```

ClientOccurredAt is optional and never controls the deadline or incident window. Type must be one of TAB_SWITCH, WINDOW_BLUR, FULLSCREEN_EXIT, COPY_ATTEMPT, PASTE_ATTEMPT, CUT_ATTEMPT, SCREENSHOT_ATTEMPT, SCREEN_RECORD_ATTEMPT. Unknown fields, including identity, count, status, submit decisions and metadata, are rejected by JSON binding.

First business violation:

```json
{"violationCount":1,"limit":2,"action":"WARNING","sessionStatus":"ACTIVE","submitReason":null}
```

Second business violation:

```json
{"violationCount":2,"limit":2,"action":"AUTO_SUBMITTED","sessionStatus":"AUTO_SUBMITTED","submitReason":"ANTI_CHEAT_VIOLATION"}
```

Late reports return the current terminal decision, without incrementing count. Manual terminal records return action SUBMITTED. Timeout records return AUTO_SUBMITTED with TIME_EXPIRED. Successful reports return 200; invalid input 400; unauthenticated 401; forbidden ownership/role 403; missing attempt 404; key reuse with different payload 409.

## Incident Deduplication

Same AttemptId + IncidentId within two seconds of a counted event is one business violation. Only counted events anchor the fixed window; raw duplicates cannot keep extending it. Different incidents are counted separately even when milliseconds apart. Reusing the same incident outside the window counts as a new business violation. Server processing time, not client time, determines the window.

## Idempotency Handling

The key is scoped to AttemptId and protected by a database unique index. Ownership is checked before replay. A matching key/payload returns the frozen previous result even if the attempt has since submitted. Changed type, incident or client timestamp with the same key returns 409. Client timestamps are normalized to PostgreSQL microsecond precision before comparison.

Replay deliberately precedes current deadline/state processing so a completed request cannot change its logical result on retry. A fresh request observes the current state and deadline. A replayed WARNING may be historical; GET attempt returns current authoritative state.

## Auto Submit Flow

Within one transaction: row lock -> fresh attempt and answers -> deadline check -> dedup -> event/count -> shared FinalizeAttempt -> save -> commit. Failure rolls back the entire operation, including SQL writes and grading fields. No internal HTTP submit request is used.

Manual, timeout and Anti-Cheat use the same finalization helper. Objective exams are graded. Exams containing an essay stay Submitted with null score, awaiting teacher grading. Timeout keeps the existing effective deadline as SubmittedAt; Anti-Cheat and manual submission use server submission time.

## Manual Submit / Auto Submit Concurrency

Both acquire PostgreSQL `SELECT ... FOR UPDATE` on the attempt inside a transaction before reading final state/answers or calling grading. The lock is held through commit. The loser observes terminal state and cannot overwrite the winner's reason or grade again. Existing optimistic concurrency tokens remain as a secondary guard.

The repository detaches previously tracked attempt/answer instances after locking so a reused scoped context cannot supply stale aggregate state. SQL is parameterized. No process-local mutex is used.

## Autosave / Auto Submit Concurrency

Autosave uses the same attempt row lock. A committed autosave is included by the following finalization; an autosave following a committed finalization is rejected by the existing API errors. Question/result reads that can trigger timeout finalization also use the lock. Timeout finalization is committed even when the triggering autosave subsequently returns an expired/submitted error.

## Authorization

Existing Student controller authorization and current-user/profile mapping are reused. The service checks ownership before returning a receipt. The request contains no StudentId. Logs contain event identifiers, count and state, never tokens or answer content.

## Reload / Resume

Existing start/read/result DTOs include ViolationCount, SessionStatus and SubmitReason. Read keeps SavedAnswers, StartedAt and ExpiresAt. Start uses a transaction-scoped PostgreSQL advisory lock for the assignment/student pair before an attempt row exists; an existing attempt is row-locked and re-read. A completed attempt cannot be restarted under the existing single-attempt rule.

## Test Results

Verified 2026-09-11:

- `dotnet build TuteClass.sln --no-restore`: passed.
- EF `has-pending-model-changes`: no pending changes.
- Full suite: **742 passed, 0 failed, 0 skipped, 742 total**.
- New Anti-Cheat tests: **39 passed**: 20 PostgreSQL integration tests and 19 contract/type tests.
- The previous two Classes E2E authentication failures were fixed by loading the project connection configuration instead of hard-coded credentials. Both tests now pass.

The PostgreSQL race tests use separate DbContexts/connections. A command interceptor holds the first real database lock; the test checks `pg_blocking_pids` to confirm the second request is actually blocked before releasing the first. Both manual/auto and autosave/auto winner orders are covered. Other tests cover simultaneous incidents/keys, concurrent start, ownership, expired/late reports, essay grading, reload, restart, payload injection and failure after SQL writes before commit.

Run with the existing PostgreSQL instance (the current project configuration uses localhost:5434):

```powershell
dotnet test TuteClass.sln --filter 'FullyQualifiedName~AntiCheat'
dotnet test TuteClass.sln
```

LocalIntegrationSettings reads appsettings.json, appsettings.Development.json, the Backend .env file and environment variables (highest priority), without logging credentials. Anti-Cheat reuses the host/port/credentials and changes only Database to anticheat_test. No additional PostgreSQL container or port is required.

ANTICHEAT_TEST_CONNECTION remains an optional override; its database name must start with anticheat_test. SKIP_POSTGRES_TESTS=1 explicitly skips PostgreSQL tests when intentionally running without the database. Tests no longer skip merely because ANTICHEAT_TEST_CONNECTION is absent. The fixture migrates but does not delete the test database.

Classes E2E tests use the project application connection and existing API at localhost:8080. CLASSES_E2E_CONNECTION and CLASSES_E2E_API_URL are optional overrides; the API and database must point to the same environment. These existing E2E tests create test users/classes in that environment. Test connection defaults are implemented in tests/TuteClass.Application.UnitTests/TestHelpers/LocalIntegrationSettings.cs.

## Remaining Risks

- Integration tests require the existing PostgreSQL/API environment to be available and correctly configured. The final run on port 5434 passed all 742 tests.
- Browser event detection is outside this backend task; receiving an event does not independently prove screenshot/recording occurred. No heartbeat or background deadline scheduler is added.
- Incident grouping is bounded, not perfect: delayed events beyond two seconds can count again; distinct actions sharing an incident within the window can be grouped.
- Idempotency receipts/raw reports have no retention cleanup in Level 1. Monitor storage/request volume and retain keys for the required retry lifetime before introducing cleanup.
- Successful transaction/concurrency tests establish the covered PostgreSQL interleavings. They do not establish exactly-once external grading side effects across process crashes; the current grader only updates the tracked database aggregate.
- Future writers of answers or final attempt state must participate in the same locking protocol. Future FE integration must restore current attempt state and handle historical idempotent responses.
