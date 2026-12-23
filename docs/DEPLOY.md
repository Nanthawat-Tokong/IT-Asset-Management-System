# ติดตั้งใช้งานจริง (Production)

ชุดไฟล์อยู่ในโฟลเดอร์ `deploy/` ทุกบริการรันด้วย Docker Compose บนเซิร์ฟเวอร์เครื่องเดียว

```
ผู้ใช้ ──HTTPS──> web (Caddy: ใบรับรอง, หน้าเว็บ, ส่ง /api/* ต่อ) ──> api ──> postgres
                                                                    └──> report-service ──> postgres (role report_ro อ่านอย่างเดียว)
                                                         backup ──> postgres (pg_dump ทุกวัน)
```

- เปิดพอร์ตออกนอกเครื่องเฉพาะ `web` (80 และ 443) ส่วนฐานข้อมูล, report-service และ API ติดต่อกันได้เฉพาะใน network ของ Docker
- network ของฐานข้อมูลออกอินเทอร์เน็ตไม่ได้
- API เชื่อที่อยู่ผู้ใช้จาก `X-Forwarded-For` เฉพาะที่มาจาก Caddy เท่านั้น ทำให้การจำกัดการเข้าสู่ระบบและ Audit Log ใช้ IP จริงของผู้ใช้แต่ละคน

## 1. เตรียมเซิร์ฟเวอร์

- Linux (เช่น Ubuntu 24.04) หรือ Windows Server ที่ติดตั้ง Docker Engine และ Docker Compose v2 แล้ว
- RAM 4 GB ขึ้นไป และพื้นที่ดิสก์สำหรับข้อมูลและไฟล์ backup
- ชื่อโดเมน เช่น `itasset.example.go.th` ที่ชี้มาที่เซิร์ฟเวอร์
- เปิด firewall พอร์ต 80 และ 443

## 2. ดึงโค้ดและสร้างไฟล์ตั้งค่า

```bash
git clone https://github.com/<owner>/IT-Asset-Management-System.git
cd IT-Asset-Management-System
bash deploy/new-env.sh itasset.example.go.th
```

บน Windows ใช้ `powershell -ExecutionPolicy Bypass -File deploy\new-env.ps1 itasset.example.go.th`

สคริปต์จะสร้าง `deploy/.env` พร้อมรหัสลับแบบสุ่มทั้งหมด และพิมพ์รหัสผ่านแรกของผู้ดูแลระบบออกมาให้ จากนั้นให้เปิด `deploy/.env` แล้วแก้ค่าเหล่านี้

