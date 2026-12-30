#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Stage')]
param(
    [Parameter(Mandatory,ParameterSetName='Resume')]
    [ValidatePattern('^enhanced/sync-[0-9a-f]{32}$')] [string] $Resume,
    [Parameter(Mandatory,ParameterSetName='Apply')]
    [ValidatePattern('^[0-9a-f]{40}$')] [string] $Apply
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$owner = 'https://github.com/MoFeng2223/BrimDeck.git'
function Invoke-SyncGit($directory, [string[]] $arguments) {
    $result = git -C $directory @arguments
    if ($LASTEXITCODE) { throw "Git failed in $directory ($arguments)" }
    $result
}
function Assert-CleanBranch($directory, $branch, $sha) {
    if ((Invoke-SyncGit $directory @('branch','--show-current')) -cne $branch -or
        (Invoke-SyncGit $directory @('rev-parse','HEAD')) -ne $sha -or
        (Invoke-SyncGit $directory @('status','--porcelain','--untracked-files=all'))) {
        throw "Expected a clean $branch at $sha in $directory"
    }
    $gitDir = Invoke-SyncGit $directory @('rev-parse','--absolute-git-dir')
    foreach ($operation in 'MERGE_HEAD','CHERRY_PICK_HEAD','REVERT_HEAD','rebase-apply','rebase-merge') {
        $path = Join-Path $gitDir $operation
        if (Test-Path -LiteralPath $path) { throw "Finish pending Git operation in $directory first." }
    }
}
$base = Invoke-SyncGit $root @('rev-parse','HEAD')
Assert-CleanBranch $root 'fork/integration' $base
$url = Invoke-SyncGit $root @('remote','get-url','upstream')
if ($url -cne $owner) { throw "Expected upstream $owner" }
Invoke-SyncGit $root @('fetch','--no-tags','--no-recurse-submodules','--refmap=','upstream','refs/heads/main:refs/remotes/upstream/main')
$tip = Invoke-SyncGit $root @('rev-parse','refs/remotes/upstream/main')
if ((Invoke-SyncGit $root @('merge-base',$base,$tip)) -eq $tip) {
    if ($Resume -or $Apply) { throw 'Update no longer pending.' }
    Write-Host 'Integration already contains upstream/main.'
    return
}
# Store metadata outside both worktrees. A staged merge and its verification
# are bound to the original base, the fetched source and the tested commit.
$stateDir = Join-Path (Invoke-SyncGit $root @('rev-parse','--path-format=absolute','--git-common-dir')) 'enhanced-sync'
$null = New-Item -ItemType Directory -Force -Path $stateDir
if ($Apply -or $Resume) {
    $key = if ($Apply) { $Apply } else { $Resume.Split('/')[1] }
    $record = Join-Path $stateDir "$key.json"
    if (!(Test-Path -LiteralPath $record)) { throw 'Unknown candidate or unverified SHA.' }
    $stage = Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
    if ($stage.base -ne $base -or $stage.tip -ne $tip) {
        throw 'Integration or upstream/main changed. Stage again.'
    }
    if ($Apply -and $stage.tested -ne $Apply) { throw 'Unverified SHA.' }
} else {
    $key = "sync-$([guid]::NewGuid().ToString('N'))"
    $stage = @{
        base = $base
        tip = $tip
        branch = "enhanced/$key"
        path = Join-Path (Split-Path $root -Parent) "enhanced-$key"
    }
    Invoke-SyncGit $root @('worktree','add','-b',$stage.branch,$stage.path,$base)
    $stage | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $stateDir "$key.json")
    Write-Host "Candidate: $($stage.path)"
    Write-Host "After resolving and committing any fixes, run from integration: ./scripts/enhanced/Sync-Upstream.ps1 -Resume $($stage.branch)"
    Invoke-SyncGit $stage.path @('merge','--no-ff','--no-edit',$tip)
}

$candidate = $stage.path
$sha = Invoke-SyncGit $candidate @('rev-parse','HEAD')
Assert-CleanBranch $candidate $stage.branch $sha
foreach ($parent in $base, $tip) {
    Invoke-SyncGit $root @('merge-base','--is-ancestor',$parent,$sha)
}
if (Invoke-SyncGit $root @('diff','--name-only',$base,$sha,'--',':(icase)scripts/enhanced')) {
    throw 'Protected scripts changed. Review and restore scripts/enhanced before verification.'
}
if ($Apply) {
    if ($sha -ne $Apply) { throw 'Candidate changed. Verify again.' }
    Assert-CleanBranch $root 'fork/integration' $base
    Invoke-SyncGit $root @('merge','--ff-only','--no-overwrite-ignore',$sha)
    Write-Host "Integration advanced to $sha. No push performed."
    return
}

$proof = Join-Path $stateDir "$sha.json"
if (Test-Path -LiteralPath $proof) { Remove-Item -LiteralPath $proof }
Push-Location -LiteralPath $candidate
try {
    pwsh -NoProfile -File ./scripts/enhanced/Test-Enhanced.ps1
    if ($LASTEXITCODE) { throw "Verification failed in $candidate." }
} finally {
    Pop-Location
}
Assert-CleanBranch $candidate $stage.branch $sha
Assert-CleanBranch $root 'fork/integration' $base

[pscustomobject]@{ base=$base; tip=$tip; branch=$stage.branch; path=$candidate; tested=$sha } |
    ConvertTo-Json | Set-Content -LiteralPath $proof
Write-Host "Review: git diff $base $sha"
Write-Host "To promote: ./scripts/enhanced/Sync-Upstream.ps1 -Apply $sha"
