const { spawn, spawnSync } = require("node:child_process");
const test = require("node:test");
const assert = require("node:assert/strict");
const net = require("node:net");
const { once } = require("node:events");
const path = require("node:path");

const hostPath = path.join(__dirname, "host/bin/Test/net10.0/BrimDeck.Captions.exe");
const nativePath = path.join(__dirname, "host/bin/NativeTest/BrimDeck.Captions.exe");

test("Enhanced caption host reports a native build without opening a pipe", () => {
    const result = spawnSync(nativePath, ["--check-native"], { timeout: 5000, encoding: "utf8" });
    assert.equal(result.status, 0, result.error?.message || result.stderr);
    assert.equal(result.stdout.trim(), "BrimDeck.Captions NativeAOT Test");
});

test("native host streams LF-delimited UTF8 frames and rejects invalid lengths", { timeout: 10000 }, t => exercise(t, hostPath));
test("NativeAOT caption host preserves framing and reconnects", { timeout: 10000 }, t => exercise(t, nativePath));

async function exercise(t, executable) {

    const server = net.createServer();
    server.listen("\\\\.\\pipe\\BrimDeck.Lyrics.Test");
    await once(server, "listening");
    t.after(() => server.close());
    const host = spawn(executable);
    t.after(() => host.kill());
    await once(host, "spawn");
    const line = JSON.stringify({ text: "字幕 A" });
    const data = Buffer.from(line);
    const header = Buffer.alloc(4);
    header.writeUInt32LE(data.length);
    const connection = once(server, "connection");
    host.stdin.write(Buffer.concat([header, data, header, data]));
    const [socket] = await connection;
    t.after(() => socket.destroy());
    const received = [];
    socket.on("data", chunk => received.push(chunk));
    while (Buffer.concat(received).length < 2 * (data.length + 1)) await once(socket, "data");
    socket.destroy();
    await once(socket, "close");
    const reconnected = once(server, "connection");
    const retry = setInterval(() => host.stdin.write(Buffer.concat([header, data])), 100);
    t.after(() => clearInterval(retry));
    const [again] = await reconnected;
    t.after(() => again.destroy());
    clearInterval(retry);
    const [bytes] = await once(again, "data");
    assert.equal(bytes.toString(), line + "\n");
    header.writeUInt32LE(8193);
    host.stdin.end(header);
    await once(again, "end");
    assert.equal(Buffer.concat(received).toString(), line + "\n" + line + "\n");
}
