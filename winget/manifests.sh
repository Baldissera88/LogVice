#!/bin/sh
# Writes the winget manifests for one LogVice release.
# Usage: winget/manifests.sh <version> <LogVice.msi> <release notes file> <output folder>
set -e

version="$1"
msi="$2"
notes="$3"
out="$4"
if [ -z "$version" ] || [ ! -f "$msi" ] || [ -z "$out" ]; then
  echo "Usage: $0 <version> <LogVice.msi> <release notes file> <output folder>" >&2
  exit 2
fi

id=DanielBaldissera.LogVice
repo=Baldissera88/LogVice
schema=1.12.0
url="https://github.com/$repo/releases/download/v$version/LogVice.msi"
code=$(msiinfo export "$msi" Property | awk -F'\t' '$1=="ProductCode"{print $2}' | tr -d '\r')
upgrade=$(msiinfo export "$msi" Property | awk -F'\t' '$1=="UpgradeCode"{print $2}' | tr -d '\r')
sha=$(sha256sum "$msi" | cut -d' ' -f1 | tr 'a-f' 'A-F')
date=$(date -u +%Y-%m-%d)
dir="$out/manifests/d/DanielBaldissera/LogVice/$version"
mkdir -p "$dir"

cat > "$dir/$id.yaml" <<EOF
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.version.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
EOF

cat > "$dir/$id.installer.yaml" <<EOF
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
MinimumOSVersion: 10.0.14393.0
InstallerType: msi
Scope: machine
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
FileExtensions:
- etl
- evtx
- lo_
- log
ProductCode: '$code'
ReleaseDate: $date
AppsAndFeaturesEntries:
- DisplayName: LogVice
  Publisher: Daniel L. Baldissera
  ProductCode: '$code'
  UpgradeCode: '$upgrade'
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $sha
ManifestType: installer
ManifestVersion: $schema
EOF

{
  cat <<EOF
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
PackageLocale: en-US
Publisher: Daniel L. Baldissera
PublisherUrl: https://github.com/Baldissera88
PublisherSupportUrl: https://github.com/$repo/issues
Author: Daniel L. Baldissera
PackageName: LogVice
PackageUrl: https://github.com/$repo
License: Vice Tools License (free to use)
LicenseUrl: https://github.com/$repo/blob/v$version/LICENSE
Copyright: Copyright (c) 2026 Daniel L. Baldissera
ShortDescription: Log viewer for ConfigMgr, Intune and Windows logs, in the spirit of CMTrace.
Description: |-
  LogVice opens the logs an endpoint admin reads every day: ConfigMgr client and site server logs, Intune Management Extension logs, CBS, DISM and Panther logs, Windows Update ETL traces and Windows event logs.
  It reads large files in the background, merges several logs by time, follows logs as they are written, explains error codes, and can follow one application, update, package or baseline through every client log as a single timeline.
Moniker: logvice
Tags:
- cmtrace
- configmgr
- evtx
- intune
- log-viewer
- logs
- mecm
- sccm
- troubleshooting
- windows-update
EOF
  if [ -n "$notes" ] && [ -s "$notes" ] && grep -q '[^[:space:]]' "$notes"; then
    echo "ReleaseNotes: |-"
    tr -d '\r' < "$notes" | awk 'NF{found=1} found' | sed -e 's/[[:space:]]*$//' -e 's/^/  /' -e 's/^  $//'
  fi
  cat <<EOF
ReleaseNotesUrl: https://github.com/$repo/releases/tag/v$version
Documentations:
- DocumentLabel: Changelog
  DocumentUrl: https://github.com/$repo/blob/v$version/CHANGELOG.md
ManifestType: defaultLocale
ManifestVersion: $schema
EOF
} > "$dir/$id.locale.en-US.yaml"

echo "Wrote $dir"
