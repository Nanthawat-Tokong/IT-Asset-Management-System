# คู่มือย้าย License Key ไปเป็นแบบเข้ารหัส

คู่มือนี้ใช้กับฐานข้อมูลที่มี License Key แบบ plain text อยู่แล้ว ทุกขั้นตอนไม่ลบข้อมูลเดิม และระบบไม่มีคำสั่งลบคอลัมน์ `license_key`

## สิ่งที่เปลี่ยน

- ค่าใหม่เก็บใน `assets.license_key_encrypted` ด้วย AES-256-GCM
- กุญแจเข้ารหัสอยู่นอกฐานข้อมูล อ่านจาก environment variable หรือ secret store
- API ไม่ส่ง License Key กลับมา ยกเว้น `POST /api/v1/assets/{id}/license-key/reveal` สำหรับ Admin และ Staff ซึ่งบันทึก Audit Log ทุกครั้ง
- License Key ใน `spec`, `qr_raw` และ Audit Log ของทรัพย์สินจะถูกแทนด้วย `***`

## 1. เตรียมกุญแจ

สร้างกุญแจ 32 ไบต์ เช่นด้วย PowerShell

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

ตั้งค่าบนเครื่องที่รัน API

| ตัวแปร | ค่า |
|---|---|
| `LicenseKeys__ActiveKeyId` | `1` |
| `LicenseKeys__Keys__1` | กุญแจ Base64 ที่สร้าง |
| `LicenseKeys__KeepPlaintextCopy` | ไม่ต้องตั้งในช่วงย้ายข้อมูล ค่าเริ่มต้นคือ `true` |

**ถ้ากุญแจหาย ค่าที่เข้ารหัสจะกู้ไม่ได้** ให้เก็บสำเนากุญแจแยกจากเครื่อง API และแยกจากไฟล์สำรองฐานข้อมูล ห้ามเก็บในฐานข้อมูล Git หรือ log

## 2. ติดตั้งเวอร์ชันนี้และดูสถานะ

ติดตั้งเวอร์ชันใหม่แล้วรัน migration ของฐานข้อมูลตามปกติ คอลัมน์ใหม่จะถูกเพิ่มโดยไม่แตะคอลัมน์เดิม

```bash
dotnet ItAsset.Api.dll license-keys status
```

คำสั่งแสดงเฉพาะจำนวนรายการ ไม่แสดง License Key

## 3. สำรองข้อมูลและทดสอบกู้คืน

ต้องทำก่อนย้ายข้อมูล คำสั่ง `migrate` จะปฏิเสธถ้าไม่มีผลทดสอบที่อายุไม่เกิน 24 ชั่วโมง หรือข้อมูล License Key เปลี่ยนหลังการสำรอง

ฐานข้อมูลสำหรับพัฒนา

```powershell
powershell -File scripts/license-key-backup-check.ps1
```

เครื่องจริง

```bash
pg_dump -Fc -d <ฐานข้อมูลจริง> -f itasset.dump
createdb itasset_restore_check
pg_restore --no-owner -d itasset_restore_check itasset.dump
dotnet ItAsset.Api.dll license-keys check-restore \
  --restored "<connection string ของ itasset_restore_check>" \
  --manifest itasset.verified.json
dropdb itasset_restore_check
```

เก็บไฟล์สำรองในที่ที่จำกัดสิทธิ์ เพราะยังมี License Key แบบ plain text

## 4. ย้ายข้อมูล

ทำนอกเวลาใช้งาน เพราะแถวที่เปลี่ยนจะทำให้ฟอร์มที่เปิดค้างได้ข้อความให้โหลดใหม่

```bash
dotnet ItAsset.Api.dll license-keys migrate --manifest itasset.verified.json
```

คำสั่งรันซ้ำได้ แถวที่ถูกแก้ระหว่างย้ายจะถูกข้ามและคำสั่งจบด้วยสถานะไม่สำเร็จ ให้ทำขั้นตอนที่ 3 และ 4 ซ้ำ

## 5. ตรวจผล

```bash
dotnet ItAsset.Api.dll license-keys verify
```

ต้องได้ exit code `0` และทุกจำนวนที่ต้องแก้เป็น `0`

## 6. พิสูจน์ว่ากู้คืนได้จริง

สำรองฐานข้อมูลอีกครั้งหลังย้าย กู้คืนเป็นฐานข้อมูลชั่วคราว แล้วตรวจโดยใช้กุญแจจากสำเนาที่เก็บแยก

```bash
dotnet ItAsset.Api.dll license-keys verify --connection "<connection string ของฐานข้อมูลที่กู้คืน>"
```

## 7. เลิกเขียน plain text

เมื่อขั้นตอนที่ 5 และ 6 ผ่าน ให้ตั้ง `LicenseKeys__KeepPlaintextCopy=false` แล้วเริ่ม API ใหม่ ค่าที่เพิ่มหรือเปลี่ยนหลังจากนี้จะอยู่ในคอลัมน์เข้ารหัสเท่านั้น

## 8. การลบคอลัมน์เดิม

ยังไม่ทำในรอบนี้ การล้างหรือลบ `license_key` ต้องขออนุมัติแยก และต้องผ่านเงื่อนไขทั้งหมด

- ขั้นตอนที่ 5 และ 6 ผ่าน และใช้งานจริงครบอย่างน้อยหนึ่งรอบการสำรองข้อมูล
- ทดลองกู้คืนด้วยสำเนากุญแจที่เก็บแยกแล้ว
- กำหนดอายุการเก็บไฟล์สำรองเก่าที่ยังมี plain text

## การย้อนกลับ

| จุดที่พบปัญหา | วิธีย้อนกลับ |
|---|---|
| ก่อน `migrate` | ไม่มีข้อมูลถูกเปลี่ยน แก้ปัญหาแล้วเริ่มใหม่ |
| ระหว่างหรือหลัง `migrate` | คอลัมน์ `license_key` ยังอยู่ครบ รัน `migrate` ซ้ำได้ |
| ข้อความใน `spec`, `qr_raw` หรือ Audit Log ถูกปิดบังผิด | กู้คืนค่าจากไฟล์สำรองในขั้นตอนที่ 3 |
| กุญแจหาย ก่อนขั้นตอนที่ 7 | สร้างกุญแจใหม่ ล้าง `license_key_encrypted` แล้วเข้ารหัสใหม่จาก `license_key` |
| กุญแจหาย หลังขั้นตอนที่ 7 | ค่าที่เพิ่มหลังจากนั้นกู้ไม่ได้ จึงต้องมีสำเนากุญแจก่อนเริ่ม |
