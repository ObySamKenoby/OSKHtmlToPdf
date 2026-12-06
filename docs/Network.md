# Network

This document describes how pages and their resources are loaded: HTTP requests, local files, cookies, proxy, errors,
certificates and concurrent loading. The options are the same for the `pdf` and `image` commands, and for `PdfConverter` and
`ImageConverter`.

## Levels of the options

The network options belong to three levels:

| Level          | Options (command line)                                                                    | Library                                  |
| ---            | ---                                                                                       | ---                                      |
| **Conversion** | `--proxy`, `--bypass-proxy-for`, `--cookie`, `--cookie-jar`, `--ignore-certificate-errors` | `PdfDocumentOptions.Network`, `ImageOptions.Network` (`NetworkOptions`) |
| **Browser**    | `--allow-local-network-access`                                                            | `BrowserOptions.AllowLocalNetworkAccess` |
| **Object**     | `--custom-header`, `--custom-header-propagation`, `--post`, `--post-file`, `--username`, `--password`, `--enable-local-file-access`, `--allow`, `--no-images`, `--load-error-handling`, `--load-media-error-handling` | `Requests` (`RequestOptions`) and `Load` (`LoadOptions`) of each object or of the image |

- The options of the **conversion** apply to every document of the conversion. Each conversion runs in its own isolated
  browser context, with its own cookies, cache and storage, even when several conversions share the same browser.
- The option of the **browser** applies to every conversion made with it; in batch mode it is accepted only on the command
  line.
