[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Chrome', 'Edge', 'Brave')]
    [string] $Browser,

    [ValidatePattern('^[a-p]{32}$')]
    [string] $ExtensionId,

    [switch] $Unregister
)

$ErrorActionPreference = 'Stop'
$vendor = switch ($Browser) {
    'Chrome' { 'Google\Chrome' }
    'Edge' { 'Microsoft\Edge' }
    'Brave' { 'Google\Chrome' }
}
# Brave reads Chrome's Windows registry path. Keep each browser's extension allowlist separate.
$name = if ($Browser -eq 'Brave') { 'org.brimdeck.captions_brave' } else { 'org.brimdeck.captions' }
$key = "HKCU:\Software\$vendor\NativeMessagingHosts\$name"
$folder = Join-Path $env:LOCALAPPDATA "BrimDeck\Captions\$Browser"
$manifest = Join-Path $folder "$name.json"
$existing = Get-Item -LiteralPath $key -ErrorAction SilentlyContinue
if ($existing -and $existing.GetValue('') -ne $manifest) {
    throw "Another host is registered at $key. Inspect its location before proceeding."
}

if ($Unregister) {
    if ($existing -and $PSCmdlet.ShouldProcess($key, 'Unregister caption host')) {
        Remove-Item -LiteralPath $key
    }
    return
}

if (!$ExtensionId -or $ExtensionId -cnotmatch '^[a-p]{32}$') {
    throw 'Enter the 32-letter extension ID from your browser extension manager.'
}
if (!$PSCmdlet.ShouldProcess($key, "Publish host to $folder and register for this user")) { return }

dotnet publish (Join-Path $PSScriptRoot 'host\BrimDeck.Captions.csproj') -c Release --self-contained false -o $folder
if ($LASTEXITCODE -ne 0) { throw 'Caption host build failed.' }
$json = @{
    name = $name
    description = 'BrimDeck local caption bridge'
    path = Join-Path $folder 'BrimDeck.Captions.exe'
    type = 'stdio'
    allowed_origins = @("chrome-extension://$ExtensionId/")
} | ConvertTo-Json
[IO.File]::WriteAllText($manifest, $json, [Text.UTF8Encoding]::new($false))
if (!$existing) { New-Item -Path $key -Force | Out-Null }
Set-Item -LiteralPath $key -Value $manifest
