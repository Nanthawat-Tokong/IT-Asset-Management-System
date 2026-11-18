# ระบบจัดการวัสดุและครุภัณฑ์ไอที (IT Asset Management System) — Design Spec

- วันที่: 2026-11-18
- สถานะ: ร่าง รอผู้ใช้ตรวจ (อาจมีการปรับแก้เพิ่มเติม)

## 1. เป้าหมายและบริบท

ระบบทะเบียนทรัพย์สินไอทีแบบรวมศูนย์ผ่านเว็บ สำหรับ **หน่วยงานเดียว** ที่ใช้หลักเกณฑ์แบบราชการ/สถานศึกษา แทนการบันทึกด้วยเอกสารและ Excel เพื่อ:

- ติดตามสถานะ ตำแหน่ง และผู้ครอบครองทรัพย์สินให้ถูกต้องและเป็นปัจจุบัน
- บันทึกประวัติมอบหมาย ยืม-คืน โอนย้าย ซ่อมบำรุง และจำหน่ายตลอดอายุการใช้งาน
- ลดเวลาตรวจนับประจำปี (สแกน QR ผ่านมือถือ) และการจัดทำรายงาน
- ตรวจสอบย้อนหลังได้ (Audit Log)

เป็นโครงงานระยะ 14 สัปดาห์ มีส่งมอบเอกสาร คู่มือ และผลการทดสอบ

### ข้อตกลงที่ได้จากการคุยออกแบบ

| หัวข้อ | ข้อตกลง |
|---|---|
| ขอบเขต | 5 เฟส: แกนหลัก → ความเคลื่อนไหว → วงจรชีวิต → รายงาน → ตรวจนับ |
| ซอฟต์แวร์ลิขสิทธิ์ | เป็นทรัพย์สินประเภทหนึ่ง (kind = SOFTWARE) มีวันหมดอายุไลเซนส์ ใช้ระบบแจ้งเตือนเดียวกับประกัน ไม่ติดตาม seat |
| ผู้ใช้ทั่วไป | ดูทรัพย์สินที่ตนถือ ยื่นคำขอยืม แจ้งซ่อมของที่ตนถือ |
| การล็อกอิน | บัญชีภายในระบบ (ผู้ดูแลสร้างให้) ออกแบบ `IAuthProvider` เผื่อเชื่อม AD/LDAP/SSO ภายหลัง (ไม่ทำในโครงงานนี้) |
| ค่าเสื่อมราคา | แบบราชการ: เส้นตรง, ราคาซาก 1 บาท, อายุการใช้งานตามประเภท |
| แจ้งเตือน | ในระบบ + อีเมลสรุปรายวัน |
| QR | อ่าน QR เดิมที่ติดเครื่องแบบยืดหยุ่น + พิมพ์ฉลาก QR ของระบบให้ชิ้นที่ไม่มี |
| รายงาน | Jaspersoft (.jrxml) ผ่าน Java report-service เล็ก ๆ |

### นอกขอบเขต (ในโครงงานนี้)

- การเชื่อม AD/LDAP/SSO จริง (มีแค่จุดต่อ)
- การจัดการไลเซนส์แบบ seat/การติดตั้ง
- รองรับหลายองค์กร (multi-tenant)
- แอปมือถือ native (ใช้เว็บบนมือถือแทน)
- E2E test แบบเบราว์เซอร์ (เพิ่มได้ถ้ามีเวลา)
- แนบไฟล์/รูปภาพกับทรัพย์สิน

## 2. สถาปัตยกรรม

```
 เบราว์เซอร์ (PC / มือถือสแกน QR)
        │ HTTPS + JWT
        ▼
 ┌──────────────┐      ┌──────────────────┐
 │ React SPA    │─────▶│ ASP.NET Core API │──── SMTP ───▶ MailHog (dev) / SMTP องค์กร
 │ Vite+Tailwind│ /api │  (.NET 10 LTS)   │
 └──────────────┘      │  - Modules       │──── HTTP ───▶ ┌─────────────────┐
                       │  - BackgroundJob │               │ report-service  │
                       └───┬──────────┬───┘               │ Java + Jasper   │
                           │ EF Core  │ Serilog           └───────┬─────────┘
                           ▼          ▼                           │ JDBC (read-only)
                     ┌──────────┐  ┌──────┐   ┌─────────┐         │
                     │PostgreSQL│◀─┼──────┼───┼─────────┼─────────┘
                     └──────────┘  │ Loki │◀──│ Grafana │
                                   └──────┘   └─────────┘
```

