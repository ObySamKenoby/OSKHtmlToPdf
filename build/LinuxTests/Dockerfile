# Image of the tests on Linux x64: .NET SDK on Ubuntu 24.04, the system libraries of chrome-headless-shell, a font with the
# configuration of fontconfig, qpdf and an unprivileged user. The browser is not part of the image: build/Test-Linux.ps1
# installs it from scratch at every run.
FROM mcr.microsoft.com/dotnet/sdk:10.0

# System libraries of chrome-headless-shell (Ubuntu 24.04 names, with the t64 suffix) and at least one font: without fonts
# Chromium prints PDFs without text. fontconfig-config installs /etc/fonts, with the rules that replace Arial and Times New
# Roman with the Liberation fonts: without it Chromium prints all the text in Liberation Mono. qpdf checks the structure of
# the composed PDFs in the tests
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
        qpdf \
    && rm -rf /var/lib/apt/lists/*

# Unprivileged user: the sandbox of the browser is active, as in the default options
RUN useradd --create-home tester

USER tester
WORKDIR /home/tester
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
