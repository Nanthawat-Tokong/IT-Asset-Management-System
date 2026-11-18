# Phase 5 review (stock count) — independent review of `bef6413..HEAD`

Scope: commits 11e7445, 705ebc5, e69b1dd, 93b1cca (stock count rounds, scan, close, disposal during a count,
report #6, frontend pages). Read-only review. Claims marked **VERIFIED** were reproduced with a throw-away
probe test run in a scratch copy of the repo (backend via `dotnet test --filter`, report-service via `mvn -o test`);
nothing in the repository was changed except this file.

## Summary

| # | Severity | Finding | Status |
|---|----------|---------|--------|
| H1 | High | Scans, close, and the disposal-time delete write no audit rows (`ExecuteUpdate`/`ExecuteDelete` bypass `AuditInterceptor`) | VERIFIED |
| H2 | High | Scanned text is masked only by label regex, never with the matched asset's known license key; `raw_scan` is also outside `LicenseKeyMaintenance` | VERIFIED (partly; see below) |
| M1 | Medium | The license-key masking test passes without testing anything: the scan returns `NOT_FOUND`, so `raw_scan` is null | VERIFIED |
| M2 | Medium | Report #6 prints an empty 20pt row for every FOUND/PENDING item, so you get pages of blank space | VERIFIED |
| M3 | Medium | An open racing a disposal can leave a disposed asset PENDING in the round, and close then marks it MISSING | Reasoned, not run |
| L1 | Low | A second open that loses the race gets the generic `Messages.Duplicate` 409, not `StockCountAlreadyOpen` | Reasoned |
| L2 | Low | Report for an unknown/non-existent round returns 200 with title "null (ปีงบประมาณ null)" | VERIFIED |
| L3 | Low | A scan racing a disposal reports `ALREADY_SCANNED` for an item that was removed | Reasoned |
| L4 | Low | Opening a round loads every asset into memory and writes one CREATE audit row per item in one SaveChanges | Reasoned |
| L5 | Low | `feedback()` creates a new `AudioContext` on every scan and never closes it | Plausible |
| L6 | Low | Some Thai messages are inlined instead of using `Messages`; the report download helper is duplicated | Code reading |
| L7 | Low | Missing tests: audit rows, scan-vs-close race, open-vs-dispose race | Code reading |

No Critical findings. Authorization is correct: every service method calls `StaffGuard.RequireAsync` (current role
from the DB), the group carries `Policies.Staff`, and the demoted-staff and USER cases are tested. The migration is
additive only: two new tables and indexes, nothing changed or dropped, and the snapshot diff has no removed lines.
The report-service change is a single SELECT `.jrxml` (read-only). API shapes follow the existing patterns
(`PagedResult`, `PageQuery`, `DomainException`/`NotFoundException`, UPPER_SNAKE enums). The frontend uses
hand-written query hooks rather than `createCrudHooks`, which is reasonable because the resource is not CRUD.

---

## High

### H1 — Stock count changes are not audited (VERIFIED)

- `backend/ItAsset.Api/Modules/StockCounts/StockCountsService.cs:57-76` (close: status flip plus PENDING to MISSING)
- `backend/ItAsset.Api/Modules/StockCounts/StockCountsService.cs:133-143` (scan result update)
- `backend/ItAsset.Api/Modules/Disposals/DisposalService.cs:77-80` (`ExecuteDeleteAsync` of the PENDING item)

`AuditInterceptor` only sees tracked entities in `SaveChanges`. All three state changes use set-based
`ExecuteUpdateAsync`/`ExecuteDeleteAsync`, so they produce no `audit_logs` rows. Spec §5 item 4 says every changed
entity gets before/after audit, and §12 requires "audit log ถูกเขียน" to be tested for the stock count flow.

Probe: open a round, scan 2 assets, close it, then group `audit_logs`. The only rows are
`StockCount:CREATE=1, StockCountItem:CREATE=2`. There is no UPDATE for the scans, the close, or the MISSING
marking. There is no record of who closed a round, and a pending item removed by a disposal disappears without
trace. (`scanned_by` and `updated_by` columns hold part of this information, but they are overwritten state, not an
audit trail.)

Fix: keep the conditional `WHERE` used for race safety, and add explicit `AuditLog` rows in the same transaction,
as `LicenseKeyMaintenance` already does (`db.AuditLogs.Add(...)`). Write one row for the close (StockCount
UPDATE status/closedAt) and one per scan. For the bulk PENDING to MISSING, either write per-item rows or one summary
row with the count. Alternatively, load the item tracked and use `xmin` concurrency so the interceptor runs. Add a
test.

### H2 — License key can reach `raw_scan` and the scan response (VERIFIED in part)

- `backend/ItAsset.Api/Modules/StockCounts/StockCountsService.cs:111-113` (`LicenseKeyText.Redact(text)` with no `knownKey`)
- `backend/ItAsset.Api/Modules/StockCounts/StockCountsService.cs:135,141` (stored and returned)
- `backend/ItAsset.Api/Modules/Assets/LicenseKeyMaintenance.cs` (covers `assets.spec`, `assets.qr_raw`, audit JSON, but not `stock_count_items.raw_scan`)

Asset registration masks `qr_raw` with both the label regex and the asset's known key
(`AssetsService.Masked(..., licenseKey, ...)`, line ~232). The scan path redacts with the label regex only. A
QR or sticker that carries a key on an unlabelled line, or under a label the regex does not know (for example a bare
`Key:`, or `Office XXXXX-...`), therefore keeps the key in plain text:

- in `stock_count_items.raw_scan` (stored for good, and readable by the report-service DB user),
- in `ScanResultDto.RawText`, which the scan page shows on screen when the outcome is NOT_FOUND.

Probe (VERIFIED): asset with serial `SNX1`. Scan `"Serial Number: SNX1\nKey: QQQQQ-WWWWW-EEEEE-RRRRR"` gives
`FOUND`, and both the returned `rawText` and the stored `raw_scan` contain `QQQQQ-WWWWW-EEEEE-RRRRR` verbatim.
The same happened for an unlabelled `Office ZZZZZ-...` line. I could not attach a known key to the probe asset
through the API (my PUT `/license-key` got 400, probably because the category was not SOFTWARE). Masking with the
known key is therefore confirmed missing by code reading only: `Redact(text)` is called with `knownKey = null`.

This also breaks the third matching rule. When an asset's stored `qr_raw` had its known key replaced by `***`, the
unmasked scan text never equals it (`FindAssetAsync`, line 208), so that asset cannot be matched by raw text.

Also, `raw_scan` is a new free-text column that the license-key maintenance and verification (`TextToMask`,
`IsComplete`) and `UpdateLicenseKeyAsync` re-masking do not know about. It can hold keys while the maintenance
report says the data is clean.

Fix:
1. After resolving the asset, re-mask the stored and returned text with that asset's current key (decrypt with
   `ILicenseKeyProtector`, as `AssetsService.CurrentLicenseKey` does).
