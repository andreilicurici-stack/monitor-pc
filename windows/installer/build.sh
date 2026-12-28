#!/bin/sh
# Builds the Windows installer with NSIS. Usage: build.sh PcMonitor.exe PawnIO_setup.exe PawnIO-COPYING OUTPUT.exe [TEST]
# Give full paths. PawnIO_setup.exe is the official file from https://github.com/namazso/PawnIO.Setup/releases (2.2.0).
set -e
cd "$(dirname "$0")"
echo "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032  $2" | sha256sum -c -
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' ../PcMonitor.csproj)
makensis -V2 -INPUTCHARSET UTF8 -DVERSION="$version" -DAPP="$1" -DDRIVER="$2" -DLICENSE_FILE="$3" -DOUT="$4" ${5:+-D$5} MonitorPC.nsi
