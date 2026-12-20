#!/bin/sh
set -e
cd "$(dirname "$0")/.."
API=/usr/lib/mono/4.5-api
[ -f LogVice.exe ] || ./build.sh
TESTS="tests/LogViceTests.cs"
TESTS="$TESTS tests/SettingsTests.cs"
TESTS="$TESTS tests/ExtrasTests.cs"
TESTS="$TESTS tests/UsageTests.cs"
TESTS="$TESTS tests/MarksTests.cs"
TESTS="$TESTS tests/CompareTests.cs"
TESTS="$TESTS tests/FindingsTests.cs"
TESTS="$TESTS tests/StoryTests.cs"
TESTS="$TESTS tests/ProblemTests.cs"
TESTS="$TESTS tests/ViewsTests.cs"
TESTS="$TESTS tests/NamesTests.cs"
TESTS="$TESTS tests/WatchTests.cs"
TESTS="$TESTS tests/ReviewTests.cs"
TESTS="$TESTS tests/UpdateTests.cs"
TESTS="$TESTS tests/UpdateErrorTests.cs"
TESTS="$TESTS tests/UpdateWaitTests.cs"
TESTS="$TESTS tests/Review30Tests.cs"
TESTS="$TESTS tests/FollowOfficeTests.cs"
TESTS="$TESTS tests/VersionCardTests.cs"
TESTS="$TESTS tests/VersionHostTests.cs"
TESTS="$TESTS tests/DiagnosisTests.cs"
TESTS="$TESTS tests/RelatedLogsTests.cs"
TESTS="$TESTS tests/Review40Tests.cs"
TESTS="$TESTS tests/LayoutTests.cs"
TESTS="$TESTS tests/ShellTests.cs"
TESTS="$TESTS tests/SearchTests.cs"
mcs -langversion:5 -nostdlib -noconfig -warnaserror+ \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/Accessibility.dll -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll -r:LogVice.exe \
  -out:tests/LogViceTests.exe $TESTS
cp LogVice.exe tests/
mono tests/LogViceTests.exe tests/data "$@"
