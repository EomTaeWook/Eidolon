#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string] $Version
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
$latest = Get-PublicLatestRelease $context
Assert-ReleaseAssets $context $latest $context.PublishDirectory
Assert-ReleaseNotes $context $latest
if ((Get-PublicTagCommit $context) -cne (Get-ReleaseCommit $context)) { throw 'The public tag points to a different commit.' }

if (Test-Path -LiteralPath $context.PublicDirectory) { Remove-Item -LiteralPath $context.PublicDirectory -Recurse -Force }
[IO.Directory]::CreateDirectory($context.PublicDirectory) | Out-Null
$latest.assets | ForEach-Object -ThrottleLimit 4 -Parallel {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $address = "https://github.com/$(($using:context).Repository)/releases/download/$(($using:context).Tag)/$($_.name)"
    if ($_.browser_download_url -cne $address) { throw "Unexpected public link for $($_.name)." }
    Invoke-WebRequest -Uri $address -OutFile (Join-Path ($using:context).PublicDirectory $_.name) -TimeoutSec 360 -MaximumRetryCount 2 -RetryIntervalSec 3
}
Assert-ReleaseAssets $context $latest $context.PublicDirectory
Assert-Checksums $context $context.PublicDirectory
$latest.assets | ForEach-Object { "$($_.name) $($_.size) $($_.digest)" }
"Verified the public downloads, checksums, notes and source commit of $($context.Tag)."
