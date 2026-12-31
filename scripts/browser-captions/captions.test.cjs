const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");

function page(youtube = true, enabled = true, site = "www.youtube.com") {
    const counts = { ticks: 0, queries: 0 }, listeners = new Map();
    const sent = [], events = {};
    let tick, time = 1000;
    const cc = { enabled, getAttribute() { return String(this.enabled); } };
    const segments = [];
    const video = { duration: 10, currentTime: 1, paused: false, textTracks: [], currentSrc: "private" };
    const player = {
        renderer: { querySelectorAll: () => segments },
        querySelector: s => s.includes("subtitles-button") ? cc : s.includes("caption-window") ? player.renderer : video,
        querySelectorAll: () => segments
    };
    const document = {
        title: "Demo - YouTube",
        querySelector: s => { counts.queries++; return s.includes("movie_player") ? player : s.includes("tab-renderer") ? player.pane : video; },
        querySelectorAll: () => [video],
        addEventListener: (key, fn) => events[key] = fn
    };
    const context = {
        chrome: { runtime: { id: "test", sendMessage: async m => sent.push(m) } },
        location: new URL(youtube ? "https://" + site + "/watch?v=one" : "https://example.com"),
        navigator: { mediaSession: { metadata: { title: "Demo", artist: "Test" } } },
        document, crypto, URL, TextEncoder,
        Date: { now: () => time },
        addEventListener: (key, fn) => events[key] = fn,
        setInterval: fn => { tick = fn; return 1; }, clearInterval() { tick = null; },
        MutationObserver: class {
            constructor(fn) { this.fn = fn; }
            observe(node) { listeners.set(node, this); }
            disconnect() { for (const [node, obs] of listeners) if (obs === this) listeners.delete(node); }
        }
    };
    vm.runInNewContext(fs.readFileSync(__dirname + "/extension/captions.js", "utf8"), context);
    return { sent, counts, change(node) { listeners.get(node)?.fn([]); }, toggle(on) { cc.enabled = on; listeners.get(cc)?.fn([]); }, video, player, segments, cc, events, context, elapse(ms) { time += ms; }, advance(ms = 500) { time += ms; if (tick) { counts.ticks++; tick(); } return sent.at(-1); } };
}

test("YouTube mirrors creator lines, rolling automatic segments, gaps and CC off", () => {
    const p = page();
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    const first = p.advance();
    assert.equal(first.text, "A");
    assert.equal(first.active, true);
    p.segments.push({ textContent: " B", getClientRects: () => [1] });
    assert.equal(p.advance().text, "A B");
    p.segments.length = 0;
    const gap = p.advance();
    assert.equal(gap.active, true);
    assert.equal(gap.text, "");
    p.cc.enabled = false;
    assert.equal(p.advance().active, false);
    assert.equal(JSON.stringify(p.sent).includes("private"), false);
});

test("HTML5 only reads showing subtitles, heartbeat while paused, seek, switch and shutdown", () => {
    const p = page(false);
    const track = { kind: "subtitles", mode: "showing", activeCues: [{ startTime: 1, endTime: 3, text: "A" }] };
    p.video.textTracks.push({ kind: "captions", mode: "hidden", activeCues: [{ text: "ignore" }] }, track);
    const first = p.advance();
    assert.equal(first.text, "A");
    p.video.paused = true;
    const pause = p.advance();
    assert.equal(pause.paused, true);
    assert.equal(p.advance().sequence, pause.sequence + 1);
    p.video.currentTime = 4;
    track.activeCues = [{ startTime: 4, endTime: 6, text: "B" }];
    assert.equal(p.advance().text, "B");
    p.video.currentTime = 1;
    track.activeCues = [{ startTime: 1, endTime: 3, text: "A" }];
    assert.equal(p.advance().position, 1);
    p.video.currentSrc = "new";
    const next = p.advance();
    assert.notEqual(next.media, first.media);
    assert.equal(next.session, first.session);
    assert.equal(p.sent.at(-2).active, false);
    p.events.pagehide();
    assert.equal(p.sent.at(-1).active, false);
    assert.equal(track.mode, "showing");
});

