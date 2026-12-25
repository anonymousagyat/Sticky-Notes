#!/usr/bin/env bash
set -euo pipefail

APP_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

echo "Installing Ubuntu dependencies for Sticky Notes..."
sudo apt update
sudo apt install -y \
    python3 \
    python3-gi \
    python3-gi-cairo \
    gir1.2-gtk-3.0 \
    gir1.2-ayatanaappindicator3-0.1

chmod +x "$APP_DIR/sticky_notes.py"

# Install desktop menu entry
DESKTOP_DIR="$HOME/.local/share/applications"
mkdir -p "$DESKTOP_DIR"
sed "s|@APP_DIR@|$APP_DIR|g" "$APP_DIR/sticky-notes.desktop" > "$DESKTOP_DIR/sticky-notes.desktop"

# Enable autostart on login
AUTOSTART_DIR="$HOME/.config/autostart"
mkdir -p "$AUTOSTART_DIR"
cp "$DESKTOP_DIR/sticky-notes.desktop" "$AUTOSTART_DIR/sticky-notes.desktop"

echo ""
echo "Done! Launch from your Applications menu or run:"
echo "  python3 \"$APP_DIR/sticky_notes.py\" &"
