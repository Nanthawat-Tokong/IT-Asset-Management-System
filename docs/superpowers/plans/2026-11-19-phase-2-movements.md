# เฟส 2: ความเคลื่อนไหวของทรัพย์สิน — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (หรือ subagent-driven-development) ทำทีละ task ตามลำดับ ใช้ TDD (เขียนเทสต์ที่ล้มก่อน → เห็นล้ม → เขียนโค้ด → เห็นผ่าน) ติ๊ก checkbox ใน commit ที่ทำ task นั้นเสร็จ

**Goal:** มอบหมาย/คืนเข้าคลัง/โอนย้าย, ยืม-คืน (คำขอ → อนุมัติ → รับคืน), แจ้งซ่อม/บำรุงรักษา และหน้า "ของฉัน" (ผู้ใช้ทั่วไปยื่นคำขอยืม แจ้งซ่อมของที่ตนถือ ติดตามสถานะ)

**Spec:** `docs/superpowers/specs/2026-11-18-it-asset-management-design.md` §3 (asset_movements, loan_requests, maintenance_records), §4.2–4.4, §5, §6, §7 — ต่อยอดจาก `2026-11-18-phase-0-1-foundation-and-core.md` (Global Constraints และตาราง `Messages` ใช้ต่อทั้งหมด)

## Global Constraints (เพิ่มจากเฟส 0–1)

- ใช้รูปแบบเดิม: `ApiFactory` + `TestData` + `[Collection(ApiCollection.Name)]` ในเทสต์, `Messages` สำหรับข้อความ, `PagedResult`/`PageQuery`/`ToPagedResultAsync` สำหรับรายการ, `DomainException` (409) / `NotFoundException` / `ValidationFailedException` / `ForbiddenException`, `WithValidation<T>()`, `.WithTags(...)`; frontend ใช้ `createCrudHooks` และ `apiFetch`
- **สิทธิ์ตรวจฝั่งเซิร์ฟเวอร์ทุก endpoint ด้วยสิทธิ์ปัจจุบันจากฐานข้อมูล** (ผู้ใช้ยัง active, role ปัจจุบัน, ไม่ติด `MustChangePassword`) ไม่เชื่อ role ใน token อย่างเดียว — action เขียนของ STAFF ใช้ `StaffGuard` (Task 1) ส่วน USER เข้าถึงเฉพาะของตน (คืน 404 เหมือนกันทั้ง "ไม่ใช่ของฉัน" และ "ไม่มีอยู่")
- การเปลี่ยนสถานะ/ผู้ถือ/สถานที่/หน่วยงานของ asset ทำผ่าน action เท่านั้น: เขียน movement/record + อัปเดต asset ใน **transaction เดียว** (`SaveChanges` ครั้งเดียว) และใช้ `xmin` (RowVersion) ที่โหลดมาเป็น concurrency token → ชนกัน = 409 `ConcurrencyConflict`
- asset `DISPOSED` ถูกล็อก: ทุก action ตอบ `AssetDisposedLocked`
- Migration ต้อง **additive เท่านั้น** (สร้างตารางใหม่ ไม่แก้/ลบคอลัมน์หรือตารางเดิม); FK ทุกตัว `ON DELETE RESTRICT`; enum เป็น text UPPER_SNAKE (ลงทะเบียนใน `AppDbContext.ConfigureConventions`)
- ห้ามใส่ license key ใน movement/maintenance/loan, audit log, response ของ endpoint ใหม่ (ไม่คืนฟิลด์ license key ที่ใดเลย)
- ผู้ใช้ทั่วไปเห็นเฉพาะฟิลด์ปลอดภัย (ไม่เห็น `qrRaw`, `notes`, ราคา, license) — ใช้ DTO แยกสำหรับ `/me/*`
- เวลา "วันนี้" ใช้ `BangkokTime.Today(TimeProvider)`; ห้าม `DateTime.UtcNow`
- แจ้งเตือนในระบบ (กระดิ่ง/LOAN_REQUESTED/REPAIR_REPORTED/REQUEST_DECIDED) **ยังไม่ทำ** — ตาราง notifications อยู่เฟส 3; เฟสนี้ staff เห็นคำขอ/งานใหม่ผ่านหน้าคิว

