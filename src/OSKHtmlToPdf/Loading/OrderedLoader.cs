using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Loads several items together, with at most a given number of loadings at the same time, and delivers their results,
    /// their messages and their errors in the order of the items, as a sequential loading would
    /// </summary>
    /// <remarks>
    /// The loadings start in the order of the items. The messages of each item are held until the items before it are
    /// completed, then forwarded in order; after that, the later messages of the item (for example the console messages of a
    /// loaded page) are forwarded right away. The messages are forwarded one at a time, never from two threads together. The
    /// error of the first item in order stops the loading: the later items are cancelled and waited for, their messages are
    /// not forwarded, and the error reaches the caller unchanged.
    /// </remarks>
    internal static class OrderedLoader
    {
        #region Methods

        /// <summary>
        /// Loads the items with at most <paramref name="limit"/> loadings at the same time and delivers their results in order
        /// </summary>
        /// <typeparam name="TItem">Type of the items</typeparam>
        /// <typeparam name="TResult">Type of the result of a loading</typeparam>
        /// <param name="items">Items to load, in order</param>
        /// <param name="limit">Maximum number of loadings at the same time, at least 1; 1 loads the items in sequence</param>
        /// <param name="load">Loads an item, reporting its messages to the given action, and stops when the token is
        /// cancelled</param>
        /// <param name="completed">Receives the index and the result of each item, in order, after its messages</param>
        /// <param name="report">Receives the messages of the items, in order</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Results of the items, in order</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is lower than 1</exception>
        /// <exception cref="Exception">The error of the first item in order whose loading failed, or of
        /// <paramref name="completed"/></exception>
        /// <exception cref="OperationCanceledException">The loading was cancelled</exception>
        public static async Task<IReadOnlyList<TResult>> LoadAsync<TItem, TResult>(IReadOnlyList<TItem> items, int limit,
            Func<TItem, Action<MessageLevel, string>, CancellationToken, Task<TResult>> load, Action<int, TResult> completed,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            if (limit < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(limit));
            }

            var result        = new List<TResult>();
            var messagesLock  = new object();
            var messages      = items.Select(item => new HeldMessages(report, messagesLock)).ToList();
            var completions   = items
                .Select(item => new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously))
                .ToList();
            var queue         = new WorkQueue(items.Count);

            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                // Each worker takes the next item in order until there are none left: the loadings start in the order of the
                // items, and never more than the limit at the same time
                var workers = Enumerable.Range(0, Math.Min(limit, items.Count))
                    .Select(worker => RunWorkerAsync(items, messages, completions, queue, load, cancellation.Token))
                    .ToList();

                try
                {
                    for (var index = 0; index < items.Count; index++)
                    {
                        TResult loaded;

                        try
                        {
                            loaded = await completions[index].Task.ConfigureAwait(false);
                        }
                        finally
                        {
                            // The messages of a failed item are forwarded before its error, as in a sequential loading
                            messages[index].Forward();
                        }

                        result.Add(loaded);
                        completed(index, loaded);
                    }
                }
                catch (Exception)
                {
                    cancellation.Cancel();
                    await StopWorkersAsync(workers, completions).ConfigureAwait(false);
                    throw;
                }

                await Task.WhenAll(workers).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Loads the items taken in order, one at a time, until there are none left; after the cancellation, and after the
        /// error of an earlier item, the items taken are cancelled without being loaded
        /// </summary>
        /// <typeparam name="TItem">Type of the items</typeparam>
        /// <typeparam name="TResult">Type of the result of a loading</typeparam>
        /// <param name="items">Items to load</param>
        /// <param name="messages">Held messages of each item</param>
        /// <param name="completions">Completion of each item, which receives its result or its error</param>
        /// <param name="queue">Order of the items to load</param>
        /// <param name="load">Loads an item</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Task completed when there are no items left; it never fails: the errors go to the completions</returns>
        private static async Task RunWorkerAsync<TItem, TResult>(IReadOnlyList<TItem> items, IReadOnlyList<HeldMessages> messages,
            IReadOnlyList<TaskCompletionSource<TResult>> completions, WorkQueue queue,
            Func<TItem, Action<MessageLevel, string>, CancellationToken, Task<TResult>> load, CancellationToken cancellationToken)
        {
            var index = queue.TakeNext();

            while (index < items.Count)
            {
                if (cancellationToken.IsCancellationRequested || queue.IsStopped(index))
                {
                    completions[index].TrySetCanceled(cancellationToken);
                }
                else
                {
                    try
                    {
                        var loaded = await load(items[index], messages[index].Report, cancellationToken).ConfigureAwait(false);

                        completions[index].TrySetResult(loaded);
                    }
                    catch (Exception ex)
                    {
                        // The error, cancellation included, reaches the caller unchanged when it awaits the item; the items
                        // after it are not started, while the items before it go on, because an earlier error prevails
                        queue.Stop(index);
                        completions[index].TrySetException(ex);
                    }
                }

                index = queue.TakeNext();
            }
        }

        /// <summary>
        /// Waits for the end of the workers after an error and observes the errors of the items that will not be awaited, so
        /// that they are not reported as unobserved
        /// </summary>
        /// <typeparam name="TResult">Type of the result of a loading</typeparam>
        /// <param name="workers">Workers of the loading, which never fail</param>
        /// <param name="completions">Completion of each item</param>
        /// <returns>Task completed when every worker has ended</returns>
        private static async Task StopWorkersAsync<TResult>(IReadOnlyList<Task> workers,
            IReadOnlyList<TaskCompletionSource<TResult>> completions)
        {
            await Task.WhenAll(workers).ConfigureAwait(false);

            foreach (var completion in completions)
            {
                _ = completion.Task.Exception;
            }
        }

        #endregion

        #region Work queue

        /// <summary>
        /// Order of the items to load, shared by the workers: index of the next item and first item that failed
        /// </summary>
        private sealed class WorkQueue
        {
            #region Fields

            /// <summary>
            /// Index of the last item taken, -1 before the first
            /// </summary>
            private int _lastTaken;

            /// <summary>
            /// Index of the first item that failed, the number of items if none failed
            /// </summary>
            private int _stopIndex;

            #endregion

            #region Constructors

            /// <summary>
            /// Creates the queue of the items to load
            /// </summary>
            /// <param name="itemCount">Number of items</param>
            public WorkQueue(int itemCount)
            {
                _lastTaken = -1;
                _stopIndex = itemCount;
            }

            #endregion

            #region Methods

            /// <summary>
            /// Takes the index of the next item, in order
            /// </summary>
            /// <returns>Index of the item; not lower than the number of items when there are none left</returns>
            public int TakeNext()
                => Interlocked.Increment(ref _lastTaken);

            /// <summary>
            /// Records the failure of an item: the items after the first failed one are not loaded
            /// </summary>
            /// <param name="index">Index of the failed item</param>
            public void Stop(int index)
            {
                var current = Volatile.Read(ref _stopIndex);

                while (index < current)
                {
                    var previous = Interlocked.CompareExchange(ref _stopIndex, index, current);

                    current = previous == current ? index : previous;
                }
            }

            /// <summary>
            /// Tells whether an item comes after a failed item and must not be loaded
            /// </summary>
            /// <param name="index">Index of the item</param>
            /// <returns>True if an earlier item failed</returns>
            public bool IsStopped(int index)
                => index > Volatile.Read(ref _stopIndex);

            #endregion
        }

        #endregion

        #region Held messages

        /// <summary>
        /// Messages of an item, held until they are forwarded in order and then forwarded right away
        /// </summary>
        private sealed class HeldMessages
        {
            #region Fields

            /// <summary>
            /// Receives the forwarded messages
            /// </summary>
            private readonly Action<MessageLevel, string> _report;

            /// <summary>
            /// Lock shared by the messages of all the items: the messages are forwarded one at a time
            /// </summary>
            private readonly object _lock;

            /// <summary>
            /// Messages held until the forwarding
            /// </summary>
            private readonly List<(MessageLevel Level, string Message)> _held;

            /// <summary>
            /// True after the forwarding: the messages are forwarded right away
            /// </summary>
            private bool _forwarded;

            #endregion

            #region Constructors

            /// <summary>
            /// Creates the messages of an item, held until the forwarding
            /// </summary>
            /// <param name="report">Receives the forwarded messages</param>
            /// <param name="messagesLock">Lock shared by the messages of all the items</param>
            public HeldMessages(Action<MessageLevel, string> report, object messagesLock)
            {
                _report    = report;
                _lock      = messagesLock;
                _held      = new List<(MessageLevel Level, string Message)>();
                _forwarded = false;
            }

            #endregion

            #region Methods

            /// <summary>
            /// Receives a message of the item: held before the forwarding, forwarded right away after it
            /// </summary>
            /// <param name="level">Level of the message</param>
            /// <param name="message">Text of the message</param>
            public void Report(MessageLevel level, string message)
            {
                lock (_lock)
                {
                    if (_forwarded)
                    {
                        _report(level, message);
                    }
                    else
                    {
                        _held.Add((level, message));
                    }
                }
            }

            /// <summary>
            /// Forwards the held messages in order; the later messages are forwarded right away
            /// </summary>
            public void Forward()
            {
                lock (_lock)
                {
                    foreach (var (level, message) in _held)
                    {
                        _report(level, message);
                    }

                    _held.Clear();
                    _forwarded = true;
                }
            }

            #endregion
        }

        #endregion
    }
}
