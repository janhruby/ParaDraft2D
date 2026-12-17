#!/usr/bin/env bash
set -euo pipefail

CONFIG="${1:-Release}"
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIST_ROOT="${REPO_ROOT}/dist"

for RID in win-x64 osx-arm64 linux-x64; do
  echo "Publishing ParaDraft.App (${RID})..."
  dotnet publish "${REPO_ROOT}/src/ParaDraft.App/ParaDraft.App.csproj" \
    -c "${CONFIG}" -r "${RID}" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -o "${DIST_ROOT}/${RID}/app"

  echo "Publishing ParaDraft.Cli (${RID})..."
  dotnet publish "${REPO_ROOT}/src/ParaDraft.Cli/ParaDraft.Cli.csproj" \
    -c "${CONFIG}" -r "${RID}" --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -o "${DIST_ROOT}/${RID}/cli"
done

echo "Done. Artifacts written to ${DIST_ROOT}"