| ค่า | ใส่อะไร |
|---|---|
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_FROM`, `SMTP_USERNAME`, `SMTP_PASSWORD` | เซิร์ฟเวอร์อีเมลขององค์กร ถ้าเว้น `SMTP_HOST` ว่างไว้ ระบบจะไม่ส่งอีเมล แต่ยังแจ้งเตือนในระบบได้ |
| `BACKUP_KEEP_DAYS`, `BACKUP_HOUR` | จำนวนวันที่เก็บไฟล์ backup (ค่าเริ่มต้น 14) และเวลาที่ backup (ค่าเริ่มต้นตี 2 เวลาไทย) |
| `REPORT_MEMORY_LIMIT` | หน่วยความจำสูงสุดของ report-service (ค่าเริ่มต้น `1g`) ถ้าออกรายงาน Excel ขนาดใหญ่แล้วได้ 503 ให้เพิ่มเป็น `2g` |

> **สำคัญมาก:** คัดลอก `deploy/.env` เก็บไว้นอกเซิร์ฟเวอร์ทันที (เช่น ตู้นิรภัยรหัสผ่านขององค์กร) เพราะ `LICENSE_KEY_1` เป็นกุญแจเข้ารหัส License Key ที่มีอยู่ที่นี่ที่เดียว ถ้าหาย License Key ในฐานข้อมูลจะเปิดไม่ได้อีกเลย และห้ามสร้าง `.env` ใหม่ทับของเดิม

## 3. เริ่มระบบ

อิมเมจทั้ง 5 ตัว ได้แก่ API, เว็บ, report-service, PostgreSQL (ใส่สคริปต์เริ่มต้นฐานข้อมูลไว้แล้ว) และ backup สร้างเสร็จพร้อมใช้อยู่ที่ GitHub Container Registry (หน้า **Packages** ของ repo) GitHub Actions สร้างใหม่ให้ทุกครั้งที่ push เข้า branch หลัก `main` และผ่านการทดสอบครบ จึงไม่ต้อง build บนเซิร์ฟเวอร์:

```bash
cd deploy
docker compose pull
docker compose up -d
```

ถ้า `docker compose pull` แจ้ง `unauthorized` หรือ `denied` แสดงว่าอิมเมจบน GitHub ยังเป็นแบบส่วนตัว (package ที่สร้างใหม่เป็นแบบส่วนตัวเสมอ) แก้ได้ 2 ทาง

- เปิดให้ดึงได้โดยไม่ต้อง login: ที่ GitHub หน้า **Packages** เลือกอิมเมจทีละตัว > **Package settings** > **Change visibility** > **Public** (ในอิมเมจไม่มีรหัสผ่านหรือข้อมูลของหน่วยงาน)
- หรือ login บนเซิร์ฟเวอร์ครั้งเดียว ด้วย Personal access token (classic) ที่มีสิทธิ์ `read:packages` เท่านั้น:

  ```bash
  echo '<token>' | docker login ghcr.io -u <ชื่อผู้ใช้ GitHub> --password-stdin
  ```

ถ้าอยากใช้อิมเมจของ commit ใดโดยเฉพาะ ให้ใส่ `IMAGE_TAG=<รหัส commit 7 ตัวแรก>` ใน `deploy/.env` ถ้าอยาก build เองจากโค้ดบนเซิร์ฟเวอร์ ให้ใช้ `docker compose up -d --build` แทน (ครั้งแรกใช้เวลาหลายนาที)

API จะสร้างตารางในฐานข้อมูลเองตอนเริ่มทำงาน

ตรวจระบบจากภายนอกตอนติดตั้งเสร็จ โดยใส่รหัสผ่านแรกของผู้ดูแลระบบ:

```bash
bash verify.sh https://itasset.example.go.th '<ADMIN_INITIAL_PASSWORD>'
```

สคริปต์ตรวจ HTTPS, security headers, การเรียก API, การไม่เปิด Swagger, การเข้าสู่ระบบ, การเปลี่ยนรหัสผ่านผู้ดูแลระบบ (จะพิมพ์รหัสใหม่ออกมาให้จดไว้) และการออกรายงาน PDF ถ้าเข้าสู่ระบบเองทางหน้าเว็บแล้ว ให้รันโดยไม่ใส่รหัสผ่าน

## 4. ใบรับรอง HTTPS

| กรณี | วิธี |
|---|---|
| ชื่อโดเมนสาธารณะ และพอร์ต 80/443 เปิดจากอินเทอร์เน็ต | ไม่ต้องทำอะไร Caddy ขอและต่ออายุใบรับรอง Let's Encrypt ให้เอง |
| มีใบรับรองขององค์กร | วางไฟล์ไว้ใน `deploy/certs/` แล้วสร้าง `deploy/tls.d/site.caddy` ที่มีบรรทัด `tls /certs/fullchain.pem /certs/privkey.pem` |
| เครือข่ายภายในที่ไม่มีใบรับรอง | สร้าง `deploy/tls.d/site.caddy` ที่มีบรรทัด `tls internal` แล้วติดตั้งใบรับรองราก ซึ่งอยู่ใน volume `caddy_data` ที่ `pki/authorities/local/root.crt` ลงในเครื่องผู้ใช้ |

แก้เสร็จแล้วรัน `docker compose restart web`

ระบบต้องใช้ HTTPS เท่านั้น เพราะ cookie ของการเข้าสู่ระบบตั้งค่า `Secure` ไว้ และกล้องมือถือในหน้าตรวจนับก็ใช้ได้เฉพาะบน HTTPS

## 5. Backup และการกู้คืน

- บริการ `backup` เขียนไฟล์ `deploy/backups/itasset-YYYYMMDD-HHMM.dump` วันละครั้ง ไฟล์เดียวมีทั้งข้อมูลและรูปภาพ/เอกสารที่แนบ (เก็บใน PostgreSQL) และลบไฟล์ที่เก่ากว่า `BACKUP_KEEP_DAYS` วัน
- ควรคัดลอกโฟลเดอร์ `deploy/backups/` ไปเก็บนอกเซิร์ฟเวอร์ด้วย ไฟล์สำรองเปิดอ่านได้เฉพาะ root (มีข้อมูลทั้งระบบ) จึงต้องใช้ `sudo` ตอนคัดลอก
- ถ้าสำรองไม่สำเร็จ ไฟล์เก่าจะไม่ถูกลบ และ log ของบริการ `backup` จะขึ้น `BACKUP FAILED` ถ้าไม่มีไฟล์ใหม่เกิน 26 ชั่วโมง `docker compose ps` จะแสดงบริการ `backup` เป็น `unhealthy` ให้ดูสาเหตุด้วย `docker compose logs backup`
- ไฟล์ backup ไม่มีกุญแจของ License Key ต้องเก็บ `deploy/.env` แยกไว้ด้วยเสมอ

ทดลองกู้คืนลงฐานข้อมูลชั่วคราวเป็นระยะ เพื่อยืนยันว่าไฟล์ใช้ได้จริง (ไม่กระทบข้อมูลจริง):

```bash
docker compose exec -T backup sh -c 'createdb restore_check && pg_restore -d restore_check --no-owner /backups/<ไฟล์>.dump && psql -d restore_check -tAc "select count(*) from users" && dropdb restore_check'
```

กู้คืนข้อมูลจริง (ข้อมูลปัจจุบันจะถูกแทนที่ทั้งหมด):

```bash
docker compose stop api report-service
docker compose exec -T backup pg_restore -d itasset --clean --if-exists --no-owner --single-transaction --exit-on-error /backups/<ไฟล์>.dump \
  && docker compose start api report-service
