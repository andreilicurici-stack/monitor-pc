#!/bin/sh
# Builds the Linux and macOS downloads. Usage: publish.sh FULL_OUTPUT_FOLDER
# The macOS apps get an ad-hoc signature from rcodesign (https://github.com/indygreg/apple-platform-rs), which Apple Silicon requires.
set -e
out=$1
cd "$(dirname "$0")"
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' MonitorPC.csproj)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$out"

build() { # runtime, more options
  runtime=$1; shift
  dotnet publish MonitorPC.csproj -c Release -r "$runtime" --self-contained -o "$work/$runtime" \
    -p:PublishSingleFile=true -p:DebugType=none -p:EnableCompressionInSingleFile=true "$@"
}

build linux-x64 -p:IncludeNativeLibrariesForSelfExtract=true
mkdir "$work/monitor-pc"
cp "$work/linux-x64/monitor-pc" Assets/icon.png Assets/instaleaza.sh "$work/monitor-pc/"
chmod 755 "$work/monitor-pc/monitor-pc" "$work/monitor-pc/instaleaza.sh"
tar -C "$work" --owner=0 --group=0 -czf "$out/MonitorPC-linux-x64.tar.gz" monitor-pc

for arch in arm64 x64; do
  build "osx-$arch"
  app="$work/$arch/Monitor PC.app"
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  cp "$work/osx-$arch"/* "$app/Contents/MacOS/"
  cp Assets/icon.icns "$app/Contents/Resources/"
  sed "s/@VERSION@/$version/" Assets/Info.plist > "$app/Contents/Info.plist"
  chmod 755 "$app/Contents/MacOS/monitor-pc"
  rcodesign sign --entitlements-xml-path Assets/entitlements.plist "$app"
  rm -f "$out/MonitorPC-macos-$arch.zip"
  (cd "$work/$arch" && zip -qry "$out/MonitorPC-macos-$arch.zip" "Monitor PC.app")
done
