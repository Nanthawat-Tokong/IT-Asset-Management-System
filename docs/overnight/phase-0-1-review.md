# รีวิว Phase 0-1 (`196b08c..origin/feature/phase-0-1`) — ผู้รีวิวอิสระ (opus) + การตรวจซ้ำโดยผู้ทำงาน

## 4 ข้อ Critical เดิม: ผลยืนยัน
| # | ข้อ | ผล | หลักฐาน |
|---|---|---|---|
| 1 | ค้นหา ~300 คำทำ stack overflow | แก้แล้ว | `AssetListQuery.cs:81-91` จำกัด 10 คำ / 200 ตัวอักษร → 400 ก่อนสร้าง query |
| 2 | admin ที่ถูกปิด/ลดบทบาทกลับมาด้วย token เดิม | แก้แล้วเฉพาะการจัดการผู้ใช้ (ดู M-2) | `UsersService.LockForAdminChangeAsync` อ่านสิทธิ์ปัจจุบันจาก DB |
| 3 | เซสชันรอดหลังเปลี่ยนรหัส/ปิดบัญชี/logout จาก refresh race | แก้แล้ว | ทุกจุดล็อกแถวผู้ใช้ `FOR NO KEY UPDATE` (`UserLocks.cs`), `AuthService.cs` |
| 4 | change-password ที่ค้างทับ admin reset | แก้แล้ว | `AuthService.cs:136` ตรวจ `PasswordHash` เปลี่ยนภายใต้ล็อก |

## ข้อค้นพบ
| ID | ระดับ | เรื่อง | การจัดการ |
|---|---|---|---|
| H-1 | High (ตามผู้รีวิว) | `KeepPlaintextCopy=true` เป็นค่าเริ่มต้น และ plaintext เดิมไม่ถูกล้าง | **ไม่แก้** — เป็นการออกแบบที่ตั้งใจและบันทึกไว้ใน `docs/runbooks/license-key-encryption.md` (เก็บไว้เพื่อ rollback; กฎงานนี้ห้ามลบข้อมูล/คอลัมน์) ลงใน "Decisions to confirm": ควรปิดค่านี้ใน Production เมื่อ `verify` ผ่านแล้ว |
| M-1 | Medium | label มี prefix (`Windows Product Key:`) หลุดเข้า Spec/QR/audit | ยังไม่แก้ (ระดับ Medium) |
| M-2 | Medium → ยกเป็นแก้ | role ใน JWT ที่เก่าแล้วยัง reveal license key และเขียนข้อมูลได้สูงสุด 15 นาที | **แก้เฉพาะ reveal ด้วย `StaffGuard`** (เป็นข้อมูลลับ; ดู commit ใน PROGRESS) ส่วน endpoint เขียนอื่นของ Phase 1 ยังเชื่อ claim — บันทึกไว้ใน Decisions |
| L-1 | Low | Notes ไม่ถูก redact | ยังไม่แก้ |
| L-2 | Low | key ถอดรหัสไม่ได้ → PUT asset ตอบ 500 | ยังไม่แก้ |
| L-3 | Low | false positive ของ label "License" | ยังไม่แก้ |
| L-4 | Low | key ที่ reveal ค้างบนจอหลังเปลี่ยน/ล้าง | ยังไม่แก้ |
| L-5 | Low | create ทับข้อความ QR ที่ผู้ใช้แก้ | ยังไม่แก้ |
| L-6 | Low | logout ด้วย token เก่าที่ถูกแทนที่ไม่ trigger reuse detection | ยังไม่แก้ |
| L-7 | Low | migrate หยุดกลางคันเมื่อเจอค่าที่ถอดรหัสไม่ได้ | ยังไม่แก้ |

ตรวจการรั่วของ license key: DTO ใช้ `HasLicenseKey`, `MyAssetDetailDto` ไม่มี key/spec/notes, audit mask `LicenseKey*`, log ไม่บันทึกค่า, AES-256-GCM ผูก asset id — ไม่พบการรั่วอื่นนอกจาก M-1/L-1
