#!/usr/bin/env bash
# Run from the repository root after dotnet publish -o publish/jellyfin-plugin.
set -euo pipefail
version=$(awk -F'"' '/^version:/ {print $2}' src/MetaHub.Jellyfin/build.yaml)
tag=${1:-v$version}
[[ "$tag" == "v$version" || "$tag.0" == "v$version" ]] || { echo "Tag does not match build.yaml" >&2; exit 1; }
mkdir -p artifacts
stage=$(mktemp -d)
trap 'rmdir "$stage"' EXIT
# Jellyfin supplies EF Core, SQLite, Polly, DI and the other host contracts.
files=(src/MetaHub.Jellyfin/build.yaml)
for assembly in MetaHub.{Jellyfin,Domain,Infrastructure,Ingest,Identification,Enrichment,Export} \
                Npgsql Npgsql.EntityFrameworkCore.PostgreSQL \
                Polly.Extensions.Http Microsoft.Extensions.Http.Polly; do
    files+=("publish/jellyfin-plugin/$assembly.dll")
done
zip -MM -j "$stage/plugin.zip" "${files[@]}"
mv "$stage/plugin.zip" "artifacts/metahub-jellyfin-plugin-$tag.zip"
