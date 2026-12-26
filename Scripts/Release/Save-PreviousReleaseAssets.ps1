#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string] $Version
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
$previousReleases = @(Get-PublicPreviousReleases $context)
if (Test-Path -LiteralPath $context.PreviousDirectory) {
    Assert-PreviousReleases $context $previousReleases
    "Kept the saved list and copies: $($context.PreviousDirectory)"
    return
}

# The list and copies are completed in a separate directory and moved in one step,
# so an interrupted download never looks like a finished backup.
$downloadDirectory = $context.PreviousDirectory + '-download'
if (Test-Path -LiteralPath $downloadDirectory) { Remove-Item -LiteralPath $downloadDirectory -Recurse -Force }
[IO.Directory]::CreateDirectory($downloadDirectory) | Out-Null
$records = @(foreach ($release in $previousReleases) {
    $assets = @(foreach ($asset in $release.assets) {
        if (!$asset.digest) { throw "GitHub has no digest for $($release.tag_name)/$($asset.name)." }
        [pscustomobject]@{ id = $asset.id; name = $asset.name; size = $asset.size; digest = $asset.digest }
    })
    if ($assets.Count -gt 0) {
        $copyDirectory = Join-Path $downloadDirectory $release.tag_name
        [IO.Directory]::CreateDirectory($copyDirectory) | Out-Null
        Invoke-Tool 'gh' @('release', 'download', $release.tag_name, '--repo', $context.Repository, '--dir', $copyDirectory) | Out-Null
        foreach ($asset in $assets) {
            if ((Get-FileDigest (Join-Path $copyDirectory $asset.name)) -cne $asset.digest) {
                throw "The downloaded copy does not match GitHub: $($release.tag_name)/$($asset.name)."
            }
        }
    }
    [pscustomobject]@{ releaseId = $release.id; tag = $release.tag_name; assets = $assets }
})
$listPath = Join-Path $downloadDirectory (Split-Path -Leaf $context.PreviousListPath)
[IO.File]::WriteAllText($listPath, (ConvertTo-Json -InputObject $records -Depth 5))
[IO.Directory]::Move($downloadDirectory, $context.PreviousDirectory)
foreach ($record in $records) {
    foreach ($asset in $record.assets) { "Saved $($record.tag)/$($asset.name)" }
}
"previous_releases=$($records.Count)"
"previous_assets=$(@($records | ForEach-Object assets).Count)"
