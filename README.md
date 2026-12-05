# MarketMate E-commerce Platform

MarketMate is a full-stack commerce platform with a React storefront and admin
interface, and an ASP.NET Core API backed by SQL Server and Entity Framework
Core.

## Repository layout

- `backend/` — .NET 8 solution, API, application/domain layers, and SQL Server
  persistence. See [backend/README.md](backend/README.md) for database,
  configuration, and deployment details.
- `frontend/` — React 19, TypeScript, and Vite application. See
  [frontend/README.md](frontend/README.md) for frontend-specific instructions.
- `E-commerce Project — Detailed Module Description.md` and
  `ecommerce-clean-architecture-detailed-blueprint.md` — project and
  architecture references.

## Prerequisites

- .NET 8 SDK
- Node.js 22+ and npm
- SQL Server, configured as described in [backend/README.md](backend/README.md)

## Run locally

Start the API from the repository root:

```powershell
cd backend
dotnet run --project src/Shop.WebApi
```

In another terminal, start the frontend:

```powershell
cd frontend
npm ci
npm run dev
```

The Vite development server is normally available at `http://localhost:5173`.
The frontend API URL can be set in `frontend/.env.local`; see
`frontend/.env.example`. The API listens on the URL reported by `dotnet run`
(typically `http://localhost:5150`). Development startup applies pending
migrations when configured and requires a reachable SQL Server.

## Build and test

From the repository root:

```powershell
dotnet build backend\Shop.slnx
dotnet test backend\Shop.slnx
cd frontend
npm ci
npm run lint
npm run build
```

The .NET solution includes domain and application unit-test projects. The
frontend currently has lint and production-build checks; it does not yet have a
separate automated test suite.