### เทคโนโลยี

| ส่วน | เทคโนโลยี |
|---|---|
| Frontend | React + TypeScript (Vite), Tailwind CSS, TanStack Query, React Router, React Hook Form + Zod, Recharts, html5-qrcode |
| Backend | ASP.NET Core Web API (.NET 10 LTS), EF Core + Npgsql, FluentValidation, Serilog, BCrypt.Net |
| ฐานข้อมูล | PostgreSQL 16 |
| รายงาน | Java 21 + Spring Boot + JasperReports, ออกแบบ .jrxml ใน Jaspersoft Studio |
| Log | Serilog → Grafana Loki, ดูผ่าน Grafana |
| อีเมล (dev) | MailHog |
| ทดสอบ API | Postman collection, Swagger/OpenAPI |
| รันระบบ | Docker Compose |

### หลักการ

- **API เป็นทางเข้าเดียว** — frontend ไม่เรียก report-service ตรง; API ตรวจสิทธิ์ก่อนแล้ว proxy ไฟล์กลับ
- **report-service อ่านอย่างเดียว** — ใช้ Postgres role ที่มีแค่ `SELECT` และไม่เปิดพอร์ตออกนอก Docker network
- **Modular monolith** — แบ่งโมดูลตามฟีเจอร์: `Auth`, `Users`, `MasterData`, `Assets`, `Movements`, `Maintenance`, `Disposal`, `Notifications`, `Reports`, `StockCount`, `Audit` แต่ละโมดูลมี Endpoints / Services / DTOs / Validators ของตัวเอง
- **`IAuthProvider`** — ตอนนี้มี `LocalAuthProvider` ภายหลังเพิ่ม `LdapAuthProvider` ได้โดยไม่แตะโมดูลอื่น

### โครงสร้างโฟลเดอร์

```
/backend
  ItAsset.Api/            # Program.cs, Modules/<Feature>/..., Infrastructure/ (Db, Auth, Email, Jobs, Audit)
  ItAsset.Api.Tests/      # xUnit + Testcontainers
/frontend                 # React + Vite + TS + Tailwind
/report-service           # Spring Boot + JasperReports, src/main/resources/reports/*.jrxml
/docker                   # loki config, grafana provisioning, postgres init SQL
docker-compose.yml
/docs                     # spec, plan, ER, Use Case, คู่มือ, Postman collection
```

### สภาพแวดล้อมพัฒนา

- `docker compose up` → Postgres, Loki, Grafana, MailHog, report-service
- API (`dotnet watch`) และ frontend (`npm run dev`) รันบนเครื่องเพื่อ hot-reload
- ต้องติดตั้ง .NET 10 SDK (ปัจจุบันเครื่องยังไม่มี); Java ไม่ต้องลงในเครื่อง (report-service build ใน Docker)

## 3. โมเดลข้อมูล

```
departments ─┐        asset_categories ─┐      vendors ── contracts
             │                          │         │           │
users ───────┼──── assets ──────────────┘─────────┴───────────┘
  │          │       │  └── locations
  │          │       ├── asset_movements
  │          │       ├── loan_requests
  │          │       ├── maintenance_records
  │          │       ├── disposals            (1:1)
  │          │       └── stock_count_items ── stock_counts
  └── notifications, audit_logs, refresh_tokens       system_settings (key-value)
```

ทุกตารางมี `id` (uuid เว้นแต่ระบุ), `created_at`, `updated_at`, `created_by`, `updated_by` (ยกเว้นตาราง log)

### ข้อมูลหลัก

- **departments**: `code`, `name`, `is_active`
- **locations**: `code`, `name`, `building`, `floor`, `room`, `is_active`
- **asset_categories**: `code`, `name`, `kind` (HARDWARE | SOFTWARE), `gov_code_prefix` (เช่น `7440-001`), `useful_life_years`, `maintenance_interval_months` (nullable), `is_active`
- **vendors**: `name`, `vendor_code` (เช่น `SO-SM0168002`), `service_desk_phone`, `email`, `contact_note`
- **contracts**: `contract_no` (unique, เช่น `จพ.(สบส.) 038/2568`), `vendor_id`, `start_date`, `end_date`, `description`

### users

`username` (unique), `password_hash`, `full_name`, `email`, `role` (ADMIN | STAFF | USER), `department_id`, `is_active`, `must_change_password`, `failed_login_count`, `locked_until`, `auth_provider` (LOCAL; เผื่อ LDAP), `external_id`

