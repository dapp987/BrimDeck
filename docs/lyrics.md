# Lyrics fork on Windows

Build the `fork/lyrics` branch and enable lyrics on the music page or choose lyrics as compact music text. Select the intended Windows media session in BrimDeck. Follow the setup for your player.

- [Aeri](lyrics-aeri.md) matches Windows media metadata against local `history.db` and reads the timed cache automatically. If the cache arrives late, the island tries again after 3 seconds and once more 12 seconds after that. Existing provider results remain visible during these retries.
- [YouTube and other HTML5 players](lyrics-browser.md) use an optional local browser extension and native host. The island mirrors the current caption, including creator and automatic CC. During gaps the compact view shows the track title and the expanded lyric line is blank.

BrimDeck keeps its local lyrics and embedded text ahead of browser captions. Captions require a matching browser, title, playback state and compatible artist, duration and position when available. Ambiguous matches, disabled CC and missed heartbeats return to normal lyrics. The receiver expires samples after 1.6 seconds. Windows media controls alone do not expose a subtitle track. Other desktop apps continue to use BrimDeck’s existing providers and local files.

## Update the fork

Keep `main` clean. Check `git status` and commit any pending work before merging. In a fresh clone, add the original repository once if `git remote -v` has no `upstream`.

```powershell
git remote add upstream https://github.com/MoFeng2223/BrimDeck.git
```

For subsequent updates run the following from the repository root.

```powershell
git switch fork/lyrics
git fetch upstream --no-tags
git merge upstream/main
```

If Git reports conflicts, review both sides, especially the provider lookup and music window. Stage resolved files and run `git merge --continue`, or use `git merge --abort` to return to the pre-merge state. Build and test the merged source before replacing your local executable.

```powershell
dotnet build BrimDeck.sln -c Release
dotnet run --project tests/BrimDeck.Tests -c Release
Push-Location scripts/browser-captions
dotnet build host -c Test -p:DefineConstants=CAPTION_TEST
node --test captions.test.cjs host.test.cjs
Pop-Location
```

Check one Aeri song and both kinds of YouTube CC. Pause, seek backward, change playback rate and switch tabs or tracks. Turn CC off and confirm the previous caption disappears. Repeat after disconnecting the host. A stock upstream binary omits the fork changes. Keep a backup of the branch and rebuild your fork for each update.
