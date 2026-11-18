# เฟส 3: วงจรชีวิต (จำหน่าย, ค่าเสื่อมราคา, แจ้งเตือน + อีเมล) — Implementation Plan

> **For agentic workers:** ใช้ superpowers:executing-plans ทำทีละ task ด้วย TDD ติ๊ก checkbox ใน commit ที่ทำ task นั้นเสร็จ

**Goal:** จำหน่ายทรัพย์สิน (ล็อกแก้ไข), view ค่าเสื่อมราคา `v_asset_depreciation`, แจ้งเตือนในระบบ + อีเมลสรุปรายวัน (MailHog)

**Spec:** §3 (disposals, notifications, system_settings, กฎข้อ 3), §4.5, §4.7, §6, §7 — ใช้ Global Constraints เดิมของเฟส 2 (StaffGuard, Messages, PagedResult, DomainException, migration additive, เวลาไทยผ่าน `BangkokTime`)

## การตัดสินใจ (อนุรักษ์นิยม)
- ค่าเสื่อมสะสมแบบ **รายวัน** ต่อปีงบประมาณ: อัตรา/ปี = (ราคา−1)/อายุใช้งาน; ปีงบ = 1 ต.ค.–30 ก.ย.; วันแรก = `purchase_date` (นับรวม); ตัดที่ `disposed_at`; มูลค่าตามบัญชีต่ำสุด 1 บาท; ราคา ≤ 1 หรือไม่มี `purchase_date`/ราคา → ไม่คิด
- view คืน 1 แถวต่อ (asset, ปีงบ) ไม่ผูกกับ "วันนี้" (เทสต์ได้, Jasper ใช้ร่วมได้); API คำนวณ ณ วันที่ขอโดย prorate แถวปีงบที่กำลังดำเนินอยู่ตามจำนวนวัน
- จำหน่าย: ปิดคำขอยืมที่ค้าง (PENDING/APPROVED ที่ผูก asset) และงานซ่อมที่ค้างเป็น CANCELLED, ล้างผู้ถือ, สถานะ DISPOSED; ไม่เก็บ/ไม่คืน license key ใน disposal
- แจ้งเตือน: ผู้รับ Staff+Admin ที่ active; LOAN_OVERDUE รวมผู้ยืม; อีเมลส่งผ่าน `IEmailSender` (SMTP → MailHog เท่านั้นในเครื่องพัฒนา; เทสต์ใช้ test double)

## Task 1: ค่าเสื่อมราคา (view + endpoint)
- [x] เทสต์ล้ม (integration บน view): ปีแรกตามวัน, ข้ามปีงบ, floor 1 บาท, ราคา ≤1 ไม่คิด, หยุดเมื่อจำหน่าย
- [x] migration `Depreciation` (CREATE VIEW เท่านั้น), keyless entity `DepreciationRow`
- [x] `GET /assets/{id}/depreciation` (Staff): schedule + มูลค่าตามบัญชีวันนี้ (ไม่มีราคา → null) ; USER → 403
- [x] commit `feat(depreciation): add v_asset_depreciation and the depreciation endpoint`

## Task 2: จำหน่าย
- [x] เทสต์ล้ม: dispose → DISPOSED, ล้างผู้ถือ, disposal 1:1 (book value ณ วันจำหน่าย), ปิดคำขอยืม/งานซ่อมค้าง; จำหน่ายซ้ำ 409; method ผิด/เหตุผลว่าง/วันที่อนาคต 400; USER/สิทธิ์ถูกถอน 403; asset ที่จำหน่ายแล้วแก้/โอนไม่ได้ (เดิม); แจ้งซ่อมไม่ได้
- [x] ตาราง `disposals` + migration, `DisposalService`, `POST /assets/{id}/dispose`
- [x] commit `feat(disposal): dispose assets and lock them`

## Task 3: การแจ้งเตือนในระบบ
- [x] เทสต์ล้ม: `GET /notifications` (ของตนเท่านั้น, แบ่งหน้า), `POST /notifications/{id}/read` (ของคนอื่น 404), `read-all`, unread count
- [x] ตาราง `notifications` (unique `user_id`+`dedup_key`) + endpoints
- [x] event: ยื่นคำขอยืม → LOAN_REQUESTED, แจ้งซ่อม → REPAIR_REPORTED (ถึง Staff/Admin), อนุมัติ/ปฏิเสธ → REQUEST_DECIDED (ถึงผู้ขอ)
- [x] commit `feat(notifications): in-app notifications and event hooks`

## Task 4: งานแจ้งเตือนรายวัน + ตั้งค่า
- [x] ตาราง `system_settings`, ค่าเริ่ม `alert.thresholds_days=[90,30,7]`
- [x] เทสต์ล้ม: warranty/license/maintenance ที่เหลือ ≤ เกณฑ์ → สร้างแจ้งเตือน, รันซ้ำไม่ซ้ำ (dedup), LOAN_OVERDUE วันละครั้งถึงผู้ยืมและ staff, DISPOSED ไม่แจ้ง
- [x] `AlertScanService` (เรียกได้จากเทสต์ด้วย `TimeProvider`) + `DailyAlertWorker` (07:00 เวลาไทย)
- [x] commit `feat(alerts): daily expiry, maintenance and overdue scan`

## Task 5: อีเมลสรุป
- [x] เทสต์ล้ม: 1 ฉบับต่อผู้รับต่อวันเมื่อมีรายการใหม่, ไม่มี → ไม่ส่ง, ส่งล้มเหลว → ไม่ทำเครื่องหมายว่าส่งและลองรอบหน้า
- [x] `IEmailSender` + SMTP implementation + MailHog ใน docker-compose
- [x] commit `feat(alerts): daily digest email`

## Task 6: Frontend
- [x] dialog จำหน่าย + แผงค่าเสื่อมในหน้า asset, กระดิ่งแจ้งเตือน + หน้ารายการ — เทสต์ Vitest
- [x] commit `feat(web): disposal, depreciation and notifications`

## Task 7: ตรวจปิดเฟส (phase gate)
- [ ] รัน suites ทั้งหมด + build + lint, รีวิวอิสระ opus → `docs/overnight/phase-3-review.md`, แก้ Critical/High, บันทึก "Phase 3 complete"