**refresh_tokens**: `user_id`, `token_hash`, `expires_at`, `revoked_at`, `replaced_by_id`

### assets

| ฟิลด์ | หมายเหตุ |
|---|---|
| `asset_code` | ระบบสร้าง รูปแบบ `IT-000123` unique |
| `gov_asset_no` | เลขครุภัณฑ์ เช่น `7440-001-0001/68` (ระบบเสนอร่างจาก `gov_code_prefix` + ลำดับ + ปี พ.ศ. 2 หลัก, แก้ได้) |
| `category_id`, `brand`, `model`, `spec` | |
| `serial_number` | unique เมื่อไม่ว่าง (partial unique index) |
| `purchase_date`, `purchase_price` | `numeric(14,2)` |
| `vendor_id`, `contract_id` | nullable |
| `warranty_start`, `warranty_end` | |
| `license_key`, `license_expiry` | สำหรับ SOFTWARE |
| `location_id`, `department_id`, `holder_user_id` | ตำแหน่ง/ผู้ถือปัจจุบัน |
| `status` | IN_USE \| SPARE \| REPAIR \| DISPOSED |
| `status_before_repair` | ใช้คืนสถานะหลังซ่อมเสร็จ |
| `next_maintenance_date` | |
| `qr_raw` | ข้อความดิบจาก QR เดิม (ใช้จับคู่ตอนตรวจนับ) |
| `notes` | |
| `row_version` | optimistic concurrency (Postgres `xmin`) |

### ความเคลื่อนไหวและวงจรชีวิต

- **asset_movements**: `asset_id`, `type` (ASSIGN | UNASSIGN | TRANSFER | LOAN_OUT | LOAN_RETURN), `from_holder_id`, `to_holder_id`, `from_location_id`, `to_location_id`, `from_department_id`, `to_department_id`, `loan_request_id`, `performed_by`, `performed_at`, `note`
- **loan_requests**: `requester_id`, `category_id` (ประเภทที่ต้องการ), `asset_id` (กำหนดตอนอนุมัติ), `purpose`, `start_date`, `due_date`, `status` (PENDING | APPROVED | REJECTED | RETURNED | CANCELLED), `decided_by`, `decided_at`, `decision_note`, `returned_at`
- **maintenance_records**: `asset_id`, `kind` (REPAIR | PREVENTIVE), `symptom`, `status` (OPEN | IN_PROGRESS | SENT_TO_VENDOR | RESOLVED | CANCELLED), `reported_by`, `assigned_to`, `vendor_ticket_no`, `cost`, `resolution`, `reported_at`, `resolved_at`
- **disposals**: `asset_id` (unique), `method` (SALE | AUCTION | EXCHANGE | TRANSFER_OUT | DESTROY — ตามระเบียบพัสดุ), `reason`, `approval_doc_no`, `disposed_at`, `book_value_at_disposal`, `proceeds`
- **stock_counts**: `name`, `fiscal_year`, `status` (OPEN | CLOSED), `opened_by`, `opened_at`, `closed_at`
- **stock_count_items**: `stock_count_id`, `asset_id`, `expected_location_id` (snapshot), `result` (PENDING | FOUND | MISPLACED | MISSING), `found_location_id`, `scanned_by`, `scanned_at`, `raw_scan`; unique (`stock_count_id`, `asset_id`)

### แจ้งเตือน / Audit / ตั้งค่า

- **notifications**: `user_id`, `type` (WARRANTY_EXPIRING | LICENSE_EXPIRING | MAINTENANCE_DUE | LOAN_OVERDUE | LOAN_REQUESTED | REPAIR_REPORTED | REQUEST_DECIDED), `asset_id`, `message`, `link`, `is_read`, `dedup_key` (unique ต่อ user)
- **audit_logs** (`id` bigserial): `user_id`, `action` (CREATE | UPDATE | DELETE | LOGIN_SUCCESS | LOGIN_FAILED | EXPORT | ROLE_CHANGE ฯลฯ), `entity_type`, `entity_id`, `before` jsonb, `after` jsonb, `ip`, `at`
- **system_settings**: key-value เช่น `alert.thresholds_days = [90,30,7]`, `alert.daily_run_time = 07:00`, `alert.email_recipients_role = STAFF`

### กฎข้อมูล

