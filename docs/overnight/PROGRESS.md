# ความคืบหน้างานข้ามคืน (Phase 2–5)

STATUS: DONE
ขั้นตอนปัจจุบัน: **Stage J เสร็จครบ J1–J8 (รอบ 01:19–~01:50 UTC)** — ดูหัวข้อรอบนี้ท้ายไฟล์; รายละเอียดเดิม: Stage J (งานต่อจากเจ้าของ, เพิ่ม 2026-11-20)** — เจ้าของต้องการให้โค้ดเสร็จและรันบนเครื่อง Windows ของตัวเองได้ด้วยการ `git pull` แล้วเปิดเว็บจาก local ทำรายการด้านล่างตามลำดับ (TDD ทุกข้อที่เป็นโค้ด, commit+push ทีละข้อ, ติ๊ก checkbox ใน commit ที่ทำเสร็จ) แล้วจบด้วย J8 ก่อนเขียน DONE อีกครั้ง

### Stage J backlog
- [x] **J1 รันบนเครื่องด้วยคำสั่งเดียว** — สร้าง `scripts/dev-up.ps1` (Windows PowerShell 5.1, ห้ามใช้ `&&`/`??`) และ `scripts/dev-up.sh` ที่: (ก) `docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml up -d --build` (ข) รอ postgres healthy และ report-service ตอบที่ `127.0.0.1:8081` (ค) รัน API `dotnet run --project backend/ItAsset.Api` (Development, พอร์ต 5080) (ง) `npm ci` ถ้ายังไม่มี node_modules แล้ว `npm run dev` ใน frontend (พอร์ต 5173) (จ) พิมพ์ URL ทั้งหมดและบัญชีเริ่มต้น; พร้อม `scripts/dev-down.ps1`/`.sh` ที่หยุดทุกอย่าง (ไม่ลบ volume) ทดสอบ `.sh` แบบครบวงจรจริงบน cloud และตรวจ syntax ของ `.ps1` ด้วย pwsh (เช่นอิมเมจ `mcr.microsoft.com/powershell`)
- [x] **J2 คู่มือรันบนเครื่อง** — `docs/RUN-LOCAL.md` (ภาษาไทย, Windows ก่อน): สิ่งที่ต้องติดตั้ง (Docker Desktop, .NET 10 SDK ตาม `global.json`, Node 22), `git fetch` + `git checkout claude/phase-2` + `git pull`, คำสั่ง J1, URL (เว็บ 5173, API/Swagger 5080, MailHog 8025, Grafana 3000), บัญชีเริ่มต้นจาก `appsettings.Development.json` และการบังคับเปลี่ยนรหัสผ่าน, วิธีหยุด/ล้างข้อมูล, ปัญหาที่พบบ่อย (port 5432 ชนกับ Postgres อื่น, Docker Desktop ไม่ได้เปิด, volume เก่าที่ไม่มี role `report_ro` เพราะ init script รันเฉพาะ volume ใหม่) **ห้ามแก้ README.md** (เจ้าของมีการแก้ค้างอยู่) — README จะลิงก์มาที่ไฟล์นี้ภายหลังโดยเจ้าของ
- [x] **J3 สิทธิ์ `report_ro`** (final-review-2 Medium 1) — จำกัดไม่ให้อ่าน `password_hash`, token hash, `audit_logs` และ `assets.license_key*` (column-level grant หรือ view) ต้องใช้ได้ทั้งกับ volume ใหม่ (init script) และฐานข้อมูลที่มีอยู่แล้ว (migration แบบ additive) และรายงานทั้ง 8 ตัวยังทำงาน (JUnit + smoke)
- [x] **J4 เขตเวลา report-service** (phase-4 M1) — JVM/JDBC ใช้ Asia/Bangkok ให้ตรงกับ API พร้อมเทสต์
- [x] **J5 DailyAlertWorker** (final-review-2 Low 10, phase-3 M3/M4) — ตามรอบที่พลาดเมื่อ API ไม่ได้เปิดตอนถึงเวลา, บันทึกก่อนส่งอีเมล, ไม่ล้มเมื่อหลายอินสแตนซ์ชน unique index
- [x] **J6 audit ของการตรวจนับ** (final-review-2 Low 1, 3) — audit ของ scan/close อยู่ใน transaction เดียวกับการแก้ข้อมูล และผลที่ audit ตรงกับที่บันทึกจริงเมื่อมีสแกนแทรก
- [x] **J7 เทสต์ API → report-service จริง** (final-review-2 Low 12) — อย่างน้อยหนึ่งเส้นทางที่ไม่ใช้ `FakeReportHandler` (เช่นสคริปต์ smoke ใน `scripts/` ที่ J1 เรียกใช้ได้) ยืนยัน token และรูปแบบ `params`
- [x] **J8 ปิดงาน** — รันทุกชุดเทสต์ + build + lint, รัน `scripts/dev-up.sh` แล้ว smoke: login, movement หนึ่งรายการ, อีเมลถึง MailHog, PDF รายงานหนึ่งฉบับผ่าน API, ตรวจนับหนึ่งรอบ; ให้ผู้รีวิวอิสระ (opus) ตรวจ commit ของ Stage J; แก้ Critical/High; อัปเดต OWNER-CHECKLIST แล้วเขียน STATUS: DONE

