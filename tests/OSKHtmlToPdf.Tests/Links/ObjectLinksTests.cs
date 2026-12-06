using System;
using System.Linq;
using OSKHtmlToPdf.Links;

namespace OSKHtmlToPdf.Tests.Links
{
    /// <summary>
    /// Tests of the links between objects: comparison of the URLs of the links with those of the objects, destinations that
    /// need a marker and search of the destination of the URI of a printed link
    /// </summary>
    [TestClass]
    public class ObjectLinksTests
    {
        #region Constants

        private const string FIRSTURL  = "https://example.com/first.html";
        private const string SECONDURL = "https://example.com/second.html";
        private const string THIRDURL  = "https://example.com/third.html";
        private const string OTHERURL  = "https://example.org/";
        private const string HEADERURL = "https://example.com/header.html";
        private const string FOOTERURL = "https://example.com/footer.html";

        #endregion

        #region Methods

        #region Resolve

        /// <summary>
        /// A link with a fragment to another object points to a destination of that object, which needs a marker
        /// </summary>
        [TestMethod]
        public void Resolve_LinkWithFragmentToOtherObject_AddsDestinationToObject()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { SECONDURL + "#heading" }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsTrue(result[0].TryGetTarget(SECONDURL + "#heading", out var target));
            Assert.AreEqual(1, target.ObjectIndex);
            Assert.AreEqual(0, target.MarkerIndex);
            CollectionAssert.AreEqual(new[] { "heading" }, result[1].Destinations.ToArray());
            Assert.IsEmpty(result[0].Destinations);
        }

