<#
.SYNOPSIS
Builds Nitpick from source and installs it, or updates it. Settings are kept.

.DESCRIPTION
A running Nitpick is closed first. It finishes a recording and asks about unsaved work.

.PARAMETER Folder
The program folder. Everything in it is replaced. The default is %LOCALAPPDATA%\Nitpick.App.
#>
param([string] $Folder)

$ErrorActionPreference = 'Stop'
if ($Folder) {
    $Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
    $isOurs = (Test-Path "$Folder\Nitpick.exe") -or (Test-Path "$Folder\Update.exe")
    if ((Test-Path "$Folder\*") -and !$isOurs) { throw "$Folder contains other files, which installing would delete." }
}

& "$PSScriptRoot\Pack.ps1"
$artifacts = Join-Path (Split-Path $PSScriptRoot) 'artifacts'

$running = Get-Process Nitpick -ErrorAction Ignore
if ($running) {
    Write-Host 'Closing Nitpick. It may ask about unsaved work.'
    Start-Process "$artifacts\app\Nitpick.exe" --exit -Wait
    $running | Wait-Process -Timeout 120 -ErrorAction Ignore
    if (Get-Process Nitpick -ErrorAction Ignore) { throw 'Nitpick is still open, so nothing was installed.' }
}

$arguments = @('--silent')
if ($Folder) { $arguments += "--installto `"$Folder`"" }
$setup = Start-Process "$artifacts\release\Nitpick-Setup.exe" $arguments -Wait -PassThru
if ($setup.ExitCode) { throw "The installer failed with $($setup.ExitCode)." }

if (!$Folder) { $Folder = "$env:LOCALAPPDATA\Nitpick.App" }
Start-Process "$Folder\Nitpick.exe"
Write-Host "Installed Nitpick in $Folder"