1. **ไม่ลบทรัพย์สินจริง** — จำหน่ายแล้วเป็น DISPOSED และถูกล็อกแก้ไข ข้อมูลหลักใช้ `is_active` แทนการลบเมื่อมีการอ้างอิง
2. **สถานะ / ผู้ถือ / สถานที่ เปลี่ยนผ่าน action เท่านั้น** (movement, maintenance, disposal) ฟอร์มแก้ไขทรัพย์สินไม่มีฟิลด์เหล่านี้ (ยกเว้นตอนสร้าง)
3. **ค่าเสื่อมราคาไม่เก็บ** — คำนวณจาก SQL view `v_asset_depreciation` (ใช้ร่วมทั้ง API และ Jasper):
   - ฐาน = `purchase_price − 1`; ต่อปี = ฐาน / `useful_life_years`
   - ปีแรกคิดตามจำนวนวันจาก `purchase_date` ถึงสิ้นปีงบประมาณ
   - ปีงบประมาณ = 1 ต.ค. – 30 ก.ย. (ปีงบ พ.ศ. ตามปีที่สิ้นสุด)
   - มูลค่าตามบัญชีไม่ต่ำกว่า 1 บาท; ทรัพย์สินราคา ≤ 1 บาทไม่คิดค่าเสื่อม
   - หยุดคิด ณ วันจำหน่าย
4. **Audit Log อัตโนมัติ** ผ่าน EF Core `SaveChangesInterceptor` เก็บ before/after ของทุก entity ที่เปลี่ยน (ยกเว้นฟิลด์ลับ เช่น `password_hash`, `license_key` ถูก mask)
5. **Optimistic concurrency** บน assets → ชนกันตอบ 409
6. **QR ของระบบ** เข้ารหัส URL `https://<host>/a/IT-000123` (สแกนด้วยกล้องปกติเปิดหน้าทรัพย์สินได้)

## 4. Flow การทำงานหลัก

### 4.1 ลงทะเบียนทรัพย์สิน (Staff)

กรอกฟอร์ม หรือกด **"สแกน QR"** → `QrTextParser` ดึงค่าจากข้อความ:

| label ที่รองรับ (ไทย/อังกฤษ) | ฟิลด์ |
|---|---|
| หมายเลขเครื่อง, S/N, Serial | `serial_number` |
| ผลิตภัณฑ์ยี่ห้อ/รุ่น, Model | `brand` + `model` (คำแรก = ยี่ห้อ) |
| วันเริ่ม-วันครบกำหนดการรับประกัน | `warranty_start`, `warranty_end` (แปลง พ.ศ.→ค.ศ., ชื่อเดือนไทยเต็ม/ย่อ) |
| สัญญาบริการ | จับคู่ `contracts.contract_no` |
| บรรทัดแรก "บริษัท ... (รหัส)" | จับคู่ `vendors.vendor_code` / ชื่อ |
| Service Desk / Tel | `vendors.service_desk_phone` (ตอนเสนอสร้างใหม่) |
| ฝ่ายงาน/สาขา | จับคู่ `departments.name` |
| ขนาดหน้าจอ / อื่น ๆ | ต่อท้าย `spec` |

ค่าที่จับคู่ไม่ได้ → เสนอสร้าง vendor/contract ใหม่ หรือปล่อยว่าง ข้อความดิบเก็บใน `qr_raw` แล้วเจ้าหน้าที่ตรวจก่อนบันทึก ระบบสร้าง `asset_code` และเสนอ `gov_asset_no` ร่าง

ตัวอย่าง QR จริง (fixture สำหรับทดสอบ):

```
บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด (SO-SM0168002)
ติดต่อ แจ้งซ่อม Service Desk :
Voice 1133/Tel.02-202-1133

สัญญาบริการ : จพ.(สบส.) 038/2568
วันเริ่ม-วันครบกำหนดการรับประกัน : 1 เมษายน 2568 ถึง 31 มีนาคม 2571

ผลิตภัณฑ์ยี่ห้อ/รุ่น: HP ProDesk 400 G9 Small Form Factor
ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)
หมายเลขเครื่อง : 4CE509C1PX

ฝ่ายงาน/สาขา  : ฝ่ายพัฒนาระบบธุรกิจหลัก
```

ผลที่คาด: serial `4CE509C1PX`, brand `HP`, model `ProDesk 400 G9 Small Form Factor`, warranty 2025-04-01 → 2028-03-31, contract `จพ.(สบส.) 038/2568`, vendor code `SO-SM0168002`, department `ฝ่ายพัฒนาระบบธุรกิจหลัก`

### 4.2 มอบหมาย / โอนย้าย (Staff)