### ข้อความมาตรฐานที่เพิ่มใน `Messages.cs`

| ค่าคงที่ | สถานะ | `detail` |
|---|---|---|
| `InvalidAssetState` | 409 | สถานะของทรัพย์สินไม่อนุญาตให้ทำรายการนี้ |
| `InvalidRequestState` | 409 | สถานะของรายการนี้ไม่อนุญาตให้ทำรายการนี้ |
| `HolderRequired` | 400 (field `toHolderId`) | กรุณาเลือกผู้ถือ |
| `NothingChanged` | 409 | ไม่มีการเปลี่ยนแปลง |
| `AssetNotAvailable` | 409 | ทรัพย์สินที่เลือกไม่พร้อมให้ยืม (ต้องเป็นสถานะสำรองและตรงประเภทที่ขอ) |
| `NotHoldingAsset` | 404 | `Messages.NotFound` (ไม่เปิดเผยว่ามีหรือไม่) |

## แผนที่กฎสถานะ (อ้างอิงทุก task)

| Action | asset ก่อน | asset หลัง | movement |
|---|---|---|---|
| assign | SPARE (ไม่มีผู้ถือ) | IN_USE + ผู้ถือ | ASSIGN |
| unassign | IN_USE (มีผู้ถือ) | SPARE, ล้างผู้ถือ | UNASSIGN |
| transfer | SPARE/IN_USE | สถานะเดิม, เปลี่ยน location/department/holder | TRANSFER |
| loan approve | SPARE, ประเภทตรงคำขอ | IN_USE, holder=ผู้ขอ | LOAN_OUT |
| loan return | IN_USE (ของคำขอนั้น) | SPARE, ล้างผู้ถือ | LOAN_RETURN |
| repair start | SPARE/IN_USE | REPAIR (เก็บ `status_before_repair`) | — |
| repair resolve/cancel | REPAIR | `status_before_repair` | — |

## File Structure

```
backend/ItAsset.Api/
  Infrastructure/Auth/StaffGuard.cs                 ตรวจสิทธิ์ STAFF/ADMIN ปัจจุบันจาก DB
  Modules/Movements/   AssetMovement.cs, MovementType.cs, MovementConfiguration.cs, MovementsService.cs,
                       MovementDtos.cs, MovementValidators.cs, MovementsEndpoints.cs
  Modules/Loans/       LoanRequest.cs, LoanStatus.cs, LoanConfiguration.cs, LoansService.cs,
                       LoanDtos.cs, LoanValidators.cs, LoansEndpoints.cs
  Modules/Maintenance/ MaintenanceRecord.cs, MaintenanceKind.cs, MaintenanceStatus.cs, MaintenanceConfiguration.cs,
                       MaintenanceService.cs, MaintenanceDtos.cs, MaintenanceValidators.cs, MaintenanceEndpoints.cs
  Modules/Me/          MeEndpoints.cs (เพิ่ม /me/requests, /me/maintenance)
backend/ItAsset.Api.Tests/{Movements,Loans,Maintenance,Me}/...Tests.cs
frontend/src/features/movements/  api.ts, MovementsTab.tsx, AssetActionDialogs.tsx
frontend/src/features/loans/      api.ts, LoanQueuePage.tsx, LoanRequestForm.tsx, ApproveLoanDialog.tsx
frontend/src/features/maintenance/ api.ts, MaintenanceQueuePage.tsx, MaintenanceTab.tsx, ReportRepairForm.tsx
frontend/src/features/me/         MyAssetsPage.tsx (ขยาย), MyRequestsPanel.tsx
```

---

## Task 1: โครงข้อมูล + migration + StaffGuard

**Files:** Create: `Infrastructure/Auth/StaffGuard.cs`, entities/enums/configurations ของ 3 โมดูล, migration `Movements`; Modify: `AppDbContext.cs`, `Messages.cs`

**Interfaces:**
- Produces: `AssetMovement`, `LoanRequest`, `MaintenanceRecord` (+ enum), `StaffGuard.RequireAsync(ct)` → คืน `User` ปัจจุบันหรือ throw `ForbiddenException`

