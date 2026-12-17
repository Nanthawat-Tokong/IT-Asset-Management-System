# รีวิว Phase 4 (ผู้รีวิวอิสระ opus, ช่วง 5325407..HEAD)

**ผล: ไม่พบ Critical/High** — token เทียบแบบ constant-time, ไม่เปิดพอร์ต report-service, role `report_ro` SELECT-only + connection read-only, ใช้ `$P{}` ทุกที่ (ไม่มี `$P!{}`), พารามิเตอร์ถูก normalise ที่ API, `baseUrl` มาจาก config เท่านั้น, ตรวจสิทธิ์จาก DB ทุก endpoint, audit เขียนเมื่อ render สำเร็จเท่านั้น

## Medium (ยังไม่แก้ ตามกติกา)
- M1 วันที่ในรายงานใช้ UTC (JVM ใน container) ไม่ใช่เวลาไทย → รายการ 00:00–07:00 น. ไทยเลื่อนวัน/ปีงบ; แก้: `-c TimeZone=Asia/Bangkok` ใน connection options
- M2 ไม่มี connection pool/`statement_timeout`/จำกัดจำนวนงานพร้อมกัน → คลิกซ้ำรายงานหนักอาจใช้ connection Postgres หมด; แก้: Hikari pool 4–8 + `statement_timeout`
- M3 role `report_ro` อ่าน `users.password_hash`, `refresh_tokens`, `assets.license_key(_encrypted)` ได้ในทางเทคนิค (ป้องกันด้วยการที่ jrxml ไม่ select เท่านั้น); แก้: REVOKE ระดับคอลัมน์หลังสร้างตาราง หรือใช้ schema `reporting` ของ view

## Low
- L1 audit บันทึกค่า query ดิบและจับชื่อ param แบบ case-sensitive (`?ASSETID=` ไม่ถูกบันทึก) → บันทึกค่า normalised
- L2 ตัดการเชื่อมต่อระหว่างอ่าน body (`IOException`) ได้ 500 แทน 503
- L3 ไม่ตั้ง `REPORT_DB_URL` แล้ว report-service render รายงานว่างแทนที่จะ error
- L4 สถานะ/ชนิด/วิธีจำหน่ายในรายงานแสดงรหัส (IN_USE) ไม่ใช่ภาษาไทย
- L5 หน้ารายงานเรียก API แปลงรหัสทรัพย์สินไม่จำกัดจำนวนก่อนตรวจเพดาน 200; `revokeObjectURL` ทันทีหลัง click
- L6 spec §10: ยังไม่ส่ง log ของ report-service เข้า Loki; `schema.sql` ของ JUnit เป็นสำเนาที่อาจ drift จาก migration (ควรสร้างจาก `dotnet ef migrations script` ใน CI)
