#!/usr/bin/env bash
# Runs Measure-Conversions.ps1 with wkhtmltopdf and oskhtmltopdf prepared by setup.sh. The results go to
# results/<date-time>/ (results.md, results.csv and the PDFs of the last run).
#
# The arguments are passed to the PowerShell script, e.g.:
#   bash run-benchmark.sh                       all the cases, 5 measured runs
#   bash run-benchmark.sh -Runs 3               3 measured runs
#   bash run-benchmark.sh -Cases C1,C5          only some cases

set -euo pipefail

KIT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PWSH="$KIT/tools/pwsh/pwsh"
OSK="$(ls "$KIT"/oskhtmltopdf/*/oskhtmltopdf 2> /dev/null | head -n 1 || true)"

# As root Chrome does not start with the sandbox enabled: every conversion of oskhtmltopdf would fail (exit code 3)
if [ "$(id -u)" -eq 0 ]; then
    echo "Do not run run-benchmark.sh as root (nor with sudo): run it as the user who ran setup.sh." >&2
    exit 1
fi

if [ ! -x "$PWSH" ] || [ -z "$OSK" ] || [ ! -x /usr/local/bin/wkhtmltopdf ]; then
    echo "Kit not prepared: run bash $KIT/setup.sh first." >&2
    exit 1
fi

# Label of the program from the name of its folder, e.g. oskhtmltopdf-0.9.0-linux-arm64 gives "oskhtmltopdf linux-arm64"
FOLDER="$(basename "$(dirname "$OSK")")"
LABEL="oskhtmltopdf linux-${FOLDER##*-linux-}"

mkdir -p "$KIT/results"

# No telemetry of PowerShell; the exit code is the number of failed runs
export POWERSHELL_TELEMETRY_OPTOUT=1
exec "$PWSH" -NoProfile -File "$KIT/Measure-Conversions.ps1" \
    -WkHtmlToPdf /usr/local/bin/wkhtmltopdf \
    -OskHtmlToPdf "$LABEL=$OSK" \
    -OutputPath "$KIT/results" \
    "$@"
