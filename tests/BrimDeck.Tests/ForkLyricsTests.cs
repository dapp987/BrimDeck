using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using BrimDeck.Core;
using System.IO.Compression;

internal static class ForkLyricsTests
{
    public static async Task Run(string root, Action<string, bool> check)
    {
        var track = new MediaTrack { Source = "Aeri", Title = "Demo", Artist = "Test", End = TimeSpan.FromSeconds(20) };
        const string snapshot = """{"id":"demo","title":"Demo","artist":"Test","duration":20}""";
        var dir = Directory.CreateDirectory(Path.Combine(root, "lyrics_cache"));
        using (var gzip = new GZipStream(File.Create(Path.Combine(dir.FullName, "demo-0.json.gz")), CompressionMode.Compress))
        using (var writer = new StreamWriter(gzip))
            writer.Write("""{"version":2,"video_id":"demo","set":{"sources":[{"sync":"None","lines":[]},{"sync":"Line","lines":[{"start":1000,"dur":2000,"text":"A"},{"start":4000,"dur":2000,"text":"B"}]}]}}""");
        var lyrics = AeriLyrics.Read(track, snapshot, root);
        check("Aeri cache matches active song and respects millisecond boundaries",
            lyrics != null && lyrics.At(1).Current == "A" && lyrics.At(3).Current == "♪" && lyrics.At(4).Current == "B"
            && lyrics.At(6).Current == "♪" && lyrics.At(1.5).Current == "A"
            && AeriLyrics.Read(track with { Title = "Next" }, snapshot, root) == null);
        var paused = track with { State = MediaState.Paused, ReportedPosition = TimeSpan.FromSeconds(1) };
        var later = paused.PositionAt.AddSeconds(1.5);
        check("Aeri follows pause, double speed and seek on the media timeline",
            lyrics!.At(paused, later).Current == "A" &&
            lyrics.At(paused with { State = MediaState.Playing, Rate = 2 }, later).Current == "B" &&
            lyrics.At(paused, later).Current == "A");
        check("Aeri only accepts its Windows session and matching metadata",
            AeriLyrics.IsAeri(track with { Source = "", AppId = @"C:\Apps\ytm-rs.exe" }) &&
            !AeriLyrics.IsAeri(track with { Source = "NotAeri" }) &&
            AeriLyrics.Read(track with { Artist = "Other" }, snapshot, root) == null &&
            AeriLyrics.Read(track with { End = TimeSpan.FromSeconds(50) }, snapshot, root) == null &&
            AeriLyrics.Read(track, "{", root) == null);
        var custom = Directory.CreateDirectory(Path.Combine(root, "lyrics_custom"));
        string path = Path.Combine(custom.FullName, "demo.json.gz");
        void Save(string json)
        {
            using var gzip = new GZipStream(File.Create(path), CompressionMode.Compress);
            using var writer = new StreamWriter(gzip);
            writer.Write(json);
        }
        const string words = """{"version":1,"video_id":"demo","set":{"sources":[{"sync":"Word","lines":[{"start":1000,"dur":2000,"text":"C D","parts":[{"start":1000,"dur":500,"text":"C ","bg":false},{"start":1500,"dur":1500,"text":"D","bg":false}]}]}]}}""";
        Save(words);
        var selected = AeriLyrics.Read(track, snapshot, root);
        check("Aeri custom lyrics take priority and keep aligned word timing",
            selected?.At(1).Current == "C D" && selected.Lines[0].Words is [{ Count: 2 }, { Time: 1.5, Duration: 1.5 }]);
        Save(words.Replace("demo", "wrong"));
        check("Aeri skips mismatched custom cache IDs", AeriLyrics.Read(track, snapshot, root)?.At(1).Current == "A");
        File.WriteAllText(path, "broken");
        check("Aeri skips broken custom gzip", AeriLyrics.Read(track, snapshot, root)?.At(1).Current == "A");
        File.Delete(Path.Combine(dir.FullName, "demo-0.json.gz"));
        Save(words.Replace("Word", "None"));
        check("Untimed Aeri data leaves the usual providers available", AeriLyrics.Read(track, snapshot, root) == null);
        await StreamDeck(root, check);
    }

    private sealed class Fallback : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri?.Host == "lrclib.net"
                ? """{"trackName":"Demo","artistName":"Test","duration":20,"syncedLyrics":"[00:01.00]Fallback"}"""
                : "{}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    private static async Task StreamDeck(string root, Action<string, bool> check)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var server = builder.Build();
        server.UseWebSockets();
        byte[] frame = Encoding.UTF8.GetBytes("""{"id":"late","title":"Demo","artist":"Test","duration":20,"position":1,"playing":true,"up_next":[]}""");
        int holdNext = 0;
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Run(async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await socket.SendAsync(frame.AsMemory(0, 10), WebSocketMessageType.Text, false, context.RequestAborted);
            if (Volatile.Read(ref holdNext) != 0)
            {
                waiting.TrySetResult();
                await release.Task.WaitAsync(context.RequestAborted);
            }
            await socket.SendAsync(frame.AsMemory(10), WebSocketMessageType.Text, true, context.RequestAborted);
            var closed = new byte[1];
            try { await socket.ReceiveAsync(closed.AsMemory(), context.RequestAborted); }
            catch (WebSocketException) { } // The reader disposes the connection after the snapshot.
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await server.StartAsync(timeout.Token);
        using var http = new HttpClient(new Fallback());
        using var service = new LyricsService(http) { AeriEndpoint = (new Uri(server.Urls.Single()).Port, root) };
        var track = new MediaTrack
        {
            AppId = @"C:\Apps\ytm-rs.exe", Source = "ytm-rs", Title = "Demo", Artist = "Test",
            State = MediaState.Playing, End = TimeSpan.FromSeconds(20)
        };
        async Task<string> Line(MediaTrack session) => (await service.FindAsync(session, true, timeout.Token)).At(1).Current;
        check("Stream Deck with no matching cache falls back", await Line(track) == "Fallback");
        using (var gzip = new GZipStream(File.Create(Path.Combine(root, "lyrics_cache", "late-1.json.gz")), CompressionMode.Compress))
        using (var writer = new StreamWriter(gzip))
            writer.Write("""{"version":2,"video_id":"late","set":{"sources":[{"sync":"Line","lines":[{"start":1000,"dur":2000,"text":"A"}]}]}}""");
        check("A fragmented Stream Deck snapshot picks up a later cache on retry", await Line(track) == "A");
        check("An earlier snapshot cannot supply a different track", await Line(track with { Title = "Next" }) != "A");
        check("Stopped and unrelated sessions bypass Stream Deck", await Line(track with { State = MediaState.Stopped }) == "Fallback"
            && await Line(track with { Source = "Other", AppId = "player.exe" }) == "Fallback");
        Volatile.Write(ref holdNext, 1);
        using var switched = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var previous = service.FindAsync(track, true, switched.Token);
        bool cancelled = false;
        try
        {
            await waiting.Task.WaitAsync(timeout.Token);
            switched.Cancel();
            await previous;
        }
        catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { cancelled = true; }
        finally { release.TrySetResult(); }
        check("Changing tracks cancels an incomplete Stream Deck snapshot", cancelled);
        await server.StopAsync(timeout.Token);
        check("Unavailable Stream Deck leaves the normal provider available", await Line(track) == "Fallback");
    }
}
