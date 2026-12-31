(() => {
    // Keep only the cue index. Neither the document nor its original JSON is
    // needed for a seek. Time is in milliseconds until the public lookup.
    const maxText = 1024;
    const validTime = n => Number.isSafeInteger(n) && n >= 0;

    function compile(events) {
        if (!Array.isArray(events) || events.length > 50000) return null;
        const rows = [];
        let remaining = 150000;
        for (const event of events) {
            if (!event || typeof event !== "object") return null;
            const { tStartMs: start, dDurationMs: duration, wWinId: window, segs } = event;
            // JSON3 includes window definitions alongside the actual cues.
            if (segs == null) continue;
            if (!Array.isArray(segs) || (remaining -= segs.length) < 0) return null;
            // An automatic track can include untimed markers. Skip just the
            // unusable interval without discarding the surrounding speech.
            if (!validTime(start) || !validTime(duration) || !validTime(start + duration) ||
                (window != null && !validTime(window))) continue;
            let offset = 0, text = "";
            const parts = [];
            for (const seg of segs) {
                if (typeof seg?.utf8 !== "string") return null;
                const next = seg.tOffsetMs ?? offset;
                if (!validTime(next) || next < offset) return null;
                offset = next;
                if (offset >= duration || text.length >= maxText) continue;
                text += seg.utf8.slice(0, maxText - text.length);
                parts.push({ at: start + offset, length: text.length });
            }
            // ASR often emits standalone newline appends. A formatting marker
            // must not extend a spoken cue into the next silence.
            if (!text.trim()) continue;
            rows.push({ start, end: start + duration, window, append: event.aAppend === 1 ||
                event.aAppend === true, text, parts });
        }
        if (!rows.length) return null;
        rows.sort((a, b) => a.start - b.start);
        const last = new Map();
        let prefixBudget = 4194304;
        for (const row of rows) {
            const previous = last.get(row.window);
            if (previous && previous.end >= row.start) {
                if (row.append) {
                    // Append only words already visible at this boundary.
                    const prefix = visible(previous, row.start);
                    // Bound retained history even for a pathological chain of tiny appends.
                    if ((prefixBudget -= prefix.length) < 0) return null;
                    row.text = prefix + row.text;
                    for (const part of row.parts) part.length += prefix.length;
                    if (row.parts[0].at > row.start)
                        row.parts.unshift({ at: row.start, length: prefix.length });
                    row.end = Math.max(previous.end, row.end);
                }
                if (row.window != null || row.append) previous.end = row.start;
            }
            last.set(row.window, row);
        }
        // Each lane holds non-overlapping intervals. Seeking in either direction
        // takes one binary search per simultaneous caption, even for long videos.
        const lanes = [];
        for (const row of rows) {
            if (row.end <= row.start) continue;
            let lane = lanes.find(items => items.at(-1).end <= row.start);
            if (!lane) {
                if (lanes.length >= 32) return null;
                lanes.push(lane = []);
            }
            lane.push(row);
        }
        return lanes;
    }

    function preceding(items, ms, field) {
        let lo = 0, hi = items.length;
        while (lo < hi) {
            const mid = (lo + hi) >>> 1;
            if (items[mid][field] <= ms) lo = mid + 1;
            else hi = mid;
        }
        return items[lo - 1];
    }

    function visible(row, ms) {
        const part = preceding(row.parts, ms, "at");
        if (!part) return "";
        // Roll forward rather than freezing on the first full window.
        return row.text.slice(Math.max(0, part.length - maxText), part.length);
    }

    function lookup(lanes) {
        return seconds => {
            if (!Number.isFinite(seconds) || seconds < 0) return null;
            // Correct multiplication roundoff at exact millisecond boundaries (1.001 s).
            const time = seconds * 1000;
            const ms = time + time * Number.EPSILON;
            if (lanes.length === 1) {
                const row = preceding(lanes[0], ms, "start");
                return row && ms < row.end ? visible(row, ms).replace(/\s+/g, " ").trim() : "";
            }
            const active = [];
            for (const lane of lanes) {
                const row = preceding(lane, ms, "start");
                if (row && ms < row.end) active.push(row);
            }
            return active.sort((a, b) => a.start - b.start)
                .map(row => visible(row, ms)).join(" ").replace(/\s+/g, " ").trim().slice(0, maxText);
        };
    }

    globalThis.brimTimeline = raw => {
        if (typeof raw !== "string" || raw.length > 4194304) return null;
        let data;
        try { data = JSON.parse(raw); }
        catch { return null; }
        const lanes = compile(data?.events);
        return lanes && lookup(lanes);
    };
})();
