# Bulk Actions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Staff can transfer (place/department), assign (one holder) or unassign up to 200 selected assets at once, after a preview that lists what passes and what is skipped and why; each asset that passes is changed on its own.

**Architecture:** New preview/execute endpoints in the existing Movements module, served by a new `BulkMovementsService`. The per-asset rules move out of `MovementsService` into a shared `MovementChecks`, so single and bulk actions apply the same rules. The single-asset endpoints keep their exact messages and status codes. Execute saves each asset in its own `SaveChanges`, so the existing `AuditInterceptor` writes audit rows per asset. On the web, a three-step `BulkActionDialog` (input → summary → result) opens from the existing selection on the asset list.

**Tech Stack:** .NET 10 minimal API, EF Core/PostgreSQL, FluentValidation, xUnit + Testcontainers; React 19, TanStack Query, react-hook-form + zod, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-11-30-bulk-actions-design.md` (read it first; test IDs B1–B12, P1–P6, E1–E10, R1–R3, F1–F11 and U1–U5 refer to its section 6)

## Global Constraints

- At most **200** distinct asset ids per request. Duplicates count once. An empty list is a 400.
- Policy `Staff` on every endpoint, plus `StaffGuard.RequireAsync` in the service (an active Admin/Staff who has changed their password).
- Single-asset endpoints `/assets/{id}/assign|unassign|transfer` must keep every status code and message they have today (R1–R2). Do not edit their existing tests.
- No migration, no schema change and no new audit table. Audit comes from `AuditInterceptor` because each asset is saved separately.
- Bulk transfer changes only place and/or department, never the holder. "รับคืน" means unassign; loan returns stay on the loans page.
- The note is limited to `MovementRules.MaxNoteLength` and is written to every movement row.
- User-facing text is Thai and lives in `Messages`. Skip reasons use the exact strings listed in Task 1.
- All work is on `claude/phase-2`. Commit after each task. Push only at the end, and never merge.
- Mobile and scan work is out of scope.

## Review Focus

1. **An asset whose state changes between preview and execute** (someone opens a repair, or another staff member assigns it). Expected: execute re-checks the rules and skips that asset with the new reason, and the rest still go through. Test: Task 3 `Execute_rechecks_each_asset_and_skips_one_that_changed_after_preview`.
2. **Two bulk requests racing on the same asset.** Expected: one wins. The other skips that asset with `Messages.ConcurrencyConflict` and does not abort the batch or return 409/500. Test: Task 3 `Execute_skips_an_asset_updated_by_someone_else_and_carries_on`.
3. **The selection includes an asset that was deleted or disposed since the list loaded.** Expected: a per-item reason, not a 404 for the whole request. Test: Task 2 `Preview_explains_every_kind_of_skip`.
4. **A note or target that is invalid only at request level** (inactive location, inactive holder, note too long). Expected: 400 for the whole request, with nothing changed and no per-item processing. Test: Task 2 `Request_level_errors_reject_the_whole_batch`.
5. **Pressing confirm twice, or a slow network.** Expected: only one execute is sent, and a repeated execute skips everything with "nothing to change" reasons and writes no duplicate movements. Tests: Task 3 `Executing_the_same_batch_twice_changes_nothing_the_second_time`, Task 5 `confirm is sent once even when clicked twice`.

---

### Task 1: Shared movement checks (refactor, no behaviour change)

**Files:**
- Create: `backend/ItAsset.Api/Modules/Movements/MovementChecks.cs`
- Modify: `backend/ItAsset.Api/Modules/Movements/MovementsService.cs` (Assign/Unassign/Transfer use the checks)
- Modify: `backend/ItAsset.Api/Infrastructure/Errors/Messages.cs` (bulk reasons)
- Test: `backend/ItAsset.Api.Tests/Movements/MovementChecksTests.cs` (new); existing `AssignUnassignTests`, `TransferTests`, `Phase2AuthorizationTests` and `MovementSchemaTests` unchanged

**Interfaces:**
- Produces:
  - `enum MovementProblem { Disposed, InRepair, NotSpare, HasHolder, NoHolder, OnLoan, NothingChanged }`
  - `static class MovementChecks`, a set of pure functions with no DB access:
    - `MovementProblem? ForAssign(Asset asset)`: Disposed; `NotSpare` when status ≠ Spare; `HasHolder` when the holder is not null
    - `MovementProblem? ForUnassign(Asset asset, bool onApprovedLoan)`: Disposed; `NoHolder` when status ≠ InUse or the holder is null; `OnLoan`
    - `MovementProblem? ForPlaceTransfer(Asset asset, Guid newLocationId, Guid? newDepartmentId)`: Disposed; `InRepair`; `NothingChanged` when both values equal the current ones
    - `string ToBulkReason(MovementProblem problem, AssetStatus current)`: returns the Thai reason
  - New `Messages` constants (exact text):
    - `BulkAssetNotFound = "ไม่พบทรัพย์สินนี้ในระบบ"`
    - `BulkInRepair = "อยู่ระหว่างซ่อม โอนย้ายไม่ได้"`
    - `BulkAlreadyThere = "สถานที่และหน่วยงานเป็นค่าเดิมอยู่แล้ว"`
    - `BulkNotSpare = "มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: {0})"`
    - `BulkHasHolder = "มีผู้ถืออยู่แล้ว"`
    - `BulkNoHolder = "ไม่ได้มอบหมายให้ใครถืออยู่"`
    - `BulkOnLoan = "อยู่ระหว่างการยืมตามคำขอยืม ให้รับคืนที่หน้ายืม-คืน"`
    - `BulkEmpty = "กรุณาเลือกทรัพย์สินอย่างน้อย 1 รายการ"`
    - `BulkTooMany = "เลือกได้ไม่เกิน 200 รายการต่อครั้ง"`
    - `BulkTransferTargetRequired = "กรุณาเลือกสถานที่หรือหน่วยงานปลายทาง"`
    - Status names for `{0}`: InUse "ใช้งาน", Spare "สำรอง", Repair "ซ่อม" and Disposed "จำหน่ายแล้ว". The single source is a `static IReadOnlyDictionary<AssetStatus,string> StatusNames` in `MovementChecks`.

- [ ] **Step 1: Run the current Movements tests and record that they pass:** `dotnet test backend/ItAsset.slnx --filter "FullyQualifiedName~ItAsset.Api.Tests.Movements"`. Expected: all pass.
- [ ] **Step 2: Write the failing tests in `MovementChecksTests`.** They are pure unit tests on `new Asset { … }`:
  - `ForAssign`: Spare/no holder → null; InUse → NotSpare; Spare with holder → HasHolder; Disposed → Disposed
  - `ForUnassign`: InUse with holder → null; Spare → NoHolder; InUse with holder and on loan → OnLoan
  - `ForPlaceTransfer`: Repair → InRepair; same location and department → NothingChanged; new location only → null
  - `ToBulkReason(NotSpare, Repair) == "มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ซ่อม)"`
- [ ] **Step 3: Run them.** Expected: FAIL (types not defined).
- [ ] **Step 4: Implement `MovementChecks` and the `Messages`.** Then make `MovementsService` call the checks and map problems to the exceptions it throws today:
  - Disposed → `AssetDisposedLocked` (keep it in `LoadAsync`)
  - OnLoan → `AssetOnLoan`
  - NothingChanged → `NothingChanged`
  - every other problem → `InvalidAssetState`
  - Single transfer still also handles holder changes. Keep its holder and spare rules inline and use `ForPlaceTransfer` only for the repair check. Do not change the order in which errors are reported.
- [ ] **Step 5: Run the Movements tests and `MovementChecksTests`.** Expected: all pass, with the existing test files unedited (`git diff --stat backend/ItAsset.Api.Tests/Movements` shows only the new file).
- [ ] **Step 6: Commit** `refactor(movements): share the per-asset rules so bulk actions can reuse them`

### Task 2: Bulk DTOs, validation and preview

**Files:**
- Create: `backend/ItAsset.Api/Modules/Movements/BulkMovementDtos.cs`, `BulkMovementValidators.cs`, `BulkMovementsService.cs`
- Modify: `backend/ItAsset.Api/Modules/Movements/MovementsEndpoints.cs` (register the service and the 3 preview routes)
- Test: `backend/ItAsset.Api.Tests/Movements/BulkPreviewTests.cs`

**Interfaces:**
- Consumes: `MovementChecks`, `MovementProblem` and the `Messages.Bulk*` constants (Task 1)
- Produces:
  - `record BulkTransferRequest(IReadOnlyList<Guid>? AssetIds, Guid? ToLocationId, Guid? ToDepartmentId, string? Note)`
  - `record BulkAssignRequest(IReadOnlyList<Guid>? AssetIds, Guid? HolderId, string? Note)`
  - `record BulkUnassignRequest(IReadOnlyList<Guid>? AssetIds, string? Note)`
  - `record BulkPlace(string Location, string? Department, string? Holder, AssetStatus Status)`
  - `record BulkItemResult(Guid AssetId, string? AssetCode, string? Description, bool Ok, string? Reason, BulkPlace? From, BulkPlace? To)`
    - `Description` = `"{Brand} {Model}"`
    - `To` is null when `Ok` is false
  - `record BulkResult(IReadOnlyList<BulkItemResult> Items, int Succeeded, int Skipped)`
  - `BulkMovementsService` methods:
    - `PreviewTransferAsync`, `PreviewAssignAsync`, `PreviewUnassignAsync(request, ct) -> Task<BulkResult>`
    - in preview, `Succeeded` counts the items that would pass
  - Routes (group `/assets/bulk`, tag `Movements`, policy `Staff`, `.WithValidation<T>()`): `POST /assets/bulk/{transfer|assign|unassign}/preview`
  - `public const int MaxBulkAssets = 200` in `MovementRules`
- Validators (FluentValidation, field names as the API returns them):
  - `assetIds`: NotEmpty → `BulkEmpty`; distinct count ≤ 200 → `BulkTooMany`
  - `note`: max length `MovementRules.MaxNoteLength`
  - transfer: `ToLocationId` or `ToDepartmentId` must be set → `BulkTransferTargetRequired`
  - assign: `HolderId` NotEmpty → `HolderRequired`
- Target checks in the service: an inactive or missing location, department or holder throws `ValidationFailedException(field, Messages.TargetNotFound)` before any item is evaluated. This happens in both preview and execute.

- [ ] **Step 1: Write the failing tests in `BulkPreviewTests`.** Follow the `[Collection(ApiCollection.Name)]` + `ResetDatabaseAsync` pattern of `TransferTests`:
  - `Anonymous_user_and_plain_user_cannot_preview` (B1, B2: 401, 403 on all 3 routes)
  - `Disabled_staff_and_staff_who_must_change_password_are_refused` (B3, B4: 403)
  - `Request_level_errors_reject_the_whole_batch`: empty ids, 201 ids, transfer without a target, assign without a holder, inactive location/department/holder, note of `MaxNoteLength + 1` characters → 400, and the `asset_movements` count is unchanged (B6, B7, B9–B12)
  - `Duplicate_ids_are_listed_once` (B8)
  - `Preview_lists_from_and_to_for_every_asset_that_passes` (P1)
  - `Preview_explains_every_kind_of_skip` (P2): one ok asset; a Repair asset → `BulkInRepair`; a Disposed asset → `AssetDisposedLocked`; a random Guid → `BulkAssetNotFound` (with `AssetCode` null); an asset already at the target → `BulkAlreadyThere`. Assert the exact reason strings.
  - `Preview_writes_nothing` (P3): `assets` xmin values, `asset_movements` count and `audit_logs` count are the same before and after
  - `Assign_preview_passes_only_spare_assets_without_a_holder` (P4): the InUse asset gets `"มอบหมายได้เฉพาะเครื่องสำรอง (สถานะปัจจุบัน: ใช้งาน)"`
  - `Unassign_preview_sends_loaned_assets_to_the_loans_page` (P5): an approved loan → `BulkOnLoan`; Spare → `BulkNoHolder`
  - `Items_come_back_in_the_order_they_were_sent` (P6)
  - `Admin_can_preview` (B5)
- [ ] **Step 2: Run them.** Expected: FAIL (404 or compile error).
- [ ] **Step 3: Implement the DTOs, validators, preview methods and routes.**
  - Load all requested assets with one query (`AsNoTracking`, `Where(ids.Contains)`), plus the names of their location, department and holder.
  - Load the approved-loan asset ids with one query.
  - Evaluate each id with `MovementChecks` in request order, after removing duplicates in their first-seen order.
- [ ] **Step 4: Run `BulkPreviewTests` and the whole Movements folder.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(movements): preview bulk transfer, assign and unassign`

