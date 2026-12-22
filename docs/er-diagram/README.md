# ER Diagram

ฐานข้อมูล PostgreSQL ของระบบจัดการวัสดุและครุภัณฑ์ไอที มี 19 ตาราง 1 view และคีย์นอก (foreign key) 37 คู่ แผนภาพสร้างจาก schema จริงของระบบ (`backend/ItAsset.Api/Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs`) แบ่งเป็น 5 ภาพ ส่วนรายละเอียดของทุกคอลัมน์ (ชนิดข้อมูล ห้ามว่าง คีย์ และความหมาย) อยู่ใน[พจนานุกรมข้อมูล](../DATA-DICTIONARY.md)

| แผนภาพ | เนื้อหา | ตารางที่แสดงรายละเอียด |
|---|---|---|
| [1](#1-ภาพรวม) | ภาพรวม | ทุกตาราง แสดงเฉพาะชื่อและความสัมพันธ์ |
| [2](#2-ข้อมูลหลักและทะเบียนทรัพย์สิน) | ข้อมูลหลักและทะเบียนทรัพย์สิน | departments, users, locations, asset_categories, vendors, contracts, assets |
| [3](#3-ความเคลื่อนไหวและการยืม-คืน) | ความเคลื่อนไหวและการยืม-คืน | loan_requests, asset_movements |
| [4](#4-งานซ่อม-การจำหน่าย-ไฟล์แนบ-และค่าเสื่อมราคา) | งานซ่อม การจำหน่าย ไฟล์แนบ และค่าเสื่อมราคา | maintenance_records, disposals, asset_attachments, asset_attachment_contents, v_asset_depreciation |
| [5](#5-การตรวจนับ-การแจ้งเตือน-และข้อมูลระบบ) | การตรวจนับ การแจ้งเตือน และข้อมูลระบบ | stock_counts, stock_count_items, notifications, refresh_tokens, audit_logs, system_settings |

## สัญลักษณ์ที่ใช้

แผนภาพใช้สัญลักษณ์แบบตีนกา (Crow's Foot) ปลายเส้นแต่ละด้านบอกจำนวนแถวของตารางฝั่งนั้น

| ปลายเส้น | ความหมาย |
|---|---|
| ขีดสองขีด | หนึ่งแถวเท่านั้น คีย์นอกห้ามว่าง |
| ขีดหนึ่งขีดกับวงกลม | ศูนย์หรือหนึ่งแถว คีย์นอกว่างได้ |
| วงกลมกับตีนกา | ศูนย์แถวหรือหลายแถว |

- **ข้อความบนเส้น** คือชื่อคอลัมน์คีย์นอก ตารางคู่เดียวกันที่มีคีย์นอกหลายคอลัมน์จะมีหลายเส้น เช่น asset_movements อ้างถึง users 3 คอลัมน์
- **เส้นทึบ** คือคีย์นอกที่ฐานข้อมูลบังคับ **เส้นประ** คือ view ที่คำนวณจากตารางอื่น หรือการอ้างอิงที่ไม่มีคีย์นอก
- **จุดหน้าชื่อคอลัมน์** หมายถึงห้ามว่าง (NOT NULL) คอลัมน์ที่ไม่มีจุดว่างได้
- **PK** คีย์หลัก **FK** คีย์นอก **UK** ค่าห้ามซ้ำ (unique)
- **กล่องสีเทาเส้นประ** ในภาพที่ 3 ถึง 5 คือตารางที่แสดงรายละเอียดในภาพที่ 2 แสดงไว้เพื่อให้เห็นว่าเส้นเชื่อมไปที่ใด
- ชนิดข้อมูลเป็นของ PostgreSQL `varchar` ย่อจาก `character varying` และ `timestamptz` ย่อจาก `timestamp with time zone`

## สิ่งที่ไม่ได้แสดงในภาพ

- คอลัมน์ `created_at`, `updated_at` (timestamptz ห้ามว่าง) และ `created_by`, `updated_by` (uuid) มีในทุกตาราง ยกเว้น audit_logs และ view ระบบเติมค่าให้เองทุกครั้งที่บันทึก สองคอลัมน์หลังไม่มีคีย์นอก
- คอลัมน์ระบบ `xmin` ของตาราง assets ใช้ตรวจว่ามีผู้อื่นแก้ข้อมูลก่อนหรือไม่ (UC-S05)
- sequence `asset_code_seq` ที่ใช้ออกรหัสทรัพย์สิน และตาราง `__EFMigrationsHistory` ที่ Entity Framework ใช้จดว่ารัน migration ใดแล้ว

## กติกาที่ใช้กับทุกตาราง

- คีย์หลักเป็น uuid ที่ระบบสร้างเอง (UUID v7) ยกเว้น audit_logs ใช้เลขลำดับ bigint
- คีย์นอกทุกตัวเป็น `ON DELETE RESTRICT` ลบข้อมูลที่ยังมีแถวอื่นอ้างถึงไม่ได้ ตรงกับ UC-S22 ที่ข้อมูลหลักซึ่งยังมีการอ้างถึงลบไม่ได้
- คอลัมน์ที่เก็บรหัสสถานะเก็บเป็นข้อความตัวพิมพ์ใหญ่คั่นด้วยขีดล่าง เช่น `IN_USE` ค่าทั้งหมดอยู่ใน[ค่าของคอลัมน์รหัสสถานะ](#ค่าของคอลัมน์รหัสสถานะ)

---

## 1. ภาพรวม

![ER Diagram ภาพรวม](1-overview.png)

| ตาราง | ชื่อ | เก็บข้อมูล |
|---|---|---|
| departments | หน่วยงาน | หน่วยงานในองค์กร ผู้ใช้และทรัพย์สินสังกัดหน่วยงานได้ ปิดใช้งานแทนการลบได้ |
| users | ผู้ใช้ | บัญชีผู้ใช้ บทบาท การล็อกบัญชีเมื่อรหัสผ่านผิด และประเภทบัญชี (ในระบบหรือบัญชีองค์กร) |
| locations | สถานที่ | อาคาร ชั้น ห้อง ที่ตั้งทรัพย์สิน ปิดใช้งานแทนการลบได้ |
| asset_categories | ประเภททรัพย์สิน | ฮาร์ดแวร์หรือซอฟต์แวร์ อายุการใช้งานสำหรับคิดค่าเสื่อม รอบบำรุงรักษา และรหัสนำหน้าเลขครุภัณฑ์ |
| vendors | ผู้ขาย | ชื่อ รหัส เบอร์ Service Desk และอีเมลของผู้ขาย |
| contracts | สัญญา | สัญญาซื้อหรือบำรุงรักษากับผู้ขาย พร้อมวันเริ่มและวันสิ้นสุด |
| assets | ทรัพย์สิน | ทะเบียนทรัพย์สิน รหัส เลขครุภัณฑ์ ข้อมูลเครื่อง การซื้อ ประกัน License Key ผู้ถือ สถานที่ และสถานะ |
| asset_attachments | ไฟล์แนบทรัพย์สิน | ชื่อ ชนิด และขนาดของรูปภาพหรือ PDF ตัวไฟล์อยู่ในตาราง asset_attachment_contents ส่วน storage_key มีค่าเฉพาะไฟล์รุ่นเก่าที่ยังไม่ได้ย้ายจากโฟลเดอร์ |
| asset_attachment_contents | ตัวไฟล์แนบ | เนื้อไฟล์รูปภาพหรือ PDF แยกตารางเพื่อให้การดูรายการไฟล์ไม่ต้องโหลดตัวไฟล์ |
| asset_movements | ความเคลื่อนไหวทรัพย์สิน | ทุกการมอบหมาย คืนเข้าคลัง โอนย้าย ให้ยืม และรับคืน พร้อมผู้ถือ สถานที่ และหน่วยงานก่อนและหลัง |
| loan_requests | คำขอยืม | คำขอยืมอุปกรณ์ตามประเภท การอนุมัติหรือปฏิเสธ และการคืน |
| maintenance_records | งานซ่อมและบำรุงรักษา | งานแจ้งซ่อมและการบำรุงรักษาเชิงป้องกัน สถานะงาน ผลการซ่อม และค่าใช้จ่าย |
| disposals | การจำหน่าย | การจำหน่ายทรัพย์สิน วิธี เหตุผล เลขหนังสืออนุมัติ และเงินที่ได้ |
| v_asset_depreciation | ค่าเสื่อมราคารายปี | view คำนวณค่าเสื่อมราคาแบบเส้นตรงของทรัพย์สินแต่ละรายการ แยกตามปีงบประมาณ |
| stock_counts | รอบตรวจนับ | รอบตรวจนับประจำปีงบประมาณ เวลาเปิดและปิดรอบ |
| stock_count_items | รายการตรวจนับ | ทรัพย์สินแต่ละรายการในรอบ สถานที่ที่ควรอยู่ สถานที่ที่พบ และผลการตรวจ |
| notifications | การแจ้งเตือน | การแจ้งเตือนของผู้ใช้แต่ละคน สถานะอ่านแล้ว และรายการที่รอส่งในอีเมลสรุป |
| refresh_tokens | โทเค็นต่ออายุการเข้าสู่ระบบ | ค่าแฮชของโทเค็นที่ใช้ต่ออายุการเข้าสู่ระบบ ไม่เก็บตัวโทเค็นจริง |
| audit_logs | ประวัติการใช้งานระบบ | ทุกการเพิ่ม แก้ไข ลบ การเข้าสู่ระบบ การส่งออกรายงาน และการดู License Key พร้อมค่าก่อนและหลัง |
| system_settings | การตั้งค่าระบบ | ค่าตั้งแบบชื่อกับค่า เช่น จำนวนวันแจ้งเตือนล่วงหน้า เวลาส่งสรุปประจำวัน และผู้รับอีเมลสรุป |

ตาราง users และ assets เป็นศูนย์กลาง ตารางที่บันทึกเหตุการณ์ (ยืม ซ่อม เคลื่อนย้าย จำหน่าย ตรวจนับ แจ้งเตือน) อ้างถึงทรัพย์สินที่เกี่ยวข้องและผู้ใช้ที่ทำรายการ ตาราง system_settings ไม่มีความสัมพันธ์กับตารางอื่น

---

## 2. ข้อมูลหลักและทะเบียนทรัพย์สิน

![ER Diagram ข้อมูลหลักและทะเบียนทรัพย์สิน](2-master-data.png)

| ตาราง.คีย์นอก | อ้างถึง | ความสัมพันธ์ | ความหมาย |
|---|---|---|---|
| users.department_id | departments | หน่วยงานหนึ่งมีผู้ใช้ได้หลายคน ผู้ใช้สังกัดหน่วยงานได้ไม่เกินหนึ่ง | หน่วยงานของผู้ใช้ |
| assets.department_id | departments | หน่วยงานหนึ่งมีทรัพย์สินได้หลายรายการ | หน่วยงานที่ดูแลทรัพย์สิน |
| assets.holder_user_id | users | ผู้ใช้หนึ่งถือทรัพย์สินได้หลายรายการ ทรัพย์สินที่อยู่ในคลังไม่มีผู้ถือ | ผู้ถือทรัพย์สิน |
| assets.location_id | locations | ทรัพย์สินทุกรายการต้องมีสถานที่ | ที่ตั้งทรัพย์สิน |
| assets.category_id | asset_categories | ทรัพย์สินทุกรายการต้องมีประเภท | ประเภททรัพย์สิน |
| assets.vendor_id | vendors | ไม่บังคับ | ผู้ขาย |
| assets.contract_id | contracts | ไม่บังคับ | สัญญาที่ซื้อ |
| contracts.vendor_id | vendors | สัญญาทุกฉบับต้องมีผู้ขาย ผู้ขายหนึ่งมีได้หลายสัญญา | คู่สัญญา |

ค่าห้ามซ้ำ: `users.username`, `departments.code`, `locations.code`, `asset_categories.code`, `vendors.name`, `contracts.contract_no` และ `assets.asset_code` ส่วน `assets.gov_asset_no`, `assets.serial_number`, `vendors.vendor_code` ว่างได้หลายแถว แต่ถ้ามีค่าต้องไม่ซ้ำ

หมายเหตุคอลัมน์ของ assets

- `asset_code` ระบบออกให้จาก sequence `asset_code_seq` ส่วน `gov_asset_no` คือเลขครุภัณฑ์ที่เจ้าหน้าที่กรอกหรือให้ระบบเสนอ
- `license_key_encrypted` เก็บ License Key แบบเข้ารหัส AES-256-GCM `license_key` เป็นคอลัมน์เดิมแบบข้อความธรรมดา เก็บไว้จนกว่าจะเข้ารหัสครบทุกแถวและทดสอบกู้คืนข้อมูลแล้ว
- `status_before_repair` จำสถานะก่อนส่งซ่อม เพื่อคืนสถานะเดิมเมื่อปิดงานซ่อม
- `qr_raw` เก็บข้อความดิบจาก QR ของผู้ขาย (UC-S04)

---

## 3. ความเคลื่อนไหวและการยืม-คืน

![ER Diagram ความเคลื่อนไหวและการยืม-คืน](3-movements-loans.png)

| ตาราง.คีย์นอก | อ้างถึง | ความสัมพันธ์ | ความหมาย |
|---|---|---|---|
| loan_requests.requester_id | users | บังคับ | ผู้ขอยืม |
| loan_requests.category_id | asset_categories | บังคับ | ประเภทอุปกรณ์ที่ขอ |
| loan_requests.asset_id | assets | ว่างได้ | เครื่องที่เจ้าหน้าที่เลือกให้ตอนอนุมัติ ว่างระหว่างรออนุมัติ |
| loan_requests.decided_by | users | ว่างได้ | เจ้าหน้าที่ผู้อนุมัติหรือปฏิเสธ |
| asset_movements.asset_id | assets | บังคับ | ทรัพย์สินที่เคลื่อนไหว |
| asset_movements.performed_by | users | บังคับ | ผู้ทำรายการ |
| asset_movements.from_holder_id, to_holder_id | users | ว่างได้ | ผู้ถือก่อนและหลัง |
| asset_movements.from_location_id, to_location_id | locations | ว่างได้ | สถานที่ก่อนและหลัง |
| asset_movements.from_department_id, to_department_id | departments | ว่างได้ | หน่วยงานก่อนและหลัง |
| asset_movements.loan_request_id | loan_requests | ว่างได้ | คำขอยืมที่ทำให้เกิดการให้ยืมหรือรับคืน |

asset_movements เป็นประวัติที่เพิ่มอย่างเดียว ทุกการมอบหมาย คืนเข้าคลัง โอนย้าย ให้ยืม และรับคืน (UC-S10, UC-S13, UC-S14) เพิ่มหนึ่งแถว ค่า from และ to ว่างได้เพราะแต่ละประเภทเปลี่ยนข้อมูลไม่เท่ากัน เช่น การคืนเข้าคลังมีผู้ถือเดิมแต่ไม่มีผู้ถือใหม่

---

## 4. งานซ่อม การจำหน่าย ไฟล์แนบ และค่าเสื่อมราคา

![ER Diagram งานซ่อม การจำหน่าย ไฟล์แนบ และค่าเสื่อมราคา](4-maintenance-disposal.png)

| ตาราง.คีย์นอก | อ้างถึง | ความสัมพันธ์ | ความหมาย |
|---|---|---|---|
| maintenance_records.asset_id | assets | บังคับ | ทรัพย์สินที่ซ่อมหรือบำรุงรักษา |
| maintenance_records.reported_by | users | บังคับ | ผู้แจ้งซ่อมหรือผู้บันทึกการบำรุงรักษา |
| maintenance_records.assigned_to | users | ว่างได้ | เจ้าหน้าที่ผู้รับงาน |
| disposals.asset_id | assets | บังคับ และห้ามซ้ำ | ทรัพย์สินหนึ่งรายการจำหน่ายได้ครั้งเดียว (หนึ่งต่อศูนย์หรือหนึ่ง) |
| disposals.performed_by | users | บังคับ | ผู้บันทึกการจำหน่าย |
| asset_attachments.asset_id | assets | บังคับ | ทรัพย์สินเจ้าของไฟล์ |
| asset_attachment_contents.attachment_id | asset_attachments | บังคับ | ไฟล์แนบเจ้าของเนื้อไฟล์ หนึ่งต่อหนึ่ง |
| v_asset_depreciation.asset_id | assets | view | ค่าเสื่อมราคาของทรัพย์สิน หนึ่งแถวต่อหนึ่งปีงบประมาณ |

v_asset_depreciation ไม่ได้เก็บข้อมูลเอง ทุกครั้งที่อ่านจะคำนวณจาก assets (ราคาและวันที่ซื้อ), asset_categories (อายุการใช้งาน) และ disposals (วันที่จำหน่าย) วิธีคำนวณ:

- ปีงบประมาณเริ่ม 1 ตุลาคม สิ้นสุด 30 กันยายน เรียกตามปี ค.ศ. ที่สิ้นสุด
- ค่าเสื่อมต่อปีเท่ากับ (ราคาซื้อ − 1) ÷ อายุการใช้งาน ปีแรกคิดตามจำนวนวันนับจากวันที่ซื้อ และหยุดคิดในวันที่จำหน่าย
- มูลค่าตามบัญชีไม่ต่ำกว่า 1 บาท ทรัพย์สินที่ไม่มีวันที่ซื้อ ราคาไม่เกิน 1 บาท หรือประเภทไม่ได้กำหนดอายุการใช้งาน จะไม่มีแถวใน view

---

## 5. การตรวจนับ การแจ้งเตือน และข้อมูลระบบ

![ER Diagram การตรวจนับ การแจ้งเตือน และข้อมูลระบบ](5-stock-count-system.png)

| ตาราง.คีย์นอก | อ้างถึง | ความสัมพันธ์ | ความหมาย |
|---|---|---|---|
| stock_counts.opened_by | users | บังคับ | ผู้เปิดรอบตรวจนับ |
| stock_count_items.stock_count_id | stock_counts | บังคับ | รอบที่รายการนี้อยู่ |
| stock_count_items.asset_id | assets | บังคับ | ทรัพย์สินที่ต้องตรวจ |
| stock_count_items.expected_location_id | locations | บังคับ | สถานที่ตามทะเบียนตอนเปิดรอบ |
| stock_count_items.found_location_id | locations | ว่างได้ | สถานที่ที่สแกนพบ |
| stock_count_items.scanned_by | users | ว่างได้ | ผู้สแกน |
| notifications.user_id | users | บังคับ | ผู้รับการแจ้งเตือน |
| notifications.asset_id | assets | ว่างได้ | ทรัพย์สินที่เกี่ยวข้อง |
| refresh_tokens.user_id | users | บังคับ | เจ้าของโทเค็น |
| audit_logs.user_id | users | ไม่มีคีย์นอก (เส้นประ) | ผู้ทำรายการ ว่างได้ เช่น การเข้าสู่ระบบด้วยชื่อผู้ใช้ที่ไม่มีในระบบ |

กติกาที่ฐานข้อมูลบังคับ

- เปิดรอบตรวจนับได้ครั้งละ 1 รอบ (unique index เฉพาะแถวที่ `status = 'OPEN'`)
- ทรัพย์สินหนึ่งรายการอยู่ในรอบเดียวกันได้ครั้งเดียว (`stock_count_id` กับ `asset_id` ห้ามซ้ำ)
- `notifications.dedup_key` ของผู้ใช้คนเดียวกันห้ามซ้ำ การสแกนแจ้งเตือนประจำวันจึงไม่สร้างการแจ้งเตือนเรื่องเดิมซ้ำ `email_pending` บอกว่ายังรอส่งในอีเมลสรุปประจำวัน
- audit_logs ไม่มีคีย์นอกไปที่ users และ `entity_id` เก็บเป็นข้อความ เพื่อให้ประวัติยังอยู่แม้ข้อมูลที่อ้างถึงถูกลบไปแล้ว `before` และ `after` เก็บค่าก่อนและหลังแก้ไขเป็น JSON โดยไม่เก็บรหัสผ่านและ License Key
- `refresh_tokens.replaced_by_id` ชี้ไปที่โทเค็นใหม่ที่ออกแทน (ไม่มีคีย์นอก) `session_started_at` คือเวลาที่ใส่รหัสผ่านเข้าสู่ระบบ ใช้ให้บัญชีองค์กรเข้าสู่ระบบใหม่เมื่อครบเวลาที่ตั้งไว้ (`Ldap:SessionHours` ค่าเริ่มต้น 12 ชั่วโมง)
- system_settings ใช้ชื่อค่าตั้ง `alert.thresholds_days`, `alert.daily_run_time`, `alert.email_recipients_role` และ `alert.last_run_date`

---

## ค่าของคอลัมน์รหัสสถานะ

ใช้คำเดียวกับที่แสดงบนหน้าจอ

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

---

## การแก้ไขแผนภาพ

แผนภาพเขียนด้วย [PlantUML](https://plantuml.com/ie-diagram) ในไฟล์ `.puml` ในโฟลเดอร์นี้ และใช้สไตล์ร่วมกันจาก `style.iuml` เมื่อเพิ่มหรือแก้ตารางใน migration ให้แก้ไฟล์ `.puml` ให้ตรงกัน แล้วสร้างภาพ PNG ใหม่ด้วย Docker ไม่ต้องติดตั้ง Java โดยใช้ฟอนต์ Sarabun ใน repo ให้ภาษาไทยแสดงถูกต้อง รันคำสั่งนี้จากโฟลเดอร์หลักของโปรเจกต์ใน Git Bash

```bash
MSYS_NO_PATHCONV=1 docker run --rm \
  -v "$(pwd)/docs/er-diagram:/work" \
  -v "$(pwd)/report-service/src/main/resources/fonts:/usr/share/fonts/truetype/sarabun:ro" \
  --entrypoint sh plantuml/plantuml:1.2024.7 \
  -c "fc-cache -f >/dev/null 2>&1; cd /work && java -jar /opt/plantuml.jar -tpng *.puml"
```

ถ้าคำสั่งแจ้ง `FileNotFoundException ... (Invalid argument)` แสดงว่าเขียนทับไฟล์ PNG เดิมไม่ได้ ให้ปิดภาพที่เปิดค้างไว้ หรือลบไฟล์ PNG นั้นก่อนแล้วรันใหม่

ภาพรวม (ภาพที่ 1) เขียนความสัมพันธ์ของ locations และ departments จากฝั่งตารางลูก เช่น `assets }o--|| locations` ความหมายเหมือน `locations ||--o{ assets` แต่ทำให้ PlantUML วางสองตารางนี้ไว้ใกล้ asset_movements และ stock_count_items เส้นจึงสั้นลง
