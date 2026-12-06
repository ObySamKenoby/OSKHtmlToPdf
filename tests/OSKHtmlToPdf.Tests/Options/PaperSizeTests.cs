using System;
using System.Linq;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the standard page sizes: values, lookup by name and dimensions
    /// </summary>
    [TestClass]
    public class PaperSizeTests
    {
        #region Constants

        /// <summary>
        /// Tolerance of the comparisons between sizes in points
        /// </summary>
        private const double DELTA = 0.01;

        /// <summary>
        /// Number of sizes: A0-A9, B0-B10, C5E, Comm10E, DLE, Executive, Folio, Ledger, Legal, Letter, Tabloid
        /// </summary>
        private const int SIZECOUNT = 30;

        #endregion

        #region Methods

        /// <summary>
        /// All the declared sizes are collected, with consecutive identifiers and distinct names
        /// </summary>
        [TestMethod]
        public void Values_AllSizes_AreCollectedWithDistinctNames()
        {
            // Act
            var values = PaperSize.Values;

            // Assert
            Assert.HasCount(SIZECOUNT, values);
            CollectionAssert.AreEqual(Enumerable.Range(0, SIZECOUNT).ToList(), values.Select(size => size.Id).ToList());
            Assert.HasCount(SIZECOUNT, values.Select(size => size.Name.ToUpperInvariant()).Distinct());
        }

        /// <summary>
        /// The sizes have the dimensions of the standards, in points
        /// </summary>
        [TestMethod]
        [DataRow("A4", 595.28, 841.89)]
        [DataRow("A0", 2383.94, 3370.39)]
        [DataRow("B5", 498.90, 708.66)]
        [DataRow("C5E", 459.21, 649.13)]
        [DataRow("DLE", 311.81, 623.62)]
        [DataRow("Comm10E", 297.0, 684.0)]
        [DataRow("Letter", 612.0, 792.0)]
        [DataRow("Legal", 612.0, 1008.0)]
        [DataRow("Tabloid", 792.0, 1224.0)]
        [DataRow("Ledger", 1224.0, 792.0)]
        public void Dimensions_StandardSize_MatchStandard(string name, double expectedWidth, double expectedHeight)
        {
            // Act
            var size = PaperSize.FromName(name);

            // Assert
            Assert.AreEqual(expectedWidth, size.Width.ToPoints(), DELTA);
            Assert.AreEqual(expectedHeight, size.Height.ToPoints(), DELTA);
        }

        /// <summary>
        /// Every size except Ledger is taller than wide
        /// </summary>
        [TestMethod]
        public void Dimensions_AllSizesExceptLedger_ArePortrait()
        {
            // Act
            var landscapeSizes = PaperSize.Values.Where(size => size.Width.ToPoints() >= size.Height.ToPoints())
                                                 .Select(size => size.Name)
                                                 .ToList();

            // Assert
            CollectionAssert.AreEqual(new[] { PaperSize.Ledger.Name }, landscapeSizes);
        }

        /// <summary>
        /// The name is found ignoring case
        /// </summary>
        [TestMethod]
        [DataRow("letter")]
        [DataRow("LETTER")]
        [DataRow("Letter")]
        public void FromName_AnyCase_ReturnsSize(string name)
        {
            // Act
            var size = PaperSize.FromName(name);

            // Assert
            Assert.AreSame(PaperSize.Letter, size);
        }

        /// <summary>
        /// An unknown name is rejected
        /// </summary>
        [TestMethod]
        public void FromName_UnknownName_ThrowsArgumentException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => PaperSize.FromName("A10"));
        }

        /// <summary>
        /// The safe lookup of an unknown name returns false
        /// </summary>
        [TestMethod]
        public void TryFromName_UnknownName_ReturnsFalse()
        {
            // Act
            var found = PaperSize.TryFromName("A10", out var size);

            // Assert
            Assert.IsFalse(found);
            Assert.IsNull(size);
        }

        /// <summary>
        /// A size converts to its identifier and back
        /// </summary>
        [TestMethod]
        public void ImplicitConversion_Identifier_RoundTrips()
        {
            // Act
            int id         = PaperSize.Tabloid;
            PaperSize size = id;

            // Assert
            Assert.AreSame(PaperSize.Tabloid, size);
        }

        /// <summary>
        /// An unknown identifier is rejected
        /// </summary>
        [TestMethod]
        public void FromId_UnknownIdentifier_ThrowsArgumentOutOfRangeException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PaperSize.FromId(SIZECOUNT));
        }

        /// <summary>
        /// The text of a size is its name
        /// </summary>
        [TestMethod]
        public void ToString_Size_ReturnsName()
        {
            // Act
            var text = PaperSize.A4.ToString();

            // Assert
            Assert.AreEqual("A4", text);
        }

        #endregion
    }
}
