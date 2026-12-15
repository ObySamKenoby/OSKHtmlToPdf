# Library

The NuGet package `OSKSoft.OSKHtmlToPdf` targets .NET Standard 2.0, so it can be used from .NET Framework and from .NET; it is tested
with .NET Framework 4.8 and .NET 10. This document describes its main types; every public member has XML documentation,
shown by the editor.

| Namespace               | Content                                                                          |
| ---                     | ---                                                                              |
| `OSKHtmlToPdf`          | `PdfConverter`, `ImageConverter`, `ConversionException`, `ConversionError`       |
| `OSKHtmlToPdf.Browser`  | `BrowserHost`, `BrowserOptions`, `BrowserInstaller`                              |
| `OSKHtmlToPdf.Options`  | Options of the document, of the objects and of the image; sources, lengths, formats, cookie files |
| `OSKHtmlToPdf.Events`   | Arguments of the events, phases and levels of the messages                       |
| `OSKHtmlToPdf.Outline`  | Outline of a converted document                                                  |

## Overview

A conversion needs three things: a running browser (`BrowserHost`), a converter that uses it (`PdfConverter` or
`ImageConverter`) and the options of the conversion (`PdfDocumentOptions` or `ImageOptions`).

```csharp
using OSKHtmlToPdf;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;

using (var host = BrowserHost.Launch(new BrowserOptions()))
{
    var converter = new PdfConverter(host);
    var document  = new PdfDocumentOptions();

    document.Margins = new Margins(Length.Parse("15mm"));
    document.Objects.Add(PdfObjectOptions.Cover(HtmlSource.FromFile("cover.html")));
    document.Objects.Add(PdfObjectOptions.TableOfContents());
    document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile("chapter1.html")));
    document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com")));

    foreach (var page in document.Objects)
    {
        page.Footer.Center = "[page]/[topage]";
    }

    converter.Message += (sender, e) => Console.Error.WriteLine($"{e.Level}: {e.Message}");
    converter.Convert(document, "book.pdf");
}
```

## Browser

### Finding or installing a browser

No browser is included in the package and none is downloaded automatically. `BrowserInstaller` downloads, on request, the build
of `chrome-headless-shell` with which the library is tested:

```csharp
string executable = BrowserInstaller.Install();
```

| Member                    | Meaning                                                                                       |
| ---                       | ---                                                                                           |
| `BUILDID`                 | The tested build                                                                              |
| `DefaultCacheDirectory`   | `OSKHtmlToPdf/Browsers` in the local application data of the user; the same cache as the `install-browser` command |
| `Install(cacheDirectory)`, `InstallAsync` | Downloads the build into the cache (default: `DefaultCacheDirectory`), unless it is already there, and returns the path of the executable |
| `GetInstalledPath(cacheDirectory)` | Path of the executable if the build is in the cache, otherwise null                 |

`BrowserHost.Launch` uses the first browser found in this order: `BrowserOptions.ExecutablePath`; the environment variable
`OSKHTMLTOPDF_BROWSER` (`BrowserOptions.EXECUTABLEPATHVARIABLE`); the build in `DefaultCacheDirectory`; Chrome, Edge or
Chromium installed in the standard folders of the system. A path given explicitly, or by the variable, must exist: there is no
fallback to the next candidates. A build installed in another cache folder is used through `ExecutablePath`.

