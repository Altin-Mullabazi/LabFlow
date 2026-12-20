# LabFlow

Sistem për menaxhimin e një laboratori mjekësor (LIMS). Projekt i lëndës *Dizajni i Sistemit të Softuerit*, Kolegji UBT.

## Arkitektura

Layered Architecture me katër shtresa, e organizuar si Modular Monolith, me Dependency Inversion në kufirin e persistencës (Separated Interface). Platforma: .NET 10, ASP.NET Core Web API, PostgreSQL.

| Projekti | Shtresa | Referon |
|---|---|---|
| `LabFlow.Api` | Presentation | `Application`; `Infrastructure` vetëm te `Composition` (DI) |
| `LabFlow.Application` | Application | `Domain` |
| `LabFlow.Domain` | Domain | asgjë |
| `LabFlow.Infrastructure` | Infrastructure | `Application`, `Domain` (implementon portat e Application) |
| `LabFlow.Tests` | Teste, përfshirë testet e arkitekturës | të gjitha |

Modulet janë ndarje vertikale: çdo modul ka paketat e veta në çdo shtresë.

| Modul | Emri i paketës | Përgjegjës |
|---|---|---|
| M1 — Patient Portal | `PatientPortal` | Altin Mullabazi |
| M2 — Lab Processing | `LabProcessing` | Çelik Salihu |
| Kerneli i përbashkët (jo modul) | `Shared`, `Api.Security`, `Api.Middleware`, `Api.Composition` | të dy; ndarja klasë për klasë shkruhet këtu kur të miratohet |

Rregullat e varësisë mbrohen nga testet në `LabFlow.Tests/Architecture` (`dotnet test`). Ato duhet të kalojnë para se të shtohet klasa e parë e modulit.

## Teknologjitë

- .NET 10 (SDK i fiksuar te `global.json`), C#
- ASP.NET Core Web API me kontrollues
- PostgreSQL, në Docker Compose për zhvillim lokal
- EF Core me Npgsql (vetëm në `LabFlow.Infrastructure`), emrat në `snake_case`
- xUnit dhe NetArchTest.Rules për testet e arkitekturës; Testcontainers (PostgreSQL) për testet e integrimit

## Zhvillimi lokal

Kërkohen .NET 10 SDK (versioni te `global.json`; `dotnet --list-sdks`) dhe Docker Desktop.

```bash
git clone https://github.com/Altin-Mullabazi/LabFlow.git
cd LabFlow
dotnet build
```

### Databaza

PostgreSQL 16 ekzekutohet në Docker Compose (konfigurimi mirëmbahet nga Çelik Salihu). Përdoruesi, fjalëkalimi,
baza dhe porti te `docker-compose.yml` përputhen me `ConnectionStrings:LabFlow` te `LabFlow.Api/appsettings.json`.
Këto vlera janë vetëm për zhvillim.

```bash
docker compose up -d      # nis PostgreSQL; `docker compose ps` duhet të tregojë "healthy"
docker compose down       # e ndal, të dhënat mbeten në volumin labflow-db-data
docker compose down -v    # e ndal dhe e fshin volumin: databaza rikrijohet nga e para te nisja tjetër
```

Skema krijohet dhe përditësohet me migrimet e EF Core (Faza B, DDD 0.8.1), te
`LabFlow.Infrastructure/Shared/Migrations`. Kush ka një databazë të krijuar para migrimeve (me `EnsureCreated`) bën
`docker compose down -v` dhe `docker compose up -d`: aplikacioni nuk niset mbi një databazë pa historik migrimesh.

#### Ndryshimet e skemës

Mjeti `dotnet-ef` është te `.config/dotnet-tools.json` (`dotnet tool restore`). Procedura e DDD 0.8.1:

1. `git pull --rebase` para çdo ndryshimi të skemës.
2. Ndrysho entitetin ose konfigurimin e tij.
3. `dotnet ef migrations add <Moduli>_<Çfarë> --project LabFlow.Infrastructure --output-dir Shared/Migrations`
4. Provo lokalisht (`dotnet ef database update --project LabFlow.Infrastructure` ose nisja e API-së).
5. Një commit i vetëm me modelin dhe migrimin bashkë.
6. Vetëm një migrim në ajër njëkohësisht: prit derisa i yti të jetë në `master` para se të nisësh tjetrin.
7. Konflikt te `LabFlowDbContextModelSnapshot.cs`: `dotnet ef migrations remove`, `git pull --rebase`, rigjenero.
8. Kurrë mos ndrysho një migrim që është në `master`; për korrigjim shto një migrim të ri.

