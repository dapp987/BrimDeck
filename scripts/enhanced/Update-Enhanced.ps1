#requires -Version 7.4
# Run from outside the application folder with BrimDeck closed. The previous
# directory is retained, including any personal extras outside the manifest.
[CmdletBinding(SupportsShouldProcess,DefaultParameterSetName='Online')]
param(
    [string] $Directory = $PSScriptRoot,
    [Parameter(Mandatory,ParameterSetName='Local')] [string] $Package,
    [Parameter(Mandatory,ParameterSetName='Local')] [ValidatePattern('^[a-fA-F0-9]{64}$')] [string] $Sha256,
    [Parameter(Mandatory,ParameterSetName='Restore')] [string] $Rollback
)
$ErrorActionPreference='Stop'
function Assert-Portable($path, [switch]$Enhanced) {
    if ((Get-Item -LiteralPath $path).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Refusing a linked directory.' }
    $required=@('BrimDeck.portable','BrimDeck.exe','BrimDeck.Core.dll','Captions/extension/manifest.json','Captions/BrimDeck.Captions.exe')
    if($Enhanced){$required+=@('BrimDeck.enhanced','Update-Enhanced.ps1','Update-Enhanced.cmd',
        'Captions/Register.ps1','Captions/extension/captions.js','Captions/extension/worker.js','Captions/extension/timeline.js','Captions/extension/timedtext.js')}
    $list=@((Get-Content -LiteralPath (Join-Path $path 'BrimDeck.portable')) -replace '\\','/')
    foreach($file in $required){
        if($file -notin $list -or !(Get-Item -LiteralPath (Join-Path $path $file)).Length){
            throw "Missing or empty portable file: $file"
        }
    }
    if($Enhanced){
        $files=@(Get-ChildItem -LiteralPath $path -Recurse -Force -File | ForEach-Object {
            $_.FullName.Substring($path.Length+1).Replace('\','/')
        })
        if(Compare-Object $list $files -CaseSensitive){throw 'Portable manifest differs from extracted files.'}
    }
    foreach($file in $list){
        if(!$file -or $file -match '(^/|:|(^|/)\.\.?(/|$))' -or !(Test-Path -LiteralPath (Join-Path $path $file) -PathType Leaf)){
            throw "Invalid or missing package file: $file"
        }
    }
}
function Get-EnhancedVersion($path) {
    $marker=Join-Path $path 'BrimDeck.enhanced'
    if (!(Test-Path -LiteralPath $marker)) { return [version]'0.0.0' }
    $v=(Get-Content -LiteralPath $marker -Raw).Trim()
    if($v -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or ([version]$v).ToString() -cne $v){throw 'Invalid Enhanced version'}
    [version]$v
}
$target=(Get-Item -LiteralPath $Directory).FullName
$parent=Split-Path $target -Parent
$leaf=Split-Path $target -Leaf
if(!$parent -or !$leaf -or (Get-Location).Path.StartsWith("$target\",[StringComparison]::OrdinalIgnoreCase) -or (Get-Location).Path -eq $target){
    throw 'Run the updater from outside the application folder.'
}
Assert-Portable $target
if(Get-Process BrimDeck -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $target 'BrimDeck.exe') }){
    throw 'Exit BrimDeck before updating.'
}
$version=Get-EnhancedVersion $target
$id=[guid]::NewGuid().ToString('N')
$backup=Join-Path $parent "$leaf.backup-$id"
if($Rollback){
    $source=(Get-Item -LiteralPath $Rollback).FullName
    if((Split-Path $source -Parent) -ne $parent -or (Split-Path $source -Leaf) -notmatch ('^'+[regex]::Escape($leaf)+'\.backup-[a-f0-9]{32}$')){
        throw 'Use a sibling backup created for this application.'
    }
    Assert-Portable $source
    if(!$PSCmdlet.ShouldProcess($target,"Restore $source")){return}
} else {
    if(!$Package){
        $api='https://api.github.com/repos/dapp987/BrimDeck/releases?per_page=100'
        $releases=Invoke-RestMethod -Uri $api -TimeoutSec 30 -MaximumRedirection 0
        $release=$releases | Where-Object {
            $_.draft -is [bool] -and !$_.draft -and $_.prerelease -is [bool] -and !$_.prerelease -and
            $_.tag_name -is [string] -and $_.tag_name -cmatch '^enhanced-v([0-9]+\.[0-9]+\.[0-9]+)\z' -and
            [string]($Matches[1] -as [version]) -ceq $Matches[1]
        } |
            Sort-Object { [version]$_.tag_name.Substring(10) } -Descending | Select-Object -First 1
        if(!$release -or [version]$release.tag_name.Substring(10) -le $version){Write-Host 'No newer Enhanced release.';return}
        $next=$release.tag_name.Substring(10)
        $name="BrimDeck-Enhanced-$next.zip"
        $assets=@($release.assets | Where-Object { $_.name -is [string] -and $_.name -ceq $name })
        if($release.assets -isnot [array] -or $assets.Count -ne 1){throw 'Missing or ambiguous Enhanced ZIP.'}
        $asset=$assets[0]
        if($asset.state -isnot [string] -or $asset.state -cne 'uploaded' -or
            ($asset.size -isnot [int] -and $asset.size -isnot [long]) -or $asset.size -le 0 -or $asset.size -gt 1GB -or
            $asset.digest -isnot [string] -or $asset.digest -cnotmatch '^sha256:([0-9a-fA-F]{64})\z'){
            throw 'Invalid Enhanced ZIP state, size or digest.'
        }
        $Sha256=$Matches[1]
        $uri="https://github.com/dapp987/BrimDeck/releases/download/enhanced-v$next/$name"
        if($asset.browser_download_url -isnot [string] -or $asset.browser_download_url -cne $uri){throw 'Unexpected package address'}
        Write-Host "Enhanced $version -> $next ($($asset.size) bytes)"
    }
    if(!$PSCmdlet.ShouldProcess($target,'Replace with verified Enhanced package')){return}
    $stage=Join-Path $parent "$leaf.stage-$id"
    $null=New-Item -ItemType Directory -Path $stage
    if(!$Package){
        $Package=Join-Path $stage 'release.zip'
        Invoke-WebRequest -Uri $uri -OutFile $Package -TimeoutSec 600
    }
    $archive=(Get-Item -LiteralPath $Package).FullName
    $stream=[IO.File]::OpenRead($archive)
    try {
        if($PSCmdlet.ParameterSetName -eq 'Online' -and $stream.Length -ne $asset.size){throw 'Download size mismatch'}
        if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $Sha256){throw 'Checksum mismatch'}
        $zipFile=[IO.Compression.ZipFile]::OpenRead($archive)
        try {
            $expanded=0L
            foreach($entry in $zipFile.Entries){
                $expanded+=$entry.Length
                if($expanded -gt 3GB -or $entry.FullName -cnotmatch '^BrimDeck-Enhanced/' -or
                    $entry.FullName -match '[:\\]|//|[. ](/|$)'){
                    throw 'Unexpected ZIP path or expanded size.'
                }
            }
        } finally { $zipFile.Dispose() }
        $stream.Position=0
        [IO.Compression.ZipFile]::ExtractToDirectory($stream,$stage)
    } finally {$stream.Dispose()}
    if($PSCmdlet.ParameterSetName -eq 'Online'){Remove-Item -LiteralPath $archive}
    $source=Join-Path $stage 'BrimDeck-Enhanced'
    Assert-Portable $source -Enhanced
    $newVersion=Get-EnhancedVersion $source
    if($PSCmdlet.ParameterSetName -eq 'Online' -and $newVersion.ToString() -ne $next){throw 'Package version mismatch'}
    if($newVersion -lt $version){throw 'Use -Rollback to restore an earlier version.'}
}
# Rename only directories we just checked. Never delete either copy on failure.
[IO.Directory]::Move($target,$backup)
try { [IO.Directory]::Move($source,$target) }
catch {
    Write-Warning "Replacement failed. Restoring the previous copy from $backup"
    [IO.Directory]::Move($backup,$target)
    throw
}
if(!$Rollback){
    try { [IO.Directory]::Delete($stage) }
    catch { Write-Warning "Updated successfully but could not remove staging folder $stage" }
}
Write-Host "Ready to launch $target\BrimDeck.exe"
Write-Host "Rollback directory: $backup"
Write-Host 'Reload your existing caption extension. See MULAI-DI-SINI.txt for host updates.'
