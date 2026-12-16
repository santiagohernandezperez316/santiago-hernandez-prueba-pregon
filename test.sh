#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

# Credenciales de desarrollo: .env no se versiona; se crea desde .env.example si falta.
[ -f .env ] || cp .env.example .env

API_URL="http://localhost:5080"
API_PID=""
detener_api() { [ -n "$API_PID" ] && kill "$API_PID" 2>/dev/null || true; }
trap detener_api EXIT

echo "==> Backend: unitarias + integración (xUnit + Testcontainers)"
dotnet test backend/Pregon.slnx

echo "==> Frontend: dependencias"
[ -d frontend/node_modules ] || npm --prefix frontend ci
(cd frontend && npx playwright install chromium firefox)

echo "==> Frontend: tipos y build"
npm --prefix frontend run build

echo "==> Frontend: unitarias y de componentes (Vitest)"
npm --prefix frontend test

echo "==> Frontend: e2e + accesibilidad (Playwright + axe, API simulada)"
(cd frontend && npx playwright test)

echo "==> Smoke e2e contra la API real (docker compose + API + interfaz)"
docker compose up -d --wait db
dotnet build backend/src/Pregon.Api -c Release -o .smoke/api --nologo -v q
(cd .smoke/api && ASPNETCORE_ENVIRONMENT=Development exec dotnet Pregon.Api.dll --urls "$API_URL") > .smoke/api.log 2>&1 &
API_PID=$!
for _ in $(seq 1 60); do curl -sf -o /dev/null "$API_URL/api/v1/campanas/NAV-2026/prospectos" && break; sleep 1; done
(cd frontend && npx playwright test -c playwright.smoke.config.ts)

echo "==> OK: todas las pruebas pasaron"
