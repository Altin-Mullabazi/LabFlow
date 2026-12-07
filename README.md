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
- xUnit dhe NetArchTest.Rules për testet e arkitekturës

## Nisja lokale

Kërkohet .NET 10 SDK (`dotnet --list-sdks` duhet të shfaqë `10.0.x`).

```bash
git clone https://github.com/Altin-Mullabazi/LabFlow.git
cd LabFlow
dotnet build
dotnet test               # testet e arkitekturës
```

Databaza (konfigurimi i Docker Compose mirëmbahet nga Çelik Salihu):

```bash
docker compose up -d      # PostgreSQL
dotnet run --project LabFlow.Api
```

## Dokumentet

Dokumentet autoritare ndodhen në `docs/`:

- `docs/LabFlow_SAD.md`: Software Architecture Document
- `docs/LabFlow_DDD.md`: Detailed Design Document (seksioni 3: paketat dhe rregullat e varësisë)
- modeli konceptual

## Përgjegjësitë

| Anëtari | Moduli | Përgjegjësitë |
|---|---|---|
| Altin Mullabazi | M1 Patient Portal | të gjitha paketat `PatientPortal` në katër projektet; `Application.Shared` (ndërfaqet), `InProcessEventPublisher`, `SystemClock`, `AuditLog`, `Api.Middleware`, `Program.cs`, testet e arkitekturës, README |
| Çelik Salihu | M2 Lab Processing | të gjitha paketat `LabProcessing` në katër projektet; `Domain.Shared`, `LabFlowDbContext`, `EfUnitOfWork`, `Api.Security`, `StaffAuthService`, `docker-compose` |
| Të dy | — | skeleti i përbashkët, modeli konceptual, SAD, DDD |
