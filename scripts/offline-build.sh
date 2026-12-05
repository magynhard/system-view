#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
prefix="${1:-/usr}"
nuget_feed="$PWD/nuget-feed"
if [[ ! -d "$nuget_feed" ]]; then
    echo "Missing offline NuGet feed directory: $nuget_feed" >&2
    exit 1
fi

export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_MULTILEVEL_LOOKUP=0
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_CLI_HOME="$PWD/build/dotnet-home"
export NUGET_PACKAGES="$PWD/build/nuget-cache"
mkdir -p "$DOTNET_CLI_HOME" "$NUGET_PACKAGES"

cat > "$PWD/build/NuGet.offline.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="offline" value="$nuget_feed" />
  </packageSources>
</configuration>
EOF

rid="linux-$(uname -m | sed 's/x86_64/x64/; s/aarch64/arm64/')"

dotnet restore SystemView.sln --configfile "$PWD/build/NuGet.offline.config" --ignore-failed-sources
dotnet format SystemView.sln --verify-no-changes --no-restore
make locales
dotnet test tests/SystemView.Tests/SystemView.Tests.csproj -c Release --no-restore

# Restore the runtime-specific self-contained graph from the offline NuGet feed.
dotnet restore src/SystemView/SystemView.csproj -r "$rid" \
    -p:SelfContained=true -p:PublishTrimmed=true \
    --configfile "$PWD/build/NuGet.offline.config" --ignore-failed-sources

make install-bundle PREFIX="$prefix" RID="$rid" NUGET_SOURCE="$nuget_feed"

for database in /usr/share/hwdata/pci.ids /usr/share/misc/pci.ids; do
    if [[ -f "$database" ]]; then
        install -Dm644 "$database" "${DESTDIR:-}$prefix/share/hwdata/pci.ids"
        break
    fi
done
if [[ -f /usr/share/libdrm/amdgpu.ids ]]; then
    install -Dm644 /usr/share/libdrm/amdgpu.ids "${DESTDIR:-}$prefix/share/libdrm/amdgpu.ids"
fi
python3 scripts/packaging.py licenses "${DESTDIR:-}$prefix"