หน้าทรัพย์สิน → "มอบหมาย"/"คืนเข้าคลัง"/"โอนย้าย" → เลือกผู้ถือ/สถานที่/หน่วยงานใหม่ → สร้าง `asset_movements` + อัปเดต asset ใน transaction เดียว
- ASSIGN: SPARE → IN_USE (ต้องมีผู้ถือ)
- UNASSIGN: IN_USE → SPARE (ล้างผู้ถือ)
- TRANSFER: เปลี่ยนสถานที่/หน่วยงาน/ผู้ถือ สถานะคงเดิม

### 4.3 ยืม-คืน

1. User ยื่นคำขอ (ประเภท, วัตถุประสงค์, วันยืม, วันคืน) → PENDING → แจ้ง Staff
2. Staff **อนุมัติ** + เลือกเครื่อง SPARE ในประเภทนั้น → LOAN_OUT, asset IN_USE + ผู้ถือ = ผู้ยืม → แจ้งผู้ขอ; หรือ **ปฏิเสธ** พร้อมเหตุผล
3. Staff บันทึก **รับคืน** → LOAN_RETURN, asset SPARE, คำขอ RETURNED
4. เลยวันคืน → แจ้งเตือน LOAN_OVERDUE ผู้ยืม + Staff
5. User ยกเลิกคำขอได้ขณะ PENDING

### 4.4 แจ้งซ่อม / บำรุงรักษา

1. User แจ้งซ่อมเฉพาะของที่ตนถือ (Staff แจ้งให้ชิ้นใดก็ได้) → OPEN → แจ้ง Staff
2. Staff รับงาน → IN_PROGRESS; asset → REPAIR (เก็บ `status_before_repair`)
3. ถ้าอยู่ในประกัน: ปุ่ม "ส่งผู้ขาย" แสดงเบอร์ Service Desk + สัญญา, บันทึกเลขใบงาน → SENT_TO_VENDOR
4. เสร็จ → RESOLVED (ผลการซ่อม, ค่าใช้จ่าย); asset กลับ `status_before_repair`
5. PREVENTIVE: บันทึกเป็นงานที่เสร็จแล้ว → คำนวณ `next_maintenance_date` = วันที่ทำ + `maintenance_interval_months`

### 4.5 จำหน่าย (Staff/Admin)

แสดงมูลค่าตามบัญชี ณ วันจำหน่าย → กรอกวิธี เหตุผล เลขหนังสืออนุมัติ เงินที่ได้ → asset DISPOSED, ปิดคำขอยืม/งานซ่อมที่ค้าง (CANCELLED), ล้างผู้ถือ → ล็อกแก้ไข ถ้า asset อยู่ในรอบตรวจนับที่เปิดอยู่และยังเป็น PENDING การจำหน่าย **ไม่ถูกบล็อก** แต่ item นั้นถูกลบออกจากรอบ

### 4.6 ตรวจนับ (Staff, มือถือ)

1. เปิดรอบ → snapshot asset ที่ไม่ใช่ DISPOSED เป็น `stock_count_items` (PENDING) พร้อม `expected_location_id`
2. เลือก "สถานที่ที่กำลังตรวจ" → สแกนต่อเนื่อง
3. จับคู่ตามลำดับ: (a) URL QR ระบบ `/a/IT-…` → `asset_code`; (b) Serial ที่ parse ได้ → `serial_number`; (c) ข้อความดิบ = `qr_raw`
4. พบ → FOUND (ตรงสถานที่) หรือ MISPLACED (ต่างสถานที่) พร้อมเสียง/สั่น; สแกนซ้ำแจ้ง "สแกนแล้ว"; ไม่พบ → แสดงข้อความดิบ + ช่องค้นหาเอง
5. ปิดรอบ → PENDING ที่เหลือ = MISSING; ปิดแล้วแก้ไม่ได้; ออกรายงานผลตรวจนับ
6. เปิดได้ครั้งละ 1 รอบ

### 4.7 แจ้งเตือน

`BackgroundService` รันทุกวัน 07:00 (เวลาไทย):
- WARRANTY_EXPIRING / LICENSE_EXPIRING / MAINTENANCE_DUE: เมื่อเหลือ ≤ 90/30/7 วัน (ตั้งค่าได้) — `dedup_key = type:asset:threshold:date_target`
- LOAN_OVERDUE: เลยวันคืน แจ้งวันละครั้ง
- ผู้รับ: Staff + Admin ทุกคน (LOAN_OVERDUE รวมผู้ยืม)
- อีเมลสรุป 1 ฉบับต่อผู้รับต่อวัน (ถ้ามีรายการใหม่); ส่งล้มเหลว → log + ลองรอบถัดไป
- แจ้งเตือนจาก event (LOAN_REQUESTED, REPAIR_REPORTED, REQUEST_DECIDED) สร้างทันทีในระบบ (ไม่ส่งอีเมล)