- The options of the **object** are page options in the `pdf` command: written before the first object they apply to every
  object, written after an object only to that object. The header and footer documents of an object inherit them, except the
  POST fields (see [HeadersAndFooters.md](HeadersAndFooters.md#html-headers-and-footers)).

## HTTP requests

- **Custom headers**: `--custom-header <name> <value>` (`Requests.Headers`) is sent with the first request of the page, and not
  after a redirect nor by its frames. With `--custom-header-propagation` (`Requests.PropagateHeaders`) it is sent with every
  request of the page, resources included, to any host.
- **POST**: `--post <name> <value>` and `--post-file <name> <path>` (`Requests.PostFields`, `PostField.Text`, `PostField.File`)
  send the first request of the page with the `POST` method. Without files the body is `application/x-www-form-urlencoded`
  (UTF-8), with at least one file `multipart/form-data`. The fields are accepted only for an input with an `http` or `https`
  URL, and are not sent by the header and footer documents. A redirect after the POST is followed by the browser (a 303 with
  `GET`).
- **HTTP authentication**: `--username` and `--password` (`Requests.UserName`, `Requests.Password`) are given only to the
  server of the page (the origin of its first request and of its redirects), once per request: wrong credentials end with the
  status 401. A protected resource of another origin is a resource error.

```
oskhtmltopdf pdf --custom-header Authorization "Bearer abc123" https://example.com/report report.pdf
oskhtmltopdf pdf --post year 2026 --post-file data data.csv https://example.com/render result.pdf
```

The passwords written on the command line (`--password`, `--proxy`) can be seen by the other processes of the computer.

## Local files

A local page (a file, a `file://` URL, the standard input, HTML in memory with a local base folder) can read:

- the files of **its folder and of its subfolders**;
- the files and folders given by `--allow <path>` (`Requests.AllowedPaths`), with their subfolders;
- every file, with `--enable-local-file-access` (`Requests.LocalFileAccess`).

The other files (images, style sheets, scripts, fonts, frames) are blocked, with a warning for each file. Paths are compared
after resolving `.` and `..`, ignoring case only on Windows; symbolic links are not resolved.

```
oskhtmltopdf pdf --allow ../shared/images page.html page.pdf
```

- The folder of the standard input and of HTML in memory without a base folder is the current folder for the command line;
  for the library it is the base folder given to `HtmlSource.FromHtml`, and without it the HTML reads no local files.
- The scripts of a local page cannot read local files with `fetch` or `XMLHttpRequest`, even inside its folder: the browser
  always blocks them.
- Remote pages never read local files.
- The folder of a table of contents is the folder of its custom style sheet; the default style sheet has none.

## Cookies

- `--cookie <name> <value>` (`Network.Cookies`, a list of `System.Net.Cookie`) sets a cookie before the pages are loaded. A
  cookie without a domain is set for every `http` and `https` host of the documents of the conversion, and sent only to that
  host; a cookie of the library with a domain is set once, for that domain (with a leading dot, also for its subdomains). The
  value is sent as written, so it must already be encoded.
- `--cookie-jar <path>` reads the cookies from the file, if it exists, before those of `--cookie`, and after a successful
  conversion writes back to it every cookie of the conversion, also those set by the servers and by the scripts. The library
  gives them with the `CookiesCollected` event, and reads and writes the file with `CookieFile.Read` and `CookieFile.Write`.

```
oskhtmltopdf pdf --cookie-jar cookies.txt https://example.com/login.html login.pdf
oskhtmltopdf pdf --cookie-jar cookies.txt https://example.com/account.html account.pdf
```

The file has the **Netscape format** of curl and wget (`cookies.txt`), in UTF-8: one cookie per line, with seven fields
separated by tabs.

```
# Netscape HTTP Cookie File
.example.com	TRUE	/	FALSE	1798761600	theme	dark
#HttpOnly_example.com	FALSE	/	TRUE	0	session	a1b2c3
```

| Field | Meaning                                                                              |
| ---   | ---                                                                                  |
| 1     | Domain; a leading dot means that the cookie is valid also for the subdomains; prefix `#HttpOnly_` for an HTTP-only cookie |
| 2     | `TRUE` if valid for the subdomains (it matches the leading dot), otherwise `FALSE`   |
| 3     | Path                                                                                 |
| 4     | `TRUE` if sent only on secure connections                                            |
| 5     | Expiration, in seconds since 1 January 1970 UTC; 0 for a session cookie              |
| 6     | Name                                                                                 |
| 7     | Value; a line with six fields has an empty value                                     |

Other lines starting with `#`, and empty lines, are comments. A file that cannot be read is an error of the command line (exit
code 2); the file is written only after a successful conversion. In batch mode, with `--cookie-jar` on the command line, each
line reads the file written by the previous one.

## Proxy

`--proxy <proxy>` (`Network.Proxy`, `ProxyOptions`) has the form `[scheme://][user[:password]@]host[:port]`:

- schemes `http` (default), `https`, `socks4`, `socks5`; without a port, the default port of the scheme;
- the credentials are accepted only for `http` and `https` proxies, because the browser does not authenticate with SOCKS
  proxies; a user name or a password with `@` or `:` is written URL encoded (`%40`, `%3A`);
- `--proxy none` (`ProxyOptions.Direct`) connects directly, even when the system has a proxy;
- `--bypass-proxy-for <host>` (`ProxyOptions.BypassList`), repeatable, lists the hosts reached without the proxy, with the
  syntax of Chromium: a host or address with an optional port, `*.example.com`, `<local>` (hosts without a dot).

```
oskhtmltopdf pdf --proxy http://user:secret@proxy.example.com:8080 --bypass-proxy-for "*.example.org" https://example.com page.pdf
```

- **Without `--proxy`** (`Proxy` null) the browser uses the proxy of the system: on Windows and macOS the settings of the
  system, on Linux the environment variables `http_proxy`, `https_proxy`, `all_proxy` and `no_proxy`, also in uppercase.
- **Loopback**: the browser never uses a proxy for `localhost` and the loopback addresses, unless `--bypass-proxy-for
  "<-loopback>"` is given.
- The connection of OSKHtmlToPdf to its browser is always direct, whatever the proxy settings.
- The `https` scheme is accepted, but not covered by the tests.

## Load errors

**Page**: a network error or an HTTP status of 400 or more is a load error, handled by `--load-error-handling`
(`Load.ErrorHandling`):

| Value             | Effect                                                                                     |
| ---               | ---                                                                                        |
| `abort` (default) | The conversion fails (exit code 1)                                                         |
| `skip`            | The object is left out of the document, with a warning; if no page is left, the conversion fails |
| `ignore`          | Warning, and the page is printed as loaded                                                 |

**Resources**: the resources of the page (frames, style sheets, scripts, images, fonts, media, text tracks) that fail with a
network error or with an HTTP status of 400 or more are handled by `--load-media-error-handling`
(`Load.ResourceErrorHandling`): `ignore` (default) gives a warning for each resource, `skip` leaves out the object, `abort`
stops the conversion.

- The errors are checked from the start of the loading until the end of the JavaScript delay. Resources requested later, for
  example images with `loading="lazy"` outside the window, are not checked.
- The requests of the scripts (`fetch`, `XMLHttpRequest`, EventSource, WebSocket, beacons) are not checked, nor prefetch
  requests.
- Requests blocked by OSKHtmlToPdf (local files not allowed, images with `--no-images`) and requests cancelled by the page are
  not errors. The user style sheet has a warning of its own.

## Certificates

An invalid certificate (self-signed, expired, of another host) is a load error of the page, or a resource error.
`--ignore-certificate-errors` (`Network.IgnoreCertificateErrors`) accepts them for the documents, resources and frames of the
conversion only. wkhtmltopdf always ignored them.

## Local network

Chromium does not let documents with a public origin load resources from this computer (`localhost`, loopback) and from the
local network. In the library, HTML in memory without a base folder counts as a public document too.
`--allow-local-network-access` (`BrowserOptions.AllowLocalNetworkAccess`) removes the check for every conversion of the
browser.

## Concurrent loading

The pages and covers of a PDF document are loaded at the same time, each in its own tab, at most `--load-concurrency`
(`PdfDocumentOptions.LoadConcurrency`, default 4) at a time; then the header and footer documents are loaded in the same way.
The JavaScript delays and the network waits overlap, but messages, progress and errors are reported in the order of the
objects, as if they were loaded one after the other.

Since the pages share the cookies and the storage of the conversion, a page that depends on a cookie or on data stored by a
previous page may load before it: in that case use `--load-concurrency 1`, which loads them in sequence.

```
oskhtmltopdf pdf --load-concurrency 1 https://example.com/login https://example.com/report report.pdf
```

## Other options

| Command line                       | Library                    | Meaning                                                           |
| ---                                | ---                        | ---                                                               |
| `--no-images`                      | `Requests.LoadImages`      | Images are not requested                                          |
| `--disable-javascript`             | `Web.EnableJavaScript`     | The scripts of the page do not run; those of `--run-script` do    |
| `--javascript-delay <ms>`          | `Load.JavaScriptDelay`     | Wait after the `load` event (default 200 ms)                      |
| `--window-status <text>`           | `Load.WindowStatus`        | Wait until the page sets `window.status` to the text              |
| `--run-script <script>`            | `Load.RunScripts`          | Scripts run after loading, in order                               |
| `--debug-javascript`               | `Load.DebugJavaScript`     | Console messages and script errors of the page as warnings        |
| `--user-style-sheet <path or URL>` | `Web.UserStyleSheet`       | Style sheet added after those of the page                         |
| `--timeout <seconds>`              | `Timeout`                  | Maximum duration of the conversion (default 60 s; 0 for no limit) |

The caches of the conversions are kept in memory: nothing is written to disk.
