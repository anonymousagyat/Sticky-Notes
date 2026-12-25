<p align="center">
  <img src="native/app.ico" alt="Sticky Notes Icon" width="96" />
</p>

<h1 align="center">Sticky Notes</h1>

<p align="center">
  <strong>Realistic, paper-textured desktop sticky notes pinned directly to your Windows desktop.</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%20%7C%20Ubuntu-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Platform Windows and Ubuntu" />
  <img src="https://img.shields.io/badge/Native-C%23%20%2F%20WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt="C# WPF" />
  <img src="https://img.shields.io/badge/Prototype-Electron-47848F?style=for-the-badge&logo=electron&logoColor=white" alt="Electron" />
  <img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="License MIT" />
</p>

---

## ✨ Features

- **Realistic Physical Paper** — Procedurally generated matte paper texture with fine grain, organic fibres, subtle tonal variation, soft lighting, contact shadows, and a curved peeled bottom-right corner.
- **Stays on Your Desktop** — Native Win32/WPF desktop widget owned by `Progman` (`HWND_BOTTOM`), hidden from the taskbar and Alt+Tab, and **survives `Win + D`**.
- **Handwritten Typography** — Clean handwritten look (`Segoe Print` with `Segoe UI Emoji` fallback for full emoji support) and **automatic font-size fitting** so long notes never show scrollbars.
- **Locked by Default** — Notes sit rigidly on the desktop with zero hover clutter until you explicitly unlock them via the system tray.
- **Full Edit Mode** — Right-click the tray icon → **Edit** → choose a note to:
  - Drag freely (even to screen edges / partially off-screen)
  - Resize from the bottom-right grip
  - Rotate smoothly by holding the **↻** button and moving the mouse left/right (with full diagonal window bounds so corners never clip)
  - Scale text size with **`Ctrl + Mouse Wheel`**
  - Switch between **6 matte paper colours**: Yellow, Pink, Blue, Mint, Lavender, and Peach
  - **Pin (`📌`)** a note permanently to protect it from auto-updates
- **Custom Note Names** — Right-click any note inside **Tray → Edit** to **Rename** it or toggle **Auto Notes**.
- **Auto Notes (15-Minute Rotation)** — Optional non-repeating quote rotation every 15 minutes. Drop your own lines into `%AppData%\StickyNotesNative\auto_notes.txt` (one note per line) — no recompiling required.
- **Zero External Dependencies (Native)** — Compiles with the built-in Windows .NET Framework `csc.exe`.

---

## 🚀 Quick Start

<p align="left">
  <a href="https://github.com/anonymousagyat/Sticky-Notes/releases/latest/download/StickyNotesNative.exe">
    <img src="https://img.shields.io/badge/Download-StickyNotesNative.exe-2ea44f?style=for-the-badge&logo=windows&logoColor=white" alt="Download StickyNotesNative.exe" />
  </a>
</p>

> **Ready-to-run Windows app — no installation or setup required!**
>
> 1. **[Download `StickyNotesNative.exe` from Releases](https://github.com/anonymousagyat/Sticky-Notes/releases/latest/download/StickyNotesNative.exe)** (or open `native\StickyNotesNative.exe`).
> 2. **Double-click to run** — it launches straight onto your desktop.
> 3. Find the **Sticky Notes icon** in your **Windows System Tray (Hidden Icons)** to create a **New Sticky Note** or enter **Edit** mode.

### Ubuntu / Linux

```bash
chmod +x ubuntu/install.sh
./ubuntu/install.sh
python3 ubuntu/sticky_notes.py &
```

The Ubuntu port uses native **GTK 3 + Cairo** with the same procedural paper texture, curved peeled corner, rotation, auto-fit handwriting, and 15-minute **Auto Notes** rotation (config saved in `~/.config/sticky-notes-native/`). It also installs a desktop menu entry and login autostart.

---

## ⌨️ Controls & Shortcuts

| Action | How |
| --- | --- |
| **Unlock / Edit a note** | Tray Icon → **Edit** → Left-click note name |
| **Rename / Toggle Auto Notes** | Tray Icon → **Edit** → Right-click note name |
| **Move note** | Drag the top strip (in Edit Mode) |
| **Resize note** | Drag the bottom-right **`◢`** grip (in Edit Mode) |
| **Rotate note** | Hold **`↻`** and drag left / right (in Edit Mode) |
| **Change text size** | **`Ctrl + Mouse Wheel`** (in Edit Mode) |
| **Reset position** | **`Ctrl + R`** (in Edit Mode) |
| **Pin text permanently** | Click **`📌`** (prevents Auto Notes from replacing text) |
| **Save & lock** | Click **`✓`** |

---

## 📁 Project Structure

```text
Sticky Notes/
├── native/
│   ├── StickyNotesNative.cs   # Native C# Win32/WPF desktop widget
│   ├── StickyNotesNative.exe  # Ready-to-run Windows executable
│   └── app.ico                # Multi-size application & tray icon
├── ubuntu/
│   ├── sticky_notes.py        # Native Ubuntu GTK 3 + Cairo desktop widget
│   ├── install.sh             # Dependency & autostart installer for Ubuntu
│   ├── sticky-notes.desktop   # Desktop menu & autostart entry
│   └── icon.png               # Application & tray icon
├── index.html                 # Electron prototype UI
├── main.js                    # Electron main process
├── paperRenderer.js           # Procedural HTML5 Canvas paper renderer
├── preload.js                 # Electron IPC preload bridge
├── renderer.js                # Electron renderer logic
├── styles.css                 # Electron prototype styles
├── package.json
├── .gitignore
├── LICENSE
└── README.md
```

---

## 🔒 Privacy & Local Data

All user data is stored **locally** on your machine under `%AppData%\StickyNotesNative\`:

- `notes.xml` — Your notes, colours, positions, sizes, rotation, and pin states.
- `auto_notes.txt` — Optional custom list of lines for **Auto Notes** (one per line).
- `used_quotes.txt` — Tracks which Auto Notes have already been shown so they don't repeat.

No telemetry, no cloud sync, no accounts required.

---

## 📄 License

Released under the [MIT License](LICENSE).