### Task 3: Bulk execute with per-asset saves

**Files:**
- Modify: `backend/ItAsset.Api/Modules/Movements/BulkMovementsService.cs`, `MovementsEndpoints.cs` (3 execute routes)
- Test: `backend/ItAsset.Api.Tests/Movements/BulkExecuteTests.cs`

**Interfaces:**
- Consumes: Task 2 DTOs and preview evaluation
- Produces:
  - `ExecuteTransferAsync`, `ExecuteAssignAsync`, `ExecuteUnassignAsync(request, ct) -> Task<BulkResult>`
  - `POST /assets/bulk/{transfer|assign|unassign}`, returning 200 with `BulkResult` even when nothing succeeded

- [ ] **Step 1: Write the failing tests in `BulkExecuteTests`.**
  - `Bulk_transfer_moves_every_passing_asset_and_keeps_holders` (E1): place and department change, the holder stays, one `Transfer` movement each with the note and `PerformedBy` = staff
  - `Partial_success_changes_only_the_assets_that_pass` (E2): 5 sent, 2 pass. The 3 skipped rows are byte-for-byte unchanged (compare location, department, holder, status and xmin). Result is `Succeeded == 2`, `Skipped == 3`.
  - `Each_changed_asset_gets_its_own_audit_rows` (E3): for each succeeded asset, `audit_logs` has exactly 1 `Asset` Update row (EntityId = asset id) and 1 `AssetMovement` Create row, with UserId = staff. Skipped assets get none.
  - `Bulk_assign_gives_all_spares_to_one_holder` (E4): IN_USE, holder set, `Assign` movement
  - `Bulk_unassign_returns_assets_to_spare` (E5): SPARE, no holder, `Unassign` movement
  - `Execute_rechecks_each_asset_and_skips_one_that_changed_after_preview` (E6): preview 3, set one asset to Repair directly in the DB, then execute → that asset is skipped with `BulkInRepair` (transfer) and the other 2 succeed
  - `Execute_skips_an_asset_updated_by_someone_else_and_carries_on` (E7): use `SqlGates` from `Infrastructure/RaceHost.cs` (see `SessionConcurrencyTests` for usage). Hold the bulk request's `UPDATE assets` for asset #1, change asset #1 through the single transfer endpoint, then release the gate → asset #1 is skipped with `Messages.ConcurrencyConflict`, asset #2 succeeds, and the response is 200.
  - `Executing_the_same_batch_twice_changes_nothing_the_second_time` (E8): the second transfer gets all `BulkAlreadyThere`, the second assign gets all `BulkHasHolder`, and the movement count is unchanged
  - `All_skipped_is_still_200` (E9)
  - `Two_hundred_assets_finish_in_under_10_seconds` (E10): `Stopwatch` < 10 s
  - `Plain_user_cannot_execute` (B2: 403, nothing changed)
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement execute.**
  - Run `StaffGuard` and the target checks once.
  - For each distinct id, in order:
    1. load the tracked asset
    2. evaluate with `MovementChecks`, using the approved-loan query for that asset
    3. if it passes, add the `AssetMovement` (same fields as `MovementsService.NewMovement`, and transfer sets `ToLocationId`/`ToDepartmentId`) and change the asset
    4. `await db.SaveChangesAsync(ct)`
    5. on `DbUpdateConcurrencyException`, record a skip with `ConcurrencyConflict`
    6. finally, `db.ChangeTracker.Clear()`
  - Let `OperationCanceledException` propagate.
  - Build `From`/`To` the same way preview does.
  - Make `NewMovement` in `MovementsService` `internal static` (taking `TimeProvider`) so both services share it. Do not copy it.
