# ระบบจัดการวัสดุและครุภัณฑ์ไอที (IT Asset Management System)

ระบบทะเบียนทรัพย์สินไอทีแบบรวมศูนย์ผ่านเว็บ ปัจจุบันมีการเข้าสู่ระบบ สิทธิ์ 3 บทบาท ข้อมูลหลัก ทะเบียนทรัพย์สิน การอ่าน QR และ Audit Log

เอกสารออกแบบอยู่ที่ [docs/superpowers/specs/2026-11-18-it-asset-management-design.md](docs/superpowers/specs/2026-11-18-it-asset-management-design.md)

## สิ่งที่ต้องติดตั้ง

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (ใช้ Linux containers)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 22](https://nodejs.org/)

ถ้า terminal หาคำสั่ง `dotnet` ไม่เจอหลังติดตั้ง ให้ปิดแล้วเปิด VS Code หรือ terminal ใหม่

## เริ่มระบบ

เปิด terminal 2 หน้าต่างที่โฟลเดอร์โปรเจกต์

หน้าต่างที่ 1: เริ่มฐานข้อมูลและ API (ครั้งแรกระบบจะสร้างตารางและข้อมูลตัวอย่างให้เอง)

```bash
docker compose up -d
dotnet run --project backend/ItAsset.Api
```

หน้าต่างที่ 2: เริ่มหน้าเว็บ

```bash
npm --prefix frontend install
npm --prefix frontend run dev
```

| บริการ | ที่อยู่ |
|---|---|
| แอป | http://localhost:5173 |
| API | http://localhost:5080 |
| Swagger | http://localhost:5080/swagger |
| Grafana (ดู log) | http://localhost:3000 |
| Loki | http://localhost:3100 |
| PostgreSQL | `localhost:5432` (db `itasset`, user `itasset`, password `itasset_dev`) |

## บัญชีสำหรับพัฒนา

ทุกบัญชีใช้รหัสผ่าน `P@ssw0rd!` และมีเฉพาะในโหมด Development

| ชื่อผู้ใช้ | บทบาท | เข้าถึงได้ |
|---|---|---|
| `admin` | ผู้ดูแลระบบ | ทุกหน้า รวมผู้ใช้งานและประวัติการใช้งานระบบ |
| `staff` | เจ้าหน้าที่ | ทรัพย์สินและข้อมูลหลัก |
| `user` | ผู้ใช้ทั่วไป | ทรัพย์สินของฉัน |

## รันเทสต์

ต้องเปิด Docker Desktop ไว้ เพราะเทสต์ backend สร้างฐานข้อมูลชั่วคราวเอง

```powershell
powershell -File scripts/test.ps1
```

## ทดสอบ API ด้วย Postman

1. Import `docs/postman/itasset.postman_collection.json`
2. Import `docs/postman/itasset-dev.postman_environment.json` แล้วเลือก environment นี้
3. เรียก request ใดก็ได้ collection จะเข้าสู่ระบบด้วย `username` และ `password` ใน environment ให้เอง

เมื่อ API เปลี่ยน ให้รัน API แล้วสร้าง collection ใหม่

```bash
curl -s http://localhost:5080/openapi/v1.json -o docs/postman/openapi.json
npx -y openapi-to-postmanv2@4 -s docs/postman/openapi.json -o docs/postman/itasset.postman_collection.json -p -O folderStrategy=Tags,enableOptionalParameters=false
node scripts/postman-postprocess.mjs docs/postman/itasset.postman_collection.json
```

## ดู log

เปิด Grafana เมนู Explore เลือก Loki แล้วค้นด้วย `{app="itasset-api"}` ถ้าหน้าจอแจ้งรหัสอ้างอิงหรือ API ตอบ `traceId` ให้ค้นด้วย `{app="itasset-api"} |= "<traceId>"`

## ตั้งค่าสำหรับใช้งานจริง

กำหนดผ่าน environment variable และอย่าใช้ค่าจาก `appsettings.Development.json`

| ตัวแปร | ความหมาย |
|---|---|
| `ConnectionStrings__Default` | การเชื่อมต่อ PostgreSQL |
| `Jwt__SigningKey` | กุญแจลงนาม token ยาวอย่างน้อย 32 ไบต์ ถ้าไม่ตั้ง API จะไม่เริ่มทำงาน |
| `Bootstrap__AdminUsername`, `Bootstrap__AdminPassword` | สร้างผู้ดูแลคนแรกเมื่อยังไม่มีผู้ใช้ และบังคับให้เปลี่ยนรหัสผ่านเมื่อเข้าสู่ระบบ |
| `Cors__AllowedOrigins__0` | ที่อยู่ของหน้าเว็บ ถ้าไม่ได้ให้บริการผ่าน origin เดียวกับ API |
| `Database__MigrateOnStartup` | ตั้งเป็น `true` ถ้าต้องการให้ API อัปเดตฐานข้อมูลตอนเริ่มทำงาน |
| `Logging__LokiUrl` | ที่อยู่ Loki ถ้าเว้นว่างจะเขียน log ที่ console อย่างเดียว |

ต้องให้บริการผ่าน HTTPS เพราะ cookie ของ refresh token ตั้งค่า `Secure` ไว้
