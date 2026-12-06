using System.Linq;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Search of sequences of bytes, for the checks of the bodies of the requests
    /// </summary>
    internal static class TestBytes
    {
        #region Methods

        /// <summary>
        /// Returns the position of a sequence of bytes in another
        /// </summary>
        /// <param name="data">Bytes where to search</param>
        /// <param name="sequence">Bytes to search</param>
        /// <returns>Position of the first occurrence; -1 if not found</returns>
        public static int IndexOf(byte[] data, byte[] sequence)
        {
            var result = -1;

            for (var start = 0; start <= data.Length - sequence.Length && result < 0; start++)
            {
                if (data.Skip(start).Take(sequence.Length).SequenceEqual(sequence))
                {
                    result = start;
                }
            }

            return result;
        }

        #endregion
    }
}