## 5. หน้าจอ

| หน้า | สิทธิ์ |
|---|---|
| ล็อกอิน / เปลี่ยนรหัสผ่าน | ทุกคน |
| แดชบอร์ด | Admin, Staff |
| ของฉัน: ทรัพย์สินที่ถือ, ยื่นคำขอยืม, แจ้งซ่อม, ติดตามสถานะ | ทุกคน |
| ทรัพย์สิน: รายการ (ค้นหา/กรอง/เลือกหลายรายการ→พิมพ์ฉลาก), รายละเอียด (แท็บ: ข้อมูล / ความเคลื่อนไหว / ซ่อม / ค่าเสื่อม / Audit), ฟอร์ม + สแกน QR | Admin, Staff |
| คำขอยืม (คิว) / งานซ่อม (คิว) | Admin, Staff |
| จำหน่าย | Admin, Staff |
| รายงาน | Admin, Staff |
| ตรวจนับ (รายการรอบ, หน้าสแกนบนมือถือ, ผลรอบ) | Admin, Staff |
| ข้อมูลหลัก: ประเภท สถานที่ หน่วยงาน ผู้ขาย สัญญา | Admin, Staff |
| ผู้ใช้, ตั้งค่าระบบ, Audit Log | Admin |
| กระดิ่งแจ้งเตือน + หน้ารายการแจ้งเตือน | ทุกคน |

- UI ภาษาไทยทั้งหมด วันที่แสดง พ.ศ. (`dd MMM yyyy` ไทย) เก็บเป็น ISO ค.ศ.
- Responsive; หน้าสแกนและ "ของฉัน" ออกแบบมือถือเป็นหลัก

## 6. สิทธิ์การเข้าถึง

| การกระทำ | ADMIN | STAFF | USER |
|---|:-:|:-:|:-:|
| จัดการผู้ใช้/สิทธิ์, ตั้งค่าระบบ, ดู Audit Log | ✅ | ❌ | ❌ |
| จัดการข้อมูลหลัก | ✅ | ✅ | ❌ |
| เพิ่ม/แก้ไขทรัพย์สิน, มอบหมาย, โอนย้าย, อนุมัติยืม-คืน | ✅ | ✅ | ❌ |
| บันทึกซ่อม/บำรุงรักษา, จำหน่าย, ตรวจนับ | ✅ | ✅ | ❌ |
| รายงาน/แดชบอร์ด/ส่งออก | ✅ | ✅ | ❌ |
| ดูทรัพย์สินที่ตนถือ | ✅ | ✅ | ✅ |
| ยื่นคำขอยืม | ✅ | ✅ | ✅ |
| แจ้งซ่อมของที่ตนถือ | ✅ | ✅ | ✅ |

## 7. API

- REST prefix `/api/v1`; ตัวอย่าง:
  - `POST /auth/login`, `POST /auth/refresh`, `POST /auth/logout`, `POST /auth/change-password`
  - `GET /assets?q=&status=&categoryId=&locationId=&departmentId=&warrantyBefore=&page=&pageSize=&sort=`
  - `POST /assets`, `GET/PUT /assets/{id}`, `POST /assets/parse-qr`
  - `POST /assets/{id}/assign | /unassign | /transfer`
  - `GET /assets/{id}/movements | /maintenance | /depreciation | /audit`
  - `POST /loan-requests`, `POST /loan-requests/{id}/approve | /reject | /return | /cancel`
  - `POST /maintenance`, `POST /maintenance/{id}/start | /send-to-vendor | /resolve | /cancel`
  - `POST /assets/{id}/dispose`
  - `POST /stock-counts`, `POST /stock-counts/{id}/scans`, `POST /stock-counts/{id}/close`, `GET /stock-counts/{id}/items`
  - `GET /me/assets`, `GET /me/requests`
  - `GET /notifications`, `POST /notifications/{id}/read`, `POST /notifications/read-all`
  - `GET /dashboard/summary`
  - `GET /reports/{reportKey}?format=pdf|xlsx&...`
  - CRUD ข้อมูลหลัก `/categories`, `/locations`, `/departments`, `/vendors`, `/contracts`, `/users`, `/settings`, `GET /audit-logs`
