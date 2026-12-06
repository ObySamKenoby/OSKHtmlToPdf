// Operations of OSKHtmlToPdf on the loaded document of a header or footer.
//
// Arguments:
//   operation  name of the operation:
//              "measure"    height of the content of the body as it was loaded, in CSS pixels, without the zoom
//              "replicate"  copies of the content of the body, one for each page, with the values of the variables; returns
//                           the height of the content of each copy, in CSS pixels, without the zoom. Called again, it replaces
//                           the copies of the previous call with new ones, from the content of the body as it was before the
//                           first replication
//   settings   settings of "replicate":
//              height  height of each copy, in CSS pixels: the measured height of the content
//              align   "bottom" (header: the content touches the bottom of its copy) or "top" (footer)
//              values  for each page, in order, an object name of the variable or of the replacement -> value
//
// The height of the content is the height of the border box of the body laid out as a block formatting context
// (display: flow-root), so it contains the margins of its first and last children and its floats; the margins of the body
// are left out, because the strip is printed without them. A body with another display (flex, grid, ...) already contains the
// margins of its children and is measured as it is. Absolutely positioned elements are out of the flow and are not counted.
//
// The first replication moves the content of the body into a template, kept on the document with the layout of the body, so
// the strips of many pages can be printed in blocks, each replicated again from the template. The template belongs to the body
// for which it was created: when the whole document is replaced (document.open, as the tab of the text models does for each
// model), the document object stays the same but the body is a new one, and the next replication creates a new template from
// its content. Each replication adds to the
// body, without margins, a container for each page: as high as the strip, clipping what exceeds it, followed by a page break.
// Each container has paint containment, so it is the containing block of the fixed elements of its copy: otherwise the
// browser would print every fixed element of every copy on every page. Each container holds a copy of the template with the
// padding, the border and the layout of its content taken from the body (display flow-root for a block body, as in the
// measure), placed against the side of the content. In each copy the elements with the class of a variable or of a
// replacement receive its value as text; the canvases are copied with drawImage, because the copy of a node does not carry the
// drawing, which the canvases of the template keep. The copied script elements do not run, because the copy keeps their
// state of scripts already started.
//
// The script calls no function of the page and passes no callback to the DOM: it works also with the JavaScript of the page
// disabled. The inline style of the body is restored after the measure; the replication changes the document for good.
(operation, settings) => {
    const MEASURE = 'measure';
    const REPLICATE = 'replicate';
    const BLOCKDISPLAY = 'block';
    const DISPLAYPROPERTY = 'display';
    const IMPORTANT = 'important';
    const PIXELS = 'px';

    // Prefixes of the properties of the body that lay out its content, copied to each copy
    const LAYOUTPREFIXES = ['padding', 'border', 'flex', 'grid', 'gap', 'row-gap', 'column-gap', 'align-', 'justify-', 'place-'];

    // Properties of the body and of the root element reset for the replication
    const RESETPROPERTIES = { margin: '0', padding: '0', border: 'none', display: 'block' };

    // Key of the state of the replication on the document: body of the template, template, its canvases and layout of the body
    const STATEKEY = Symbol.for('OSKHtmlToPdf.HeaderFooter.replication');

    // Height of the content of the body, see above; 0 for a document without body
    function measure() {
        const body = document.body;
        let height = 0;

        if (body !== null) {
            const style = body.style;
            const value = style.getPropertyValue(DISPLAYPROPERTY);
            const priority = style.getPropertyPriority(DISPLAYPROPERTY);
            const contained = window.getComputedStyle(body).display !== BLOCKDISPLAY;

            if (!contained) {
                style.setProperty(DISPLAYPROPERTY, 'flow-root', IMPORTANT);
            }

            height = body.getBoundingClientRect().height;

            if (!contained) {
                if (value === '') {
                    style.removeProperty(DISPLAYPROPERTY);
                } else {
                    style.setProperty(DISPLAYPROPERTY, value, priority);
                }
            }
        }

        return height;
    }

    // Properties of the body that lay out its content, as computed before the replication
    function readLayout(body) {
        const computed = window.getComputedStyle(body);
        const result = {};

        for (const name of Array.from(computed)) {
            if (LAYOUTPREFIXES.some(prefix => name.startsWith(prefix))) {
                result[name] = computed.getPropertyValue(name);
            }
        }

        result[DISPLAYPROPERTY] = computed.display === BLOCKDISPLAY ? 'flow-root' : computed.display;

        return result;
    }

    // Sets important inline properties on an element
    function setProperties(element, properties) {
        for (const name of Object.keys(properties)) {
            element.style.setProperty(name, properties[name], IMPORTANT);
        }
    }

    // Copies the drawing of the canvases of the template into the canvases of a copy, which are in the same order
    function copyCanvases(sources, copy) {
        const targets = copy.querySelectorAll('canvas');

        for (let index = 0; index < sources.length && index < targets.length; index++) {
            try {
                const context = targets[index].getContext('2d');

                if (context !== null) {
                    context.drawImage(sources[index], 0, 0);
                }
            } catch (error) {
                // A canvas without drawing, or with a context of another kind, stays as it is copied
            }
        }
    }

    // Writes the values of a page as text of the elements with the class of each variable or replacement
    function fillValues(copy, values) {
        for (const name of Object.keys(values)) {
            for (const element of Array.from(copy.getElementsByClassName(name))) {
                element.textContent = values[name];
            }
        }
    }

    // Moves the content of the body into the template at the first replication of the body; removes the copies of the
    // previous replication at the next ones. Returns the state of the replication
    function prepare(body) {
        let state = document[STATEKEY];

        if (state === undefined || state.body !== body) {
            const layout = readLayout(body);
            const template = document.createDocumentFragment();

            while (body.firstChild !== null) {
                template.appendChild(body.firstChild);
            }

            state = { body: body, layout: layout, template: template, canvases: Array.from(template.querySelectorAll('canvas')) };
            document[STATEKEY] = state;
            setProperties(document.documentElement, RESETPROPERTIES);
            setProperties(body, RESETPROPERTIES);
        } else {
            while (body.firstChild !== null) {
                body.removeChild(body.firstChild);
            }
        }

        return state;
    }

    // Replicates the content of the body for each page, see above; heights of the content of the copies
    function replicate() {
        let body = document.body;
        const heights = [];

        if (body === null) {
            body = document.createElement('body');
            document.documentElement.appendChild(body);
        }

        const state = prepare(body);
        const layout = state.layout;
        const template = state.template;
        const canvases = state.canvases;
        const copies = [];

        settings.values.forEach((values, index) => {
            const container = document.createElement('div');
            const copy = document.createElement('div');
            const containerProperties = {
                display: 'block', position: 'relative', overflow: 'hidden', contain: 'paint', margin: '0', padding: '0', border: 'none',
                height: settings.height + PIXELS,
                'break-after': index < settings.values.length - 1 ? 'page' : 'auto',
                'break-inside': 'avoid',
            };
            const copyProperties = { position: 'absolute', left: '0', right: '0', margin: '0', height: 'auto' };

            copyProperties[settings.align] = '0';
            setProperties(container, containerProperties);
            setProperties(copy, Object.assign(copyProperties, layout));
            copy.appendChild(template.cloneNode(true));
            copyCanvases(canvases, copy);
            fillValues(copy, values);
            container.appendChild(copy);
            body.appendChild(container);
            copies.push(copy);
        });

        for (const copy of copies) {
            heights.push(copy.getBoundingClientRect().height);
        }

        return heights;
    }

    let result = null;

    if (operation === MEASURE) {
        result = measure();
    } else if (operation === REPLICATE) {
        result = replicate();
    }

    return result;
}
