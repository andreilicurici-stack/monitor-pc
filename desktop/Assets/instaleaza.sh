#!/bin/sh
# Adds Monitor PC to the applications menu of the current user. No administrator rights needed.
set -e
cd "$(dirname "$0")"
folder="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$folder/monitor-pc" "$folder/applications"
cp monitor-pc icon.png "$folder/monitor-pc/"
cat > "$folder/applications/monitor-pc.desktop" <<END
[Desktop Entry]
Type=Application
Name=Monitor PC
Comment=Temperaturi, ventilatoare și utilizare în timp real
Exec="$folder/monitor-pc/monitor-pc"
Icon=$folder/monitor-pc/icon.png
Terminal=false
Categories=System;Monitor;
END
echo "Gata. Monitor PC apare acum în meniul de aplicații."
