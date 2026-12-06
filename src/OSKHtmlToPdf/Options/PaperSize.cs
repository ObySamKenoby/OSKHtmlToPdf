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
    /// Standard page size, with the names of the wkhtmltopdf options and the dimensions of the standards (ISO 216 for the A and
    /// B series, ISO 269 and North American sizes for envelopes and papers); dimensions are in portrait orientation
    /// </summary>
    public sealed record PaperSize
    {
        #region Values

        // ISO 216, A series

        /// <summary>
        /// A0, 841 × 1189 mm
        /// </summary>
        public static readonly PaperSize A0 = new(0, "A0", Millimeters(841), Millimeters(1189));

        /// <summary>
        /// A1, 594 × 841 mm
        /// </summary>
        public static readonly PaperSize A1 = new(1, "A1", Millimeters(594), Millimeters(841));

        /// <summary>
        /// A2, 420 × 594 mm
        /// </summary>
        public static readonly PaperSize A2 = new(2, "A2", Millimeters(420), Millimeters(594));

        /// <summary>
        /// A3, 297 × 420 mm
        /// </summary>
        public static readonly PaperSize A3 = new(3, "A3", Millimeters(297), Millimeters(420));

        /// <summary>
        /// A4, 210 × 297 mm
        /// </summary>
        public static readonly PaperSize A4 = new(4, "A4", Millimeters(210), Millimeters(297));

        /// <summary>
        /// A5, 148 × 210 mm
        /// </summary>
        public static readonly PaperSize A5 = new(5, "A5", Millimeters(148), Millimeters(210));

        /// <summary>
        /// A6, 105 × 148 mm
        /// </summary>
        public static readonly PaperSize A6 = new(6, "A6", Millimeters(105), Millimeters(148));

        /// <summary>
        /// A7, 74 × 105 mm
        /// </summary>
        public static readonly PaperSize A7 = new(7, "A7", Millimeters(74), Millimeters(105));

        /// <summary>
        /// A8, 52 × 74 mm
        /// </summary>
        public static readonly PaperSize A8 = new(8, "A8", Millimeters(52), Millimeters(74));

        /// <summary>
        /// A9, 37 × 52 mm
        /// </summary>
        public static readonly PaperSize A9 = new(9, "A9", Millimeters(37), Millimeters(52));

        // ISO 216, B series

        /// <summary>
        /// B0, 1000 × 1414 mm
        /// </summary>
        public static readonly PaperSize B0 = new(10, "B0", Millimeters(1000), Millimeters(1414));

        /// <summary>
        /// B1, 707 × 1000 mm
        /// </summary>
        public static readonly PaperSize B1 = new(11, "B1", Millimeters(707), Millimeters(1000));

        /// <summary>
        /// B2, 500 × 707 mm
        /// </summary>
        public static readonly PaperSize B2 = new(12, "B2", Millimeters(500), Millimeters(707));

        /// <summary>
        /// B3, 353 × 500 mm
        /// </summary>
        public static readonly PaperSize B3 = new(13, "B3", Millimeters(353), Millimeters(500));

        /// <summary>
        /// B4, 250 × 353 mm
        /// </summary>
        public static readonly PaperSize B4 = new(14, "B4", Millimeters(250), Millimeters(353));

        /// <summary>
        /// B5, 176 × 250 mm
        /// </summary>
        public static readonly PaperSize B5 = new(15, "B5", Millimeters(176), Millimeters(250));

        /// <summary>
        /// B6, 125 × 176 mm
        /// </summary>
        public static readonly PaperSize B6 = new(16, "B6", Millimeters(125), Millimeters(176));

        /// <summary>
        /// B7, 88 × 125 mm
        /// </summary>
        public static readonly PaperSize B7 = new(17, "B7", Millimeters(88), Millimeters(125));

        /// <summary>
        /// B8, 62 × 88 mm
        /// </summary>
        public static readonly PaperSize B8 = new(18, "B8", Millimeters(62), Millimeters(88));

        /// <summary>
        /// B9, 44 × 62 mm
        /// </summary>
        public static readonly PaperSize B9 = new(19, "B9", Millimeters(44), Millimeters(62));

        /// <summary>
        /// B10, 31 × 44 mm
        /// </summary>
        public static readonly PaperSize B10 = new(20, "B10", Millimeters(31), Millimeters(44));

        // Envelopes

        /// <summary>
        /// C5 envelope (ISO 269), 162 × 229 mm
        /// </summary>
        public static readonly PaperSize C5E = new(21, "C5E", Millimeters(162), Millimeters(229));

        /// <summary>
        /// US Common #10 envelope, 4.125 × 9.5 in
        /// </summary>
        public static readonly PaperSize Comm10E = new(22, "Comm10E", Inches(4.125), Inches(9.5));

        /// <summary>
        /// DL envelope (ISO 269), 110 × 220 mm
        /// </summary>
        public static readonly PaperSize DLE = new(23, "DLE", Millimeters(110), Millimeters(220));

        // North American papers

        /// <summary>
        /// Executive, 7.25 × 10.5 in
        /// </summary>
        public static readonly PaperSize Executive = new(24, "Executive", Inches(7.25), Inches(10.5));

        /// <summary>
        /// Folio (North American foolscap folio), 8.5 × 13 in
        /// </summary>
        public static readonly PaperSize Folio = new(25, "Folio", Inches(8.5), Inches(13));

        /// <summary>
        /// Ledger (ANSI B in landscape), 17 × 11 in: it is the only size wider than tall
        /// </summary>
        public static readonly PaperSize Ledger = new(26, "Ledger", Inches(17), Inches(11));

        /// <summary>
        /// Legal, 8.5 × 14 in
        /// </summary>
        public static readonly PaperSize Legal = new(27, "Legal", Inches(8.5), Inches(14));

        /// <summary>
        /// Letter (ANSI A), 8.5 × 11 in
        /// </summary>
        public static readonly PaperSize Letter = new(28, "Letter", Inches(8.5), Inches(11));

        /// <summary>
        /// Tabloid (ANSI B), 11 × 17 in
        /// </summary>
        public static readonly PaperSize Tabloid = new(29, "Tabloid", Inches(11), Inches(17));

        #endregion

        #region Properties

        /// <summary>
        /// Identifier of the size
        /// </summary>
        public int    Id     { get; init; }
        /// <summary>
        /// Name of the size, as accepted by the --page-size option (e.g. "A4")
        /// </summary>
        public string Name   { get; init; }
        /// <summary>
        /// Width in portrait orientation, in the unit of the standard
        /// </summary>
        public Length Width  { get; init; }
        /// <summary>
        /// Height in portrait orientation, in the unit of the standard
        /// </summary>
        public Length Height { get; init; }

        /// <summary>
        /// Sizes by identifier
        /// </summary>
        public static IReadOnlyDictionary<int, PaperSize> ValuesDictionary { get; }

        /// <summary>
        /// Available sizes, ordered by identifier
        /// </summary>
        public static IReadOnlyList<PaperSize> Values { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Collects the sizes declared as public static fields
        /// </summary>
        static PaperSize()
        {
            var dictionary = new Dictionary<int, PaperSize>();
            var fields     = typeof(PaperSize).GetFields(BindingFlags.Public | BindingFlags.Static);

            foreach (var field in fields)
            {
                if (field.FieldType == typeof(PaperSize))
                {
                    var value = (PaperSize)field.GetValue(null)!;
                    dictionary[value.Id] = value;
                }
            }

            ValuesDictionary = dictionary;
            Values           = dictionary.Values.OrderBy(value => value.Id).ToList();
        }

        /// <summary>
        /// Creates a size
        /// </summary>
        /// <param name="id">Identifier of the size</param>
        /// <param name="name">Name of the size</param>
        /// <param name="width">Width in portrait orientation</param>
        /// <param name="height">Height in portrait orientation</param>
        private PaperSize(int id, string name, Length width, Length height)
        {
            Id     = id;
            Name   = name;
            Width  = width;
            Height = height;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the size with the given identifier
        /// </summary>
        /// <param name="id">Identifier of the size</param>
        /// <returns>Size with the given identifier</returns>
        /// <exception cref="ArgumentOutOfRangeException">No size has the given identifier</exception>
        public static PaperSize FromId(int id)
            => ValuesDictionary.TryGetValue(id, out var value)
                ? value
                : throw new ArgumentOutOfRangeException(
                    nameof(id), id, string.Format(CultureInfo.CurrentCulture, Messages.PaperSizeIdUnknown, id));

        /// <summary>
        /// Gets the size with the given identifier, if it exists
        /// </summary>
        /// <param name="id">Identifier of the size</param>
        /// <param name="value">Size with the given identifier; null if it does not exist</param>
        /// <returns>True if the size exists</returns>
        public static bool TryFromId(int id, [NotNullWhen(true)] out PaperSize? value)
            => ValuesDictionary.TryGetValue(id, out value);

        /// <summary>
        /// Gets the size with the given name, ignoring case
        /// </summary>
        /// <param name="name">Name of the size (e.g. "A4" or "letter")</param>
        /// <returns>Size with the given name</returns>
        /// <exception cref="ArgumentException">No size has the given name</exception>
        public static PaperSize FromName(string name)
            => TryFromName(name, out var value)
                ? value
                : throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.PaperSizeNameUnknown, name), nameof(name));

        /// <summary>
        /// Gets the size with the given name ignoring case, if it exists
        /// </summary>
        /// <param name="name">Name of the size (e.g. "A4" or "letter")</param>
        /// <param name="value">Size with the given name; null if it does not exist</param>
        /// <returns>True if the size exists</returns>
        public static bool TryFromName(string? name, [NotNullWhen(true)] out PaperSize? value)
        {
            value = Values.FirstOrDefault(size => string.Equals(size.Name, name, StringComparison.OrdinalIgnoreCase));

            return value != null;
        }

        /// <summary>
        /// Converts a size to its identifier
        /// </summary>
        /// <param name="value">Size to convert</param>
        public static implicit operator int(PaperSize value)
            => value.Id;

        /// <summary>
        /// Converts an identifier to its size
        /// </summary>
        /// <param name="id">Identifier of the size</param>
        /// <exception cref="ArgumentOutOfRangeException">No size has the given identifier</exception>
        public static implicit operator PaperSize(int id)
            => FromId(id);

        /// <summary>
        /// Returns the name of the size
        /// </summary>
        /// <returns>Name of the size</returns>
        public override string ToString()
            => Name;

        /// <summary>
        /// Creates a length in millimeters, for the declaration of the sizes
        /// </summary>
        /// <param name="value">Length in millimeters</param>
        /// <returns>Length in millimeters</returns>
        private static Length Millimeters(double value)
            => new(value, LengthUnit.Millimeter);

        /// <summary>
        /// Creates a length in inches, for the declaration of the sizes
        /// </summary>
        /// <param name="value">Length in inches</param>
        /// <returns>Length in inches</returns>
        private static Length Inches(double value)
            => new(value, LengthUnit.Inch);

        #endregion
    }
}
