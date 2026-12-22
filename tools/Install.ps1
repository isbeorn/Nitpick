<#
.SYNOPSIS
Builds Nitpick and installs it into a folder, or updates it there. Settings are kept.

.DESCRIPTION
A running Nitpick is closed and started again. It finishes a recording first and asks about unsaved work.

.EXAMPLE
.\tools\Install.ps1 C:\Tools\Nitpick
#>
param([Parameter(Mandatory)] [string] $Folder)

$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) 'src'
$Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
$executable = Join-Path $Folder 'Nitpick.exe'

# A build folder of its own works even while a development build is running.
$build = Join-Path ([IO.Path]::GetTempPath()) 'nitpick-install'
dotnet publish "$source\Nitpick.App" -c Release --artifacts-path $build -o "$build\app"
if ($LASTEXITCODE) { throw 'Building Nitpick failed.' }
dotnet publish "$source\Nitpick.Helper" -c Release -r win-x64 --artifacts-path $build -o "$build\helper"
if ($LASTEXITCODE) { throw 'Building the helper failed.' }

$running = Get-Process Nitpick -ErrorAction Ignore
if ($running) {
    Write-Host 'Closing Nitpick. It may ask about unsaved work.'
    Start-Process "$build\app\Nitpick.exe" --exit -Wait
    $running | Wait-Process -Timeout 120 -ErrorAction Ignore
    if (Get-Process Nitpick -ErrorAction Ignore) { throw 'Nitpick is still open, so nothing was installed.' }
}

New-Item $Folder -ItemType Directory -Force | Out-Null
Copy-Item "$build\app\*", "$build\helper\Nitpick.Helper.exe" $Folder -Recurse -Force
Write-Host "Installed $executable"
if ($running) { Start-Process $executable }
