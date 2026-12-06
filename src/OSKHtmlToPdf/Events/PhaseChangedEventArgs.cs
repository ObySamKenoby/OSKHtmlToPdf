using System;

namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Data of the start of a new phase of a conversion
    /// </summary>
    public class PhaseChangedEventArgs : EventArgs
    {
        #region Properties

        /// <summary>
        /// Phase that has just started
        /// </summary>
        public ConversionPhase Phase { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the data of the start of a phase
        /// </summary>
        /// <param name="phase">Phase that has just started</param>
        public PhaseChangedEventArgs(ConversionPhase phase)
        {
            Phase = phase;
        }

        #endregion
    }
}
