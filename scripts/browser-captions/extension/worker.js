const browser = navigator.brave || navigator.userAgentData?.brands.some(b => b.brand === "Brave")
    ? "brave" : navigator.userAgent.includes("Edg/") ? "msedge" : "chrome";

chrome.action.onClicked.addListener(tab => {
    chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ["captions.js"] })
        .catch(() => {}); // Browser-internal pages do not allow injection.
});

let port, idle, retryAt = 0;
chrome.runtime.onMessage.addListener((frame, sender) => {
    if (!sender.tab || sender.frameId !== 0 || sender.id !== chrome.runtime.id || Date.now() < retryAt) return;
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
    port.postMessage({ ...frame, browser });
    clearTimeout(idle);
    idle = setTimeout(() => { port?.disconnect(); port = null; }, 5000);
});
