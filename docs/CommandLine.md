# Command line

`oskhtmltopdf` converts HTML pages to PDF documents and images. This document describes the commands, how the options are
read, the standard streams, the batch mode and the exit codes. The complete list of the options, with their default values,
is shown by the program itself, so it always matches the installed version:

```
oskhtmltopdf --help                    general options, exit codes, search of the browser
oskhtmltopdf pdf --help                options of the pdf command
oskhtmltopdf image --help              options of the image command
oskhtmltopdf install-browser --help    download of the browser
```

Installation and system requirements are described in the [README](../README.md).

## Commands

```
oskhtmltopdf [general options] <command> [options] [arguments]
oskhtmltopdf --help | --version | --license
```

| Command           | Purpose                                                                                       |
| ---               | ---                                                                                           |
| `pdf`             | Converts one or more HTML pages, in order, to a PDF document                                  |
| `image`           | Converts one HTML page to a PNG, JPEG or WebP image                                           |
| `install-browser` | Downloads the tested build of `chrome-headless-shell` into the cache of the user and writes the path of its executable |

The **general options** are accepted by every command, before or after it:

| Option                    | Meaning                                                                                    |
| ---                       | ---                                                                                        |
| `-h`, `--help`            | Help; written after a command, the help of that command                                    |
| `-V`, `--version`         | Version of the program and of the tested browser build                                     |
| `--license`               | License of the program and notices of the third-party components                           |
| `--log-level <level>`     | Messages to show: `none`, `error`, `warn`, `info` (default) or `debug`                      |
| `-q`, `--quiet`           | No messages, as `--log-level none`                                                         |
| `--log-path <folder>`     | Also write the messages to a daily log file in the folder                                  |
| `--language <language>`   | Language of the messages and of the help: `en` or `it`; by default the language of the system, otherwise English |

`--help`, `--version` and `--license` replace the command: `oskhtmltopdf pdf --help` shows the help of `pdf` and converts
nothing.

## The pdf command

```
oskhtmltopdf pdf [options] [page options] <object>... <output>
oskhtmltopdf pdf --dump-default-toc-xsl

<object>:  [page] <input> [page options]
           cover <input> [page options]
           toc [page options] [toc options]
```

A document is made of **objects**, converted in the order in which they are written:

| Object               | Meaning                                                                                         |
| ---                  | ---                                                                                             |
| `<input>` or `page <input>` | A page converted from the input                                                          |
| `cover <input>`      | A cover: converted like a page, but without headers, footers and outline entries. Its pages are counted in the page numbers |
| `toc`                | A table of contents generated from the outline of the document; it has headers and footers and counts in the page numbers like a page |

`toc` is always a table of contents: a file named `toc` is written `./toc` or `page toc`.

```
oskhtmltopdf pdf report.html report.pdf
oskhtmltopdf pdf cover cover.html toc chapter1.html chapter2.html book.pdf
```

### Scopes of the options

Each option of `pdf` belongs to a scope, shown by the help:

- **general** and **document** options apply to the whole conversion, in any position: page size, orientation, margins,
  title, copies, outline, timeout, browser, proxy, cookies and so on;
- **page** options apply to one object: loading, JavaScript, links, headers and footers, HTTP requests, encoding. A page option
  written after an object applies to that object only; written before the first object, it is the default value of every
  object, tables of contents included:

  ```
  oskhtmltopdf pdf --footer-center "[page]" cover cover.html chapter.html --no-background appendix.html book.pdf
  ```

  Here every object has the footer (the cover ignores it, because covers never have headers and footers), and only
  `appendix.html` is printed without backgrounds;
- **table of contents** options (`--toc-header-text`, `--xsl-style-sheet`, ...) are accepted only after `toc` and apply to that
  table of contents.

The values of an option are its arguments as written, even when they start with `-` or are keywords: `--replace cover -1`
replaces the variable `[cover]` with `-1`.

Numbers use the dot as decimal separator. Lengths are numbers with an optional unit: `mm` (default), `cm`, `in`, `pt` or `px`
(`--margin-top 0.5in`).

### Outline and tables of contents

`--dump-outline <path>` writes the outline of the document as XML after a successful conversion; it is the input of the XSL
style sheet of the tables of contents. `--dump-default-toc-xsl` writes the default style sheet to the standard output and
exits, without converting: it is a starting point for a custom style sheet (`--xsl-style-sheet`).

```
oskhtmltopdf pdf --dump-default-toc-xsl > toc.xsl
oskhtmltopdf pdf --dump-outline outline.xml chapter1.html chapter2.html book.pdf
```

The help of `pdf` describes the rules of the headings, the format of the XML, the parameters of the style sheet, the
variables of headers and footers and the network options. They are described in detail in
[OutlineAndTableOfContents.md](OutlineAndTableOfContents.md), [HeadersAndFooters.md](HeadersAndFooters.md) and
[Network.md](Network.md).

## The image command

```
oskhtmltopdf image [options] <input> <output>
```

One input and one output; the options are written before or after them, and there are no keywords. The command accepts its own
options (size, smart width, crop area, format, quality, transparency) and the options of `pdf` that make sense for an image:
timeout, browser, network and cookies, loading, JavaScript, zoom, media type, user style sheet, HTTP requests, encoding. The
other options of `pdf` are refused with a dedicated message.