2. For rule (c), compare against the stored masked form. For example, for candidate assets compare
   `Redact(text, candidateKey)` with `qr_raw`, or store a normalized hash of the original text at registration.
3. Add `stock_count_items.raw_scan` to `LicenseKeyMaintenance` status, migration and verification, and to the
   re-mask on license-key update.
4. Consider not returning `rawText` for FOUND/MISPLACED results at all, since the UI only shows it for NOT_FOUND.

## Medium

### M1 — The license-key masking test passes without testing anything (VERIFIED)

`backend/ItAsset.Api.Tests/StockCounts/ScanStockCountTests.cs:145-157` scans `"{AssetCode}\nLicense Key: ..."`.
`QrTextParser.SystemAssetCode` is anchored to the whole text (`^...$` over all lines joined), so a code followed by
another line is not a system label. No serial or `qr_raw` matches either, so the outcome is **NOT_FOUND** (confirmed
by probe). No item is updated, `raw_scan` stays null, and `RawScan.Should().NotContain(key)` passes on null. The
"stored" half of the assertion is never exercised.

Fix: assert `Outcome == Found`, using a scan text that matches by serial (e.g.
`"Serial Number: X\nLicense Key: ..."`), and assert `RawScan` is not null before checking that it does not contain
the key. Add the known-key case from H2.

### M2 — Report #6 prints a blank row for every FOUND/PENDING item (VERIFIED)

`report-service/src/main/resources/reports/stock-count-result.jrxml:42-47`: the "show only MISSING/MISPLACED" rule
is a `printWhenExpression` on each text field, not on the detail band. Hidden elements still take the band's 20pt
height. The query also sorts by `i.result`, so all FOUND rows (alphabetically first) come before the rows you want.

Probe: 299 FOUND plus 1 MISSING produced a **13-page PDF** (the actual content fits on one page), and an XLSX whose
last row index is 71 for a single data row. A real annual count, where most assets are FOUND, produces dozens of
blank pages before the missing list. The existing JUnit test only checks text presence and absence, so it does not
catch this.

Fix: filter in SQL (`WHERE ... AND i.result IN ('MISSING','MISPLACED')`) and compute the summary counts with a
separate aggregate (sub-select or window `count(*) FILTER (...)`). Alternatively, put the `printWhenExpression` on
`<band>` in `<detail>`. Add a page-count assertion to the test.

### M3 — Opening a round while an asset is being disposed can leave the disposed asset in the round (not run)

- `StockCountsService.OpenAsync` (`StockCountsService.cs:20-49`) reads non-disposed assets without locking them, then inserts items.
- `DisposalService.DisposeAsync` (`DisposalService.cs:77-80`) deletes PENDING items only in rounds that are already *committed* OPEN.

