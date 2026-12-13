#!/bin/sh
set -eu
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_EnableDiagnostics=0
if ! command -v dotnet >/dev/null 2>&1 && [ -x ../../work/net/sdk/dotnet ]; then
    export DOTNET_ROOT="$(cd ../../work/net/sdk && pwd)"
    export DOTNET_CLI_HOME="$(cd ../../work/net && pwd)/home"
    export PATH="$DOTNET_ROOT:$PATH"
fi
command -v dotnet >/dev/null 2>&1 || { echo "Для проверки нужен .NET SDK 10."; exit 1; }
mkdir -p obj/offline
dotnet restore cyber-coordinator.slnx -m:1 --disable-build-servers --source "$PWD/obj/offline" -p:NuGetAudit=false
dotnet build cyber-coordinator.slnx --no-restore -m:1 --disable-build-servers -c Release
dotnet Checks/bin/Release/net10.0/Checks.dll
