#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Destination,
    [switch] $TestPipe
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$project = Join-Path $PSScriptRoot '../browser-captions/host'
$flags = @('-p:PublishAot=true', '-p:OptimizationPreference=Size', '-warnaserror:NU1903,NU1904')
$configuration = 'Release'
$expected = 'BrimDeck.Captions NativeAOT'
if ($TestPipe) {
    $configuration = 'NativeTest'
    $expected += ' Test'
    $flags += @('-p:DefineConstants=CAPTION_TEST', '-p:Optimize=true')
}
dotnet publish $project -c $configuration -r win-x64 --self-contained true @flags -o $Destination -v:q
$exe = Join-Path $Destination 'BrimDeck.Captions.exe'
$identity = & $exe --check-native
if ($identity -cne $expected) { throw 'Caption host native startup check failed.' }
Write-Host 'PASS: NativeAOT caption host startup'
