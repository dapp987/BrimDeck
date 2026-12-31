#requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $PSScriptRoot '../PortablePackage.ps1')

function Assert-VerifiedCommit($Commit) {
    $stamp = '.artifacts/enhanced/verified.txt'
    if (!(Test-Path $stamp) -or (Get-Content $stamp -Raw).Trim() -ne $Commit -or
        (git rev-parse HEAD) -ne $Commit -or (git status --porcelain)) {
        throw 'Run Test-Enhanced.ps1 successfully on this clean commit before packaging.'
    }
}

function Copy-CaptionAssets($Destination) {
    Copy-Item 'scripts/browser-captions/extension' -Destination $Destination -Recurse
    # Keep browser names, registry handling and origin restrictions in one source.
    $source = Get-Content 'scripts/browser-captions/Register.ps1' -Raw
    $copy = @(
        'New-Item -ItemType Directory -Force -Path $folder | Out-Null'
        'Copy-Item -LiteralPath (Join-Path $PSScriptRoot "BrimDeck.Captions.exe") -Destination $folder -Force'
    ) -join [Environment]::NewLine
    $script = $source -replace '(?m)^dotnet publish .+\r?\nif \(\$LASTEXITCODE.+', $copy
    if ($script.Contains('dotnet publish') -or !$script.Contains($copy)) {
        throw 'Review changes to the caption host build step in Register.ps1.'
    }
    $script.Replace('Publish host', 'Copy host') | Set-Content "$Destination/Register.ps1"
    foreach ($browser in 'Chrome','Brave','Edge') {
        & "$Destination/Register.ps1" -Browser $browser -ExtensionId ('a' * 32) -WhatIf
    }
}

function Assert-Archive($Path, $Root, $Folder, $Required) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry("$Folder/BrimDeck.portable").Open())
        try { $manifest = ($reader.ReadToEnd().Trim() -split '\r?\n') -replace '\\','/' }
        finally { $reader.Dispose() }
        $expected = @($manifest | ForEach-Object { "$Folder/$_" })
        if (Compare-Object $expected $zip.Entries.FullName -CaseSensitive) {
            throw 'Portable manifest differs from ZIP entries.'
        }
        foreach ($name in $Required) {
            $entry = $zip.GetEntry("$Folder/$name")
            if (!$entry -or !$entry.Length) { throw "Missing or empty package file $name" }
        }
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName.Substring($Folder.Length + 1)
            if ($name -eq 'BrimDeck.portable') { continue }
            $stream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $Root $name)).Hash) {
                throw "ZIP content mismatch for $name"
            }
        }
        Write-Host "Verified portable manifest and $($manifest.Count - 1) file hashes."
    } finally { $zip.Dispose() }
}

Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $commit = git rev-parse HEAD
    Assert-VerifiedCommit $commit
    $short = git rev-parse --short HEAD
    $output = (New-Item -ItemType Directory -Path ".artifacts/enhanced/pack-$([guid]::NewGuid().ToString('N'))").FullName
    $root = "$output/app"
    $folder = 'BrimDeck-Enhanced'
    $required = @(
        'BrimDeck.exe', 'BrimDeck.dll', 'BrimDeck.Core.dll', 'BrimDeck.Protocol.dll', 'BrimDeck.runtimeconfig.json'
        'coreclr.dll', 'PresentationFramework.dll', 'BrimDeck.Notify.exe', 'brim.exe', 'BrimDeck.Startup.exe'
        'BrimDeck.enhanced', 'Update-Enhanced.ps1', 'Update-Enhanced.cmd', 'LICENSE', 'ThirdPartyNotices.txt', 'MULAI-DI-SINI.txt', 'Captions/Register.ps1', 'Captions/BrimDeck.Captions.exe'
        'Captions/extension/manifest.json', 'Captions/extension/captions.js', 'Captions/extension/worker.js','Captions/extension/timeline.js','Captions/extension/timedtext.js'
    )
    # Publish shared runtime files last from the ReadyToRun desktop app.
    foreach ($project in 'BrimDeck.Notify','BrimDeck.Cli','BrimDeck') {
        dotnet publish "src/$project" -c Release -r win-x64 --self-contained true -o $root -v:q
    }
    foreach ($project in 'src/BrimDeck.Startup','scripts/browser-captions/host') {
        $name = Split-Path $project -Leaf
        dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true -p:EnableCompressionInSingleFile=true -o "$output/$name" -v:q
    }
    Copy-Item "$output/BrimDeck.Startup/BrimDeck.Startup.exe" $root
    $captions = (New-Item -ItemType Directory -Path "$root/Captions").FullName
    Copy-Item "$output/host/BrimDeck.Captions.exe" $captions
    Copy-CaptionAssets $captions
    Copy-Item 'docs/enhanced-start.txt' "$root/MULAI-DI-SINI.txt"
    foreach ($rid in 'linux-x64','linux-arm64','linux-musl-x64','linux-musl-arm64') {
        dotnet publish src/BrimDeck.WslAgent -c Release -r $rid -o "$output/$rid" -v:q
        $destination = New-Item -ItemType Directory -Path "$root/wsl/$rid"
        Copy-Item "$output/$rid/brimdeck-agent" $destination.FullName
        $required += "wsl/$rid/brimdeck-agent"
    }
    $version = '0.0.0'
    if ($env:GITHUB_REF_TYPE -eq 'tag') {
        if ($env:GITHUB_REF_NAME -cnotmatch '^enhanced-v([0-9]+\.[0-9]+\.[0-9]+)$') { throw 'Invalid Enhanced tag' }
        $version = $Matches[1]
    } elseif ($env:BRIMDECK_ENHANCED_VERSION) {
        if ($env:BRIMDECK_ENHANCED_VERSION -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Invalid Enhanced version' }
        $version = $env:BRIMDECK_ENHANCED_VERSION
    }
    Set-Content "$root/BrimDeck.enhanced" $version -Encoding ascii
    Copy-Item "$PSScriptRoot/Update-Enhanced.ps1" "$root/Update-Enhanced.ps1"
    Copy-Item "$PSScriptRoot/Update-Enhanced.cmd" "$root/Update-Enhanced.cmd"
    $pending = "$output/package.partial"
    New-PortablePackage -SourceDir $root -Destination $pending -Folder $folder | Out-Null
    Assert-Archive $pending $root $folder $required
    Assert-VerifiedCommit $commit
    $archive = "$output/$folder-$short-win-x64.zip"
    Move-Item -LiteralPath $pending -Destination $archive
    Write-Host $archive
    Write-Host "SHA256 $((Get-FileHash -LiteralPath $archive).Hash)"
} finally { Pop-Location }