On a computer without internet access the build can be copied by hand into the cache, as described in
[Without internet access](../README.md#without-internet-access) of the README; `GetInstalledPath` then returns its path.

### BrowserOptions

| Property                  | Default | Meaning                                                                                  |
| ---                       | ---     | ---                                                                                      |
| `ExecutablePath`          | null    | Executable of the browser; null to search for it                                         |
| `Sandbox`                 | true    | Sandbox of Chromium; disable it only where it does not work (as root on Linux)           |
| `AllowLocalNetworkAccess` | false   | Lets the documents with a public origin, and the HTML given as a string, load resources from this computer and from the local network, which Chromium blocks |
| `Arguments`               | empty   | Additional command line arguments of Chromium                                            |
| `LaunchTimeout`           | 30 s    | Maximum time to start the browser; `Timeout.InfiniteTimeSpan` for no limit               |

### BrowserHost

`BrowserHost.Launch` (or `LaunchAsync`) starts the browser; `Dispose` (or `DisposeAsync`) closes it with all its processes.
`ExecutablePath`, `Source` (how it was found) and `Version` describe the browser that was started.

Starting the browser takes a fraction of a second with `chrome-headless-shell` and longer with a full browser, so **a host
should be reused**: it can serve any number of conversions, one after the other or at the same time, from one or more
converters. Each conversion works in its own isolated browser context, with its own cookies, cache, storage and proxy, which is
closed at the end of the conversion. The screenshots of the image conversions of the same host are taken one at a time,
because the captured tab must be in the foreground; loading and the other work still run in parallel.

If the browser stops (for example, its process is terminated from outside), `IsConnected` becomes false and the conversions
with that host fail with `ConversionError.BrowserDisconnected`: dispose the host and launch a new one.

## PDF conversion

`PdfConverter` converts a `PdfDocumentOptions` to a PDF, written to a byte array, to a stream or to a file:

```csharp
byte[] pdf = converter.Convert(document);
converter.Convert(document, stream);
converter.Convert(document, "output.pdf");
```

A file is replaced only after a successful conversion; if writing fails, the incomplete file is deleted. A stream is not
closed.

### Document and objects

`PdfDocumentOptions` holds the options of the whole document: paper size or custom page size, orientation, margins, viewport
size, timeout, title, compression, copies and collation, grayscale, page offset, outline, `LoadConcurrency` and the network
options (`Network`). Its `Objects` are converted in order, and there must be at least one page or cover. They are created with:

| Method                                       | Object                                                                         |
| ---                                          | ---                                                                            |
| `PdfObjectOptions.Page(source)`              | A page                                                                         |
| `PdfObjectOptions.Cover(source)`             | A cover: converted like a page, without headers, footers and outline entries   |
| `PdfObjectOptions.TableOfContents(options)`  | A table of contents generated from the outline of the document, optionally with `TableOfContentsOptions` |

Each object has its own options: `Load` (JavaScript delay, `window.status`, scripts, handling of load errors), `Requests`
(HTTP headers, POST fields, credentials, access to local files, images), `Web` (JavaScript, backgrounds, media type, zoom, user
style sheet), links, inclusion in the outline, `Header`, `Footer` and `Replacements` (values of custom variables of headers and
footers). They are described in [HeadersAndFooters.md](HeadersAndFooters.md),
[OutlineAndTableOfContents.md](OutlineAndTableOfContents.md) and [Network.md](Network.md).

### Sources

`HtmlSource` is the origin of the HTML of an object, of a header or footer, or of an image:

| Method                                   | Origin                                                                                   |
| ---                                      | ---                                                                                      |
| `HtmlSource.FromFile(path, encoding)`    | A local file; a relative path is resolved against the current folder when the source is created. Without an encoding, the browser reads it from the document |
| `HtmlSource.FromUrl(url)`                | An absolute `http`, `https` or `file` URL                                                |
| `HtmlSource.FromHtml(html, baseLocation)` | HTML in memory. `baseLocation` (a local folder or an `http`/`https` URL) resolves its relative resources; without it, the HTML cannot read local files nor, unless `AllowLocalNetworkAccess` is set, resources of the local network |

### Concurrent loading

The pages and covers of a document, and then the documents of their headers and footers, are loaded at most
`LoadConcurrency` at a time (default 4), each in its own tab. Results, messages and progress are still reported in the order
of the objects. Set `LoadConcurrency` to 1 when a page depends on cookies or data set by the pages before it.

## Image conversion

`ImageConverter` converts one page, described by `ImageOptions`, to a PNG, JPEG or WebP image, with the same three outputs as
`PdfConverter`:

```csharp
var options = new ImageOptions(HtmlSource.FromUrl("https://example.com"));

options.Format = ImageFormat.Jpeg;
options.Width  = 1280;
options.Height = 720;

new ImageConverter(host).Convert(options, "example.jpg");
```

`ImageOptions` has the same `Load`, `Requests`, `Web` and `Network` options as a PDF object, plus `Format`, `Width` (default
1024 pixels), `SmartWidth` (widen the window to the content, default true), `Height` (default null: the whole page), `Crop`,
`Quality` (JPEG and WebP, default 94) and `Transparent` (PNG and WebP). Sizes are in pixels of the image; `Web.Zoom` is the
device scale factor, so with a zoom of 2 each CSS pixel becomes two pixels of the image. An image cannot be larger than
`ImageOptions.MAXIMUMSIZE` (16384) pixels per side. See [Images.md](Images.md).

## Validation and errors

The options are mutable classes, validated when a conversion starts (or explicitly with `PdfDocumentOptions.Validate` and
`ImageOptions.Validate`). The value types (`Length`, `ViewportSize`, `HtmlSource`, `PaperSize`, `ImageFormat`) are immutable and
validated when they are created.

| Exception                    | When                                                                                    |
| ---                          | ---                                                                                     |
| `ArgumentException`          | Invalid options, before the browser is used                                             |
| `ConversionException`        | The conversion failed; `Error` gives the cause                                          |
| `OperationCanceledException` | The `CancellationToken` of the caller was cancelled                                     |

| `ConversionError`        | Cause                                                                                      |
| ---                      | ---                                                                                        |
| `BrowserNotFound`        | No browser found, or the given path does not exist                                         |
| `BrowserLaunchFailed`    | The browser was found but did not start                                                    |
| `BrowserDownloadFailed`  | `BrowserInstaller` could not download the browser                                          |
| `LoadFailed`             | A page could not be loaded and its `ErrorHandling` is `Abort`, or the XSL style sheet of a table of contents is not valid |
| `Timeout`                | The conversion did not complete within its `Timeout`                                       |
| `NoPageToPrint`          | Every page and cover was skipped (`LoadErrorHandling.Skip`)                                |
| `PrintFailed`            | The browser did not print a page or a header, or the margins leave no space for the content |
| `CompositionFailed`      | The printed PDFs could not be composed into the document                                   |
| `CaptureFailed`          | The image could not be captured: crop area outside the page, image larger than the maximum size |
| `OutputFailed`           | The result could not be written to the stream or to the file                               |
| `BrowserDisconnected`    | The browser stopped during the conversion, or the host was already closed                  |

Warnings, such as a resource that cannot be loaded or a file blocked by the rules of local file access, never stop a
conversion: they are reported by the `Message` event.

## Events

| Event              | Converters      | Arguments                                                                       |
| ---                | ---             | ---                                                                             |
| `Message`          | both            | `Level` (`Error`, `Warning`, `Information`, `Debug`) and the localized `Message` |
| `PhaseChanged`     | both            | `Phase` started (`LoadingPages`, ..., `ComposingDocument`; `CapturingImage` for an image) |
| `ProgressChanged`  | both            | `Phase`, `CompletedObjects`, `TotalObjects`                                     |
| `CookiesCollected` | both            | `Cookies` of the browser context after loading, as `System.Net.Cookie`; read only if the event has handlers |
| `OutlineCreated`   | `PdfConverter`  | `Outline` of the document (`DocumentOutline`, with `ToXml()`); built only if the event has handlers |

- The events are raised on **thread pool threads**, also when the conversion is started from a user interface thread:
  handlers that update the user interface must switch to its thread.
- An exception thrown by a handler stops the conversion.
- The events of a converter are shared by all its conversions: use a converter per conversion when concurrent conversions
  need separate messages.
- The messages are in the language of `CultureInfo.CurrentUICulture` (English and Italian), with English as fallback.

`CookieFile.Read` and `CookieFile.Write` read and write cookie files in the Netscape format (`cookies.txt` of curl and wget):
with `NetworkOptions.Cookies` and `CookiesCollected` they keep the cookies from one conversion to the next.

## Timeout, cancellation and synchronous methods

- `PdfDocumentOptions.Timeout` and `ImageOptions.Timeout` (default 60 seconds) limit the whole conversion;
  `Timeout.InfiniteTimeSpan` removes the limit. When it expires the conversion fails with `ConversionError.Timeout`.
- Every conversion method accepts a `CancellationToken`; cancelling it stops the conversion with
  `OperationCanceledException`. The browser context of the conversion is always closed, also after an error or a
  cancellation.
- Every asynchronous method (`ConvertAsync`, `LaunchAsync`, `InstallAsync`, `DisposeAsync`) has a synchronous counterpart.
  The conversion runs on the thread pool, so the synchronous methods do not deadlock when they are called from a thread with
  a synchronization context, such as a WinForms or WPF user interface (which they block until the end).
