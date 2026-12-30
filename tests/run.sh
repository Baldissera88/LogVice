#!/bin/sh
set -e
cd "$(dirname "$0")/.."
API=/usr/lib/mono/4.5-api
[ -f LogVice.exe ] || ./build.sh
mcs -langversion:5 -nostdlib -noconfig -warnaserror+ \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/Accessibility.dll -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll -r:LogVice.exe \
  -out:tests/LogViceTests.exe tests/LogViceTests.cs tests/SettingsTests.cs tests/ExtrasTests.cs tests/UsageTests.cs tests/MarksTests.cs tests/CompareTests.cs tests/FindingsTests.cs tests/StoryTests.cs tests/StoryFormatTests.cs tests/Story350Tests.cs tests/ProblemTests.cs tests/DiagnosisTests.cs tests/RelatedLogsTests.cs tests/ReviewDiagTests.cs tests/EventTests.cs tests/ViewsTests.cs tests/NamesTests.cs tests/WatchTests.cs tests/ReviewTests.cs tests/ShellTests.cs tests/UpdateTests.cs tests/UpdateErrorTests.cs tests/UpdateWaitTests.cs tests/Review30Tests.cs tests/FollowOfficeTests.cs tests/VersionCardTests.cs tests/VersionHostTests.cs tests/Start36Tests.cs tests/Diagnosis36Tests.cs tests/Robust36Tests.cs
cp LogVice.exe tests/
mono tests/LogViceTests.exe tests/data "$@"
