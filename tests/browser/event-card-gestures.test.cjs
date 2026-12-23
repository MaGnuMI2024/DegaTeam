const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const assert = require("node:assert/strict");
const { performance } = require("node:perf_hooks");

const handlers = new Map();
const windowStub = {
    matchMedia: () => ({ matches: true }),
    addEventListener() {},
    setTimeout,
    clearTimeout,
    requestAnimationFrame: callback => setTimeout(callback, 0),
    scrollTo() {},
    innerHeight: 900,
    scrollY: 0
};
const documentStub = {
    addEventListener: (name, callback) => handlers.set(name, callback),
    removeEventListener: name => handlers.delete(name),
    querySelectorAll: () => [],
    documentElement: { style: {}, scrollPaddingTop: "0px" },
    visibilityState: "visible"
};
class FakeElement {
    constructor(eventKey) {
        this.dataset = { eventKey };
    }
    closest(selector) {
        if (selector.startsWith("button,")) return null;
        if (selector === ".event-feed-post[data-event-key]") return this;
        return null;
    }
}

const context = {
    window: windowStub,
    document: documentStub,
    Element: FakeElement,
    performance,
    console,
    Math,
    Number,
    HTMLMediaElement: { HAVE_CURRENT_DATA: 2 },
    IntersectionObserver: class { observe() {} disconnect() {} },
    setTimeout,
    clearTimeout
};
const sourcePath = path.resolve(__dirname, "../../src/Dega.Team.WebApp/wwwroot/js/dega-feed.js");
vm.runInNewContext(fs.readFileSync(sourcePath, "utf8"), context);

const calls = [];
context.window.degaFeed.initializeCardGestures({
    invokeMethodAsync: (...args) => {
        calls.push(args);
        return Promise.resolve();
    }
});

const card = new FakeElement("event-123");
let pointerId = 1;
function tap() {
    const event = { pointerId, target: card, clientX: 20, clientY: 30 };
    handlers.get("pointerdown")(event);
    handlers.get("pointerup")(event);
    pointerId += 1;
}
const sleep = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));

(async () => {
    // First double tap adds the favorite; the next double tap must toggle it off.
    tap();
    await sleep(70);
    tap();
    await sleep(30);
    tap();
    await sleep(70);
    tap();
    await sleep(30);

    assert.deepEqual(calls.map(call => call.slice(1)), [
        ["event-123", true],
        ["event-123", true]
    ]);
    context.window.degaFeed.disposeCardGestures();
    process.stdout.write("PASS: two repeated double-taps dispatch two independent favorite toggles.\n");
})().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
