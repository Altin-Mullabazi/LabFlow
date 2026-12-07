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

## Nisja lokale

```bash
docker compose up -d      # PostgreSQL
dotnet test               # testet e arkitekturës
dotnet run --project LabFlow.Api
```

Dokumentet (modeli konceptual, SAD, DDD) ndodhen në `docs/`.
