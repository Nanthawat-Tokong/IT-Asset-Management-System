# รีวิว Phase 3 (ผู้รีวิวอิสระ opus, ช่วง 4f08c43..HEAD)

**ผล: ไม่พบ Critical/High** — ตรวจสิทธิ์จาก DB ครบทุก endpoint ใหม่, การจำหน่ายอยู่ใน transaction + row lock + unique index, migration เป็น additive, license key ไม่รั่วไปยังแจ้งเตือน/อีเมล/log, SQL ค่าเสื่อมถูกต้องในกรณีปีอธิกสุรทิน/29 ก.พ./ขอบปีงบ

## Medium (ยังไม่แก้ ตามกติกา)
1. ปัดเศษต่างกันระหว่าง C# (`Math.Round` แยกปีที่ผ่านมา/ปีปัจจุบัน) กับ view (`ROUND` ยอดสะสมครั้งเดียว) → `book_value_at_disposal` ต่างจาก view ได้ 0.01 บาท (`DepreciationService.cs`)
2. วันที่จำหน่ายไม่ถูกตรวจเทียบวันที่ซื้อ (จำหน่ายก่อนซื้อ → view ไม่มีแถว) (`DisposalService.cs`)
3. สแกนรายวันสองตัวพร้อมกันชน unique index `(user_id, dedup_key)` ทั้ง batch ล้ม; `DigestService` ไม่มี lock ส่งซ้ำได้ → ควรใช้ `ON CONFLICT DO NOTHING` หรือ advisory lock
4. รอบ 07:00 ที่พลาด (แอปดับ/restart หลัง 07:00) ไม่ถูกชดเชย → เก็บวันที่รันล่าสุดใน `system_settings`
5. เปลี่ยนอายุการใช้งานของประเภท/ย้ายประเภท ทำให้ค่าเสื่อมย้อนหลังเปลี่ยน (view ใช้ค่าปัจจุบัน) → ควร snapshot หรือยอมรับเป็นข้อตัดสินใจ

## Low
6. แจ้งเตือนเลยกำหนดคืนส่งลิงก์ `/assets/{id}` ให้ผู้ยืมที่เป็น USER (หน้านั้นเฉพาะ Staff) → ควรใช้ `/me`
7. dialog จำหน่ายแสดงมูลค่า ณ วันนี้ ไม่ใช่ ณ วันที่เลือก; หลังจำหน่ายยังไม่ refresh รายการซ่อม/คำขอยืม
8. จำหน่ายไม่เขียน movement ตอนล้างผู้ถือ (มีเฉพาะ audit) และไม่ใช้ `RowVersion`
9. ข้อความแจ้งซ่อมคัดลอกอาการดิบเข้าแจ้งเตือน (ไม่ผ่าน `LicenseKeyText.Redact`)
10. ส่งอีเมลสำเร็จแล้วแต่ SaveChanges ล้ม → ส่งซ้ำรอบถัดไป; `SmtpEmailSender` ไม่มี TLS/login (ใช้กับ SMTP องค์กรจริงไม่ได้ ต้องเพิ่มก่อน production)