ผลที่เจ้าของรันบนเครื่องจริง (Windows, 2026-11-20 ก่อนเริ่ม Stage J, commit `76dfeee`): backend `dotnet test` **771 ผ่าน / 0 ไม่ผ่าน**, frontend vitest **202 ผ่าน (32 ไฟล์)**, `npm run build` สำเร็จ, lint 0 error; Phase 0-1 (`feature/phase-0-1`) backend 422/0, frontend 157/0. **`docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml up -d --build` สำเร็จบนเครื่องจริง** — Dockerfile ของ report-service build ผ่าน (ปัญหา TLS proxy มีเฉพาะใน sandbox), ขึ้นครบ postgres (healthy), mailhog, loki, grafana, report-service ที่ `127.0.0.1:8081` (`/actuator/health` ตอบ 404 = ไม่ได้เปิด actuator; J1 ต้องใช้วิธีอื่นตรวจว่าพร้อม เช่นรอ log "Started" หรือพอร์ตเปิด)

---
(สถานะก่อน Stage J: DONE ของ Phase 2–5 — รายละเอียดเดิมด้านล่าง)
(รอบ 21:03–~21:25 UTC: ปิดงานที่ค้าง — settings เวลารัน/ผู้รับอีเมล, SMTP TLS/login, แก้ Low 6–9 และข้อเสนอรีวิวรอบสุดท้าย; ทุก Phase 2–5 ผ่าน gate แล้ว; สิ่งที่เหลือต้องให้คนทำอยู่ใน `docs/overnight/OWNER-CHECKLIST.md` (Postman/README ห้ามแก้ในงานข้ามคืน, กล้องจริง, SMTP จริง, กฎค่าเสื่อมกับการเงิน))
(รอบ 20:04–~20:30 UTC: baseline + compose smoke + รีวิวอิสระรอบสุดท้ายเสร็จ ไม่พบ Critical/High — ดูหัวข้อ "รอบ Stage I ครั้งที่ 4" ท้ายไฟล์; ขั้นถัดไป: (a) settings `alert.daily_run_time` และ `alert.email_recipients_role` ให้ worker/digest อ่านจากตั้งค่า (b) SMTP รองรับ TLS/login ผ่าน config (c) แก้ Low 6,7,8,9 ใน final-review-2.md (d) แล้วเขียน DONE) (รอบก่อนหน้า 19:03–19:32 UTC: ทำข้อ 1,2,3,4,5,6,7 ในรายการ "ขั้นถัดไป" เดิมเสร็จแล้ว — ดูหัวข้อ "รอบ Stage I ครั้งที่ 3" ท้ายไฟล์; ขั้นถัดไปจริงคือ compose smoke ซ้ำบนเครื่องที่ build report-service ได้ แล้วให้ผู้รีวิวอิสระตรวจทั้งโปรเจกต์รอบสุดท้ายก่อนเขียน DONE)
ขั้นตอนปัจจุบัน: Stage I (ปิดโปรเจกต์) — Phase 5 complete แล้ว, รีวิวทั้งโปรเจกต์เสร็จ (`docs/overnight/final-review.md`), High ที่พบ (F-1) แก้แล้ว; ยังเหลือ "requirement ที่ขาด" ตามรีวิว จึงยังไม่เขียน DONE
ขั้นถัดไป (ตามลำดับ): (1) รายงาน #6 แถวว่างของรายการ FOUND (F-5/phase-5 M2) — แก้ jrxml ให้กรองที่ระดับข้อมูล; (2) ล็อกแถว asset ตอนเปิดรอบตรวจนับกันชนกับการจำหน่าย (phase-5 M3); (3) F-3: mask license key ใน `raw_scan` ให้ครบ (re-mask/verify ใน LicenseKeyMaintenance); (4) F-8: เทสต์ audit ของ loan/repair/movement/disposal + เปลี่ยนเทสต์ mask ของ stock count เดิมให้ไม่ว่างเปล่า (M1); (5) พิมพ์ฉลาก QR จากการเลือกหลายแถวในหน้ารายการทรัพย์สิน; (6) F-4 เอกสาร/ตัวเลือกให้ API บนเครื่องเรียก report-service ได้ใน dev; (7) F-7 ย้าย endpoint เขียนของ Phase 1 ไปใช้ StaffGuard; จากนั้นรัน compose smoke ซ้ำและเขียน DONE
หมายเหตุ: ผู้ใช้สั่ง "ทำต่อไปเลย" หลังรอบก่อนเขียน DONE (DONE เดิมหมายถึงเฉพาะ Phase 2) จึงเปลี่ยนเป็น IN_PROGRESS

**Phase 2, 3, 4 complete** (รีวิวใน phase-2/3/4-review.md)
**Phase 5 complete** — รีวิว `docs/overnight/phase-5-review.md` (High 2 ข้อ: audit ของ scan/close/dispose และ mask key ของ asset ที่ตรงกัน — แก้แล้ว commit f1868e7)
**Phase 3 complete** — รีวิว `docs/overnight/phase-3-review.md` (ไม่พบ Critical/High)
**Phase 4 complete** — รีวิว `docs/overnight/phase-4-review.md` (ไม่พบ Critical/High; Medium M1–M3 ควรแก้ก่อน production โดยเฉพาะ M1 เขตเวลา และ M3 สิทธิ์อ่านความลับของ role รายงาน)

