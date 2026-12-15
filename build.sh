#!/bin/sh
set -e
cd "$(dirname "$0")"
API=/usr/lib/mono/4.5-api
SRC="src/AssemblyInfo.cs src/Core.cs src/Logs.Locations.cs src/Logs.Etl.cs src/Logs.EventLog.cs src/Net.Remote.cs src/Net.Update.cs src/Logs.Follow.cs src/Ui.Follow.cs src/Ui.Base.cs src/Ui.Controls.cs src/Ui.Controls2.cs src/Ui.Kit.cs src/Ui.Pages.cs src/ScrollMath.cs src/Ui.ThemedScroll.cs src/Ui.Header.cs src/Ui.Welcome.cs src/Ui.About.cs src/Ui.Menus.cs src/NarrowFit.cs src/Recent.cs src/Ui.Grid.cs src/Ui.Browse.cs src/Ui.Highlights.cs src/Ui.Settings.cs src/SettingsCatalog.cs src/Ui.ThemePicker.cs src/Feedback.cs src/MailHandler.cs src/Ui.Feedback.cs src/Ui.Update.cs src/Ui.MainForm.cs src/Ui.Lookup.cs src/Ui.Notes.cs src/Ui.Updater.cs src/Palettes.cs src/Demo.cs src/Json.cs src/Logs.Json.cs src/Session.cs src/Ticket.cs src/Ui.Ticket.cs src/Ui.Session.cs src/Ui.Shot.cs src/Ui.ShotScale.cs src/Timing.cs src/RecentCheck.cs src/Telemetry.cs src/Ui.Usage.cs src/Export.cs src/Ui.Export.cs src/Collect.cs src/Ui.Collect.cs src/Bookmarks.cs src/Timeline.cs src/Ui.Timeline.cs src/Ui.Marks.cs src/Compare.cs src/Ui.Compare.cs src/Graph.cs src/GraphAccount.cs src/GraphBrowser.cs src/IntuneNames.cs src/Ui.IntuneNames.cs src/Watch.cs src/Ui.Watch.cs src/Findings.cs src/Ui.Findings.cs src/Views.cs src/Ui.Views.cs src/Program.cs"
mcs -langversion:5 -target:winexe -platform:anycpu -optimize+ -warn:4 -warnaserror+ -noconfig -nostdlib \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Management.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll \
  -win32icon:LogVice.ico -resource:LogVice.ico,LogVice.ico -resource:CHANGELOG.md,CHANGELOG.md -out:LogVice.exe $SRC
echo EXE_OK
