# Differences from wkhtmltopdf and limits

OSKHtmlToPdf keeps the command line of wkhtmltopdf where it makes sense, but it is an independent rewrite based on a current
Chromium browser instead of QtWebKit. This document lists what changes for those who come from wkhtmltopdf and the general
limits of the conversion. The limits of single features are also described in the documents of each topic.

## At a glance

| Aspect             | wkhtmltopdf 0.12.6                                                | OSKHtmlToPdf                                                                   |
| ---                | ---                                                               | ---                                                                            |
| Rendering engine   | QtWebKit (WebKit of about 2012), built into the executable        | Current Chromium (`chrome-headless-shell`, Chrome or Edge), a separate program |
| HTML, CSS, scripts | CSS 2.1 and part of CSS3, no grid; JavaScript ES5                 | What the browser supports: flexbox, grid, CSS variables, web fonts; current JavaScript |
| Programming        | C API (`libwkhtmltox`), settings by name                          | Typed .NET API (`netstandard2.0`), asynchronous with synchronous counterparts, events, cancellation |
| Platforms          | Windows, Linux, macOS                                             | Windows, Linux x64 and Linux arm64 verified; macOS built, not yet verified     |
| Distribution       | Executables and system packages                                   | NuGet package, .NET tool, zip for .NET Framework 4.8, single-file executables; browser installed apart |
| Default security   | Local files blocked (since 0.12.6), certificate errors ignored    | Local files limited to the folder of the document, certificates verified, local network blocked to public pages |
| Messages           | English                                                           | English and Italian                                                            |
| License, status    | LGPL-3.0; archived in 2023                                        | BSD-3-Clause; maintained                                                       |

