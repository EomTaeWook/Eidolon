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

# Every check runs before the first deletion. Only assets that are in the saved list
# and still match both GitHub and the saved copy are removed.
$records = @(Get-Content -LiteralPath $context.PreviousListPath -Raw | ConvertFrom-Json)
$previousReleases = @(Get-PublicPreviousReleases $context)
if ($context.Tag -cin $records.tag -or $records.Count -ne $previousReleases.Count) {
    throw 'The previous releases changed after the list was saved. Review them and save the list again.'
}
$removals = @(foreach ($release in $previousReleases) {
    $record = $records | Where-Object { $_.releaseId -eq $release.id -and $_.tag -ceq $release.tag_name }
    if (!$record) { throw "The release is not in the saved list: $($release.tag_name)." }
    foreach ($asset in $release.assets) {
        $label = "$($release.tag_name)/$($asset.name)"
        $saved = $record.assets | Where-Object id -EQ $asset.id
        if (!$saved -or $saved.name -cne $asset.name -or $saved.size -ne $asset.size -or $saved.digest -cne $asset.digest) {
            throw "The asset is not in the saved list: $label."
        }
        if ($release.immutable) { throw "The release is immutable: $($release.tag_name)." }
        if ((Get-FileDigest (Join-Path $context.PreviousDirectory $label)) -cne $asset.digest) {
            throw "The saved copy does not match GitHub: $label."
        }
        [pscustomobject]@{ Id = $asset.id; Label = $label }
    }
})
foreach ($removal in $removals) {
    if ($PSCmdlet.ShouldProcess($removal.Label, 'Delete GitHub release asset')) {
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
if ($remainingAssets.Count -ne 0 -or $remainingReleases.Count -ne $records.Count) { throw 'The previous release cleanup is incomplete.' }
Assert-ReleaseAssets $context (Get-PublicLatestRelease $context) $context.PublishDirectory
"deleted_assets=$($removals.Count)"
"kept_previous_releases=$($remainingReleases.Count)"
