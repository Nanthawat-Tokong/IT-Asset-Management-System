# TailAdmin Restyle Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the web app the TailAdmin admin-dashboard look (sidebar with icons, top bar, cards, tables, forms) without changing any behaviour.

**Architecture:** Restyle through the few shared places every page already uses: theme tokens in `index.css`, the class constants in `components/styles.ts`, the shell in `layout/AppLayout.tsx`, and the shared components. Pages keep their logic; the repeated inline card classes switch to one `cardClass` constant.

**Tech Stack:** React 19, Tailwind CSS 4, Vite, Vitest + Testing Library, oxlint. Reference (read only, never copied wholesale): TailAdmin free React at `C:/Users/Nanthawat/AppData/Local/Temp/claude/s/559610227601/scratchpad/tailadmin` (`src/index.css`, `src/components/layout/app-layout/`).

**Spec:** `docs/superpowers/specs/2026-12-22-tailadmin-restyle-design.md`

## Global Constraints

- No dark mode. No Flutter.
- No change to data, permissions, API calls or page behaviour; all existing frontend tests (297) keep passing.
- Nothing loaded from outside the site: no Google Fonts, no icon CDN. Font stays `Sarabun` (`--font-sans`).
- No new runtime dependencies (no ApexCharts, FullCalendar, Swiper, Flatpickr, icon packages). Icons are inline SVG in the repo.
- Primary colour = TailAdmin brand blue: `--color-brand-500: rgba(70, 95, 255, 1)` with its 50–950 scale copied from TailAdmin `src/index.css`.
- UI text stays Thai; existing accessible names stay (`เมนูหลัก`, `ออกจากระบบ`, `การแจ้งเตือน (ยังไม่อ่าน N)`).
- Footer `© 2026 Nanthawat Tokong. All rights reserved.` stays on every page.
- `THIRD-PARTY-NOTICES.md` carries TailAdmin's MIT licence text and copyright line (`Copyright (c) 2023 TailAdmin`).
- Commands run from `frontend/`: `npm run lint`, `npm run test -- --run`, `npm run build`.

## Review Focus

- Phone width 375 px: the page never scrolls sideways; wide tables scroll inside their own box. (Task 6 check)
- On a phone, the menu drawer closes after choosing a page, on Escape and on a backdrop tap, and never stays over the content. (Task 3 tests)
- Long Thai labels ("ประวัติการใช้งานระบบ") and a long user full name wrap or truncate instead of pushing the header or sidebar wider. (Task 3 test + Task 6 screenshot)
- A USER account sees only "ทรัพย์สินของฉัน": the sidebar with a single item and no groups still renders correctly. (Task 3 test)
- An unread count of 0 shows no badge; 100 or more shows `99+`. (Task 3 test)

---

### Task 1: Theme tokens, shared class constants and the credit file

**Files:**
- Modify: `frontend/src/index.css`, `frontend/src/components/styles.ts`
- Create: `frontend/src/components/styles.test.ts`, `THIRD-PARTY-NOTICES.md`

**Interfaces:**
- Produces: `inputClass`, `primaryButton`, `secondaryButton`, `dangerButton`, `linkButton` (same names, new classes) and new `cardClass: string` exported from `components/styles.ts`; Tailwind tokens `brand-50…brand-950`, `shadow-theme-xs`, `shadow-theme-sm`, `shadow-theme-xl`, `text-title-sm` (18px/28px), `text-title-lg` (20px/30px).

- [x] **Step 1: Write the failing test** `styles.test.ts`:
  - `primaryButton` contains `bg-brand-500` and `hover:bg-brand-600`
  - `inputClass` contains `rounded-lg` and `focus:border-brand-300`
  - `cardClass` contains `rounded-2xl`, `border-gray-200`, `bg-white`
- [x] **Step 2: Run** `npx vitest run src/components/styles.test.ts` — Expected: FAIL (`cardClass` undefined).
- [x] **Step 3: Implement.** In `index.css` `@theme`, keep `--font-sans` and add the brand scale, `--shadow-theme-xs/sm/xl` and `--text-title-sm/lg` (with line heights) from TailAdmin. In `styles.ts` move the constants to TailAdmin's patterns (inputs `h-11 rounded-lg border-gray-300 px-4 shadow-theme-xs focus:border-brand-300 focus:ring-3 focus:ring-brand-500/10`; buttons `rounded-lg px-4 py-2.5 shadow-theme-xs`; danger stays red; `cardClass = 'rounded-2xl border border-gray-200 bg-white p-5 shadow-theme-xs'`). Write `THIRD-PARTY-NOTICES.md` with the TailAdmin MIT text.
- [x] **Step 4: Run** `npm run test -- --run` — Expected: all pass.
- [x] **Step 5: Commit** `feat(web): TailAdmin colour tokens and shared control styles`