Interleaving under READ COMMITTED:
1. T1 (open) reads asset X as IN_USE.
2. T2 (dispose X) locks X, runs the DELETE. The new round is not yet visible, so nothing is deleted. T2 sets X to DISPOSED and commits.
3. T1 inserts the PENDING item for X and commits.

At close, X becomes MISSING in the official count report, although it was lawfully disposed. Spec §4.5 and §4.6
step 1 both say this must not happen. The window lasts as long as the open transaction, which loads and inserts
every asset, so with a large register it is not tiny.

Fix: in `OpenAsync`, select the assets `FOR SHARE` / `FOR KEY SHARE` (disposal takes `FOR NO KEY UPDATE`, which
conflicts with `FOR SHARE`). Or, after inserting, delete items whose asset is now DISPOSED before commit; that
works because statement-level snapshots see T2's commit. Alternatively, make close skip and delete items of
disposed assets. Add a test that forces the interleaving or calls both concurrently.

## Low

- **L1** `StockCountsService.cs:21-24,46`: when two opens race, the loser hits `ux_stock_counts_one_open` and gets
  `DbUpdateException`, which maps to 409 with `Messages.Duplicate` ("ข้อมูลซ้ำ"-style), not the
  `StockCountAlreadyOpen` message the UI shows otherwise. Catch the unique violation on that index name and rethrow
  `DomainException(Messages.StockCountAlreadyOpen)`.
- **L2** `ReportDefinitions.cs:37` / `stock-count-result.jrxml:1,27`: `stockCountId` is only format-checked. A
  non-existent id renders a 200 report with title "null (ปีงบประมาณ null)" and an all-zero summary (VERIFIED via
  probe), and an EXPORT audit row is written. Check that the round exists in the API before calling report-service
  (404), or use `whenNoDataType="NoDataSection"` with a message.
- **L3** `StockCountsService.cs:121-146`: if a disposal deletes the item between the item lookup and the
  conditional UPDATE, `updated == 0` is reported as `ALREADY_SCANNED`. Distinguish the cases by re-reading the item
  when nothing was updated (missing means `NOT_IN_COUNT`).
- **L4** `StockCountsService.cs:34-46`: `OpenAsync` materializes `{Id, LocationId}` for every asset and adds N
  tracked items, each producing a CREATE audit row with full JSON. That is acceptable at about 1-5k assets, but it
  is O(N) memory, O(N) audit rows, and one long transaction (which widens M3). An `INSERT ... SELECT` plus a single
  summary audit row would scale better.
- **L5** `frontend/src/features/stockcount/StockCountScanPage.tsx:17-31`: a new `AudioContext` per scan, never
  `close()`d. iOS Safari and some Android browsers cap live contexts, so after several scans the beep can silently
  stop. A context created outside a user gesture may also start `suspended`. Create one lazily on the "สแกน QR" tap,
  `resume()` it, and reuse it. Not verified on a device.
- **L6** `StockCountValidators.cs:16` ("กรุณาระบุข้อความที่สแกน") and `StockCountsService.cs:163`
  ("ผลตรวจนับไม่ถูกต้อง") inline Thai text instead of `Messages` constants. `StockCountDetailPage.tsx:19-27`
  duplicates the blob download helper from `ReportsPage.tsx:85-93`.
- **L7** Spec §12 coverage gaps: there is no test that stock count actions write audit rows (would have caught H1),
  no scan-vs-close or scan-vs-scan race test (the conditional updates look correct; see below), and no
  open-vs-dispose race test (M3).

## Checked and OK

- **Concurrency of scan vs scan and scan vs close.** Both use a single conditional UPDATE
  (`Result == Pending` and round still OPEN). A second scan gets 0 rows and reports `ALREADY_SCANNED`, and the first
  result is kept. Close flips status with a conditional UPDATE, so a double close returns 409. In PostgreSQL READ
  COMMITTED, a scan that commits during close is either seen as FOUND by the MISSING update (row re-check) or blocked
  and re-checked. Both orders are consistent outcomes.
- **Disposal of a scanned item** keeps its result. Disposal after close leaves the closed round untouched. Both are
  tested.
- **Location validation**: an inactive or unknown location is refused. `expected_location_id` is a snapshot.
  Misplaced scans do not move the asset (tested).
- **Matching order** follows spec §4.6: system code/URL, then serial (normalized the same way as on save), then
  `qr_raw`. Exception: the `qr_raw` mismatch for assets with a masked known key (H2).
- **No logging of request bodies**: `UseSerilogRequestLogging` logs the path and status only, and nothing in the
  new code logs scan text.
- **Frontend**: routes are under the staff-only layout, nav uses `STAFF_ROLES`, the scan page refuses a closed
  round and requires a location, manual search sends the asset code (which the parser accepts as a bare
  `IT-######`), and the close confirmation states how many items will become MISSING.
