#!/usr/bin/env bash
# Packs REPL.SDK and REPL.Templates into a private folder feed. Usage: scripts/publish-feed.sh [feed-dir]
# The feed defaults to $REPL_FEED, else the Feeds folder at the repository root. Nothing is sent anywhere: a folder feed is just a directory of .nupkg files.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
feed="${1:-${REPL_FEED:-$root/Feeds}}"
mkdir -p "$feed"
dotnet pack "$root/src/REPL.SDK/REPL.SDK.csproj" -c Release -o "$feed" --nologo -v q
dotnet pack "$root/src/REPL.csproj" -c Release -o "$feed" --nologo -v q
dotnet pack "$root/tools/CommandsMD/CommandsMD.csproj" -c Release -o "$feed" --nologo -v q
dotnet pack "$root/templates/REPL.Templates.csproj" -c Release -o "$feed" --nologo -v q
echo "published to $feed:"
ls -1 "$feed" | grep -E '^(REPL\.(SDK|Tool|Templates)|CommandsMD)\.' | sed 's/^/  /'
echo "next: dotnet new install \"$feed/REPL.Templates.<version>.nupkg\"   (or see AGENTS.md)"
