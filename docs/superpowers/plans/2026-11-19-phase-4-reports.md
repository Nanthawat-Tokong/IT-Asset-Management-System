# เฟส 4: รายงาน (report-service) + แดชบอร์ด — Implementation Plan

> **For agentic workers:** ใช้ superpowers:executing-plans ทำทีละ task ด้วย TDD ติ๊ก checkbox ใน commit ที่ทำ task นั้นเสร็จ

**Goal:** report-service (Java 21 + Spring Boot + JasperReports) ออกรายงาน PDF/XLSX; API เป็นทางเข้าเดียว (ตรวจสิทธิ์ + audit EXPORT + proxy); แดชบอร์ด (API + Recharts); หน้ารายงานในเว็บ

**Spec:** §2 หลักการ, §9, §7 (`GET /reports/{key}`, `GET /dashboard/summary`), §11 (503 เมื่อ report-service ล่ม/timeout 30 วินาที), §8 (DB role read-only), §12 (JUnit: ทุก .jrxml compile + render ได้)

## ขอบเขตของเฟสนี้
รายงาน #1,2,3,4,5,7,8 (7 ฉบับ) — รายงาน #6 ผลตรวจนับขึ้นกับตารางของเฟส 5 จึงทำในเฟส 5 ตามที่สเปกจัดลำดับ (ตาราง `stock_counts` ยังไม่มีในเฟสนี้)

## การตัดสินใจ
- Jasper 6.21.x (.jrxml แก้ได้ใน Jaspersoft Studio) บน Spring Boot 3.x / Java 21; compile .jrxml ตอน start แล้ว cache
- ฟอนต์ไทย: **TH Sarabun New** ไม่มีใน registry ที่อนุญาตในรูปแบบ TTF ที่ตรวจสอบสิทธิ์ได้ → ใช้ **Sarabun** (ฟอนต์ไทยโอเพนซอร์ส SIL OFL ที่พัฒนาต่อจาก TH Sarabun) จากแพ็กเกจ npm `@expo-google-fonts/sarabun` (MIT AND OFL-1.1) ฝังใน report-service — บันทึกใน "Decisions to confirm" ให้เจ้าของเปลี่ยนเป็น TH Sarabun New เองได้ (วาง TTF แทนที่ใน `src/main/resources/fonts`)
- report-service: endpoint เดียว `POST /render {report, format, params}`, ต้องมีหัว `X-Report-Token` (ค่าลับร่วมกับ API ผ่าน env) — ไม่เปิดพอร์ตนอก Docker network; ต่อ DB ด้วย role `report_ro` (SELECT อย่างเดียว) และ `readOnly=true`
- API: `GET /reports/{key}?format=pdf|xlsx&...` Staff เท่านั้น (ตรวจจาก DB), validate key/format/พารามิเตอร์ที่ฝั่ง API, เขียน audit `EXPORT` (ไม่ใส่ license key), ล่ม/timeout → 503 `ReportServiceUnavailable`
- ไม่มีรายงานใดดึงคอลัมน์ license key (ไม่มีใน view/query ของรายงาน)
- สคีมาเทสต์ของ JUnit สร้างจาก `dotnet ef migrations script` เพื่อให้ตรงกับของจริง

## Task 1: โครง report-service + /render + ฟอนต์
- [ ] เทสต์ล้ม (JUnit): token ผิด/ไม่มี → 401; report ไม่รู้จัก/format ผิด → 400; รายงานตัวอย่างออก PDF ที่ขึ้นต้น `%PDF` และมีข้อความไทยฝังฟอนต์
- [ ] Spring Boot project, `RenderController`, `ReportRegistry` (compile+cache .jrxml ตอน start), ฟอนต์ Sarabun + `jasperreports_extension.properties`
- [ ] commit `feat(reports): add the report service skeleton with Thai font`

## Task 2: รายงาน #1 ทะเบียนทรัพย์สิน, #7 ทรัพย์สินที่จำหน่าย
- [ ] เทสต์ล้ม: render PDF+XLSX กับข้อมูลตัวอย่างจากสคีมาจริง (Testcontainers Postgres), ตัวกรองทำงาน
- [ ] .jrxml 2 ฉบับ
- [ ] commit `feat(reports): asset register and disposal reports`

## Task 3: รายงาน #2 ทะเบียนคุมรายชิ้น, #3 สรุปค่าเสื่อมปีงบ (ใช้ `v_asset_depreciation`)
- [ ] เทสต์ล้ม: ยอดรวมค่าเสื่อมตรงกับ view; ปีงบ พ.ศ.
- [ ] commit `feat(reports): per-asset ledger and yearly depreciation summary`

## Task 4: รายงาน #4 ใกล้หมดประกัน/ไลเซนส์, #5 ประวัติซ่อมและค่าใช้จ่าย, #8 ฉลาก QR (PDF เท่านั้น)
- [ ] เทสต์ล้ม: #8 ปฏิเสธ xlsx; รายการ asset ที่เลือกเท่านั้น; ไม่มีคอลัมน์ license key
- [ ] commit `feat(reports): expiry, repair cost and QR label reports`

## Task 5: Dockerfile + compose + DB role read-only
- [ ] `report-service/Dockerfile` (multi-stage), service ใน `docker-compose.yml` **ไม่มี ports**, `docker/postgres/init/01-report-role.sql` (role `report_ro`, `ALTER DEFAULT PRIVILEGES ... GRANT SELECT`)
- [ ] เทสต์ JUnit: role `report_ro` เขียนไม่ได้ (INSERT/UPDATE/DELETE ถูกปฏิเสธ)
- [ ] commit `feat(reports): containerise the report service with a read-only database role`

## Task 6: API `GET /reports/{key}` (proxy)
- [ ] เทสต์ล้ม (xUnit, ใช้ HttpMessageHandler ปลอม): USER 403/ไม่ล็อกอิน 401/สิทธิ์ถูกถอน 403; key/format/พารามิเตอร์ผิด 400; #8 xlsx → 400; สำเร็จ stream ไฟล์ + `Content-Disposition` + audit EXPORT; report-service ล่ม/timeout → 503 ข้อความมาตรฐาน; ส่งหัว token ไปด้วย
- [ ] `ReportsModule`, `ReportClient` (timeout 30 วินาที), ตัวเลือก `ReportService:BaseUrl|Token`
- [ ] commit `feat(reports): export reports through the API`

## Task 7: แดชบอร์ด API
- [ ] เทสต์ล้ม: `GET /dashboard/summary` (Staff) = จำนวนตามสถานะ/ประเภท/หน่วยงาน, มูลค่ารวม, มูลค่าตามบัญชีรวม (จาก view ณ วันนี้), ใกล้หมดประกัน 30 วัน, งานซ่อมค้าง, คำขอยืมรออนุมัติ; USER 403; ไม่รวม DISPOSED ในจำนวนที่ใช้งาน
- [ ] commit `feat(dashboard): add the dashboard summary endpoint`

## Task 8: Frontend (แดชบอร์ด Recharts + หน้ารายงาน)
- [ ] หน้า `/dashboard` (Staff) และ `/reports` (เลือกรายงาน, พารามิเตอร์, ดาวน์โหลด, แสดง 503 ภาษาไทย) + เมนู; เทสต์ Vitest
- [ ] commit `feat(web): dashboard and reports pages`

## Task 9: ตรวจปิดเฟส
- [ ] suites ทั้งหมด (dotnet, vitest, JUnit) + build + lint, รีวิวอิสระ opus → `docs/overnight/phase-4-review.md`, แก้ Critical/High, บันทึก "Phase 4 complete"
