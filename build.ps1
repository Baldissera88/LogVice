<#
.SYNOPSIS
    Builds LogVice on Windows: LogVice.exe and, with -Msi, LogVice.msi.

.DESCRIPTION
    Uses the C# compiler that ships with .NET Framework 4.x, so no SDK or Visual Studio is needed.
    The MSI needs WiX Toolset 3 (candle.exe and light.exe) on the PATH or in the default install folder.

.PARAMETER Msi
    Also build LogVice.msi with WiX Toolset 3.

.EXAMPLE
    .\build.ps1

.EXAMPLE
    .\build.ps1 -Msi
#>
[CmdletBinding()]
param(
    [switch]$Msi
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

$sources = @(
    'src\AssemblyInfo.cs',
    'src\Core.cs',
    'src\Logs.Locations.cs',
    'src\Logs.Etl.cs',
    'src\Logs.EventLog.cs',
    'src\Net.Remote.cs',
    'src\Net.Update.cs',
    'src\Net.UpdateReasons.cs',
    'src\VersionCard.cs',
    'src\Ui.VersionCard.cs',
    'src\VersionHost.cs',
    'src\Ui.VersionHost.cs',
    'src\Logs.Follow.cs',
    'src\Ui.Follow.cs',
    'src\Ui.Base.cs',
    'src\Ui.Controls.cs',
    'src\Ui.Controls2.cs',
    'src\Ui.Kit.cs',
    'src\Ui.Pages.cs',
    'src\Ui.Welcome.cs',
    'src\Ui.About.cs',
    'src\Ui.Menus.cs',
    'src\NarrowFit.cs',
    'src\Recent.cs',
    'src\Ui.Grid.cs',
    'src\Ui.Browse.cs',
    'src\Ui.Highlights.cs',
    'src\Ui.Settings.cs',
    'src\SettingsCatalog.cs',
    'src\Ui.ThemePicker.cs',
    'src\Feedback.cs',
    'src\MailHandler.cs',
    'src\Ui.Feedback.cs',
    'src\Ui.Update.cs',
    'src\Ui.MainForm.cs',
    'src\Ui.Lookup.cs',
    'src\Ui.Notes.cs',
    'src\Ui.Updater.cs',
    'src\Palettes.cs',
    'src\Demo.cs',
    'src\Json.cs',
    'src\Logs.Json.cs',
    'src\Session.cs',
    'src\Ticket.cs',
    'src\Ui.Ticket.cs',
    'src\Ui.Session.cs',
    'src\Ui.Shot.cs',
    'src\Ui.ShotScale.cs',
    'src\Timing.cs',
    'src\RecentCheck.cs',
    'src\Telemetry.cs',
    'src\Ui.Usage.cs',
    'src\Export.cs',
    'src\Ui.Export.cs',
    'src\Collect.cs',
    'src\Ui.Collect.cs',
    'src\Bookmarks.cs',
    'src\Timeline.cs',
    'src\Ui.Timeline.cs',
    'src\Ui.Marks.cs',
    'src\Compare.cs',
    'src\Ui.Compare.cs',
    'src\Graph.cs',
    'src\GraphAccount.cs',
    'src\GraphBrowser.cs',
    'src\IntuneNames.cs',
    'src\Ui.IntuneNames.cs',
    'src\Watch.cs',
    'src\Ui.Watch.cs',
    'src\Program.cs',
    'src\Findings.cs',
    'src\Story.cs',
    'src\StoryEngine.cs',
    'src\Problem.cs',
    'src\Explain.cs',
    'src\Ui.Findings.cs',
    'src\Ui.Seams.cs',
    'src\Views.cs',
    'src\Ui.Views.cs',
    'src\ScrollMath.cs',
    'src\Ui.ThemedScroll.cs',
    'src\CommandSearch.cs',
    'src\Detection.cs',
    'src\Causes.cs',
    'src\MsiLog.cs',
    'src\RelatedLogs.cs',
    'src\StoryEngine.Problems.cs',
    'src\Ui.Diagnosis.cs',
    'src\LayoutModel.cs',
    'src\FilterState.cs',
    'src\Ui.Accessible.cs',
    'src\Ui.TopBar.cs',
    'src\Ui.ProblemList.cs',
    'src\Ui.DiagnosisCard.cs',
    'src\Ui.LinesPane.cs',
    'src\Ui.LineDetail.cs',
    'src\Ui.Commands.cs',
    'src\SearchModel.cs',
    'src\Ui.Search.cs',
    'src\Ui.Start.cs'
)

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -Path $csc)) {
    throw 'csc.exe from .NET Framework 4.x was not found.'
}

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/langversion:5',
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Management.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:Accessibility.dll', '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
    '/win32icon:LogVice.ico', '/resource:LogVice.ico,LogVice.ico', '/resource:CHANGELOG.md,CHANGELOG.md', '/out:LogVice.exe'
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE."
}
Write-Output 'Built LogVice.exe'

if ($Msi) {
    $wixBin = $null
    $candle = Get-Command -Name candle.exe -ErrorAction SilentlyContinue
    if ($candle) {
        $wixBin = Split-Path -Path $candle.Source
    }
    else {
        $found = Get-ChildItem -Path "${env:ProgramFiles(x86)}\WiX Toolset v3*\bin\candle.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) {
            $wixBin = $found.DirectoryName
        }
    }
    if (-not $wixBin) {
        throw 'WiX Toolset 3 was not found. Install it, or build without -Msi.'
    }
    & (Join-Path $wixBin 'candle.exe') -nologo -arch x64 -out LogVice.wixobj LogVice.wxs
    if ($LASTEXITCODE -ne 0) {
        throw "candle.exe failed with exit code $LASTEXITCODE."
    }
    & (Join-Path $wixBin 'light.exe') -nologo -out LogVice.msi LogVice.wixobj
    if ($LASTEXITCODE -ne 0) {
        throw "light.exe failed with exit code $LASTEXITCODE."
    }
    Remove-Item -Path LogVice.wixobj, LogVice.wixpdb -ErrorAction SilentlyContinue
    Write-Output 'Built LogVice.msi'
}
