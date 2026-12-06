using System.Threading;
using System.Threading.Tasks;

namespace OSKHtmlToPdf
{
    /// <summary>
    /// Cancellation of the operations of PuppeteerSharp, which do not accept a <see cref="CancellationToken"/>
    /// </summary>
    internal static class TaskCancellation
    {
        #region Methods

        /// <summary>
        /// Waits for the task, or stops waiting when the token is cancelled; the abandoned task ends when the caller closes the
        /// browser context, and its error is observed so that it is not reported as unobserved
        /// </summary>
        /// <typeparam name="T">Type of the result</typeparam>
        /// <param name="task">Task to wait for</param>
        /// <param name="cancellationToken">Stops the wait</param>
        /// <returns>Result of the task</returns>
        /// <exception cref="System.OperationCanceledException">The token was cancelled before the end of the task</exception>
        public static async Task<T> WithCancellationAsync<T>(this Task<T> task, CancellationToken cancellationToken)
        {
            await WaitAsync(task, cancellationToken).ConfigureAwait(false);

            return await task.ConfigureAwait(false);
        }

        /// <inheritdoc cref="WithCancellationAsync{T}(Task{T}, CancellationToken)"/>
        public static async Task WithCancellationAsync(this Task task, CancellationToken cancellationToken)
        {
            await WaitAsync(task, cancellationToken).ConfigureAwait(false);
            await task.ConfigureAwait(false);
        }

        /// <summary>
        /// Waits for the end of the task or for the cancellation of the token, whichever comes first
        /// </summary>
        /// <param name="task">Task to wait for</param>
        /// <param name="cancellationToken">Stops the wait</param>
        /// <returns>Task completed when the task ends</returns>
        /// <exception cref="System.OperationCanceledException">The token was cancelled before the end of the task</exception>
        private static async Task WaitAsync(Task task, CancellationToken cancellationToken)
        {
            if (!task.IsCompleted && cancellationToken.CanBeCanceled)
            {
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
                {
                    var first = await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false);

                    if (first != task)
                    {
                        _ = task.ContinueWith(
                            abandoned => _ = abandoned.Exception, CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        #endregion
    }
}