test("YouTube navigation retires old media, suppresses old lines while seeking and keeps session sequence", () => {
    const p = page();
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    const before = p.advance();
    p.context.location.search = "?v=two";
    const after = p.advance();
    assert.notEqual(after.media, before.media);
    assert.equal(after.text, "");
    assert.equal(p.sent.at(-2).active, false);
    assert.equal(after.sequence, before.sequence + 2);
    assert.equal(p.advance().text, "");
    p.segments[0].textContent = "B";
    assert.equal(p.advance().text, "B");
    const last = p.sent.at(-1);
    assert.equal(p.advance(450).sequence, last.sequence + 1);
    p.video.seeking = true;
    p.events.seeking();
    p.video.seeking = false;
    p.events.seeked();
    assert.equal(p.advance().text, "");
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    assert.equal(p.advance().text, "A");
    p.segments[0] = { textContent: "B", getClientRects: () => [1] };
    assert.equal(p.advance().text, "B A");
});

test("YouTube missing renderer releases the active cue even with CC enabled", () => {
    const p = page();
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    assert.equal(p.advance().text, "A");
    p.player.renderer = null;
    assert.equal(p.advance().active, false);
    assert.equal(p.advance().text, "");
});

test("worker forwards top-level frames to a single local host and labels each Chromium browser", () => {
    for (const [userAgent, brave, name] of [["Chrome", false, "chrome"], ["Edg/123", false, "msedge"], ["Chrome", true, "brave"]]) {
        const messages = [];
        let receive, connections = 0;
        const runtime = {
            id: "test",
            onMessage: { addListener(fn) { receive = fn; } },
            connectNative(host) {
                assert.equal(host, brave ? "org.brimdeck.captions_brave" : "org.brimdeck.captions");
                connections++;
                return { onDisconnect: { addListener() {} }, postMessage: m => messages.push(m) };
            }
        };
        vm.runInNewContext(fs.readFileSync(__dirname + "/extension/worker.js", "utf8"), {
            navigator: { userAgent, brave }, chrome: { runtime, action: { onClicked: { addListener() {} } } },
            clearTimeout() {}, setTimeout() {}
        });
        const sender = { id: "test", tab: {}, frameId: 0 };
        receive({ text: "A" }, { ...sender, frameId: 1 });
        receive({ text: "B" }, sender);
        receive({ active: false }, sender);
        assert.equal(connections, 1);
        assert.equal(messages.length, 2);
        assert.equal(messages[0].browser, name);
        assert.equal(messages[0].text, "B");
    }
});

test("HTML5 excludes stale cues when Brave pauses or seeks exactly to their end", () => {
    const p = page(false);
    p.video.paused = true;
    const a = { startTime: 1, endTime: 3, text: "A" };
    const b = { startTime: 4, endTime: 6, text: "B" };
    const track = { kind: "captions", mode: "showing", activeCues: [a] };
    p.video.textTracks.push(track);
    for (const [time, cue, expected] of [[1, a, "A"], [3, a, ""], [4, b, "B"], [6, b, ""], [1, b, ""], [1, a, "A"]]) {
        p.video.currentTime = time;
        track.activeCues = [cue];
        assert.equal(p.advance().text, expected);
    }
});

test("YouTube idle skips timers and timeupdate scans, CC wakes paused heartbeat", () => {
    const p = page(true, false);
    p.counts.queries = 0;
    for (let i = 0; i < 120; i++) {
        p.events.timeupdate?.();
        p.events.timeupdate?.();
        p.advance();
    }
    assert.deepEqual(p.counts, { ticks: 0, queries: 0 });
    p.video.paused = true;
    p.toggle(true);
    assert.equal(p.sent.at(-1).active, true);
    const seq = p.sent.at(-1).sequence;
    assert.equal(p.advance().sequence, seq + 1);
    p.toggle(false);
    assert.equal(p.sent.at(-1).active, false);
    p.advance();
    assert.equal(p.counts.ticks, 1);
});

test("Music gaps use explicit player signals without guessing from ordinary video titles", () => {
    const p = page();
    p.context.navigator.mediaSession.metadata.title = "Why music videos sound different";
    assert.equal(p.advance().music, false);
    p.context.navigator.mediaSession.metadata.title = "Demo (Official Music Video)";
    assert.equal(p.advance().music, true);
    p.context.navigator.mediaSession.metadata.title = "Demo";
    const music = page(true, true, "music.youtube.com");
    assert.equal(music.advance().music, true);
    p.video.seeking = true;
    p.events.seeking();
    assert.equal(p.sent.at(-1).seeking, true);
    p.video.seeking = false;
    p.events.seeked();
    assert.equal(p.sent.at(-1).seeking, false);
    assert.ok(!JSON.stringify(p.sent).includes("music.youtube.com"));
});

