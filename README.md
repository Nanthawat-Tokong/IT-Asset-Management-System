# ระบบจัดการวัสดุและครุภัณฑ์ไอที (IT Asset Management System)

ระบบทะเบียนทรัพย์สินไอทีแบบรวมศูนย์ผ่านเว็บ สำหรับหน่วยงานที่ต้องคุมครุภัณฑ์ตามระเบียบพัสดุ

| โมดูล | ทำอะไรได้ |
|---|---|
| เข้าสู่ระบบและสิทธิ์ | 3 บทบาท (ผู้ดูแลระบบ เจ้าหน้าที่ ผู้ใช้ทั่วไป), บังคับเปลี่ยนรหัสผ่าน, จำกัดการเข้าสู่ระบบถี่เกินไป, เข้าสู่ระบบด้วยบัญชีขององค์กร (LDAP / Active Directory) ได้ถ้าเปิดใช้ |
| ข้อมูลหลัก | หมวดหมู่ สถานที่ หน่วยงาน ผู้ขาย สัญญา |
| ทะเบียนทรัพย์สิน | เลขครุภัณฑ์ภาครัฐ, อ่าน QR ของผู้ขาย (อ่านไม่ได้จะแสดงข้อความดิบให้จับคู่เอง), License Key เข้ารหัสและซ่อนไว้, นำเข้าทะเบียนเดิมจาก Excel, แนบรูปภาพและเอกสาร |
| การเคลื่อนไหว | มอบหมาย ย้าย คืน, ประวัติการเคลื่อนไหว |
| ยืม-คืน | ผู้ใช้ขอยืม เจ้าหน้าที่อนุมัติ/ปฏิเสธ/รับคืน |
| ซ่อมบำรุง | แจ้งซ่อม ส่งผู้ขาย ปิดงาน และงานบำรุงรักษาตามรอบ |
| จำหน่ายและค่าเสื่อม | จำหน่ายทรัพย์สิน, ค่าเสื่อมราคารายปีงบประมาณ |
| แจ้งเตือน | แจ้งเตือนในระบบ และสรุปรายวันทางอีเมลและ LINE (ประกัน/ไลเซนส์ใกล้หมด, ค้างคืน, ถึงรอบบำรุงรักษา) |
| รายงาน | 8 รายงาน PDF/Excel ผ่าน report-service (JasperReports) และหน้า Dashboard |
| ตรวจนับ | เปิดรอบตรวจนับ สแกน QR ด้วยกล้องมือถือ (สแกนตอนไม่มีสัญญาณได้ แล้วส่งเองเมื่อกลับมาออนไลน์) ปิดรอบ และรายงานผล |
| Audit Log | บันทึกทุกการแก้ไข โดยไม่เก็บ License Key |

| เอกสาร | ที่อยู่ |
|---|---|
| คู่มือการใช้งาน (แยกตามบทบาท พร้อมภาพหน้าจอ) | [docs/manual/README.md](docs/manual/README.md) |
| รายงานผลการทดสอบ | [docs/TEST-REPORT.md](docs/TEST-REPORT.md) |
| กรณีทดสอบ UAT และแบบประเมินความพึงพอใจ | [docs/UAT.md](docs/UAT.md) |
| การติดตั้งใช้งานจริง | [docs/DEPLOY.md](docs/DEPLOY.md) |
| เอกสารออกแบบ | [docs/superpowers/specs/2026-11-18-it-asset-management-design.md](docs/superpowers/specs/2026-11-18-it-asset-management-design.md) |

