# รีวิวอิสระรอบสุดท้าย (opus) — origin/feature/phase-0-1..784abd1

ผล: **ไม่พบ Critical/High** (ตรวจ authorization ทุก endpoint, migration additive, report-service isolation, license key ไม่รั่วในเส้นทางที่ตรวจ, ไม่มี secret จริงใน repo). F-1, F-2, F-3(ส่วนใหญ่), F-4, F-5, F-7, F-11 ยืนยันว่าแก้แล้ว

## Medium
1. `report_ro` มี SELECT ทุกตาราง (docker/postgres/init/01-report-role.sql:9) → อ่าน password_hash, token_hash, audit_logs, assets.license_key (plaintext, KeepPlaintextCopy=true) ได้ — ควรใช้ column-level grant หรือ view
2. Settings ทำบางส่วน: มีเฉพาะ alertThresholdsDays; เวลารัน (`Alerts:RunHour`) และผู้รับอีเมล (ADMIN+STAFF ฮาร์ดโค้ด) ยังไม่มาจาก `alert.daily_run_time` / `alert.email_recipients_role`
3. Postman/OpenAPI ไม่มี loan-requests, stock-counts, reports (ห้ามแก้ใน run นี้ — ดู OWNER-CHECKLIST)

## Low
1. close รอบตรวจนับอาจ audit ผลผิดเมื่อมีสแกนแทรก (StockCountsService.cs:82-98)
2. Disposal audit แถวที่ไม่ได้ลบจริง (DisposalService.cs:86-93)
3. audit ของ scan ไม่อยู่ใน transaction เดียวกับ update (StockCountsService.cs:160-176)
4. จับคู่ข้อความดิบไม่ได้เมื่อ qr_raw ถูก mask ด้วย key ของ asset (rule c)
5. ตั้ง key ภายหลังไม่ mask symptom/resolution/notifications.message/audit เก่า; pattern label จับเฉพาะต้นบรรทัด
6. ลิงก์แจ้งเตือนเกินกำหนดชี้ /assets/{id} ซึ่งเป็นหน้า staff
7. POST /maintenance คืน DTO ฝั่ง staff ให้ USER
8. /me/assets ไม่ตรวจสิทธิ์ปัจจุบันจาก DB (ผู้ใช้ที่ถูกปิดยังเห็นได้ ≤15 นาที)
9. วันที่จำหน่ายไม่ถูกตรวจเทียบวันซื้อ
10. DailyAlertWorker: ไม่มี catch-up, ส่งอีเมลก่อน SaveChanges, หลายอินสแตนซ์ชน unique index, SMTP ไม่มี TLS/login
11. report-service ไม่มี pool/statement_timeout, JVM UTC; QrBaseUrl default localhost; จำหน่ายไม่เขียน movement; dashboard โหลด depreciation ทั้งหมดเข้าหน่วยความจำ
12. ช่องว่างเทสต์: mask ด้วย key แบบ encrypted, audit ของ approve/return/repair start-resolve/stock-count close, ไม่มีเทสต์ API→report-service จริง

## requirement ที่ยังขาด/ทำบางส่วน
- Postman/OpenAPI Phase 2–5; settings `alert.daily_run_time`, `alert.email_recipients_role`; SMTP TLS/login สำหรับ production; หน้า "จำหน่าย" แยก (ตอนนี้เป็น dialog); ฟอนต์ TH Sarabun New (ใช้ Sarabun)
