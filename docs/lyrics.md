# Lyrics fork on Windows

Build the `fork/integration` branch and enable lyrics on the music page or choose lyrics as compact music text. Select the intended Windows media session in BrimDeck. Follow the setup for your player.

- [Aeri](lyrics-aeri.md) matches Windows media metadata against local `history.db` and reads the timed cache automatically. If the cache arrives late, the island tries again after 3 seconds and once more 12 seconds after that. Existing provider results remain visible during these retries.
- [YouTube and other HTML5 players](lyrics-browser.md) use an optional local browser extension and native host. The island mirrors the current caption, including creator and automatic CC. During gaps the compact view shows the track title and the expanded lyric line is blank.

BrimDeck keeps its local lyrics and embedded text ahead of browser captions. Captions require a matching browser, title, playback state and compatible artist, duration and position when available. Ambiguous matches, disabled CC and missed heartbeats return to normal lyrics. The receiver expires samples after 1.6 seconds. Windows media controls alone do not expose a subtitle track. Other desktop apps continue to use BrimDeck’s existing providers and local files.

See [Enhanced maintenance](enhanced.md) for verified upstream updates, packaging and rollback.
