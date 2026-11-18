# ระบบจัดการวัสดุและครุภัณฑ์ไอที (IT Asset Management System)

ระบบทะเบียนทรัพย์สินไอทีแบบรวมศูนย์ผ่านเว็บ — ดูรายละเอียดการออกแบบที่ [docs/superpowers/specs/2026-11-18-it-asset-management-design.md](docs/superpowers/specs/2026-11-18-it-asset-management-design.md)

## สิ่งที่ต้องติดตั้ง

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (ใช้ Linux containers)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 22](https://nodejs.org/)

## เริ่มระบบ

```bash
docker compose up -d
```

| บริการ | ที่อยู่ |
|---|---|
| PostgreSQL | `localhost:5432` (db `itasset`, user `itasset`, password `itasset_dev` — ใช้เฉพาะเครื่องพัฒนา) |
| Loki | http://localhost:3100 |
| Grafana | http://localhost:3000 |
