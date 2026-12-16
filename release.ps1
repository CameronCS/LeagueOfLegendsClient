<#
.SYNOPSIS
  Builds, packages and (optionally) uploads a Velopack release of Lol Better Client to GitHub Releases.

.EXAMPLE
  .\release.ps1 -Version 1.0.1            # publish + pack into artifacts\releases
  .\release.ps1 -Version 1.0.1 -Upload    # ...and upload to GitHub (needs a token: -Token or $env:GITHUB_TOKEN)
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [switch]$Upload,
    [string]$Token = $env:GITHUB_TOKEN,
    [string]$Repo = 'https://github.com/CameronCS/LeagueOfLegendsClient',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\LeagueCompanion.App\LeagueCompanion.App.csproj'
$publish = Join-Path $root 'artifacts\publish\velopack'
$releases = Join-Path $root 'artifacts\releases'

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host 'Installing the Velopack packager (vpk)...'
    dotnet tool install -g vpk
    if ($LASTEXITCODE -ne 0) { throw 'Could not install vpk.' }
}

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

Write-Host "Publishing $Version..."
dotnet publish $project -c Release -r $Runtime --self-contained -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# Download the previous releases first so Velopack can build small delta packages.
if ($Upload) {
    vpk download github --repoUrl $Repo --token $Token
}

Write-Host 'Packing...'
vpk pack --packId LolBetterClient --packTitle 'Lol Better Client' --packVersion $Version `
    --packDir $publish --mainExe LeagueCompanion.App.exe --runtime $Runtime --icon (Join-Path $root 'src\LeagueCompanion.App\Assets\app.ico') `
    --outputDir $releases
if ($LASTEXITCODE -ne 0) { throw 'vpk pack failed.' }

if ($Upload) {
    if (-not $Token) { throw 'Uploading needs a GitHub token: pass -Token or set $env:GITHUB_TOKEN.' }
    vpk upload github --repoUrl $Repo --token $Token --publish --releaseName "v$Version" --tag "v$Version" --outputDir $releases
    if ($LASTEXITCODE -ne 0) { throw 'vpk upload failed.' }
    Write-Host "Released v$Version."
} else {
    Write-Host "Packed to $releases. Re-run with -Upload to publish it."
}
