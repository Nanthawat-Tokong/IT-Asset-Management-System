# Restyle the web app in the TailAdmin look (design)

Date: 2026-12-22. Approved by the owner in conversation ("ได้").

## Intent

The owner's senior wants the web app to look like a professional admin dashboard, in the style of the free
TailAdmin React template, so the system looks credible when shown to the senior, the university and real users.
Nothing about how the system works changes. The look must stay responsive (desktop and phone). The UI stays Thai.

## Goals

- A TailAdmin-style shell: a white left sidebar with an icon for every menu item and collapsible groups, which
  becomes a slide-in drawer opened by ☰ on phones; a top bar with the notifications button and a user dropdown.
- TailAdmin styling for the shared parts: buttons, inputs, selects, tables, cards, modals, badges, page headers.
- Dashboard stat cards with an icon and a colour each.
- The copyright footer ("© 2026 Nanthawat Tokong. All rights reserved.") stays on every page.
- THIRD-PARTY-NOTICES.md credits TailAdmin under its MIT licence.

## Non-goals

- Dark mode (can be added later).
- Flutter / mobile app (later, separately).
- Any change to data, permissions, API calls or page behaviour.

## Anti-goals

- Breaking any existing behaviour: the current 297 frontend tests must keep passing (selectors that tests rely
  on, such as roles and labels, stay the same).
- Loading anything from outside the site: the CSP stays as it is (`font-src 'self'`), so TailAdmin's Google
  font Outfit is not used. The Sarabun font stays because Outfit has no Thai glyphs.
- Pulling in TailAdmin's extra libraries (ApexCharts, FullCalendar, Swiper, Flatpickr): recharts stays.

## Approaches

1. **Restyle through the shared pieces (picked).** Bring TailAdmin's colour tokens and class patterns into
   `index.css`, `components/styles.ts`, `AppLayout`, `DataTable`, `Modal`, `PageHeader`, `StatusBadge` and the
   dashboard cards. Every page changes at once and page logic is untouched. About 1–2 working days.
2. Copy TailAdmin's own component files and rewrite every page to use them. Closer to the demo, but every page
   changes and the risk of regressions is much higher, for little visible gain.
3. Start from the TailAdmin project and move our pages into it. The most work, and it throws away the current
   app structure and tests.

Approach 1 was picked: the app already routes almost all styling through a few shared files, so it gets the
TailAdmin look with the least risk.

## Decided

- TailAdmin's brand blue as the primary colour, white cards with rounded corners and light shadows, light grey
  table headers, a grouped sidebar with icons.
- Icons: inline SVG components kept in the repo (no icon font or CDN, to keep the CSP intact).
- No dark mode in this round.

## Left to the builder

- The exact icon for each menu item and stat card.
- Which TailAdmin class patterns map to which existing style constant, and fine spacing.
- Whether a menu group starts open or closed.