- [ ] **Step 4: Run `BulkExecuteTests`, then the whole backend.** Run `dotnet test backend/ItAsset.slnx`. Expected: all pass, 838 old tests plus the new ones (R3).
- [ ] **Step 5: Commit** `feat(movements): bulk transfer, assign and unassign with partial success`
- [ ] **Step 6: Checkpoint.** Start the stack (`scripts\dev-up.ps1`) and call preview and execute for one action with curl as `staff`. Then check `/assets/{id}/movements` and `/audit-logs` for one asset. Stop the API before running the next tests.

### Task 4: Web API hooks and types

**Files:**
- Modify: `frontend/src/types/api.ts` (bulk types), `frontend/src/features/movements/api.ts`
- Test: `frontend/src/features/movements/bulkApi.test.ts`

**Interfaces:**
- Produces (TypeScript):
  - `type BulkKind = 'transfer' | 'assign' | 'unassign'`
  - `interface BulkPlace { location: string; department: string | null; holder: string | null; status: AssetStatus }`
  - `interface BulkItemResult { assetId: string; assetCode: string | null; description: string | null; ok: boolean; reason: string | null; from: BulkPlace | null; to: BulkPlace | null }`
  - `interface BulkResult { items: BulkItemResult[]; succeeded: number; skipped: number }`
  - `type BulkBody = { assetIds: string[]; note?: string } & ({ toLocationId?: string; toDepartmentId?: string } | { holderId: string } | object)`
  - `useBulkPreview()` and `useBulkExecute()`: react-query mutations whose input is `{ kind: BulkKind; body: BulkBody }`. They POST to `/assets/bulk/${kind}/preview` and `/assets/bulk/${kind}`. `useBulkExecute` invalidates `['assets']` and `['movements']` on success.

