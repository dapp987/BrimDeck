# BrimDeck Enhanced releases

Only `dapp987/BrimDeck` runs [the Enhanced workflow](../.github/workflows/enhanced.yml). Push a reviewed `fork/integration` commit to run Windows verification and package it. The run summary records the full SHA and SHA-256. The Actions artifact `enhanced-<commit>` contains `portable.zip`. An integration push cannot publish. Owner updates still follow [staging and recovery](enhanced.md).

## Approve a release

Enable Actions on the fork and restrict pushes to `fork/integration` and creation of `enhanced-v*` tags to trusted maintainers. Block tag changes and deletion. Review workflow changes before pushing because the tagged revision supplies its own workflow. Check the remote URL and the green integration run's full SHA first.

Only after approval, the maintainer creates a new **lightweight** tag on that exact integration tip. Example with a remote named `fork` and an unused version:

```powershell
git remote get-url --push fork
git fetch fork refs/heads/fork/integration
git rev-parse FETCH_HEAD
# Stop unless this matches the reviewed SHA and the destination is dapp987/BrimDeck.
git tag --no-sign enhanced-v1.2.3 FETCH_HEAD
git push fork refs/tags/enhanced-v1.2.3
```

A fresh tag push repeats the read-only tests and packaging. The tag build's digest is authoritative because rebuilds can differ. A separate runner with contents write permission checks the digest and remote tag, then publishes only `BrimDeck-Enhanced-1.2.3.zip` and `.zip.sha256` with the commit and digest in the notes. It leaves Latest unchanged. Do not use stock `v*` tags or attach an installer or stock update feed.

## Verify or recover

Compare the release commit and SHA-256 with the successful tag run's summary. Check the download locally before extraction.

```powershell
$file = 'BrimDeck-Enhanced-1.2.3.zip'
$hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content "$file.sha256" -Raw).Trim() -cne "$hash  $file") { throw 'Checksum mismatch' }
$hash
```

If Actions is unavailable, run the [local checks and packaging](enhanced.md) on the approved clean commit plus `./scripts/enhanced/Test-EnhancedAutomation.ps1`. Record the commit and digest, keep the ZIP local and retain the last working package. For a publishing failure, inspect any draft before retrying. Never move a published tag or overwrite its assets. Use a new version for corrections.
