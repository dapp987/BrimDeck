const browser = navigator.brave || navigator.userAgentData?.brands.some(b => b.brand === "Brave")
    ? "brave" : navigator.userAgent.includes("Edg/") ? "msedge" : "chrome";

chrome.action.onClicked.addListener(tab => {
    chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ["captions.js"] })
        .catch(() => {}); // Browser-internal pages do not allow injection.
});

// The native host closes its pipe on an 8192-byte payload. Preserve the
// primary cue, trimming only when the remaining message would still overflow.
function bounded(frame) {
    const message = { ...frame, browser };
    const fits = () => {
        const json = JSON.stringify(message);
        return json.length <= 2730 || new TextEncoder().encode(json).length < 8192;
    };
    if (fits()) return message;
    for (const key of ["translation", "romanization"]) {
        if (!(key in message)) continue;
        delete message[key];
        if (fits()) return message;
    }
    if (typeof message.text !== "string") return;
    const points = Array.from(message.text);
    let lo = 0, hi = points.length;
    while (lo < hi) {
        const mid = Math.ceil((lo + hi) / 2);
        message.text = points.slice(0, mid).join("");
        if (fits()) lo = mid;
        else hi = mid - 1;
    }
    if (!lo) return;
    message.text = points.slice(0, lo).join("");
    return message;
}

let port, idle, retryAt = 0;
chrome.runtime.onMessage.addListener((frame, sender) => {
    if (!sender.tab || sender.frameId !== 0 || sender.id !== chrome.runtime.id || Date.now() < retryAt) return;
    const message = bounded(frame);
    if (!message) return;
    if (!port) {
        const host = browser === "brave" ? "org.brimdeck.captions_brave" : "org.brimdeck.captions";
        const connection = chrome.runtime.connectNative(host);
        connection.onDisconnect.addListener(() => {
            void chrome.runtime.lastError;
            if (port === connection) {
                port = null;
                retryAt = Date.now() + 3000;
            }
        });
        port = connection;
    }
    port.postMessage(message);
    clearTimeout(idle);
    idle = setTimeout(() => { port?.disconnect(); port = null; }, 5000);
});