The format is given by `--format` (`png`, `jpg`, `jpeg` or `webp`), otherwise by the extension of the output, ignoring case;
an output with another extension, or none, needs `--format`. The standard output is written as PNG unless `--format` says
otherwise.

```
oskhtmltopdf image https://example.com example.png
oskhtmltopdf image --width 1280 --height 720 --format jpg --quality 80 page.html preview.jpg
```

Width, whole page, crop area, zoom and transparency are described in [Images.md](Images.md).

## The install-browser command

```
oskhtmltopdf install-browser
```

Downloads the build of `chrome-headless-shell` with which the program is tested into the cache of the user, unless it is
already there, and writes the path of its executable to the standard output. The `pdf` and `image` commands find it without
other options. The printed path can be given to `--browser` or to the environment variable `OSKHTMLTOPDF_BROWSER`, for example
for another user or in a script:

```
export OSKHTMLTOPDF_BROWSER="$(oskhtmltopdf install-browser)"
```

The search order of the browser is described in the [README](../README.md#browser) and by `oskhtmltopdf --help`. On a computer
without internet access the build can be copied by hand into the cache: see
[Without internet access](../README.md#without-internet-access); `install-browser` then finds it and only writes its path.

## Inputs and outputs

| Argument   | Accepted values                                                                                                      |
| ---        | ---                                                                                                                  |
| `<input>`  | Path of an HTML file; URL starting with `http://`, `https://` or `file://`; `-` for the standard input (once per command) |
| `<output>` | Path of the file, replaced if it exists; `-` for the standard output                                                 |

- A text without one of those schemes is always a path: `example.com` is a file, not a web site.
- **Standard input**: the HTML is read as UTF-8 (a byte order mark selects its own encoding), or with `--encoding`. Its
  relative resources are resolved against the current folder.
- **Local files**: the encoding comes from the document (`<meta charset>`), or from `--encoding`. `--encoding` is not
  accepted for a URL, whose encoding is given by the server.
- **Standard output**: the PDF or the image is written as binary data, so it can be redirected or piped
  (`oskhtmltopdf pdf page.html - > page.pdf`). The output file is written only when the conversion succeeds; a file left
  incomplete by an error is deleted.
- **Messages** (browser used, phases, warnings, errors) go to the standard error, never to the standard output; errors and
  warnings start with `Error:` and `Warning:`. The path written by `install-browser` is the only text on the standard output.
  `--log-path` also writes them to a daily file whose name starts with `OSKHtmlToPdf`.

On Windows, in PowerShell 5.1 the redirection `>` converts binary output to text and damages it: use a file as output, or
`cmd /c` for the redirection. PowerShell 7.4 and later keeps the bytes.

## Batch mode

With `--read-args-from-stdin`, the `pdf` and `image` commands read one conversion from each line of the standard input and
convert all the lines with a single browser, started once:

```
oskhtmltopdf pdf --read-args-from-stdin --page-size A4 --footer-center "[page]" < commands.txt
```

with `commands.txt`:

```
# One conversion per line
cover cover.html chapter1.html chapter1.pdf
"C:\My pages\chapter2.html" chapter2.pdf
--orientation Landscape tables.html tables.pdf
```

- The arguments of each line are **added after** those of the command line, so the options of the command line apply to every
  line, and a line can add or override options. The command line contains only options: an input or an output there is an
  error.
- **Splitting**: spaces and tabs separate the arguments; double or single quotes enclose an argument with spaces, also as part
  of it (`C:\"My pages"\index.html`); `""` is an empty argument. The backslash is an ordinary character, so Windows paths are
  written as they are. An argument containing double quotes is enclosed in single quotes, and vice versa. An unclosed quote is
  an error of the line.
- Empty lines and lines whose first non-blank character is `#` are ignored. The lines are read as UTF-8; a byte order mark is
  accepted.
- **Options of the command line only**: the general options, `--browser`, `--no-sandbox`, `--allow-local-network-access` and
  `--dump-default-toc-xsl` apply to the whole batch and are refused in a line. `-` is refused as input or output in a line,
  because the standard input holds the lines and outputs on the standard output would be concatenated.
- The lines are converted one after the other. If the browser stops, the current line fails and the browser is started again
  for the next line, with a warning.
- With `--cookie-jar` on the command line, each line reads the cookie file and writes it back after a successful conversion,
  so the cookies pass from one line to the next.
- **Errors**: a failed line does not stop the batch. Its messages start with the number of the line in the input, empty lines
  and comments included (`line 3: Error: ...`). After the last line a summary is written (`Conversions: 3, failed: 1.`), as
  an error if a line failed.

## Exit codes

| Code | Meaning                                                                                                       |
| ---  | ---                                                                                                           |
| 0    | Success                                                                                                       |
| 1    | The conversion failed: page not loaded, timeout expired, browser stopped, output not written, or another error. With `--dump-outline` or `--cookie-jar`, their file could not be written (the PDF or the image is already written) |
| 2    | The command line is not valid: unknown command or option, option not accepted by the command, missing or invalid value, invalid combination of options, unreadable or invalid `--cookie-jar` file |
| 3    | No browser is available: not found, not started, or not downloaded by `install-browser`                       |
| 130  | Cancelled with Ctrl+C; a second Ctrl+C ends the program immediately                                          |

In batch mode the exit code is 0 if every line succeeded, otherwise the code of the first failed line (1 or 2). A browser that
cannot be started stops the batch with 3; Ctrl+C stops it with 130, also while waiting for a line.
