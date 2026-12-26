#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$publicHeaders = @{ Accept = 'application/vnd.github+json'; 'Cache-Control' = 'no-cache' }

function Get-ReleaseContext([string] $Version) {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'A stable Major.Minor.Patch version is required.' }
    $env:GH_PROMPT_DISABLED = '1'
    $repository = 'EomTaeWook/Eidolon'
    $tag = 'v' + $Version
    $repositoryDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
    $releaseDirectory = Join-Path $repositoryDirectory ('artifacts/release-' + $Version)
    $packageNames = [ordered]@{
        'win-x64' = "Eidolon-$tag-win-x64.exe"
        'osx-arm64' = "Eidolon-$tag-osx-arm64.app.zip"
        'osx-x64' = "Eidolon-$tag-osx-x64.app.zip"
    }
    return [pscustomobject]@{
        Repository = $repository
        PublicApi = "https://api.github.com/repos/$repository"
        Version = $Version
        Tag = $tag
        PackageNames = $packageNames
        ChecksumName = 'SHA256SUMS.txt'
        AssetNames = @($packageNames.Values) + @('SHA256SUMS.txt')
        RepositoryDirectory = $repositoryDirectory
        ReleaseDirectory = $releaseDirectory
        PublishDirectory = Join-Path $releaseDirectory 'publish'
        PublicDirectory = Join-Path $releaseDirectory 'public'
        PreviousDirectory = Join-Path $releaseDirectory 'previous'
        PreviousListPath = Join-Path $releaseDirectory 'previous/Previous-Release-Assets.json'
        DeletionRecordPath = Join-Path $releaseDirectory 'previous/Deletion-Records.txt'
        SourceCommitPath = Join-Path $releaseDirectory 'source-commit.txt'
    }
}

# Release notes contain Korean text, so tool output is always decoded as UTF-8.
function Invoke-Tool([string] $Command, [string[]] $Arguments) {
    $previousEncoding = [Console]::OutputEncoding
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    try {
        $output = & $Command @Arguments
        if ($LASTEXITCODE -ne 0) { throw "$Command $($Arguments -join ' ') failed with exit code $LASTEXITCODE." }
    } finally {
        [Console]::OutputEncoding = $previousEncoding
    }
    return $output -join "`n"
}

