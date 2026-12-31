using BrimDeck.Core;
using System.Text.Json;

internal static class BrowserCaptionTests
{
    public static async Task Run(Action<string, bool> check)
    {
        var now = DateTimeOffset.UtcNow;
        var song = new MediaTrack { AppId = "Chrome", Title = "Demo", Artist = "Test", State = MediaState.Playing,
            End = TimeSpan.FromSeconds(20), PositionAt = now, ReportedPosition = TimeSpan.FromSeconds(1), Rate = 2 };
        var captions = new BrowserCaptions();
        void Send(int sequence, double position, string text, bool paused = false, string media = "one",
            bool active = true, string session = "tab", int age = 0)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { browser = "chrome", session, media, sequence,
                at = now.AddMilliseconds(-age).ToUnixTimeMilliseconds(), title = "Demo", artist = "Test",
                duration = 20, position, paused, active, text });
            captions.Receive(bytes, now);
        }
        var bilingual = new BrowserCaptions();
        bilingual.Receive(JsonSerializer.SerializeToUtf8Bytes(new { browser = "chrome", session = "tab", media = "one",
            sequence = 1, at = now.ToUnixTimeMilliseconds(), title = "Demo", artist = "Test", duration = 20,
            position = 1, paused = false, active = true, text = "A", romanization = "R", translation = "T" }), now);
        var activePair = bilingual.Match(song, now);
        check("Browser secondary rows expire with their exact active cue",
            activePair is { Text: "A", Romanization: "R", Translation: "T" }
            && bilingual.Match(song, now.AddSeconds(2), previous: activePair) is { Text: "", Romanization: null, Translation: null }
            && bilingual.Match(song with { Title = "Other" }, now) == null);
        var hinted = new BrowserCaptions();
        void Hint(int sequence, string media, bool music, bool seeking = false) =>
            hinted.Receive(JsonSerializer.SerializeToUtf8Bytes(new { browser = "chrome", session = "tab", media, sequence,
                at = now.ToUnixTimeMilliseconds(), title = "Demo", artist = "Test", duration = 20, position = 1,
                paused = false, active = true, text = "", music, seeking }), now);
        Hint(1, "music", true);
        var musicGap = hinted.Match(song, now);
        Hint(2, "video", false, true);
        Hint(3, "music", true);
        check("Browser music hints follow only the matching media generation",
            musicGap is { Music: true, Text: "", Media: "music", Seeking: false } &&
            hinted.Match(song, now) is { Music: false, Media: "video", Seeking: true } &&
            hinted.Match(song with { Title = "Other" }, now) is null &&
            hinted.Match(song, now.AddSeconds(2)) is null);
        int wakes = 0;
        captions.Wake += () => Interlocked.Increment(ref wakes);
        captions.Receive("invalid"u8, now);
        Send(0, 1, "", active: false);
        check("Idle browser and disabled captions do not wake the UI", wakes == 0 && !captions.HasLiveSamples(now));
        Send(1, 1, "A");
        Send(1, 1, "duplicate");
        check("Only a fresh active browser frame wakes idle readers", wakes == 1 && captions.HasLiveSamples(now));
        check("Legacy caption frames remain video by default", captions.Match(song, now) is { Music: false, Seeking: false });
        check("Browser CC follows matching playback at 2x", captions.Current(song, now.AddMilliseconds(500)) == "A");
        check("Browser CC cannot follow another player or media", captions.Current(song with { AppId = "MSEdge" }, now) == null
            && captions.Current(song with { Title = "Next" }, now) == null);
        now = now.AddSeconds(1);
        Send(2, 3, "");
        check("Active caption gap hides provider text", captions.Current(song, now) == "");
        now = now.AddMilliseconds(500);
        Send(3, 4, "B");
        Send(2, 4, "late");
        check("Late cue cannot replace B", captions.Current(song, now) == "B");
        var pausedSong = song with { State = MediaState.Paused, ReportedPosition = TimeSpan.FromSeconds(4) };
        Send(4, 4, "B", true);
        check("Pause keeps active cue", captions.Current(pausedSong, now.AddSeconds(1)) == "B");
        var seek = pausedSong with { ReportedPosition = TimeSpan.FromSeconds(1) };
        check("Seek discards prior cue", captions.Current(seek, now) == null);
        Send(5, 1, "A", true);
        check("Seek back to A", captions.Current(seek, now) == "A");
        Send(6, 1, "new", true, "two");
        Send(7, 1, "old", true);
        check("Previous generation cannot replay", captions.Current(seek, now) == "new");
        var last = captions.Match(seek, now);
        var waiting = captions.Match(seek, now.AddMilliseconds(2000), previous: last);
        check("Throttled CC drops stale words without flashing the title",
            last is { Text: "new" } && waiting is { Text: "", Media: "two" } &&
            captions.Match(seek, now.AddMilliseconds(2000)) == null &&
            captions.Match(seek with { Title = "Other" }, now.AddMilliseconds(2000), previous: last) == null);
        check("A seek mismatch cannot display an old line or reset the same media",
            captions.Match(pausedSong, now, previous: last) is { Text: "", Seeking: true });
        var mismatch = captions.Match(pausedSong, now, previous: last);
        check("Persistent clock mismatch restores provider", captions.Match(pausedSong, now.AddSeconds(2), previous: mismatch) == null);
        Send(8, 1, "", true, "two", false);
        check("Explicit CC off bypasses the heartbeat grace period", captions.Match(seek, now, previous: last) == null);
        check("Disabling CC lets readers sleep", !captions.HasLiveSamples(now));
        check("CC disabled restores provider", captions.Current(seek, now) == null);
        Send(9, 1, "old", true, "two", age: 3000);
        check("Expired message ignored", captions.Current(seek, now) == null);
        Send(10, 1, "fresh", true, "two");
        check("Disconnected caption readers sleep after the last heartbeat", !captions.HasLiveSamples(now.AddMilliseconds(1601)));
        check("Disconnected CC eventually clears even the indicator", captions.Match(seek, now.AddSeconds(4), previous: last) == null);
        check("Missing heartbeat restores provider", captions.Current(seek, now.AddSeconds(3)) == null);
        Send(11, 1, "fresh", true, "two");

        check("New session requires fresh browser data", captions.Current(seek, now, now.ToUnixTimeMilliseconds() + 1) == null);
        Send(1, 1, "duplicate", true, session: "other");
        check("Ambiguous tabs fall back", captions.Current(seek, now) == null);
        // A background tab can be silent past the indicator deadline while a different tab keeps ticking.
        now = now.AddSeconds(4);
        check("Expired tabs no longer compete for the session", captions.Match(seek, now) is null);
        Send(12, 1, "retired", true, "one");
        check("Retired caption generations stay retired after background expiry", captions.Match(seek, now) is null);
        Send(13, 1, "resumed", true, "two");
        check("The current background generation can resume after expiry", captions.Match(seek, now) is { Text: "resumed" });

        var playback = song with { PositionAt = now };
        Send(14, 1, "A", media: "two");
        var before = captions.Match(playback, now);
        now = now.AddMilliseconds(1800);
        var delayed = captions.Match(playback, now, previous: before);
        Send(15, 4.6, "B", media: "two");
        Send(2, 4.6, "paused", true, session: "other");
        check("Background CC recovers at double speed without borrowing a paused tab",
            before is { Text: "A" } && delayed is { Text: "" } &&
            captions.Match(playback, now, previous: delayed) is { Text: "B", Session: "tab" } &&
            captions.Match(playback with { Source = "Aeri", AppId = "ytm-rs.exe" }, now) is null);
        var brave = new BrowserCaptions();
        brave.Receive(JsonSerializer.SerializeToUtf8Bytes(new { browser = "brave", session = "tab", media = "one", sequence = 1,
            at = now.ToUnixTimeMilliseconds(), title = "Demo", artist = "Test", duration = 20, position = 1, paused = true,
            active = true, text = "HTML" }), now);
        check("Brave matches browser and profile app IDs without absorbing other players",
            brave.Current(seek with { AppId = "Brave" }, now) == "HTML"
            && brave.Current(seek with { AppId = "brave.exe" }, now) == "HTML"
            && brave.Current(seek with { AppId = "Brave.UserData.Profile1" }, now) == "HTML"
            && brave.Current(seek with { AppId = "Brave.Music.exe" }, now) == null
            && brave.Current(seek with { AppId = "NotBrave.UserData.Profile1" }, now) == null);
        check("Packaged Brave-prefixed app cannot claim browser captions by display name",
            brave.Current(seek with { AppId = "Brave.Music_123456789abcd!App", Source = "Brave" }, now) == null);
        if (!OperatingSystem.IsWindows()) return;

        var receiver = new BrowserCaptions();
        string name = "BrimDeck.Lyrics.QA." + Guid.NewGuid().ToString("N");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var listener = receiver.ListenAsync(name, timeout.Token);
        using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.Out,
            System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(timeout.Token);
        var frame = JsonSerializer.SerializeToUtf8Bytes(new { browser = "chrome", session = "tab", media = "one", sequence = 1,
            at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), title = "Demo", artist = "Test",
            duration = 20, position = 1, paused = true, active = true, text = "A" });
        await pipe.WriteAsync("bad json\n"u8.ToArray(), timeout.Token);
        await pipe.WriteAsync(frame.AsMemory(0, 10), timeout.Token);
        await pipe.WriteAsync(frame.AsMemory(10), timeout.Token);
        await pipe.WriteAsync("\n"u8.ToArray(), timeout.Token);
        while (receiver.Current(seek, DateTimeOffset.UtcNow) != "A") await Task.Delay(10, timeout.Token);
        timeout.Cancel();
        await listener;
        check("Same-user caption pipe accepts fragmented frames after malformed input and stops", listener.IsCompletedSuccessfully);
    }
}