- การเปลี่ยนสถานะเป็น action endpoint ไม่ใช่ PATCH status
- รายการแบ่งหน้า: `{ items, page, pageSize, total }`
- Error: RFC 7807 ProblemDetails + `errors` รายฟิลด์ (ข้อความไทย) + `traceId`
- 400 validation, 401 ไม่ได้ล็อกอิน, 403 สิทธิ์ไม่พอ, 404 ไม่พบ, 409 concurrency/สถานะไม่อนุญาต, 503 report-service ไม่พร้อม
- Swagger UI (dev) + Postman collection/environment ใน `/docs/postman`

## 8. ความปลอดภัย

- Access token JWT 15 นาที (ใน memory ฝั่ง frontend); refresh token 7 วันใน cookie HttpOnly + Secure + SameSite=Strict, หมุนเวียนทุกครั้ง, เก็บ hash, ตรวจจับการใช้ซ้ำ → revoke ทั้งสาย
- BCrypt work factor 12; รหัสผ่าน ≥ 8 ตัว; ผิด 5 ครั้งล็อก 15 นาที; ครั้งแรกบังคับเปลี่ยน
- Authorization policy ตามบทบาท + ตรวจระดับ resource (USER เข้าถึงเฉพาะของตน)
- Rate limit `/auth/login` (เช่น 10 ครั้ง/นาที/IP)
- CORS เฉพาะ origin frontend; HTTPS ใน production
- EF Core parameterized ทั้งหมด; report-service ใช้ DB role read-only
- Audit การล็อกอิน (สำเร็จ/ล้มเหลว), ส่งออกรายงาน, เปลี่ยนสิทธิ์
- ไม่ log รหัสผ่าน, token, license key

## 9. รายงาน (Jaspersoft)

| # | รายงาน | ตัวกรอง |
|---|---|---|
| 1 | ทะเบียนทรัพย์สิน | ประเภท, สถานที่, หน่วยงาน, สถานะ |
| 2 | ทะเบียนคุมครุภัณฑ์รายชิ้น + ค่าเสื่อมรายปีงบ | ทรัพย์สิน |
| 3 | สรุปค่าเสื่อมราคาประจำปีงบประมาณ | ปีงบ, ประเภท |
| 4 | ใกล้หมดประกัน/ไลเซนส์ | ภายใน N วัน |
| 5 | ประวัติซ่อมและค่าใช้จ่าย | ช่วงวันที่, ประเภท |
| 6 | ผลการตรวจนับประจำปี | รอบตรวจนับ |
| 7 | ทรัพย์สินที่จำหน่าย | ช่วงวันที่ |
| 8 | ฉลาก QR (A4 หลายดวง) | รายการ asset ที่เลือก |