### Sekretet (user-secrets)

Vlerat lokale që ndryshojnë nga `appsettings.json`, si dhe çelësat dhe fjalëkalimet, vendosen me user-secrets.
`LabFlow.Api` e ka tashmë `UserSecretsId`, prandaj `init` nevojitet vetëm nëse mungon. Sekretet ruhen jashtë repo-s
(në profilin e përdoruesit). Mos i commit-o kurrë çelësa ose fjalëkalime reale.

```bash
dotnet user-secrets init --project LabFlow.Api
dotnet user-secrets set "ConnectionStrings:LabFlow" "Host=localhost;Port=5432;Database=labflow;Username=labflow;Password=<fjalëkalimi-lokal>" --project LabFlow.Api
dotnet user-secrets set "Jwt:Key" "<çelës-i-gjatë-i-rastësishëm>" --project LabFlow.Api
dotnet user-secrets set "Admin:Email" "<email-i-administratorit>" --project LabFlow.Api
dotnet user-secrets set "Admin:Password" "<fjalëkalim-lokal>" --project LabFlow.Api
dotnet user-secrets list --project LabFlow.Api
```

| Çelësi | Përdorimi |
|---|---|
| `ConnectionStrings:LabFlow` | Lidhja me PostgreSQL; nevojitet vetëm nëse ndryshon nga `appsettings.json`. |
| `Jwt:Key` | Çelësi HMAC i token-it JWT të stafit, **të paktën 32 karaktere**. Pa të aplikacioni nuk niset. |
| `Admin:Email`, `Admin:Password` | Llogaria e administratorit të parë. Fjalëkalimi: të paktën 10 karaktere, me shkronjë të madhe, të vogël, shifër dhe simbol. |

Një çelës i rastësishëm për `Jwt:Key` mund të krijohet në PowerShell:

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Opsionale te seksioni `Jwt` (kanë vlera të paracaktuara): `Issuer` (`LabFlow`), `Audience` (`LabFlow.Staff`) dhe
`LifetimeMinutes` (15). Nuk ka refresh token: kur skadon token-i, përdoruesi hyn përsëri
(`POST /api/staff/auth/login`). Seed-i i administratorit lidhet me nisjen e aplikacionit kur të ekzistojë entiteti
`Employee` (M2), sepse roli merret vetëm nga `Employee.Role`.

Variablat e mjedisit kanë përparësi edhe ndaj user-secrets, p.sh. `ConnectionStrings__LabFlow` ose `Jwt__Key`.

```bash
dotnet run --project LabFlow.Api   # http://localhost:5025/health
```

### Nisja nga zero

Hapat për një databazë të re me administratorin e parë. Profilet `http` dhe `https` te
`LabFlow.Api/Properties/launchSettings.json` vendosin `Database__InitializeOnStartup=true`: në nisje zbatohen
migrimet (databaza krijohet nëse mungon) dhe krijohet administratori nga `Admin:Email` dhe `Admin:Password` (opsionale: `Admin:PersonalNumber`,
parazgjedhur `ADMIN-0001`, dhe `Admin:FullName`, parazgjedhur `Administrator`). Nëse njëra nga dy vlerat mungon,
krijohet vetëm skema. Në një databazë ekzistuese zbatohen vetëm migrimet e reja; të dhënat mbeten.

```bash
docker compose up -d
dotnet user-secrets set "Jwt:Key" "<çelës-i-gjatë-i-rastësishëm>" --project LabFlow.Api
dotnet user-secrets set "Admin:Email" "<email-i-administratorit>" --project LabFlow.Api
dotnet user-secrets set "Admin:Password" "<fjalëkalim-lokal>" --project LabFlow.Api
dotnet run --project LabFlow.Api --launch-profile http
```

Hyrja e administratorit (token-i përdoret si `Authorization: Bearer <token>`):

```bash
curl -X POST http://localhost:5025/api/staff/auth/login -H "Content-Type: application/json" \
  -d '{"email":"<email-i-administratorit>","password":"<fjalëkalim-lokal>"}'
```

