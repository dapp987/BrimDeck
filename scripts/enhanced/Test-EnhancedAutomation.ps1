# Guard publication boundaries during upstream merges. Never run workflow commands here.
$ErrorActionPreference = 'Stop'
$workflow = Get-Content "$PSScriptRoot/../../.github/workflows/enhanced.yml" -Raw
$parts = $workflow -csplit '(?m)^  publish:\s*$'
if ($parts.Count -ne 2) { throw 'Expected separate verification and publication jobs' }
$verify, $publish = $parts
foreach ($part in $parts) {
    if (!$part.Contains("github.repository == 'dapp987/BrimDeck'")) { throw 'Missing fork restriction' }
}
foreach ($required in 'branches: [fork/integration]', "tags: ['enhanced-v*']", 'contents: read',
    'persist-credentials: false', 'git rev-parse origin/fork/integration', 'Test-Enhanced.ps1', 'Pack-Enhanced.ps1') {
    if (!$verify.Contains($required)) { throw "Missing verification gate $required" }
}
if ($verify -match 'contents:\s*write|github\.token|secrets\.' -or
    $verify.IndexOf('Test-Enhanced.ps1') -gt $verify.IndexOf('Pack-Enhanced.ps1')) {
    throw 'Testing must run read-only before packaging'
}
foreach ($required in 'needs: verify', "github.ref_type == 'tag' && github.event.created",
    'needs.verify.outputs.sha256', 'throw ''ZIP hash changed''', 'throw ''Tag changed''', '--verify-tag', '--latest=false') {
    if (!$publish.Contains($required)) { throw "Missing publication gate $required" }
}
if ($publish -match 'actions/checkout|\.ps1|Expand-Archive|update\.json|--clobber') {
    throw 'Publication must use only the verified portable ZIP and checksum'
}
Write-Host 'PASS: Enhanced release workflow boundaries'