- [x] เขียนเทสต์ `StaffGuardTests`: STAFF active ผ่าน; USER, ผู้ใช้ปิดใช้งาน, ผู้ถูกลดบทบาทที่ token ยังเป็น STAFF, `MustChangePassword=true` → 403 (ดูรูปแบบเดิมที่ `Users/UserAdminAuthorizationTests.cs`) — ครอบคลุมใน `Assets/LicenseKeyStaleRightsTests.cs` (ปิดใช้งาน, ลดบทบาท) แล้ว; กรณี `MustChangePassword` จะครอบคลุมใน Task 10
- [x] เขียนเทสต์ migration: schema มีตาราง `asset_movements`, `loan_requests`, `maintenance_records` และตารางเดิมไม่เปลี่ยน
- [x] สร้าง entity/enum/configuration (index ที่ `asset_id`, `status`, `requester_id`), ลงทะเบียน DbSet + `StoreAsUpperSnake`, สร้าง migration ด้วย `dotnet ef` (ตรวจว่า Up มีแต่ `CreateTable`/`CreateIndex`)
- [x] `StaffGuard` เสร็จแล้ว (commit แยก `fix(auth)`); `Messages` จะเพิ่มพร้อม Task 2 ที่เริ่มใช้, เขียน `StaffGuard` → เทสต์ผ่าน, รันชุดทดสอบทั้งหมด
- [x] commit `feat(movements): add movement, loan and maintenance tables and a current-rights staff guard`

## Task 2: มอบหมาย / คืนเข้าคลัง (assign, unassign)

**Interfaces:** `POST /assets/{id}/assign {holderId, note?}`, `POST /assets/{id}/unassign {note?}` (Staff) → คืน `AssetDetailDto`

- [x] เทสต์ล้ม: assign SPARE→IN_USE + ผู้ถือ + movement ASSIGN (`from/to` ถูกต้อง, `performedBy` = ผู้ทำ); assign asset ที่ไม่ใช่ SPARE → 409 `InvalidAssetState`; holder ไม่มี/ปิดใช้งาน → 400; asset DISPOSED → 409 `AssetDisposedLocked`; USER → 403; ผู้ทำที่ถูกลดบทบาท → 403; unassign IN_USE→SPARE ล้างผู้ถือ + movement UNASSIGN; unassign SPARE → 409
- [x] เทสต์ concurrency: assign พร้อมกัน 2 คำขอ → สำเร็จ 1 อีกอัน 409; movement เขียนเพียง 1 แถว
- [x] เขียน `MovementsService` + endpoints + validators (note ≤ 500) → เทสต์ผ่าน; audit log มีการเปลี่ยนของ asset
- [x] commit `feat(movements): assign and unassign assets with a movement history`

## Task 3: โอนย้าย (transfer) + ประวัติความเคลื่อนไหว

**Interfaces:** `POST /assets/{id}/transfer {toLocationId?, toDepartmentId?, toHolderId?, note?}`, `GET /assets/{id}/movements` (Staff, แบ่งหน้า, ใหม่ก่อน)

- [x] เทสต์ล้ม: transfer เปลี่ยน location/department/holder โดยสถานะคงเดิม และบันทึก from/to ครบ; ไม่ส่งค่าใดเลยหรือส่งค่าเดิมทั้งหมด → 409 `NothingChanged`; location/department/holder ไม่ใช้งาน → 400; asset REPAIR → โอนได้? **ไม่ได้** (409 `InvalidAssetState` — ตัดสินใจอนุรักษ์นิยม, ดู Decisions); `GET movements` เรียงใหม่→เก่า แบ่งหน้า, USER → 403
- [x] เขียน service/endpoint/validator → เทสต์ผ่าน
- [x] commit `feat(movements): transfer assets and list their movement history`

## Task 4: คำขอยืม — ยื่น/ยกเลิก/ดูของฉัน

**Interfaces:** `POST /loan-requests {categoryId, purpose, startDate, dueDate}` (ทุกบทบาทที่ล็อกอิน), `POST /loan-requests/{id}/cancel` (เจ้าของคำขอ, ขณะ PENDING), `GET /me/requests` (ของฉัน, แบ่งหน้า), DTO ปลอดภัยสำหรับ USER

