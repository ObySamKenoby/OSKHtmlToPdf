# Images

The `image` command and `ImageConverter` convert one HTML page to a PNG, JPEG or WebP image, with a screenshot of the browser.
The page is loaded like a page of a PDF document, with the same loading, JavaScript, request and network options (see
[Network.md](Network.md)).

```
oskhtmltopdf image [options] <input> <output>
```

```csharp
var options = new ImageOptions(HtmlSource.FromUrl("https://example.com"));
options.Width = 1280;

new ImageConverter(host).Convert(options, "example.png");
```

| Command line                                   | Library (`ImageOptions`)  | Default         | Meaning                                       |
| ---                                            | ---                       | ---             | ---                                           |
| `-f`, `--format png\|jpg\|jpeg\|webp`          | `Format`                  | from the output | Format of the image                           |
| `--width <pixels>`                             | `Width`                   | 1024            | Width of the window and of the image          |
| `--height <pixels>`                            | `Height`                  | whole page      | Height of the window and of the image         |
| `--enable-smart-width`, `--disable-smart-width` | `SmartWidth`             | enabled         | Widen the window to the content               |
| `--crop-x`, `--crop-y`, `--crop-w`, `--crop-h` | `Crop` (`CropArea`)       | none            | Area of the page kept in the image            |
| `--zoom <factor>`                              | `Web.Zoom`                | 1               | Device scale factor, from 0.1 to 2            |
| `--quality <number>`                           | `Quality`                 | 94              | Quality of JPEG and WebP, from 0 to 100       |
| `--transparent`, `--no-transparent`            | `Transparent`             | disabled        | Transparent default background (PNG, WebP)    |

All sizes are **pixels of the image**, at most 16384 per side (`ImageOptions.MAXIMUMSIZE`).

## Format

The format is the one of `--format`; otherwise it comes from the extension of the output, ignoring case (`.png`, `.jpg`,
`.jpeg`, `.webp`). An output with another extension, or without one, needs `--format`: `page.bmp` is an error of the command
line. The standard output receives a PNG image unless `--format` says otherwise.

```
oskhtmltopdf image page.html page.webp
oskhtmltopdf image --format jpg page.html - > page.jpg
```

The library uses `ImageOptions.Format` (`ImageFormat.Png`, `Jpeg`, `WebP`; default PNG) whatever the name of the file.
`ImageFormat.FromExtension` gives the format of an extension.

`--quality` applies to JPEG and WebP. It is ignored for PNG, which is lossless; the command line gives a warning.

## Width

The page is laid out in a window `--width` pixels wide. With the **smart width** (default), if the content is wider than the
window, the window is widened to the width of the content and the page is laid out again, at most five times and up to 16384
pixels; the image is as wide as the final window. If the content is still wider, a warning is given and the rest is cut.

With `--disable-smart-width` the image is exactly `--width` pixels wide, and the content beyond is cut.

A common case: an element `100vw` wide in a `body` with its default margin of 8 pixels is always 8 pixels wider than the
window, so each widening makes the page wider again. The image ends up 40 pixels wider than `--width`, with a warning. Remove
the margin of the `body`, or disable the smart width.

## Height and whole page

With `--height` the window and the image have that height. Without it the image is the **whole page**, as tall as the
document, while the window used for the layout stays 768 pixels high:

- `100vh` is 768 pixels, and the page is not laid out again for its full height, so elements sized on the window keep that
  size;
- elements with `position: fixed` appear once, at the top;
- a page shorter than the window gives an image 768 pixels high.

Images with `loading="lazy"` outside the window are not loaded by Chrome and Edge, so they are missing from a whole page image;
`chrome-headless-shell`, installed by `install-browser`, loads them. To be sure, remove the attribute, or load the images with a
script (`--run-script`).

## Crop area

`--crop-x` and `--crop-y` (default 0) give the top left corner of the area kept, `--crop-w` and `--crop-h` its width and height
(default: up to the edge of the page). The area is in pixels of the image, intersected with the page; an area entirely outside
the page is an error. Any of these options enables the crop.

```
oskhtmltopdf image --crop-x 0 --crop-y 200 --crop-w 800 --crop-h 600 page.html detail.png
```

## Zoom

`--zoom` works like the zoom of a browser on a high resolution screen: the image stays `--width` pixels wide, and the page is
laid out on `--width / zoom` CSS pixels. With `--zoom 2` and a width of 1024, the page sees a window of 512 CSS pixels
(`innerWidth` 512, `devicePixelRatio` 2), and each CSS pixel becomes two pixels of the image: text and vector graphics are
rendered at twice the resolution, not enlarged. With `--zoom 0.5` the page is laid out on 2048 CSS pixels.

## Backgrounds and transparency

The backgrounds of the page are always captured: `--background` and `--no-background` are only for `pdf`, and are refused by
`image`.

`--transparent` (`Transparent`) removes the **default** background of the page, the white of the browser, in PNG and WebP
images; the backgrounds declared by the page (`body { background: ... }`) stay. It is not accepted with JPEG, which has no
transparency. A page with `color-scheme: dark` has a dark default background, as in a browser, which `--transparent` removes
too.

## Size limit

The captured area is at most 16384 pixels wide and high: beyond that, Chrome and Edge leave the image blank without errors, so
OSKHtmlToPdf refuses it with an error. A longer page can be converted in parts with `--height` and the crop area, or with a
smaller zoom.

```
oskhtmltopdf image --crop-y 16384 --crop-h 8000 long.html part2.png
```

## Other notes

- A single browser takes one screenshot at a time: image conversions that share a browser wait for each other only during
  the screenshot, not during loading. PDF conversions do not wait.
- On Linux, text in scripts not covered by the installed fonts (for example Chinese, Japanese or Korean without
  `fonts-noto-cjk`) is drawn as boxes, as in PDF documents. See the [README](../README.md#linux).
- The options of `pdf` that make no sense for an image (page size, margins, headers, outline, ...) are refused by `image`
  with a dedicated message.
