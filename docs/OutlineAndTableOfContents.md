# Outline and table of contents

The `h1`-`h6` headings of the pages form the **outline** of a PDF document. The outline gives:

- the **bookmarks** of the PDF;
- the **tables of contents**, HTML pages generated from the outline by an XSL style sheet;
- the **section variables** of headers and footers (see [HeadersAndFooters.md](HeadersAndFooters.md#variables));
- the **XML** written by `--dump-outline`, and the `OutlineCreated` event of the library.

| Command line                                   | Library                                                        | Meaning                                  |
| ---                                            | ---                                                            | ---                                      |
| `--outline`, `--no-outline`                    | `PdfDocumentOptions.Outline` (true)                            | Bookmarks of the PDF                     |
| `--outline-depth <number>`                     | `PdfDocumentOptions.OutlineDepth` (4)                          | Levels of the bookmarks; 0 for none      |
| `--include-in-outline`, `--exclude-from-outline` | `PdfObjectOptions.IncludeInOutline` (true)                   | Headings of the object in the outline    |
| `--enable-toc-back-links`, `--disable-toc-back-links` | `PdfObjectOptions.TableOfContentsBackLinks` (false)     | Headings as links back to the table of contents |
| `--dump-outline <path>`                        | `PdfConverter.OutlineCreated`                                  | Outline as XML                           |
| `toc`                                          | `PdfObjectOptions.TableOfContents(options)`                    | Table of contents                        |
| `--toc-header-text <text>`                     | `TableOfContentsOptions.Title`                                 | Title of the table of contents           |
| `--disable-toc-links`                          | `TableOfContentsOptions.Links` (true)                          | Entries as links to their headings       |
| `--disable-dotted-lines`                       | `TableOfContentsOptions.DottedLines` (true)                    | Dotted lines between text and page number |
| `--toc-text-size-shrink <factor>`              | `TableOfContentsOptions.TextSizeShrink` (0.8)                  | Text size factor at each level below the first |
| `--toc-level-indentation <length>`             | `TableOfContentsOptions.LevelIndentation` (4 mm)               | Indentation of each level below the first |
| `--xsl-style-sheet <path>`                     | `TableOfContentsOptions.StyleSheet`                            | Custom XSL style sheet                   |
| `--dump-default-toc-xsl`                       | `TableOfContentsOptions.DefaultStyleSheet`                     | The default style sheet                  |

## Headings

- The headings are the `h1`-`h6` elements of the main document of each page, in the order of the document. Headings inside
  frames and in the shadow DOM are not included.
- The text of a heading is its rendered text: hidden descendants are left out, `text-transform` is applied, images are ignored,
  and every sequence of spaces and line breaks becomes one space.
- Headings without text, and headings that are not printed (`display: none`, `visibility: hidden`, inside a closed `<details>`,
  `opacity: 0`) are left out.
- **Nesting**: each heading is nested under the last previous heading with a lower tag number. So `h1` followed by `h3` nests the
  `h3` under the `h1`, and a page that starts with `h3` followed by `h1` puts both at the first level. The levels of the outline
  follow this nesting, not the tags.
- The nesting starts again with every object. Covers and objects excluded from the outline add no headings, but their pages
  are counted.
- The outline is built also with `--no-outline`, which removes only the bookmarks: the tables of contents and the section
  variables still use it.

## Bookmarks

The bookmarks are the headings of all the objects, nested as described above, down to `--outline-depth` levels; they are
closed when the PDF is opened. The depth applies only to the bookmarks, not to the tables of contents, the XML and the
sections. Each bookmark opens its heading in the first copy of the document (`--copies`).

## Tables of contents

The keyword `toc` adds a table of contents in its position:

```
oskhtmltopdf pdf cover cover.html toc --toc-header-text "Contents" chapter1.html chapter2.html book.pdf
```

```csharp
var contents = new TableOfContentsOptions();
contents.Title = "Contents";

document.Objects.Add(PdfObjectOptions.Cover(HtmlSource.FromFile("cover.html")));
document.Objects.Add(PdfObjectOptions.TableOfContents(contents));
document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile("chapter1.html")));
document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile("chapter2.html")));
```

- A table of contents lists the headings of every object of the document, before or after it, with their page numbers. Its
  own title is an entry too, unless the table of contents is excluded from the outline, so it also appears in the bookmarks
  and in the other tables of contents.
- The default title is "Table of Contents", in the language of the user interface (`CultureInfo.CurrentUICulture`; on the
  command line, `--language`).
- It accepts the page options: loading, JavaScript, zoom, background, headers and footers. It counts in the page numbers like
  a page, and the table of contents options (`--toc-*`, `--xsl-style-sheet`, ...) are written after `toc`.
- Each entry is a link to its heading, in the same copy of the document. With `--enable-toc-back-links` on a page, its
  headings are links back to their entries in the **first** table of contents of the document; the link covers the lines of
  the first text of the heading, from its left edge to the right margin. Without a table of contents there are no back links.
- The page numbers depend on the length of the tables of contents, which depends on the page numbers: the tables of contents
  are generated again until their number of pages does not change, usually once or twice, at most five times. After five
  attempts the last result is kept, with a warning: its page numbers may be wrong.

## XML of the outline

`--dump-outline <path>` writes the outline after a successful conversion; the library gives it with the `OutlineCreated`
event (`e.Outline.ToXml()`). It is also the input of the style sheet of the tables of contents:

```
oskhtmltopdf pdf --dump-outline outline.xml cover cover.html chapter1.html book.pdf
```

```xml
<?xml version="1.0" encoding="utf-8"?>
<outline xmlns="http://wkhtmltopdf.org/outline">
  <item title="Cover" page="1" link="https://outline.oskhtmltopdf.invalid/0" backLink="oskhtmltopdf-outline-0" />
  <item title="Chapter one" page="2" link="https://outline.oskhtmltopdf.invalid/1" backLink="oskhtmltopdf-outline-1">
    <item title="Chapter one" page="2" link="https://outline.oskhtmltopdf.invalid/2" backLink="oskhtmltopdf-outline-2">
      <item title="Introduction" page="2" link="https://outline.oskhtmltopdf.invalid/3" backLink="oskhtmltopdf-outline-3">
        <item title="Purpose" page="3" link="https://outline.oskhtmltopdf.invalid/4" backLink="oskhtmltopdf-outline-4" />
      </item>
      <item title="Title one" page="4" link="https://outline.oskhtmltopdf.invalid/5" backLink="oskhtmltopdf-outline-5" />
    </item>
  </item>
</outline>
```

Here the cover (title "Cover", from its `<title>`) has no headings; the page "Chapter one" has an `h1` with the same text,
two `h2` and an `h3` nested under the first `h2`.

- Encoding UTF-8, namespace `http://wkhtmltopdf.org/outline`, nested `item` elements with four attributes.
- The `item` elements of the **first level are the objects** of the document (covers and tables of contents included), with
  the title of the object and its first page; their children are the headings. The objects are not bookmarks and are not listed
  by the default style sheet.
- `title`: text of the heading, without the characters not allowed by XML.
- `page`: page number with the same numbering as `[page]`, page offset included.
- `link`: an absolute placeholder URL; used as the `href` of a link in a table of contents, it becomes a link to the heading.
- `backLink`: an HTML identifier; used as the `id` of the entry in a table of contents, it is the destination of the back link
  of the heading.
- All the levels are written, whatever `--outline-depth` and `--no-outline`.

## Custom style sheets

`--dump-default-toc-xsl` writes the default style sheet, a starting point for a custom one:

```
oskhtmltopdf pdf --dump-default-toc-xsl > toc.xsl
oskhtmltopdf pdf toc --xsl-style-sheet toc.xsl chapter1.html chapter2.html book.pdf
```

The style sheet receives the XML of the outline and produces an HTML page. The rules:

- **XSLT 1.0**, with `XslCompiledTransform` of .NET. A style sheet that declares version 2.0 works if it uses only 1.0
  constructs.
- The function `document()`, scripts (`msxsl:script`) and DTDs are not allowed. `xsl:import` and `xsl:include` are resolved
  from the folder of the style sheet, and so are the relative resources (images, style sheets) of the HTML it produces, which
  can read the local files of that folder.
- The parameters, declared with `xsl:param` at the top level, receive the options of the table of contents; the style sheet
  can use them or ignore them:

  | Parameter          | Type    | Value                                                   |
  | ---                | ---     | ---                                                     |
  | `title`            | string  | Title of the table of contents                          |
  | `links`            | boolean | Entries as links                                        |
  | `dottedLines`      | boolean | Dotted lines between text and page number               |
  | `textSizeShrink`   | number  | Text size factor at each level below the first          |
  | `levelIndentation` | number  | Indentation of each level below the first, in points    |

- Links to the headings use `link` as `href`, and the entries use `backLink` as `id`, so that the back links find them.
- The headings of the generated page are not part of the outline: the table of contents is represented by its title only.
- A missing or invalid style sheet stops the conversion before the browser loads anything; an error of the transformation
  (for example a call to `document()`) stops it when the table of contents is generated. The message gives the position of
  the error when known.

## Limits

- Only `h1`-`h6` headings of the main document; headings in frames or in the shadow DOM are not included.
- XSLT 1.0 only; no `document()` and no scripts in the style sheets.
- A back link covers only the lines of the first text of its heading: in `<h2>Title <em>one</em></h2>` it covers "Title".
- The bookmarks open the first copy of the document.
