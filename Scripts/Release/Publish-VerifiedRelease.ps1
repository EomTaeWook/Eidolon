#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string] $Version
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
$commit = Get-ReleaseCommit $context
$remoteCommit = Invoke-Tool 'gh' @('api', "repos/$($context.Repository)/git/ref/tags/$($context.Tag)", '--jq', '.object.sha')
if ($remoteCommit -cne $commit) { throw 'The remote release tag does not match the staged source commit.' }

$stagedNames = @(Get-ChildItem -LiteralPath $context.PublishDirectory -Force | ForEach-Object Name)
if (Compare-Object $stagedNames $context.AssetNames -CaseSensitive) { throw 'The publish directory must contain only the release assets.' }
Assert-Checksums $context $context.PublishDirectory
$notesPath = Join-Path $context.ReleaseDirectory 'release-notes.md'
[IO.File]::WriteAllText($notesPath, (Get-ReleaseNotes $context) + "`n")

function Get-Release {
    $filter = '.[] | select(.tag_name == "' + $context.Tag + '")'
    $result = Invoke-Tool 'gh' @('api', "repos/$($context.Repository)/releases?per_page=100", '--paginate', '--jq', $filter)
    if ($result) { return $result | ConvertFrom-Json }
}

$release = Get-Release
if (!$release) {
    $assetPaths = @($context.AssetNames | ForEach-Object { Join-Path $context.PublishDirectory $_ })
    $arguments = @('release', 'create', $context.Tag) + $assetPaths + @('--repo', $context.Repository, '--verify-tag', '--draft', '--title', "Eidolon $Version", '--notes-file', $notesPath)
    Invoke-Tool 'gh' $arguments | Out-Null
    for ($attempt = 0; $attempt -lt 6; $attempt++) {
        $release = Get-Release
        if ($release) { break }
        Start-Sleep -Seconds 2
    }
    if (!$release) { throw 'The draft release could not be read.' }
}
Assert-ReleaseNotes $context $release
if ($release.draft) {
    foreach ($asset in $release.assets) { Assert-ReleaseAsset $context $asset $context.PublishDirectory }
    $uploadedNames = @($release.assets | ForEach-Object name)
    $missingPaths = @($context.AssetNames | Where-Object { $_ -cnotin $uploadedNames } | ForEach-Object { Join-Path $context.PublishDirectory $_ })
    if ($missingPaths.Count -gt 0) {
        Invoke-Tool 'gh' (@('release', 'upload', $context.Tag) + $missingPaths + @('--repo', $context.Repository)) | Out-Null
        $release = Get-Release
    }
    Assert-ReleaseAssets $context $release $context.PublishDirectory
    Invoke-Tool 'gh' @('release', 'edit', $context.Tag, '--repo', $context.Repository, '--draft=false', '--latest') | Out-Null
}

$published = Invoke-Tool 'gh' @('api', "repos/$($context.Repository)/releases/latest") | ConvertFrom-Json
if ($published.tag_name -cne $context.Tag -or $published.draft -or $published.prerelease) {
    throw "$($context.Tag) is not the latest stable release."
}
Assert-ReleaseAssets $context $published $context.PublishDirectory
$published.assets | ForEach-Object { "$($_.name) $($_.size) $($_.digest)" }
"published=$($published.html_url)"
