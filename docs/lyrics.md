# Lyrics fork on Windows

Build the `fork/integration` branch and enable lyrics on the music page or choose lyrics as compact music text. Select the intended Windows media session in BrimDeck. Follow the setup for your player.

- [Aeri](lyrics-aeri.md) matches Windows media metadata against local `history.db` and reads the timed cache automatically. If the cache arrives late, the island tries again after 3 seconds and once more 12 seconds after that. Existing provider results remain visible during these retries.
- [YouTube and other HTML5 players](lyrics-browser.md) use an optional local browser extension and native host. The island mirrors the current caption, including creator and automatic CC. See below for the compact gap indicators.

BrimDeck keeps its local lyrics and embedded text ahead of browser captions. Captions require a matching browser, title, playback state and compatible artist, duration and position when available. Ambiguous matches, disabled CC and missed heartbeats return to normal lyrics. Words expire after 1.6 seconds. During a delayed heartbeat or seek, only an empty cue from the same tab and media may bridge the interruption for up to another 1.6 seconds. Turning CC off bypasses this grace period. Windows media controls alone do not expose a subtitle track. Other desktop apps continue to use BrimDeck’s existing providers and local files.

## Track notices and compact lyrics

With track notices enabled, the standalone notice adapts to the title, available artwork and artist or channel. Long titles scroll when they exceed the available space. The option to display the notice inside a compact part keeps its existing layout.

In compact Lyrics mode, the title stays visible until the first line. A short gap can keep the preceding line for about half a second. Longer gaps show ♪ for music or ••• for video. A seek or track change clears the hold. Expanded captions remain blank during gaps. Older extensions can still send captions, but may lack music and seek signals. Update files in the existing extension directory and reload it to keep its ID.

See [Enhanced maintenance](enhanced.md) for verified upstream updates, packaging and rollback.