```

`--single-transaction` ทำให้การกู้คืนสำเร็จทั้งหมดหรือไม่เปลี่ยนอะไรเลย ถ้ามี error ข้อมูลเดิมยังอยู่ครบ และ `&&` ทำให้ API จะเปิดก็ต่อเมื่อกู้คืนสำเร็จ ถ้าไม่สำเร็จให้อ่าน error แก้แล้วสั่งใหม่ (หรือสั่ง `docker compose start api report-service` เพื่อกลับไปใช้ข้อมูลเดิม)

ถ้ากู้คืนจาก backup รุ่นเก่าที่มีไฟล์ `attachments-*.tar.gz` คู่กัน ให้แตกไฟล์แนบลงโฟลเดอร์เดิม แล้วเปิด API ใหม่ ระบบจะย้ายไฟล์เข้าฐานข้อมูลให้เอง:

```bash
docker compose run --rm -v "$PWD/backups:/backups:ro" --entrypoint sh api -c 'tar -xzf /backups/<ไฟล์>.tar.gz -C /data/attachments'
docker compose restart api
```

## 6. อัปเดตเวอร์ชัน

```bash
git pull
cd deploy
docker compose pull
docker compose up -d
```

ข้อมูลอยู่ใน volume `pgdata` จึงไม่หาย และ API จะอัปเดตโครงสร้างฐานข้อมูลให้เองตอนเริ่มทำงาน (migration เป็นแบบเพิ่มอย่างเดียว ไม่ลบข้อมูล) แต่ควร backup ก่อนอัปเดตทุกครั้ง:

```bash
docker compose exec backup sh -c 'pg_dump -Fc -f /backups/before-update-$(date +%Y%m%d-%H%M).dump'
```

## 7. เข้าสู่ระบบด้วยบัญชีขององค์กร (LDAP / Active Directory)

ปิดไว้เป็นค่าเริ่มต้น เมื่อเปิดแล้ว ระบบจะทำงานดังนี้

- ผู้ใช้เข้าสู่ระบบด้วยชื่อและรหัสผ่านขององค์กร ระบบสร้างบัญชีให้เองในครั้งแรก (แสดงในหน้าผู้ใช้งานว่า **บัญชีองค์กร**) และอัปเดตชื่อ อีเมล และบทบาทจากไดเรกทอรีทุกครั้งที่เข้าสู่ระบบ
- บัญชีในระบบเดิม เช่น `admin` คนแรก ยังใช้รหัสผ่านของระบบได้เสมอ ให้เก็บไว้ใช้เป็นทางเข้าสำรองเมื่อไดเรกทอรีล่ม
- ผู้ดูแลยังปิดใช้งานบัญชีองค์กรในระบบได้ และถ้ารหัสผ่านผิดเกิน 5 ครั้ง บัญชีจะถูกล็อกชั่วคราวเหมือนบัญชีปกติ
- เปลี่ยนหรือรีเซ็ตรหัสผ่านของบัญชีองค์กรได้ที่ระบบขององค์กรเท่านั้น
- ระบบตรวจรหัสผ่านโดย bind เป็นผู้ใช้คนนั้นเอง จึงไม่ต้องใช้บัญชี service หรือเก็บรหัสผ่านของไดเรกทอรีไว้

ตั้งค่าใน `deploy/.env` แล้วรัน `docker compose up -d`:

| ค่า | Active Directory | OpenLDAP |
|---|---|---|
| `LDAP_HOST` | `dc01.corp.example.go.th` | `ldap.example.go.th` |
| `LDAP_PORT` / `LDAP_USE_SSL` | `636` / `true` | `636` / `true` |
| `LDAP_USER_DN_TEMPLATE` | `{0}@corp.example.go.th` | `uid={0},ou=people,dc=example,dc=go,dc=th` |
| `LDAP_SEARCH_BASE` | `DC=corp,DC=example,DC=go,DC=th` | เว้นว่าง |
| `LDAP_GROUP_SEARCH_BASE` | เว้นว่าง (ใช้ memberOf) | `ou=groups,dc=example,dc=go,dc=th` |
| `LDAP_ADMIN_GROUP`, `LDAP_STAFF_GROUP` | เช่น `IT-Admins`, `IT-Staff` | เช่น `it-admins`, `it-staff` |
| `LDAP_SESSION_HOURS` | `12` | `12` |

- ใช้ LDAPS (636) หรือ StartTLS (`LDAP_PORT=389`, `LDAP_USE_SSL=false`, `LDAP_START_TLS=true`) เสมอ เพื่อไม่ให้รหัสผ่านวิ่งผ่านเครือข่ายแบบไม่เข้ารหัส ใบรับรองของเซิร์ฟเวอร์ไดเรกทอรีต้องเป็นใบที่เครื่อง API เชื่อถือ
- ถ้ากำหนดกลุ่ม บทบาทจะตามกลุ่มทุกครั้งที่เข้าสู่ระบบ ถ้าไม่กำหนด ผู้ใช้ใหม่จะเป็น "ผู้ใช้ทั่วไป" และผู้ดูแลเปลี่ยนบทบาทเองได้ในหน้าผู้ใช้งาน
- ระบบอ่านชื่อ อีเมล และกลุ่มจากบัญชีที่ bind สำเร็จเท่านั้น โดยถามเซิร์ฟเวอร์ตรง ๆ ว่าใครเข้าสู่ระบบ (LDAP "Who am I?") ไม่ใช่ค้นจากชื่อที่พิมพ์ จึงไม่มีทางได้กลุ่มของบัญชีอื่นที่ชื่อซ้ำกัน ใน Active Directory ระบบจะค้นบัญชีจาก `sAMAccountName` ที่เซิร์ฟเวอร์ตอบกลับภายใต้ `LDAP_SEARCH_BASE` ถ้าเจอมากกว่าหนึ่งบัญชี (เช่น ค้นข้ามหลายโดเมน) ระบบจะไม่อ่านกลุ่มและบันทึกคำเตือนไว้ใน log ให้กำหนด `LDAP_SEARCH_BASE` เป็นโดเมนเดียว
- บัญชีองค์กรจะอยู่ในระบบได้นานสุด `LDAP_SESSION_HOURS` ชั่วโมงต่อการเข้าสู่ระบบหนึ่งครั้ง (ค่าเริ่มต้น 12 ชั่วโมง ตั้งได้ 1–720) จากนั้นต้องเข้าสู่ระบบใหม่ บัญชีที่ถูกปิดหรือถูกถอดออกจากกลุ่มในไดเรกทอรีจึงหมดสิทธิ์ภายในเวลานี้ ส่วนบัญชีในระบบยังต่ออายุได้ตามปกติ
- ถ้ามีบัญชีในระบบชื่อเดียวกับบัญชีองค์กรอยู่ก่อน ระบบจะใช้บัญชีในระบบ ให้ปิดหรือเปลี่ยนชื่อบัญชีเดิมก่อน

## 8. ดู log และแก้ปัญหา

```bash
docker compose ps
docker compose logs -f api
docker compose logs web report-service backup
```

| อาการ | สาเหตุที่พบบ่อย |
|---|---|
| API ไม่เริ่มทำงาน และ log บอกว่าขาด `Jwt:SigningKey` หรือ `LicenseKeys` | `deploy/.env` ไม่ครบ หรือรัน `docker compose` จากโฟลเดอร์อื่นที่ไม่ใช่ `deploy/` |
| หน้าเว็บแจ้งว่าใบรับรองไม่ปลอดภัย | DNS ยังไม่ชี้มาที่เครื่อง หรือพอร์ต 80 ถูกปิดจากอินเทอร์เน็ต (Let's Encrypt ใช้ตรวจสอบ) ดู `docker compose logs web` |
| รายงานไม่ออก (503) | report-service ยังไม่พร้อม, `REPORT_TOKEN` สองฝั่งไม่ตรงกัน, มีคนออกรายงานพร้อมกันหลายคนจนรอคิวเกิน 20 วินาที (ลองใหม่อีกครั้ง) หรือหน่วยความจำไม่พอ (เพิ่ม `REPORT_MEMORY_LIMIT`) ดู `docker compose logs report-service` |
| รายงานไม่ออกหลังเปลี่ยน `REPORT_DB_PASSWORD` ใน `.env` | รหัสผ่านของบัญชีฐานข้อมูล `report_ro` ถูกตั้งครั้งเดียวตอนสร้างฐานข้อมูล การแก้ `.env` อย่างเดียวจึงไม่เปลี่ยนรหัสในฐานข้อมูล ให้ตั้งรหัสใหม่ในฐานข้อมูลให้ตรงกับ `.env` แล้วเริ่ม report-service ใหม่ (ดูด้านล่าง) |
| network ชนกับเครือข่ายเดิมของเซิร์ฟเวอร์ | เปลี่ยน `EDGE_SUBNET` ใน `.env` แล้วรัน `docker compose up -d` |

เปลี่ยนรหัสผ่านของ `report_ro` ให้ตรงกับ `REPORT_DB_PASSWORD` ใหม่ใน `.env` (รันในโฟลเดอร์ `deploy/` รหัสผ่านใช้ตัวอักษรและตัวเลขเท่านั้น):

```bash
docker compose exec postgres psql -U itasset -d itasset -c "ALTER ROLE report_ro PASSWORD '<REPORT_DB_PASSWORD ใหม่>'"
docker compose up -d report-service
```

## 9. หลังติดตั้ง

- เข้าสู่ระบบด้วย `admin` แล้วสร้างบัญชีเจ้าหน้าที่ ข้อมูลหลัก และตั้งค่าการแจ้งเตือนที่หน้า **ตั้งค่า**
- นำเข้าทะเบียนเดิมจาก Excel ได้ที่หน้า **ทรัพย์สิน → นำเข้าจาก Excel**
- ทำรายการใน [docs/overnight/OWNER-CHECKLIST.md](overnight/OWNER-CHECKLIST.md) ให้ครบ ได้แก่ ทดสอบกล้องมือถือจริง, SMTP, กฎค่าเสื่อมราคา และการตีความผู้รับอีเมลสรุป

ถ้าเป็นการย้ายมาจากระบบเดิมที่มี License Key แบบข้อความธรรมดา ให้ตั้ง `LICENSE_KEEP_PLAINTEXT=true` ไว้ก่อน แล้วทำตาม [คู่มือย้าย License Key](runbooks/license-key-encryption.md) ส่วนการติดตั้งใหม่ใช้ค่าเริ่มต้น `false` ได้เลย
