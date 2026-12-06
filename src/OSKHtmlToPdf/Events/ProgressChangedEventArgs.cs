using System;

namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Data of the progress of a conversion within a phase: number of objects completed out of the total
    /// </summary>
    public class ProgressChangedEventArgs : EventArgs
    {
        #region Properties

        /// <summary>
        /// Current phase of the conversion
        /// </summary>
        public ConversionPhase Phase { get; }

        /// <summary>
        /// Number of objects completed in the current phase
        /// </summary>
        public int CompletedObjects { get; }

        /// <summary>
        /// Number of objects to process in the current phase
        /// </summary>
        public int TotalObjects { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the data of the progress of a phase
        /// </summary>
        /// <param name="phase">Current phase of the conversion</param>
        /// <param name="completedObjects">Number of objects completed in the current phase</param>
        /// <param name="totalObjects">Number of objects to process in the current phase</param>
        public ProgressChangedEventArgs(ConversionPhase phase, int completedObjects, int totalObjects)
        {
            Phase            = phase;
            CompletedObjects = completedObjects;
            TotalObjects     = totalObjects;
        }

        #endregion
    }
}