### Task 2: Menu icons

**Files:**
- Create: `frontend/src/components/icons.tsx`
- Modify: `frontend/src/layout/nav.ts`, `frontend/src/layout/nav.test.ts`

**Interfaces:**
- Produces: `type IconName = 'dashboard' | 'box' | 'loan' | 'wrench' | 'clipboard' | 'report' | 'user' | 'building' | 'pin' | 'tag' | 'truck' | 'file' | 'users' | 'history' | 'settings' | 'bell' | 'menu' | 'chevron' | 'logout' | 'money' | 'shield'`; `function Icon({ name, className }: { name: IconName; className?: string }): JSX.Element` rendering a 24×24 `<svg aria-hidden="true">` with `stroke="currentColor"`; `NavItem.icon: IconName` (required).

- [x] **Step 1: Failing test** in `nav.test.ts`: for each role, every item from `visibleNav(role)` has a non-empty `icon`; and `render(<Icon name="box" />)` gives an `svg` with `aria-hidden="true"`.
- [x] **Step 2: Run** `npx vitest run src/layout/nav.test.ts` — Expected: FAIL.
- [x] **Step 3: Implement** `icons.tsx` (simple stroke paths, one per name) and add an `icon` to every `NAV_ITEMS` entry.
- [x] **Step 4: Run** the nav tests — Expected: PASS.
- [x] **Step 5: Commit** `feat(web): inline SVG icons for the menu`

### Task 3: TailAdmin shell (sidebar, drawer, top bar, user menu)

**Files:**
- Create: `frontend/src/layout/Sidebar.tsx`, `frontend/src/layout/TopBar.tsx`, `frontend/src/layout/AppLayout.test.tsx`
- Modify: `frontend/src/layout/AppLayout.tsx`

**Interfaces:**
- Consumes: `Icon`, `IconName`, `NavItem.icon` (Task 2); `cardClass`, buttons (Task 1); existing `useAuth`, `useUnreadCount`, `visibleNav`, `roleLabel`, `Copyright`.
- Produces: `Sidebar({ open, onClose }: { open: boolean; onClose: () => void })`, `TopBar({ onMenu, menuOpen }: { onMenu: () => void; menuOpen: boolean })`; `AppLayout` keeps its name and route usage.

Behaviour: desktop (≥ `lg`) shows a fixed 290 px white sidebar with the title, grouped items with icons, active item `bg-brand-50 text-brand-500`, groups (`ข้อมูลหลัก`, `ผู้ดูแลระบบ`) as buttons that collapse/expand and start open when they contain the current page. Below `lg` the sidebar is an off-canvas drawer with a dark backdrop. The top bar has a ☰ button (`aria-label="เปิดเมนู"`, `aria-expanded`), the notifications link with a bell icon and badge, and a user button (full name + role, truncated) that opens a dropdown holding `ออกจากระบบ`.

- [x] **Step 1: Failing tests** in `AppLayout.test.tsx` (render inside the existing test providers with a mocked signed-in user; follow the pattern in `routes.test.tsx`):
  - `opens the drawer from ☰ and closes it after choosing a page` — click `เปิดเมนู` → `aria-expanded="true"`; click link `ทรัพย์สิน` → `aria-expanded="false"`
  - `closes the drawer on Escape and on the backdrop`
  - `collapses and expands a menu group` — click `ข้อมูลหลัก` → link `หน่วยงาน` gone; click again → back
  - `signs out from the user menu` — open the user button, click `ออกจากระบบ` → `logout` called
  - `shows no badge for 0 unread and 99+ for 120` — link name `การแจ้งเตือน (ยังไม่อ่าน 0)` has no badge text; with 120 the badge reads `99+`
  - `a USER sees only ทรัพย์สินของฉัน` — navigation `เมนูหลัก` has exactly one link
  - `a long full name is truncated` — the name element has class `truncate`