Rivendosja e databazës: `docker compose down -v`, pastaj `docker compose up -d` dhe `dotnet run` përsëri.

#### Të dhëna demo

Profili `http` vendos edhe `Database__SeedDemoData=true`. Me këtë flamur, vetëm në mjedisin `Development` dhe vetëm
kur databaza nuk ka asnjë pacient, në nisje (pas skemës dhe administratorit) shtohen të dhënat demo. Në çdo mjedis
tjetër, ose pa flamurin, nuk shtohet asgjë. Nisja e dytë nuk ndryshon asgjë.

- Stafi (fjalëkalimi i përbashkët `Demo-Pass-123!`, vetëm për zhvillim): `lab.demo@labflow.local` (LabEmployee),
  `tech1.demo@labflow.local` dhe `tech2.demo@labflow.local` (Technician).
- Analizat: Hemogram i plotë (CBC), Glukoza (GLU), Analiza e urinës (URI).
- Pacientët (me telefon të verifikuar): `1234567890` ka një kërkesë të përfunduar dhe një raport të lëshuar
  (`RPT-<viti>-00001`); `1987654321` ka një kërkesë në punë, pa raport.

Hyrja në portal: hap `/portal`, shkruaj numrin personal `1234567890` dhe merr kodin njëpërdorimësh nga log-u i API-së
(në `Development` dërguesi i SMS-ve e shkruan tekstin në log). Pastaj raporti shihet te `/portal/reports`.

Rivendosja e të dhënave demo: `docker compose down -v`, `docker compose up -d` dhe `dotnet run` përsëri.

### Fronti (LabFlow.Web)

Fronti React (Vite, TypeScript) ndodhet te `LabFlow.Web` dhe flet me `LabFlow.Api` vetëm me HTTP. Kërkon Node 20.19+
ose 22+. Gjatë zhvillimit Vite i përcjell `/api` dhe `/health` te `http://localhost:5025`, prandaj API-ja nuk ka nevojë
për CORS. Nise API-n me profilin `http`, jo `https`: me profilin `https`, `UseHttpsRedirection` i ridrejton kërkesat e
proxy-t te porti https.

```bash
dotnet run --project LabFlow.Api --launch-profile http
cd LabFlow.Web
npm install
npm run dev      # http://localhost:5173
```

Skriptet e tjera: `npm run lint` (oxlint), `npm run test` (vitest, jsdom) dhe `npm run build` (në `LabFlow.Web/dist`).

### Testet

```bash
dotnet test
```

Ekzekutohen testet e arkitekturës (`LabFlow.Tests/Architecture`), testet njësi të Domain (`LabFlow.Tests/Domain`) dhe
testet e integrimit (`LabFlow.Tests/Integration`). Testet e integrimit nisin vetë një kontejner PostgreSQL me
Testcontainers, prandaj Docker Desktop duhet të jetë duke punuar. Nuk kanë nevojë për `docker compose up`.

## Dokumentet

Dokumentet autoritare ndodhen në `docs/`:

- `docs/LabFlow_SAD.md`: Software Architecture Document
- `docs/LabFlow_DDD.md`: Detailed Design Document (seksioni 3: paketat dhe rregullat e varësisë)
- modeli konceptual

## Përgjegjësitë

| Anëtari | Moduli | Përgjegjësitë |
|---|---|---|
| Altin Mullabazi | M1 Patient Portal | të gjitha paketat `PatientPortal` në katër projektet; `Application.Shared` (ndërfaqet), `InProcessEventPublisher`, `SystemClock`, `AuditLog`, `Api.Middleware`, `Program.cs`, testet e arkitekturës, README; `LabFlow.Web/src/features/portal` |
| Çelik Salihu | M2 Lab Processing | të gjitha paketat `LabProcessing` në katër projektet; `Domain.Shared`, `LabFlowDbContext`, `EfUnitOfWork`, `Api.Security`, `StaffAuthService`, `docker-compose`; `LabFlow.Web/src/features/staff` |
| Të dy | — | skeleti i përbashkët, modeli konceptual, SAD, DDD; `LabFlow.Web/src/shared` dhe `LabFlow.Web/src/app` |