test("Playing CC recovers a throttled heartbeat without polling disabled pages", () => {
    const p = page();
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    p.advance();
    const sent = p.sent.length;
    const queries = p.counts.queries;
    p.elapse(250);
    p.events.timeupdate?.();
    assert.equal(p.counts.queries, queries);
    p.elapse(750);
    p.events.timeupdate?.();
    assert.equal(p.sent.length, sent + 1);
    p.toggle(false);
    const off = p.counts.queries;
    p.elapse(2000);
    p.events.timeupdate?.();
    assert.equal(p.counts.queries, off);
});

test("Background YouTube follows CC without layout and resyncs on visibility changes", () => {
    const p = page();
    const segment = { textContent: "A", getClientRects: () => [] };
    p.segments.push(segment);
    assert.equal(p.advance().text, "");
    p.context.document.hidden = true;
    p.events.visibilitychange?.();
    assert.equal(p.sent.at(-1).text, "A");
    segment.getClientRects = () => { throw Error("forced layout"); };
    segment.textContent = "B";
    p.video.currentTime += 1;
    p.elapse(1000);
    p.events.timeupdate();
    assert.equal(p.sent.at(-1).text, "B");
    p.video.seeking = true;
    p.events.seeking();
    p.video.seeking = false;
    p.events.seeked();
    assert.equal(p.sent.at(-1).text, "");
    segment.textContent = "C";
    assert.equal(p.advance().text, "C");
    segment.getClientRects = () => [];
    p.context.document.hidden = false;
    p.events.visibilitychange();
    assert.equal(p.sent.at(-1).text, "");
    p.toggle(false);
    const count = p.counts.queries;
    p.events.visibilitychange();
    assert.equal(p.counts.queries, count);
});

test("Background YouTube uses only a showing timed track when the renderer disappears", () => {
    const p = page();
    p.context.document.hidden = true;
    p.player.renderer = null;
    const track = { kind: "captions", mode: "showing", activeCues: [
        { startTime: 1, endTime: 3, text: "A" }, { startTime: 4, endTime: 6, text: "B" }
    ] };
    p.video.textTracks.push(track);
    for (const [time, expected] of [[1, "A"], [3, ""], [4, "B"], [6, ""], [2, "A"]]) {
        p.video.currentTime = time;
        assert.equal(p.advance().text, expected);
    }
    track.mode = "hidden";
    assert.equal(p.advance().active, false);
    track.mode = "showing";
    p.toggle(false);
    assert.equal(p.advance().active, false);
});

test("Hidden playback uses the selected timeline even when YouTube freezes rendered words", () => {
    const p = page();
    p.context.brimTimeline = raw => raw === "valid" ? t => t < 3 ? "A" : t < 4 ? "" : "B" : null;
    p.segments.push({ textContent: "A", getClientRects: () => [1] });
    p.events["brimdeck:timing"]?.({detail:{id:"one",raw:"valid"}});
    assert.equal(p.advance().text, "A");
    p.context.document.hidden = true;
    p.video.currentTime = 3;
    p.elapse(255);
    p.events.timeupdate();
    assert.equal(p.sent.at(-1).text, "");
    p.video.currentTime = 5;
    assert.equal(p.advance().text, "B");
    p.video.seeking = true;
    assert.equal(p.advance().text, "");
    p.video.seeking = false;
    p.player.renderer = null;
    assert.equal(p.advance().text, "B");
    p.player.classList = {contains:()=>true};
    assert.equal(p.advance().active, false);
    p.player.classList = null;
    p.toggle(false);
    assert.equal(p.advance().active, false);
    p.context.location.search = "?v=two";
    p.toggle(true);
    p.events["brimdeck:timing"]({detail:{id:"one",raw:"valid"}});
    assert.equal(p.advance().active, false);
    assert.ok(!JSON.stringify(p.sent).includes("valid"));
});

