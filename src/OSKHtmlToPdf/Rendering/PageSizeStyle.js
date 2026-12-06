// Applies the page size and the margins of the options of OSKHtmlToPdf to the page before the printing, so that Chromium
// takes the orientation of the options and not the one of @page { size } of the page, and the margins of the options and not
// the ones of @page { margin } of the page.
//
// Arguments:
//   rule  text of the rule, e.g. "@page { size: 595.2756pt 841.8898pt !important; margin: 28.3465pt ... !important; }"
//
// Returns true if the rule is in a style sheet of its own before the style sheets of the page, false otherwise.
//
// Cascade of the @page rules in Chromium (verified with Chromium 158), which differs from the specification:
// - within a style sheet, specificity and then position decide, also for important declarations; cascade layers are ordered
//   as for normal declarations also when important (the rules outside layers prevail);
// - between style sheets, only the order of the style sheets decides, whatever specificity and layers: among normal
//   declarations the last style sheet prevails, among important declarations the first one.
// The rule is therefore added:
// - in a style sheet of its own before the style sheets of the page: being important it prevails over every declaration of
//   the page, important ones included, with any selector (:first, :left, :right, named pages). The style sheet is a style
//   element inserted at the start of the document;
// - if a Content Security Policy of the page blocks that element (it remains without a style sheet), at the end of the first
//   style sheet that applies to the page, through the CSSOM, which the policy does not restrict: it prevails over the
//   declarations of the following style sheets and over the ones of the same style sheet with a specificity not higher
//   than its own. A style sheet of another origin cannot be read or changed;
// - in any case, after the style sheets of the page, in an adopted style sheet (also not restricted by the policy) and in a
//   cascade layer: it prevails over the normal declarations of the page if the other copy cannot be placed and, with the
//   cascade of the specification (important declarations in a layer prevail over the ones outside layers, whatever their
//   specificity), over all the declarations of the page outside layers.
(rule) => {
    const HTMLNAMESPACE = 'http://www.w3.org/1999/xhtml';
    const LAYERNAME = 'oskhtmltopdf-page';
    const layeredRule = '@layer ' + LAYERNAME + ' { ' + rule + ' }';

    // Tells whether a style sheet of the document contributes rules: not disabled and with a media query that matches the
    // emulated media type
    function applies(sheet) {
        return !sheet.disabled && (sheet.media.length === 0 || window.matchMedia(sheet.media.mediaText).matches);
    }

    // Places the rule in a new style element at the start of the document; false if there is no element to contain it or
    // the Content Security Policy blocks it
    function placeFirst() {
        const parent = document.head || document.documentElement;
        let placed = false;

        if (parent !== null) {
            const element = document.createElementNS(HTMLNAMESPACE, 'style');

            parent.insertBefore(element, parent.firstChild);

            if (element.sheet !== null) {
                element.sheet.insertRule(layeredRule, 0);
                placed = true;
            } else {
                element.remove();
            }
        }

        return placed;
    }

    // Adds the rule at the end of the first style sheet that applies to the page, if any; reading the rules of a style sheet
    // of another origin throws a SecurityError
    function appendToFirstSheet() {
        const first = Array.from(document.styleSheets).find(applies);

        try {
            if (first !== undefined) {
                first.insertRule(rule, first.cssRules.length);
            }
        } catch (error) {
            // Style sheet of another origin: only the copy after the style sheets of the page applies
        }
    }

    const placed = placeFirst();

    if (!placed) {
        appendToFirstSheet();
    }

    const sheet = new CSSStyleSheet();

    sheet.replaceSync(layeredRule);
    document.adoptedStyleSheets = document.adoptedStyleSheets.concat([sheet]);

    return placed;
}
