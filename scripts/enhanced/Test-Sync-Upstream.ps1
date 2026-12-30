#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$fixture = Join-Path ([IO.Path]::GetTempPath()) "Enhanced sync $([guid]::NewGuid().ToString('N'))"
$owner = Join-Path $fixture owner
$fork = Join-Path $fixture fork
function Invoke-FixtureGit($directory, [string[]]$arguments) {
    $result = git -C $directory @arguments
    if ($LASTEXITCODE) { throw "Fixture git failed: $arguments" }
    $result
}
function Assert-Case($name, $ok) {
    if (!$ok) { throw "FAIL: $name" }
    Write-Host "PASS: $name"
}
function Invoke-FixtureSync([string[]]$options = @(), [switch]$Fail) {
    $output = pwsh -NoProfile -File "$fork/scripts/enhanced/Sync-Upstream.ps1" @options 2>&1
    if (($LASTEXITCODE -ne 0) -ne $Fail.IsPresent) { throw ($output -join [Environment]::NewLine) }
    $output -join [Environment]::NewLine
}
function Save-Fixture($dir) {
    Invoke-FixtureGit $dir @('add','.')
    Invoke-FixtureGit $dir @('commit','-qm','fixture')
}
try {
    foreach ($dir in $owner, $fork) {
        New-Item -Type Directory $dir | Out-Null
        Invoke-FixtureGit $dir @('init','-q','-b','main')
        Invoke-FixtureGit $dir @('config','user.name','Fixture')
        Invoke-FixtureGit $dir @('config','user.email','fixture@example.invalid')
        Invoke-FixtureGit $dir @('config','commit.gpgsign','false')
    }
    'original' | Set-Content "$owner/title"
    Save-Fixture $owner
    Invoke-FixtureGit $fork @('remote','add','upstream',$owner)
    Invoke-FixtureGit $fork @('fetch','-q','upstream')
    Invoke-FixtureGit $fork @('switch','-qc','fork/integration','upstream/main')
    $tools = New-Item -Type Directory "$fork/scripts/enhanced"
    # Substitute only the owner in this disposable copy. Production has no arbitrary URL flag.
    (Get-Content "$PSScriptRoot/Sync-Upstream.ps1" -Raw).Replace('https://github.com/MoFeng2223/BrimDeck.git',$owner) | Set-Content "$tools/Sync-Upstream.ps1"
    'if (Test-Path fail) { throw "fixture failed" }' | Set-Content "$tools/Test-Enhanced.ps1"
    'enhanced' | Set-Content "$fork/title"
    Save-Fixture $fork
    $base = Invoke-FixtureGit $fork @('rev-parse','HEAD')
    $null = Invoke-FixtureSync
    Assert-Case 'no changes create no worktree' (@(Invoke-FixtureGit $fork @('worktree','list')).Count -eq 1)
    'added' | Set-Content "$owner/change"
    Save-Fixture $owner
    'local' | Set-Content "$fork/dirty"
    $null = Invoke-FixtureSync -Fail
    Assert-Case 'dirty integration protected' ((Get-Content "$fork/dirty") -eq 'local')
    Remove-Item -LiteralPath "$fork/dirty"
    Invoke-FixtureGit $fork @('remote','set-url','upstream',$fork)
    Assert-Case 'wrong remote rejected' ((Invoke-FixtureSync -Fail) -match 'Expected upstream')
    Invoke-FixtureGit $fork @('remote','set-url','upstream',$owner)

    function Get-Candidate {
        $branch = Invoke-FixtureGit $fork @('branch','--list','enhanced/sync-*','--format=%(refname:short)')
        if (@($branch).Count -ne 1) { throw 'Expected one candidate' }
        $path = Invoke-FixtureGit $fork @('branch','--list',$branch,'--format=%(worktreepath)')
        $branch, $path
    }
    function Remove-Candidate {
        Invoke-FixtureGit $fork @('worktree','remove',$path)
        Invoke-FixtureGit $fork @('branch','-d',$branch)
    }
    $null = Invoke-FixtureSync
    $branch, $path = Get-Candidate
    $sha = Invoke-FixtureGit $path @('rev-parse','HEAD')
    Assert-Case 'staged separately' ((Test-Path "$path/change") -and !(Test-Path "$fork/change"))
    $null = Invoke-FixtureSync -options @('-Apply',$base) -Fail
    'new base' | Set-Content "$fork/base"
    Save-Fixture $fork
    $null = Invoke-FixtureSync -options @('-Apply',$sha) -Fail
    Assert-Case 'stale base blocked' (!(Test-Path "$fork/change"))
    Invoke-FixtureGit $fork @('worktree','remove',$path)
    # Keep the superseded commit under an archive name.
    Invoke-FixtureGit $fork @('branch','-m',$branch,'archive')
    $null = Invoke-FixtureSync
    $branch, $path = Get-Candidate
    $sha = Invoke-FixtureGit $path @('rev-parse','HEAD')
    $null = Invoke-FixtureSync -options @('-Apply',$sha)
    Assert-Case 'explicit verified promotion' ((Invoke-FixtureGit $fork @('rev-parse','HEAD')) -eq $sha)
    Remove-Candidate

    'upstream' | Set-Content "$owner/title"
    Save-Fixture $owner
    $null = Invoke-FixtureSync -Fail
    $branch, $path = Get-Candidate
    Assert-Case 'conflict isolated' ((Get-Content "$fork/title") -eq 'enhanced' -and
        (Invoke-FixtureGit $path @('diff','--name-only','--diff-filter=U')) -eq 'title')
    'resolved' | Set-Content "$path/title"
    Save-Fixture $path
    $sha = Invoke-FixtureGit $path @('rev-parse','HEAD')
    $null = Invoke-FixtureSync -options @('-Apply',$sha) -Fail
    $null = Invoke-FixtureSync -options @('-Resume',$branch)
    $null = Invoke-FixtureSync -options @('-Apply',$sha)
    Assert-Case 'resolved conflict retested' ((Get-Content "$fork/title") -eq 'resolved')
    Remove-Candidate

    'fail' | Set-Content "$owner/fail"
    Save-Fixture $owner
    Assert-Case 'failed checks stop' ((Invoke-FixtureSync -Fail) -match 'fixture failed')
    $branch, $path = Get-Candidate
    $sha = Invoke-FixtureGit $path @('rev-parse','HEAD')
    $null = Invoke-FixtureSync -options @('-Apply',$sha) -Fail
    Assert-Case 'failed candidate cannot apply' (!(Test-Path "$fork/fail"))
    Remove-Item -LiteralPath "$path/fail"
    Save-Fixture $path
    $null = Invoke-FixtureSync -options @('-Resume',$branch)
    $sha = Invoke-FixtureGit $path @('rev-parse','HEAD')
    $null = Invoke-FixtureSync -options @('-Apply',$sha)
    Remove-Candidate

    New-Item -Type Directory "$owner/scripts/enhanced" | Out-Null
    'throw "untrusted"' | Set-Content "$owner/scripts/enhanced/other.ps1"
    Save-Fixture $owner
    Assert-Case 'guarded checks' ((Invoke-FixtureSync -Fail) -match 'Protected scripts')
}
finally {
    $expected = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ((Split-Path $fixture -Leaf) -match '^Enhanced sync [a-f0-9]{32}$' -and
        [IO.Path]::GetFullPath($fixture).StartsWith($expected) -and (Test-Path -LiteralPath $fixture)) {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
