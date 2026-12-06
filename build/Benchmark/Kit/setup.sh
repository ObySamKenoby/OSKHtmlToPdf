#!/usr/bin/env bash
# Prepares a Debian-based Linux computer (x64 or arm64) for the benchmark of oskhtmltopdf and wkhtmltopdf:
#
# - system packages: libraries of chrome-headless-shell, fonts, ICU for PowerShell;
# - wkhtmltopdf 0.12.6.1 from the official package for Debian 12 (bookworm), in /usr/local/bin;
# - PowerShell from the official archive, in tools/pwsh inside the kit (no installation in the system);
# - oskhtmltopdf from the archive oskhtmltopdf-<version>-linux-<arch>.tar.gz of the kit (the highest version), in oskhtmltopdf/;
# - install-browser: the build of chrome-headless-shell pinned by oskhtmltopdf.
#
# Run it as a normal user (sudo is used only for apt); it can be repeated: the steps already done are skipped.
# Usage: bash setup.sh
#
# Environment variables: PWSH_VERSION (default 7.7.0, at least 7.4), WKHTMLTOX_URL (another package of wkhtmltopdf, e.g. the
# one for Ubuntu jammy from https://github.com/wkhtmltopdf/packaging/releases).

set -euo pipefail

KIT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PWSH_VERSION="${PWSH_VERSION:-7.7.0}"
DOWNLOADS="$KIT/downloads"
PWSH_FOLDER="$KIT/tools/pwsh"
OSK_FOLDER="$KIT/oskhtmltopdf"

# As root Chrome does not start with the sandbox enabled, and install-browser would install the browser in the folder of root
if [ "$(id -u)" -eq 0 ]; then
    echo "Do not run setup.sh as root (nor with sudo): run it as a normal user, sudo is used only for apt." >&2
    exit 1
fi

# Names of the architecture for the packages of Debian, for PowerShell and for the archives of oskhtmltopdf
case "$(uname -m)" in
    aarch64)
        DEB_ARCH="arm64"
        RUNTIME_ARCH="arm64"
        ;;
    x86_64)
        DEB_ARCH="amd64"
        RUNTIME_ARCH="x64"
        ;;
    *)
        echo "Architecture $(uname -m) not supported: the kit is for Linux x64 and arm64." >&2
        exit 1
        ;;
esac

WKHTMLTOX_URL="${WKHTMLTOX_URL:-https://github.com/wkhtmltopdf/packaging/releases/download/0.12.6.1-3/wkhtmltox_0.12.6.1-3.bookworm_$DEB_ARCH.deb}"
WKHTMLTOX_DEB="$DOWNLOADS/$(basename "$WKHTMLTOX_URL")"
PWSH_ARCHIVE="powershell-$PWSH_VERSION-linux-$RUNTIME_ARCH.tar.gz"
PWSH_URL="https://github.com/PowerShell/PowerShell/releases/download/v$PWSH_VERSION/$PWSH_ARCHIVE"

step() {
    echo
    echo "=== $* ==="
}

# Name of a package for the version of the system: from Debian 13 and Ubuntu 24.04 many libraries have the suffix t64
package_name() {
    if apt-cache show "${1}t64" > /dev/null 2>&1; then
        echo "${1}t64"
    else
        echo "$1"
    fi
}

mkdir -p "$DOWNLOADS"

step "System packages"
sudo apt-get update

ICU="$(apt-cache pkgnames libicu | grep -E '^libicu[0-9]+$' | sort -V | tail -n 1)"
PACKAGES=(
    ca-certificates curl tar procps util-linux fontconfig fonts-liberation "$ICU"
    "$(package_name libasound2)" "$(package_name libatk-bridge2.0-0)" "$(package_name libatk1.0-0)"
    "$(package_name libatspi2.0-0)" "$(package_name libglib2.0-0)"
    libdbus-1-3 libexpat1 libgbm1 libnspr4 libnss3 libx11-6 libxcb1 libxcomposite1 libxdamage1 libxext6 libxfixes3
    libxkbcommon0 libxrandr2
)
sudo apt-get install -y --no-install-recommends "${PACKAGES[@]}"

step "wkhtmltopdf"
if [ -x /usr/local/bin/wkhtmltopdf ]; then
    echo "Already installed."
else
    curl -fSL --retry 3 -o "$WKHTMLTOX_DEB" "$WKHTMLTOX_URL"
    # Package for Debian 12: on newer systems apt resolves its dependencies with the t64 packages, which provide the old names
    sudo apt-get install -y "$WKHTMLTOX_DEB"
fi
/usr/local/bin/wkhtmltopdf --version

step "PowerShell $PWSH_VERSION"
if [ -x "$PWSH_FOLDER/pwsh" ]; then
    echo "Already in $PWSH_FOLDER."
else
    curl -fSL --retry 3 -o "$DOWNLOADS/$PWSH_ARCHIVE" "$PWSH_URL"
    mkdir -p "$PWSH_FOLDER"
    tar -xzf "$DOWNLOADS/$PWSH_ARCHIVE" -C "$PWSH_FOLDER"
    chmod +x "$PWSH_FOLDER/pwsh"
fi
"$PWSH_FOLDER/pwsh" -NoProfile -Command '$PSVersionTable.PSVersion.ToString()'

step "oskhtmltopdf"
ARCHIVE="$(ls "$KIT"/oskhtmltopdf-*-linux-"$RUNTIME_ARCH".tar.gz 2> /dev/null | sort -V | tail -n 1 || true)"

if [ -z "$ARCHIVE" ]; then
    echo "No archive oskhtmltopdf-<version>-linux-$RUNTIME_ARCH.tar.gz in the kit." >&2
    exit 1
fi

# Always extracted again, so an updated archive replaces the previous one
echo "Archive: $(basename "$ARCHIVE")"
rm -rf "$OSK_FOLDER"
mkdir -p "$OSK_FOLDER"
tar -xzf "$ARCHIVE" -C "$OSK_FOLDER"
OSK="$(ls "$OSK_FOLDER"/*/oskhtmltopdf | head -n 1)"
chmod +x "$OSK"
"$OSK" --language en --version

step "Browser (install-browser)"
"$OSK" --language en install-browser

step "Ready"
echo "To run the benchmark: bash $KIT/run-benchmark.sh"
