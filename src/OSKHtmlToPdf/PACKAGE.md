# OSKSoft.OSKHtmlToPdf

A .NET Standard 2.0 library that converts HTML pages to PDF documents and to PNG, JPEG or WebP images, using a headless
Chromium-based browser for rendering. On top of a single browser print it composes documents made of several pages, cover pages
and generated tables of contents, with text and HTML headers and footers, an outline built from the headings and working links
between the parts. Tested with .NET Framework 4.8 and .NET 10, on Windows and Linux.

## Browser

No browser is included in the package and none is downloaded automatically. Download the tested build of
`chrome-headless-shell` once with `BrowserInstaller.Install()`, or let the library use an installed Google Chrome, Microsoft
Edge or Chromium. Without internet access the build can be
[copied by hand](https://github.com/ObySamKenoby/OSKHtmlToPdf#without-internet-access). On Linux the browser needs some system
libraries and at least one font: see the [requirements](https://github.com/ObySamKenoby/OSKHtmlToPdf#linux).

## Example

```csharp
using OSKHtmlToPdf;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;

using (var host = BrowserHost.Launch(new BrowserOptions()))
{
    var document = new PdfDocumentOptions();
    document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com")));

    new PdfConverter(host).Convert(document, "example.pdf");

    var image = new ImageOptions(HtmlSource.FromHtml("<h1>Hello</h1>"));
    new ImageConverter(host).Convert(image, "hello.png");
}
```

A `BrowserHost` can be reused by many conversions, also at the same time, each in its own isolated browser context. Every
asynchronous method has a synchronous counterpart.

## Documentation and license

- [Library guide](https://github.com/ObySamKenoby/OSKHtmlToPdf/blob/master/docs/Library.md)
- [Repository](https://github.com/ObySamKenoby/OSKHtmlToPdf), with the command line program `oskhtmltopdf`

Licensed under the [BSD 3-Clause License](https://github.com/ObySamKenoby/OSKHtmlToPdf/blob/master/LICENSE). The notices of
the third-party components are in `THIRD-PARTY-NOTICES.txt` and `THIRD-PARTY-NOTICES-DOTNET.txt`, included in the package.
