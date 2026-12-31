# BrimDeck Enhanced maintenance

Enhanced can show available upstream releases. Its built-in updater cannot install the stock application. Keep the last working Enhanced ZIP and use the workflow below to bring owner changes into the fork.

## Stage an owner update

Use Windows x64, PowerShell 7.4 or later, Git, a serviced .NET 10 SDK, Node 24 and the Visual Studio Desktop development with C++ workload with the Windows SDK. The portable caption host uses Native AOT. The test host uses a separate configuration and pipe. Packaging verifies the production host identity before copying it into the ZIP. Start in the repository root with a clean `fork/integration` checkout. Commit pending work on its own branch first. Check `git remote -v`. If `upstream` is missing, add it once.

```powershell
git remote add upstream https://github.com/MoFeng2223/BrimDeck.git
```

Staging runs the candidate's build and tests on this computer. Use a trusted checkout without publishing credentials. Review the incoming source before staging if you have doubts about upstream changes.

```powershell
git switch fork/integration
git status --short
./scripts/enhanced/Sync-Upstream.ps1
```

If the upstream tip is already included, there is nothing to apply. Otherwise the script creates a sibling worktree on a new `enhanced/sync-...` branch. Keep the printed path and branch name. Check the merge and its test output. Run the following in the original checkout, substituting the full tested commit ID. Only the last command advances integration.

```powershell
$tested = Read-Host 'Full verified candidate SHA'
git log --oneline HEAD..$tested
git diff --stat HEAD $tested
git diff HEAD $tested -- scripts/enhanced src/BrimDeck.Core src/BrimDeck
./scripts/enhanced/Sync-Upstream.ps1 -Apply $tested
```

### When staging stops

- **Conflict** — In the candidate directory, inspect `git status`, resolve each conflicting file, stage the resolved paths and use `git merge --continue`. Preserve the updater guard, Aeri lookup and caption bridge.
- **Failed checks** — Read the first failing log, fix the candidate and commit its changes. From the original checkout run `./scripts/enhanced/Sync-Upstream.ps1 -Resume (Read-Host 'Candidate branch')`. Review the new tested SHA before applying.
- **Changed verification scripts** — Review changes to `scripts/enhanced` separately on the integration branch before staging again. Never bypass a missing check.
- **Stale base or upstream** — Keep the old candidate for comparison and start a new staging run.
- **Abandoned candidate** — Retain unresolved work for diagnosis. After successful integration, remove only a clean merged candidate with `git worktree remove <candidate-path>` and `git branch -d <candidate-branch>`.

## Test and package locally

Run each command from the same clean, reviewed commit. Stop on the first failure. The sync simulation uses disposable local repositories. The check script runs the Release build, core tests with a process-local en-US culture, media checks, hosted Windows tests and browser/host tests. See [workflow](agents/workflow.md) for registering a new regression check.

```powershell
./scripts/enhanced/Test-Sync-Upstream.ps1
./scripts/enhanced/Test-Enhanced.ps1
./scripts/enhanced/Pack-Enhanced.ps1
```

Keep the ZIP and checksum reported by the packager under `.artifacts/enhanced/`. These commands do not publish a release. Test the [lyrics](lyrics.md) on a cached Aeri song and a browser with CC enabled before replacing a known-good copy.

## Manual upgrade and rollback

1. Save the current ZIP, settings backup, app folder and the exact unpacked extension folder already loaded by the browser. Note the extension ID. Exit BrimDeck from the tray before switching builds.
2. Extract the whole new ZIP to a separate directory. Follow `MULAI-DI-SINI.txt`. For an existing extension, copy the files inside `Captions/extension` into the same previously loaded folder. Keep that path even if the app moves. Reload the existing extension and tabs. For a host update, close the browser and run the new package’s `Captions/Register.ps1` with the same browser name and extension ID as before.
3. If the smoke check fails, exit Enhanced, restore the earlier app and extension folders, register the earlier host with the same ID and reopen the previous build. Restore backed-up settings only if necessary. Keep the failed candidate and logs for diagnosis.
4. For a source regression, create a repair branch from integration, revert the offending change there, and repeat checks before merging. Keep published history intact.

## Fork release channel

See [release automation](enhanced-automation.md). A portable package with a `BrimDeck.enhanced` marker checks dapp987/BrimDeck for newer stable Enhanced packages on the regular check schedule. Original releases remain informational. Only an explicit Enhanced release tag publishes a package. Local, unversioned builds carry 0.0.0. Assign an unused version to a verified build before a local release.

### Apply a stable Enhanced release

Keep the installation at a fixed, writable local path outside Program Files. Back up your settings, exit BrimDeck from the tray and double-click `Update-Enhanced.cmd` beside `BrimDeck.exe`. It runs PowerShell 7.4 or later from `Program Files\PowerShell\7` with your usual permissions and script policy. If blocked, use the [manual steps](#manual-upgrade-and-rollback) with a [verified ZIP](enhanced-automation.md#verify-or-recover). Avoid elevation or changing security settings.

The launcher checks for a newer stable Enhanced build and downloads it on this invocation only. It checks the GitHub asset address, upload status, size (up to 1 GiB), SHA-256 digest, expanded size (up to 3 GiB), portable manifest and version before switching folders. Keep the printed backup path. A failed verification leaves the installed files untouched and may leave a sibling staging folder for inspection.

For a preview or a custom PowerShell installation, open PowerShell 7.4 or later outside the application folder. The example assumes a folder named BrimDeck-Enhanced under your local Programs directory.

```powershell
$dir = Join-Path $env:LOCALAPPDATA 'Programs/BrimDeck-Enhanced'
& "$dir/Update-Enhanced.ps1" -WhatIf
& "$dir/Update-Enhanced.ps1"
```

A sibling backup keeps the previous copy and extra files. Move personal extras manually if needed. Keep the package and manifest together. After upgrading, launch BrimDeck.exe, reload the existing extension and tabs, and repeat registration with the same browser and ID if the host executable changed. The updater leaves browser registration and external extension directories untouched. Refresh those copies as in the manual steps above. For a rollback, exit the app and supply the printed backup path.

```powershell
& "$dir/Update-Enhanced.ps1" -Rollback (Read-Host 'Previous backup directory')
```

The same script in `scripts/enhanced` accepts an explicit `-Directory` plus `-Package` and `-Sha256` from a trusted local build. It supports migration of an older Lyrics portable that already contains the caption bridge. Keep settings backups separately. Neither the portable update nor rollback replaces the settings directory.
