(() => {
    if (globalThis.brimCaptions) return;
    globalThis.brimCaptions = true;
    const youtube = /(^|\.)youtube\.com$/.test(location.hostname);
    const musicSite = location.hostname === "music.youtube.com";
    // Do not infer an artist by splitting the title or send the page address.
    const officialMusic = /\bofficial\s+(?:music\s+video|audio|lyrics?\s+video)\b/i;
    const newId = () => crypto.getRandomValues(new Uint32Array(4)).join("-");
    const session = newId();
    let sequence = 0, media, source, current, previous, observed, timer;
    let lastSegments = new WeakMap(), staleSegments = new WeakMap(), seeking = false;
    const clean = text => text?.replace(/\s+/g, " ").trim() || "";
    const observer = new MutationObserver(sample);

    let running = false, button, watchedPlayer;
    const controls = new MutationObserver(sample);
    const structure = new MutationObserver(records => {
        // Ignore unrelated player mutations such as the elapsed time readout.
        for (const record of records) {
            for (const node of record.addedNodes) {
                const selector = ".ytp-subtitles-button, .ytp-caption-window-container, #ytp-caption-window-container, video.html5-main-video";
                if (node.matches?.(selector) || node.querySelector?.(selector)) return sample();
            }
        }
    });

    function watchPlayer(player, cc) {
        if (cc !== button) {
            controls.disconnect();
            if (cc) controls.observe(cc, { attributes: true, attributeFilter: ["aria-pressed"] });
            button = cc;
        }
        if (player !== watchedPlayer) {
            structure.disconnect();
            if (player) structure.observe(player, { childList: true, subtree: true });
            watchedPlayer = player;
        }
    }

    // Keep one selected track in this tab. The page cannot publish arbitrary
    // host frames. Only a time lookup for the current CC-enabled video is used.
    let timing;
    if (youtube) document.addEventListener("brimdeck:timing", event => {
        const { id, raw } = event.detail || {};
        if (typeof id !== "string" || !id || id !== new URL(location.href).searchParams.get("v") ||
            typeof raw !== "string" || raw.length > 4194304) return;
        const lookup = raw && globalThis.brimTimeline?.(raw);
        timing = lookup ? { id, lookup } : null;
        if (timing && document.hidden && timer) sample(true);
    });

    let sentAt = 0;
    function send(fields) {
        if (!chrome.runtime?.id) return stop();
        sentAt = Date.now();
        chrome.runtime.sendMessage({ ...fields, session, media, sequence: ++sequence, at: sentAt })
            .catch(stop);
    }

    function clear() {
        if (previous) send({ ...previous, active: false, text: "" });
        previous = null;
    }

    function showing(video) {
        return [...video.textTracks].find(track =>
            track.mode === "showing" && ["subtitles", "captions"].includes(track.kind));
    }

    function sample(heartbeat = false) {
        if (!running) return;
        const player = youtube && document.querySelector("#movie_player");
        const cc = player && player.querySelector(".ytp-subtitles-button");
        if (youtube) {
            const enabled = cc?.getAttribute("aria-pressed") === "true";
            watchPlayer(enabled ? null : player, cc);
            if (!enabled) {
                clearInterval(timer);
                timer = null;
                observer.disconnect();
                observed = null;
                return clear();
            }
        }
        if (!timer) timer = setInterval(() => sample(true), 500);
        const videos = youtube ? [] : [...document.querySelectorAll("video, audio")].filter(v => !v.ended && showing(v));
        const video = youtube ? player?.querySelector("video.html5-main-video")
            : videos.find(v => !v.paused) || videos[0];
        const container = player && player.querySelector(".ytp-caption-window-container, #ytp-caption-window-container");
        if (container !== observed) {
            observer.disconnect();
            if (container) observer.observe(container, { childList: true, subtree: true, characterData: true });
            observed = container;
        }
        const identity = youtube ? new URL(location.href).searchParams.get("v") || location.pathname : video?.currentSrc;
        if (current !== video || source !== identity) {
            if (youtube) staleSegments = lastSegments;
            if (timing && timing.id !== identity) timing = null;
            clear();
            current = video;
            source = identity;
            media = newId();
        }
        if (!video || video.ended || player?.classList?.contains("ad-showing")) return clear();
        let text;
        const track = (!youtube || document.hidden) && showing(video);
        if (youtube && document.hidden && !track && timing?.id === identity) {
            text = timing.lookup(video.currentTime);
        } else if (youtube && !track) {
            if (!container) return clear();
            // The SPA can leave the previous frame mounted across navigation or a seek.
            // Rolling captions refresh one segment at a time, including on reused nodes.
            if (video.seeking && !seeking) staleSegments = lastSegments;
            seeking = video.seeking;
            const segments = [...container.querySelectorAll(".ytp-caption-segment")];
            lastSegments = new WeakMap(segments.map(node => [node, node.textContent]));
            text = segments.filter(node => {
                if (staleSegments.get(node) === node.textContent) return false;
                staleSegments.delete(node);
                // A hidden tab can keep updating text without painting any boxes.
                return document.hidden || node.getClientRects().length;
            })
                .map(node => node.textContent).join(" ");
        } else {
            if (!track) return clear();
            track.addEventListener?.("cuechange", sample);
            // Brave can retain the previous active cue on a paused seek to its exact end.
            const position = video.currentTime;
            text = [...(track.activeCues || [])]
                .filter(cue => cue.startTime <= position && position < cue.endTime)
                .map(cue => cue.getCueAsHTML?.().textContent ?? cue.text).join(" ");
        }
        const metadata = navigator.mediaSession?.metadata;
        const title = clean(metadata?.title || document.title.replace(/ - YouTube$/, "")).slice(0, 384);
        const fields = {
            title,
            music: musicSite || video.tagName === "AUDIO" || (youtube && officialMusic.test(title)),
            seeking: !!video.seeking,
            artist: clean(metadata?.artist).slice(0, 256),
            duration: Number.isFinite(video.duration) ? video.duration : 0,
            position: video.currentTime, paused: video.paused, active: true,
            text: video.seeking ? "" : clean(text).slice(0, 1024)
        };
        if (!fields.title) return clear();
        if (previous && heartbeat !== true &&
            previous.title === fields.title && previous.artist === fields.artist &&
            previous.music === fields.music && previous.seeking === fields.seeking &&
            previous.text === fields.text && previous.paused === fields.paused &&
            Math.abs(previous.position - fields.position) < 1) return;
        previous = fields;
        send(fields);
    }

    function stop() {
        running = false;
        watchPlayer(null, null);
        clearInterval(timer);
        timer = null;
        observed = null;
        observer.disconnect();
        previous = null;
    }
    for (const event of ["play", "pause", "seeking", "seeked", "ended", "loadedmetadata", "emptied"])
        document.addEventListener(event, sample, true);
    // Brave can delay a background tab's interval for several seconds. Use
    // playback events for missed heartbeats and hidden cue changes only.
    let checkedAt = 0;
    document.addEventListener("timeupdate", () => {
        if (!timer || !current || current.paused) return;
        const now = Date.now();
        if (now - checkedAt < 100) return;
        checkedAt = now;
        if (now - sentAt >= 750) sample(true);
        else if (timing && document.hidden && previous && !current.seeking &&
            timing.lookup(current.currentTime) !== previous.text) sample();
    }, true);
    if (youtube) {
        document.addEventListener("visibilitychange", () => { if (timer) sample(true); });
        document.addEventListener("DOMContentLoaded", sample, { once: true });
        document.addEventListener("yt-navigate-finish", sample, true);
        document.addEventListener("yt-player-updated", sample, true);
    }
    function start() {
        if (running) return;
        running = true;
        sample();
    }
    addEventListener("pageshow", start);
    addEventListener("pagehide", () => { clear(); stop(); });
    start();
})();
