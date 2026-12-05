FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update -qq && apt-get install -y --no-install-recommends \
    ca-certificates curl git python3 make dpkg-dev pkg-config \
    libgtk-4-dev libgtk-4-bin libadwaita-1-dev libglib2.0-dev-bin \
    libicu74 libssl3t64 libstdc++6 zlib1g \
    librsvg2-dev librsvg2-common libdconf1 dconf-gsettings-backend \
    gsettings-desktop-schemas pci.ids libdrm-common \
    gettext appstream desktop-file-utils patchelf file squashfs-tools \
    adwaita-icon-theme dbus-bin && rm -rf /var/lib/apt/lists/*
WORKDIR /opt/system-view
COPY scripts/packaging.py scripts/packaging.py
COPY packaging/sources.json packaging/sources.json
COPY Directory.Build.props Directory.Build.props
COPY src/SystemView/SystemView.csproj src/SystemView/SystemView.csproj
COPY src/SystemView.Core/SystemView.Core.csproj src/SystemView.Core/SystemView.Core.csproj
COPY tests/SystemView.Tests/SystemView.Tests.csproj tests/SystemView.Tests/SystemView.Tests.csproj
COPY tests/SystemView.SmokeTests/SystemView.SmokeTests.csproj tests/SystemView.SmokeTests/SystemView.SmokeTests.csproj
RUN python3 scripts/packaging.py fetch-tools /opt/tools && \
    python3 scripts/packaging.py fetch-nuget /opt/nuget-feed
ENV DOTNET_ROOT="/opt/tools/dotnet"
ENV DOTNET_MULTILEVEL_LOOKUP=0
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
ENV DOTNET_NOLOGO=1
ENV PATH="/opt/tools/dotnet:/opt/tools:${PATH}"
WORKDIR /src
COPY . .
RUN cp -a /opt/nuget-feed ./nuget-feed
ENTRYPOINT ["bash", "scripts/appimage-container.sh"]
