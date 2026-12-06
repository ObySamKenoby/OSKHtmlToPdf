namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Heading read from a page for the outline: level of its tag, rendered text and index of its position marker
    /// </summary>
    /// <remarks>
    /// The script of the markers returns the headings <c>h1</c>-<c>h6</c> of the main document in the order of the document;
    /// <see cref="OutlineBuilder"/> discards the headings without text and those whose marker has no annotation in the printed
    /// PDF (hidden headings).
    /// </remarks>
    internal sealed class OutlineHeading
    {
        #region Properties

        /// <summary>
        /// Level of the heading: the number of its tag, 1 for <c>h1</c>
        /// </summary>
        public int    Level       { get; }
        /// <summary>
        /// Rendered text of the heading, with the white space reduced to single spaces and trimmed; empty for a heading without
        /// text
        /// </summary>
        public string Text        { get; }
        /// <summary>
        /// Index of the position marker of the heading in its object; null for a heading without marker, placed at the start of
        /// the object (the entry of a table of contents, or the headings read only to measure the headers)
        /// </summary>
        public int?   MarkerIndex { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a heading
        /// </summary>
        /// <param name="level">Level of the heading: the number of its tag</param>
        /// <param name="text">Rendered text of the heading; empty for a heading without text</param>
        /// <param name="markerIndex">Index of the position marker in the object; null for a heading at the start of the
        /// object</param>
        public OutlineHeading(int level, string text, int? markerIndex)
        {
            Level       = level;
            Text        = text;
            MarkerIndex = markerIndex;
        }

        #endregion
    }
}
