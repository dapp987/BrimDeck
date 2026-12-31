// YouTube may stop updating caption elements while the video continues playing.
// Observe only caption responses already requested by this player. Never replay a
// request or forward its URL, headers, cookies or parameters to the extension.
(() => {
    let generation = 0;
    function observe(input) {
        const path = typeof input === "string" ? input : input?.url ?? input?.href;
        if (typeof path !== "string" || !path.includes("/api/timedtext")) return;
        const url = new URL(path, location.href);
        const id = url.searchParams.get("v");
        if (url.origin !== location.origin || url.pathname !== "/api/timedtext" ||
            !id || id !== new URL(location.href).searchParams.get("v")) return;
        const token = ++generation;
        const deliver = raw => {
            if (generation !== token || new URL(location.href).searchParams.get("v") !== id ||
                typeof raw !== "string" || raw.length > 4194304) return;
            document.dispatchEvent(new CustomEvent("brimdeck:timing", { detail: { id, raw } }));
        };
        deliver("");
        return deliver;
    }

    const open = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function (...args) {
        const result = Reflect.apply(open, this, args);
        try {
            const deliver = observe(args[1]);
            if (deliver) this.addEventListener("load", () => {
                try {
                    if (this.status !== 200) return;
                    if (this.responseType === "json") deliver(JSON.stringify(this.response));
                    else if (this.responseType === "arraybuffer") deliver(new TextDecoder().decode(this.response));
                    else deliver(this.responseText);
                } catch { /* Unknown response type. Leave the visible reader in control. */ }
            }, {once: true});
        } catch { /* Observation must never interfere with playback. */ }
        return result;
    };

    const fetch = window.fetch;
    window.fetch = function (...args) {
        const result = Reflect.apply(fetch, this, args);
        try {
            const deliver = observe(args[0]);
            if (deliver) result.then(response => {
                if (response.ok && !(Number(response.headers?.get("content-length")) > 4194304))
                    return response.clone().text().then(deliver);
            }).catch(() => {});
        } catch { /* Keep the original promise and response intact. */ }
        return result;
    };
})();
