const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");

const context = {};
vm.runInNewContext(fs.readFileSync(__dirname + "/extension/timeline.js", "utf8"), context);
const parse = context.brimTimeline;
const track = (...events) => parse(JSON.stringify({ events }));
const cue = (tStartMs, dDurationMs, utf8, extra = {}) =>
    ({ tStartMs, dDurationMs, segs: [{ utf8 }], ...extra });

test("JSON3 creator cues preserve gaps, independent overlaps and backward seeks", () => {
    const at = track(cue(4000, 2000, "B"), cue(1000, 2000, " A\n"), cue(2000, 400, "C"));
    assert.deepEqual([0, 1, 1.999, 2, 2.4, 3, 4, 6, 2.1].map(at),
        ["", "A", "A", "A C", "A", "", "B", "", "A C"]);
    const edge = track(cue(1001, 2, "X"));
    assert.deepEqual([1.000999, 1.001, 1.003].map(edge), ["", "X", ""]);
    assert.equal(at(-1), null);
    assert.equal(at(Infinity), null);
});

test("JSON3 rolling speech respects offsets, append boundaries and window replacements", () => {
    const at = track(
        { tStartMs: 0, dDurationMs: 10000, id: 1 },
        { tStartMs: 1000, dDurationMs: 5000, wWinId: 1,
            segs: [{ utf8: "A" }, { utf8: " B", tOffsetMs: 500 }, { utf8: "C", tOffsetMs: 750 }] },
        cue(1800, 5000, "\n", { wWinId: 1, aAppend: 1 }),
        cue(2000, 1000, " D", { wWinId: 1, aAppend: 1 }),
        cue(2300, 2000, "E", { wWinId: 1 }),
        cue(2400, 1000, "F", { wWinId: 2 }));
    assert.deepEqual([1, 1.5, 1.75, 1.8, 2, 2.3, 2.4, 3.4, 4.3, 5, 1.1].map(at),
        ["A", "A B", "A BC", "A BC", "A BC D", "E", "E F", "E", "", "", "A"]);
});

test("JSON3 appends continue adjacent cues without reviving expired text", () => {
    const at = track(cue(0, 1000, "A"), cue(1000, 1000, "B", { aAppend: 1 }),
        cue(3000, 1000, "C", { aAppend: 1 }));
    assert.deepEqual([0, 1, 2, 3, 1.5].map(at), ["A", "AB", "", "C", "AB"]);
    const long = track(cue(0, 1000, "A".repeat(1024)), {
        tStartMs: 1000, dDurationMs: 1000, aAppend: 1,
        segs: [{ utf8: " B", tOffsetMs: 200 }, { utf8: " C", tOffsetMs: 900 }]
    });
    assert.equal(long(1), "A".repeat(1024));
    assert.ok(long(1.2).endsWith(" B"));
    assert.ok(long(1.9).endsWith(" B C"));
    assert.equal(long(1.2).length, 1024);
});

test("JSON3 rejects invalid and excessive inputs and bounds displayed text", () => {
    for (const raw of ["{", "", "null", "{}", null, '{"events":[]}', " ".repeat(4194305)])
        assert.equal(parse(raw), null);
    assert.equal(track(cue(-1, 1000, "A")), null);
    assert.equal(track(cue(0, 0, "A")), null);
    assert.equal(track(cue(0, 10, 42)), null);
    assert.equal(track(...Array(33).fill(cue(0, 1000, "A"))), null);
    assert.equal(track(cue(0, 1000, "A".repeat(2000)))(0).length, 1024);
});

test("ASR keeps valid speech across untimed markers and malformed intervals", () => {
    const at = track(cue(0, 800, "A", {wWinId: 1}),
        cue(700, undefined, "\n", {wWinId: 1, aAppend: 1}),
        cue(900, -1, "invalid"), cue(1000, 200, "B", {wWinId: 1}),
        cue(1100, 999, "invalid", {wWinId: -1}),
        cue(1400, 600, "C", {wWinId: 1}));
    assert.equal(typeof at, "function");
    assert.deepEqual([0, .8, .95, 1, 1.2, 1.4, 2, .5].map(at), ["A", "", "", "B", "", "C", "", "A"]);
});
