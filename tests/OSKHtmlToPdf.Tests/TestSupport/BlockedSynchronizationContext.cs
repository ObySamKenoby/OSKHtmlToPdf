using System;
using System.Threading;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Synchronization context of a user interface thread blocked in a synchronous wait: the posted callbacks are counted and
    /// never run, so code that resumes on the context of the caller never completes
    /// </summary>
    internal sealed class BlockedSynchronizationContext : SynchronizationContext
    {
        #region Fields

        private int _postCount;

        #endregion

        #region Properties

        /// <summary>
        /// Number of callbacks posted to the context
        /// </summary>
        public int PostCount => Volatile.Read(ref _postCount);

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the context with no callbacks posted
        /// </summary>
        public BlockedSynchronizationContext()
        {
            _postCount = 0;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Counts the callback without running it, as a thread blocked in a synchronous wait
        /// </summary>
        /// <param name="d">Callback</param>
        /// <param name="state">State of the callback</param>
        public override void Post(SendOrPostCallback d, object? state)
            => Interlocked.Increment(ref _postCount);

        /// <summary>
        /// A synchronous call to a blocked thread would never return
        /// </summary>
        /// <param name="d">Callback</param>
        /// <param name="state">State of the callback</param>
        /// <exception cref="InvalidOperationException">Always</exception>
        public override void Send(SendOrPostCallback d, object? state)
            => throw new InvalidOperationException("Synchronous call to a blocked thread.");

        /// <summary>
        /// Returns the same context, so that the copies count the callbacks together
        /// </summary>
        /// <returns>This context</returns>
        public override SynchronizationContext CreateCopy()
            => this;

        #endregion
    }
}
