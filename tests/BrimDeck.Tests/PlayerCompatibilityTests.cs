using BrimDeck.Core;

internal static class PlayerCompatibilityTests
{
    public static async Task Run(Action<string, bool> check)
    {
        var root = Directory.CreateTempSubdirectory("BrimDeck-players-");
        try
        {
            var folder = root.CreateSubdirectory("lyrics");
            File.WriteAllText(Path.Combine(folder.FullName, "Fixture - Local.lrc"),
                "[ti:Local]\n[ar:Fixture]\n[00:01.00]First\n[00:05.00]Second\n");
            using var library = new LocalLyricsLibrary(Path.Combine(root.FullName, "index.json"), watch: false);
            library.Start(TimeSpan.Zero);
            library.Add([folder.FullName]);
            library.WaitIdle();

            foreach (var (player, id) in new[]
            {
                ("Spotify", "Spotify.exe"),
                ("YouTube Music desktop", "YouTube Music.exe"),
                ("VLC", "vlc.exe"),
                ("Apple Music", "AppleInc.AppleMusicWin_Test!App")
            })
            {
                var handler = new Provider();
                using var http = new HttpClient(handler);
                using var service = new LyricsService(http, appleCacheRoots: () => [])
                {
                    Local = library, AeriDataDirectory = root.FullName
                };
                var track = new MediaTrack
                {
                    AppId = id, Source = MediaAppTarget.DisplayName(id, _ => null),
                    Title = "Local", Artist = "Fixture", End = TimeSpan.FromSeconds(20), State = MediaState.Playing
                };
                var local = await service.FindAsync(track, true, CancellationToken.None);
                check($"{player} resolves timed local lyrics before provider requests",
                    local.Source == LyricsService.LocalSource && local.Synced && handler.Requests == 0
                    && local.At(2).Current == "First" && local.At(6).Current == "Second");

                var next = await service.FindAsync(track with { Title = "Remote" }, true, CancellationToken.None);
                check($"{player} resolves timed provider lyrics after a track change",
                    next.Source == "LRCLIB" && next.Synced && next.At(2).Current == "Fallback");

                // The stub still offers Remote. Neither this response nor the previous cue belongs to Missing.
                var missing = await service.FindAsync(track with { Title = "Missing" }, true, CancellationToken.None);
                check($"{player} rejects mismatched lyrics after a track change", missing.Lines.Count == 0);
            }
        }
        finally { root.Delete(recursive: true); }
    }

    private sealed class Provider : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            string json = request.RequestUri?.Host == "lrclib.net"
                ? """{"trackName":"Remote","artistName":"Fixture","duration":20,"syncedLyrics":"[00:01.00]Fallback"}"""
                : "{}";
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
        }
    }
}
