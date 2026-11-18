# รีวิว Phase 2 (`origin/feature/phase-0-1..HEAD`) — ผู้รีวิวอิสระ (opus)

ภาพรวม: ทุก endpoint ใหม่ตรวจสิทธิ์ปัจจุบันจาก DB, USER ได้ 404 เหมือนกันทั้งกรณี "ไม่ใช่ของฉัน/ไม่มี", อนุมัติ/ปฏิเสธ/รับคืนล็อกแถว `FOR UPDATE`, asset ใช้ `xmin`, migration additive, ไม่มี license key ใน response/audit ใหม่

| ID | ระดับ | เรื่อง | การจัดการ |
|---|---|---|---|
| P2-01 | High | ยกเลิกคำขอยืมไม่ล็อกแถว → ทับผลอนุมัติได้ (asset ติด IN_USE แต่คำขอ CANCELLED) | **ยืนยันด้วยเทสต์ที่ล้มแล้วแก้** ล็อก `FOR UPDATE` ใน `CancelAsync` (เทสต์ `A_cancel_racing_an_approval...`) |
| P2-02 | Medium | assign/unassign/transfer ไม่รู้จักการยืมที่ยัง APPROVED → รับคืนไม่ได้อีก | ยังไม่แก้ |
| P2-03 | Medium | `POST /maintenance` ของ USER คืน `MaintenanceDto` (มีเลขสัญญา ฯลฯ) | ยังไม่แก้ (แนะนำคืน `MyMaintenanceDto` สำหรับ USER) |
| P2-04 | Medium | `PUT /assets/{id}/license-key` และ asset write อื่นของ Phase 1 ยังเชื่อ token | ยังไม่แก้ (บันทึกใน Decisions) |
| P2-05 | Low | `/me/assets*` ไม่ตรวจ active | ยังไม่แก้ |
| P2-06 | Low | ล็อกแถว asset ก่อนตรวจความเป็นเจ้าของ (แจ้งซ่อม) | ยังไม่แก้ |
| P2-07 | Low | "หนึ่งงานซ่อมที่ยังเปิดต่อ asset" ไม่มี unique index รองรับ | ยังไม่แก้ |
| P2-08 | Low | อนุมัติไม่ได้เมื่อผู้ขอถูกปิดใช้งาน คำขอค้าง PENDING | ยังไม่แก้ |
| P2-09 | Low | บำรุงรักษาย้อนหลังทำให้วันครบกำหนดถัดไปถอยหลัง | ยังไม่แก้ |
| P2-10 | Low | free text ใหม่ไม่ถูก redact license key | ยังไม่แก้ |
| P2-11..14 | Low | ฟรอนต์เอนด์: ปุ่มแจ้งซ่อมตอนมีงานค้าง, เช็คประกันไม่ตรง server (ไม่มี warrantyStart), ชื่อซ้ำซ่อนการเปลี่ยนผู้ถือ, picker เครื่องสำรองจำกัด 100/ไม่กรองงานซ่อม | ยังไม่แก้ |