## สิ่งที่ต้องติดตั้ง

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (ใช้ Linux containers) และต้องเปิดโปรแกรมไว้
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) ตามเวอร์ชันใน `global.json`
- [Node.js 22](https://nodejs.org/)

ถ้า terminal หาคำสั่ง `dotnet` ไม่เจอหลังติดตั้ง ให้ปิดแล้วเปิด VS Code หรือ terminal ใหม่

## เริ่มระบบ

คำสั่งเดียว เปิดทุกอย่าง (ฐานข้อมูล, report-service, MailHog, API และหน้าเว็บ)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\dev-up.ps1
```

ปิดระบบด้วย `powershell -ExecutionPolicy Bypass -File scripts\dev-down.ps1` (ข้อมูลยังอยู่) บน macOS/Linux ใช้ `bash scripts/dev-up.sh` และ `bash scripts/dev-down.sh`

รายละเอียด ขั้นตอนทีละคำสั่ง และวิธีแก้ปัญหาที่พบบ่อยอยู่ใน [docs/RUN-LOCAL.md](docs/RUN-LOCAL.md)

| บริการ | ที่อยู่ |
|---|---|
| แอป | http://localhost:5173 |
| API | http://localhost:5080 |
| Swagger | http://localhost:5080/swagger |
| MailHog (อีเมลทุกฉบับที่ระบบส่งจะมาอยู่ที่นี่) | http://localhost:8025 |
| Grafana (ดู log) | http://localhost:3000 |
| Loki | http://localhost:3100 |
| report-service (เปิดเฉพาะเครื่องนี้ ผ่าน `docker-compose.dev-ports.yml`) | http://127.0.0.1:8081 |
| PostgreSQL | `localhost:5432` (db `itasset`, user `itasset`, password `itasset_dev`) |

## บัญชีสำหรับพัฒนา

ทุกบัญชีใช้รหัสผ่าน `P@ssw0rd!` และมีเฉพาะในโหมด Development

| ชื่อผู้ใช้ | บทบาท | เข้าถึงได้ |
|---|---|---|
| `admin` | ผู้ดูแลระบบ | ทุกหน้า รวมผู้ใช้งาน การตั้งค่า และประวัติการใช้งานระบบ |
| `staff` | เจ้าหน้าที่ | ทรัพย์สิน ข้อมูลหลัก ยืม-คืน ซ่อม จำหน่าย รายงาน ตรวจนับ |
| `user` | ผู้ใช้ทั่วไป | ทรัพย์สินของฉัน คำขอยืม และแจ้งซ่อม |

## รันเทสต์

ต้องเปิด Docker Desktop ไว้ เพราะเทสต์สร้างฐานข้อมูลชั่วคราวเอง และต้องปิด API ก่อน (API ที่รันอยู่ล็อกไฟล์ DLL)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\test.ps1
```

สคริปต์รันเทสต์ backend, frontend และ report-service (JUnit รันในคอนเทนเนอร์ Maven จึงไม่ต้องติดตั้ง Java)

ทุกครั้งที่ push ขึ้น GitHub จะมี CI (`.github/workflows/ci.yml`) รันเทสต์ทั้ง 3 ชุดบน Linux, ตรวจแพ็กเกจที่มีช่องโหว่, build อิมเมจ production และ build/เทสต์บน Windows (checkout แบบ CRLF) ให้อัตโนมัติ

ทดสอบระบบที่รันอยู่ทั้งระบบ (login, การเคลื่อนไหว, รายงานครบ 8 ตัวผ่าน report-service จริง, ตรวจนับ, อีเมล)

```bash
bash scripts/smoke.sh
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

เปิด Grafana เมนู Explore เลือก Loki แล้วค้นด้วย `{app="itasset-api"}` ถ้าหน้าจอแจ้งรหัสอ้างอิงหรือ API ตอบ `traceId` ให้ค้นด้วย `{app="itasset-api"} |= "<traceId>"` และมี Dashboard สำเร็จรูปชื่อ IT Asset Operations

## ใช้งานจริง

ชุดไฟล์สำหรับติดตั้งบนเซิร์ฟเวอร์ (HTTPS, secret, backup) และขั้นตอนอยู่ใน [docs/DEPLOY.md](docs/DEPLOY.md) อย่าใช้ค่าจาก `appsettings.Development.json`

| ตัวแปร | ความหมาย |
|---|---|
| `ConnectionStrings__Default` | การเชื่อมต่อ PostgreSQL |
| `Jwt__SigningKey` | กุญแจลงนาม token ยาวอย่างน้อย 32 ไบต์ ถ้าไม่ตั้ง API จะไม่เริ่มทำงาน |
| `LicenseKeys__ActiveKeyId`, `LicenseKeys__Keys__1` | รหัสและค่ากุญแจ (Base64 ขนาด 32 ไบต์) สำหรับเข้ารหัส License Key ถ้าไม่ตั้ง API จะไม่เริ่มทำงาน เก็บนอกฐานข้อมูลและมีสำเนาแยกไว้ |
| `LicenseKeys__KeepPlaintextCopy` | ตั้งเป็น `false` หลังย้ายและตรวจข้อมูลครบแล้ว ดู [คู่มือย้าย License Key](docs/runbooks/license-key-encryption.md) |
| `Bootstrap__AdminUsername`, `Bootstrap__AdminPassword` | สร้างผู้ดูแลคนแรกเมื่อยังไม่มีผู้ใช้ และบังคับให้เปลี่ยนรหัสผ่านเมื่อเข้าสู่ระบบ |
| `Cors__AllowedOrigins__0` | ที่อยู่ของหน้าเว็บ ถ้าไม่ได้ให้บริการผ่าน origin เดียวกับ API |
| `Database__MigrateOnStartup` | ตั้งเป็น `true` ถ้าต้องการให้ API อัปเดตฐานข้อมูลตอนเริ่มทำงาน |
| `Logging__LokiUrl` | ที่อยู่ Loki ถ้าเว้นว่างจะเขียน log ที่ console อย่างเดียว |
| `ReportService__BaseUrl`, `ReportService__Token` | ที่อยู่ของ report-service และ token ลับที่ต้องตรงกับ `REPORT_TOKEN` ของ report-service |
| `ReportService__QrBaseUrl` | ที่อยู่หน้าเว็บที่จะพิมพ์ลงในฉลาก QR |
| `Smtp__Host`, `Smtp__Port`, `Smtp__From` | เซิร์ฟเวอร์อีเมลขององค์กร ถ้าไม่ตั้ง `Smtp__Host` ระบบจะไม่ส่งอีเมลจริง |
| `Smtp__EnableSsl`, `Smtp__Username`, `Smtp__Password` | TLS และบัญชีสำหรับส่งอีเมล (ต้องเปิด TLS ก่อนจึงจะส่งรหัสผ่านได้) |
| `Attachments__Root` | โฟลเดอร์เก็บรูปภาพและเอกสารที่แนบกับทรัพย์สิน (อยู่นอกเว็บ ต้อง backup ร่วมกับฐานข้อมูล) |
| `Ldap__Enabled`, `Ldap__Host`, `Ldap__Port`, `Ldap__UseSsl`, `Ldap__StartTls` | เข้าสู่ระบบด้วยบัญชีขององค์กร (LDAP / Active Directory) ปิดไว้เป็นค่าเริ่มต้น บัญชีในระบบยังใช้ได้เสมอ |
| `Ldap__UserDnTemplate`, `Ldap__SearchBase`, `Ldap__GroupSearchBase` | วิธีหาบัญชีในไดเรกทอรี ดูตัวอย่างใน [docs/DEPLOY.md](docs/DEPLOY.md) |
| `Ldap__SessionHours` | บัญชีองค์กรต้องเข้าสู่ระบบใหม่ทุกกี่ชั่วโมง เพื่อให้การปิดบัญชีหรือเปลี่ยนกลุ่มในไดเรกทอรีมีผล (ค่าเริ่มต้น 12) |
| `Ldap__AdminGroups__0`, `Ldap__StaffGroups__0`, `Ldap__DefaultRole` | กลุ่มในไดเรกทอรีที่เป็นผู้ดูแลระบบ/เจ้าหน้าที่ (ไม่ตั้ง = กำหนดบทบาทในระบบเอง) |
| `Line__Enabled`, `Line__ChannelAccessToken`, `Line__ChannelSecret`, `Line__AccountId` | ส่งสรุปแจ้งเตือนประจำวันทาง LINE ด้วย (LINE Messaging API) ผู้ใช้เชื่อมบัญชีเองที่หน้า **การแจ้งเตือน** ปิดไว้เป็นค่าเริ่มต้น |
| `Alerts__RunHour` | ชั่วโมงเริ่มต้นของการสแกนแจ้งเตือนรายวัน (เวลาไทย) ถ้ายังไม่ได้ตั้งในหน้าการตั้งค่า |

report-service ใช้ `REPORT_TOKEN`, `REPORT_DB_URL`, `REPORT_DB_USER` (ค่าเริ่มต้น `report_ro`) และ `REPORT_DB_PASSWORD` โดย role `report_ro` อ่านได้อย่างเดียว และอ่านรหัสผ่าน token, Audit Log และ License Key ไม่ได้

ต้องให้บริการผ่าน HTTPS เพราะ cookie ของ refresh token ตั้งค่า `Secure` ไว้

## สิ่งที่ต้องให้คนตรวจ

รายการที่ระบบอัตโนมัติตรวจเองไม่ได้ (กล้องมือถือจริง, SMTP ขององค์กร, กฎค่าเสื่อมกับฝ่ายการเงิน ฯลฯ) อยู่ใน [docs/overnight/OWNER-CHECKLIST.md](docs/overnight/OWNER-CHECKLIST.md)
