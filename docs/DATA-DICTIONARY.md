# พจนานุกรมข้อมูล (Data Dictionary)

ระบบจัดการวัสดุและครุภัณฑ์ไอที ฐานข้อมูล PostgreSQL 16

| รายการ | ค่า |
|---|---|
| ฉบับวันที่ | 22 ธันวาคม 2569 |
| migration ล่าสุด | `20261221030945_AttachmentContentsInDatabase` |
| จำนวน | 19 ตาราง, 1 view, 235 คอลัมน์ (ไม่รวม view), คีย์นอก 37 ตัว |
| ที่มา | ชนิดข้อมูล ห้ามว่าง คีย์ และ index ดึงจากฐานข้อมูลจริงหลังรัน migration ทั้งหมด คำอธิบายเขียนจากโค้ดของระบบ |
| แผนภาพความสัมพันธ์ | [docs/er-diagram](er-diagram/README.md) |

## วิธีอ่านตาราง

- **คีย์**: `PK` คีย์หลัก, `FK → ตาราง.คอลัมน์` คีย์นอก (ทุกตัวเป็น `ON DELETE RESTRICT` ลบข้อมูลที่ยังถูกอ้างถึงไม่ได้), `UK` ค่าห้ามซ้ำ, `UK*` ว่างได้หลายแถวแต่ถ้ามีค่าต้องไม่ซ้ำ
- **ห้ามว่าง**: `✓` คือ NOT NULL
- ชนิดข้อมูล: `uuid` รหัส 128 บิต (ระบบสร้างแบบ UUID v7), `varchar(n)` ข้อความยาวไม่เกิน n ตัวอักษร, `numeric(14,2)` จำนวนเงินทศนิยม 2 ตำแหน่ง, `date` วันที่, `timestamptz` วันเวลาพร้อมเขตเวลา (เก็บเป็น UTC แสดงผลเป็นเวลาไทย), `jsonb` ข้อมูล JSON, `bytea` ข้อมูลไบนารี
- ไม่มีคอลัมน์ใดกำหนดค่าเริ่มต้น (DEFAULT) ในฐานข้อมูล ระบบเป็นผู้ใส่ค่าทุกคอลัมน์
- คอลัมน์ `created_at`, `updated_at`, `created_by`, `updated_by` มีในทุกตาราง ยกเว้น `audit_logs` และ `asset_attachment_contents` ความหมายเหมือนกันทุกตาราง จึงอธิบายไว้ครั้งเดียวด้านล่าง และไม่ซ้ำในแต่ละตาราง

| คอลัมน์ | ชนิด | ห้ามว่าง | คำอธิบาย |
|---|---|:-:|---|
| `created_at` | `timestamptz` | ✓ | วันเวลาที่สร้างแถว ระบบเติมให้ |
| `updated_at` | `timestamptz` | ✓ | วันเวลาที่แก้ไขแถวล่าสุด ระบบเติมให้ |
| `created_by` | `uuid` |  | ผู้สร้างแถว (id ของ users ไม่มีคีย์นอก) ระบบเติมให้ |
| `updated_by` | `uuid` |  | ผู้แก้ไขแถวล่าสุด (id ของ users ไม่มีคีย์นอก) ระบบเติมให้ |

## สารบัญ

