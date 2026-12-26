#Requires -Version 7.0
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string] $Version
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
$latest = Get-PublicLatestRelease $context
Assert-ReleaseAssets $context $latest $context.PublishDirectory
Assert-ReleaseAssets $context $latest $context.PublicDirectory
if ((Get-PublicTagCommit $context) -cne (Get-ReleaseCommit $context)) { throw 'The public tag points to a different commit.' }

# Every check runs before the first deletion.
$previousReleases = @(Get-PublicPreviousReleases $context)
Assert-PreviousReleases $context $previousReleases
$removals = @(foreach ($release in $previousReleases) {
    foreach ($asset in $release.assets) {
        if ($release.immutable) { throw "The release is immutable: $($release.tag_name)." }
        [pscustomobject]@{ Id = $asset.id; Label = "$($release.tag_name)/$($asset.name)" }
    }
})
foreach ($removal in $removals) {
    if ($PSCmdlet.ShouldProcess($removal.Label, 'Delete GitHub release asset')) {
        # Recorded before the request so that an interrupted run can be resumed.
        [IO.File]::AppendAllText($context.DeletedListPath, "$($removal.Id)`n")
        Invoke-Tool 'gh' @('api', '--method', 'DELETE', "repos/$($context.Repository)/releases/assets/$($removal.Id)", '--silent') | Out-Null
        "Deleted $($removal.Label)"
    }
}
if ($WhatIfPreference) { return }

for ($attempt = 0; $attempt -lt 10; $attempt++) {
    $remainingReleases = @(Get-PublicPreviousReleases $context)
    $remainingAssets = @($remainingReleases | ForEach-Object assets)
    if ($remainingAssets.Count -eq 0) { break }
    Start-Sleep -Seconds 3
}
if ($remainingAssets.Count -ne 0 -or $remainingReleases.Count -ne $previousReleases.Count) { throw 'The previous release cleanup is incomplete.' }
Assert-ReleaseAssets $context (Get-PublicLatestRelease $context) $context.PublishDirectory
"deleted_assets=$($removals.Count)"
"kept_previous_releases=$($remainingReleases.Count)"
