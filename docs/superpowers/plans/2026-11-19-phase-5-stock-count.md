# เฟส 5: ตรวจนับทรัพย์สิน — Implementation Plan

> **For agentic workers:** ใช้ superpowers:executing-plans ทำทีละ task ด้วย TDD ติ๊ก checkbox ใน commit ที่ทำ task นั้นเสร็จ

**Goal:** รอบตรวจนับ (เปิด/สแกน/ปิด), หน้าสแกนมือถือ, รายงานผลตรวจนับ (#6)

**Spec:** §3 (stock_counts, stock_count_items), §4.5 (จำหน่ายระหว่างรอบ), §4.6, §5, §6, §7, §9 รายงาน #6, §12

## การตัดสินใจ (อนุรักษ์นิยม)
- เปิดรอบได้ครั้งละ 1 รอบ (unique partial index `status='OPEN'` + ตรวจในโค้ด → 409); Staff/Admin เท่านั้น (ตรวจจาก DB)
- snapshot asset ที่ไม่ใช่ DISPOSED เป็น item PENDING พร้อม `expected_location_id`
- จับคู่สแกนตามลำดับ: (a) URL `/a/IT-…` หรือรหัส `IT-…` → `asset_code`; (b) `QrTextParser` ดึง Serial → `serial_number`; (c) ข้อความดิบ = `qr_raw` (ใช้ซ้ำ `QrMatchingService`); ไม่พบ → ตอบ `NOT_FOUND` พร้อมข้อความดิบ (ไม่ใช่ error) ให้ค้นหาเอง
- ผลสแกน: ตรงสถานที่ที่เลือก = FOUND, ต่างสถานที่ = MISPLACED; สแกนซ้ำ = `ALREADY_SCANNED` (ไม่เปลี่ยนผล)
- ปิดรอบ: PENDING → MISSING, ปิดแล้วแก้ไม่ได้ (409)
- จำหน่าย asset ที่อยู่ในรอบเปิดและ PENDING: ไม่บล็อก แต่ลบ item นั้นออกจากรอบ (spec §4.5); item ที่สแกนแล้วคงไว้
- การสแกน**ไม่เปลี่ยน**สถานที่ของ asset (แค่บันทึกผล) — การย้ายจริงทำผ่าน transfer
- เก็บ `raw_scan` ไม่ผ่านการ log; ถ้าข้อความสแกนมี license key (รูปแบบเดียวกับ `LicenseKeyText`) ให้ mask ก่อนเก็บ

## Task 1: ตาราง + เปิดรอบ
- [x] เทสต์ล้ม: เปิดรอบ → items ของ asset ที่ไม่ใช่ DISPOSED (PENDING, snapshot location); เปิดซ้ำขณะมีรอบเปิด → 409; USER/สิทธิ์ถูกถอน 403; เปิดพร้อมกัน 2 คำขอ → สำเร็จ 1
- [x] entities `StockCount`, `StockCountItem` + migration (additive) + `POST /stock-counts`, `GET /stock-counts`, `GET /stock-counts/{id}`
- [x] commit `feat(stock-count): open stock count rounds`

## Task 2: สแกน
- [x] เทสต์ล้ม: match ด้วยรหัสระบบ/URL, Serial, qr_raw; FOUND vs MISPLACED; สแกนซ้ำ; ไม่พบคืนข้อความดิบ; รอบปิดแล้ว 409; asset นอกรอบ (สร้างหลังเปิดรอบ) ตอบ `NOT_IN_COUNT`; license key ใน raw ถูก mask
- [x] `POST /stock-counts/{id}/scans {text, locationId}`, `GET /stock-counts/{id}/items?result=&page=`
- [x] commit `feat(stock-count): scan assets into a round`

## Task 3: ปิดรอบ + จำหน่ายระหว่างรอบ
- [x] เทสต์ล้ม: close → PENDING เป็น MISSING, ปิดซ้ำ/สแกนหลังปิด 409; จำหน่าย asset PENDING ในรอบเปิด → item ถูกลบ; asset ที่สแกนแล้วไม่ถูกลบ
- [x] `POST /stock-counts/{id}/close`, แก้ `DisposalService`
- [x] commit `feat(stock-count): close rounds and handle disposal during a count`

## Task 4: รายงาน #6 ผลตรวจนับ
- [x] เทสต์ JUnit ล้ม: render PDF+XLSX จากข้อมูลตัวอย่าง (สรุปจำนวนตามผล + รายการ MISSING/MISPLACED); `stock-count-result.jrxml`
- [x] เพิ่ม key ใน `ReportDefinitions` (param `stockCountId` บังคับ) + เทสต์ API
- [x] commit `feat(reports): stock count result report`

## Task 5: Frontend
- [x] หน้ารายการรอบ + เปิดรอบ + หน้าผล, หน้าสแกนมือถือ (html5-qrcode ผ่าน `QrScanDialog` เดิม, เลือกสถานที่ก่อน, เสียง/สั่นเมื่อพบ, แสดงข้อความดิบ + ช่องค้นหาเองเมื่อไม่พบ), เมนู; เทสต์ Vitest
- [x] commit `feat(web): stock count pages and mobile scan`

## Task 6: ตรวจปิดเฟส
- [x] suites ทั้งหมด + build + lint, รีวิวอิสระ opus → `docs/overnight/phase-5-review.md`, แก้ Critical/High, บันทึก "Phase 5 complete"