        /// <summary>
        /// A link to another object without fragment, or with an empty fragment, points to the start of the object, without
        /// marker
        /// </summary>
        [TestMethod]
        [DataRow(SECONDURL)]
        [DataRow(SECONDURL + "#")]
        public void Resolve_LinkWithoutFragmentToOtherObject_PointsToStartOfObject(string link)
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { link }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsTrue(result[0].TryGetTarget(link, out var target));
            Assert.AreEqual(1, target.ObjectIndex);
            Assert.IsNull(target.MarkerIndex);
            Assert.IsEmpty(result[1].Destinations);
        }

        /// <summary>
        /// A link of an object to its own element is left to the browser, also when another object has the same URL; a link
        /// to itself without fragment points to its start
        /// </summary>
        [TestMethod]
        public void Resolve_LinksToItself_LeavesElementsToBrowser()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { FIRSTURL + "#heading", FIRSTURL }),
                new ScannedObject(new[] { FIRSTURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsFalse(result[0].TryGetTarget(FIRSTURL + "#heading", out _));
            Assert.IsTrue(result[0].TryGetTarget(FIRSTURL, out var target));
            Assert.AreEqual(0, target.ObjectIndex);
            Assert.IsNull(target.MarkerIndex);
            Assert.AreEqual(1, result[0].LinkCount);
            Assert.IsEmpty(result[0].Destinations);
            Assert.IsEmpty(result[1].Destinations);
        }

        /// <summary>
        /// A link to a URL that is not an object of the document is not a link between objects
        /// </summary>
        [TestMethod]
        public void Resolve_LinkToOtherUrl_IsNotLinkBetweenObjects()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { OTHERURL, THIRDURL + "#heading", "mailto:someone@example.com" }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.AreEqual(0, result[0].LinkCount);
            Assert.IsFalse(result[0].TryGetTarget(OTHERURL, out _));
            Assert.IsEmpty(result[1].Destinations);
        }

        /// <summary>
        /// The links of several objects to the same destination share its marker; different destinations get their own
        /// marker in order
        /// </summary>
        [TestMethod]
        public void Resolve_SameDestinationFromTwoObjects_SharesMarker()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { THIRDURL + "#a", THIRDURL + "#b" }),
                new ScannedObject(new[] { SECONDURL }, new[] { THIRDURL + "#b" }),
                new ScannedObject(new[] { THIRDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsTrue(result[1].TryGetTarget(THIRDURL + "#b", out var target));
            Assert.AreEqual(1, target.MarkerIndex);
            CollectionAssert.AreEqual(new[] { "a", "b" }, result[2].Destinations.ToArray());
        }

        /// <summary>
        /// With several other objects with the same URL, the first one is the destination
        /// </summary>
        [TestMethod]
        public void Resolve_ObjectsWithSameUrl_PointsToFirstOtherObject()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, Array.Empty<string>()),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
                new ScannedObject(new[] { THIRDURL }, new[] { SECONDURL + "#a" }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsTrue(result[2].TryGetTarget(SECONDURL + "#a", out var target));
            Assert.AreEqual(1, target.ObjectIndex);
            Assert.HasCount(1, result[1].Destinations);
            Assert.IsEmpty(result[3].Destinations);
        }

        /// <summary>
        /// A link to the URL of an object after a redirection points to that object
        /// </summary>
        [TestMethod]
        public void Resolve_LinkToRedirectedUrl_PointsToObject()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { SECONDURL + "#a" }),
                new ScannedObject(new[] { THIRDURL, SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.IsTrue(result[0].TryGetTarget(SECONDURL + "#a", out var target));
            Assert.AreEqual(1, target.ObjectIndex);
        }

        /// <summary>
        /// After the removal of an object that is not a destination (a table of contents), the links to the objects after it
        /// point to their new position, the others stay unchanged
        /// </summary>
        [TestMethod]
        public void RemoveObject_ObjectBetweenDestinations_MovesFollowingDestinations()
        {
            // Arrange: the second object is a table of contents, without URL
            var links = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { FIRSTURL, THIRDURL + "#end" }),
                new ScannedObject(Array.Empty<string>(), Array.Empty<string>()),
                new ScannedObject(new[] { THIRDURL }, new[] { FIRSTURL + "#top" }),
            });

            // Act
            links[0].RemoveObject(1);
            links[2].RemoveObject(1);

            // Assert
            Assert.IsTrue(links[0].TryGetTarget(FIRSTURL, out var itself));
            Assert.IsTrue(links[0].TryGetTarget(THIRDURL + "#end", out var third));
            Assert.IsTrue(links[2].TryGetTarget(FIRSTURL + "#top", out var first));
            Assert.AreEqual(0, itself.ObjectIndex);
            Assert.AreEqual(1, third.ObjectIndex);
            Assert.AreEqual(0, third.MarkerIndex);
            Assert.AreEqual(0, first.ObjectIndex);
        }

        #endregion

        #region Headers and footers

        /// <summary>
        /// A link of a header to an element of its own object is in another document: it needs a marker, also when the page
        /// has a link to the same element, which is left to the browser
        /// </summary>
        [TestMethod]
        public void Resolve_HeaderLinkToElementOfOwnObject_AddsMarker()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { FIRSTURL + "#heading" },
                    new[] { new ScannedObject(new[] { HEADERURL }, new[] { FIRSTURL + "#heading" }) }),
            });

            // Assert
            Assert.IsTrue(result[0].TryGetTarget(FIRSTURL + "#heading", out var target));
            Assert.AreEqual(0, target.ObjectIndex);
            Assert.AreEqual(0, target.MarkerIndex);
            CollectionAssert.AreEqual(new[] { "heading" }, result[0].Destinations.ToArray());
        }

        /// <summary>
        /// The links of the header and of the footer to the other objects join the links of their object, after the links of
        /// the page: the first link with the same key prevails and the destinations share their marker
        /// </summary>
        [TestMethod]
        public void Resolve_HeaderAndFooterLinksToOtherObject_JoinLinksOfObject()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { SECONDURL + "#b" }, new[]
                {
                    new ScannedObject(new[] { HEADERURL }, new[] { SECONDURL, SECONDURL + "#a" }),
                    new ScannedObject(new[] { FOOTERURL }, new[] { SECONDURL + "#b", OTHERURL }),
                }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.AreEqual(3, result[0].LinkCount);
            Assert.IsTrue(result[0].TryGetTarget(SECONDURL, out var start));
            Assert.IsNull(start.MarkerIndex);
            Assert.IsTrue(result[0].TryGetTarget(SECONDURL + "#a", out var target));
            Assert.AreEqual(1, target.ObjectIndex);
            Assert.AreEqual(1, target.MarkerIndex);
            CollectionAssert.AreEqual(new[] { "b", "a" }, result[1].Destinations.ToArray());
            Assert.IsFalse(result[0].TryGetTarget(OTHERURL, out _));
        }

        /// <summary>
        /// The links of a header to its own elements are internal links of the strips, without destination in the document:
        /// they are left out; a link to the document of the header from a page is not a link between objects, because the
        /// headers are not destinations
        /// </summary>
        [TestMethod]
        public void Resolve_LinksToHeaderDocument_AreNotLinksBetweenObjects()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { HEADERURL + "#top", HEADERURL },
                    new[] { new ScannedObject(new[] { HEADERURL }, new[] { HEADERURL + "#top", HEADERURL }) }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.AreEqual(0, result[0].LinkCount);
            Assert.IsEmpty(result[0].Destinations);
            Assert.IsEmpty(result[1].Destinations);
        }

        /// <summary>
        /// A header whose document is the document of an object: its links to its own elements are internal links of the
        /// strips and are left out, while a link to its URL without fragment points to the start of the object
        /// </summary>
        [TestMethod]
        public void Resolve_HeaderWithUrlOfObject_LeavesOutOwnElements()
        {
            // Act
            var result = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, Array.Empty<string>(),
                    new[] { new ScannedObject(new[] { SECONDURL }, new[] { SECONDURL + "#a", SECONDURL }) }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Assert
            Assert.AreEqual(1, result[0].LinkCount);
            Assert.IsTrue(result[0].TryGetTarget(SECONDURL, out var target));
            Assert.AreEqual(1, target.ObjectIndex);
            Assert.IsEmpty(result[1].Destinations);
        }

        #endregion

        #region URLs

        /// <summary>
        /// The URLs of documents and links are compared with the percent-encoded characters decoded, so the URL of a local
        /// file with spaces and accented letters matches the URL written by the browser, also in the fragment; the fragment
        /// of the destination stays as written in the link
        /// </summary>
        [TestMethod]
        public void TryGetTarget_UrlEncodedDifferently_FindsTarget()
        {
            // Arrange
            var documentUrl = "file:///C:/Pages/a%20b/citt%C3%A0.html";
            var link        = documentUrl + "#perch%C3%A9%20no";
            var links       = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { link }),
                new ScannedObject(new[] { "file:///C:/Pages/a b/città.html" }, Array.Empty<string>()),
            });

            // Act
            var result = links[0].TryGetTarget("file:///C:/Pages/a b/città.html#perché no", out var target);

            // Assert
            Assert.IsTrue(result);
            Assert.AreEqual(1, target!.ObjectIndex);
            CollectionAssert.AreEqual(new[] { "perch%C3%A9%20no" }, links[1].Destinations.ToArray());
        }

        /// <summary>
        /// The key of a document has no fragment and the parts of the URL normalized as absolute URL
        /// </summary>
        [TestMethod]
        [DataRow("https://Example.com:443/a%20b.html?x=1#top", "https://example.com/a b.html?x=1")]
        [DataRow("http://example.com", "http://example.com/")]
        [DataRow("file:///C:/a%20b/c.html", "file:///C:/a b/c.html")]
        [DataRow("file:///c:/Pages/c.html", "file:///C:/Pages/c.html")]
        [DataRow("file:///home/c:/c.html", "file:///home/c:/c.html")]
        [DataRow("not a url#x", "not a url")]
        public void GetDocumentKey_Url_ReturnsNormalizedUrlWithoutFragment(string url, string expected)
        {
            // Act
            var result = ObjectLinks.GetDocumentKey(url);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// Without a URI, or with the URI of another document, there is no destination
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow(OTHERURL)]
        public void TryGetTarget_NoUriOrOtherUri_ReturnsFalse(string? uri)
        {
            // Arrange
            var links = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { SECONDURL }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            // Act
            var result = links[0].TryGetTarget(uri, out var target);

            // Assert
            Assert.IsFalse(result);
            Assert.IsNull(target);
        }

        #endregion

        #endregion
    }
}