function Get-FileDigest([string] $Path) {
    return 'sha256:' + (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-ReleaseCommit($Context) {
    $commit = (Get-Content -LiteralPath $Context.SourceCommitPath -Raw).Trim()
    $tagCommit = Invoke-Tool 'git' @('-C', $Context.RepositoryDirectory, 'rev-parse', "$($Context.Tag)^{commit}")
    if ($tagCommit -cne $commit) { throw "The local tag $($Context.Tag) does not point to the staged source commit." }
    return $commit
}

function Get-ReleaseNotes($Context) {
    $notes = Invoke-Tool 'git' @('-C', $Context.RepositoryDirectory, 'show', "$($Context.Tag):Docs/Releases/$($Context.Version).md")
    return $notes.Replace("`r`n", "`n").Trim()
}

function Assert-ReleaseNotes($Context, $Release) {
    if ("$($Release.body)".Replace("`r`n", "`n").Trim() -cne (Get-ReleaseNotes $Context)) {
        throw 'The release body differs from the tagged release notes.'
    }
}

function Assert-Checksums($Context, [string] $Directory) {
    $checksums = @(Get-Content -LiteralPath (Join-Path $Directory $Context.ChecksumName))
    if ($checksums.Count -ne $Context.PackageNames.Count) { throw 'The checksum list has an unexpected number of entries.' }
    foreach ($name in $Context.PackageNames.Values) {
        $hash = (Get-FileDigest (Join-Path $Directory $name)).Substring('sha256:'.Length)
        if ("$hash  $name" -cnotin $checksums) { throw "The checksum list does not match $name." }
    }
}

function Assert-ReleaseAsset($Context, $Asset, [string] $Directory) {
    if ($Asset.name -cnotin $Context.AssetNames) { throw "Unexpected release asset: $($Asset.name)." }
    $file = Get-Item -LiteralPath (Join-Path $Directory $Asset.name)
    if ($Asset.state -ne 'uploaded' -or $Asset.size -ne $file.Length -or $Asset.digest -cne (Get-FileDigest $file.FullName)) {
        throw "The GitHub asset does not match the local file: $($Asset.name)."
    }
}

function Assert-ReleaseAssets($Context, $Release, [string] $Directory) {
    if (@($Release.assets).Count -ne $Context.AssetNames.Count) { throw 'The GitHub release has an unexpected number of assets.' }
    foreach ($asset in $Release.assets) { Assert-ReleaseAsset $Context $asset $Directory }
}

function Get-PublicLatestRelease($Context) {
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        if ($attempt -gt 0) { Start-Sleep -Seconds 3 }
        $latest = Invoke-RestMethod -Uri "$($Context.PublicApi)/releases/latest" -Headers $publicHeaders -TimeoutSec 30
        if ($latest.tag_name -ceq $Context.Tag) { break }
    }
    if ($latest.tag_name -cne $Context.Tag -or $latest.draft -or $latest.prerelease) {
        throw "$($Context.Tag) is not the public latest stable release."
    }
    return $latest
}

function Get-PublicTagCommit($Context) {
    return (Invoke-RestMethod -Uri "$($Context.PublicApi)/git/ref/tags/$($Context.Tag)" -Headers $publicHeaders -TimeoutSec 30).object.sha
}

function Get-PublicPreviousReleases($Context) {
    Invoke-RestMethod -Uri "$($Context.PublicApi)/releases?per_page=100" -Headers $publicHeaders -TimeoutSec 30 -FollowRelLink |
        ForEach-Object { $_ } |
        Where-Object tag_name -CNE $Context.Tag
}

# The record keeps one line per step: requested before the request, then deleted or failed.
# It is stored with the saved list, so a new backup never reuses earlier records.
function Add-DeletionRecord($Context, $AssetId, [ValidateSet('requested', 'deleted', 'failed')][string] $State) {
    [IO.File]::AppendAllText($Context.DeletionRecordPath, "$State $AssetId`n")
}

function Get-DeletionStates($Context) {
    $states = @{}
    if (Test-Path -LiteralPath $Context.DeletionRecordPath) {
        foreach ($line in Get-Content -LiteralPath $Context.DeletionRecordPath) {
            if ($line -cnotmatch '^(requested|deleted|failed) (\d+)$') { throw "The deletion record is damaged: $($Context.DeletionRecordPath)." }
            $states[$Matches[2]] = $Matches[1]
        }
    }
    return $states
}

function Test-ReleaseAsset($Context, $AssetId) {
    $output = & gh api "repos/$($Context.Repository)/releases/assets/$AssetId" --silent 2>&1
    if ($LASTEXITCODE -eq 0) { return $true }
    if ("$output" -match 'HTTP 404') { return $false }
    throw "GitHub did not confirm whether the asset still exists: $output"
}

# A 4xx answer means that GitHub refused the request, so it is never recorded as a deletion.
# After a lost response or a server error, an asset that is gone counts as deleted by this
# request. If the result stays unknown, the last state is requested and the next run stops
# when the asset is missing.
function Remove-ReleaseAsset($Context, $AssetId, [string] $Label) {
    Add-DeletionRecord $Context $AssetId 'requested'
    $output = & gh api --method DELETE "repos/$($Context.Repository)/releases/assets/$AssetId" --silent 2>&1
    if ($LASTEXITCODE -ne 0) {
        if ("$output" -match 'HTTP 4\d\d') {
            Add-DeletionRecord $Context $AssetId 'failed'
            throw "GitHub refused to delete the asset: $Label. $output"
        }
        if (Test-ReleaseAsset $Context $AssetId) {
            Add-DeletionRecord $Context $AssetId 'failed'
            throw "GitHub still has the asset after the deletion failed: $Label. $output"
        }
    }
    Add-DeletionRecord $Context $AssetId 'deleted'
}

# Compares the saved list with GitHub in both directions, and with the saved copies.
# An asset may be missing on GitHub only if the removal script recorded it as deleted.
function Assert-PreviousReleases($Context, $Releases) {
    if (!(Test-Path -LiteralPath $Context.PreviousListPath -PathType Leaf)) {
        throw "The list of previous releases has not been saved: $($Context.PreviousListPath)."
    }
    $records = @(Get-Content -LiteralPath $Context.PreviousListPath -Raw | ConvertFrom-Json)
    $deletionStates = Get-DeletionStates $Context
    foreach ($release in $Releases) {
        if (!($records | Where-Object { $_.releaseId -eq $release.id -and $_.tag -ceq $release.tag_name })) {
            throw "The release is not in the saved list: $($release.tag_name)."
        }
    }
    foreach ($record in $records) {
        $release = $Releases | Where-Object id -EQ $record.releaseId
        if (!$release) { throw "A saved release is missing on GitHub: $($record.tag)." }
        foreach ($asset in $release.assets) {
            $saved = $record.assets | Where-Object id -EQ $asset.id
            if (!$saved -or $saved.name -cne $asset.name -or $saved.size -ne $asset.size -or $saved.digest -cne $asset.digest) {
                throw "The asset is not in the saved list: $($record.tag)/$($asset.name)."
            }
        }
        $currentIds = @($release.assets | ForEach-Object id)
        foreach ($saved in $record.assets) {
            $label = "$($record.tag)/$($saved.name)"
            if ($saved.id -notin $currentIds) {
                $deletionState = $deletionStates["$($saved.id)"]
                if ($deletionState -ceq 'requested') { throw "A saved asset is missing, but its deletion was never confirmed: $label." }
                if ($deletionState -cne 'deleted') { throw "A saved asset is missing on GitHub: $label." }
            }
            $copyPath = Join-Path $Context.PreviousDirectory $label
            if (!(Test-Path -LiteralPath $copyPath -PathType Leaf) -or (Get-FileDigest $copyPath) -cne $saved.digest) {
                throw "The saved copy does not match the saved list: $label."
            }
        }
    }
}

Export-ModuleMember -Function *