**ข้อมูลหลัก**: [departments](#departments), [users](#users), [locations](#locations), [asset_categories](#asset_categories), [vendors](#vendors), [contracts](#contracts)

**ทะเบียนทรัพย์สิน**: [assets](#assets), [asset_attachments](#asset_attachments), [asset_attachment_contents](#asset_attachment_contents)

**ความเคลื่อนไหว การยืม งานซ่อม และการจำหน่าย**: [asset_movements](#asset_movements), [loan_requests](#loan_requests), [maintenance_records](#maintenance_records), [disposals](#disposals)

**การตรวจนับ การแจ้งเตือน และข้อมูลระบบ**: [stock_counts](#stock_counts), [stock_count_items](#stock_count_items), [notifications](#notifications), [refresh_tokens](#refresh_tokens), [audit_logs](#audit_logs), [system_settings](#system_settings)

**view**: [v_asset_depreciation](#v_asset_depreciation)

**อื่น ๆ**: [ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ), [ค่าตั้งใน system_settings](#ค่าตั้งใน-system_settings), [ออบเจกต์อื่นในฐานข้อมูล](#ออบเจกต์อื่นในฐานข้อมูล)

---

## ข้อมูลหลัก

### departments

**หน่วยงาน**: หน่วยงานในองค์กร ผู้ใช้และทรัพย์สินสังกัดหน่วยงานได้ ปิดใช้งานแทนการลบได้

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `code` | `varchar(50)` | ✓ | UK | รหัสหน่วยงาน ห้ามซ้ำ |
| 3 | `name` | `varchar(200)` | ✓ |  | ชื่อหน่วยงาน |
| 4 | `is_active` | `boolean` | ✓ |  | ใช้งานอยู่หรือไม่ หน่วยงานที่ปิดแล้วไม่แสดงในตัวเลือกของฟอร์ม |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### users

**ผู้ใช้**: บัญชีผู้ใช้ บทบาท การล็อกบัญชีเมื่อรหัสผ่านผิด และประเภทบัญชี

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `username` | `varchar(100)` | ✓ | UK | ชื่อผู้ใช้สำหรับเข้าสู่ระบบ ห้ามซ้ำ |
| 3 | `password_hash` | `varchar(100)` | ✓ |  | ค่าแฮชของรหัสผ่าน (BCrypt) ไม่เก็บรหัสผ่านจริง บัญชีองค์กรเก็บค่าที่ใช้เข้าสู่ระบบไม่ได้ |
| 4 | `full_name` | `varchar(200)` | ✓ |  | ชื่อ-นามสกุล |
| 5 | `email` | `varchar(200)` |  |  | อีเมล ใช้ส่งอีเมลสรุปแจ้งเตือน |
| 6 | `role` | `varchar(40)` | ✓ |  | บทบาท ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 7 | `department_id` | `uuid` |  | FK → departments.id | หน่วยงานที่สังกัด |
| 8 | `is_active` | `boolean` | ✓ |  | บัญชีใช้งานได้หรือไม่ บัญชีที่ปิดเข้าสู่ระบบไม่ได้ |
| 9 | `must_change_password` | `boolean` | ✓ |  | ต้องเปลี่ยนรหัสผ่านก่อนใช้งาน (ครั้งแรกหรือหลังผู้ดูแลรีเซ็ต) |
| 10 | `failed_login_count` | `integer` | ✓ |  | จำนวนครั้งที่ใส่รหัสผ่านผิดติดกัน ครบ 5 ครั้งล็อกบัญชี |
| 11 | `locked_until` | `timestamptz` |  |  | ล็อกบัญชีถึงเวลานี้ (15 นาทีหลังผิดครบ 5 ครั้ง) |
| 12 | `auth_provider` | `varchar(20)` | ✓ |  | ประเภทบัญชี `LOCAL` บัญชีในระบบ หรือ `LDAP` บัญชีองค์กร |
| 13 | `external_id` | `varchar(200)` |  |  | รหัสบัญชีในระบบขององค์กร (LDAP/AD) ว่างสำหรับบัญชีในระบบ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### locations

**สถานที่**: อาคาร ชั้น ห้อง ที่ตั้งทรัพย์สิน ปิดใช้งานแทนการลบได้

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `code` | `varchar(20)` | ✓ | UK | รหัสสถานที่ ห้ามซ้ำ |
| 3 | `name` | `varchar(200)` | ✓ |  | ชื่อสถานที่ |
| 4 | `building` | `varchar(100)` |  |  | อาคาร |
| 5 | `floor` | `varchar(100)` |  |  | ชั้น |
| 6 | `room` | `varchar(100)` |  |  | ห้อง |
| 7 | `is_active` | `boolean` | ✓ |  | ใช้งานอยู่หรือไม่ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### asset_categories

**ประเภททรัพย์สิน**: ฮาร์ดแวร์หรือซอฟต์แวร์ อายุการใช้งานสำหรับคิดค่าเสื่อม รอบบำรุงรักษา และรหัสนำหน้าเลขครุภัณฑ์

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `code` | `varchar(20)` | ✓ | UK | รหัสประเภท ห้ามซ้ำ |
| 3 | `name` | `varchar(200)` | ✓ |  | ชื่อประเภท |
| 4 | `kind` | `varchar(40)` | ✓ |  | `HARDWARE` ฮาร์ดแวร์ หรือ `SOFTWARE` ซอฟต์แวร์ |
| 5 | `gov_code_prefix` | `varchar(20)` |  |  | รหัสนำหน้าเลขครุภัณฑ์ เช่น `7440-001` ใช้เสนอเลขครุภัณฑ์ถัดไป |
| 6 | `useful_life_years` | `integer` | ✓ |  | อายุการใช้งาน (ปี) สำหรับคิดค่าเสื่อมราคา 0 คือไม่คิดค่าเสื่อม |
| 7 | `maintenance_interval_months` | `integer` |  |  | รอบบำรุงรักษา (เดือน) ว่างคือไม่มีรอบ |
| 8 | `is_active` | `boolean` | ✓ |  | ใช้งานอยู่หรือไม่ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### vendors

**ผู้ขาย**: ชื่อ รหัส เบอร์ Service Desk และอีเมลของผู้ขาย

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `name` | `varchar(200)` | ✓ | UK | ชื่อผู้ขาย ห้ามซ้ำ |
| 3 | `vendor_code` | `varchar(50)` |  | UK | รหัสผู้ขาย ว่างได้ ถ้ามีห้ามซ้ำ ใช้จับคู่กับ QR ของผู้ขาย |
| 4 | `service_desk_phone` | `varchar(100)` |  |  | เบอร์ Service Desk |
| 5 | `email` | `varchar(200)` |  |  | อีเมลผู้ขาย |
| 6 | `contact_note` | `varchar(1000)` |  |  | หมายเหตุการติดต่อ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### contracts

**สัญญา**: สัญญาซื้อหรือบำรุงรักษากับผู้ขาย พร้อมวันเริ่มและวันสิ้นสุด

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `contract_no` | `varchar(100)` | ✓ | UK | เลขที่สัญญา ห้ามซ้ำ |
| 3 | `vendor_id` | `uuid` | ✓ | FK → vendors.id | ผู้ขายคู่สัญญา |
| 4 | `start_date` | `date` | ✓ |  | วันเริ่มสัญญา |
| 5 | `end_date` | `date` | ✓ |  | วันสิ้นสุดสัญญา |
| 6 | `description` | `varchar(1000)` |  |  | รายละเอียดสัญญา |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

---

## ทะเบียนทรัพย์สิน

### assets

**ทรัพย์สิน**: ทะเบียนทรัพย์สิน รหัส เลขครุภัณฑ์ ข้อมูลเครื่อง การซื้อ ประกัน License Key ผู้ถือ สถานที่ และสถานะ

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `asset_code` | `varchar(20)` | ✓ | UK | รหัสทรัพย์สิน เช่น `IT-000001` ระบบออกให้จาก sequence `asset_code_seq` ห้ามซ้ำ |
| 3 | `gov_asset_no` | `varchar(50)` |  | UK* | เลขครุภัณฑ์ราชการ ว่างได้ ถ้ามีห้ามซ้ำ |
| 4 | `category_id` | `uuid` | ✓ | FK → asset_categories.id | ประเภททรัพย์สิน |
| 5 | `brand` | `varchar(100)` | ✓ |  | ยี่ห้อ |
| 6 | `model` | `varchar(100)` | ✓ |  | รุ่น |
| 7 | `spec` | `varchar(2000)` |  |  | รายละเอียดสเปก |
| 8 | `serial_number` | `varchar(100)` |  | UK* | Serial Number ว่างได้ ถ้ามีห้ามซ้ำ |
| 9 | `purchase_date` | `date` |  |  | วันที่จัดซื้อ |
| 10 | `purchase_price` | `numeric(14,2)` |  |  | ราคาจัดซื้อ (บาท ทศนิยม 2 ตำแหน่ง) |
| 11 | `vendor_id` | `uuid` |  | FK → vendors.id | ผู้ขาย |
| 12 | `contract_id` | `uuid` |  | FK → contracts.id | สัญญาที่ซื้อ |
| 13 | `warranty_start` | `date` |  |  | วันเริ่มประกัน |
| 14 | `warranty_end` | `date` |  |  | วันสิ้นสุดประกัน ใช้แจ้งเตือนประกันใกล้หมด |
| 15 | `license_key` | `varchar(500)` |  |  | License Key แบบข้อความธรรมดา (คอลัมน์เดิม) เก็บไว้จนกว่าจะเข้ารหัสครบและทดสอบกู้คืนแล้ว ดู `docs/runbooks/license-key-encryption.md` |
| 16 | `license_expiry` | `date` |  |  | วันหมดอายุไลเซนส์ ใช้แจ้งเตือนไลเซนส์ใกล้หมด |
| 17 | `location_id` | `uuid` | ✓ | FK → locations.id | สถานที่ตั้งปัจจุบัน |
| 18 | `department_id` | `uuid` |  | FK → departments.id | หน่วยงานที่ดูแล |
| 19 | `holder_user_id` | `uuid` |  | FK → users.id | ผู้ถือปัจจุบัน ว่างเมื่ออยู่ในคลัง |
| 20 | `status` | `varchar(40)` | ✓ |  | สถานะ ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 21 | `status_before_repair` | `varchar(40)` |  |  | สถานะก่อนส่งซ่อม ใช้คืนสถานะเดิมเมื่อปิดงานซ่อม |
| 22 | `next_maintenance_date` | `date` |  |  | วันบำรุงรักษาครั้งถัดไป |
| 23 | `qr_raw` | `varchar(4000)` |  |  | ข้อความดิบที่อ่านได้จาก QR ของผู้ขาย |
| 24 | `notes` | `varchar(2000)` |  |  | หมายเหตุ |
| 25 | `license_key_encrypted` | `text` |  |  | License Key ที่เข้ารหัสแบบ AES-256-GCM |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### asset_attachments

**ไฟล์แนบทรัพย์สิน**: ชื่อ ชนิด และขนาดของรูปภาพหรือ PDF ตัวไฟล์อยู่ในตาราง asset_attachment_contents

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `asset_id` | `uuid` | ✓ | FK → assets.id | ทรัพย์สินเจ้าของไฟล์ |
| 3 | `file_name` | `varchar(200)` | ✓ |  | ชื่อไฟล์ตอนอัปโหลด |
| 4 | `content_type` | `varchar(100)` | ✓ |  | ชนิดไฟล์ (MIME) เช่น `image/jpeg`, `application/pdf` |
| 5 | `size_bytes` | `bigint` | ✓ |  | ขนาดไฟล์ (ไบต์) |
| 6 | `storage_key` | `varchar(200)` |  | UK | ชื่อไฟล์ในโฟลเดอร์ ใช้เฉพาะไฟล์รุ่นเก่า ระบบย้ายเข้าฐานข้อมูลตอนเริ่ม API แล้วล้างค่าเป็นว่าง |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### asset_attachment_contents

**ตัวไฟล์แนบ**: เนื้อไฟล์รูปภาพหรือ PDF แยกตารางเพื่อให้การดูรายการไฟล์ไม่ต้องโหลดตัวไฟล์

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `attachment_id` | `uuid` | ✓ | PK, FK → asset_attachments.id | ไฟล์แนบเจ้าของเนื้อไฟล์ เป็นทั้งคีย์หลักและคีย์นอก (หนึ่งต่อหนึ่ง) |
| 2 | `data` | `bytea` | ✓ |  | เนื้อไฟล์ |

---

## ความเคลื่อนไหว การยืม งานซ่อม และการจำหน่าย

### asset_movements

**ความเคลื่อนไหวทรัพย์สิน**: ประวัติที่เพิ่มอย่างเดียว ทุกการมอบหมาย คืนเข้าคลัง โอนย้าย ให้ยืม และรับคืน เพิ่มหนึ่งแถว

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `asset_id` | `uuid` | ✓ | FK → assets.id | ทรัพย์สินที่เคลื่อนไหว |
| 3 | `type` | `varchar(40)` | ✓ |  | ประเภทความเคลื่อนไหว ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 4 | `from_holder_id` | `uuid` |  | FK → users.id | ผู้ถือก่อน |
| 5 | `to_holder_id` | `uuid` |  | FK → users.id | ผู้ถือหลัง |
| 6 | `from_location_id` | `uuid` |  | FK → locations.id | สถานที่ก่อน |
| 7 | `to_location_id` | `uuid` |  | FK → locations.id | สถานที่หลัง |
| 8 | `from_department_id` | `uuid` |  | FK → departments.id | หน่วยงานก่อน |
| 9 | `to_department_id` | `uuid` |  | FK → departments.id | หน่วยงานหลัง |
| 10 | `loan_request_id` | `uuid` |  | FK → loan_requests.id | คำขอยืมที่ทำให้เกิดการให้ยืมหรือรับคืน |
| 11 | `performed_by` | `uuid` | ✓ | FK → users.id | ผู้ทำรายการ |
| 12 | `performed_at` | `timestamptz` | ✓ |  | วันเวลาที่ทำรายการ |
| 13 | `note` | `varchar(500)` |  |  | หมายเหตุ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

- `ix_asset_movements_asset_id_performed_at`: (asset_id, performed_at) index ค้นหา

### loan_requests

**คำขอยืม**: คำขอยืมอุปกรณ์ตามประเภท การอนุมัติหรือปฏิเสธ และการคืน

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `requester_id` | `uuid` | ✓ | FK → users.id | ผู้ขอยืม |
| 3 | `category_id` | `uuid` | ✓ | FK → asset_categories.id | ประเภทอุปกรณ์ที่ขอ |
| 4 | `asset_id` | `uuid` |  | FK → assets.id | เครื่องที่เจ้าหน้าที่เลือกให้ตอนอนุมัติ ว่างระหว่างรออนุมัติ |
| 5 | `purpose` | `varchar(500)` | ✓ |  | วัตถุประสงค์ |
| 6 | `start_date` | `date` | ✓ |  | วันเริ่มยืม |
| 7 | `due_date` | `date` | ✓ |  | วันกำหนดคืน ใช้แจ้งเตือนยืมเกินกำหนด |
| 8 | `status` | `varchar(40)` | ✓ |  | สถานะคำขอ ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 9 | `decided_by` | `uuid` |  | FK → users.id | เจ้าหน้าที่ผู้อนุมัติหรือปฏิเสธ |
| 10 | `decided_at` | `timestamptz` |  |  | วันเวลาที่พิจารณา |
| 11 | `decision_note` | `varchar(500)` |  |  | หมายเหตุการพิจารณา |
| 12 | `returned_at` | `timestamptz` |  |  | วันเวลาที่รับคืน |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### maintenance_records

**งานซ่อมและบำรุงรักษา**: งานแจ้งซ่อมและการบำรุงรักษาเชิงป้องกัน สถานะงาน ผลการซ่อม และค่าใช้จ่าย

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `asset_id` | `uuid` | ✓ | FK → assets.id | ทรัพย์สินที่ซ่อม |
| 3 | `kind` | `varchar(40)` | ✓ |  | `REPAIR` ซ่อม หรือ `PREVENTIVE` บำรุงรักษาเชิงป้องกัน |
| 4 | `symptom` | `varchar(1000)` | ✓ |  | อาการที่แจ้ง |
| 5 | `status` | `varchar(40)` | ✓ |  | สถานะงาน ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 6 | `reported_by` | `uuid` | ✓ | FK → users.id | ผู้แจ้ง |
| 7 | `assigned_to` | `uuid` |  | FK → users.id | เจ้าหน้าที่ผู้รับงาน |
| 8 | `vendor_ticket_no` | `varchar(100)` |  |  | เลขที่งานของผู้ขาย (เมื่อส่งผู้ขาย) |
| 9 | `cost` | `numeric(14,2)` |  |  | ค่าใช้จ่าย (บาท) |
| 10 | `resolution` | `varchar(1000)` |  |  | ผลการซ่อม |
| 11 | `reported_at` | `timestamptz` | ✓ |  | วันเวลาที่แจ้ง |
| 12 | `resolved_at` | `timestamptz` |  |  | วันเวลาที่ปิดงาน |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

- `ix_maintenance_records_asset_id_status`: (asset_id, status) index ค้นหา

### disposals

**การจำหน่าย**: การจำหน่ายทรัพย์สิน วิธี เหตุผล เลขหนังสืออนุมัติ และเงินที่ได้ ทรัพย์สินหนึ่งรายการจำหน่ายได้ครั้งเดียว

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `asset_id` | `uuid` | ✓ | FK → assets.id, UK | ทรัพย์สินที่จำหน่าย ห้ามซ้ำ |
| 3 | `method` | `varchar(40)` | ✓ |  | วิธีจำหน่าย ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 4 | `reason` | `varchar(1000)` | ✓ |  | เหตุผล |
| 5 | `approval_doc_no` | `varchar(100)` | ✓ |  | เลขที่หนังสืออนุมัติ |
| 6 | `disposed_at` | `date` | ✓ |  | วันที่จำหน่าย |
| 7 | `book_value_at_disposal` | `numeric(14,2)` |  |  | มูลค่าตามบัญชี ณ วันจำหน่าย (บาท) ระบบคำนวณให้ |
| 8 | `proceeds` | `numeric(14,2)` |  |  | เงินที่ได้จากการจำหน่าย (บาท) |
| 9 | `performed_by` | `uuid` | ✓ | FK → users.id | ผู้บันทึก |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

---

## การตรวจนับ การแจ้งเตือน และข้อมูลระบบ

### stock_counts

**รอบตรวจนับ**: รอบตรวจนับประจำปีงบประมาณ เปิดได้ครั้งละ 1 รอบ

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `name` | `varchar(200)` | ✓ |  | ชื่อรอบ |
| 3 | `fiscal_year` | `integer` | ✓ |  | ปีงบประมาณ (ค.ศ.) |
| 4 | `status` | `varchar(40)` | ✓ | UK* | `OPEN` กำลังตรวจนับ หรือ `CLOSED` ปิดรอบแล้ว |
| 5 | `opened_by` | `uuid` | ✓ | FK → users.id | ผู้เปิดรอบ |
| 6 | `opened_at` | `timestamptz` | ✓ |  | วันเวลาที่เปิดรอบ |
| 7 | `closed_at` | `timestamptz` |  |  | วันเวลาที่ปิดรอบ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

- `ux_stock_counts_one_open`: (status) ห้ามซ้ำ เฉพาะแถวที่ `((status)::text = 'OPEN'::text)`

### stock_count_items

**รายการตรวจนับ**: ทรัพย์สินแต่ละรายการในรอบ สถานที่ที่ควรอยู่ สถานที่ที่พบ และผลการตรวจ

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `stock_count_id` | `uuid` | ✓ | FK → stock_counts.id | รอบตรวจนับ |
| 3 | `asset_id` | `uuid` | ✓ | FK → assets.id | ทรัพย์สินที่ต้องตรวจ |
| 4 | `expected_location_id` | `uuid` | ✓ | FK → locations.id | สถานที่ตามทะเบียนตอนเปิดรอบ |
| 5 | `result` | `varchar(40)` | ✓ |  | ผลการตรวจ ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 6 | `found_location_id` | `uuid` |  | FK → locations.id | สถานที่ที่สแกนพบ |
| 7 | `scanned_by` | `uuid` |  | FK → users.id | ผู้สแกน |
| 8 | `scanned_at` | `timestamptz` |  |  | วันเวลาที่สแกน |
| 9 | `raw_scan` | `varchar(4000)` |  |  | ข้อความดิบที่สแกนได้ |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

- `ix_stock_count_items_stock_count_id_asset_id`: (stock_count_id, asset_id) ห้ามซ้ำ

- `ix_stock_count_items_stock_count_id_result`: (stock_count_id, result) index ค้นหา

### notifications

**การแจ้งเตือน**: การแจ้งเตือนของผู้ใช้แต่ละคน สถานะอ่านแล้ว และรายการที่รอส่งในอีเมลสรุป

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `user_id` | `uuid` | ✓ | FK → users.id | ผู้รับ |
| 3 | `type` | `varchar(40)` | ✓ |  | ประเภท ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 4 | `asset_id` | `uuid` |  | FK → assets.id | ทรัพย์สินที่เกี่ยวข้อง |
| 5 | `message` | `varchar(500)` | ✓ |  | ข้อความ |
| 6 | `link` | `varchar(200)` |  |  | ลิงก์ในระบบที่กดแล้วไปยังรายการ |
| 7 | `is_read` | `boolean` | ✓ |  | อ่านแล้วหรือไม่ |
| 8 | `dedup_key` | `varchar(200)` |  |  | กุญแจกันแจ้งเรื่องเดิมซ้ำ ของผู้ใช้คนเดียวกันห้ามซ้ำ |
| 9 | `email_pending` | `boolean` | ✓ |  | ยังรอส่งในอีเมลสรุปประจำวัน |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

- `ix_notifications_user_id_dedup_key`: (user_id, dedup_key) ห้ามซ้ำ เฉพาะแถวที่ `(dedup_key IS NOT NULL)`

- `ix_notifications_user_id_is_read`: (user_id, is_read) index ค้นหา

### refresh_tokens

**โทเค็นต่ออายุการเข้าสู่ระบบ**: ค่าแฮชของโทเค็นที่ใช้ต่ออายุการเข้าสู่ระบบ ไม่เก็บตัวโทเค็นจริง

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `user_id` | `uuid` | ✓ | FK → users.id | เจ้าของโทเค็น |
| 3 | `token_hash` | `varchar(64)` | ✓ | UK | ค่าแฮช SHA-256 ของโทเค็น (ฐาน 16) ห้ามซ้ำ |
| 4 | `expires_at` | `timestamptz` | ✓ |  | วันเวลาหมดอายุ |
| 5 | `revoked_at` | `timestamptz` |  |  | วันเวลาที่ยกเลิก (ออกจากระบบหรือออกโทเค็นใหม่แทน) |
| 6 | `replaced_by_id` | `uuid` |  |  | โทเค็นใหม่ที่ออกแทน (ไม่มีคีย์นอก) |
| 7 | `session_started_at` | `timestamptz` |  |  | เวลาที่ใส่รหัสผ่านเข้าสู่ระบบ ใช้ให้บัญชีองค์กรเข้าสู่ระบบใหม่เมื่อครบ `Ldap:SessionHours` |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

### audit_logs

**ประวัติการใช้งานระบบ**: ทุกการเพิ่ม แก้ไข ลบ การเข้าสู่ระบบ การส่งออกรายงาน และการดู License Key ไม่มีคีย์นอก เพื่อให้ประวัติอยู่แม้ข้อมูลที่อ้างถึงถูกลบ

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `bigint` | ✓ | PK | เลขลำดับ (bigint เพิ่มเอง) |
| 2 | `at` | `timestamptz` | ✓ |  | วันเวลาที่เกิดเหตุการณ์ |
| 3 | `user_id` | `uuid` |  |  | ผู้ทำรายการ (ไม่มีคีย์นอก) ว่างได้ เช่น เข้าสู่ระบบด้วยชื่อที่ไม่มีในระบบ |
| 4 | `action` | `varchar(40)` | ✓ |  | การกระทำ ดู[ค่าของรหัสสถานะ](#ค่าของรหัสสถานะ) |
| 5 | `entity_type` | `varchar(100)` | ✓ |  | ชนิดข้อมูลที่ถูกกระทำ เช่น `Asset` |
| 6 | `entity_id` | `varchar(100)` |  |  | รหัสข้อมูลที่ถูกกระทำ (ข้อความ) |
| 7 | `before` | `jsonb` |  |  | ค่าก่อนแก้ไข (JSON) ไม่เก็บรหัสผ่านและ License Key |
| 8 | `after` | `jsonb` |  |  | ค่าหลังแก้ไข (JSON) ไม่เก็บรหัสผ่านและ License Key |
| 9 | `ip` | `varchar(45)` |  |  | IP ของผู้ทำรายการ (IPv4 หรือ IPv6) |

- `ix_audit_logs_entity_type_entity_id`: (entity_type, entity_id) index ค้นหา

### system_settings

**การตั้งค่าระบบ**: ค่าตั้งแบบชื่อกับค่า ไม่มีความสัมพันธ์กับตารางอื่น

| # | คอลัมน์ | ชนิด | ห้ามว่าง | คีย์ | คำอธิบาย |
|--:|---|---|:-:|---|---|
| 1 | `id` | `uuid` | ✓ | PK | รหัสแถว (UUID v7) |
| 2 | `key` | `varchar(100)` | ✓ | UK | ชื่อค่าตั้ง ห้ามซ้ำ ดูรายการด้านล่าง |
| 3 | `value` | `varchar(1000)` | ✓ |  | ค่า (ข้อความ) |

และคอลัมน์ระบบ `created_at`, `updated_at`, `created_by`, `updated_by`

---

## v_asset_depreciation

**ค่าเสื่อมราคารายปี** (view): คำนวณทุกครั้งที่อ่าน จาก `assets` (ราคาและวันที่ซื้อ), `asset_categories` (อายุการใช้งาน) และ `disposals` (วันที่จำหน่าย) หนึ่งแถวต่อทรัพย์สินหนึ่งรายการต่อหนึ่งปีงบประมาณ

| # | คอลัมน์ | ชนิด | คำอธิบาย |
|--:|---|---|---|
| 1 | `asset_id` | `uuid` | ทรัพย์สิน (อ้างถึง assets.id) |
| 2 | `fiscal_year` | `integer` | ปีงบประมาณ (ค.ศ. ที่สิ้นสุด) |
| 3 | `period_start` | `date` | วันเริ่มคิดค่าเสื่อมในปีนั้น |
| 4 | `period_end` | `date` | วันสุดท้ายที่คิดค่าเสื่อมในปีนั้น |
| 5 | `amount` | `numeric` | ค่าเสื่อมราคาของปี (บาท) |
| 6 | `accumulated_end` | `numeric` | ค่าเสื่อมราคาสะสม ณ สิ้นงวด (บาท) |
| 7 | `book_value_end` | `numeric` | มูลค่าตามบัญชี ณ สิ้นงวด (บาท) ไม่ต่ำกว่า 1 บาท |

วิธีคำนวณ: ปีงบประมาณเริ่ม 1 ตุลาคม สิ้นสุด 30 กันยายน ค่าเสื่อมต่อปีเท่ากับ (ราคาซื้อ − 1) ÷ อายุการใช้งาน ปีแรกคิดตามจำนวนวันนับจากวันที่ซื้อ และหยุดคิดในวันที่จำหน่าย ทรัพย์สินที่ไม่มีวันที่ซื้อ ราคาไม่เกิน 1 บาท หรือประเภทไม่ได้กำหนดอายุการใช้งาน จะไม่มีแถวใน view

---

## ค่าของรหัสสถานะ

เก็บเป็นข้อความตัวพิมพ์ใหญ่คั่นด้วยขีดล่าง คำภาษาไทยคือคำที่แสดงบนหน้าจอ

| คอลัมน์ | ค่า |
|---|---|
| users.role | `ADMIN` ผู้ดูแลระบบ, `STAFF` เจ้าหน้าที่, `USER` ผู้ใช้ทั่วไป |
| users.auth_provider | `LOCAL` บัญชีในระบบ, `LDAP` บัญชีองค์กร |
| asset_categories.kind | `HARDWARE` ฮาร์ดแวร์, `SOFTWARE` ซอฟต์แวร์ |
| assets.status, assets.status_before_repair | `IN_USE` ใช้งาน, `SPARE` สำรอง, `REPAIR` ซ่อม, `DISPOSED` จำหน่าย |
| asset_movements.type | `ASSIGN` มอบหมาย, `UNASSIGN` คืนเข้าคลัง, `TRANSFER` โอนย้าย, `LOAN_OUT` ให้ยืม, `LOAN_RETURN` รับคืน |
| loan_requests.status | `PENDING` รออนุมัติ, `APPROVED` อนุมัติแล้ว (กำลังยืม), `REJECTED` ไม่อนุมัติ, `RETURNED` คืนแล้ว, `CANCELLED` ยกเลิก |
| maintenance_records.kind | `REPAIR` ซ่อม, `PREVENTIVE` บำรุงรักษาเชิงป้องกัน |
| maintenance_records.status | `OPEN` รอรับงาน, `IN_PROGRESS` กำลังซ่อม, `SENT_TO_VENDOR` ส่งผู้ขายแล้ว, `RESOLVED` เสร็จสิ้น, `CANCELLED` ยกเลิก |
| disposals.method | `SALE` ขาย, `AUCTION` ขายทอดตลาด, `EXCHANGE` แลกเปลี่ยน, `TRANSFER_OUT` โอนให้หน่วยงานอื่น, `DESTROY` ทำลาย |
| stock_counts.status | `OPEN` กำลังตรวจนับ, `CLOSED` ปิดรอบแล้ว |
| stock_count_items.result | `PENDING` ยังไม่ตรวจ, `FOUND` พบ, `MISPLACED` ผิดที่, `MISSING` ไม่พบ |
| notifications.type | `WARRANTY_EXPIRING` ประกันใกล้หมด, `LICENSE_EXPIRING` ไลเซนส์ใกล้หมด, `MAINTENANCE_DUE` ถึงรอบบำรุงรักษา, `LOAN_OVERDUE` ยืมเกินกำหนดคืน, `LOAN_REQUESTED` มีคำขอยืมใหม่, `REPAIR_REPORTED` มีการแจ้งซ่อม, `REQUEST_DECIDED` คำขอยืมได้รับการพิจารณาแล้ว |
| audit_logs.action | `CREATE` สร้าง, `UPDATE` แก้ไข, `DELETE` ลบ, `LOGIN_SUCCESS` เข้าสู่ระบบ, `LOGIN_FAILED` เข้าสู่ระบบไม่สำเร็จ, `ROLE_CHANGE` เปลี่ยนบทบาท, `EXPORT` ส่งออก, `LICENSE_KEY_REVEAL` ดู License Key, `LICENSE_KEY_MIGRATION` ย้าย License Key |

## ค่าตั้งใน system_settings

| key | ความหมาย | ตัวอย่างค่า |
|---|---|---|
| `alert.thresholds_days` | จำนวนวันล่วงหน้าที่แจ้งเตือนประกันและไลเซนส์ใกล้หมด (JSON array) | `[90,30,7]` |
| `alert.daily_run_time` | เวลาสแกนแจ้งเตือนและส่งอีเมลสรุปประจำวัน (เวลาไทย HH:mm) | `07:00` |
| `alert.email_recipients_role` | บทบาทที่ได้รับอีเมลสรุป | `STAFF` |
| `alert.last_run_date` | วันที่สแกนแจ้งเตือนครั้งล่าสุด ระบบเขียนเอง กันการสแกนซ้ำในวันเดียวกัน | `2026-12-22` |

## ออบเจกต์อื่นในฐานข้อมูล

| ออบเจกต์ | ใช้ทำอะไร |
|---|---|
| sequence `asset_code_seq` | ออกเลขลำดับของรหัสทรัพย์สิน (`IT-000001`) |
| คอลัมน์ระบบ `xmin` ของ assets | ตรวจว่ามีผู้อื่นแก้ข้อมูลก่อนหรือไม่ ถ้ามีระบบตอบ 409 |
| ตาราง `__EFMigrationsHistory` | Entity Framework จดว่ารัน migration ใดแล้ว |
| role `report_ro` | บัญชีอ่านอย่างเดียวที่ report-service ใช้อ่านข้อมูลออกรายงาน (`docker/postgres/init/01-report-role.sql`) |

## การปรับปรุงเอกสารนี้

เมื่อเพิ่มหรือแก้ตารางใน migration ให้แก้เอกสารนี้ และไฟล์ `.puml` ใน [docs/er-diagram](er-diagram/README.md) ให้ตรงกัน ตรวจกับฐานข้อมูลจริงได้ด้วย `docker compose exec postgres psql -U itasset -d itasset -c "\d+ ชื่อตาราง"`
