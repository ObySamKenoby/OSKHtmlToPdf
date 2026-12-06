using System;
using System.IO;
using System.Linq;
using OSKHtmlToPdf;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;

namespace LibraryTest
{
    /// <summary>
    /// Installation test of the NuGet package: installs the browser, converts a document with cover, table of contents and
    /// footer and an image, and checks the outputs. Exit code 0 if every check passed.
    /// </summary>
    internal static class Program
    {
        #region Constants

        private const string PAGEHTML = "<!DOCTYPE html><html><head><title>Chapter</title></head><body><h1>Chapter</h1>"
                                      + "<h2>Part</h2><p>Text of the chapter.</p></body></html>";

        #endregion

        #region Methods

        /// <summary>
        /// Runs the test in the folder given as first argument, or in the current folder.
        /// </summary>
        /// <param name="args">Folder of the outputs (optional)</param>
        /// <returns>0 if the test passed, otherwise 1</returns>
        private static int Main(string[] args)
        {
            int result;

            try
            {
                var folder = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
                var pdf    = Path.Combine(folder, "library.pdf");
                var image  = Path.Combine(folder, "library.png");

                Console.WriteLine($"Library: {typeof(PdfConverter).Assembly.FullName}");
                Console.WriteLine($"Browser installed: {BrowserInstaller.Install()}");

                using (var host = BrowserHost.Launch(new BrowserOptions()))
                {
                    Console.WriteLine($"Browser used: {host.Version}, {host.Source}");

                    var document = new PdfDocumentOptions();
                    document.Objects.Add(PdfObjectOptions.Cover(HtmlSource.FromHtml("<h1>Cover</h1>", null)));
                    document.Objects.Add(PdfObjectOptions.TableOfContents());
                    document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml(PAGEHTML, null)));

                    foreach (var item in document.Objects)
                    {
                        item.Footer.Center = "[page]/[topage]";
                    }

                    var converter = new PdfConverter(host);
                    var titles    = 0;

                    converter.OutlineCreated += (sender, e) => titles = e.Outline.Items.Sum(entry => entry.Children.Count);
                    converter.Convert(document, pdf);

                    var options = new ImageOptions(HtmlSource.FromHtml(PAGEHTML, null));
                    options.Width = 640;

                    new ImageConverter(host).Convert(options, image);

                    var pdfValid   = File.ReadAllBytes(pdf).Take(4).SequenceEqual(new byte[] { 0x25, 0x50, 0x44, 0x46 });
                    var imageValid = File.ReadAllBytes(image).Take(4).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 });

                    Console.WriteLine($"PDF: {new FileInfo(pdf).Length} bytes, valid {pdfValid}, outline entries {titles}");
                    Console.WriteLine($"Image: {new FileInfo(image).Length} bytes, valid {imageValid}");

                    result = pdfValid && imageValid && titles >= 2 ? 0 : 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                result = 1;
            }

            Console.WriteLine(result == 0 ? "LIBRARY TEST PASSED" : "LIBRARY TEST FAILED");

            return result;
        }

        #endregion
    }
}
