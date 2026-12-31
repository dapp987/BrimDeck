#requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

# Require actual passing tests, so a merge cannot silently drop fork coverage.
$requiredCore = @(
    'Secondary lyrics are opt-in and follow the exact line across gaps and seeks'
    'Secondary lyrics order romanization before translation without stale or duplicate rows'
    'Secondary lyric filters and bounded height preserve the main line'
    'Hidden secondary rows occupy no space'
    'Local companion lyrics attach only to exact timestamps across Windows players'
    'limusic reads a unique open WAL cache with timed secondary lyrics'
    'limusic suppresses both secondary tracks when disabled'
    'limusic retains word timing only for aligned text and clears explicit blank cues'
    'limusic refuses ambiguous recordings even if only one is cached'
    'Spotify resolves timed local lyrics before provider requests'
    'Spotify resolves timed provider lyrics after a track change'
    'YouTube Music desktop resolves timed local lyrics before provider requests'
    'YouTube Music desktop resolves timed provider lyrics after a track change'
    'VLC resolves timed local lyrics before provider requests'
    'VLC resolves timed provider lyrics after a track change'
    'Apple Music resolves timed local lyrics before provider requests'
    'Apple Music resolves timed provider lyrics after a track change'
    'Browser secondary rows expire with their exact active cue'
    'Aeri secondary lyrics follow original cache indices and exact source fingerprint'
    'Aeri secondary text is opt-in'
    'Aeri rejects replaced lyrics with the same number of lines'
    'Aeri ignores incomplete sidecar arrays'
    'Aeri prefers supplied secondary lines over cached alternatives'
    'Retired caption generations stay retired after background expiry'
    'Background CC recovers at double speed without borrowing a paused tab'
    'Static compact music skips periodic ticks but keeps lyrics, bars and player clocks'
    'Throttled CC drops stale words without flashing the title'
    'Explicit CC off bypasses the heartbeat grace period'
    'Persistent clock mismatch restores provider'
    'Standalone track notices size both rows to the work area and omit duplicate artists'
    'Browser music hints follow only the matching media generation'
    'Compact lyrics retain brief gaps and gap width without stale cues'
    'Compact secondary lines survive the final word and expire with the primary'
    'Compact secondary lines reset on repeated text, seek and media switch'
    'Browser and music widths shrink on a shorter cue but not during gaps'
    'Compact cover and monitors stay on the primary row at all lyric depths'
    'An open WAL history resolves a later cache on retry'
    'Ambiguous versions fall back even if only one has a cache'
    'Missing heartbeat restores provider'
    'Only a fresh active browser frame wakes idle readers'
    'Disconnected caption readers sleep after the last heartbeat'
    'Monitor ranking keeps changing leads under 24 KiB per 200 apps'
    'Enhanced checks only official fork portable release metadata'
    'Same-user caption pipe accepts fragmented frames after malformed input and stops'
    'Enhanced reports upstream releases without installing stock updates'
)
$requiredBrowser = @(
    'YouTube Music follows showing timed lyrics without CC and sleeps between tracks'
    'HTML5 secondary cues require a showing labelled track with identical timing'
    'Returning from a hidden YouTube seek suppresses stale rendered words'
    'Native messages drop secondary rows before shortening oversized UTF8 captions'
    'YouTube Music only forwards the current synchronized lyric row and clears on tab changes'
    'Enhanced caption host reports a native build without opening a pipe'
    'NativeAOT caption host preserves framing and reconnects'
    'ASR keeps valid speech across untimed markers and malformed intervals'
    'Background YouTube follows CC without layout and resyncs on visibility changes'
    'Background YouTube uses only a showing timed track when the renderer disappears'
    'Hidden playback uses the selected timeline even when YouTube freezes rendered words'
    'Caption bridge observes only same-video timed text and drops late language responses'
    'JSON3 creator cues preserve gaps, independent overlaps and backward seeks'
    'JSON3 rolling speech respects offsets, append boundaries and window replacements'
    'JSON3 appends continue adjacent cues without reviving expired text'
    'JSON3 rejects invalid and excessive inputs and bounds displayed text'
    'Playing CC recovers a throttled heartbeat without polling disabled pages'
    'Music gaps use explicit player signals without guessing from ordinary video titles'
    'YouTube mirrors creator lines, rolling automatic segments, gaps and CC off'
    'YouTube idle skips timers and timeupdate scans, CC wakes paused heartbeat'
    'HTML5 excludes stale cues when Brave pauses or seeks exactly to their end'
    'worker forwards top-level frames to a single local host and labels each Chromium browser'
    'YouTube navigation retires old media, suppresses old lines while seeking and keeps session sequence'
    'YouTube missing renderer releases the active cue even with CC enabled'
    'HTML5 only reads showing subtitles, heartbeat while paused, seek, switch and shutdown'
    'native host streams LF-delimited UTF8 frames and rejects invalid lengths'
)

