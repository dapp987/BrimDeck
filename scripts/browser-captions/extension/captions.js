(() => {
    if (globalThis.brimCaptions) return;
    globalThis.brimCaptions = true;
    const youtube = /(^|\.)youtube\.com$/.test(location.hostname);
    const newId = () => crypto.getRandomValues(new Uint32Array(4)).join("-");
    const session = newId();
    let sequence = 0, media, source, current, previous, observed, timer;
    let lastSegments = new WeakMap(), staleSegments = new WeakMap(), seeking = false;
    const clean = text => text?.replace(/\s+/g, " ").trim() || "";
    const observer = new MutationObserver(sample);

    function send(fields) {
        if (!chrome.runtime?.id) return stop();
        chrome.runtime.sendMessage({ ...fields, session, media, sequence: ++sequence, at: Date.now() })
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
        if (!timer) return;
        const player = youtube && document.querySelector("#movie_player");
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
            clear();
            current = video;
            source = identity;
            media = newId();
        }
        if (!video || video.ended || player?.classList?.contains("ad-showing")) return clear();
        let text;
        if (youtube) {
            const cc = player.querySelector(".ytp-subtitles-button");
            if (!container || cc?.getAttribute("aria-pressed") !== "true") return clear();
            // The SPA can leave the previous frame mounted across navigation or a seek.
            // Rolling captions refresh one segment at a time, including on reused nodes.
            if (video.seeking && !seeking) staleSegments = lastSegments;
            seeking = video.seeking;
            const segments = [...container.querySelectorAll(".ytp-caption-segment")];
            lastSegments = new WeakMap(segments.map(node => [node, node.textContent]));
            text = segments.filter(node => {
                if (staleSegments.get(node) === node.textContent) return false;
                staleSegments.delete(node);
                return node.getClientRects().length;
            })
                .map(node => node.textContent).join(" ");
        } else {
            const track = showing(video);
            track.addEventListener?.("cuechange", sample);
            // Brave can retain the previous active cue on a paused seek to its exact end.
            const position = video.currentTime;
            text = [...(track.activeCues || [])]
                .filter(cue => cue.startTime <= position && position < cue.endTime)
                .map(cue => cue.getCueAsHTML?.().textContent ?? cue.text).join(" ");
        }
        const metadata = navigator.mediaSession?.metadata;
        const fields = {
            title: clean(metadata?.title || document.title.replace(/ - YouTube$/, "")).slice(0, 384),
            artist: clean(metadata?.artist).slice(0, 256),
            duration: Number.isFinite(video.duration) ? video.duration : 0,
            position: video.currentTime, paused: video.paused, active: true,
            text: video.seeking ? "" : clean(text).slice(0, 1024)
        };
        if (!fields.title) return clear();
        if (previous && heartbeat !== true &&
            previous.title === fields.title && previous.artist === fields.artist &&
            previous.text === fields.text && previous.paused === fields.paused &&
            Math.abs(previous.position - fields.position) < 1) return;
        previous = fields;
        send(fields);
    }

    function stop() {
        clearInterval(timer);
        timer = null;
        observed = null;
        observer.disconnect();
        previous = null;
    }
    for (const event of ["play", "pause", "seeking", "seeked", "ended", "timeupdate", "loadedmetadata"])
        document.addEventListener(event, sample, true);
    function start() {
        if (timer) return;
        timer = setInterval(() => sample(true), 500);
        sample();
    }
    addEventListener("pageshow", start);
    addEventListener("pagehide", () => { clear(); stop(); });
    start();
})();
