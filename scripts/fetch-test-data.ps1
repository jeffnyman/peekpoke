# Fetches the third-party test data that the test suite runs against.
#
# The data is far too big to live in this repo (about 1 GB), so it gets pulled
# into testdata/, which is git-ignored. Everything is pinned to a specific
# commit so that a test run today and a test run next year see the same data.

$ErrorActionPreference = 'Stop'

function Invoke-Git {
    git @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed with exit code $LASTEXITCODE"
    }
}

# Checks out part of a repository at one commit, without its history and
# without downloading the files that aren't wanted. The patterns are in
# .gitignore style and say which paths to keep.
function Get-PinnedFiles {
    param(
        [string] $Name,
        [string] $Repo,
        [string] $Commit,
        [string[]] $Patterns,
        [string] $Marker,
        [string] $Description
    )

    $dest = "$PSScriptRoot/../testdata/$Name"

    if (Test-Path "$dest/$Marker") {
        Write-Host "$Description already in place."
        return
    }

    if (-not (Test-Path "$dest/.git")) {
        Invoke-Git init --quiet $dest
        Invoke-Git -C $dest remote add origin $Repo
    }

    Invoke-Git -C $dest sparse-checkout set --no-cone @Patterns
    Invoke-Git -C $dest fetch --depth 1 --filter=blob:none origin $Commit
    Invoke-Git -C $dest checkout --quiet FETCH_HEAD

    Write-Host "$Description fetched into testdata/$Name."
}

# Single-step CPU tests: https://github.com/SingleStepTests/65x02 (MIT)
Get-PinnedFiles `
    -Name '65x02' `
    -Repo 'https://github.com/SingleStepTests/65x02' `
    -Commit '2f6980a2d95757486c7bee24355c360e40e2a224' `
    -Patterns '/6502/v1/' `
    -Marker '6502/v1/ff.json' `
    -Description 'Single-step CPU tests'

# Wolfgang Lorenz's C64 emulator test suite, version 2.15. The suite itself
# is public domain. This copy of it comes out of a larger repository,
# https://github.com/floooh/chips-test (MIT), and only the suite's own
# directory is fetched: the programs, their sources, and the notes.
Get-PinnedFiles `
    -Name 'lorenz' `
    -Repo 'https://github.com/floooh/chips-test' `
    -Commit '66e33887371ef7b2e4daa21e8e0902f676d0b72a' `
    -Patterns '/tests/testsuite-2.15/bin/*', '!/tests/testsuite-2.15/bin/dump.h', '/tests/testsuite-2.15/ascii-src/*', '/tests/testsuite-2.15/*.txt' `
    -Marker 'tests/testsuite-2.15/bin/cia1ta' `
    -Description 'Lorenz test suite'

# Video and sound chip test programs from the VICE project's test collection.
# These are programs that run on a C64, not emulator code. The collection
# doesn't state a license, so it stays out of this repo and only the
# directories the tests use are fetched. It lives in VICE's Subversion
# repository, and this is a git mirror of it.
$viceDirectories = 'colorram', 'phi1timing', 'split-tests/bascan', 'split-tests/spritescan', 'spritecollclear',
    'spritecollisions', 'spritegap', 'spriterestart', 'spritesteal', 'spritevssprite', 'spritex', 'spritey', 'vspbug'
Get-PinnedFiles `
    -Name 'vice-testprogs' `
    -Repo 'https://github.com/libsidplayfp/VICE-testprogs' `
    -Commit 'e7aa2aab2e5ac4208fcd53acd4bb237902149e4f' `
    -Patterns (@($viceDirectories | ForEach-Object { "/VICII/$_/" }) + '/SID/') `
    -Marker 'SID/ringmod/ringmodtest.prg' `
    -Description 'VICE video and sound chip test programs'
