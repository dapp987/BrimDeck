# Lyrics fork on Windows

Build the `fork/integration` branch and enable lyrics on the music page or choose lyrics as compact music text. Select the intended Windows media session in BrimDeck. Follow the setup for your player.

- [Aeri](lyrics-aeri.md) matches Windows media metadata against local `history.db` and reads the timed cache automatically. If the cache arrives late, the island tries again after 3 seconds and once more 12 seconds after that. Existing provider results remain visible during these retries.
- [YouTube and other HTML5 players](lyrics-browser.md) use an optional local browser extension and native host. The island mirrors the current caption, including creator and automatic CC. See below for the compact gap indicators.

BrimDeck keeps its local lyrics and embedded text ahead of browser captions. Captions require a matching browser, title, playback state and compatible artist, duration and position when available. Ambiguous matches, disabled CC and missed heartbeats return to normal lyrics. Words expire after 1.6 seconds. During a delayed heartbeat or seek, only an empty cue from the same tab and media may bridge the interruption for up to another 1.6 seconds. Turning CC off bypasses this grace period. Windows media controls alone do not expose a subtitle track. Other desktop apps continue to use BrimDeck’s existing providers and local files.

## Secondary lyrics

In Music > Style, choose **Lyrics** for **Middle text** and enable **Secondary lyrics**. The option starts off. **Romanization** and **Translation** are independent and both start checked. The compact notch or capsule grows below the main line for each distinct, available value. Blank or repeated lines use no extra space. The side column and thin indicator retain their original geometry. The expanded music page uses the same filters. When secondary lines are disabled the existing page translation control works as before.

| Player | Where the text comes from |
| --- | --- |
| Aeri | Matching synced cache, supplied readings and translations, or a matching local translations file with the same source fingerprint. Stream Deck may remain off. |
| limusic | A unique title, artist and duration match in its local playback history and a synced lyrics_cache entry. Windows media controls and a usable timeline are needed. |
| YouTube | Selected creator or automatic CC, including the currently selected translated track. One CC track alone does not supply both languages. |
| YouTube Music web | A showing timed track, active CC or an accessible synchronized lyrics row in a supported lyrics panel. Open the lyrics panel for panel-based text. |
| HTML5 video | Click the extension. Additional showing tracks labelled Romaji, Romanization, Pinyin or Translation must align with the selected cue start and end. |
| Spotify, YouTube Music desktop, VLC | Windows session metadata, timed local lyrics, embedded text or matching provider results. The browser extension cannot read another app’s private window. |
| Apple Music | Existing Apple cache support, local lyrics and provider fallback. |

For any supported player, add a local lyrics folder and place optional companion files next to the main file. For example, use Song.lrc, Song.roman.lrc and Song.translation.lrc. Companions are reserved for secondary lines and excluded from standalone song matching. Use the same timestamps as the main file. Missing timestamps stay blank. Reselect the song after editing companions. No translation service is called by the secondary display.

## Track notices and compact lyrics

With track notices enabled, the standalone notice adapts to the title, available artwork and artist or channel. Long titles scroll when they exceed the available space. The option to display the notice inside a compact part keeps its existing layout.

In compact Lyrics mode, the title stays visible until the first line. A short gap can keep the preceding line for about half a second. Longer gaps show ♪ for music or ••• for video. A seek or track change clears the hold. Expanded captions remain blank during gaps. Older extensions can still send captions, but may lack music and seek signals. Update files in the existing extension directory and reload it to keep its ID.

See [Enhanced maintenance](enhanced.md) for verified upstream updates, packaging and rollback.
