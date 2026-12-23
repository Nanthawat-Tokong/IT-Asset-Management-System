# รันระบบบนเครื่องตัวเอง (Windows เป็นหลัก)

คู่มือนี้ใช้ดึงโค้ดล่าสุดแล้วเปิดระบบทั้งชุดบนเครื่องด้วยคำสั่งเดียว ใช้สำหรับพัฒนา/ทดลองเท่านั้น (รหัสผ่านและ token ในไฟล์ตั้งค่าเป็นค่าสำหรับ development)

## 1. สิ่งที่ต้องติดตั้ง
| โปรแกรม | หมายเหตุ |
|---|---|
| Docker Desktop | ต้อง **เปิดโปรแกรมให้รันอยู่** ก่อนใช้คำสั่งด้านล่าง |
| .NET 10 SDK | เวอร์ชันตาม `global.json` (10.0.404 ขึ้นไป) ตรวจด้วย `dotnet --version` |
| Node.js 22 | ตรวจด้วย `node --version` |
| Git | |

## 2. ดึงโค้ด
```powershell
git fetch origin
git checkout claude/phase-2
git pull
```

## 3. เปิดระบบ
Windows (PowerShell):
```powershell
powershell -ExecutionPolicy Bypass -File scripts\dev-up.ps1
```
Linux / macOS / Git Bash:
```bash
bash scripts/dev-up.sh
```
สคริปต์ทำตามลำดับ: (1) `docker compose up -d --build` (ครั้งแรกจะ build report-service ใช้เวลาหลายนาที) (2) รอ Postgres พร้อมและ report-service ตอบที่ `127.0.0.1:8081` (3) รัน API (4) `npm ci` ถ้ายังไม่มี `node_modules` แล้วรันหน้าเว็บ เมื่อเสร็จจะพิมพ์ URL ทั้งหมด

| บริการ | URL |
|---|---|
| หน้าเว็บ | http://localhost:5173 |
| API / Swagger | http://localhost:5080/swagger |
| MailHog (อีเมลทุกฉบับที่ระบบส่งไปตกที่นี่ ไม่ส่งออกจริง) | http://localhost:8025 |
| Grafana (ไม่ต้องล็อกอินในเครื่อง dev) | http://localhost:3000 |

Log ของ API และเว็บอยู่ที่ `.dev\api.log` และ `.dev\web.log` (Windows มี `.dev\api.err.log`, `.dev\web.err.log` ด้วย)

### 3.1 รันทั้งระบบใน Docker (ไม่ต้องติดตั้ง .NET และ Node)
ใช้ API และหน้าเว็บที่เป็น container แบบเดียวกับเซิร์ฟเวอร์จริง ต่างกันแค่ใช้ข้อมูลตัวอย่างและ HTTP ธรรมดา
```powershell
docker compose --profile app up -d --build
```
แล้วเปิด http://localhost:8080 (บัญชีเดียวกับข้อ 4) ใน Docker Desktop จะเห็น `api-1` กับ `web-1` เพิ่มขึ้นมา หยุดด้วย `docker compose --profile app down`

อย่ารันพร้อมกับ `dev-up.ps1` เพราะจะมี API สองตัวทำงานกับฐานข้อมูลเดียวกัน แก้โค้ดแล้วต้องสั่งคำสั่งข้างบนใหม่ถึงจะเห็นผล ถ้าต้องการให้เห็นผลทันทีขณะเขียนโค้ด ให้ใช้ `dev-up.ps1` แทน

## 4. บัญชีเริ่มต้น (ข้อมูลตัวอย่างใน Development)
| ชื่อผู้ใช้ | บทบาท | รหัสผ่าน |
|---|---|---|
| `admin` | ผู้ดูแลระบบ | `P@ssw0rd!` |
| `staff` | เจ้าหน้าที่ | `P@ssw0rd!` |
| `user` | ผู้ใช้ทั่วไป | `P@ssw0rd!` |

ข้อมูลตัวอย่างสร้างโดย `Seed:DevData` ใน `appsettings.Development.json` เฉพาะตอนฐานข้อมูลว่าง ส่วน `Bootstrap:AdminUsername/AdminPassword` (`admin` / `ChangeMe123!`) ใช้เฉพาะเมื่อฐานข้อมูลไม่มีผู้ใช้เลยและไม่ได้เปิด seed ระบบจะบังคับให้เปลี่ยนรหัสผ่านตอนเข้าครั้งแรกสำหรับบัญชีที่สร้างแบบ bootstrap

## 5. หยุดระบบ
```powershell
powershell -ExecutionPolicy Bypass -File scripts\dev-down.ps1    # Windows
bash scripts/dev-down.sh                                          # Linux / macOS
```
หยุด API, เว็บ และ container ทั้งหมด **ข้อมูลในฐานข้อมูลยังอยู่** (volume `pgdata` ไม่ถูกลบ)

ล้างข้อมูลทั้งหมดเพื่อเริ่มใหม่ (ลบฐานข้อมูล **ถาวร**):
```powershell
scripts\dev-down.ps1
docker compose -f docker-compose.yml -f docker-compose.dev-ports.yml down -v
```

## 6. ปัญหาที่พบบ่อย
- **"docker compose failed. Is Docker Desktop running?"** — เปิด Docker Desktop และรอจนสถานะเป็น Running แล้วรันใหม่
- **พอร์ต 5433 / 5080 / 5173 / 8081 ชนกัน** — มีโปรแกรมอื่นใช้พอร์ตนั้นอยู่ (เช่น PostgreSQL ที่ติดตั้งไว้เอง) ให้หยุดตัวนั้นก่อน หรือแก้พอร์ตใน `docker-compose.yml`/`launchSettings.json` และ `appsettings.Development.json` ให้ตรงกัน
- **report-service ใช้งานไม่ได้ / รายงานไม่ออก และ log ฝั่ง Postgres ขึ้นว่า role `report_ro` ไม่มี** — init script (`docker/postgres/init`) รันเฉพาะตอนสร้าง volume ใหม่ ถ้ามี volume เก่าจากเวอร์ชันก่อนหน้าให้ล้างด้วย `down -v` (ข้อ 5) หรือสร้าง role เองตามไฟล์ `docker/postgres/init/01-report-role.sql` แล้วรันสิทธิ์ต่อด้วย `docker compose exec -T postgres psql -U itasset -d itasset < docker/postgres/report-ro-grants.sql` (ถ้าไม่รัน รายงานจะขึ้น permission denied)
- **รายงานตอบ 502/ติดต่อ report-service ไม่ได้** — API ที่รันบนเครื่องเข้า report-service ผ่านพอร์ต `127.0.0.1:8081` ซึ่งเปิดโดย `docker-compose.dev-ports.yml` (สคริปต์ใส่ให้แล้ว) ถ้ารัน compose เองต้องใส่ `-f docker-compose.dev-ports.yml` ด้วย
- **สคริปต์ PowerShell ถูกบล็อก** — ใช้รูปแบบ `powershell -ExecutionPolicy Bypass -File ...` ตามข้างบน
- **API ไม่ขึ้นภายใน 3 นาที** — ดู `.dev\api.log` (และ `.dev\api.err.log`); สาเหตุที่พบบ่อยคือ .NET SDK เวอร์ชันไม่ตรง `global.json`
- **หน้าเว็บเปิดแล้วล็อกอินไม่ได้** — ตรวจว่า API ตอบที่ http://localhost:5080/api/v1/health และใช้รหัสผ่านตามข้อ 4
