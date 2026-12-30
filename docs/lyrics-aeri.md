# Automatic Aeri lyrics on Windows

Select Aeri in BrimDeck and enable lyrics on the music page or choose lyrics as the compact music text. Aeri must expose its media controls to Windows. Leave Stream Deck off. This integration needs no connection to Aeri or changes to its code.

## How matching works

For an Aeri or ytm-rs session, BrimDeck uses the title, artists and duration from Windows to look for one matching song in Aeri’s local `history.db`. It reads the database in read-only mode. The matching video ID identifies the local lyric files in `lyrics_custom` and then `lyrics_cache`. The default data folder is `%APPDATA%\ytm-rs\data`. For a portable copy, start BrimDeck with `YTM_DATA_DIR` pointing to Aeri’s data folder.

BrimDeck’s own timed lyric files take precedence. If Aeri has no matching history entry, several versions match, or the database or timed cache is unavailable, the usual BrimDeck lookup remains available. If a new song has no cached lyrics, open its lyrics in Aeri. BrimDeck retries after 3 seconds and again 12 seconds later. Reselect the song if its cache appears later.

The first usable timed source in cache order wins. Aeri’s selected provider, offsets and translations may differ. Word highlighting requires matching word fragments. Timing follows the Windows media timeline.

## Verification

Run `dotnet run --project tests/BrimDeck.Tests` on Windows. The Aeri tests use synthetic fixtures. For a live check, compare the current line on a cached song during playback, pause and backward seek. Switch tracks while lyrics are loading and confirm that the earlier line clears.

Reference formats are [Aeri history](https://github.com/grapedjuice/aeri/blob/ba1c826/src/history.rs) and [gzip cache](https://github.com/grapedjuice/aeri/blob/ba1c826/src/lyrics_cache.rs).
