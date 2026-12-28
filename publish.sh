#!/bin/sh
# Builds the single-file Windows program into the folder given as $1.
dotnet publish -c Release --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -o "$1"