test("Caption bridge observes only same-video timed text and drops late language responses", async () => {
    const events = [], pending = [];
    class Request {
        open(method, url) { this.url = url; }
        addEventListener(_, cb) { this.load = cb; }
        done(text) { this.status = 200; this.responseText = text; this.load?.(); }
    }
    const context = {
        location: new URL("https://www.youtube.com/watch?v=one"), URL, XMLHttpRequest: Request,
        document: { dispatchEvent(e) { events.push(e.detail); } },
        CustomEvent: class { constructor(_, options) { this.detail = options.detail; } },
        fetch(url) { return new Promise(resolve => pending.push(resolve)); }
    };
    context.window = context;
    vm.runInNewContext(fs.readFileSync(__dirname + "/extension/timedtext.js", "utf8"), context);
    const get = url => { const x = new Request(); x.open("GET", url); return x; };
    for (const url of ["https://other.example/api/timedtext?v=one", "/other?v=one", "/api/timedtext?v=two"]) get(url).done("outside");
    assert.equal(events.length, 0);
    const url = "/api/timedtext?v=one&lang=en&fmt=json3&signature=private";
    const old = get(url);
    get(url + "&tlang=id").done("current");
    old.done("stale");
    assert.deepEqual(events.filter(e=>e.raw).map(e=>e.raw), ["current"]);
    assert.ok(!JSON.stringify(events).includes("private"));
    const response = {ok:true, clone:()=>({text:async()=>"next"})};
    const promise = context.fetch(url);
    pending[0](response);
    assert.equal(await promise, response);
    await new Promise(setImmediate);
    assert.equal(events.at(-1).raw, "next");
    const last = get(url);
    context.location.search = "?v=two";
    last.done("late");
    assert.ok(!events.some(e=>e.raw==="late"));
});

test("YouTube Music follows showing timed lyrics without CC and sleeps between tracks", () => {
    const p = page(true, false, "music.youtube.com");
    const tracks = p.video.textTracks = [];
    const events = {};
    tracks.addEventListener = (key, fn) => events[key] = fn;
    tracks.removeEventListener = key => delete events[key];
    p.events.loadedmetadata();
    assert.equal(p.advance(), undefined);
    const a = {startTime:1, endTime:3, text:"A"}, b = {startTime:4, endTime:6, text:"B"};
    const track = {kind:"subtitles", mode:"showing", activeCues:[a,b]};
    tracks.push(track);
    events.change?.();
    const first = p.sent.at(-1);
    assert.equal(first?.text, "A");
    assert.equal(first.music, true);
    p.context.document.hidden = true;
    p.video.playbackRate = 2;
    for (const [time, expected] of [[3, ""], [4, "B"], [6, ""], [1, "A"]]) {
        p.video.currentTime = time;
        assert.equal(p.advance().text, expected);
    }
    p.video.paused = true;
    p.video.seeking = true;
    p.events.seeking();
    assert.equal(p.sent.at(-1).text, "");
    p.video.seeking = false;
    p.events.seeked();
    assert.equal(p.sent.at(-1).text, "A");
    track.mode = "disabled";
    events.change();
    assert.equal(p.sent.at(-1).active, false);
    const ticks = p.counts.ticks;
    p.advance();
    assert.equal(p.counts.ticks, ticks);
    p.events.pagehide();
    assert.deepEqual(Object.keys(events), []);
});

test("HTML5 secondary cues require a showing labelled track with identical timing", () => {
    const p = page(false);
    const make = (label, text, startTime=1, mode="showing") => ({
        label, kind:"subtitles", mode, activeCues:[{startTime, endTime:3, text}]
    });
    const trans = make("English (Translation)", "Translated");
    const rom = make("Romaji","Romanized");
    p.video.textTracks.push(trans, make("Original", "Main"), rom, make("Unknown", "Other"));
    const first = p.advance();
    assert.equal(first.text, "Main");
    assert.equal(first.romanization, "Romanized");
    assert.equal(first.translation, "Translated");
    trans.activeCues[0].startTime = 0;
    rom.activeCues[0].text = " Main ";
    p.events.pause();
    assert.equal(p.sent.at(-1).translation, undefined);
    assert.equal(p.sent.at(-1).romanization, undefined);
    trans.activeCues[0].startTime = 1;
    rom.mode = "hidden";
    assert.equal(p.advance().romanization, undefined);
    p.video.seeking = true;
    assert.equal(p.advance().translation, undefined);
    p.video.seeking = false;
    p.video.currentTime = 3;
    assert.equal(p.advance().translation, undefined);
    p.video.currentTime = 1;
    assert.equal(p.advance().translation, "Translated");
    p.events.pagehide();
    assert.equal(p.sent.at(-1).translation, undefined);
});

