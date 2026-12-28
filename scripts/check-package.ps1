<#
.SYNOPSIS
    Packs the library and checks that the package holds what it should and nothing else.

.DESCRIPTION
    The one thing that must never happen to this package is a Commodore ROM
    ending up inside it. This builds the package and fails if it holds any
    file that isn't on a short list. If there's a directory of ROM images
    around (there never is in CI), it also looks through every file in the
    package for pieces of them.

.PARAMETER Output
    Where to put the package. Defaults to artifacts/package.

.PARAMETER RomDirectory
    A directory of ROM images to look for pieces of. Defaults to roms, and is
    skipped if it isn't there.
#>
param(
    [string] $Output = (Join-Path $PSScriptRoot '..' 'artifacts' 'package'),
    [string] $RomDirectory = (Join-Path $PSScriptRoot '..' 'roms')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$expected = @{
    '.nupkg'  = @(
        '^README\.md$',
        '^icon\.png$',
        '^lib/net10\.0/PeekPoke\.dll$',
        '^lib/net10\.0/PeekPoke\.xml$',
        '^PeekPoke\.nuspec$',
        '^_rels/\.rels$',
        '^\[Content_Types\]\.xml$',
        '^package/services/metadata/core-properties/[^/]+\.psmdcp$'
    )
    '.snupkg' = @(
        '^lib/net10\.0/PeekPoke\.pdb$',
        '^PeekPoke\.nuspec$',
        '^_rels/\.rels$',
        '^\[Content_Types\]\.xml$',
        '^package/services/metadata/core-properties/[^/]+\.psmdcp$'
    )
}

if (Test-Path $Output) {
    Remove-Item $Output -Recurse -Force
}

$project = Join-Path $PSScriptRoot '..' 'src' 'PeekPoke'
dotnet pack $project --configuration Release --output $Output --nologo
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet pack failed.'
}

# Pieces of each ROM to look for: 32 bytes from every kilobyte, leaving out
# stretches so plain (runs of one value, say) that they could turn up anywhere.
$latin1 = [System.Text.Encoding]::Latin1
$pieces = @()
if (Test-Path $RomDirectory) {
    foreach ($rom in Get-ChildItem $RomDirectory -File) {
        $bytes = [System.IO.File]::ReadAllBytes($rom.FullName)
        for ($at = 0; $at + 32 -le $bytes.Length; $at += 1024) {
            $piece = $bytes[$at..($at + 31)]
            if (($piece | Sort-Object -Unique).Count -ge 12) {
                $pieces += [pscustomobject]@{ Rom = $rom.Name; At = $at; Text = $latin1.GetString($piece) }
            }
        }
    }
}

$problems = @()
$packages = Get-ChildItem $Output -File
foreach ($kind in $expected.Keys) {
    if (-not ($packages | Where-Object Extension -eq $kind)) {
        $problems += "There's no $kind file in $Output."
    }
}

foreach ($package in $packages) {
    $allowed = $expected[$package.Extension]
    if (-not $allowed) {
        $problems += "$($package.Name) isn't a kind of file that was expected here."
        continue
    }

    $zip = [System.IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        foreach ($entry in $zip.Entries) {
            if (-not ($allowed | Where-Object { $entry.FullName -match $_ })) {
                $problems += "$($package.Name) holds $($entry.FullName), which shouldn't be in there."
            }

            if ($pieces.Count -gt 0) {
                $stream = $entry.Open()
                $memory = [System.IO.MemoryStream]::new()
                $stream.CopyTo($memory)
                $stream.Dispose()
                $text = $latin1.GetString($memory.ToArray())
                foreach ($piece in $pieces) {
                    if ($text.IndexOf($piece.Text, [System.StringComparison]::Ordinal) -ge 0) {
                        $problems += "$($package.Name) holds $($entry.FullName), which has bytes from $($piece.Rom) in it (the ones at offset $($piece.At))."
                        break
                    }
                }
            }
        }
    }
    finally {
        $zip.Dispose()
    }
}

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host $_ }
    throw "The package isn't right."
}

$looked = if ($pieces.Count -gt 0) { " Looked for $($pieces.Count) pieces of the ROMs in $RomDirectory and found none." } else { '' }
Write-Host "The package holds what it should and nothing else.$looked"
$packages | ForEach-Object { Write-Host "  $($_.Name)  $($_.Length) bytes" }
