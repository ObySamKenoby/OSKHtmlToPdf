using System;
using System.Linq;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the units of length: values, lookup by identifier and symbol, size in points
    /// </summary>
    [TestClass]
    public class LengthUnitTests
    {
        #region Constants

        /// <summary>
        /// Tolerance of the comparisons between sizes in points
        /// </summary>
        private const double DELTA = 1e-9;

        /// <summary>
        /// Number of units: mm, cm, in, pt, px
        /// </summary>
        private const int UNITCOUNT = 5;

        #endregion

        #region Methods

        /// <summary>
        /// All the declared units are collected, ordered by identifier and with distinct symbols
        /// </summary>
        [TestMethod]
        public void Values_AllUnits_AreCollectedWithDistinctSymbols()
        {
            // Act
            var values = LengthUnit.Values;

            // Assert
            Assert.HasCount(UNITCOUNT, values);
            CollectionAssert.AreEqual(Enumerable.Range(0, UNITCOUNT).ToList(), values.Select(unit => unit.Id).ToList());
            Assert.HasCount(UNITCOUNT, values.Select(unit => unit.Symbol).Distinct());
        }

        /// <summary>
        /// Each unit has its size in points: 72 points in an inch, 96 CSS pixels in an inch
        /// </summary>
        [TestMethod]
        [DataRow("mm", 72 / 25.4)]
        [DataRow("cm", 72 / 2.54)]
        [DataRow("in", 72.0)]
        [DataRow("pt", 1.0)]
        [DataRow("px", 0.75)]
        public void PointsPerUnit_Symbol_IsStandardSize(string symbol, double expectedPoints)
        {
            // Act
            var unit = LengthUnit.FromSymbol(symbol);

            // Assert
            Assert.AreEqual(expectedPoints, unit.PointsPerUnit, DELTA);
        }

        /// <summary>
        /// The symbol is found ignoring case
        /// </summary>
        [TestMethod]
        public void FromSymbol_UpperCase_ReturnsUnit()
        {
            // Act
            var unit = LengthUnit.FromSymbol("MM");

            // Assert
            Assert.AreSame(LengthUnit.Millimeter, unit);
        }

        /// <summary>
        /// An unknown symbol is rejected
        /// </summary>
        [TestMethod]
        public void FromSymbol_UnknownSymbol_ThrowsArgumentException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => LengthUnit.FromSymbol("km"));
        }

        /// <summary>
        /// The safe lookup of an unknown symbol returns false
        /// </summary>
        [TestMethod]
        public void TryFromSymbol_UnknownSymbol_ReturnsFalse()
        {
            // Act
            var found = LengthUnit.TryFromSymbol("km", out var unit);

            // Assert
            Assert.IsFalse(found);
            Assert.IsNull(unit);
        }

        /// <summary>
        /// A unit converts to its identifier and back
        /// </summary>
        [TestMethod]
        public void ImplicitConversion_Identifier_RoundTrips()
        {
            // Act
            int id          = LengthUnit.Inch;
            LengthUnit unit = id;

            // Assert
            Assert.AreSame(LengthUnit.Inch, unit);
        }

        /// <summary>
        /// An unknown identifier is rejected
        /// </summary>
        [TestMethod]
        public void FromId_UnknownIdentifier_ThrowsArgumentOutOfRangeException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LengthUnit.FromId(UNITCOUNT));
        }

        #endregion
    }
}