- รูปแบบ PDF และ XLSX (ยกเว้น #8 PDF เท่านั้น); ฟอนต์ไทย (TH Sarabun New) ฝังใน report-service
- Flow: frontend → `GET /api/v1/reports/{key}` → API ตรวจสิทธิ์/parameter, audit EXPORT → `POST report-service/render {report, format, params}` → stream ไฟล์กลับ
- report-service: endpoint เดียว `/render`, compile .jrxml ตอน start แล้ว cache, ใช้ JDBC อ่านจาก view/ตาราง

**แดชบอร์ด** (API + Recharts ไม่ใช้ Jasper): จำนวนตามสถานะ, ตามประเภท, ตามหน่วยงาน, มูลค่ารวม/มูลค่าตามบัญชีรวม, ใกล้หมดประกัน 30 วัน, งานซ่อมค้าง, คำขอยืมรออนุมัติ

## 10. Log และ Monitoring

- Serilog structured JSON → Loki; labels: `app`, `env`, `level`; fields: `traceId`, `userId`, `path`, `statusCode`, `elapsedMs`
- report-service → Loki ผ่าน loki-logback-appender
- Grafana provisioned: datasource Loki + dashboard (อัตรา error, endpoint ช้า, ล็อกอินล้มเหลว, ผลรันงานแจ้งเตือน)
- Loki = log ระบบ (ดีบัก/ปฏิบัติการ); `audit_logs` ใน DB = ใครทำอะไรกับข้อมูล (หลักฐานตรวจสอบ) — แยกกันชัดเจน

## 11. การจัดการข้อผิดพลาด

- Middleware กลาง: `DomainException` → 409, `NotFoundException` → 404, `ValidationException` → 400, `DbUpdateConcurrencyException` → 409 ("ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่"), อื่น ๆ → 500 ข้อความทั่วไป + `traceId`
- Action ที่แตะหลายตารางอยู่ใน transaction เดียว
- report-service ล่ม/timeout (30 วิ) → 503 "ระบบรายงานไม่พร้อมใช้งาน" ส่วนอื่นใช้ได้ปกติ
- SMTP ล้มเหลว → log, แจ้งเตือนในระบบยังสร้าง, ลองส่งรอบถัดไป
- สแกนไม่พบ → แสดงข้อความดิบ + ค้นหาเอง
- Frontend: toast สำหรับ error, error รายฟิลด์ในฟอร์ม, 401 → refresh อัตโนมัติ ไม่ได้ → หน้าล็อกอิน; Error boundary ระดับหน้า

## 12. การทดสอบ

| ระดับ | เครื่องมือ | ครอบคลุม |
|---|---|---|
| Unit (backend) | xUnit + FluentAssertions | `QrTextParser` (fixture QR จริง + ผิดรูปแบบ), ค่าเสื่อม (ปีแรกตามวัน, ข้ามปีงบ, floor 1 บาท, หยุดเมื่อจำหน่าย), state transition ทรัพย์สิน/คำขอ/งานซ่อม, เกณฑ์แจ้งเตือน + dedup, แปลง พ.ศ., สร้างเลขครุภัณฑ์ |
| Integration (backend) | xUnit + Testcontainers (Postgres) + WebApplicationFactory | ทุก endpoint ผ่าน HTTP, สิทธิ์ 3 บทบาท (รวมกรณีห้าม), flow ยืม-คืน/ซ่อม/จำหน่าย/ตรวจนับ end-to-end, concurrency 409, audit log ถูกเขียน, view ค่าเสื่อม |
| report-service | JUnit | ทุก .jrxml compile + render ได้กับข้อมูลตัวอย่าง |
| Frontend | Vitest + React Testing Library | ฟอร์ม/validation, เมนูตามสิทธิ์, util วันที่ พ.ศ. |
| API manual | Postman + test scripts | หลักฐานผลทดสอบในเล่มโครงงาน |
| UAT | Test case + แบบประเมินความพึงพอใจ | สัปดาห์ 11–12 |

**Seed (dev)**: ผู้ใช้ 3 บทบาท, ประเภทพร้อมอายุการใช้งาน (คอมพิวเตอร์ 3 ปี ฯลฯ), สถานที่, หน่วยงาน, ผู้ขาย/สัญญาจากตัวอย่าง QR, ทรัพย์สินตัวอย่าง ~50 รายการ (รวม HP ProDesk 400 G9 `4CE509C1PX`)

## 13. เฟสการพัฒนา

| เฟส | เนื้อหา | สัปดาห์ (โดยประมาณ) |
|---|---|---|
| 0 | โครงโปรเจกต์, Docker Compose, สคริปต์รันเทสต์, Serilog→Loki | 5 |
| 1 แกนหลัก | Auth + ผู้ใช้/สิทธิ์, ข้อมูลหลัก, ทะเบียนทรัพย์สิน (ค้นหา/กรอง/QR parse), Audit Log | 5–6 |
| 2 ความเคลื่อนไหว | มอบหมาย/โอนย้าย, ยืม-คืน, แจ้งซ่อม/บำรุงรักษา, หน้า "ของฉัน" | 7–8 |
| 3 วงจรชีวิต | จำหน่าย, ค่าเสื่อม (view), แจ้งเตือน + อีเมล | 8–9 |
| 4 รายงาน | report-service + 8 รายงาน, แดชบอร์ด | 9–10 |
| 5 ตรวจนับ | รอบตรวจนับ, หน้าสแกนมือถือ, รายงานผล | 10 |

แต่ละเฟสต้องใช้งานได้และผ่านเทสต์ก่อนเริ่มเฟสถัดไป แผนการพัฒนาจะเขียนแยกทีละเฟส

## 14. ข้อสันนิษฐานที่ต้องยืนยันภายหลัง

- รูปแบบ QR ของผู้ขาย/สัญญาอื่นอาจต่างจากตัวอย่าง — parser ออกแบบให้เพิ่ม label ได้ง่าย ควรเก็บตัวอย่างเพิ่ม
- วิธีคิดค่าเสื่อมปีแรกตามจำนวนวัน — ยืนยันกับเจ้าหน้าที่พัสดุ/บัญชีของหน่วยงาน
- อายุการใช้งานตามประเภทเป็นค่าเริ่มต้นที่แก้ได้
- SMTP ขององค์กรสำหรับ production
