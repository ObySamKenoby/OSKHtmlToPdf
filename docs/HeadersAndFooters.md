# Headers and footers

Every page, cover excluded, can have a header at the top and a footer at the bottom of each of its pages. A header or footer
is made either of **texts** (left, center and right) or of an **HTML document**, not both. It can show the page number, the
number of pages, the title, the current section and other variables, with the values of each page.

This document describes the rules shared by the command line and the library. The options are listed by
`oskhtmltopdf pdf --help`; the general syntax is described in [CommandLine.md](CommandLine.md).

| Command line                                        | Library (`PdfObjectOptions`)                         | Meaning                                    |
| ---                                                 | ---                                                  | ---                                        |
| `--header-left`, `--header-center`, `--header-right` | `Header.Left`, `Header.Center`, `Header.Right`      | Texts, with variables                      |
| `--header-font-name`, `--header-font-size`          | `Header.FontName` (Arial), `Header.FontSize` (12)    | Font of the texts; size in points          |
| `--header-line`, `--no-header-line`                 | `Header.Line` (false)                                | Line between the header and the content    |
| `--header-spacing`                                  | `Header.Spacing` (0 mm)                              | Distance between the header and the content |
| `--header-html`                                     | `Header.Html`                                        | HTML document: file or URL (`HtmlSource`)  |
| `--footer-*`                                        | `Footer.*`                                           | The same for the footer                    |
| `--replace <name> <value>`                          | `Replacements`                                       | Custom variables                           |
| `--default-header`                                  | —                                                    | `[webpage]` on the left, `[page]/[topage]` on the right, with the line |
| `--page-offset <number>`                            | `PdfDocumentOptions.PageOffset` (0)                  | Number added to the page numbers           |

The header and footer options are page options: written before the first object they apply to every object, written after an
object only to that object. Covers never have headers and footers, even when the options give them, but their pages are
counted in the page numbers. Tables of contents have them like pages.

```
oskhtmltopdf pdf --header-left "[title]" --header-right "[date]" --header-line --footer-center "Page [page] of [topage]" \
    cover cover.html toc chapter1.html chapter2.html book.pdf
```

```csharp
foreach (var item in document.Objects)
{
    item.Header.Left   = "[title]";
    item.Header.Right  = "[date]";
    item.Header.Line   = true;
    item.Footer.Center = "Page [page] of [topage]";
}
```

## Variables

The variables are written in square brackets in the texts (`[page]`), ignoring case, and as a class in the HTML documents
(`<span class="page"></span>`). The values are those of each page:

| Variable                   | Value                                                                                               |
| ---                        | ---                                                                                                 |
| `page`                     | Number of the page in the document, counting every page, cover and table of contents, plus the page offset |
| `frompage`, `topage`       | Number of the first and of the last page of the document                                            |
| `sitepage`, `sitepages`    | Number of the page in its object, from 1, and number of pages of the object                         |
| `title`                    | Title of the object: the `<title>` of the page, or the title of the table of contents               |
| `doctitle`                 | Title of the document: `--title` (`PdfDocumentOptions.Title`), otherwise the title of the first object |
| `webpage`                  | URL of the input, or full path of a file; empty for the standard input and for HTML in memory       |
| `date`, `time`             | Date and time of the conversion, in the short formats of the current culture (`CultureInfo.CurrentCulture`; for the command line, the settings of the system) |
| `isodate`                  | Date of the conversion as `yyyy-MM-dd`                                                              |
| `section`                  | Heading of the first level shown on the page (see below)                                            |
| `subsection`, `subsubsection` | Headings of the second and third level shown on the page                                         |

Date and time are read once, when the conversion starts, so they are the same on every page. The copies of a document
(`--copies`) have the same numbers.

**Sections**: the levels are those of the outline, which follow the nesting of the `h1`-`h6` headings and not their tags
(see [OutlineAndTableOfContents.md](OutlineAndTableOfContents.md)). On each page, `section` is the first heading of the first
level that starts on the page, otherwise the last one started on the previous pages of the same object; `subsection` is chosen
in the same way among the headings nested in the section shown, and `subsubsection` among those nested in the subsection
shown. The values are empty before the first heading, start again with every object, and are always empty on covers and on
objects excluded from the outline. On the pages of a table of contents, `section` is its title.

### Custom variables

`--replace <name> <value>` (`PdfObjectOptions.Replacements`) adds a variable with a fixed value, used exactly like the others:
`[name]` in the texts, `class="name"` in the HTML documents. The names ignore case, cannot be empty or contain spaces or square
brackets, and cannot be the name of a variable of the table above.

```
oskhtmltopdf pdf --replace company "Example Ltd" --footer-left "[company]" --footer-right "[page]" report.html report.pdf
```

## Text headers and footers

The three texts are laid out in three columns, as wide as the page between the left and right margins, with the font and the
size of the options. A long text wraps inside its column. The columns are aligned towards the content: at the bottom in a
header, at the top in a footer.