- [x] **Step 2: Run** `npx vitest run src/layout/AppLayout.test.tsx` — Expected: FAIL.
- [x] **Step 3: Implement** `Sidebar.tsx`, `TopBar.tsx`, and slim `AppLayout.tsx` to compose them, the main area (`bg-gray-50`, `p-4 md:p-6`, `max-w-screen-2xl mx-auto`) and `Copyright`. Escape listener and backdrop live in `Sidebar`; the dropdown closes on outside click and Escape.
- [x] **Step 4: Run** `npm run test -- --run` — Expected: all pass (fix only selectors in this task's own new test file; existing tests must pass unchanged).
- [x] **Step 5: Commit** `feat(web): TailAdmin sidebar, mobile drawer and top bar`

### Task 4: Shared components and page cards

**Files:**
- Modify: `frontend/src/components/DataTable.tsx`, `Modal.tsx`, `PageHeader.tsx`, `StatusBadge.tsx`, `Pagination.tsx`, `Field.tsx`, `SearchInput.tsx`, `ConfirmDialog.tsx`, and every feature file containing `rounded-lg border border-slate-200 bg-white` (18 places: find with `grep -rn "rounded-lg border border-slate-200 bg-white" src`)

**Interfaces:**
- Consumes: `cardClass` and the buttons (Task 1).

- [x] **Step 1: Restyle** to TailAdmin patterns: tables in a `rounded-2xl border-gray-200` box, header row `bg-gray-50 text-gray-500 text-xs font-medium`, cells `px-5 py-3`, rows `hover:bg-gray-50`; modal `rounded-2xl shadow-theme-xl` with a `bg-gray-900/50` backdrop; badges `rounded-full px-2.5 py-0.5 text-xs font-medium` in soft tones (Tailwind `bg-green-50 text-green-700`, amber, red, gray); page header title `text-title-sm font-semibold text-gray-800`. Replace each inline card class with `cardClass` (keep the existing extra padding/span classes after it).
- [x] **Step 2: Run** `npm run lint` and `npm run test -- --run` — Expected: no lint errors, all tests pass.
- [x] **Step 3: Commit** `feat(web): TailAdmin tables, modals, badges and cards`

### Task 5: Dashboard stat cards

**Files:**
- Modify: `frontend/src/features/dashboard/DashboardPage.tsx`, `DashboardPage.test.tsx`

**Interfaces:**
- Consumes: `Icon` (Task 2), `cardClass` (Task 1).
- Produces: `Card({ label, value, to, icon, tone }: { label: string; value: string; to?: string; icon: IconName; tone: 'brand' | 'green' | 'amber' | 'red' | 'gray' })` (file-local).

- [x] **Step 1: Failing test** in `DashboardPage.test.tsx`: each of the five card labels (`มูลค่าซื้อรวม (บาท)` … `คำขอยืมรออนุมัติ`) sits in a card that contains an `svg[aria-hidden="true"]`; the linked cards still link to `/reports`, `/maintenance`, `/loans`.
- [x] **Step 2: Run** `npx vitest run src/features/dashboard` — Expected: FAIL.
- [x] **Step 3: Implement**: TailAdmin metric card (icon in a 48 px rounded tile tinted by `tone`, label `text-sm text-gray-500`, value `text-title-sm font-bold text-gray-800`); icons/tones: purchase value `money`/brand, book value `money`/green, warranty `shield`/amber, repairs `wrench`/red, loans `loan`/gray. Chart sections use `cardClass`; chart colour `#465fff` first in `COLORS`.
- [x] **Step 4: Run** `npm run test -- --run` — Expected: all pass.
- [x] **Step 5: Commit** `feat(web): dashboard metric cards with icons`

### Task 6: Check it in a real browser, desktop and phone

**Files:** none in the repo (scripts live in the scratchpad).

- [x] **Step 1:** `docker compose --profile app up -d --build web` from the repo root, then `bash deploy/verify.sh http://localhost:8080` — Expected: every line `PASS`.
- [x] **Step 2:** With puppeteer-core and the installed Chrome, sign in as `admin` / `P@ssw0rd!` and as `user` / `P@ssw0rd!`; visit `/dashboard`, `/assets`, an asset page, `/loans`, `/maintenance`, `/stock-counts`, `/reports`, `/admin/users`, `/me` at 1400×900 and 375×812. For each: 0 `securitypolicyviolation` events, and at 375 px `document.documentElement.scrollWidth <= innerWidth`. Save screenshots.
- [x] **Step 3:** Look at the screenshots; fix anything that overflows, overlaps or is unreadable, re-run Steps 1–2.
- [x] **Step 4:** `npm run lint`, `npm run test -- --run`, `npm run build` — Expected: clean. Commit any fixes as `fix(web): …`.