function Assert-TestEvidence($Log, $Required, $Prefix) {
    $lines = Get-Content -LiteralPath $Log
    foreach ($name in $Required) {
        if ($lines -cnotcontains "$Prefix$name") { throw "Missing pass for '$name' in $Log" }
    }
}

Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $commit = git rev-parse HEAD
    $clean = !(git status --porcelain)
    $logs = (New-Item -ItemType Directory -Path ".artifacts/enhanced/check-$([guid]::NewGuid().ToString('N'))").FullName
    Write-Host "Enhanced verification logs in $logs"
    $stamp = '.artifacts/enhanced/verified.txt'
    'pending' | Set-Content $stamp
    dotnet build BrimDeck.sln -c Release -v:q
    # Upstream quota tests expect en-US formatting. Isolate it to the core test process.
    $hook = New-Item -ItemType Directory -Path "$logs/culture"
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>' |
        Set-Content "$hook/TestCulture.csproj"
    'using System.Globalization;
    public class StartupHook {
        public static void Initialize() { CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-US"); }
    }' | Set-Content "$hook/StartupHook.cs"
    dotnet build "$hook/TestCulture.csproj" -c Release -v:q
    $saved = $env:DOTNET_STARTUP_HOOKS
    try {
        $env:DOTNET_STARTUP_HOOKS = "$hook/bin/Release/net10.0/TestCulture.dll"
        dotnet tests/BrimDeck.Tests/bin/Release/net10.0/BrimDeck.Tests.dll > "$logs/core.log"
    } finally { $env:DOTNET_STARTUP_HOOKS = $saved }
    Assert-TestEvidence "$logs/core.log" $requiredCore 'PASS: '
    Get-Content "$logs/core.log" -Tail 1

    dotnet run --project tests/BrimDeck.MediaTests -c Release --no-build > "$logs/media.log"
    dotnet run --project tests/BrimDeck.WindowsTests -c Release --no-build -- --hosted > "$logs/windows.log"
    Assert-TestEvidence "$logs/windows.log" @('Raster cache reuses evicted nodes within count and byte limits') 'PASS: '
    Assert-TestEvidence "$logs/windows.log" @(
        'Equalizer samples identical straight rows once'
        'Equalizer preserves eight-sample pixels across scaling, clipping and overlaps'
    ) 'PASS: '
    dotnet run --project tests/BrimDeck.IslandChecks -c Release -p:Platform=x64 --no-build -- monitor-cpu > "$logs/monitor.log"
    Assert-TestEvidence "$logs/monitor.log" @('Compact CPU dial reads each core once per snapshot and refreshes on change') 'PASS: '
    foreach ($suite in 'media','windows') {
        $summary = Get-Content "$logs/$suite.log" -Tail 1
        if ($summary -notmatch '^[1-9]\d+ .*checks passed\.') { throw "Missing $suite results in $logs" }
        Write-Host $summary
    }

    dotnet build scripts/browser-captions/host -c Test -p:DefineConstants=CAPTION_TEST -v:q
    & "$PSScriptRoot/Publish-CaptionHost.ps1" -TestPipe -Destination 'scripts/browser-captions/host/bin/NativeTest'
    node --test --test-reporter=tap scripts/browser-captions/captions.test.cjs scripts/browser-captions/host.test.cjs scripts/browser-captions/timeline.test.cjs > "$logs/browser.log"
    $passed = Get-Content "$logs/browser.log" | Where-Object { $_ -cmatch '^ok \d+ - ' } |
        ForEach-Object { $_ -replace '^ok \d+ - ', '' }
    foreach ($name in $requiredBrowser) {
        if ($passed -cnotcontains $name) { throw "Missing browser test '$name' in $logs" }
    }
    Get-Content "$logs/browser.log" -Tail 8

    $portable = & "$PSScriptRoot/Test-PortableEnhanced.ps1" 6>&1 | ForEach-Object { "$_" }
    $portable
    if ($portable -cnotcontains 'PASS: Enhanced launcher, stable release validation and rollback') {
        throw 'Missing portable update evidence'
    }
    pwsh -NoProfile -File "$PSScriptRoot/Test-Sync-Upstream.ps1"
    & "$PSScriptRoot/Test-EnhancedAutomation.ps1"

    if ($clean -and (git rev-parse HEAD) -eq $commit -and !(git status --porcelain)) {
        Set-Content $stamp $commit
    } else {
        Write-Warning 'Uncommitted or changing sources. Rerun on a clean commit before packaging.'
    }
} finally { Pop-Location }
