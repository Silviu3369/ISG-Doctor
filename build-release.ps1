[CmdletBinding()]
param(
    [string] $Version = "1.0.3",
    [switch] $Portable
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSCommandPath
Set-Location $root

$flavour = if ($Portable) { "portable" } else { "selfcontained" }
$publishRoot = Join-Path $root "publish"
$packageDirectory = Join-Path $publishRoot "ISG-Doctor-$Version-$flavour"
$archivePath = Join-Path $publishRoot "ISG-Doctor-$Version-$flavour.zip"

if (Test-Path -LiteralPath $packageDirectory) {
    Remove-Item -LiteralPath $packageDirectory -Recurse -Force
}

if (Test-Path -LiteralPath $archivePath) {
    Remove-Item -LiteralPath $archivePath -Force
}

$publishArguments = @(
    "publish",
    ".\src\ISGDoctor.App\ISGDoctor.App.csproj",
    "-c", "Release",
    "-r", "win-x64",
    "-o", $packageDirectory,
    "/p:PublishSingleFile=true",
    "/p:IncludeNativeLibrariesForSelfExtract=true",
    "/p:DebugType=None",
    "/p:DebugSymbols=false"
)

if ($Portable) {
    $publishArguments += "/p:SelfContained=false"
}
else {
    $publishArguments += "/p:SelfContained=true"
}

& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath (Join-Path $root "QUICKSTART.md") -Destination $packageDirectory
Copy-Item -LiteralPath (Join-Path $root "USER_GUIDE.md") -Destination $packageDirectory
Copy-Item -LiteralPath (Join-Path $root "LICENSE") -Destination $packageDirectory

Compress-Archive -Path (Join-Path $packageDirectory "*") -DestinationPath $archivePath -CompressionLevel Optimal

Write-Host "Created $archivePath"
