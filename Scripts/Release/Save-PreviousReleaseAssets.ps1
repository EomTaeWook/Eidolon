#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string] $Version
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
[IO.Directory]::CreateDirectory($context.ReleaseDirectory) | Out-Null

$records = @(foreach ($release in @(Get-PublicPreviousReleases $context)) {
    $assets = @(foreach ($asset in $release.assets) {
        if (!$asset.digest) { throw "GitHub has no digest for $($release.tag_name)/$($asset.name)." }
        [pscustomobject]@{ id = $asset.id; name = $asset.name; size = $asset.size; digest = $asset.digest }
    })
    if ($assets.Count -gt 0) {
        $backupDirectory = Join-Path $context.PreviousDirectory $release.tag_name
        [IO.Directory]::CreateDirectory($backupDirectory) | Out-Null
        Invoke-Tool 'gh' @('release', 'download', $release.tag_name, '--repo', $context.Repository, '--dir', $backupDirectory, '--clobber') | Out-Null
        foreach ($asset in $assets) {
            if ((Get-FileDigest (Join-Path $backupDirectory $asset.name)) -cne $asset.digest) {
                throw "The saved copy does not match GitHub: $($release.tag_name)/$($asset.name)."
            }
            Write-Host "Saved $($release.tag_name)/$($asset.name)"
        }
    }
    [pscustomobject]@{ releaseId = $release.id; tag = $release.tag_name; assets = $assets }
})
[IO.File]::WriteAllText($context.PreviousListPath, (ConvertTo-Json -InputObject $records -Depth 5))
"previous_releases=$($records.Count)"
"previous_assets=$(@($records | ForEach-Object assets).Count)"
