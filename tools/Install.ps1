<#
.SYNOPSIS
Builds Nitpick and installs it into a folder, or updates it there. Settings are kept.

.EXAMPLE
.\tools\Install.ps1 C:\Tools\Nitpick
#>
param([Parameter(Mandatory)] [string] $Folder)

$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) 'src'
$Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
$executable = Join-Path $Folder 'Nitpick.exe'
if (Get-Process Nitpick -ErrorAction Ignore | Where-Object Path -EQ $executable) {
    throw 'Nitpick is running from that folder. Exit it first.'
}

# A build folder of its own works even while a development build is running.
$build = Join-Path ([IO.Path]::GetTempPath()) 'nitpick-install'
dotnet publish "$source\Nitpick.App" -c Release --artifacts-path $build -o $Folder
if ($LASTEXITCODE) { throw 'Building Nitpick failed.' }
dotnet publish "$source\Nitpick.Helper" -c Release -r win-x64 --artifacts-path $build -o "$build\helper"
if ($LASTEXITCODE) { throw 'Building the helper failed.' }
Copy-Item "$build\helper\Nitpick.Helper.exe" $Folder

Write-Host "Installed $executable"
