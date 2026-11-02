#!/usr/bin/env bash
# Fails when any NuGet package in the solution (including transitive ones) has a known vulnerability.
set -euo pipefail
cd "$(dirname "$0")/.."
output=$(dotnet list PermissionApp.slnx package --vulnerable --include-transitive 2>&1)
echo "$output"
if echo "$output" | grep -q "has the following vulnerable packages"; then
  exit 1
fi
