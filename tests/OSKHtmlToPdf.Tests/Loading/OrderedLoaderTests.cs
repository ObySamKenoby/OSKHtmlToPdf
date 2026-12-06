using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the loading of several items together with results, messages and errors in order
    /// </summary>
    [TestClass]
    public class OrderedLoaderTests
    {
        #region Constants

        /// <summary>
        /// Maximum wait for a step of a test, so a broken loader fails instead of hanging
        /// </summary>
        private const int STEPTIMEOUT = 10000;

        #endregion

        #region Methods

        /// <summary>
        /// With limit 1 the items are loaded one at a time, in order
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_LimitOne_LoadsInSequence()
        {
            // Arrange
            var events  = new List<string>();
            var running = 0;
            var maximum = 0;

            // Act
            var results = await OrderedLoader.LoadAsync(Enumerable.Range(0, 5).ToList(), 1,
                async (item, report, token) =>
                {
                    lock (events)
                    {
                        events.Add("start " + item);
                        maximum = Math.Max(maximum, ++running);
                    }

                    await Task.Delay(10, token);

                    lock (events)
                    {
                        running--;
                    }

                    return item * 10;
                },
                (index, result) => { }, (level, message) => { }, CancellationToken.None);

            // Assert
            Assert.AreEqual(1, maximum);
            CollectionAssert.AreEqual(new[] { "start 0", "start 1", "start 2", "start 3", "start 4" }, events);
            CollectionAssert.AreEqual(new[] { 0, 10, 20, 30, 40 }, results.ToList());
        }

        /// <summary>
        /// The loadings at the same time never exceed the limit, and reach it
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_Limit_NeverExceeded()
        {
            // Arrange
            var running = 0;
            var maximum = 0;
            var sync    = new object();

            // Act
            await OrderedLoader.LoadAsync(Enumerable.Range(0, 12).ToList(), 3,
                async (item, report, token) =>
                {
                    lock (sync)
                    {
                        maximum = Math.Max(maximum, ++running);
                    }

                    await Task.Delay(30, token);

                    lock (sync)
                    {
                        running--;
                    }

                    return item;
                },
                (index, result) => { }, (level, message) => { }, CancellationToken.None);

            // Assert
            Assert.AreEqual(3, maximum);
        }

        /// <summary>
        /// Items completed in reverse order deliver their messages and their results in the order of the items
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_ReverseCompletion_DeliversInOrder()
        {
            // Arrange
            var events = new List<string>();
            var gates  = Enumerable.Range(0, 3).Select(index => new TaskCompletionSource<bool>()).ToList();

            // Act: each item waits for the next one, so the last completes first
            var loading = OrderedLoader.LoadAsync(Enumerable.Range(0, 3).ToList(), 3,
                async (item, report, token) =>
                {
                    report(MessageLevel.Debug, "message " + item);
                    await gates[item].Task;

                    if (item > 0)
                    {
                        gates[item - 1].SetResult(true);
                    }

                    return item;
                },
                (index, result) => events.Add("completed " + index + " " + result),
                (level, message) => events.Add(message), CancellationToken.None);

            gates[2].SetResult(true);
            await loading.WithTimeoutAsync(STEPTIMEOUT);

            // Assert
            CollectionAssert.AreEqual(new[]
            {
                "message 0", "completed 0 0", "message 1", "completed 1 1", "message 2", "completed 2 2",
            }, events);
        }

        /// <summary>
        /// The messages of an item are held until the items before it are completed; after that, its later messages are
        /// forwarded right away
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_LaterItemMessages_HeldUntilEarlierCompleted()
        {
            // Arrange
            var messages     = new List<string>();
            var firstGate    = new TaskCompletionSource<bool>();
            var secondReport = new TaskCompletionSource<Action<MessageLevel, string>>();

            // Act
            var loading = OrderedLoader.LoadAsync(Enumerable.Range(0, 2).ToList(), 2,
                async (item, report, token) =>
                {
                    if (item == 0)
                    {
                        await firstGate.Task;
                        report(MessageLevel.Debug, "first");
                    }
                    else
                    {
                        report(MessageLevel.Debug, "second");
                        secondReport.SetResult(report);
                    }

                    return item;
                },
                (index, result) => { },
                (level, message) => { lock (messages) { messages.Add(message); } }, CancellationToken.None);

            var report = await secondReport.Task.WithTimeoutAsync(STEPTIMEOUT);
            var heldCount = messages.Count;

            firstGate.SetResult(true);
            await loading.WithTimeoutAsync(STEPTIMEOUT);
            report(MessageLevel.Warning, "console");

            // Assert
            Assert.AreEqual(0, heldCount);
            CollectionAssert.AreEqual(new[] { "first", "second", "console" }, messages);
        }

        /// <summary>
        /// The error of the first item in order reaches the caller, also when a later item fails before it
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_LaterItemFailsFirst_ThrowsErrorOfFirstInOrder()
        {
            // Arrange
            var firstGate = new TaskCompletionSource<bool>();
            var laterFailed = new TaskCompletionSource<bool>();

            // Act
            var loading = OrderedLoader.LoadAsync(Enumerable.Range(0, 3).ToList(), 3,
                async (item, report, token) =>
                {
                    if (item == 1)
                    {
                        await firstGate.Task;
                        throw new InvalidOperationException("first in order");
                    }

                    if (item == 2)
                    {
                        laterFailed.SetResult(true);
                        throw new InvalidOperationException("later");
                    }

                    return item;
                },
                (index, result) => { }, (level, message) => { }, CancellationToken.None);

            await laterFailed.Task.WithTimeoutAsync(STEPTIMEOUT);
            firstGate.SetResult(true);

            // Assert
            var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => loading.WithTimeoutAsync(STEPTIMEOUT));
            Assert.AreEqual("first in order", exception.Message);
        }

        /// <summary>
        /// After an error the later items are cancelled and waited for, the items not started are not loaded, and only the
        /// messages of the items up to the failed one are forwarded
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_Failure_CancelsAndAwaitsLaterItems()
        {
            // Arrange
            var messages       = new List<string>();
            var started        = new List<int>();
            var secondStarted  = new TaskCompletionSource<bool>();
            var secondFinished = false;

            // Act
            var loading = OrderedLoader.LoadAsync(Enumerable.Range(0, 4).ToList(), 2,
                async (item, report, token) =>
                {
                    lock (started)
                    {
                        started.Add(item);
                    }

                    report(MessageLevel.Debug, "message " + item);

                    if (item == 0)
                    {
                        await secondStarted.Task;
                        throw new InvalidOperationException("abort");
                    }

                    secondStarted.TrySetResult(true);

                    try
                    {
                        await Task.Delay(Timeout.Infinite, token);
                    }
                    finally
                    {
                        secondFinished = true;
                    }

                    return item;
                },
                (index, result) => { }, (level, message) => messages.Add(message), CancellationToken.None);

            // Assert
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => loading.WithTimeoutAsync(STEPTIMEOUT));
            Assert.IsTrue(secondFinished);
            CollectionAssert.AreEqual(new[] { 0, 1 }, started);
            CollectionAssert.AreEqual(new[] { "message 0" }, messages);
        }

        /// <summary>
        /// The cancellation of the caller stops the loading with <see cref="OperationCanceledException"/>
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_Cancelled_ThrowsOperationCanceledException()
        {
            // Arrange
            using (var cancellation = new CancellationTokenSource())
            {
                // Act
                var loading = OrderedLoader.LoadAsync(Enumerable.Range(0, 4).ToList(), 2,
                    async (item, report, token) =>
                    {
                        await Task.Delay(Timeout.Infinite, token);

                        return item;
                    },
                    (index, result) => { }, (level, message) => { }, cancellation.Token);

                cancellation.Cancel();

                // Assert
                await Assert.ThrowsAsync<OperationCanceledException>(() => loading.WithTimeoutAsync(STEPTIMEOUT));
            }
        }

        /// <summary>
        /// The error of the action that receives the results stops the loading and reaches the caller
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_CompletedFails_ThrowsItsError()
        {
            // Act and assert
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => OrderedLoader.LoadAsync(
                Enumerable.Range(0, 3).ToList(), 2, (item, report, token) => Task.FromResult(item),
                (index, result) => throw new InvalidOperationException(), (level, message) => { },
                CancellationToken.None).WithTimeoutAsync(STEPTIMEOUT));
        }

        /// <summary>
        /// Without items nothing is loaded
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_NoItems_ReturnsEmpty()
        {
            // Act
            var results = await OrderedLoader.LoadAsync(new List<int>(), 4, (item, report, token) => Task.FromResult(item),
                (index, result) => { }, (level, message) => { }, CancellationToken.None);

            // Assert
            Assert.AreEqual(0, results.Count);
        }

        /// <summary>
        /// A limit lower than 1 is rejected
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_LimitZero_ThrowsArgumentOutOfRangeException()
        {
            // Act and assert
            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => OrderedLoader.LoadAsync(
                new List<int> { 1 }, 0, (item, report, token) => Task.FromResult(item), (index, result) => { },
                (level, message) => { }, CancellationToken.None));
        }

        #endregion
    }

    /// <summary>
    /// Wait of the tasks of the tests with a maximum time
    /// </summary>
    internal static class OrderedLoaderTestExtensions
    {
        #region Methods

        /// <summary>
        /// Waits for a task at most for the given time
        /// </summary>
        /// <typeparam name="T">Type of the result</typeparam>
        /// <param name="task">Task to wait for</param>
        /// <param name="timeout">Maximum wait in milliseconds</param>
        /// <returns>Result of the task</returns>
        /// <exception cref="TimeoutException">The task did not end in time</exception>
        public static async Task<T> WithTimeoutAsync<T>(this Task<T> task, int timeout)
        {
            if (await Task.WhenAny(task, Task.Delay(timeout)) != task)
            {
                throw new TimeoutException();
            }

            return await task;
        }

        #endregion
    }
}
