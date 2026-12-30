#requires -Version 7.4
$ErrorActionPreference='Stop'
$updater = Join-Path $PSScriptRoot 'Update-Enhanced.ps1'
$root=Join-Path ([IO.Path]::GetTempPath()) "BrimDeck-UpdateFixture-$([guid]::NewGuid().ToString('N'))"
$base=Join-Path $root 'app'
$src=Join-Path $root 'BrimDeck-Enhanced'
$null=New-Item -ItemType Directory -Path $base,$src
function Fixture($folder,$version){
    $names=@('BrimDeck.portable','BrimDeck.enhanced','BrimDeck.exe','BrimDeck.Core.dll','Captions/extension/manifest.json','Captions/BrimDeck.Captions.exe','Update-Enhanced.ps1')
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
    Fixture $base '1.0.0'
    Fixture $src '1.1.0'
    $zip="$root/good.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($src,$zip,[IO.Compression.CompressionLevel]::Fastest,$true)
    $hash=(Get-FileHash $zip).Hash
    Reject { & $updater -Directory $base -Package $zip -Sha256 ('0'*64) }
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
    Write-Host 'PASS: Enhanced verified portable replacement and rollback'
} finally {
    if ((Split-Path $root -Parent) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        (Split-Path $root -Leaf) -match '^BrimDeck-UpdateFixture-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Force -Recurse
    }
}
