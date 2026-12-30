# Aeri lyrics on Windows

1. In Aeri, enable **Settings → Window → Media controls** so Windows reports the track and timeline.
2. For local cache matching, enable **Settings → Connections → Stream Deck**. This starts Aeri’s loopback remote control, which also lets other local programs control playback without authentication. Leave it off if that is undesirable. BrimDeck only reads the initial snapshot. Playlist access can stay off.
3. Open the lyrics for a song in Aeri so a timed source can be cached. Select Aeri as the player in BrimDeck and enable lyrics on the music page or compact row.

Timed files in BrimDeck’s own lyric folders take precedence. For Aeri or ytm-rs sessions the fork compares title, artist and available duration against the current snapshot at `ws://127.0.0.1:26540`. It checks the matching video ID in `lyrics_custom` first and then `lyrics_cache` under `%APPDATA%\ytm-rs\data`. For portable installs, start BrimDeck with `YTM_DATA_DIR` set to the same data directory as Aeri.

The first usable timed source in cache order wins. Aeri’s selected provider, per-song offsets and translations are not in the snapshot. Word highlighting requires the word fragments to match the displayed text. Timing follows the Windows media timeline. Missing or damaged files, plain lyrics, an unavailable socket or a metadata mismatch leave BrimDeck’s existing lookup available.

The adapter targets [Aeri’s snapshot](https://github.com/grapedjuice/aeri/blob/ba1c826/src/remote.rs) and [gzip cache](https://github.com/grapedjuice/aeri/blob/ba1c826/src/lyrics_cache.rs) at revision ba1c826. Synthetic tests cover cache identity, timing and invalid data. Live verification requires a running Aeri session with the optional connection enabled.
