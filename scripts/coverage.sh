#!/usr/bin/env bash
# Покриття тестами. Звіт: coverage-report/index.html, підсумок: coverage-report/Summary.txt
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/.dotnet/tools"
status=0

nc -z localhost 1433 2>/dev/null || { echo "SQL Server недоступний на localhost:1433. Запустіть: docker compose up -d db"; exit 1; }

rm -rf coverage-results coverage-report

dotnet test tests/Lighthouse.Core.Tests --collect:"XPlat Code Coverage" --results-directory coverage-results/core || status=1
./scripts/test-api.sh --collect:"XPlat Code Coverage" --results-directory coverage-results/api || status=1

reportgenerator \
  -reports:"coverage-results/**/coverage.cobertura.xml" \
  -targetdir:coverage-report \
  -reporttypes:"Html;TextSummary" \
  -assemblyfilters:"+Lighthouse.*;-Lighthouse.Mobile;-Lighthouse.Api.Tests;-Lighthouse.Core.Tests;-Lighthouse.Simulation" \
  -classfilters:"-*Migrations*;-*.Program;-*Options;-Lighthouse.Shared.Contracts.*;-Lighthouse.Core.Entities.*" || status=1

[ -f coverage-report/Summary.txt ] && head -80 coverage-report/Summary.txt
[ $status -eq 0 ] && echo "ТЕСТИ: усе пройшло" || echo "ТЕСТИ: є збої (див. вище)"
exit $status
