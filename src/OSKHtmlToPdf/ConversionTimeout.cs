using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf
{
    /// <summary>
    /// Overall timeout of a conversion (loading, waits and printing), distinct from the cancellation requested by the caller
    /// </summary>
    internal static class ConversionTimeout
    {
        #region Methods

        /// <summary>
        /// Runs the operation with a token cancelled by the caller or at the end of the timeout
        /// </summary>
        /// <typeparam name="T">Type of the result</typeparam>
        /// <param name="timeout">Time allowed to the operation; <see cref="Timeout.InfiniteTimeSpan"/> for no limit</param>
        /// <param name="cancellationToken">Cancellation requested by the caller</param>
        /// <param name="operation">Operation, which receives the combined token</param>
        /// <returns>Result of the operation</returns>
        /// <exception cref="ConversionException">The timeout expired (<see cref="ConversionError.Timeout"/>)</exception>
        /// <exception cref="OperationCanceledException">The caller cancelled the operation</exception>
        public static async Task<T> RunAsync<T>(TimeSpan timeout, CancellationToken cancellationToken,
            Func<CancellationToken, Task<T>> operation)
        {
            T result;

            using (var timeoutSource = new CancellationTokenSource())
            using (var combinedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token))
            {
                // CancelAfter accepts at most int.MaxValue milliseconds (about 24 days): a longer timeout means no limit
                if (timeout != Timeout.InfiniteTimeSpan && timeout.TotalMilliseconds <= int.MaxValue)
                {
                    timeoutSource.CancelAfter(timeout);
                }

                try
                {
                    result = await operation(combinedSource.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    throw new ConversionException(ConversionError.Timeout,
                        string.Format(CultureInfo.CurrentCulture, Messages.ErrorTimeout, timeout.TotalSeconds), ex);
                }
            }

            return result;
        }

        #endregion
    }
}
