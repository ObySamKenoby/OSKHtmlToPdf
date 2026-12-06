using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Unit of a <see cref="Length"/>, with its symbol and its size in PDF points (1/72 of an inch)
    /// </summary>
    public sealed record LengthUnit
    {
        #region Values

        /// <summary>
        /// Millimeter (mm)
        /// </summary>
        public static readonly LengthUnit Millimeter = new(0, "mm", POINTSPERINCH / MILLIMETERSPERINCH);

        /// <summary>
        /// Centimeter (cm)
        /// </summary>
        public static readonly LengthUnit Centimeter = new(1, "cm", POINTSPERINCH / CENTIMETERSPERINCH);

        /// <summary>
        /// Inch (in)
        /// </summary>
        public static readonly LengthUnit Inch = new(2, "in", POINTSPERINCH);

        /// <summary>
        /// PDF and typographic point (pt), 1/72 of an inch
        /// </summary>
        public static readonly LengthUnit Point = new(3, "pt", 1);

        /// <summary>
        /// CSS pixel (px), 1/96 of an inch: it is the pixel of the page layout, not a pixel of the device
        /// </summary>
        public static readonly LengthUnit Pixel = new(4, "px", POINTSPERINCH / CSSPIXELSPERINCH);

        #endregion

        #region Constants

        /// <summary>
        /// PDF points in an inch
        /// </summary>
        private const double POINTSPERINCH = 72;

        /// <summary>
        /// Millimeters in an inch
        /// </summary>
        private const double MILLIMETERSPERINCH = 25.4;

        /// <summary>
        /// Centimeters in an inch
        /// </summary>
        private const double CENTIMETERSPERINCH = 2.54;

        /// <summary>
        /// CSS pixels in an inch
        /// </summary>
        private const double CSSPIXELSPERINCH = 96;

        #endregion

        #region Properties

        /// <summary>
        /// Identifier of the unit
        /// </summary>
        public int    Id            { get; init; }
        /// <summary>
        /// Symbol of the unit, as written after the number of a length (e.g. "mm")
        /// </summary>
        public string Symbol        { get; init; }
        /// <summary>
        /// PDF points (1/72 of an inch) in one unit
        /// </summary>
        public double PointsPerUnit { get; init; }

        /// <summary>
        /// Units by identifier
        /// </summary>
        public static IReadOnlyDictionary<int, LengthUnit> ValuesDictionary { get; }

        /// <summary>
        /// Available units, ordered by identifier
        /// </summary>
        public static IReadOnlyList<LengthUnit> Values { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Collects the units declared as public static fields
        /// </summary>
        static LengthUnit()
        {
            var dictionary = new Dictionary<int, LengthUnit>();
            var fields     = typeof(LengthUnit).GetFields(BindingFlags.Public | BindingFlags.Static);

            foreach (var field in fields)
            {
                if (field.FieldType == typeof(LengthUnit))
                {
                    var value = (LengthUnit)field.GetValue(null)!;
                    dictionary[value.Id] = value;
                }
            }

            ValuesDictionary = dictionary;
            Values           = dictionary.Values.OrderBy(value => value.Id).ToList();
        }

        /// <summary>
        /// Creates a unit
        /// </summary>
        /// <param name="id">Identifier of the unit</param>
        /// <param name="symbol">Symbol of the unit</param>
        /// <param name="pointsPerUnit">PDF points in one unit</param>
        private LengthUnit(int id, string symbol, double pointsPerUnit)
        {
            Id            = id;
            Symbol        = symbol;
            PointsPerUnit = pointsPerUnit;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the unit with the given identifier
        /// </summary>
        /// <param name="id">Identifier of the unit</param>
        /// <returns>Unit with the given identifier</returns>
        /// <exception cref="ArgumentOutOfRangeException">No unit has the given identifier</exception>
        public static LengthUnit FromId(int id)
            => ValuesDictionary.TryGetValue(id, out var value)
                ? value
                : throw new ArgumentOutOfRangeException(
                    nameof(id), id, string.Format(CultureInfo.CurrentCulture, Messages.LengthUnitIdUnknown, id));

        /// <summary>
        /// Gets the unit with the given identifier, if it exists
        /// </summary>
        /// <param name="id">Identifier of the unit</param>
        /// <param name="value">Unit with the given identifier; null if it does not exist</param>
        /// <returns>True if the unit exists</returns>
        public static bool TryFromId(int id, [NotNullWhen(true)] out LengthUnit? value)
            => ValuesDictionary.TryGetValue(id, out value);

        /// <summary>
        /// Gets the unit with the given symbol, ignoring case
        /// </summary>
        /// <param name="symbol">Symbol of the unit (e.g. "mm")</param>
        /// <returns>Unit with the given symbol</returns>
        /// <exception cref="ArgumentException">No unit has the given symbol</exception>
        public static LengthUnit FromSymbol(string symbol)
            => TryFromSymbol(symbol, out var value)
                ? value
                : throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.LengthUnitSymbolUnknown, symbol), nameof(symbol));

        /// <summary>
        /// Gets the unit with the given symbol ignoring case, if it exists
        /// </summary>
        /// <param name="symbol">Symbol of the unit (e.g. "mm")</param>
        /// <param name="value">Unit with the given symbol; null if it does not exist</param>
        /// <returns>True if the unit exists</returns>
        public static bool TryFromSymbol(string? symbol, [NotNullWhen(true)] out LengthUnit? value)
        {
            value = Values.FirstOrDefault(unit => string.Equals(unit.Symbol, symbol, StringComparison.OrdinalIgnoreCase));

            return value != null;
        }

        /// <summary>
        /// Converts a unit to its identifier
        /// </summary>
        /// <param name="value">Unit to convert</param>
        public static implicit operator int(LengthUnit value)
            => value.Id;

        /// <summary>
        /// Converts an identifier to its unit
        /// </summary>
        /// <param name="id">Identifier of the unit</param>
        /// <exception cref="ArgumentOutOfRangeException">No unit has the given identifier</exception>
        public static implicit operator LengthUnit(int id)
            => FromId(id);

        /// <summary>
        /// Returns the symbol of the unit
        /// </summary>
        /// <returns>Symbol of the unit</returns>
        public override string ToString()
            => Symbol;

        #endregion
    }
}
