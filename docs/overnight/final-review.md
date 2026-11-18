# Final review: Phases 2–5 (`origin/feature/phase-0-1..HEAD`, up to f1868e7)

This was an independent, read-only review. I checked the work against the whole spec
(`docs/superpowers/specs/2026-11-18-it-asset-management-design.md`, especially §12 and §13) and against the
earlier reviews in `docs/overnight/phase-*-review.md`. I did not change any code in this repository. Findings marked
**VERIFIED** were reproduced with throw-away probe tests in a scratch clone, which I then deleted.

Baseline: in that clone, `dotnet test backend/ItAsset.slnx` gave **705 passed, 0 failed**.

## Summary

| ID | Severity | Finding | Evidence |
|---|---|---|---|
| F-1 | **High** | Using "คืนเข้าคลัง" (unassign) or transfer on a loaned asset leaves the loan APPROVED for good. The loan can no longer be returned, and overdue alerts and emails go to the borrower and every staff member every day with no end | VERIFIED |
| F-2 | Medium (policy breach) | A license key typed into a repair symptom is stored, copied into every staff notification, written to `audit_logs` and printed in report #5. No redaction is done | VERIFIED |
| F-3 | Medium | `stock_count_items.raw_scan` and the scan response can still hold keys. Only the matched asset's current key is masked. The column is not re-masked when a key is set later and is not covered by `LicenseKeyMaintenance` | VERIFIED |
| F-4 | Medium | Reports cannot be used in the development setup the spec describes: the API runs on the host and points at `localhost:8081`, but report-service publishes no port and the compose file has no API service. No test runs API → real report-service | Code/config reading |
| F-5 | Medium | Phase 5 M2 (report #6 prints a blank 20pt row for every FOUND item) and M3 (opening a round while an asset is being disposed can leave the disposed asset in the round, and closing marks it MISSING) are still open | Code reading (M2 was verified in the Phase 5 review) |
| F-6 | Medium | There is no `/settings` endpoint and no admin settings page (spec §5, §7). The alert thresholds can only be changed in SQL. `alert.daily_run_time` and `alert.email_recipients_role` are ignored | Code reading |
| F-7 | Medium | Phase 1 write endpoints still trust the role in the token: asset create/update, `PUT /assets/{id}/license-key` and master data. A deactivated or demoted staff member keeps write access for up to 15 minutes | Code reading (P2-04) |
| F-8 | Medium | Missing tests required by spec §12: audit rows for the loan, repair, movement and disposal flows; the stock-count license-key test is still vacuous (Phase 5 M1); no open-vs-dispose race test | Code reading |
| F-9 | Low | Stock-count audit rows can be wrong under races: close audits items that a racing scan already made FOUND; disposal audits every id it selected rather than the rows it actually deleted; the scan audit is saved outside the update's transaction | Reasoned |
| F-10 | Low | Several earlier Medium items are still open and correctly rated: report JVM time zone is UTC (Phase 4 M1); no pool or `statement_timeout` (Phase 4 M2); `report_ro` can SELECT `password_hash` and plaintext `license_key` (Phase 4 M3, which is worse while `KeepPlaintextCopy=true` is the default); no catch-up for a missed 07:00 run (Phase 3 M4) | Code reading |
| F-11 | Low | Other gaps: no multi-select "print labels" from the asset list (§5); Postman collection not updated (§7, §12); no Loki logging from report-service and no Grafana panel for alert runs (§10); `QrBaseUrl` defaults to `https://localhost` with no start-up check; a HARDWARE asset accepts a license key | Code reading |

**No Critical findings.** These all held up:

- Every new endpoint re-checks the caller's current rights in the database (`StaffGuard`), and the route groups carry `Policies.Staff`.
- A USER gets the same 404 for someone else's item and for one that does not exist.
- Loan, repair and disposal actions take row locks, and assets use `xmin` concurrency.
- All five migrations are additive only: new tables, indexes and one view. There is no AddColumn, Alter, Drop or Rename.
- report-service has no `ports:` and no `EXPOSE`. It connects as a SELECT-only role, with `default_transaction_read_only` and `setReadOnly(true)`. Every report query uses `$P{}` (never `$P!{}`), and the API validates parameters against a whitelist.
- QR labels encode only `baseUrl/a/<code>`. No `.jrxml` selects `license_key`, `spec`, `notes`, `qr_raw` or `raw_scan`.

## Earlier items marked fixed

| Item | Claimed | Actual |
|---|---|---|
| 0-1 M-2: license-key reveal checks current rights | fixed | **Fixed**: `AssetsEndpoints.cs` reveal calls `guard.RequireAsync`, and `LicenseKeyStaleRightsTests` covers it |
| P2-01: cancel racing approve | fixed | **Fixed**: `LoansService.CancelAsync` uses `FOR UPDATE`, and a race test exists |
| P2 `GET movements` current-rights check | fixed | **Fixed**: `MovementsService.ListAsync:107` |
| P5 H1: stock-count changes audited | fixed | **Mostly fixed**: audit rows are written for scan, close and the disposal delete, and there is a test. The rows can be inaccurate under races (F-9) |
| P5 H2: key in `raw_scan` / scan response | fixed | **Partly fixed**: only the matched asset's current key is masked. Not done: rule (c) matching against a masked `qr_raw`, adding `raw_scan` to `LicenseKeyMaintenance`, re-masking on key update, and the NOT_FOUND `rawText`. See F-3 |
| P5 M1: vacuous test | not claimed | Still vacuous (`ScanStockCountTests.cs:145-157`). The new test covers only the plaintext `LicenseKey` branch, not the encrypted `Unprotect` branch |

**Earlier Medium items that should be High:** P2-02, which became F-1. **Earlier Low items that should be Medium:** P2-10 and Phase 3 L9 (free text not redacted), which became F-2.

---

## F-1: An asset on loan can be unassigned or transferred, which strands the loan (High, VERIFIED)

- `backend/ItAsset.Api/Modules/Movements/MovementsService.cs:36-50` (Unassign) and `:52-103` (Transfer) never check for an APPROVED loan on the asset.
- `backend/ItAsset.Api/Modules/Loans/LoansService.cs:193-196`: Return refuses unless the asset is IN_USE and the holder is the borrower.
- `backend/ItAsset.Api/Modules/Alerts/AlertScanService.cs:46-58`: every APPROVED loan past its due date raises LOAN_OVERDUE, every day.
- `frontend/src/features/assets/AssetDetailPage.tsx:154`: "คืนเข้าคลัง" is offered on any IN_USE asset, loaned ones included.

**Failure scenario.** A borrower hands the laptop back at the desk. Staff press "คืนเข้าคลัง" on the asset page instead of "รับคืน" in the loan queue. The asset becomes SPARE but the loan stays APPROVED. "รับคืน" now answers 409, and no API or UI action can close the loan except disposing of the asset. From the due date on, the borrower and every ADMIN/STAFF get a LOAN_OVERDUE notification and a digest email every day, indefinitely. A transfer to another holder has the same effect.

**Probe.** I approved a loan, unassigned the asset (200), then tried to return the loan (409); the loan was still `Approved`. I moved the clock past the due date and ran `AlertScanService`: 2 LOAN_OVERDUE notifications, the borrower's included.

**Fix.** Either refuse unassign/transfer while an APPROVED loan holds the asset (409 with a message that points to "รับคืน"), or have unassign close the loan as RETURNED with a LOAN_RETURN movement. Add a test.

## F-2: License keys in repair symptoms are copied everywhere (Medium, VERIFIED)

- `MaintenanceService.cs:72,79`: `Symptom = request.Symptom.Trim()`, and the notification text is `"แจ้งซ่อม {code}: {symptom}"`.
- `repair-history.jrxml:6`: the report selects `m.symptom`.
- `LicenseKeyText.Redact` is used only in the assets, QR and stock-count code.

**Probe.** I reported a repair with the symptom `"...\nLicense Key: ABCDE-..."`. The key appeared in the 201 response, in the stored symptom, in the other staff member's notification, and in 2 `audit_logs.after` rows (MaintenanceRecord and Notification).

The key has to be typed by a person, so the real confidentiality impact is limited. It still breaks the rule that keys never appear in audit logs or reports. **Fix:** redact `Symptom` and `Resolution` with the asset's known key (plus the label regex) before storing them.

## F-3: `raw_scan` can still hold keys (Medium, VERIFIED)

- `StockCountsService.cs:134-143`: the label regex plus the matched asset's current key.
- `:138`: NOT_FOUND returns the text masked by the label regex only.
- `AssetsService.UpdateLicenseKeyAsync:191-197` re-masks only `spec` and `qr_raw`.
- `LicenseKeyMaintenance.cs` has no reference to `StockCountItem`.

**Probe.** I scanned `"Serial Number: SNP1\nOffice ZZZZZ-..."` for an asset with no key yet: 200, and the response contained the key. I then set that key with `PUT /license-key` (200). The stored `raw_scan` still contained the key, and maintenance status and verify do not look at it.

Rule (c) (`FindAssetAsync:239`) also compares the text masked by the label regex alone with a `qr_raw` that was masked with the known key. An asset whose key was masked in `qr_raw` therefore never matches on raw text.

## F-4: Reports cannot be reached in the dev setup (Medium)

- `appsettings.Development.json`: `ReportService:BaseUrl = http://localhost:8081`.
- `docker-compose.yml`: report-service has no `ports:`, and there is no API service.

Spec §2 runs the API on the host. The result is that every report answers 503 in the documented setup (PROGRESS decision 22 says as much). `ReportsTests` use `FakeReportHandler`, so the API → report-service path, including the token and the JSON shape of `params`, is never tested end to end. **Decide:** either publish `127.0.0.1:8081:8080` (local only, like the other dev services) or add the API to compose. Then add one smoke test.

## F-5: Stock-count Medium items still open

- **Report #6 blank rows.** `stock-count-result.jrxml:41-47` still puts `printWhenExpression` on each field rather than on the band or in the SQL. An annual count where most items are FOUND prints pages of blank rows before the missing list.
- **Open racing a disposal.** `StockCountsService.OpenAsync:41-53` reads assets without a lock. A disposal that commits in between finds no committed OPEN round to delete from. The disposed asset stays PENDING and is reported MISSING at close. This contradicts §4.5 and §4.6. Fix: `FOR KEY SHARE` on the asset rows, or delete DISPOSED items before the commit.

## F-6: Settings are missing (Medium)

There is no settings endpoint or page. §4.7 says the thresholds are configurable, but they can only be set by editing `system_settings` in SQL. The run hour comes from `Alerts:RunHour` in configuration, not from `alert.daily_run_time`, and the recipients are hard-coded to ADMIN+STAFF.

## F-7: Phase 1 writes trust the role in the token (Medium, carried over as P2-04 / Decision 2)

`AssetsService.CreateAsync`, `UpdateAsync` and `UpdateLicenseKeyAsync`, and the master-data services, rely only on the token's `Policies.Staff`. A deactivated staff member can overwrite license keys or asset data for up to 15 minutes. **Fix:** call `StaffGuard` in those services, or add a token-version claim.

## F-8: Test gaps against spec §12

- Spec §12 requires an "audit log ถูกเขียน" test for each flow. Apart from stock count and reports, no new test checks `audit_logs` (loans, repair, movements, disposal and notifications all have none).
- The stock-count key-masking test at `ScanStockCountTests.cs:145` never stores anything, because the scan ends NOT_FOUND.
- There is no open-vs-dispose race test and no test of the encrypted-key `Unprotect` branch.
- Postman/manual evidence for Phases 2–5 is missing.

## F-9: Stock-count audit accuracy (Low)

- **Close.** `StockCountsService.cs:79-95` reads `pendingIds` without a lock. A scan that commits between that read and the MISSING update stays FOUND, but it is audited as PENDING→MISSING, and `missing = N` is overstated. Fix: `UPDATE ... RETURNING id`, or `SELECT ... FOR UPDATE`.
- **Disposal.** `DisposalService.cs:86-93` audits every id in `droppedIds`, even when `dropped` is smaller.
- **Scan.** `ScanAsync:157-173` has no transaction: the update commits on its own, and the audit `SaveChanges` can then fail.

## Requirement coverage, Phases 2–5

| Requirement | Status |
|---|---|
| Assign / unassign / transfer + movements (§4.2) | Done and tested. F-1 interaction with loans |
| Loans: request, approve, reject, return, cancel, overdue (§4.3) | Done and tested. Overdue link `/assets/{id}` is wrong for USER (Phase 3 L6) |
| Repairs and preventive maintenance (§4.4) | Done and tested. F-2 |
| "ของฉัน" page | Done |
| Disposal with book value, closing open work, lock (§4.5) | Done and tested. The disposal date is not checked against the purchase date (Phase 3 M2) |
| `v_asset_depreciation` (§3 rule 3) | Done and tested (first year by days, fiscal-year boundary, floor, stops at disposal). 0.01 rounding difference against C# (Phase 3 M1) |
| Alerts + daily digest (§4.7) | Done and tested. F-6; no catch-up run; SMTP has no TLS or auth |
| report-service + 8 reports, PDF/XLSX, #8 PDF only, Thai font, 503/30 s, EXPORT audit (§9) | Done; JUnit covers all 8 `.jrxml`. Sarabun replaces TH Sarabun New. F-4, F-5; times in UTC |
| Dashboard (§9) | Done and tested |
| Stock count: open, scan, close, one open round, mobile scan, report (§4.6) | Done and tested. F-3, F-5, F-9 |
| Settings page/API (§5, §7) | **Missing** (F-6) |
| Asset list multi-select → labels (§5) | **Missing** (labels only from the Reports page) |
| Postman (§7, §12); report-service → Loki and alert-run Grafana panel (§10) | **Missing** |