- [x] เทสต์ล้ม: ยื่นสำเร็จ → PENDING; `dueDate` < `startDate` → 400; `startDate` ก่อนวันนี้ (เวลาไทย, ใช้ `TestClock`) → 400; ประเภทที่ปิดใช้งาน/ไม่ใช่ HARDWARE → 400; purpose ว่าง/ยาวเกิน → 400; ผู้ยื่นที่ถูกปิดใช้งานด้วย token เก่า → 403 (ตรวจสิทธิ์ปัจจุบัน); cancel ของคนอื่น → 404; cancel ที่ไม่ใช่ PENDING → 409; `/me/requests` เห็นเฉพาะของตน
- [x] เขียน `LoansService` (ส่วนผู้ขอ) + endpoint + validators → เทสต์ผ่าน
- [x] commit `feat(loans): let users request, cancel and track loans`

## Task 5: คำขอยืม — คิวของเจ้าหน้าที่, อนุมัติ, ปฏิเสธ

**Interfaces:** `GET /loan-requests?status=&page=` (Staff), `POST /loan-requests/{id}/approve {assetId, note?}`, `POST /loan-requests/{id}/reject {note}` (เหตุผลบังคับ)

- [x] เทสต์ล้ม: approve → คำขอ APPROVED + `decidedBy/At`, asset IN_USE + ผู้ถือ=ผู้ขอ + movement LOAN_OUT (`loan_request_id`); asset ไม่ SPARE หรือคนละประเภท → 409 `AssetNotAvailable`; asset DISPOSED → 409; คำขอไม่ใช่ PENDING → 409 `InvalidRequestState`; ผู้ขอถูกปิดใช้งานแล้ว → 409; reject ต้องมี note, → REJECTED; USER → 403; อนุมัติ 2 คำขอด้วย asset เดียวพร้อมกัน → สำเร็จ 1
- [x] เขียน service/endpoint → เทสต์ผ่าน
- [x] commit `feat(loans): approve or reject loan requests from a staff queue`

## Task 6: รับคืน

**Interfaces:** `POST /loan-requests/{id}/return {note?}` (Staff)

- [x] เทสต์ล้ม: return คำขอ APPROVED → RETURNED + `returnedAt`, asset SPARE + ล้างผู้ถือ + movement LOAN_RETURN; คำขอไม่ใช่ APPROVED → 409; asset ถูกย้ายผู้ถือไปแล้วนอกคำขอ (holder ≠ ผู้ยืม) → 409 `InvalidAssetState` (ไม่เขียนทับ); asset อยู่ REPAIR ระหว่างยืม → คืนได้แต่คงสถานะ REPAIR และล้างผู้ถือ? **ไม่ทำ** ให้ 409 (ดู Decisions)
- [x] เขียน service/endpoint → เทสต์ผ่าน
- [x] commit `feat(loans): record loan returns`

## Task 7: แจ้งซ่อม (report) + รายการ

**Interfaces:** `POST /maintenance {assetId, symptom}` (REPAIR; ผู้ถือ asset หรือ Staff), `GET /maintenance?status=&page=` (Staff), `GET /assets/{id}/maintenance` (Staff), `GET /me/maintenance` (ของที่ฉันแจ้ง)

- [x] เทสต์ล้ม: USER แจ้งซ่อมของที่ตนถือ → OPEN; ของคนอื่น/ไม่มีอยู่ → 404 เหมือนกัน; Staff แจ้งชิ้นใดก็ได้; asset DISPOSED → 409; แจ้งซ้ำขณะมีงาน OPEN/IN_PROGRESS/SENT_TO_VENDOR ของ asset เดียวกัน → 409 (`Duplicate`); symptom ว่าง → 400; `/me/maintenance` ไม่รั่วฟิลด์ภายใน (cost, vendorTicketNo ของงานอื่น)
- [x] เขียน `MaintenanceService` (ส่วนแจ้ง/รายการ) + endpoints → เทสต์ผ่าน
- [x] commit `feat(maintenance): report repairs and list maintenance records`

## Task 8: วงจรงานซ่อม (start, send-to-vendor, resolve, cancel)

**Interfaces:** `POST /maintenance/{id}/start`, `/send-to-vendor {vendorTicketNo}`, `/resolve {resolution, cost?}`, `/cancel {note?}` (Staff)

