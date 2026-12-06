using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the load options: default values and validation
    /// </summary>
    [TestClass]
    public class LoadOptionsTests
    {
        #region Methods

        /// <summary>
        /// The defaults are those of wkhtmltopdf: 200 ms of delay, no wait for window.status, abort on load errors of the page,
        /// warnings on load errors of the resources
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new LoadOptions();

            // Assert
            Assert.AreEqual(TimeSpan.FromMilliseconds(200), options.JavaScriptDelay);
            Assert.IsNull(options.WindowStatus);
            Assert.IsEmpty(options.RunScripts);
            Assert.IsFalse(options.DebugJavaScript);
            Assert.AreEqual(LoadErrorHandling.Abort, options.ErrorHandling);
            Assert.AreEqual(LoadErrorHandling.Ignore, options.ResourceErrorHandling);
        }

        /// <summary>
        /// A zero delay is valid
        /// </summary>
        [TestMethod]
        public void Validate_ZeroDelay_DoesNotThrow()
        {
            // Arrange
            var options = new LoadOptions();
            options.JavaScriptDelay = TimeSpan.Zero;

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// A negative delay is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NegativeDelay_ThrowsArgumentException()
        {
            // Arrange
            var options = new LoadOptions();
            options.JavaScriptDelay = TimeSpan.FromMilliseconds(-1);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// A null script is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullScript_ThrowsArgumentException()
        {
            // Arrange
            var options = new LoadOptions();
            options.RunScripts.Add(null!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        #endregion
    }
}
