using System;
using System.Threading;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests on the overall timeout of a conversion, distinct from the cancellation of the caller
    /// </summary>
    [TestClass]
    public class ConversionTimeoutTests
    {
        #region Constants

        private const int SHORTTIMEOUTMILLISECONDS = 100;

        #endregion

        #region Methods

        /// <summary>
        /// An operation that ends in time returns its result
        /// </summary>
        [TestMethod]
        public async Task RunAsync_CompletedInTime_ReturnsResult()
        {
            // Act
            var result = await ConversionTimeout.RunAsync(TimeSpan.FromSeconds(10), CancellationToken.None, token => Task.FromResult(7));

            // Assert
            Assert.AreEqual(7, result);
        }

        /// <summary>
        /// An infinite timeout does not cancel the operation
        /// </summary>
        [TestMethod]
        public async Task RunAsync_InfiniteTimeout_ReturnsResult()
        {
            // Act
            var result = await ConversionTimeout.RunAsync(Timeout.InfiniteTimeSpan, CancellationToken.None, async token =>
            {
                await Task.Delay(SHORTTIMEOUTMILLISECONDS, token);
                return 7;
            });

            // Assert
            Assert.AreEqual(7, result);
        }

        /// <summary>
        /// At the end of the timeout the operation is cancelled and the error is a timeout
        /// </summary>
        [TestMethod]
        public async Task RunAsync_TimeoutExpired_ThrowsTimeout()
        {
            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConversionTimeout.RunAsync(
                TimeSpan.FromMilliseconds(SHORTTIMEOUTMILLISECONDS), CancellationToken.None, WaitForeverAsync));

            // Assert
            Assert.AreEqual(ConversionError.Timeout, exception.Error);
        }

        /// <summary>
        /// The cancellation of the caller is not a timeout
        /// </summary>
        [TestMethod]
        public async Task RunAsync_CallerCancelled_ThrowsOperationCanceledException()
        {
            // Arrange
            using (var cancellation = new CancellationTokenSource(SHORTTIMEOUTMILLISECONDS))
            {
                // Act and assert
                await Assert.ThrowsAsync<OperationCanceledException>(
                    () => ConversionTimeout.RunAsync(TimeSpan.FromSeconds(10), cancellation.Token, WaitForeverAsync));
            }
        }

        #region Helper methods

        /// <summary>
        /// Operation that ends only when cancelled
        /// </summary>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Never a result</returns>
        private static async Task<int> WaitForeverAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);

            return 0;
        }

        #endregion

        #endregion
    }
}
