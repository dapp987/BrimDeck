# Browser captions on Windows

The optional BrimDeck Captions extension mirrors the selected YouTube CC track as it appears, including automatic and creator captions. For another site, click the extension action to enable HTML5 subtitles or captions on that page until navigation. Choose a track in the player first. BrimDeck never changes the language or turns on CC.

## Background YouTube playback

After reloading the extension, refresh open video tabs. Keep CC enabled and the video playing. Check that the island advances on a different tab and with the window minimized. A suspended tab cannot send updates.

The page script observes the player’s existing same-origin timed text responses for the current video using fetch and XMLHttpRequest. The isolated extension keeps one bounded JSON3 cue index in tab memory. These scripts make no additional requests and do not change browser throttling or player settings. A new track request invalidates the previous timing. Hidden playback follows the player clock using a showing text track when available, then the timing index, then caption elements. Visible playback follows the rendered captions. Unsupported formats, frozen elements without timing data, and live streams may not work in the background.

## Portable package

Use the included `MULAI-DI-SINI.txt` and `Captions/Register.ps1` for a new portable install. This script uses the packaged Native AOT host. Register it again with the same ID after an upgrade changes the host. The browser and registration must use the same extension ID. When upgrading, preserve the exact folder already loaded in the browser, including when it lives outside the app directory. Back up its files and copy the new extension files into that same folder. Reload the existing extension and its tabs. Loading a new path can change its ID. See [Enhanced maintenance](enhanced.md) for rollback.

## Set up from source

1. Run BrimDeck Enhanced. Enable lyrics in BrimDeck and select the browser as the media source. For the compact island, choose lyrics as the music text.
2. In Chrome, Edge or Brave, open the extensions manager, enable developer mode and choose **Load unpacked**. Select `scripts/browser-captions/extension` in a stable checkout. Copy the 32-letter ID shown for BrimDeck Captions.
3. From the repository root, run the following in PowerShell with the .NET 10 SDK installed. Substitute `Edge` or `Brave` for `Chrome` as appropriate.

```powershell
$extensionId = Read-Host 'BrimDeck Captions extension ID'
./scripts/browser-captions/Register.ps1 -Browser Chrome -ExtensionId $extensionId
```

4. Reload the video page. On www.youtube.com or music.youtube.com the extension starts automatically. Turn on CC. For another site, click the extension on the page with the player. Only the top document is read.

The script publishes a framework-dependent .NET host under `%LOCALAPPDATA%\BrimDeck\Captions\<browser>` and registers the host for the current user and that extension ID. Repeat registration if the unpacked extension moves or its ID changes. To update, close the browser, run registration again, then reload the extension and page.

Brave on Windows looks up hosts under the Chrome registry path. Choose `-Browser Brave` to register its separate host name, `org.brimdeck.captions_brave`. If you registered Brave before this change, run the updated registration script for Brave and reload the extension. Chrome can keep its own registration.

To remove the bridge, remove the extension, close the browser and run `./scripts/browser-captions/Register.ps1 -Browser Chrome -Unregister` with the same browser name. This removes the registration. The published folder can then be deleted.

## Data and limits

The native host sends the current line, title, artist, playback state, timing, browser name and random session and media identifiers over the local same-user pipe `BrimDeck.Lyrics.v1`. No page addresses, cookies or caption history are collected by the host. The bridge has no network service. Existing BrimDeck lyrics providers retain their own settings.

A visible CC track can have an empty gap. Disabling CC or ending playback releases the caption source. Matching depends on Windows media metadata. Different titles, ambiguous tabs, browser timer throttling, hidden players, embedded frames, custom subtitle renderers and changes to YouTube markup can prevent matching. Only the current cue goes to the native host.

## Verify

In PowerShell on Windows with Node.js, a serviced .NET 10 SDK and Visual Studio Desktop development with C++ including the Windows SDK, run from the repository root.

```powershell
Set-Location scripts/browser-captions
dotnet build host -c Test -p:DefineConstants=CAPTION_TEST
../enhanced/Publish-CaptionHost.ps1 -TestPipe -Destination (Join-Path $PWD 'host/bin/NativeTest')
node --test captions.test.cjs host.test.cjs timeline.test.cjs
```

Tests simulate creator and rolling automatic captions, HTML5 track selection, gaps, pause, seek, navigation and browser routing. The native host test uses a separate Windows pipe, checks UTF-8 framing and reconnects after a disconnect. For a live check, compare the island with the selected track, then pause, seek backward, switch to 2× speed, disable CC and switch tabs. Confirm the previous line clears. Repeat with a different caption language and a second browser.
