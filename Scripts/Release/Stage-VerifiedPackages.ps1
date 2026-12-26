#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string] $Version,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string] $SourceCommit,
    [Parameter(Mandatory)][ValidatePattern('^\d+$')][string] $RunId
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Checking the version embedded in the Windows executable requires Windows.' }
Import-Module (Join-Path $PSScriptRoot 'ReleaseTools.psm1') -Force
$context = Get-ReleaseContext $Version
$run = Invoke-Tool 'gh' @('run', 'view', $RunId, '--repo', $context.Repository, '--json', 'headSha,status,conclusion') | ConvertFrom-Json
if ($run.headSha -cne $SourceCommit -or $run.status -ne 'completed' -or $run.conclusion -ne 'success') {
    throw 'The source commit has no completed successful packaging run with this ID.'
}

$workflowDirectory = Join-Path $context.ReleaseDirectory ('workflow-' + $RunId)
$artifactNames = @(foreach ($runtime in $context.PackageNames.Keys) {
    $artifactName = "Eidolon-$($context.Tag)-$runtime"
    $requiredNames = @($context.PackageNames[$runtime], $context.ChecksumName, 'source-commit.txt')
    $missingNames = @($requiredNames | Where-Object { !(Test-Path -LiteralPath (Join-Path $workflowDirectory "$artifactName/$_") -PathType Leaf) })
    if ($missingNames.Count -gt 0) { $artifactName }
})
$artifactNames | ForEach-Object -ThrottleLimit 3 -Parallel {
    gh run download $using:RunId --repo $using:context.Repository --name $_ --dir (Join-Path $using:workflowDirectory $_)
    if ($LASTEXITCODE -ne 0) { throw "Downloading $_ failed." }
}

if (Test-Path -LiteralPath $context.PublishDirectory) { Remove-Item -LiteralPath $context.PublishDirectory -Recurse -Force }
[IO.Directory]::CreateDirectory($context.PublishDirectory) | Out-Null
$checksums = foreach ($runtime in $context.PackageNames.Keys) {
    $artifactDirectory = Join-Path $workflowDirectory "Eidolon-$($context.Tag)-$runtime"
    $name = $context.PackageNames[$runtime]
    $package = Join-Path $artifactDirectory $name
    if ((Get-Content -LiteralPath (Join-Path $artifactDirectory 'source-commit.txt') -Raw).Trim() -cne $SourceCommit) {
        throw "Unexpected source commit for $name."
    }
    $checksum = (Get-FileDigest $package).Substring('sha256:'.Length) + '  ' + $name
    if ((Get-Content -LiteralPath (Join-Path $artifactDirectory $context.ChecksumName) -Raw).Trim() -cne $checksum) {
        throw "The workflow checksum does not match $name."
    }
    if ($runtime -eq 'win-x64') {
        if ([Diagnostics.FileVersionInfo]::GetVersionInfo($package).ProductVersion -cne "$Version+$SourceCommit") {
            throw "Incorrect embedded version in $name."
        }
    } else {
        $archive = [IO.Compression.ZipFile]::OpenRead($package)
        try {
            $executable = $archive.GetEntry('Eidolon.app/Contents/MacOS/Eidolon')
            if (!$executable -or $executable.Length -le 0) { throw "The application executable is missing in $name." }
            $propertyList = $archive.GetEntry('Eidolon.app/Contents/Info.plist')
            if (!$propertyList) { throw "Info.plist is missing in $name." }
            $reader = [IO.StreamReader]::new($propertyList.Open())
            try { $document = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
            $versionKey = $document.SelectSingleNode("/plist/dict/key[text()='CFBundleShortVersionString']")
            if (!$versionKey -or $versionKey.NextSibling.InnerText -cne $Version) { throw "Incorrect bundle version in $name." }
        } finally {
            $archive.Dispose()
        }
    }
    Copy-Item -LiteralPath $package -Destination $context.PublishDirectory
    $checksum
}
[IO.File]::WriteAllText((Join-Path $context.PublishDirectory $context.ChecksumName), ($checksums -join "`n") + "`n")
Assert-Checksums $context $context.PublishDirectory
# The source commit stays outside the publish directory because it is not a release asset.
[IO.File]::WriteAllText($context.SourceCommitPath, $SourceCommit + "`n")
$checksums
"publish_directory=$($context.PublishDirectory)"
