# Phase 6 — Extensions beyond the original spec

Requested by the owner on 2026-11-20 ("ทำทั้งหมดเลย") after the Phase 0–5 spec was finished. Each feature keeps
the existing rules: server-side authorization with current rights from the database, licence keys encrypted and
never in logs/audit/reports, additive migrations only, TDD for every task, and the full suites green before each
commit.

## 6.1 Import assets from Excel
- [x] Split `AssetsService.CreateAsync` into validate/prepare (no asset code) and save, so a trial import never
      uses up `asset_code_seq` numbers.
- [x] `AssetImportService`: read the first sheet of an .xlsx (ClosedXML), one row per asset, Thai headers; look up
      category, location, department, vendor and holder by code/name/username; accept Excel dates, `yyyy-mm-dd`
      and `dd/mm/yyyy` in either era (Buddhist years are converted); report every error per row and column;
      catch duplicate serial / government numbers in the file and against the database.
- [x] All or nothing: nothing is saved unless every row is valid; one transaction; one audit entry per asset.
- [x] `GET /assets/import/template` (header row + a sheet of valid codes) and `POST /assets/import?dryRun=`
      (multipart, ≤ 5 MB, ≤ 2,000 rows), staff only.
- [x] Web page `/assets/import`: download the template, check a file, see row errors, then import.

## 6.2 Attachments (photos and documents)
- [x] Table `asset_attachments` (metadata) with files on a volume (`Attachments:Root`), never under the web root.
- [x] Upload (staff; jpg/png/webp/pdf by content sniffing, ≤ 10 MB), list, download (staff, and the holder of the
      asset), delete (staff); audit every upload and delete.
- [x] Asset page: attachments panel with image thumbnails.

## 6.3 Sign-in with the organisation directory (LDAP / Active Directory)
- [x] `LdapAuthProvider` behind the existing `IAuthProvider`: bind as the user, optional group → role mapping,
      create the local account on first sign-in; local accounts keep working (break-glass admin).
- [x] Configuration `Ldap:*`, disabled by default; tests against an OpenLDAP container.
- [x] Review: name, e-mail and groups come only from the entry that signed in. The server is asked "Who am I?"
      (RFC 4532): a DN is read directly; Active Directory's `u:DOMAIN\name` is looked up by that sAMAccountName and
      used only if exactly one account matches. Searching by the typed name could pick another person with the same
      name (and their admin group), so `Ldap:UserFilter` is gone.
- [x] Review: a directory sign-in lasts at most `Ldap:SessionHours` (12 by default) however often it refreshes, so
      a disabled account or a removed group takes effect; the start time is carried along the refresh chain.

## 6.4 LINE notifications (removed 2026-11-30 at the owner's request)
- [x] `LINE Messaging API` push for the daily digest to users who linked a LINE user id; channel token from
      configuration; disabled by default; test double in tests; failures never block e-mail.

## 6.5 Offline stock-count scanning
- [x] The scan page keeps scans made offline (or that cannot reach the server) on the phone and sends them in
      order when back online, every 15 s while any wait, or on "ส่งตอนนี้"; a refused scan is dropped and shown.
      Decided while building: localStorage instead of IndexedDB (a few small records; works in every browser and in
      tests); no client id, because the server already answers a repeated scan with ALREADY_SCANNED and changes
      nothing; licence keys are masked before a scan is stored on the phone.
- [x] Scans carry the time they were made (`scannedAt`), clamped by the server to the round (opening time .. now).
- [x] Review L5: one AudioContext for the page, so iOS keeps beeping.
