#!/bin/sh
cd "$(dirname "$0")" || exit 1
# Builds the single-file Windows program into the folder given as $1 (a full path).
dotnet publish -c Release --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -o "$1"
