# Fetches the third-party test data that the test suite runs against.
#
# The data is far too big to live in this repo (about 1 GB), so it gets pulled
# into testdata/, which is git-ignored. Everything is pinned to a specific
# commit so that a test run today and a test run next year see the same data.

$ErrorActionPreference = 'Stop'

# Single-step CPU tests: https://github.com/SingleStepTests/65x02 (MIT)
$repo = 'https://github.com/SingleStepTests/65x02'
$commit = '2f6980a2d95757486c7bee24355c360e40e2a224'
$subset = '6502/v1'
$dest = "$PSScriptRoot/../testdata/65x02"

function Invoke-Git {
    git @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

if (Test-Path "$dest/$subset/ff.json") {
    Write-Host "Single-step CPU tests are already in place."
    exit 0
}

if (-not (Test-Path "$dest/.git")) {
    Invoke-Git init --quiet $dest
    Invoke-Git -C $dest remote add origin $repo
}

Invoke-Git -C $dest sparse-checkout set $subset
Invoke-Git -C $dest fetch --depth 1 --filter=blob:none origin $commit
Invoke-Git -C $dest checkout --quiet FETCH_HEAD

Write-Host "Single-step CPU tests fetched into testdata/65x02."
