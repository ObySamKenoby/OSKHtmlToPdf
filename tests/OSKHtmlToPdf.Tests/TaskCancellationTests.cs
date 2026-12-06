using System;
using System.Threading;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests on the cancellation of the wait for tasks that do not accept a token
    /// </summary>
    [TestClass]
    public class TaskCancellationTests
    {
        #region Methods

        /// <summary>
        /// A task completed in time returns its result
        /// </summary>
        [TestMethod]
        public async Task WithCancellationAsync_CompletedTask_ReturnsResult()
        {
            // Arrange
            using (var cancellation = new CancellationTokenSource())
            {
                // Act
                var result = await Task.FromResult(42).WithCancellationAsync(cancellation.Token);

                // Assert
                Assert.AreEqual(42, result);
            }
        }

        /// <summary>
        /// The cancellation stops the wait for a task that never ends
        /// </summary>
        [TestMethod]
        public async Task WithCancellationAsync_TokenCancelled_ThrowsOperationCanceledException()
        {
            // Arrange
            var neverEnding = new TaskCompletionSource<int>();

            using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
            {
                // Act and assert
                await Assert.ThrowsAsync<OperationCanceledException>(
                    () => neverEnding.Task.WithCancellationAsync(cancellation.Token));
            }
        }

        /// <summary>
        /// The error of the task reaches the caller unchanged
        /// </summary>
        [TestMethod]
        public async Task WithCancellationAsync_FaultedTask_ThrowsTaskException()
        {
            // Arrange
            Task faulted = Task.FromException(new InvalidOperationException());

            // Act and assert
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => faulted.WithCancellationAsync(CancellationToken.None));
        }

        #endregion
    }
}
