using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Length with its unit, used for page sizes and margins
    /// </summary>
    /// <remarks>
    /// Equality compares value and unit: 10 mm and 1 cm are different values that convert to the same number of points.
    /// </remarks>
    public sealed record Length
    {
        #region Constants

        /// <summary>
        /// Text of a length: a number with an optional sign and "." as decimal separator, followed by an optional unit symbol;
        /// spaces are allowed around the number and the unit
        /// </summary>
        private const string LENGTHPATTERN = @"^\s*([+-]?(?:\d+(?:\.\d*)?|\.\d+))\s*([A-Za-z]*)\s*$";

        /// <summary>
        /// Number styles of the value of a length, matching <see cref="LENGTHPATTERN"/>
        /// </summary>
        private const NumberStyles NUMBERSTYLES = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

        /// <summary>
        /// PDF points in an inch
        /// </summary>
        private const double POINTSPERINCH = 72;

        #endregion

        #region Properties

        /// <summary>
        /// Numeric value, in <see cref="Unit"/>
        /// </summary>
        public double     Value { get; }
        /// <summary>
        /// Unit of the value
        /// </summary>
        public LengthUnit Unit  { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a length
        /// </summary>
        /// <param name="value">Numeric value; negative values are allowed here and rejected by the validation of the options
        /// where they make no sense</param>
        /// <param name="unit">Unit of the value</param>
        /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number</exception>
        /// <exception cref="ArgumentNullException">The unit is null</exception>
        public Length(double value, LengthUnit unit)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, Messages.LengthNotFinite);
            }

            Value = value;
            Unit  = unit ?? throw new ArgumentNullException(nameof(unit));
        }

        #endregion

        #region Methods

        /// <summary>
        /// Converts the length to PDF points (1/72 of an inch)
        /// </summary>
        /// <returns>Length in points</returns>
        public double ToPoints()
            => Value * Unit.PointsPerUnit;

        /// <summary>
        /// Converts the length to inches
        /// </summary>
        /// <returns>Length in inches</returns>
        public double ToInches()
            => ToPoints() / POINTSPERINCH;

        /// <summary>
        /// Reads a length from a text such as "10mm", "1.5in" or "20"; without a unit the value is in millimeters
        /// </summary>
        /// <param name="text">Text to read, with "." as decimal separator</param>
        /// <returns>Length read from the text</returns>
        /// <exception cref="FormatException">The text is not a valid length</exception>
        public static Length Parse(string text)
            => TryParse(text, out var result)
                ? result
                : throw new FormatException(string.Format(CultureInfo.CurrentCulture, Messages.LengthInvalid, text));

        /// <summary>
        /// Reads a length from a text such as "10mm", "1.5in" or "20", if it is valid; without a unit the value is in
        /// millimeters
        /// </summary>
        /// <param name="text">Text to read, with "." as decimal separator</param>
        /// <param name="result">Length read from the text; null if the text is not valid</param>
        /// <returns>True if the text is a valid length</returns>
        public static bool TryParse(string? text, [NotNullWhen(true)] out Length? result)
        {
            result = null;

            if (text != null)
            {
                var match = Regex.Match(text, LENGTHPATTERN);

                if (match.Success)
                {
                    var symbol = match.Groups[2].Value;
                    LengthUnit? unit;

                    if (symbol.Length == 0)
                    {
                        // Without a unit the value is in millimeters, as in wkhtmltopdf
                        unit = LengthUnit.Millimeter;
                    }
                    else
                    {
                        LengthUnit.TryFromSymbol(symbol, out unit);
                    }

                    var isNumber = double.TryParse(match.Groups[1].Value, NUMBERSTYLES, CultureInfo.InvariantCulture, out var value);

                    // An overflowing number gives false on .NET Framework and infinity on .NET: both are rejected
                    if (unit != null && isNumber && !double.IsInfinity(value))
                    {
                        result = new Length(value, unit);
                    }
                }
            }

            return result != null;
        }

        /// <summary>
        /// Returns the length in the format read by <see cref="Parse(string)"/>, e.g. "10mm"
        /// </summary>
        /// <returns>Value followed by the unit symbol</returns>
        public override string ToString()
            => Value.ToString("R", CultureInfo.InvariantCulture) + Unit.Symbol;

        #endregion
    }
}