- [ ] **Step 1: Write the failing test.** Using `mockFetch`, `useBulkPreview` posts to `/api/v1/assets/bulk/assign/preview` with the body as given. `useBulkExecute` posts to `/api/v1/assets/bulk/assign` and invalidates the asset list.
- [ ] **Step 2: Run it.** `npm run test -- --run src/features/movements/bulkApi.test.ts`. Expected: FAIL.
- [ ] **Step 3: Implement the types and hooks.**
- [ ] **Step 4: Run it again.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(web): bulk movement API hooks`

### Task 5: BulkActionDialog and asset list buttons

**Files:**
- Create: `frontend/src/features/movements/BulkActionDialog.tsx`
- Modify: `frontend/src/features/assets/AssetsListPage.tsx` (buttons, clear selection, dialog)
- Test: `frontend/src/features/movements/BulkActionDialog.test.tsx`; the existing `AssetsListPage.test.tsx` must still pass unedited (F11)

**Interfaces:**
- Consumes: Task 4 hooks and types, `UserPicker`, `locationHooks`/`departmentHooks` from `../masterdata/hooks`, `useAuth`
- Produces:
  - `BulkActionDialog({ kind, assetIds, onClose, onDone }: { kind: BulkKind; assetIds: string[]; onClose(): void; onDone(succeededIds: string[]): void })`
  - Buttons on the asset list, labelled exactly `โอนย้าย (N)`, `มอบหมาย (N)`, `รับคืน (N)` and `ล้างที่เลือก`

**UI copy (exact):**

| Where | Text |
|---|---|
| Titles | `โอนย้ายหลายรายการ`, `มอบหมายหลายรายการ`, `รับคืนหลายรายการ` |
| Step 1 | button `ตรวจสอบรายการ` |
| Step 2 heading counts | `เลือก {X} รายการ · ผ่าน {Y} · ไม่ผ่าน {Z}` |
| Step 2 sections | `รายการที่จะดำเนินการ` and `รายการที่ข้าม` |
| Step 2 buttons | `ยืนยันดำเนินการ {Y} รายการ` and `ย้อนกลับ` |
| Step 3 | `สำเร็จ {S} รายการ · ข้าม {K} รายการ` and button `ปิด` |

**Behaviour:**
- Step 1 dropdowns list only active locations and departments; the holder comes from `UserPicker`. The zod schema requires a location or department for transfer and a holder for assign; the note is at most 500 characters.
- Step 2 shows a from → to column (location / department / holder) for items that pass, and the reason for skipped items.
- The confirm button is disabled when Y = 0 and while the request is running.
- After execute, `onDone` receives the ids of items with `ok` true. The list page removes them from `selected` and keeps the skipped ones.
- Errors (400/403/500) show `errorMessage(error)` inside the dialog, and the dialog stays open.
- Buttons are rendered only when `user.role` is ADMIN or STAFF, and are disabled when nothing is selected.

- [ ] **Step 1: Write the failing tests in `BulkActionDialog.test.tsx`.** Use `renderRoutes` + `fakeAuth('STAFF')` + `mockFetch`, like `AssetActions.test.tsx`:
  - `buttons are disabled until something is selected and show the count` (F1, F2), rendered through `AssetsListPage`
  - `plain users do not see bulk buttons`: `fakeAuth('USER')`
  - `transfer needs a place or department before checking` (F3)
  - `only active places and departments are offered` (F4)
  - `summary shows counts, from → to for passing items and reasons for skipped ones` (F5)
  - `confirm is disabled when nothing passes` (F6)
  - `back returns to the form without executing` (F7): no POST to the execute path
  - `confirm executes once, shows the result and hands back succeeded ids` (F8)
  - `API errors stay in the dialog` (F9)
  - `confirm is sent once even when clicked twice` (F10)
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement `BulkActionDialog` and wire `AssetsListPage`.** Reuse the dialog shell and button styles from `AssetActionDialogs.tsx`. Do not modify `AssetActionDialog`.
- [ ] **Step 4: Run the frontend suite, lint and build.** `npm run test -- --run`, `npm run lint`, `npm run build`. Expected: all pass, the 264 existing tests unchanged.
- [ ] **Step 5: Commit** `feat(web): bulk transfer, assign and return from the asset list with a summary before confirming`
- [ ] **Step 6: Checkpoint.** On the running stack, do U1–U4 by hand as `staff` and `user`.

### Task 6: Documentation and final verification

**Files:**
- Modify:
  - `docs/manual/README.md` (staff section: new subsection "จัดการหลายรายการพร้อมกัน" with 2 screenshots in `docs/manual/images/`)
  - `docs/UAT.md` (cases U1–U4)
  - `docs/postman/openapi.json` + `itasset.postman_collection.json` (regenerate per README, so 95 → 101 requests)
  - `docs/overnight/OWNER-CHECKLIST.md` (request count)
  - `docs/use-cases/README.md` + `2a-staff-assets.puml` (new staff use case UC-S23 "จัดการทรัพย์สินหลายรายการ"; total 38 → 39; regenerate the PNG)
  - `docs/TEST-REPORT.md` (new counts and date)

- [ ] **Step 1: Update the docs and regenerate Postman and the diagram PNG.** Follow the commands in `README.md` and `docs/use-cases/README.md`.
- [ ] **Step 2: Run the full verification.** Run `scripts\test.ps1` (all 3 suites) and `bash scripts/smoke.sh` on a fresh `dev-up`. Expected: everything passes. Record the counts in TEST-REPORT.
- [ ] **Step 3: Get an independent review of the whole branch diff since `3b32fe9`.** Use the most capable model. Focus on authorization, data integrity under partial failure, audit completeness and regressions in single-asset actions. Fix every confirmed issue with a test first.
- [ ] **Step 4: Commit** `docs: bulk actions in the manual, UAT, Postman, use cases and test report`
- [ ] **Step 5: Push `claude/phase-2` and stop.** Report the commits, test counts and review findings. Do not merge.
