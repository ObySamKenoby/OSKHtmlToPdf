# OSKSoft.OSKHtmlToPdf.Cli

The `oskhtmltopdf` command as a .NET tool: converts HTML pages to PDF documents and to PNG, JPEG or WebP images with a headless
Chromium-based browser. PDF documents can be made of several pages, cover pages and generated tables of contents, with headers
and footers and an outline built from the headings. Requires .NET 10.

```
dotnet tool install --global OSKSoft.OSKHtmlToPdf.Cli
oskhtmltopdf install-browser
oskhtmltopdf pdf https://example.com example.pdf
oskhtmltopdf pdf --footer-center "[page]/[topage]" cover cover.html toc chapter1.html chapter2.html book.pdf
oskhtmltopdf image --width 1280 https://example.com example.png
```

`install-browser` downloads the tested build of `chrome-headless-shell` once; without it an installed Google Chrome, Microsoft
Edge or Chromium is used. Without internet access the build can be
[copied by hand](https://github.com/ObySamKenoby/OSKHtmlToPdf#without-internet-access). On Linux the browser needs some system
libraries and at least one font: see the [requirements](https://github.com/ObySamKenoby/OSKHtmlToPdf#linux).

`oskhtmltopdf --help` and `oskhtmltopdf <command> --help` describe the commands and their options.

## Documentation and license

- [Command line guide](https://github.com/ObySamKenoby/OSKHtmlToPdf/blob/master/docs/CommandLine.md)
- [Repository](https://github.com/ObySamKenoby/OSKHtmlToPdf), with the .NET library and the executables for Windows and Linux

Licensed under the [BSD 3-Clause License](https://github.com/ObySamKenoby/OSKHtmlToPdf/blob/master/LICENSE). The notices of
the third-party components are in `THIRD-PARTY-NOTICES.txt` and `THIRD-PARTY-NOTICES-DOTNET.txt`, included in the package, and
are shown by `oskhtmltopdf --license`.
