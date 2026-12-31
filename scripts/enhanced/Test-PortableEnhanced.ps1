#requires -Version 7.4
$ErrorActionPreference='Stop'
$updater = Join-Path $PSScriptRoot 'Update-Enhanced.ps1'
$root=Join-Path ([IO.Path]::GetTempPath()) "BrimDeck-UpdateFixture-$([guid]::NewGuid().ToString('N'))"
$base=Join-Path $root 'app'
$src=Join-Path $root 'BrimDeck-Enhanced'
$null=New-Item -ItemType Directory -Path $base,$src
function Fixture($folder,$version){
    $names=@('BrimDeck.portable','BrimDeck.enhanced','BrimDeck.exe','BrimDeck.Core.dll','Captions/extension/manifest.json','Captions/BrimDeck.Captions.exe','Update-Enhanced.ps1','Update-Enhanced.cmd','Captions/Register.ps1','Captions/extension/captions.js','Captions/extension/worker.js','Captions/extension/timeline.js','Captions/extension/timedtext.js')
    $null=New-Item -ItemType Directory -Path "$folder/Captions/extension" -Force
    foreach($file in $names){ Set-Content "$folder/$file" $version }
    Set-Content "$folder/BrimDeck.portable" $names
}
function Reject($action){
    $failed=$false
    try { & $action } catch { $failed=$true }
    if(!$failed -or (Get-Content "$base/BrimDeck.enhanced") -ne '1.0.0'){throw 'Rejected update altered the installed copy'}
}
try {
    # Run the actual launcher against a harmless stand-in. The batch file itself
    # must tolerate the directory moving while the child process runs.
    $launcher=Join-Path $root 'Portable & Test'
    $null=New-Item -ItemType Directory -Path $launcher
    Copy-Item "$PSScriptRoot/Update-Enhanced.cmd" $launcher
    Set-Content "$launcher/Update-Enhanced.ps1" @(
        'if($args.Count -or $PWD.Path -eq $PSScriptRoot){exit 2}'
        '[IO.Directory]::Move($PSScriptRoot,"$PSScriptRoot.moved")'
        '$null=New-Item -ItemType Directory -Path $PSScriptRoot'
        'Set-Content "$PSScriptRoot/Update-Enhanced.cmd" "exit /b 9"'
    )
    Push-Location $launcher
    try {
        'x' | & "$launcher/Update-Enhanced.cmd" ignored
        if($LASTEXITCODE -or !(Test-Path "$launcher.moved/Update-Enhanced.cmd")){throw 'Launcher failed'}
    } finally { Pop-Location }
    Fixture $base '1.0.0'
    Fixture $src '1.1.0'
    $zip="$root/good.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($src,$zip,[IO.Compression.CompressionLevel]::Fastest,$true)
    $hash=(Get-FileHash $zip).Hash
    Reject { & $updater -Directory $base -Package $zip -Sha256 ('0'*64) }
    $extra="$root/extra.zip"
    Set-Content "$src/unlisted.dll" 'not in manifest'
    [IO.Compression.ZipFile]::CreateFromDirectory($src,$extra,[IO.Compression.CompressionLevel]::Fastest,$true)
    Reject { & $updater -Directory $base -Package $extra -Sha256 (Get-FileHash $extra).Hash }
    Remove-Item -LiteralPath "$src/unlisted.dll"
    $missing="$root/incomplete.zip"
    Remove-Item -LiteralPath "$src/BrimDeck.Core.dll"
    [IO.Compression.ZipFile]::CreateFromDirectory($src,$missing,[IO.Compression.CompressionLevel]::Fastest,$true)
    Reject { & $updater -Directory $base -Package $missing -Sha256 (Get-FileHash $missing).Hash }
    & $updater -Directory $base -Package $zip -Sha256 $hash -WhatIf
    if((Get-Content "$base/BrimDeck.enhanced") -ne '1.0.0'){throw 'WhatIf changed the live copy'}
    & $updater -Directory $base -Package $zip -Sha256 $hash
    if((Get-Content "$base/BrimDeck.enhanced") -ne '1.1.0'){throw 'Update failed'}
    $backup=@(Get-ChildItem $root -Directory -Filter 'app.backup-*')
    if($backup.Count -ne 1){throw 'No unique backup'}
    & $updater -Directory $base -Rollback $backup[0].FullName
    if((Get-Content "$base/BrimDeck.enhanced") -ne '1.0.0'){throw 'Rollback failed'}
    # Online path against a fake fork release, never the network.
    $assetFixture=@{
        name='BrimDeck-Enhanced-1.1.0.zip';digest="sha256:$($hash.ToLowerInvariant())"
        state='uploaded';size=(Get-Item $zip).Length
        browser_download_url='https://github.com/dapp987/BrimDeck/releases/download/enhanced-v1.1.0/BrimDeck-Enhanced-1.1.0.zip'
    }
    $releaseFixture=@{tag_name='enhanced-v1.1.0';draft=$false;prerelease=$false;assets=@($assetFixture)}
    $calls=@{downloads=0}
    function Invoke-RestMethod {
        param($Uri,$TimeoutSec)
        if ($Uri -cne 'https://api.github.com/repos/dapp987/BrimDeck/releases?per_page=100') { throw 'Wrong API' }
        @(
            @{tag_name='v9.9.9';draft=$false;prerelease=$false}
            @{tag_name='enhanced-v2.0.0';draft=$false;prerelease=$true}
            @{tag_name='enhanced-v2.0.0-beta';draft=$false;prerelease=$false}
            @{tag_name='enhanced-v3.0.0';draft=$true;prerelease=$false}
            @{tag_name='enhanced-v04.0.0';draft=$false;prerelease=$false}
            $releaseFixture
        )
    }
    function Invoke-WebRequest {
        param($Uri,$OutFile,$TimeoutSec)
        if ($Uri -cne 'https://github.com/dapp987/BrimDeck/releases/download/enhanced-v1.1.0/BrimDeck-Enhanced-1.1.0.zip'){throw 'Wrong release'}
        $calls.downloads++
        Copy-Item -LiteralPath $zip -Destination $OutFile
    }
    foreach($key in 'draft','prerelease'){
        $releaseFixture.Remove($key)
        & $updater -Directory $base
        if($calls.downloads){throw "Accepted missing $key flag"}
        $releaseFixture[$key]=$false
    }
    foreach($bad in @(
        @{size=0}, @{size=1GB+1}, @{size='12'}, @{state='new'}, @{name='BrimDeck.zip'},
        @{digest='sha256:123'}, @{browser_download_url='https://example.org/wrong.zip'}
    )){
        $releaseFixture.assets=@($assetFixture.Clone())
        foreach($key in $bad.Keys){$releaseFixture.assets[0][$key]=$bad[$key]}
        Reject { & $updater -Directory $base }
    }
    $releaseFixture.assets=@($assetFixture,$assetFixture)
    Reject { & $updater -Directory $base }
    $releaseFixture.assets=@($assetFixture)
    & $updater -Directory $base -WhatIf
    if($calls.downloads){throw 'Downloaded before validating the release or during preview'}
    $assetFixture.size++
    Reject { & $updater -Directory $base }
    $assetFixture.size--
    if($calls.downloads -ne 1){throw 'Did not exercise actual download size mismatch'}
    $goodZip=$zip
    $zip="$root/wrong-version.zip"
    Fixture $src '1.2.0'
    [IO.Compression.ZipFile]::CreateFromDirectory($src,$zip,[IO.Compression.CompressionLevel]::Fastest,$true)
    $assetFixture.size=(Get-Item $zip).Length
    $assetFixture.digest="sha256:$((Get-FileHash $zip).Hash)"
    Reject { & $updater -Directory $base }
    $zip=$goodZip
    $assetFixture.size=(Get-Item $zip).Length
    $assetFixture.digest="sha256:$hash"
    & $updater -Directory $base
    if((Get-Content "$base/BrimDeck.enhanced") -ne '1.1.0'){throw 'Online fixture did not update'}
    & $updater -Directory $base
    if($calls.downloads -ne 3){throw 'Unexpected download count'}
    Write-Host 'PASS: Enhanced launcher, stable release validation and rollback'
} finally {
    if ((Split-Path $root -Parent) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        (Split-Path $root -Leaf) -match '^BrimDeck-UpdateFixture-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Force -Recurse
    }
}