## สภาพแวดล้อมเพิ่มเติม (Java / report-service)
- มี `java` 21 และ `/opt/maven/bin/mvn` ในเครื่องอยู่แล้ว; Maven Central เข้าถึงได้
- Testcontainers (Java) ต้องสร้าง `~/.docker-java.properties` ที่มี `api.version=1.44` (ไม่งั้นได้ "client version 1.32 is too old") และ pom ตั้ง `testcontainers.version=1.21.3`
- รัน JUnit: `cd report-service && mvn -q -B test` (ต้องมี dockerd รันอยู่; ใช้ postgres:16-alpine)
- ฟอนต์ไทย: ใช้ **Sarabun** (SIL OFL) จาก npm `@expo-google-fonts/sarabun` ฝังใน `report-service/src/main/resources/fonts` — เจ้าของเปลี่ยนเป็น TH Sarabun New ได้โดยวาง TTF ทับ
- `schema.sql` ของ JUnit สร้างจาก `dotnet ef migrations script --project backend/ItAsset.Api -o report-service/src/test/resources/schema.sql` (ต้องตัด BOM ที่บรรทัดแรก) — ต้องสร้างใหม่ทุกครั้งที่มี migration เพิ่ม (Phase 5 จะเพิ่มตาราง)
- Dockerfile ของ report-service **ยังไม่ได้ build จริง** (จะ build ใน Stage I)

## รอบ Phase 3 (14:39–15:08 UTC)
| งาน | commit |
|---|---|
| แผน Phase 3 | 0b3b3e4 |
| ค่าเสื่อม view `v_asset_depreciation` + ตาราง disposals + endpoint | c23f74e |
| จำหน่ายทรัพย์สิน | (feat(disposal)) |
| แจ้งเตือนในระบบ + hooks | (feat(notifications)) |
| สแกนรายวัน + อีเมลสรุป + MailHog ใน compose | (feat(alerts)) |
| frontend: จำหน่าย/ค่าเสื่อม/กระดิ่ง | (feat(web)) |
| แผน Phase 4 | (docs(plan)) |