- [x] เทสต์ล้ม: start → IN_PROGRESS, `assignedTo`=ผู้รับงาน, asset REPAIR + `status_before_repair`; start ที่ asset อยู่ REPAIR แล้ว (งานอื่น) → 409; send-to-vendor ต้อง IN_PROGRESS และ asset อยู่ในประกัน (`warrantyEnd >= วันนี้`) มิฉะนั้น 409; vendorTicketNo บังคับ; resolve จาก IN_PROGRESS/SENT_TO_VENDOR → RESOLVED, `resolvedAt`, cost ≥ 0, asset กลับ `status_before_repair` (ล้าง field นั้น); cancel จาก OPEN/IN_PROGRESS/SENT_TO_VENDOR → CANCELLED และคืนสถานะ asset ถ้าเคยเข้า REPAIR; เปลี่ยนสถานะย้อนกลับ/ข้ามขั้น → 409 `InvalidRequestState`; asset ที่ผู้ถือเปลี่ยนระหว่างซ่อมยังคงผู้ถือเดิม
- [x] เขียน service/endpoints → เทสต์ผ่าน
- [x] commit `feat(maintenance): run repairs from start to resolution`

## Task 9: บำรุงรักษาเชิงป้องกัน (PREVENTIVE)

**Interfaces:** `POST /maintenance/preventive {assetId, performedOn, note?, cost?}` (Staff)

- [x] เทสต์ล้ม: บันทึกเป็น RESOLVED ทันที (kind PREVENTIVE), `next_maintenance_date` = `performedOn` + `maintenance_interval_months` ของประเภท; ประเภทไม่กำหนดช่วง → ไม่ตั้ง next และคืนสำเร็จ; `performedOn` อนาคต → 400; ไม่เปลี่ยนสถานะ asset; asset DISPOSED → 409
- [x] เขียน service/endpoint → เทสต์ผ่าน
- [x] commit `feat(maintenance): record preventive maintenance and schedule the next one`

## Task 10: ทบทวนสิทธิ์ข้าม endpoint ของเฟส 2 (เทสต์ตารางสิทธิ์)

> ผลจริง: พบช่องโหว่ 1 จุด — `GET /assets/{id}/movements` ไม่ตรวจสิทธิ์ปัจจุบันจาก DB (เชื่อ role ใน token) แก้โดยเรียก `StaffGuard` ใน `MovementsService.ListAsync`; ทดสอบ `MustChangePassword` ครบ

- [x] เขียนเทสต์แบบ theory ไล่ทุก endpoint ใหม่ × (ไม่ล็อกอิน=401, USER, STAFF, ADMIN, STAFF ที่ถูกลดเป็น USER ด้วย token เก่า, ผู้ใช้ปิดใช้งานด้วย token เก่า) ตามตาราง spec §6
- [x] แก้ช่องโหว่ที่พบ (ถ้ามี) → ผ่านทั้งหมด
- [x] commit `test(authz): cover every phase 2 endpoint against the role table and stale tokens`

## Task 11: Frontend — แท็บความเคลื่อนไหวและปุ่ม action บนหน้าทรัพย์สิน

**Interfaces:** hooks ใน `features/movements/api.ts` (`useMovements`, `useAssign`, `useUnassign`, `useTransfer`), ปุ่ม/Dialog บน `AssetDetailPage` (เห็นเฉพาะ STAFF/ADMIN, ซ่อนเมื่อ DISPOSED)

- [x] เทสต์ (Vitest + Testing Library) ล้ม: แท็บแสดงประวัติ; กด "มอบหมาย" เลือกผู้ถือ (ใช้ `UserPicker`) แล้วเรียก API; ปุ่มที่ไม่ตรงสถานะถูกซ่อน (SPARE: มอบหมาย/โอนย้าย, IN_USE: คืนเข้าคลัง/โอนย้าย); 409 แสดงข้อความไทยจาก ProblemDetails; หลังสำเร็จ invalidate query ของ asset
- [x] เขียน component → เทสต์ผ่าน, `npm run build` + `npm run lint`
- [x] commit `feat(web): assign, unassign and transfer assets and show their history`

## Task 12: Frontend — คิวคำขอยืมและคิวงานซ่อม (Staff)