test("Returning from a hidden YouTube seek suppresses stale rendered words", () => {
    const p = page();
    p.context.brimTimeline = () => t => t >= 4 ? "B" : "A";
    p.events["brimdeck:timing"]({detail:{id:"one",raw:"valid"}});
    p.segments.push({textContent:"A",getClientRects:()=>[1]});
    assert.equal(p.advance().text, "A");
    p.context.document.hidden = true;
    p.video.seeking = true;
    p.events.seeking();
    p.video.currentTime = 5;
    p.video.seeking = false;
    p.events.seeked();
    assert.equal(p.sent.at(-1).text, "B");
    p.context.document.hidden = false;
    p.events.visibilitychange();
    assert.notEqual(p.sent.at(-1).text, "A");
    p.segments[0].textContent = "B";
    assert.equal(p.advance().text, "B");
});

test("Native messages drop secondary rows before shortening oversized UTF8 captions", () => {
    let receive;
    const output = [];
    const runtime = {
        id: "test",
        onMessage: { addListener(fn) { receive = fn; } },
        connectNative: () => ({onDisconnect:{addListener(){}}, postMessage: m => output.push(m)})
    };
    vm.runInNewContext(fs.readFileSync(__dirname + "/extension/worker.js", "utf8"), {
        navigator: { brave:true }, chrome: { runtime, action: { onClicked: { addListener() {} } } },
        clearTimeout() {}, setTimeout() {}, TextEncoder
    });
    const send = fields => receive(fields,{id:"test",tab:{},frameId:0});
    const main = "界".repeat(1024);
    send({text:main, translation:main, romanization:main});
    assert.equal(output[0]?.text, main);
    assert.ok(Buffer.byteLength(JSON.stringify(output[0])) < 8192);
    send({text:"😀".repeat(3000),translation:"T",romanization:"R"});
    const cut = output[1];
    assert.ok(cut.text.length > 0 && cut.text.endsWith("😀"));
    assert.ok(Buffer.byteLength(JSON.stringify(cut)) < 8192);
    assert.equal(cut.translation,undefined);
    assert.equal(cut.romanization,undefined);
    send({title:main.repeat(3),text:"oversize"});
    assert.equal(output.length,2);
    send({text:"A",translation:"B",romanization:"C"});
    assert.equal(output.at(-1).translation,"B");
    assert.equal(output.at(-1).romanization,"C");
});

test("YouTube Music only forwards the current synchronized lyric row and clears on tab changes", () => {
    const p = page(true, false, "music.youtube.com");
    let list, active;
    const pane = p.player.pane = {
        getAttribute: key => key === "page-type" ? "MUSIC_PAGE_TYPE_TRACK_LYRICS" : null,
        querySelector: key => key === ".synced-lyrics-vlist" ? list : { textContent:"Plain whole track" }
    };
    p.events.loadedmetadata();
    assert.equal(p.advance(), undefined);
    const main = { textContent: "A" };
    const roman = { textContent: "Reading" };
    const translation = { textContent: "Translation" };
    active = { querySelector: key => key.includes("romaji") ? roman :
        key.includes("translation") ? translation : main };
    list = { querySelector: key => key === ".synced-line.current .text-lyrics" && active };
    p.change(pane);
    const first = p.sent.at(-1);
    assert.equal(first?.text, "A");
    assert.equal(first.romanization, "Reading");
    assert.equal(first.translation, "Translation");
    pane.hidden = true;
    p.change(pane);
    assert.equal(p.sent.at(-1).active, false);
    pane.hidden = false;
    p.change(pane);
    assert.equal(p.sent.at(-1).text, "A");
    p.segments.push({textContent:"CC", getClientRects:()=>[1]});
    p.toggle(true);
    assert.equal(p.sent.at(-1).text, "CC");
    assert.equal(p.sent.at(-1).translation, undefined);
    p.toggle(false);
    assert.equal(p.sent.at(-1).text, "A");
    p.context.document.hidden = true;
    p.video.currentTime = 3;
    const row = active;
    active = null;
    p.change(list);
    assert.equal(p.sent.at(-1).text, "");
    assert.equal(p.sent.at(-1).translation, undefined);
    p.video.currentTime = 4;
    main.textContent = "B";
    active = row;
    p.change(list);
    assert.equal(p.sent.at(-1).text, "B");
    p.context.location.search = "?v=two";
    assert.notEqual(p.advance().text, "B");
    main.textContent = "C";
    p.change(list);
    assert.equal(p.sent.at(-1).text, "C");
    p.video.seeking = true;
    p.events.seeking();
    p.video.seeking = false;
    p.events.seeked();
    assert.notEqual(p.sent.at(-1).text, "C");
    list = null;
    p.change(pane);
    assert.equal(p.sent.at(-1).active, false);
    const ticks = p.counts.ticks;
    p.advance();
    assert.equal(p.counts.ticks, ticks);
});