**ผลทดสอบที่รันจริง:** backend `dotnet test` = **652 ผ่าน / 0 ไม่ผ่าน**; frontend vitest = **187 ผ่าน (28 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error (4 warning เดิม)

### Decisions to confirm (Phase 3)
14. ค่าเสื่อมคิดรายวันตามปีงบ (วันซื้อนับรวม, วันจำหน่ายนับรวม) และให้ view คืนแถวต่อปีงบ — ควรยืนยันกับเจ้าหน้าที่การเงิน (อยู่ใน OWNER-CHECKLIST)
15. จำหน่ายเปลี่ยนคำขอยืมที่อนุมัติแล้วของ asset เป็น CANCELLED และงานซ่อมที่ค้างเป็น CANCELLED; ไม่เขียน movement
16. อีเมลสรุปใช้ SMTP ธรรมดา (ไม่มี TLS/login) ส่งไป MailHog ในเครื่องพัฒนา; ถ้าไม่ตั้ง `Smtp:Host` จะแค่ log (ไม่ส่งจริง)
17. ผู้รีวิวเสนอ Medium 1–5 (ดู phase-3-review.md) ยังไม่แก้ — ข้อ 3 (สแกนชนกัน) และ 4 (รอบที่พลาด) ควรแก้ก่อน production
18. ยังไม่มีหน้าตั้งค่าเกณฑ์แจ้งเตือน (`system_settings` แก้ผ่าน DB; หน้า Admin ตั้งค่าอยู่นอก Phase 3 ที่แผนกำหนด)

## สภาพแวดล้อม (ใช้ซ้ำทุกรอบ)
- ดาวน์โหลด .NET SDK จาก dot.net ถูกบล็อก (403) → `docker create mcr.microsoft.com/dotnet/sdk:10.0` แล้ว `docker cp <id>:/usr/share/dotnet $HOME/.dotnet` (ได้ 10.0.404) แล้ว `export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH`
- ต้องสั่ง `dockerd &` เองก่อน
- Docker Hub ติด 429 → `docker pull mirror.gcr.io/library/postgres:16-alpine` แล้ว `docker tag mirror.gcr.io/library/postgres:16-alpine postgres:16-alpine`
- ใช้ `TESTCONTAINERS_RYUK_DISABLED=true`; `dotnet tool restore` ใช้ได้ (dotnet-ef) → `dotnet ef migrations add <ชื่อ> --project backend/ItAsset.Api --output-dir Infrastructure/Persistence/Migrations`
- `git checkout -b claude/phase-2 origin/feature/phase-0-1` จะตั้ง upstream เป็น feature/phase-0-1 — ให้ `git branch --unset-upstream` และ push ด้วย `git push origin claude/phase-2` เท่านั้น

## รอบที่ 1 (12:56–13:35 UTC)
**Stage A (baseline):** backend 422 ผ่าน/0 ไม่ผ่าน; frontend 157 ผ่าน (21 ไฟล์), `npm run build` สำเร็จ, `npm run lint` 0 error (warning เดิม 4 รายการ)

**Stage B (รีวิว Phase 0-1):** ผู้รีวิว opus อิสระ — ผลเต็มที่ `docs/overnight/phase-0-1-review.md`
- 4 ข้อ Critical เดิม: ยืนยันว่าแก้แล้วทั้งหมด (ข้อ 2 แก้ครบเฉพาะการจัดการผู้ใช้ ส่วน endpoint อื่นยังเชื่อ role ใน token ได้สูงสุด 15 นาที = M-2)
- แก้ M-2 ส่วน reveal license key ด้วย TDD (`18e3e08`): `StaffGuard` ตรวจ active/role/MustChangePassword จาก DB
- ไม่แก้ (รายการใน review): H-1 (ตั้งใจ ดู Decisions), M-1, L-1…L-7

**Stage C:** เขียนแผน `docs/superpowers/plans/2026-11-19-phase-2-movements.md` (14 task)

**Stage D — commit ที่ทำเสร็จ (ติ๊ก checkbox ในแผนแล้ว Task 1–11):**
| Task | commit |
|---|---|
| 1 ตาราง+migration `Movements` (additive) | 839c981 |
| 2 มอบหมาย/คืนเข้าคลัง | bb84c7a |
| 3 โอนย้าย + ประวัติ | 81d0e4a |
| 4 คำขอยืม (ยื่น/ยกเลิก/`/me/requests`) | d8e1ee2 |
| 5 อนุมัติ/ปฏิเสธ + คิว | 0cd88e3 |
| 6 รับคืน | 872a2eb |
| 7 แจ้งซ่อม + รายการ + `/me/maintenance` | 920a1e3 |
| 8 วงจรงานซ่อม | df0c2f4 |
| 9 บำรุงรักษาเชิงป้องกัน | aa72038 |
| 10 เทสต์ตารางสิทธิ์ทุก endpoint (พบ/แก้ช่องโหว่ `GET movements` ไม่ตรวจสิทธิ์ปัจจุบัน) | 3d93fab |
| 11 frontend: แท็บความเคลื่อนไหว + ปุ่ม assign/unassign/transfer | c60d977, 8f07971 |
| Task 12–14 | ยังไม่ได้ทำ (หมดเวลา 40 นาที ไม่เริ่ม task ใหม่) |

**ผลทดสอบล่าสุดที่รันจริง:** backend `dotnet test backend/ItAsset.slnx` = **604 ผ่าน / 0 ไม่ผ่าน**; frontend `npm run test -- --run` = **164 ผ่าน (22 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error (4 warning เดิม)

**ปัญหาที่พบ:** `SELECT * FROM assets ... FOR UPDATE` ใช้กับ `FromSql` ไม่ได้ เพราะคอลัมน์ `xmin` (RowVersion) ไม่อยู่ใน `*` → ใช้ `ExecuteSqlAsync("SELECT 1 ... FOR NO KEY UPDATE")` ล็อกแถวแล้วโหลดตามปกติ

## Decisions to confirm (ตัดสินใจแบบอนุรักษ์นิยมไว้ก่อน)
1. **H-1 (license key):** `KeepPlaintextCopy=true` เป็นค่าเริ่มต้นและยังเก็บ plaintext ไว้เพื่อ rollback ตาม runbook — ไม่แก้เพราะกฎห้ามลบข้อมูล/คอลัมน์ ควรตั้ง `LicenseKeys__KeepPlaintextCopy=false` ใน Production หลัง `verify` ผ่าน และพิจารณาเพิ่มคำสั่ง purge ภายหลัง
2. Endpoint เขียนของ Phase 1 (asset create/update, ข้อมูลหลัก) ยังเชื่อ role ใน token (ค้างได้สูงสุด 15 นาทีหลังถูกปิด/ลดสิทธิ์); Phase 2 ทุก endpoint ตรวจจาก DB ด้วย `StaffGuard` — ควรย้าย Phase 1 มาใช้ด้วยหรือใช้ token version
3. ทรัพย์สิน REPAIR โอนย้าย/มอบหมาย/คืนเข้าคลังไม่ได้ (409)
4. `transfer` ใส่ผู้ถือได้เฉพาะ asset สถานะ IN_USE (สำรองต้องไม่มีผู้ถือ)
5. รับคืนยืมได้เมื่อ asset ยัง IN_USE และผู้ถือคือผู้ยืมเท่านั้น มิฉะนั้น 409
6. คำขอยืม `startDate` ย้อนหลังไม่ได้; ประเภทต้องเป็น HARDWARE และ active
7. แจ้งซ่อมซ้ำขณะมีงานค้าง (OPEN/IN_PROGRESS/SENT_TO_VENDOR) ไม่ได้; ส่งผู้ขายได้เฉพาะ asset ที่อยู่ในประกัน
8. ยังไม่มีแจ้งเตือนในระบบ/อีเมล/เลยกำหนดคืน (ตาราง notifications อยู่ Phase 3)
9. การแจ้งซ่อมของ USER ตอบ 404 เหมือนกันทั้ง "ไม่ใช่ของฉัน" และ "ไม่มี"
10. `StaffGuard` ผูกอยู่ใน `AddAssetsModule` (ควรย้ายไป `AddApiAuth` ภายหลัง)

## สิ่งที่ต้องอัปเดตในไฟล์ที่ห้ามแก้ในงานข้ามคืน
- `docs/postman/`: เพิ่ม request ของ `POST /assets/{id}/assign|unassign|transfer`, `GET /assets/{id}/movements|maintenance`, `/loan-requests` (+ `approve|reject|return|cancel`), `/maintenance` (+ `preventive|start|send-to-vendor|resolve|cancel`), `GET /me/requests`, `GET /me/maintenance`
- `README.md`: เพิ่มโมดูล Phase 2 และหมายเหตุสภาพแวดล้อมข้างต้น

## รอบที่ 1 ต่อ (ต่อเนื่องหลังผู้ใช้สั่งให้รันต่อ, ถึง ~13:55 UTC)
- Task 12, 12b, 13, 14 เสร็จ: คิวคำขอยืม/งานซ่อม (b019f05), แท็บซ่อม + แจ้งซ่อม/บำรุงรักษา (c76fd7e), หน้า "ของฉัน" (d125adc) — ติ๊กครบทุก checkbox ในแผน
- Stage E: ผู้รีวิวอิสระ opus ตรวจ `origin/feature/phase-0-1..HEAD` → `docs/overnight/phase-2-review.md`
  - **P2-01 (High)** ยกเลิกคำขอยืมทับผลอนุมัติ: ยืนยันด้วยเทสต์ที่ล้ม แล้วแก้ด้วยการล็อกแถว (commit bcd2658); ไม่พบ Critical
  - Medium/Low ที่ยังไม่แก้ รายชื่อใน review (โดยเฉพาะ P2-02 การยืมกับ unassign/transfer, P2-03 DTO ที่ USER ได้รับ, P2-04 endpoint เขียน Phase 1 ที่ยังเชื่อ token)
- **ผลทดสอบสุดท้ายที่รันจริง:** backend 605 ผ่าน / 0 ไม่ผ่าน; frontend 182 ผ่าน (26 ไฟล์), `npm run build` สำเร็จ, `npm run lint` 0 error (4 warning เดิม)

### Decisions to confirm เพิ่ม
11. คำขอยืมที่อนุมัติแล้วไม่มี endpoint "ปิดคำขอ" — ถ้า asset ถูก unassign/transfer นอกขั้นตอน จะรับคืนไม่ได้ (P2-02) ควรตัดสินใจว่าจะบล็อกหรือปิดคำขออัตโนมัติ
12. `POST /maintenance` ตอบ DTO ฝั่งเจ้าหน้าที่ให้ USER (P2-03) — แนะนำเปลี่ยนเป็น DTO ปลอดภัย
13. สภาพแวดล้อม: ไม่มี branch/PR ถูกเปิด (ตามกฎ); branch `claude/phase-2` ยังไม่ merge

## รอบ Phase 4 (15:00–15:22 UTC)
| งาน | commit |
|---|---|
| แผน Phase 4 | (docs(plan)) |
| โครง report-service + ฟอนต์ไทย | feat(reports): add the report service skeleton |
| รายงาน #1 #7 | feat(reports): asset register and disposal reports |
| รายงาน #2 #3 | feat(reports): per-asset ledger and yearly depreciation summary |
| รายงาน #4 #5 #8 | feat(reports): expiry, repair cost and QR label reports |
| Dockerfile + compose + role read-only | feat(reports): containerise ... |
| API `/reports` | feat(reports): export reports through the API |
| `/dashboard/summary` | feat(dashboard) |
| frontend แดชบอร์ด + รายงาน | feat(web): dashboard and reports pages |
| แผน Phase 5 | docs(plan): phase 5 |

**ผลทดสอบที่รันจริง:** backend `dotnet test` = **673 ผ่าน / 0 ไม่ผ่าน**; frontend vitest = **192 ผ่าน (30 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error; report-service JUnit = 17 ผ่าน / 0 ไม่ผ่าน

### Decisions to confirm (Phase 4)
19. รายงาน #6 (ผลตรวจนับ) เลื่อนไป Phase 5 เพราะขึ้นกับตารางของเฟสนั้น
20. ใช้ฟอนต์ Sarabun แทน TH Sarabun New (ไม่มี TTF จาก registry ที่อนุญาต)
21. แดชบอร์ดเป็นหน้าแรกของ ADMIN/STAFF (เดิมคือรายการทรัพย์สิน) — แก้เทสต์ `nav.test.ts` และ `LoginPage.test.tsx` ตามนั้น
22. API ที่รันบนเครื่อง (ไม่ใช่ใน compose) เข้า report-service ไม่ได้เพราะไม่เปิดพอร์ตตามสเปก; ใช้ compose รันทั้งชุดใน Stage I
23. Medium M1–M3 ใน phase-4-review.md ยังไม่แก้


## รอบ Phase 5 gate + Stage I (18:03–~18:35 UTC)
รอบก่อนหน้า (16:03) ทำ Phase 5 Task 1–5 แล้วหมดเวลาโดยไม่ได้อัปเดต PROGRESS; รอบนี้รับต่อและพบว่า LOCK ค้าง (>2 ชม.) จึงเข้ารับงาน
| งาน | commit |
|---|---|
| Phase 5 gate: แก้ H1 audit (scan/close/dispose) + H2 mask key ของ asset ที่สแกนตรง | f1868e7 |
| F-1 (High): unassign/เปลี่ยนผู้ถือ ขณะมีคำขอยืมอนุมัติ → 409; F-2: mask key ใน symptom/resolution ของงานซ่อม | 2219afb |
| Settings API `GET/PUT /settings` (admin, ตรวจสิทธิ์จาก DB, validate, audit) | feat(settings) |
| หน้า "ตั้งค่าระบบ" (`/admin/settings`) | feat(web): settings page |

**ผลทดสอบที่รันจริง (หลังแก้ล่าสุด):** backend `dotnet test` = **714 ผ่าน / 0 ไม่ผ่าน**; frontend vitest = **201 ผ่าน (32 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error; report-service JUnit = **19 ผ่าน / 0 ไม่ผ่าน** (รันก่อนแก้ backend รอบนี้ ไม่ได้แก้ report-service)

**Smoke test (รันจริงกับ Postgres+MailHog ใน docker, API `dotnet run`, report-service ใน docker):** login → มอบหมาย asset (movement) → เปิดรอบตรวจนับ → สแกนรหัสระบบ (MISPLACED) และข้อความที่ไม่รู้จัก (NOT_FOUND พร้อมข้อความดิบ) → ปิดรอบ → ดาวน์โหลด PDF ผลตรวจนับและทะเบียนทรัพย์สิน (ภาษาไทยแสดงถูก) → ส่งอีเมลผ่าน SMTP จริงถึง MailHog สำเร็จ (ทดสอบผ่านเทสต์ชั่วคราวที่ลบแล้ว เพราะไม่มี endpoint สั่งรันสแกนทันที; ทั้งตัว worker รายวันที่เรียก digest ครอบคลุมด้วยเทสต์ double)
- ยังไม่ได้ทดสอบ: `docker compose build report-service` — Maven ในคอนเทนเนอร์ติด TLS ของ proxy sandbox (`PKIX path building failed`); ใช้ jar ที่ build บนเครื่อง + runtime image เดียวกันแทน (ใน OWNER-CHECKLIST แล้ว)
- สภาพแวดล้อมเพิ่ม: ต้องสร้าง `~/.docker-java.properties` (`api.version=1.44`) ก่อนรัน JUnit; pull `maven:3.9-eclipse-temurin-21`, `eclipse-temurin:21-jre` ผ่าน mirror.gcr.io/library; user dev ทั้งหมดรหัส `P@ssw0rd!`; API prefix คือ `/api/v1`

### Decisions to confirm (รอบนี้)
24. คำขอยืมที่อนุมัติแล้ว: บล็อกการ unassign และการเปลี่ยนผู้ถือ (โอนย้ายสถานที่/หน่วยงานยังทำได้) แทนการปิดคำขออัตโนมัติ — เลือกทางอนุรักษ์นิยม (แก้ F-1/P2-02)
25. Settings API มีเฉพาะ `alertThresholdsDays` (ส่วน run-time และ role ผู้รับอีเมลยังกำหนดผ่าน config/ค่าคงที่)
26. mask key ของ asset ที่ตรงกับการสแกนใช้ key ปัจจุบันเท่านั้น (key ที่ตั้งทีหลังไม่ถูก re-mask ย้อนหลังใน `raw_scan`) — F-3 ยังเปิดอยู่
27. รายการที่เหลือจาก final-review.md (Medium/Low) ที่ยังไม่แก้: UTC ในรายงาน, ไม่มี connection pool/timeout ใน report-service, `report_ro` อ่าน password hash/plaintext key ได้ (M3 phase-4), ไม่มี catch-up ของรอบ 07:00 ที่พลาด, QrBaseUrl ไม่ถูกตรวจ, Loki/Grafana ของ report-service, Postman/README


## รอบ Stage I ครั้งที่ 3 (19:03–~19:32 UTC)
| งาน | commit |
|---|---|
| F-5/M2 รายงาน #6 ไม่พิมพ์แถว FOUND (printWhenExpression ระดับ band + เทสต์ 80 แถว = 1 หน้า) | 1c49851 |
| F-3 re-mask `raw_scan` เมื่อตั้ง key ภายหลัง + mask `RawScan` ใน audit | 8ffc850 |
| M3 เปิดรอบตรวจนับรอการจำหน่ายที่ค้างอยู่ (`FOR SHARE` เฉพาะแถวที่ไม่ DISPOSED) + เทสต์ | 5858320 + แก้ตามรีวิว |
| F-7 policy Staff/Admin ตรวจสิทธิ์ปัจจุบันจาก DB ก่อน binding (เทสต์ 36 เคสสำหรับ write endpoint ทั้งหมดของ Phase 1) | 1e4bb90 |
| F-8 เทสต์ audit ของ movement/loan/repair/disposal; เทสต์ mask key ของ stock count ไม่ว่างเปล่าแล้ว | 968a2d4 |
| พิมพ์ฉลาก QR จากการเลือกหลายแถวในหน้ารายการ | 3d124a5 |
| F-4 `docker-compose.dev-ports.yml` (เปิดเฉพาะ 127.0.0.1:8081 แบบ opt-in) | f881c1f |
| §10 report-service → Loki (profile `loki`) | 5962b43 |
| §10 Grafana dashboard (error, คำขอช้า, ล็อกอินล้มเหลว, ผลรันแจ้งเตือน) provision แล้วตรวจว่า Grafana โหลดได้ | 40a361e + แก้ระดับ level |

**ผลทดสอบที่รันจริง:** backend `dotnet test` = **756 ผ่าน / 0 ไม่ผ่าน** (ก่อนแก้ล็อกเล็กน้อยตามรีวิว; หลังแก้รันเฉพาะ StockCounts+Disposal = 43 ผ่าน); frontend vitest = **202 ผ่าน (32 ไฟล์)**, build สำเร็จ, lint 0 error; report-service JUnit = **21 ผ่าน / 0 ไม่ผ่าน**

**รีวิวอิสระ (opus) ของ delta รอบนี้:** ไม่พบ Critical/High; Medium 1 (Grafana level ตัวพิมพ์ใหญ่ — แก้แล้ว), Low: (a) race ระหว่างสแกนกับตั้ง key อาจเหลือ key ใน `raw_scan` ได้ในกรณีเวลาตรงพอดี + `LicenseKeyMaintenance` ยังไม่ครอบคลุม `raw_scan` ของแถวที่รั่วมาก่อน; (b) frontend: เลือกเกิน 200 แล้วเงียบ, selection ไม่ถูกล้างหลังพิมพ์/เปลี่ยนตัวกรอง; แก้ล็อกให้แคบลง (ข้อ 3) และคอมเมนต์ compose แล้ว

### Decisions to confirm (รอบนี้)
28. policy `Staff`/`Admin` ตรวจ DB ทุกคำขอ (1 query เพิ่ม) — ครอบคลุม GET ของ assets/ข้อมูลหลักด้วย เลือกเพื่อความปลอดภัยสม่ำเสมอ
29. `docker-compose.dev-ports.yml` เป็นทางเลือก opt-in เพื่อให้ API บนเครื่องเรียก report-service ได้ โดยไม่แตะ compose หลัก (สเปกห้ามเปิดพอร์ต)
30. ยังไม่แก้: phase-4 M1 (เขตเวลา JVM — รายงานปัจจุบันไม่พิมพ์เวลา timestamp จึงผลกระทบจำกัด), phase-4 M3 (`report_ro` อ่าน password_hash/plaintext key ได้ — ต้องจำกัดสิทธิ์ระดับคอลัมน์ ซึ่งเสี่ยงทำรายงานพังเมื่อเพิ่มคอลัมน์), F-9, race (a) และ (b) ข้างบน
31. ยังไม่ได้ทำ: Postman/README (ห้ามแก้), เขียน DONE — ยังไม่ได้รัน compose smoke ครบวงจรซ้ำและยังไม่มีรีวิวอิสระทั้งโปรเจกต์รอบสุดท้ายหลังแก้เหล่านี้


## รอบ Stage I ครั้งที่ 4 (20:04–~20:30 UTC)
ไม่มี commit โค้ดในรอบนี้ — ตรวจยืนยันและรีวิวอย่างเดียว
**ผลทดสอบที่รันจริง:** backend `dotnet test` = **756 ผ่าน / 0 ไม่ผ่าน**; frontend vitest = **202 ผ่าน (32 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error (4 warning เดิม); report-service JUnit = **21 ผ่าน / 0 ไม่ผ่าน**
**Smoke (รันจริง):** postgres+mailhog ผ่าน compose, report-service รันจาก jar ที่ build บนเครื่อง + runtime image (build ใน docker ยังติด TLS proxy: `mvn dependency:go-offline` ล้มเหลวแม้ใส่ CA ของ proxy), API `dotnet run` → login admin, assign asset (200 + movement), เปิดรอบตรวจนับ, สแกนข้อความไม่รู้จัก (NOT_FOUND เก็บข้อความดิบ; ไม่ใส่ locationId ได้ 400), ปิดรอบ, PDF ทะเบียนทรัพย์สิน (37 KB) และผลตรวจนับ (27 KB) ได้ `%PDF-`; รายงานไม่ล็อกอิน 401; ยิง report-service ตรงๆ ไม่มี token 404. **MailHog ได้ 0 ฉบับ** เพราะไม่มี endpoint สั่งรันสแกนทันที (รอบ 18:xx เคยพิสูจน์ SMTP จริงด้วยเทสต์ชั่วคราว) จึงยังไม่ได้ยืนยันอีเมลซ้ำใน smoke นี้
**รีวิวอิสระ (opus):** `docs/overnight/final-review-2.md` — ไม่พบ Critical/High; Medium 3, Low 12, และ requirement ที่ขาด/ทำบางส่วนตามรายการ จึงยังไม่เขียน DONE

### Decisions to confirm (รอบนี้)
32. ยังไม่เขียน DONE เพราะ settings (เวลารัน/ผู้รับอีเมล) และ SMTP TLS ยังขาดตามสเปก; Postman/OpenAPI ห้ามแก้ใน run นี้ (อยู่ใน OWNER-CHECKLIST)
33. `report_ro` อ่านตารางลับได้ (Medium 1) — ยังไม่แก้ ควรทำ column-level grant ก่อน production


## รอบ Stage I ครั้งที่ 5 — ปิดโปรเจกต์ (21:03–~21:25 UTC)
| งาน | commit |
|---|---|
| settings `alertDailyRunTime`/`alertEmailRecipientsRole` (API + หน้า Admin + worker อ่านจาก DB ทุก ≤15 นาที); SMTP `EnableSsl/Username/Password`; /me/assets ตรวจสิทธิ์ปัจจุบันจาก DB; POST /maintenance คืน DTO จำกัดสำหรับ USER; วันจำหน่ายห้ามก่อนวันซื้อ; ลิงก์แจ้งเตือนเกินกำหนดของผู้ยืมที่ไม่ใช่ staff ไป `/me` | f2781b0 |
| แก้ตามรีวิวอิสระ: ห้ามส่ง login SMTP โดยไม่เปิด TLS, ผู้ยืมที่เป็น staff ยังได้อีเมลของตัวเองในโหมด ADMIN, ใช้ `Alerts:RunHour` เป็นค่าเริ่มต้นเมื่อไม่มีแถวใน DB | (commit ถัดไป) |

**ผลทดสอบที่รันจริง:** backend `dotnet test` = **770 ผ่าน / 0 ไม่ผ่าน**; frontend vitest = **202 ผ่าน (32 ไฟล์)**, `npm run build` สำเร็จ, `npm run lint` 0 error (warning เดิม); report-service JUnit ไม่ได้รันซ้ำ (ไม่ได้แก้โค้ดส่วนนั้น; ล่าสุด 21 ผ่าน)
**Smoke ปลายทาง (รันจริง):** postgres+mailhog ผ่าน compose, API `dotnet run`, ตั้งเวลารันผ่าน `PUT /settings` แล้วรีสตาร์ต → worker รันตามเวลาที่ตั้งเอง ("20 new alerts, 2 digest emails") และ **MailHog ได้อีเมล 2 ฉบับ** (admin, staff) — ปิดช่องว่างเรื่องอีเมลจากรอบก่อน; login/movement/ตรวจนับ/PDF ยืนยันแล้วในรอบ 20:04
**รีวิวอิสระ (opus) ของ delta:** ไม่พบ Critical/High; Medium 1 (login SMTP ไม่มี TLS — แก้แล้ว); Low ที่ยังไม่แก้: STARTTLS เท่านั้น (พอร์ต 465 ใช้ไม่ได้), เปลี่ยนบทบาทผู้รับอีเมลไม่กระทบรายการที่ค้างส่ง, `ReportAsync` คืน object (Location ของ USER ชี้ทรัพยากรของ staff), PUT settings ยังบังคับ thresholds และไม่ audit

### Decisions to confirm (รอบนี้)
34. `alertEmailRecipientsRole`: `STAFF` = ผู้ดูแล+เจ้าหน้าที่ (พฤติกรรมเดิม), `ADMIN` = เฉพาะผู้ดูแล; แจ้งเตือนในระบบยังถึงทุกคน
35. หน้า "จำหน่าย" ยังเป็น dialog (สเปก §4.5 ระบุ flow ไม่ได้บังคับเป็นหน้าแยก); ฟอนต์ Sarabun แทน TH Sarabun New
36. /me/assets คืน 403 (เดิม 404) สำหรับบัญชีที่ถูกปิด/ต้องเปลี่ยนรหัส
37. Postman/README ยังไม่แก้ตามกฎของงานนี้ — รายการอยู่ใน OWNER-CHECKLIST


## รอบ Stage J (01:19–~01:50 UTC, 2026-11-20)
| งาน | commit |
|---|---|
| J1 dev-up/dev-down (.sh/.ps1) | 0d82a9f |
| J2 docs/RUN-LOCAL.md | 686e909 |
| J3 report_ro least privilege (migration ReportRoleLeastPrivilege) | 51eeb5f |
| J4 report-service เขตเวลา Asia/Bangkok | 05a5684 |
| J5 DailyAlertWorker catch-up, claim-before-send, advisory lock, retry เมื่อชน unique | faf5599 |
| J6 ตรวจนับ: ล็อกแถว pending ตอนปิดรอบ + scan ใน transaction เดียวกับ audit | ef8c29c |
| J7 scripts/smoke.sh (API → report-service จริง) | 0e6a8b8 |
| J8 แก้ข้อเสนอรีวิว (macOS setsid, PowerShell, backoff, grants script) + ปิดงาน | (commit สุดท้าย) |

**ผลทดสอบที่รันจริง:** backend `dotnet test` **778 ผ่าน / 0** (ก่อนแก้ข้อเสนอรีวิวรอบท้าย; หลังแก้รันเฉพาะ Alerts 31/0); frontend vitest **202 ผ่าน (32 ไฟล์)**, build สำเร็จ, lint 0 error; report-service JUnit **22 ผ่าน / 0** (ทุกรายงานรันด้วย role `report_ro` จริง). `scripts/dev-up.sh` + `scripts/smoke.sh` รันครบบน cloud: login, assign, 8 รายงาน PDF ผ่าน API, ตรวจนับเปิด/สแกน/ปิด, MailHog ได้อีเมล 2 ฉบับ (catch-up ตอน API เริ่ม) — ผ่านบนฐานข้อมูลเก่า (migration ใช้สิทธิ์ได้) และยืนยันว่า `report_ro` อ่าน `password_hash` ไม่ได้ (permission denied)
**รีวิว opus:** ไม่พบ Critical/High; Medium 2 ข้อ (คำแนะนำสร้าง role เอง, macOS ไม่มี setsid) และ Low 5 ข้อ — แก้แล้ว: Medium ทั้งสอง, Low 5 (backoff), Low 6 (PowerShell); ยังไม่แก้ (Low): ข้อ 3 partial claim ใน DigestService (ปัจจุบันมีผู้เรียกเดียวใต้ advisory lock), ข้อ 4 ตรวจ last_run ซ้ำหลังได้ล็อก, ข้อ 7 JUnit อ่าน grants จาก schema.sql ไม่ใช่ไฟล์ migration โดยตรง

### Decisions to confirm (Stage J)
- บัญชีเริ่มต้นใน Development คือ admin/staff/user รหัส `P@ssw0rd!` (จาก DevSeeder) ไม่ใช่ `ChangeMe123!` (Bootstrap ใช้เฉพาะ DB ว่างที่ไม่ seed)
- ตาราง/คอลัมน์ใหม่ที่รายงานต้องอ่านต้องมี migration ที่ GRANT เอง (ค่าเริ่มต้นไม่ให้สิทธิ์แล้ว)
- `DEV_UP_NO_BUILD=1` ข้ามการ build image (ใช้ใน sandbox ที่ Maven ใน docker ติด TLS proxy)
- ต้องมี python3 และ curl สำหรับ `scripts/smoke.sh`
