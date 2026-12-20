# LabFlow.Web

Fronti React i LabFlow (Vite, TypeScript). Si niset dhe si ndahen përgjegjësitë: shih `README.md` në rrënjë të repos,
seksioni "Fronti (LabFlow.Web)".

## Dizajni

Pamja ndërtohet vetëm me CSS të thjeshtë dhe SVG inline, pa paketa, fonte ose burime të jashtme (pa CDN, pa Google
Fonts): teksti përdor stivën e fonteve të sistemit.

- **Variablat** janë te `src/shared/styles/theme.css`: ngjyrat (`--color-*`, me temën e errët te
  `prefers-color-scheme: dark`), hapësirat `--space-1`…`--space-8`, rrezet `--radius-*`, hijet `--shadow-*`, madhësitë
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
