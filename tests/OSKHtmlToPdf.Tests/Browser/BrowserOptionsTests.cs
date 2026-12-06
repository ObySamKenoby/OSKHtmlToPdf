using System;
using System.Threading;
using OSKHtmlToPdf.Browser;

namespace OSKHtmlToPdf.Tests.Browser
{
    /// <summary>
    /// Tests on the browser options: default values and validation
    /// </summary>
    [TestClass]
    public class BrowserOptionsTests
    {
        #region Methods

        /// <summary>
        /// The defaults are automatic search, sandbox active, access to the local network blocked, no additional arguments and
        /// 30 s of launch timeout
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new BrowserOptions();

            // Assert
            Assert.IsNull(options.ExecutablePath);
            Assert.IsTrue(options.Sandbox);
            Assert.IsFalse(options.AllowLocalNetworkAccess);
            Assert.IsEmpty(options.Arguments);
            Assert.AreEqual(TimeSpan.FromSeconds(30), options.LaunchTimeout);
        }

        /// <summary>
        /// A launch timeout that is not greater than zero is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(-1000)]
        public void Validate_NotPositiveLaunchTimeout_ThrowsArgumentException(int milliseconds)
        {
            // Arrange
            var options = new BrowserOptions();
            options.LaunchTimeout = TimeSpan.FromMilliseconds(milliseconds);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// An infinite launch timeout disables the limit
        /// </summary>
        [TestMethod]
        public void Validate_InfiniteLaunchTimeout_DoesNotThrow()
        {
            // Arrange
            var options = new BrowserOptions();
            options.LaunchTimeout = Timeout.InfiniteTimeSpan;

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// A null argument is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullArgument_ThrowsArgumentException()
        {
            // Arrange
            var options = new BrowserOptions();
            options.Arguments.Add(null!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        #endregion
    }
}
