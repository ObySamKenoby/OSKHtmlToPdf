// Inserts the position markers of OSKHtmlToPdf before the printing. A marker is a transparent link to a placeholder URI:
// Chromium writes an annotation for it on the page where the element is printed, so the composition learns page and
// ordinate of the element. Hidden elements produce no annotation, so the markers are inserted without checking visibility.
//
// Arguments:
//   operation     name of the operation:
//                 "mark"      inserts the markers of the destinations and, on request, of the headings
//                 "headings"  reads the headings without inserting markers or changing the page (the other arguments are
//                             not used)
//   prefix        URI of the markers without the number, e.g. "https://marker.oskhtmltopdf.invalid/2/"; the marker of
//                 fragments[i] links to prefix + i
//   fragments     fragments of the URLs of the destinations, as written in the URLs (not decoded)
//   markHeadings  true to mark also the headings h1-h6 of the document: the marker of the heading j links to
//                 prefix + (fragments.length + j)
//
// "mark" returns an object with:
//   fragments  for each fragment: 0 no element is indicated by the fragment, 1 marker inserted, 2 top of the document (no
//              marker);
//   headings   for each heading h1-h6 of the main document, in the order of the document: level (number of the tag), text
//              (rendered text with the white space reduced to single spaces and trimmed, empty for a heading without text) and
//              index of its marker; empty if the headings are not requested.
// An element that is both a destination and a heading has a single position: its markers share it.
//
// "headings" returns, for each heading h1-h6 of the main document, in the order of the document, level and text as "mark";
// the text is empty for a heading without printed text (the hidden headings), which with "mark" would have no annotation.
//
// The marker of an element with visible text is at the start of its first printed text (variant F): the text, from its
// first character that is not blank to the end of its text node, is wrapped in a span with position relative, and a link
// 1 px wide and as tall as the span is placed at its left edge. The span ends where the text node ends, so it adds no
// boundary inside the text: kerning and ligatures stay as they are. An element without visible text gets a 1x1 px link in
// absolute position at its static position (variant D), as first child.
//
// The script calls no function of the page and passes no callback to the DOM (such as a filter of a TreeWalker): with the
// JavaScript of the page disabled, the browser refuses to run the callbacks.
// The style of the page must not reach the markers: every property is reset by inline declarations with !important, set
// through the CSSOM so that a Content Security Policy of the page does not block them, and a style sheet in a cascade layer
// removes the generated content.
(operation, prefix, fragments, markHeadings) => {
    const MARKOPERATION = 'mark';
    const HEADINGSOPERATION = 'headings';
    const MISSING = 0;
    const MARKED = 1;
    const DOCUMENTTOP = 2;

    const MARKERATTRIBUTE = 'data-oskhtmltopdf-marker';
    const HTMLNAMESPACE = 'http://www.w3.org/1999/xhtml';
    const TOPFRAGMENT = 'top';
    const IMPORTANT = 'important';

    // Elements whose content is not rendered, or is not text of the element: they cannot host the marker, which goes
    // before them
    const REPLACEDELEMENTS = new Set(['AREA', 'AUDIO', 'BR', 'CANVAS', 'COL', 'COLGROUP', 'EMBED', 'HR', 'IFRAME', 'IMG',
        'INPUT', 'METER', 'OBJECT', 'PROGRESS', 'SELECT', 'TEXTAREA', 'VIDEO', 'WBR']);

    // Elements whose text is never printed as text of the page
    const NONTEXTELEMENTS = new Set(['SCRIPT', 'STYLE', 'TEMPLATE', 'TITLE', 'NOSCRIPT']);

    // Parts of a table that accept only rows or cells as children: the marker goes in their first cell
    const TABLEPARTS = new Set(['TABLE', 'THEAD', 'TBODY', 'TFOOT', 'TR']);

    // Headings of the outline
    const HEADINGSELECTOR = 'h1, h2, h3, h4, h5, h6';

    // Markers already inserted for each element (see insertMarker), so that several fragments that indicate the same
    // element share the same position
    const markers = new Map();

    // The style sheet of the markers is added with the first marker: a page without markers is left unchanged
    let styleSheetAdded = false;

    // Removes the generated content (::before, ::after) from the markers. Important declarations in a cascade layer
    // prevail over the important declarations of the page outside layers
    function addMarkerStyleSheet() {
        const sheet = new CSSStyleSheet();

        sheet.replaceSync('@layer oskhtmltopdf-marker { [' + MARKERATTRIBUTE + ']::before, [' + MARKERATTRIBUTE + ']::after'
            + ' { content: none !important; display: none !important; } }');
        document.adoptedStyleSheets = document.adoptedStyleSheets.concat([sheet]);
    }

    // Sets inline properties with !important; "all: unset" first resets every property: the inherited ones take the value
    // of the parent, as the text did before the marker (also visibility, so hidden elements stay hidden)
    function setImportantStyle(element, properties) {
        element.style.setProperty('all', 'unset', IMPORTANT);

        for (const name of Object.keys(properties)) {
            element.style.setProperty(name, properties[name], IMPORTANT);
        }
    }

    // Creates the link of a marker, recognizable by its attribute
    function createLink(uri) {
        const link = document.createElement('a');

        link.setAttribute(MARKERATTRIBUTE, '');
        link.href = uri;

        return link;
    }

    // Decodes the percent-encoded bytes of a fragment as UTF-8, as the HTML specification does to find the indicated
    // element; null if the bytes are not valid UTF-8
    function decodeFragment(fragment) {
        const input = new TextEncoder().encode(fragment);
        const output = [];
        const isHexDigit = value => (value >= 0x30 && value <= 0x39) || (value >= 0x41 && value <= 0x46)
            || (value >= 0x61 && value <= 0x66);
        let index = 0;
        let result = null;

        while (index < input.length) {
            if (input[index] === 0x25 && index + 2 < input.length && isHexDigit(input[index + 1]) && isHexDigit(input[index + 2])) {
                output.push(parseInt(String.fromCharCode(input[index + 1], input[index + 2]), 16));
                index += 3;
            } else {
                output.push(input[index]);
                index++;
            }
        }

        try {
            result = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(new Uint8Array(output));
        } catch (error) {
            result = null;
        }

        return result;
    }

    // First element of the document with the given id, otherwise first HTML "a" element with the given name
    function findPotentialElement(name) {
        let result = document.getElementById(name);

        if (result === null) {
            const anchors = document.getElementsByTagName('a');

            for (let index = 0; result === null && index < anchors.length; index++) {
                const anchor = anchors[index];

                if (anchor.namespaceURI === HTMLNAMESPACE && anchor.getAttribute('name') === name) {
                    result = anchor;
                }
            }
        }

        return result;
    }

    // Element indicated by a fragment, as the HTML specification defines it: the fragment as written, then decoded;
    // DOCUMENTTOP for an empty fragment or "top" without such an element; null if nothing is indicated
    function findIndicatedElement(fragment) {
        let result = null;

        if (fragment === '') {
            result = DOCUMENTTOP;
        } else {
            const decoded = decodeFragment(fragment);

            result = findPotentialElement(fragment);

            if (result === null && decoded !== null) {
                result = findPotentialElement(decoded);
            }

            if (result === null && decoded !== null && decoded.toLowerCase() === TOPFRAGMENT) {
                result = DOCUMENTTOP;
            }
        }

        return result;
    }

    // Tells whether a text node is printed: not blank, and its element is rendered, visible and not transparent
    // (checkVisibility, Chromium 105 or later; without it the element counts as visible)
    function isPrintedText(node) {
        const parent = node.parentElement;

        return /\S/.test(node.data) && parent !== null && (typeof parent.checkVisibility !== 'function'
            || parent.checkVisibility({ opacityProperty: true, visibilityProperty: true }));
    }

    // Tells whether the text of the descendants of an element may be printed as text of the element: not for the elements
    // whose text is not printed, the replaced elements, the foreign elements (SVG, MathML) and the markers already inserted
    function hasPrintableContent(element) {
        return element.namespaceURI === HTMLNAMESPACE && !REPLACEDELEMENTS.has(element.tagName)
            && !NONTEXTELEMENTS.has(element.tagName) && !element.hasAttribute(MARKERATTRIBUTE);
    }

    // Next node of the visit of the descendants of a root in document order, entering the children of the current node
    // only if requested; null at the end of the descendants of the root
    function getNextNode(node, root, enterChildren) {
        let result = enterChildren ? node.firstChild : null;
        let current = node;

        while (result === null && current !== root) {
            result = current.nextSibling;
            current = current.parentNode;
        }

        return result;
    }

    // First printed text node of an element, in document order; null if the element has no printed text
    function findFirstText(host) {
        let result = null;
        let node = getNextNode(host, host, true);

        while (result === null && node !== null) {
            if (node.nodeType === Node.TEXT_NODE && isPrintedText(node)) {
                result = node;
            } else {
                node = getNextNode(node, host, node.nodeType === Node.ELEMENT_NODE && hasPrintableContent(node));
            }
        }

        return result;
    }

    // Wraps a text node, from its first character that is not blank, in the span of the marker (variant F). The blank
    // characters stay outside: at the start of a line they collapse, and the span would start on the previous line
    function wrapText(node) {
        const text = node.splitText(node.data.search(/\S/));
        const span = document.createElement('span');

        span.setAttribute(MARKERATTRIBUTE, '');
        setImportantStyle(span, { position: 'relative' });
        text.parentNode.insertBefore(span, text);
        span.appendChild(text);

        return span;
    }

    // Position of the marker of an element without text, as parent and node before which the marker goes: first child of
    // the first cell for the parts of a table, before the outermost foreign element or a replaced element, otherwise first
    // child of the element
    function getStaticPosition(element) {
        let host = element;
        let result;

        // SVG and MathML elements cannot contain an HTML link: the marker goes before the outermost one
        while (host.namespaceURI !== HTMLNAMESPACE && host.parentElement !== null
            && host.parentElement.namespaceURI !== HTMLNAMESPACE) {
            host = host.parentElement;
        }

        if (TABLEPARTS.has(host.tagName) && host.namespaceURI === HTMLNAMESPACE) {
            const cell = host.querySelector('td, th');

            // Any child of a table part that is not a row or a cell would change the table: without cells the marker goes
            // before the table
            result = cell !== null
                ? { parent: cell, before: cell.firstChild }
                : getOutsidePosition(host.tagName === 'TABLE' ? host : host.closest('table') || host);
        } else if (host.namespaceURI !== HTMLNAMESPACE || REPLACEDELEMENTS.has(host.tagName)) {
            result = getOutsidePosition(host);
        } else {
            result = { parent: host, before: host.firstChild };
        }

        return result;
    }

    // Position before an element, in its parent
    function getOutsidePosition(element) {
        return { parent: element.parentNode, before: element };
    }

    // Inserts the marker of an element; returns the node near which further markers of the same element go (the span
    // of the text, or the link at the static position) and whether the marker is in the span of the text
    function insertMarker(element, link) {
        let result;
        const host = element.tagName === 'TR' && element.namespaceURI === HTMLNAMESPACE && element.cells.length > 0
            ? element.cells[0]
            : element;
        const text = findFirstText(host);

        if (text !== null) {
            const span = wrapText(text);

            span.appendChild(link);
            result = { node: span, inText: true };
        } else {
            const position = getStaticPosition(host);

            position.parent.insertBefore(link, position.before);
            result = { node: link, inText: false };
        }

        return result;
    }

    // Applies the style of a marker link. Variant F: 1 px wide at the left edge of the span of the text, as tall as the
    // span; the width does not depend on the span, which may be split over more lines, and the height keeps an annotation
    // when the text at the top of a page rises above the printable area (line height smaller than the font), where the
    // browser clips the links. Variant D: 1x1 px at the static position
    function styleLink(link, inText) {
        const properties = inText
            ? { position: 'absolute', left: '0', top: '0', bottom: '0', width: '1px', color: 'transparent' }
            : { position: 'absolute', width: '1px', height: '1px', color: 'transparent' };

        setImportantStyle(link, properties);
    }

    // Inserts the marker with the given index in an element; an element that already has a marker gets another link at
    // the same position
    function markElement(target, markerIndex) {
        const link = createLink(prefix + markerIndex);
        let marker = markers.get(target);

        if (!styleSheetAdded) {
            addMarkerStyleSheet();
            styleSheetAdded = true;
        }

        if (marker !== undefined) {
            if (marker.inText) {
                marker.node.appendChild(link);
            } else {
                marker.node.after(link);
            }
        } else {
            marker = insertMarker(target, link);
            markers.set(target, marker);
        }

        styleLink(link, marker.inText);
    }

    // Rendered text of a heading: innerText follows the layout (hidden descendants left out, text-transform applied, <br>
    // as line breaks), then every sequence of white space becomes a single space
    function getHeadingText(element) {
        return (element.innerText || '').replace(/\s+/g, ' ').trim();
    }

    // Level of a heading: the number of its tag
    function getHeadingLevel(element) {
        return Number(element.tagName.substring(1));
    }

    // Headings h1-h6 of the main document, in the order of the document
    function findHeadings() {
        return Array.from(document.querySelectorAll(HEADINGSELECTOR)).filter(element => element.namespaceURI === HTMLNAMESPACE);
    }

    // Operation "mark": markers of the destinations and of the headings
    function mark() {
        // The headings and their texts are read before any marker is inserted
        const headingElements = markHeadings ? findHeadings() : [];
        const headings = headingElements.map(element => ({ level: getHeadingLevel(element), text: getHeadingText(element) }));

        const codes = fragments.map((fragment, index) => {
            const target = findIndicatedElement(fragment);
            let result;

            if (target === null) {
                result = MISSING;
            } else if (target === DOCUMENTTOP) {
                result = DOCUMENTTOP;
            } else {
                markElement(target, index);
                result = MARKED;
            }

            return result;
        });

        headingElements.forEach((element, index) => {
            const markerIndex = fragments.length + index;

            markElement(element, markerIndex);
            headings[index].marker = markerIndex;
        });

        return { fragments: codes, headings: headings };
    }

    // Operation "headings": headings without markers. A heading has printed text under the same condition under which
    // "mark" places its marker in the text (variant F), so the texts kept are those of the headings with an annotation
    function readHeadings() {
        return findHeadings().map(element => ({
            level: getHeadingLevel(element),
            text: findFirstText(element) !== null ? getHeadingText(element) : '',
        }));
    }

    let result = null;

    if (operation === MARKOPERATION) {
        result = mark();
    } else if (operation === HEADINGSOPERATION) {
        result = readHeadings();
    }

    return result;
}