The height of a text header is measured once per object, before printing, with the values already known at that time (title,
date, custom variables; for the sections, the longest heading of each level) and with the names of the page numbers. A value
that needs more lines than measured is cut, keeping the lines next to the content, and a warning lists the pages.

The line is black and 0.75 points thick (one CSS pixel), between the header or footer and the content.

`--default-header` sets `[webpage]` on the left, `[page]/[topage]` on the right and the line of the header. Unlike
wkhtmltopdf it does not change the top margin, which grows by itself when needed (see [Margins](#margins)).

## HTML headers and footers

`--header-html` and `--footer-html` take a file or a URL (`Header.Html` and `Footer.Html` take any `HtmlSource`, also HTML in
memory). The elements whose class is the name of a variable receive its value as text on every page:

```html
<!DOCTYPE html>
<html>
<head>
  <meta charset="utf-8">
  <style>
    body { margin: 0; font: 9pt sans-serif; display: flex; justify-content: space-between; border-bottom: 1px solid #999; }
  </style>
</head>
<body>
  <span class="section">A long heading of the document</span>
  <span>Page <span class="page">999</span> of <span class="topage">999</span></span>
</body>
</html>
```

```
oskhtmltopdf pdf --header-html header.html --header-spacing 3mm chapter1.html chapter2.html book.pdf
```

How the document is used:

- **Layout**: the document is loaded once, in a window as wide as the page between the left and right margins.
- **Height**: the height of its `body`, as loaded, is the height of the header or footer on every page. It includes the margins
  of the children and the floating elements, but not the margins of the `body` itself, nor the absolutely positioned elements.
  The text inside the elements of the variables is a **sample**: write there a text as long as the longest expected value, as
  in the example above. A copy that is taller than the measured height, because of a longer value, is cut, with a warning that
  lists the pages.
- **Copies**: the content of the `body` is copied once for each page, and the elements of the variables and of the custom
  variables receive the values of that page. The scripts of the document run only once, when it is loaded: they cannot compute
  something for each page, and the `load` event is not repeated. Each `canvas` keeps its drawing. The `id` attributes are
  repeated in every copy. Elements with `position: fixed` are placed inside the header or footer of each page.
- **Units**: avoid `vh` and other units relative to the window: during the measurement they refer to the window, while
  printing to the header or footer itself.
- **Shared document**: objects that would load the same document in the same way (same position, same source and same
  inherited options) share a single loaded document, so its scripts run once for all of them. Each object keeps its own
  spacing and line.
- **Inherited options**: the document is loaded with the JavaScript, JavaScript delay, JavaScript messages, load and resource
  error handling, background, media type and zoom of its object, and with its request options (custom HTTP headers,
  credentials, access to local files, images) except the POST fields; a file is read with the `--encoding` of its object.
  The scripts of `--run-script`, `--window-status` and the user style sheet are not applied, because they belong to the content
  of the page. A local document reads the files of its own folder (see [Network.md](Network.md#local-files)).
- **Load errors**: they follow the `--load-error-handling` of the object: with `skip` the objects that use the document stay
  without that header or footer, with a warning.
- **Links**: the links of the document work on every page, with the link options of the object: external links, links to the
  other objects of the document and to their elements, and links to the elements of the object itself. Links to the elements
  of the header document itself (`#id`) have no destination in the PDF and are removed. The header document is not a
  destination: a link to its URL stays an external link.
- **Background**: without a background color, the header or footer is transparent and the page below stays visible.

## Margins

The margins of the options (`--margin-top`, `PdfDocumentOptions.Margins`) are the **minimum** distance of the content from the
edge of the page. For each object, the top margin grows to the height of its header plus its spacing, plus the line, when they
do not fit; in the same way the bottom margin grows with the footer. The left and right margins never change. Covers and
objects without headers and footers keep the margins of the options. A margin that grows is reported by a debug message; a
header and a footer that leave no space for the content stop the conversion with an error.

```
oskhtmltopdf pdf --margin-top 10mm --header-html header.html --header-spacing 5mm page.html page.pdf
```

Here the header is placed 5 mm above the content, and the content starts at 10 mm from the top only if the header is less
than 5 mm high.

## Page offset

`--page-offset <number>` (`PdfDocumentOptions.PageOffset`) is added to `[page]`, `[frompage]` and `[topage]`; it does not
change `[sitepage]`. Covers are counted, and negative values are accepted: with a cover of one page, `--page-offset -1` numbers
the cover 0 and the first page after it 1. The same numbers are used by the tables of contents and by the outline written by
`--dump-outline`.

```
oskhtmltopdf pdf --page-offset -1 --footer-center "[page]" cover cover.html chapter1.html book.pdf
```

## Limits

- A header or footer cannot have both texts and an HTML document: it is an error of the options.
- The height is measured once per document, so values longer than the measured text are cut (with a warning).
- The scripts of an HTML document do not run for each page; the values of the variables are inserted as text only in the
  elements with their class.
- Units relative to the window (`vh`) give different sizes in measurement and printing.
- Links to the elements of the header or footer document itself are removed.
- The headers and footers of Chromium (`headerTemplate`) are not used.
