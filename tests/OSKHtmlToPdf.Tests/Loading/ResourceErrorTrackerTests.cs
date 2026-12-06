using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the recording of the errors of the resources, without browser: types of resources tracked, error statuses,
    /// network errors, main navigation, request with more errors, URL repeated and user style sheet
    /// </summary>
    [TestClass]
    public class ResourceErrorTrackerTests
    {
        #region Constants

        private const string IMAGEURL      = "https://example.com/image.png";
        private const string STYLESHEETURL = "https://example.com/style.css";

        #endregion

        #region Methods

        /// <summary>
        /// The resources of the printed page are tracked
        /// </summary>
        /// <param name="resourceType">Type of the resource</param>
        [TestMethod]
        [DataRow(ResourceType.Document)]
        [DataRow(ResourceType.StyleSheet)]
        [DataRow(ResourceType.Script)]
        [DataRow(ResourceType.Image)]
        [DataRow(ResourceType.Img)]
        [DataRow(ResourceType.ImageSet)]
        [DataRow(ResourceType.Media)]
        [DataRow(ResourceType.Font)]
        [DataRow(ResourceType.TextTrack)]
        public void IsTrackedType_PrintedResource_ReturnsTrue(ResourceType resourceType)
        {
            // Act
            var tracked = ResourceErrorTracker.IsTrackedType(resourceType);

            // Assert
            Assert.IsTrue(tracked);
        }

        /// <summary>
        /// The requests of the scripts, the manifests and the other types, among which the prefetches, are not tracked
        /// </summary>
        /// <param name="resourceType">Type of the resource</param>
        [TestMethod]
        [DataRow(ResourceType.Xhr)]
        [DataRow(ResourceType.Fetch)]
        [DataRow(ResourceType.EventSource)]
        [DataRow(ResourceType.WebSocket)]
        [DataRow(ResourceType.Ping)]
        [DataRow(ResourceType.Beacon)]
        [DataRow(ResourceType.Manifest)]
        [DataRow(ResourceType.Other)]
        [DataRow(ResourceType.Unknown)]
        public void IsTrackedType_RequestOfScriptsOrOther_ReturnsFalse(ResourceType resourceType)
        {
            // Act
            var tracked = ResourceErrorTracker.IsTrackedType(resourceType);

            // Assert
            Assert.IsFalse(tracked);
        }

        /// <summary>
        /// An error status is recorded with the HTTP status as cause; a status below 400 is not an error
        /// </summary>
        [TestMethod]
        public void RecordResponse_Status_RecordsOnlyErrors()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);

            // Act
            tracker.RecordResponse("1", STYLESHEETURL, ResourceType.StyleSheet, false, 200);
            tracker.RecordResponse("2", "https://example.com/moved.png", ResourceType.Image, false, 302);
            tracker.RecordResponse("3", IMAGEURL, ResourceType.Image, false, 404);
            var errors = tracker.Stop();

            // Assert
            Assert.HasCount(1, errors);
            Assert.AreEqual(IMAGEURL, errors[0].Url);
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, 404), errors[0].Cause);
        }

        /// <summary>
        /// A network error is recorded with the network error code as cause; a cancelled request is not an error
        /// </summary>
        [TestMethod]
        public void RecordFailure_NetworkError_RecordsAllButCancelled()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);

            // Act
            tracker.RecordFailure("1", STYLESHEETURL, ResourceType.StyleSheet, false, "net::ERR_ABORTED");
            tracker.RecordFailure("2", IMAGEURL, ResourceType.Image, false, "net::ERR_NAME_NOT_RESOLVED");
            var errors = tracker.Stop();

            // Assert
            Assert.HasCount(1, errors);
            Assert.AreEqual(IMAGEURL, errors[0].Url);
            Assert.AreEqual("net::ERR_NAME_NOT_RESOLVED", errors[0].Cause);
        }

        /// <summary>
        /// The main navigation, handled by the load error handling of the document, and the types not tracked are not recorded
        /// </summary>
        [TestMethod]
        public void Record_MainNavigationOrTypeNotTracked_RecordsNothing()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);

            // Act
            tracker.RecordResponse("1", "https://example.com/", ResourceType.Document, true, 404);
            tracker.RecordFailure("2", "https://example.com/other.html", ResourceType.Document, true, "net::ERR_CONNECTION_REFUSED");
            tracker.RecordResponse("3", "https://example.com/data.json", ResourceType.Fetch, false, 500);
            var errors = tracker.Stop();

            // Assert
            Assert.IsEmpty(errors);
        }

        /// <summary>
        /// Only the first error of a request is kept: Chromium follows the error status of some resources with a network error
        /// </summary>
        [TestMethod]
        public void Record_MoreErrorsOfSameRequest_KeepsFirst()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);

            // Act
            tracker.RecordResponse("1", STYLESHEETURL, ResourceType.StyleSheet, false, 404);
            tracker.RecordFailure("1", STYLESHEETURL, ResourceType.StyleSheet, false, "net::ERR_FAILED");
            var errors = tracker.Stop();

            // Assert
            Assert.HasCount(1, errors);
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, 404), errors[0].Cause);
        }

        /// <summary>
        /// A URL that fails in more requests is returned once, in the order of its first error
        /// </summary>
        [TestMethod]
        public void Stop_SameUrlInMoreRequests_ReturnsUrlOnce()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);

            // Act
            tracker.RecordResponse("1", IMAGEURL, ResourceType.Image, false, 404);
            tracker.RecordResponse("2", STYLESHEETURL, ResourceType.StyleSheet, false, 500);
            tracker.RecordResponse("3", IMAGEURL, ResourceType.Image, false, 404);
            var errors = tracker.Stop();

            // Assert
            CollectionAssert.AreEqual(new[] { IMAGEURL, STYLESHEETURL }, errors.Select(error => error.Url).ToArray());
        }

        /// <summary>
        /// The errors after the end of the tracking are not recorded
        /// </summary>
        [TestMethod]
        public void Record_AfterStop_RecordsNothing()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(null);
            tracker.Stop();

            // Act
            tracker.RecordResponse("1", IMAGEURL, ResourceType.Image, false, 404);
            var errors = tracker.Stop();

            // Assert
            Assert.IsEmpty(errors);
        }

        /// <summary>
        /// The user style sheet, which has its own warning, is not recorded
        /// </summary>
        [TestMethod]
        public void Record_ExcludedUrl_RecordsNothing()
        {
            // Arrange
            var tracker = new ResourceErrorTracker(STYLESHEETURL);

            // Act
            tracker.RecordResponse("1", STYLESHEETURL, ResourceType.StyleSheet, false, 404);
            var errors = tracker.Stop();

            // Assert
            Assert.IsEmpty(errors);
        }

        #endregion
    }
}
