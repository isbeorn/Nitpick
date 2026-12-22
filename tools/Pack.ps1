<#
.SYNOPSIS
Builds Nitpick's installer, portable version, and update package into the folder artifacts\release.

.DESCRIPTION
The version comes from the git tag of the current commit, such as v1.2.3. Without a tag, it is a development version of
the next release. Release notes come from CHANGELOG.md.
#>
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

function Invoke-Tool([string] $Name) {
    & $Name @args | Out-Host
    if ($LASTEXITCODE) { throw "$Name $args failed." }
}

# For example v1.2.3-4-g0a1b2c3: four commits after v1.2.3. Without any tag, git fails and Windows PowerShell would stop
# at its message.
$description = cmd /c 'git describe --tags --long --match v* 2>nul'
if ($description -match '^v(\d+)\.(\d+)\.(\d+)-(\d+)-g') {
    $isRelease = $Matches[4] -eq '0'
    $version = if ($isRelease) { "$($Matches[1]).$($Matches[2]).$($Matches[3])" }
        else { "$($Matches[1]).$($Matches[2]).$([int]$Matches[3] + 1)-dev.$($Matches[4])" }
}
elseif ($description) { throw "The tag in $description is not a version like v1.2.3." }
else {
    $isRelease = $false
    $version = "0.0.1-dev.$(git rev-list --count HEAD)"
}

$changes = Get-Content CHANGELOG.md -Raw -Encoding UTF8
$notes = [regex]::Match($changes, "(?ms)^## $([regex]::Escape($version))\b[^\n]*\n(.*?)(?=^## |\z)").Groups[1].Value.Trim()
if ($isRelease -and !$notes) { throw "CHANGELOG.md has no section for $version." }

$app = 'artifacts\app'
$release = 'artifacts\release'
Remove-Item $app, $release -Recurse -Force -ErrorAction Ignore
New-Item $release -ItemType Directory | Out-Null
[IO.File]::WriteAllText("$PWD\artifacts\notes.md", $notes)

# A build folder of its own works even while a development build is running.
Invoke-Tool dotnet publish src\Nitpick.App -c Release "-p:Version=$version" --artifacts-path artifacts\build -o $app
Invoke-Tool dotnet publish src\Nitpick.Helper -c Release -r win-x64 "-p:Version=$version" --artifacts-path artifacts\build -o artifacts\helper
Copy-Item artifacts\helper\Nitpick.Helper.exe $app

# The id is also the name of the folder in %LOCALAPPDATA%, which updates and the uninstaller own. "Nitpick" has the settings.
Invoke-Tool dotnet tool restore
Invoke-Tool dotnet vpk pack --packId Nitpick.App --packVersion $version --packDir $app --mainExe Nitpick.exe `
    --packTitle Nitpick --packAuthors rootdarkarchon --icon src\Nitpick.App\Assets\nitpick.ico --aumid Nitpick `
    --runtime win10.0.22621-x64 --framework net11.0-x64-desktop --shortcuts StartMenuRoot --delta None --releaseNotes artifacts\notes.md --outputDir $release

# Only needed by other upload tools and by very old versions of the updater.
Remove-Item "$release\assets.win.json", "$release\RELEASES"

# Names without the id, so links to the latest release stay short.
Move-Item "$release\Nitpick.App-win-Setup.exe" "$release\Nitpick-Setup.exe"
Move-Item "$release\Nitpick.App-win-Portable.zip" "$release\Nitpick-Portable.zip"
Write-Host "Packed Nitpick $version into $release"
