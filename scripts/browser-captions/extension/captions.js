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
    let musicTracks;
    const liveTracks = new Set();
    const lyricsObserver = new MutationObserver(sample);
    let watchedPane, watchedList;

    function watchLyrics(pane) {
        const list = pane?.getAttribute("page-type") === "MUSIC_PAGE_TYPE_TRACK_LYRICS" && !pane.hidden
            ? pane.querySelector(".synced-lyrics-vlist") : null;
        if (pane !== watchedPane || list !== watchedList) {
            lyricsObserver.disconnect();
            // Keep listening for the list to mount even when playback polling sleeps.
            if (pane) lyricsObserver.observe(pane, {
                childList: true, subtree: true, attributes: true, attributeFilter: ["page-type", "hidden"]
            });
            if (list) lyricsObserver.observe(list, {
                subtree: true, characterData: true, attributes: true, attributeFilter: ["class"]
            });
            watchedPane = pane;
            watchedList = list;
        }
        return list;
    }

    function readLyrics(list) {
        const row = list.querySelector(".synced-line.current .text-lyrics");
        const text = clean(row?.querySelector(".lyric, .lyrics, .primary")?.textContent ??
            Array.from(row?.childNodes || [])
                .filter(node => !node.matches?.(".romaji, .romanization, .pinyin, .translation"))
                .map(node => node.textContent).join(""));
        lastSegments = row ? new WeakMap([[row, text]]) : new WeakMap();
        if (!text || staleSegments.get(row) === text) return { text: "" };
        staleSegments.delete(row);
        const result = { text };
        const reading = clean(row.querySelector(".romaji, .romanization, .pinyin")?.textContent).slice(0, 1024);
        const translation = clean(row.querySelector(".translation")?.textContent).slice(0, 1024);
        if (reading && reading !== text) result.romanization = reading;
        if (translation && translation !== text && translation !== reading) result.translation = translation;
        return result;
    }

    function watchMusicTracks(tracks) {
        if (tracks === musicTracks) return;
        musicTracks?.removeEventListener?.("change", sample);
        musicTracks = tracks;
        musicTracks?.addEventListener?.("change", sample);
    }

    function watchCues(tracks) {
        for (const old of liveTracks) {
            if (tracks?.includes(old)) continue;
            old.removeEventListener?.("cuechange", sample);
            liveTracks.delete(old);
        }
        for (const track of tracks || []) {
            if (liveTracks.has(track)) continue;
            track.addEventListener?.("cuechange", sample);
            liveTracks.add(track);
        }
    }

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
        if (previous) {
            const { romanization, translation, ...old } = previous;
            send({ ...old, active: false, text: "" });
        }
        previous = null;
    }

    function showing(track) {
        return track.mode === "showing" && (track.kind === "subtitles" || track.kind === "captions");
    }

    function role(track) {
        const label = clean(track.label);
        if (/^(?:romaji|romanization|romanisation|pinyin)$/i.test(label)) return "romanization";
        if (/^translation$|\(translation\)$/i.test(label)) return "translation";
    }

    function currentCues(track, position) {
        // Brave can retain a cue on a paused seek to its exact end.
        return [...(track.activeCues || [])].filter(cue =>
            cue.startTime <= position && position < cue.endTime);
    }

    const cueText = cue => clean(cue.getCueAsHTML?.().textContent ?? cue.text);

    function readTracks(tracks, position) {
        const primary = tracks.find(track => !role(track)) || tracks[0];
        const cues = currentCues(primary, position);
        const result = { text: clean(cues.map(cueText).join(" ")) };
        // Only align one-to-one rows. Language names or neighbouring lines alone
        // do not establish that a cue is an alternate rendering of this text.
        if (tracks.length === 1 || cues.length !== 1 || !result.text || role(primary)) return result;
        const [main] = cues;
        for (const track of tracks) {
            const key = role(track);
            if (!key || result[key]) continue;
            const active = currentCues(track, position);
            if (active.length !== 1 || active[0].startTime !== main.startTime ||
                active[0].endTime !== main.endTime) continue;
            const alternate = cueText(active[0]).slice(0, 1024);
            if (alternate && alternate !== result.text && alternate !== result.romanization &&
                alternate !== result.translation) result[key] = alternate;
        }
        return result;
    }

    function sample(heartbeat = false) {
        if (!running) return;
        const player = youtube && document.querySelector("#movie_player");
        const cc = player && player.querySelector(".ytp-subtitles-button");
        // Music may expose a timed track without a CC control. Never infer
        // timings from an unsynced lyrics panel or enable a track ourselves.
        const musicVideo = musicSite && (player?.querySelector("video.html5-main-video") ||
            document.querySelector("ytmusic-player video, ytmusic-player audio"));
        if (musicSite) watchMusicTracks(musicVideo?.textTracks);
        const lyrics = musicSite && watchLyrics(document.querySelector(
            'ytmusic-tab-renderer[page-type="MUSIC_PAGE_TYPE_TRACK_LYRICS"]') ||
            document.querySelector("ytmusic-tab-renderer:not([hidden])"));
        const ccEnabled = youtube && cc?.getAttribute("aria-pressed") === "true";
        if (youtube) {
            const enabled = ccEnabled || lyrics ||
                (musicSite && Array.from(musicTracks || []).some(showing));
            watchPlayer(enabled ? null : player, cc);
            if (!enabled) {
                watchCues();
                clearInterval(timer);
                timer = null;
                observer.disconnect();
                observed = null;
                return clear();
            }
        }
        if (!timer) timer = setInterval(() => sample(true), 500);
        const videos = youtube ? [] : [...document.querySelectorAll("video, audio")].filter(v => !v.ended && [...v.textTracks].some(showing));
        const video = youtube ? musicVideo || player?.querySelector("video.html5-main-video")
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
        if (!video || video.ended || player?.classList?.contains("ad-showing")) {
            watchCues();
            return clear();
        }
        if (youtube) {
            // This must also run when timing data is driving a hidden tab.
            if (video.seeking && !seeking) staleSegments = lastSegments;
            seeking = video.seeking;
        }
        let text, alternate;
        const tracks = (!youtube || musicSite || document.hidden) && [...video.textTracks].filter(showing);
        watchCues(tracks || null);
        if (tracks?.length) {
            alternate = readTracks(tracks, video.currentTime);
            text = alternate.text;
        } else if (lyrics && !ccEnabled) {
            alternate = readLyrics(lyrics);
            text = alternate.text;
        } else if (youtube && document.hidden && timing?.id === identity) {
            text = timing.lookup(video.currentTime);
        } else if (youtube) {
            if (!container) return clear();
            // The SPA can leave the previous frame mounted across navigation or a seek.
            // Rolling captions refresh one segment at a time, including on reused nodes.
            const segments = [...container.querySelectorAll(".ytp-caption-segment")];
            lastSegments = new WeakMap(segments.map(node => [node, node.textContent]));
            text = segments.filter(node => {
                if (staleSegments.get(node) === node.textContent) return false;
                staleSegments.delete(node);
                // A hidden tab can keep updating text without painting any boxes.
                return document.hidden || node.getClientRects().length;
            })
                .map(node => node.textContent).join(" ");
        } else return clear();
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
        if (fields.text && alternate?.romanization) fields.romanization = alternate.romanization;
        if (fields.text && alternate?.translation) fields.translation = alternate.translation;
        if (previous && heartbeat !== true &&
            previous.title === fields.title && previous.artist === fields.artist &&
            previous.music === fields.music && previous.seeking === fields.seeking &&
            previous.romanization === fields.romanization && previous.translation === fields.translation &&
            previous.text === fields.text && previous.paused === fields.paused &&
            Math.abs(previous.position - fields.position) < 1) return;
        previous = fields;
        send(fields);
    }

    function stop() {
        running = false;
        watchPlayer(null, null);
        watchCues();
        watchMusicTracks(null);
        watchLyrics(null);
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
