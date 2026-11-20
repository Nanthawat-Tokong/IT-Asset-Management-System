# รายการที่ต้องให้คนตรวจ/ตัดสินใจ (OWNER-CHECKLIST)

เอกสารนี้รวมสิ่งที่ระบบอัตโนมัติตรวจเองไม่ได้ ต้องให้เจ้าของระบบหรือผู้เกี่ยวข้องทำ

## ตรวจกับของจริง
- [ ] **กล้องโทรศัพท์จริง** — เปิดหน้าสแกนตรวจนับ (`/stock-counts/.../scan`) บน iOS Safari และ Android Chrome: ขอสิทธิ์กล้องได้ สแกนได้ เสียง/สั่นทำงาน (ผู้รีวิวเตือนว่า iOS อาจหยุดเสียงเพราะสร้าง `AudioContext` ซ้ำทุกครั้ง — Low L5)
- [ ] **ตัวอย่าง QR ของผู้ขายเพิ่มเติม** — ลองสแกนสติกเกอร์จริงจากหลายยี่ห้อ ถ้าอ่านไม่ได้ระบบจะแสดงข้อความดิบให้เจ้าหน้าที่จับคู่เอง; ส่งตัวอย่างที่ parse ไม่ได้มาเพื่อเพิ่มกฎ
- [ ] **SMTP ขององค์กร** — รองรับ TLS/ล็อกอินแล้วผ่านค่า `Smtp__EnableSsl`, `Smtp__Username`, `Smtp__Password` (ใส่รหัสผ่านผ่าน environment/secret เท่านั้น) — ต้องตั้ง `Smtp__Host/Port/From` ให้ตรงกับเซิร์ฟเวอร์ขององค์กรและทดสอบกับกล่องจดหมายจริงหนึ่งครั้ง
- [ ] **Postman** — ยังไม่ได้อัปเดต `docs/postman/` (ห้ามแก้ในงานข้ามคืน) ต้องเพิ่ม request ของ Phase 2–5: assign/unassign/transfer, movements, loan-requests, maintenance, me/requests, me/maintenance, disposals (`POST /assets/{id}/dispose`), depreciation, notifications, `/reports/{key}`, `/dashboard/summary`, `/stock-counts` (+ `scans`, `close`, `items`)
- [ ] **README.md** — ยังไม่ได้อัปเดต (ห้ามแก้) ควรเพิ่มโมดูล Phase 2–5, report-service, MailHog และหมายเหตุสภาพแวดล้อมใน `docs/overnight/PROGRESS.md`

## ตัดสินใจร่วมกับผู้เกี่ยวข้อง
- [ ] **กฎค่าเสื่อมราคา** — ยืนยันกับเจ้าหน้าที่การเงิน: คิดรายวันตามปีงบประมาณ นับวันซื้อและวันจำหน่ายรวม มูลค่าคงเหลือขั้นต่ำ 1 บาท (Decision 14)
- [ ] **ฟอนต์ไทยของรายงาน** — ใช้ Sarabun (SIL OFL) แทน TH Sarabun New เพราะไม่มี TTF ในแหล่งที่อนุญาต ถ้าต้องการ TH Sarabun New ให้วางไฟล์ TTF ทับใน `report-service/src/main/resources/fonts`
- [ ] **license key plaintext** — ตั้ง `LicenseKeys__KeepPlaintextCopy=false` ใน Production หลัง `verify` ผ่าน (Decision 1)
- [ ] **ข้อ Medium ที่ยังไม่แก้** (ดูไฟล์รีวิวแต่ละเฟส): ใบรายงานผลตรวจนับมีแถวว่างสำหรับรายการ FOUND (phase-5 M2), `raw_scan` ยังไม่อยู่ในงานซ่อมแซม/re-mask license key (phase-5 H2 ส่วนที่เหลือ), เปิดรอบตรวจนับขณะกำลังจำหน่าย (phase-5 M3)
- [ ] **Dockerfile ของ report-service** — build ใน sandbox ไม่ผ่านเพราะ Maven ในคอนเทนเนอร์ติด TLS proxy ของ sandbox (ไม่ใช่ข้อบกพร่องของโปรเจกต์) ให้ทดลอง `docker compose build report-service` บนเครื่องจริงหนึ่งครั้ง (jar ที่ build บนเครื่องและรันบนอิมเมจรันไทม์เดียวกันทำงานได้แล้ว)
- [x] **ตั้งค่าเกณฑ์แจ้งเตือน** — มีหน้า Admin `/admin/settings` แล้ว (เกณฑ์วัน, เวลารันประจำวัน, ผู้รับอีเมล ADMIN/STAFF; เวลารันที่เปลี่ยนมีผลภายใน ~15 นาที)
- [ ] **ผู้รับอีเมลสรุป** — `STAFF` ตีความว่า "ผู้ดูแลและเจ้าหน้าที่", `ADMIN` = เฉพาะผู้ดูแล (สเปกเขียนแค่ `STAFF`) ยืนยันความหมายกับผู้ใช้งานจริง

## Stage J (รันบนเครื่อง)
- [ ] ทดลอง `scripts\dev-up.ps1` บน Windows จริง (ตรวจ syntax ด้วย pwsh แล้ว แต่ยังไม่เคยรันบน Windows) ตามคู่มือ `docs/RUN-LOCAL.md`
- [ ] README ยังไม่ลิงก์ไป `docs/RUN-LOCAL.md` (ห้ามแก้ในงานข้ามคืน) — เจ้าของเพิ่มเอง
- [ ] ฐานข้อมูลเก่าที่ role `report_ro` ถูกสร้างด้วยมือ ให้รัน `docker/postgres/report-ro-grants.sql` หลังสร้าง role
- [ ] หลังรัน `scripts/dev-up.*` ให้ลอง `bash scripts/smoke.sh` (login, movement, รายงานครบ, ตรวจนับ, อีเมลถึง MailHog)
