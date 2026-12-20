# LabFlow.Web

Frontend React për portalin e laboratorit mjekësor LabFlow (Vite, TypeScript).

## Dizajni

Ndërfaqja është vetëm e çelët dhe klinike: `theme.css` përmban paletën e vetme të verifikuar me kontrast, me sipërfaqe të bardha, kufij të hollë dhe blu klinike `#0b5cad`. Nuk përdoren fonte, CDN, paketa UI ose tema të errëta. Komponentët bazë, gjendjet e ngarkimit, tabelat mobile dhe fokusimi i dukshëm janë te `src/shared/styles/`.

- **Variablat** janë te `src/shared/styles/theme.css`: ngjyrat (`--color-*`),
  hapësirat `--space-1`…`--space-8`, rrezet `--radius-*`, hijet `--shadow-*`, madhësitë
  e fontit `--text-*` dhe gjerësia e faqes `--content-width`. Ngjyrat kanë një burim të vetëm, `palette.ts`; testi
  `palette.test.ts` kontrollon që `theme.css` ka të njëjtat vlera dhe që çdo çift tekst/sfond ka kontrast ≥ 4.5:1.
  Kur ndryshon një ngjyrë, ndryshoje në të dy skedarët.
- **Klasat bazë** janë te `src/shared/styles/components.css`: `.btn` (`.btn-primary`, `.btn-secondary`, `.btn-ghost`,
  `.btn-danger`, `.btn-sm`), `.card`, `.field`/`.input`, `.badge-*`, `.alert-*`, `.table` dhe `.table-cards` (karta në
  ekran ≤ 640px, me `data-label` në çdo qelizë), `.skeleton`, `.empty-state` dhe ndihmësit `.stack`, `.cluster`,
  `.grid`. Komponentët `Alert`, `LoadingRows` dhe `EmptyState` (`src/shared/feedback.tsx`) i përdorin këto klasa me
  rolet e duhura (`alert`, `status`).
- **Faqe e re:** thirr `usePageTitle('Titulli')` (skeda bëhet "Titulli · LabFlow"), përdor `.page-header` me
  `.page-title`, përmbajtjen në `.card` dhe veprimet me `.btn`. Faqet e mbrojtura të portalit shtohen si fëmijë të
  `PortalShell` te `src/app/router.tsx`.
- **Rregullat:** kontrast ≥ 4.5:1, `:focus-visible` i dukshëm, `label` për çdo fushë, `role="alert"` për gabimet,
  `role="status"` për ngarkimin, statusi gjithmonë me tekst (jo vetëm me ngjyrë) dhe pa animacione nën
  `prefers-reduced-motion`.

## Hyrja e stafit

Stafi hyn te `/staff/login` me email dhe fjalëkalim; pas hyrjes profili (roli, lejet) lexohet nga `GET /api/employees/me`, jo nga token-i. Faqet e reja të stafit shtohen si fëmijë të `StaffLayout` te `src/app/router.tsx` dhe lidhja e tyre te `staffNavItems` (`src/features/staff/nav.ts`).
Përdorues demo (vetëm në Development me `Database:SeedDemoData=true`): `lab.demo@labflow.local` (Laborant) ose `tech1.demo@labflow.local` (Teknik), me fjalëkalimin `DemoDataSeeder.DemoPassword` (shih `LabFlow.Infrastructure/Shared/DemoDataSeeder.cs`).

## Ekranet e stafit (M2)

Të gjitha rrugët `/staff/*` kërkojnë hyrjen e stafit (`RequireStaff`); serveri i kontrollon rolet përsëri në çdo kërkesë.

| Rruga | Kush e sheh |
| --- | --- |
| `/staff/login` | publike |
| `/staff` | çdo rol (përmbledhje sipas rolit) |
| `/staff/account` | çdo rol (ndryshimi i fjalëkalimit) |
| `/staff/samples`, `/staff/samples/:id` | Laborant, Teknik, Administrator |
| `/staff/samples/new` | Laborant, Teknik |
| `/staff/worklist`, `/staff/validation` | Teknik |
| `/staff/worklists` | Laborant, Administrator |
| `/staff/employees`, `/staff/employees/new`, `/staff/employees/:id` | Administrator |

Brenda faqes së mostrës veprimet shfaqen sipas rolit: pranimi (Laborant, Teknik), përfundimi dhe anulimi (Laborant), caktimi dhe anulimi i proceseve (Laborant, Administrator). Etiketa për printim është te `/staff/samples/:id/label`, jashtë layout-it.

## Portali i pacientit

Rrugët e pacientit janë:

- `/portal/login` — hyrje me numër personal dhe kod SMS.
- `/portal` — përmbledhje e mbrojtur me statistika nga kërkesat dhe raportet, dhe kartën "Rezultatet e fundit" të raportit më të ri.
- `/portal/reports` dhe `/portal/reports/:id` — raportet dhe detaji laboratorik me historik numerik kur të dhënat ekzistojnë; kërkim sipas numrit, filtër sipas vitit dhe renditje.
- `/portal/requests` — kërkesat, ecuria dhe filtrat.
- `/portal/history` — historiku i analizave: rezultatet e deri 20 raporteve më të reja të grupuara sipas analizës, me vlerën e fundit, ndryshimin numerik, grafik me intervalin normal dhe tabelën e vlerave. Pa interpretim mjekësor.
- Në dy minutat e fundit të sesionit portali shfaq paralajmërimin "Sesioni skadon për mm:ss" (pa rinovim token-i).

Përmbledhja llogarit në klient numrin e raporteve të lëshuara, kërkesat e hapura, analizat në procesim/përfunduara, shpërndarjen e statuseve, gjashtë muajt e fundit dhe aktivitetin e fundit, vetëm nga endpointet ekzistuese të portalit. Nuk shfaqen ose hamendësohen të dhëna profili të pacientit.

## Verifikimi

Nga `LabFlow.Web` ekzekutoni `npm.cmd run lint`, `npm.cmd test` dhe `npm.cmd run build`.
