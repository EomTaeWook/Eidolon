param(
    [Parameter(Mandatory)][string] $Baseline,
    [Parameter(Mandatory)][string] $Candidate,
    [string] $References,
    [Parameter(Mandatory)][string] $Output,
    [ValidateSet('front', 'left', 'right', 'back', '3-4', 'top')]
    [string[]] $Views = @('front', 'left', 'right', 'back')
)

$ErrorActionPreference = 'Stop'
$baselineDirectory = (Resolve-Path -LiteralPath $Baseline).ProviderPath
$candidateDirectory = (Resolve-Path -LiteralPath $Candidate).ProviderPath
$referenceDirectory = ''
if ($References) {
    $referenceDirectory = (Resolve-Path -LiteralPath $References).ProviderPath
}

function Get-ImageElement([string] $ImagePath, [string] $Label) {
    $imageUri = [uri]::new([IO.Path]::GetFullPath($ImagePath))
    $source = [Net.WebUtility]::HtmlEncode($imageUri.AbsoluteUri)
    return '<figure><img src="' + $source + '" alt="' + $Label + '"><figcaption>' + $Label + '</figcaption></figure>'
}

$sections = foreach ($view in $Views) {
    $fileName = $view + '.png'
    $baselineImage = Join-Path $baselineDirectory $fileName
    $candidateImage = Join-Path $candidateDirectory $fileName
    foreach ($imagePath in @($baselineImage, $candidateImage)) {
        if (!(Test-Path -LiteralPath $imagePath -PathType Leaf)) {
            throw "Missing modeling preview: $imagePath"
        }
    }
    '<section><h2>' + $view + '</h2><div class="row">'
    if ($referenceDirectory) {
        foreach ($extension in @('.png', '.jpg', '.jpeg', '.webp')) {
            $referenceImage = Join-Path $referenceDirectory ($view + $extension)
            if (Test-Path -LiteralPath $referenceImage -PathType Leaf) {
                Get-ImageElement $referenceImage 'Reference'
                break
            }
        }
    }
    Get-ImageElement $baselineImage 'Baseline'
    Get-ImageElement $candidateImage 'Candidate'
    '</div></section>'
}

$page = @'
<!doctype html>
<html lang="en">
<meta charset="utf-8">
<title>Model comparison</title>
<style>
  body { background: #262626; color: #f6f6f6; font: 16px system-ui; margin: 24px; }
  .row { display: flex; max-width: 1000px; gap: 12px; }
  figure { flex: 1; min-width: 0; margin: 0; text-align: center; }
  img { width: 100%; aspect-ratio: 1; object-fit: contain; background: #383838; }
</style>
<h1>Model comparison</h1>
'@
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outputPath))
[IO.File]::WriteAllText($outputPath, $page + [Environment]::NewLine + ($sections -join [Environment]::NewLine) + '</html>')
Write-Output $outputPath
