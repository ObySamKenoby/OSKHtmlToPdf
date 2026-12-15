# Image of the installation test on Linux x64: Ubuntu 24.04 without the .NET SDK, with only the packages listed in the README
# for the single-file executable, and an unprivileged user. The executable and the browser are not part of the image:
# build/Test-Install.ps1 extracts the archive and installs the browser from scratch at every run.
FROM ubuntu:24.04

# System libraries of chrome-headless-shell, a font and the configuration of fontconfig (README, section Linux), libicu and
# ca-certificates for the single-file executable
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        libasound2t64 \
        libatk-bridge2.0-0t64 \
        libatk1.0-0t64 \
        libatspi2.0-0t64 \
        libdbus-1-3 \
        libexpat1 \
        libgbm1 \
        libglib2.0-0t64 \
        libnspr4 \
        libnss3 \
        libx11-6 \
        libxcb1 \
        libxcomposite1 \
        libxdamage1 \
        libxext6 \
        libxfixes3 \
        libxkbcommon0 \
        libxrandr2 \
        fontconfig-config \
        fonts-liberation \
        libicu74 \
        ca-certificates \
    && rm -rf /var/lib/apt/lists/*

# Unprivileged user: the sandbox of the browser is active, as in the default options
RUN useradd --create-home tester

USER tester
WORKDIR /home/tester
