#!/usr/bin/env bash
set -u
cd "D:/Users/User/source/repos/SarvNewVer-opencode-iso-002"
E="docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/closure-runs/58d28116f5ba90dae9417b8f789f664c72c45287"
load() {
  while IFS= read -r line; do
    [ -z "$line" ] && continue
    export "${line%%=*}=${line#*=}"
  done < "$E/provider-alpha-500k-diagnostic.env"
}
load
gate=1
[ "${TOOBA_CUSTOMER_PROVIDER_OPT_IN:-}" = CONFIRMED_DEV ] || gate=0
[ "${TOOBA_CUSTOMER_PROVIDER_DB:-}" = tooba_alpha ] || gate=0
[ "${TOOBA_CUSTOMER_PROVIDER_HOST:-}" = 127.0.0.1 ] || gate=0
[ "${TOOBA_CUSTOMER_PROVIDER_PORT:-}" = 5432 ] || gate=0
[ "${TOOBA_S08_PG_SYSTEM_ID:-}" = 7644592530349551654 ] || gate=0
[ -n "${TOOBA_CUSTOMER_PROVIDER_CONNECTION:-}" ] || gate=0
if [ "$gate" -ne 1 ]; then
  echo "ENV_GATE_FAILED"
  exit 9
fi
echo "ENV_GATE_OK start=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
MSYS_NO_PATHCONV=1 docker stats --no-stream --format '{{.MemUsage}}|{{.PIDs}}' postgres-db > /tmp/tooba53-stats-before.txt 2>&1 || true
start=$(date +%s)
dotnet test src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Tests/Tooba.CustomerAudience.Tests.csproj \
  --no-build --no-restore \
  --filter "Evidence=CustomerAudiencePostgres&FullyQualifiedName~Stage_confirm_and_replay_500000" \
  --logger "trx;LogFileName=provider-alpha-500k-diagnostic-2.trx" \
  --results-directory "$E" > "$E/provider-alpha-500k-diagnostic-2.log" 2>&1
code=$?
MSYS_NO_PATHCONV=1 docker stats --no-stream --format '{{.MemUsage}}|{{.PIDs}}' postgres-db > /tmp/tooba53-stats-after.txt 2>&1 || true
echo "end=$(date -u +%Y-%m-%dT%H:%M:%SZ) wall=$(( $(date +%s) - start ))s exit=$code"
