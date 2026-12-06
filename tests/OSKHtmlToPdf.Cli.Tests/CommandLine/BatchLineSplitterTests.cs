using System.Linq;
using OSKHtmlToPdf.Cli.CommandLine;

namespace OSKHtmlToPdf.Cli.Tests.CommandLine
{
    /// <summary>
    /// Tests of the division of the lines of the batch mode into arguments
    /// </summary>
    [TestClass]
    public class BatchLineSplitterTests
    {
        #region Methods

        /// <summary>
        /// Spaces and tabs separate the arguments; repeated separators and those at the ends give no empty arguments
        /// </summary>
        [TestMethod]
        public void Split_SpacesAndTabs_SeparateArguments()
        {
            // Act
            var result = BatchLineSplitter.Split("  --outline\t\tpage.html   page.pdf \t");

            // Assert
            CollectionAssert.AreEqual(new[] { "--outline", "page.html", "page.pdf" }, result.ToList());
        }

        /// <summary>
        /// Double and single quotes enclose an argument with spaces, also as a part of an argument; a pair of quotes alone is
        /// an empty argument
        /// </summary>
        [TestMethod]
        [DataRow("\"my page.html\" out.pdf",     new[] { "my page.html", "out.pdf" })]
        [DataRow("'my page.html' out.pdf",       new[] { "my page.html", "out.pdf" })]
        [DataRow("--title=\"A b\"",              new[] { "--title=A b" })]
        [DataRow("a\"b c\"d",                    new[] { "ab cd" })]
        [DataRow("--title \"\" out.pdf",         new[] { "--title", "", "out.pdf" })]
        public void Split_Quotes_EncloseArgument(string line, string[] expected)
        {
            // Act
            var result = BatchLineSplitter.Split(line);

            // Assert
            CollectionAssert.AreEqual(expected, result.ToList());
        }

        /// <summary>
        /// A quote of the other kind is an ordinary character inside quotes
        /// </summary>
        [TestMethod]
        [DataRow("'say \"hello\"'",   "say \"hello\"")]
        [DataRow("\"it's\"",          "it's")]
        public void Split_OtherQuoteInsideQuotes_IsKept(string line, string expected)
        {
            // Act
            var result = BatchLineSplitter.Split(line);

            // Assert
            CollectionAssert.AreEqual(new[] { expected }, result.ToList());
        }

        /// <summary>
        /// The backslash is an ordinary character, so the paths of Windows are written as they are, also inside quotes
        /// </summary>
        [TestMethod]
        public void Split_WindowsPaths_KeepBackslashes()
        {
            // Act
            var result = BatchLineSplitter.Split(@"C:\pages\index.html ""C:\My pages\out.pdf"" \\server\share\");

            // Assert
            CollectionAssert.AreEqual(new[] { @"C:\pages\index.html", @"C:\My pages\out.pdf", @"\\server\share\" }, result.ToList());
        }

        /// <summary>
        /// A quote that is not closed is an error of the line that names the quote
        /// </summary>
        [TestMethod]
        [DataRow("\"my page.html out.pdf", "\"")]
        [DataRow("page.html 'out.pdf",     "'")]
        public void Split_QuoteNotClosed_ThrowsCommandLineException(string line, string quote)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BatchLineSplitter.Split(line));

            // Assert
            StringAssert.Contains(exception.Message, quote);
        }

        /// <summary>
        /// Empty lines, lines of spaces and tabs and comments give no arguments; a # inside a line is an ordinary character
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("   \t ")]
        [DataRow("# comment \"not closed")]
        [DataRow("  \t# indented comment")]
        public void Split_EmptyLineOrComment_ReturnsNoArguments(string line)
        {
            // Act
            var result = BatchLineSplitter.Split(line);

            // Assert
            Assert.IsEmpty(result);
        }

        /// <summary>
        /// A # after the first argument belongs to the arguments, as in a URL with a fragment
        /// </summary>
        [TestMethod]
        public void Split_HashInsideLine_IsOrdinaryCharacter()
        {
            // Act
            var result = BatchLineSplitter.Split("page.html#top out.pdf #1");

            // Assert
            CollectionAssert.AreEqual(new[] { "page.html#top", "out.pdf", "#1" }, result.ToList());
        }

        /// <summary>
        /// Letters that are not ASCII are kept
        /// </summary>
        [TestMethod]
        public void Split_NonAsciiCharacters_AreKept()
        {
            // Act
            var result = BatchLineSplitter.Split("--title \"Perché è così €\" pagina.html àèìòù.pdf");

            // Assert
            CollectionAssert.AreEqual(new[] { "--title", "Perché è così €", "pagina.html", "àèìòù.pdf" }, result.ToList());
        }

        #endregion
    }
}
