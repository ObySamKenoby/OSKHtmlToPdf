namespace OSKHtmlToPdf.Links
{
    /// <summary>
    /// Destination of a link between objects: an object of the document and, if the link has a fragment, the position marker
    /// of the indicated element in that object
    /// </summary>
    internal sealed class LinkTarget
    {
        #region Properties

        /// <summary>
        /// Index of the object of the destination among the loaded objects
        /// </summary>
        public int  ObjectIndex { get; }
        /// <summary>
        /// Index of the destination in <see cref="ObjectLinks.Destinations"/> of the object, which is also the index of its
        /// position marker; null for the start of the object (link without fragment)
        /// </summary>
        public int? MarkerIndex { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the destination of a link between objects
        /// </summary>
        /// <param name="objectIndex">Index of the object of the destination among the loaded objects</param>
        /// <param name="markerIndex">Index of the destination in the object; null for the start of the object</param>
        public LinkTarget(int objectIndex, int? markerIndex)
        {
            ObjectIndex = objectIndex;
            MarkerIndex = markerIndex;
        }

        #endregion
    }
}