Rendering with a browser is a deliberate choice: wkhtmltopdf is built on libraries that are no longer maintained, a modified
QtWebKit on Qt 4.8. The conversion is slower and uses more memory, but the difference comes fundamentally from what the two
engines can do: wkhtmltopdf handles only much simpler layouts and does not support many modern layout features, while a
current browser renders the page as any user would see it. Starting the browser and composing the PDF after printing also add
to each run: see [Conversion times](#conversion-times).

## Command line

| wkhtmltopdf                              | OSKHtmlToPdf                                                                              |
| ---                                      | ---                                                                                       |
| `wkhtmltopdf [options] <objects> <output>` | `oskhtmltopdf pdf [options] <objects> <output>`                                         |
| `wkhtmltoimage [options] <input> <output>` | `oskhtmltopdf image [options] <input> <output>`                                         |
| Browser included                         | A Chromium-based browser is needed: `oskhtmltopdf install-browser`, or Chrome, Edge, Chromium installed |
| `--help`, `--extended-help`, `--manpage`, `--htmldoc`, `--readme` | `--help` and `<command> --help`; this documentation               |
| Exit code 2 for a 404, 3 for a 401       | 1 for every conversion error, 2 for an invalid command line, 3 for a missing browser (see [CommandLine.md](CommandLine.md#exit-codes)) |
| `--read-args-from-stdin`: the first error stops | The other lines are still converted, with a single browser; also for `image`        |
| `--quiet`, `--log-level`                 | Same names; messages in English or Italian (`--language`)                                 |

**Options not available**, because Chromium has no equivalent or does not need them:

| Options                                                         | Reason                                                       |
| ---                                                             | ---                                                          |
| `--dpi`, `-l` (`--lowquality`), `--image-dpi`, `--image-quality` | The PDF of Chromium is vector, and its images are not resampled |
| `--minimum-font-size`                                           | Not available in the browser protocol                       |
| `--enable-smart-shrinking`, `--disable-smart-shrinking`         | Internal behavior of Chromium, not configurable             |
| `--stop-slow-scripts`, `--no-stop-slow-scripts`                 | Replaced by `--timeout`, the maximum duration of the conversion |
| `--keep-relative-links`, `--resolve-relative-links`             | Chromium writes absolute URLs                               |
| `--cache-dir`                                                   | Each conversion has its own cache in memory                  |
| `--proxy-hostname-lookup`                                       | Chromium already resolves the host names through a SOCKS5 proxy |
| `--enable-forms`, `--checkbox-svg`, `--radiobutton-svg` and the like | No PDF form fields; check boxes are styled with CSS      |
| `--ssl-crt-path`, `--ssl-key-path`, `--ssl-key-password`        | Client certificates are not supported                       |
| `--use-xserver`, `--enable-plugins`, `--disable-plugins`        | Not applicable                                               |
| `--format bmp`, `--format svg` of `wkhtmltoimage`               | Only PNG, JPEG and WebP images                               |

**New options**: `--timeout`, `--browser`, `--no-sandbox`, `--ignore-certificate-errors`, `--allow-local-network-access`,
`--load-concurrency`, `--language`, `--license`, `--log-path`; the WebP format for images.

## Behaviors that change

**Page and printing**

- The page size and the orientation of the options always win over `@page { size }` of the page, as in wkhtmltopdf. The
  margins of the options win over `@page { margin }`.
- `--zoom` accepts values from 0.1 to 2.
- The media type is `screen` by default, as in wkhtmltopdf; `--print-media-type` selects `print`.
- `--user-style-sheet` is added as the last author style sheet, not as a user style sheet: its rules win over the rules of
  the page with the same specificity.
- `--encoding` applies only to local files and to the standard input, and wins over `<meta charset>`; it is refused for a URL.
- Invalid certificates are errors unless `--ignore-certificate-errors` is given; wkhtmltopdf always ignored them.
- A local page reads only the files of its folder by default (see [Network.md](Network.md#local-files)).
- The resource errors of `--load-media-error-handling` cover every type of resource (style sheets, scripts, fonts, frames,
  images, media), not only media files recognized by extension.

**Links**

- A link to an element of another object of the document that does not exist, or is hidden, goes to the start of that object,
  as in a browser; in wkhtmltopdf the link was lost.

**Headers and footers** (see [HeadersAndFooters.md](HeadersAndFooters.md))

- An HTML header is loaded once per object, not once per page, and the values of the variables are written in the elements
  with their class: the scripts that read the query string of the page no longer work.
- The margins are a minimum and grow to make room for the headers and footers; `--default-header` does not set a top margin of
  2 cm.
- Text and HTML in the same header are an error; in wkhtmltopdf they were printed one over the other.
- Long texts wrap inside their column instead of overlapping.
- `--replace` with the name of a variable is an error.
- `[section]`, `[subsection]` and `[subsubsection]` start again with every object; a subsection belongs to the section shown;
  a second heading of the same level on a page is shown on the following pages.
- `--page-offset` counts the covers and accepts negative values, as wkhtmltopdf actually does (not as its help says).

**Outline and table of contents** (see [OutlineAndTableOfContents.md](OutlineAndTableOfContents.md))

- Only `h1`-`h6` headings, in the order of the document; wkhtmltopdf also accepted `h7`-`h9` and followed the visual order.
- The XML of `--dump-outline` keeps the structure and the namespace, but `link` and `backLink` change meaning, and the page
  numbers count covers and excluded objects with all their pages.
- The style sheets are XSLT 1.0, without `document()` and scripts; the options of the table of contents reach a custom style
  sheet as parameters.
- `--toc-level-indentation` is a length (millimeters without a unit), not a CSS value.
- `--exclude-from-outline` on a table of contents removes its own entry.
- The PDF is not tagged (no accessibility structure).

**Images** (see [Images.md](Images.md))

- The whole page is captured beyond a window 768 pixels high, without stretching the window: `100vh` and fixed elements behave
  as on a screen.
- The smart width is enabled by default; `--zoom` is a device scale factor.
- `--transparent` removes only the default background, and the standard output receives PNG instead of JPEG.

## General limits

- **Layout**: Chromium lays out the pages differently from QtWebKit: line breaks, page breaks and the number of pages can
  change. Modern CSS (flexbox, grid, `break-*` properties) works as in a current browser.
- **Rounded sizes**: Chromium rounds the page size (A4 is 595.92 × 841.92 points instead of 595.28 × 841.89) and truncates the
  margins to whole points (a difference of up to about 1.4 points).
- **Grayscale** (`--grayscale`): the pages are shown and printed in gray, but the colors stay in the file (an extracted image
  is still in color). The brightness is the luminosity of the PDF specification (0.30 R + 0.59 G + 0.11 B). The effect uses
  PDF transparency: printing to a PostScript printer, a viewer can flatten it and turn the area into an image.
- **Content Security Policy**: OSKHtmlToPdf adds a style element to apply the page size, orientation and margins of the options.
  When the Content Security Policy of the page blocks added style elements, the rule is added to the style sheets of the page:
  an important `@page` rule with a more specific selector in the first style sheet of the page (for example
  `@page :first { size: landscape !important }`) still decides the orientation of its pages, and an important rule in a style
  sheet of another origin, which cannot be changed, decides the orientation of every page. A debug message reports the case.
- **Fonts**: the text is drawn with the fonts installed on the computer; on Linux see the [README](../README.md#linux).
- **Accessibility**: the PDF has no tags (structure tree).
- **Forms**: HTML form fields are printed as they look, not as PDF form fields.
- **Platforms**: Windows, Linux x64 and Linux arm64 are verified; macOS is built but not yet verified.

## Conversion times

The same documents converted with the same options (A4, margins, local file access) by wkhtmltopdf and by `oskhtmltopdf`, on
the same computer (Intel Xeon E5-2680 v4, 28 logical processors), on 2026-12-04 with OSKHtmlToPdf 0.9.0 and
`chrome-headless-shell` 158.0.8127.107. Median of 5 runs after a warm-up run; time of the whole process; two peaks of memory of
the program and of its browser processes, as "total / net":

- **total**: sum of their working sets (resident sets on Linux), which counts the memory shared by the processes more than
  once;
- **net**: the shared memory counted once. On Linux it is the sum of the proportional set sizes (PSS: each shared page divided
  among the processes that use it), the closest value to the memory actually used. On Windows it is the sum of the private
  working sets, which leave out every shareable page, the code of the programs and of their libraries included: it is less
  than the memory actually used and cannot be compared with the values of Linux.

| Case | Document                                            | Pages (wk / OSK) | wkhtmltopdf 0.12.6 | `oskhtmltopdf` .NET Framework 4.8 | `oskhtmltopdf` .NET 10 |
| ---  | ---                                                 | ---:             | ---:               | ---:                              | ---:                   |
| C1   | One page with text, an image and a table           | 1 / 2            | 0.6 s, 27 / 4 MB   | 4.3 s, 304 / 80 MB                | 2.7 s, 313 / 75 MB     |
| C2   | 200 pages with a text footer `[page] / [topage]`    | 200 / 200        | 1.3 s, 43 / 21 MB  | 5.9 s, 425 / 141 MB               | 4.2 s, 432 / 134 MB    |
| C3   | 200 pages with an HTML header                       | 200 / 200        | 2.2 s, 78 / 54 MB  | 6.3 s, 424 / 140 MB               | 4.4 s, 433 / 134 MB    |
| C4   | Cover, table of contents and 20 objects with outline | 23 / 43         | 1.5 s, 36 / 12 MB  | 11.1 s, 1792 / 404 MB             | 9.4 s, 1804 / 403 MB   |
| C5   | 20 documents like C1 with `--read-args-from-stdin`  | 20 / 40          | 8.3 s, 30 / 6 MB   | 15.8 s, 324 / 91 MB               | 14.4 s, 359 / 108 MB   |

Windows 11. On Linux (Ubuntu 24.04 in a container, wkhtmltopdf 0.12.6.1 from the official package, single-file executable
of `oskhtmltopdf` for linux-x64):

| Case | wkhtmltopdf 0.12.6.1 | `oskhtmltopdf` linux-x64 |
| ---  | ---:                 | ---:                     |
| C1   | 0.3 s, 36 / 31 MB    | 2.8 s, 628 / 318 MB      |
| C2   | 0.9 s, 50 / 47 MB    | 4.4 s, 776 / 382 MB      |
| C3   | 2.6 s, 81 / 79 MB    | 4.6 s, 775 / 381 MB      |
| C4   | 1.1 s, 43 / 41 MB    | 6.2 s, 2699 / 629 MB     |
| C5   | 5.0 s, 37 / 34 MB    | 9.8 s, 664 / 351 MB      |

On Linux arm64 the measures show a **worst case**: a Raspberry Pi 4 Model B (Cortex-A72, 4 cores, 1 GB of RAM) with Debian 13,
the smallest computer on which OSKHtmlToPdf is verified. Same versions, wkhtmltopdf 0.12.6.1 from the official package,
single-file executable of `oskhtmltopdf` for linux-arm64:

| Case | wkhtmltopdf 0.12.6.1 | `oskhtmltopdf` linux-arm64 |
| ---  | ---:                 | ---:                       |
| C1   | 0.4 s, 35 / 32 MB    | 4.9 s, 648 / 331 MB        |
| C2   | 1.9 s, 52 / 49 MB    | 9.1 s, 786 / 385 MB        |
| C3   | 3.2 s, 84 / 82 MB    | 9.4 s, 789 / 385 MB        |
| C4   | 1.4 s, 48 / 45 MB    | 16.3 s, 2404 / 544 MB      |
| C5   | 5.4 s, 41 / 40 MB    | 14.7 s, 649 / 347 MB       |

Every conversion succeeded. The total memory of C4 is larger than the RAM of the computer because the memory shared by the
browser processes is counted more than once; the net memory, about 550 MB, leaves little room on a computer with 1 GB, and the
times of C4 vary more than the others (from 13 to 18 seconds). On this computer `oskhtmltopdf` takes from 1.5 to 2.6 times the
time it takes on Linux x64, mostly for the start (about 4.9 seconds).

How to read the numbers:

- **Start**: about 2 seconds of every `oskhtmltopdf` run are the start of the browser and of .NET (more with .NET Framework
  4.8). A program that converts many documents keeps the browser open, with the batch mode or with one `BrowserHost` shared by
  the conversions of the library: in the batch of C5 each further document takes about half a second.
- **Large documents** take a few seconds more; with an HTML header the difference is smaller, because wkhtmltopdf loads the
  header once per page and OSKHtmlToPdf once per object.
- **Many objects** (C4) are loaded four at a time, by default: the memory of the browser grows with the open pages, and every
  object adds the time of its loading, printing and composition.
- **Pages**: with these documents wkhtmltopdf draws the content smaller (its smart shrinking, enabled by default, changes the
  ratio between pixels and points), so the same content takes more pages in OSKHtmlToPdf, and larger PDFs.
- A sixth case, a page with flexbox, grid and a CSS variable, is converted only to compare the results: wkhtmltopdf stacks the
  boxes one under the other and ignores the variable.

To repeat the measures, run `build/Benchmark/Measure-Conversions.ps1` (PowerShell 7.4) with the path of a wkhtmltopdf
executable, which the script does not download; by default it measures the artifacts of `build/Publish.ps1`:

```
./build/Benchmark/Measure-Conversions.ps1 -WkHtmlToPdf 'C:\Tools\wkhtmltopdf\bin\wkhtmltopdf.exe'
```

The script generates the test documents, runs each case and writes `results.csv` and `results.md` (medians, variation, system
and versions) in a new folder under `artifacts/benchmark`. Its help describes the options and the run on Linux in a container.
To measure on a Linux computer without the sources (x64 or arm64, e.g. a Raspberry Pi), `build/Benchmark/New-BenchmarkKit.ps1`
creates a kit with the script, the archive of `oskhtmltopdf` and two shell scripts that install what is needed and run the
measures; its `README.md` describes the steps.