- [x] เทสต์ล้ม: `LoanQueuePage` กรองสถานะ, อนุมัติเลือกเครื่อง SPARE ในประเภทที่ขอ (ค้นด้วย `/assets?status=SPARE&categoryId=`), ปฏิเสธต้องกรอกเหตุผล, รับคืน; `MaintenanceQueuePage` ปุ่มตามสถานะ (รับงาน / ส่งผู้ขาย แสดงเบอร์ Service Desk + สัญญาเมื่ออยู่ในประกัน / เสร็จสิ้น + ค่าใช้จ่าย / ยกเลิก)
- [x] เพิ่ม route (`RequireRole STAFF`) และเมนู "คำขอยืม", "งานซ่อม" ใน `nav.ts` (+ เทสต์ `visibleNav`) → ผ่าน
- [x] commit `feat(web): staff queues for loan requests and maintenance`

## Task 12b: แท็บ "ซ่อม" บนรายละเอียดทรัพย์สิน + แจ้งซ่อม/บำรุงรักษาเชิงป้องกันโดยเจ้าหน้าที่

- [x] เทสต์ล้ม: แท็บแสดงงานซ่อมของ asset นั้น; ปุ่ม "แจ้งซ่อม" (ส่ง `POST /maintenance`) และ "บันทึกบำรุงรักษา" (`POST /maintenance/preventive`, วันที่ไม่เกินวันนี้) แสดงข้อความ 409 จากเซิร์ฟเวอร์
- [x] เขียน component → ผ่าน, build + lint
- [x] commit `feat(web): maintenance tab, repair report and preventive maintenance on the asset page`

## Task 13: Frontend — หน้า "ของฉัน" (ทุกบทบาท)

- [x] เทสต์ล้ม: แสดงทรัพย์สินที่ถือ (มือถือเป็นหลัก) พร้อมปุ่ม "แจ้งซ่อม" ต่อชิ้น; ฟอร์ม "ขอยืม" (ประเภท, วัตถุประสงค์, วันยืม/คืน — ตรวจ due ≥ start ด้วย Zod); แผง "คำขอของฉัน" แสดงสถานะ PENDING/APPROVED/REJECTED/RETURNED/CANCELLED (ข้อความเหตุผลที่ปฏิเสธ) พร้อมปุ่มยกเลิกขณะ PENDING; แผง "งานซ่อมที่ฉันแจ้ง" แสดงสถานะ
- [x] เขียน component ใช้ hooks จาก `/me/*` และ `/loan-requests`, `/maintenance` → ผ่าน
- [x] commit `feat(web): let users request loans, report repairs and follow their status from My assets`

## Task 14: ปิดเฟส — ตรวจทั้งระบบ

- [ ] รันชุดทดสอบ backend ทั้งหมด + frontend (`npm run test -- --run`, `build`, `lint`) ต้องผ่านทั้งหมด
- [ ] ทดสอบ migration กับฐานที่มีข้อมูลเฟส 1 (ไม่ทำให้ข้อมูลเดิมหาย — มีเทสต์ใน Task 1 อยู่แล้ว ตรวจซ้ำ)
- [ ] จดสิ่งที่ต้องอัปเดตใน `README.md` และ `docs/postman/` ลง `docs/overnight/PROGRESS.md` (ห้ามแก้ไฟล์เหล่านั้นในงานข้ามคืน)
- [ ] commit `chore(phase-2): final verification`

## Decisions to confirm (ตัดสินใจแบบอนุรักษ์นิยมไว้ก่อน)

1. ทรัพย์สินสถานะ REPAIR โอนย้าย/มอบหมาย/คืนเข้าคลังไม่ได้ (409) จนกว่างานซ่อมจบ
2. รับคืนยืมได้เฉพาะเมื่อ asset ยังเป็น IN_USE และผู้ถือคือผู้ยืม มิฉะนั้น 409 ให้เจ้าหน้าที่แก้ผ่านงานซ่อม/โอนย้ายก่อน
3. คำขอยืมใหม่ที่ `startDate` ย้อนหลังไม่ได้; ยื่นได้ทุกบทบาท
4. ยังไม่มีแจ้งเตือนในระบบ/อีเมล (เฟส 3) และยังไม่แจ้งเตือนเลยกำหนดคืน
5. แจ้งซ่อมซ้ำขณะยังมีงานค้างของ asset เดียวกันไม่ได้
6. ส่งผู้ขายได้เฉพาะ asset ที่ยังอยู่ในประกัน
