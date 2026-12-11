#!/bin/sh
# Adds BP Explorer Checklist to your applications menu, with its icon.
# Keep this beside the app. Run it again if you move the folder.
#
#   ./install.sh               add or update the menu entry
#   ./install.sh --uninstall   remove it (the app and your progress are left alone)
set -eu

name=bp_explorer_checklist
sizes="16 32 48 64 128 256 512"
data=${XDG_DATA_HOME:-$HOME/.local/share}
apps=$data/applications
icons=$data/icons/hicolor
entry=$apps/$name.desktop

# Tells the desktop that entries and icons changed. Not every system needs or has these.
refresh() {
    if [ -d "$icons" ]; then touch "$icons"; fi
    if [ -f "$icons/icon-theme.cache" ] && command -v gtk-update-icon-cache >/dev/null 2>&1; then
        gtk-update-icon-cache -q -t -f "$icons" || true
    fi
    if [ -d "$apps" ] && command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database -q "$apps" || true
    fi
}

case ${1-} in
    "") ;;
    --uninstall)
        rm -f "$entry"
        for s in $sizes; do rm -f "$icons/${s}x$s/apps/$name.png"; done
        refresh
        echo "Removed BP Explorer Checklist from the applications menu."
        exit 0 ;;
    *)
        echo "Usage: $0 [--uninstall]" >&2
        exit 2 ;;
esac

here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
app=$here/$name.x86_64
template=$here/$name.desktop.in
if [ ! -f "$app" ]; then
    echo "$name.x86_64 is not next to this script. Unpack the whole download and run it from there." >&2
    exit 1
fi
# A menu entry can't start a program from a path with %, and the app itself can't start from one with a backslash.
case $here in
    *%* | *\\*)
        echo "The app can't be started from a folder with % or \\ in its path. Move or rename it, then run this again." >&2
        exit 1 ;;
esac
chmod +x "$app" 2>/dev/null || true

for s in $sizes; do
    mkdir -p "$icons/${s}x$s/apps"
    cp "$here/icons/${s}x$s.png" "$icons/${s}x$s/apps/$name.png"
done

# Desktop Entry spec: inside the quotes of Exec, these characters take a backslash, written doubled.
exec_path=$(printf '%s\n' "$app" | sed 's/["`$]/\\\\&/g')

# Written to a temporary file first, so a failure never leaves half an entry.
mkdir -p "$apps"
tmp=$(mktemp "$apps/.$name.XXXXXX")
trap 'rm -f "$tmp"' EXIT
while IFS= read -r line; do
    case $line in
        Exec=*) printf 'Exec="%s"\n' "$exec_path" ;;
        Path=*) printf 'Path=%s\n' "$here" ;;
        *) printf '%s\n' "$line" ;;
    esac
done < "$template" > "$tmp"
chmod 644 "$tmp"
mv -f "$tmp" "$entry"

refresh
echo "Added BP Explorer Checklist to the applications menu."
