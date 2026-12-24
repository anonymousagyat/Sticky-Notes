const { app, BrowserWindow, ipcMain, Tray, Menu, nativeImage, screen } = require('electron');
const { execFile } = require('child_process');
const path = require('path');
const fs = require('fs');
const crypto = require('crypto');

const NOTES_FILE = path.join(app.getPath('userData'), 'sticky-notes.json');

let notes = [];
const windows = new Map();
let tray = null;

function loadNotes() {
  try {
    if (fs.existsSync(NOTES_FILE)) {
      const data = fs.readFileSync(NOTES_FILE, 'utf-8');
      const parsed = JSON.parse(data);
      if (Array.isArray(parsed) && parsed.length > 0) {
        notes = parsed;
        return;
      }
    }
  } catch (err) {
    console.error('Failed to load notes:', err);
  }
  notes = [createDefaultNote()];
  saveNotes();
}

function saveNotes() {
  try {
    fs.writeFileSync(NOTES_FILE, JSON.stringify(notes, null, 2), 'utf-8');
  } catch (err) {
    console.error('Failed to save notes:', err);
  }
}

function randomTilt() {
  return Number(((Math.random() - 0.5) * 3.2).toFixed(2));
}

function createDefaultNote(offset = 0) {
  const { width: screenW, height: screenH } = screen.getPrimaryDisplay().workAreaSize;
  const w = 290;
  const h = 300;
  const x = Math.round(screenW - w - 60 - offset);
  const y = Math.round(80 + offset);
  return {
    id: crypto.randomUUID(),
    text: '',
    color: 'yellow',
    x: Math.max(20, x),
    y: Math.max(20, y),
    width: w,
    height: h,
    pinned: false,
    tilt: randomTilt(),
  };
}

function attachToDesktop(win) {
  if (process.platform !== 'win32' || win.isDestroyed()) return;
  const hwnd = win.getNativeWindowHandle().readBigUInt64LE(0).toString();
  const psScript = `
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Win32 {
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
  [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string lpszClass, string lpszWindow);
  [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
"@
$progman = [Win32]::FindWindow("Progman", $null)
$shellView = [Win32]::FindWindowEx($progman, [IntPtr]::Zero, "SHELLDLL_DefView", $null)
if ($shellView -eq [IntPtr]::Zero) {
  $w = [IntPtr]::Zero
  do {
    $w = [Win32]::FindWindowEx([IntPtr]::Zero, $w, "WorkerW", $null)
    if ($w -ne [IntPtr]::Zero) {
      $sv = [Win32]::FindWindowEx($w, [IntPtr]::Zero, "SHELLDLL_DefView", $null)
      if ($sv -ne [IntPtr]::Zero) { $shellView = $sv; break }
    }
  } while ($w -ne [IntPtr]::Zero)
}
$target = if ($shellView -ne [IntPtr]::Zero) { $shellView } else { $progman }
$hwnd = [IntPtr]${hwnd}
$style = [Win32]::GetWindowLong($hwnd, -16)
$style = ($style -band (-bnot 0x80000000)) -bor 0x40000000
[Win32]::SetWindowLong($hwnd, -16, $style) | Out-Null
[Win32]::SetParent($hwnd, $target) | Out-Null
`.trim();

  const encoded = Buffer.from(psScript, 'utf16le').toString('base64');
  execFile('powershell.exe', ['-NoProfile', '-NonInteractive', '-EncodedCommand', encoded], (err) => {
    if (err) console.error('attachToDesktop error:', err);
  });
}

function createNoteWindow(note) {
  if (windows.has(note.id)) {
    const existing = windows.get(note.id);
    existing.focus();
    return existing;
  }

  const win = new BrowserWindow({
    x: note.x,
    y: note.y,
    width: note.width,
    height: note.height,
    minWidth: 220,
    minHeight: 220,
    frame: false,
    transparent: true,
    hasShadow: false,
    resizable: true,
    skipTaskbar: true,
    alwaysOnTop: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
    },
  });

  win.loadFile(path.join(__dirname, 'index.html'), {
    query: { id: note.id },
  });

  win.once('ready-to-show', () => {
    attachToDesktop(win);
  });

  const saveBounds = () => {
    if (win.isDestroyed()) return;
    const bounds = win.getBounds();
    const target = notes.find((n) => n.id === note.id);
    if (target) {
      target.x = bounds.x;
      target.y = bounds.y;
      target.width = bounds.width;
      target.height = bounds.height;
      saveNotes();
    }
  };

  win.on('moved', saveBounds);
  win.on('resized', saveBounds);
  win.on('minimize', () => {
    setTimeout(() => {
      if (!win.isDestroyed()) {
        win.restore();
        win.showInactive();
      }
    }, 30);
  });

  const keepOnDesktopTimer = setInterval(() => {
    if (win.isDestroyed()) {
      clearInterval(keepOnDesktopTimer);
      return;
    }
    if (win.isMinimized() || !win.isVisible()) {
      win.restore();
      win.showInactive();
    }
  }, 250);

  win.on('closed', () => {
    clearInterval(keepOnDesktopTimer);
    windows.delete(note.id);
  });

  windows.set(note.id, win);
  return win;
}

function createTray() {
  // 16x16 yellow sticky note icon as SVG data URL
  const svg = `
    <svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 16 16">
      <path d="M2 1h12v10l-4 4H2z" fill="#FFE869" stroke="#C8A600" stroke-width="1"/>
      <path d="M10 15v-4h4z" fill="#E5C835"/>
    </svg>
  `.trim();
  const icon = nativeImage.createFromDataURL(
    `data:image/svg+xml;base64,${Buffer.from(svg).toString('base64')}`
  );
  tray = new Tray(icon);
  tray.setToolTip('Sticky Notes');

  const contextMenu = Menu.buildFromTemplate([
    {
      label: 'New Sticky Note',
      click: () => {
        const note = createDefaultNote(notes.length * 24);
        notes.push(note);
        saveNotes();
        createNoteWindow(note);
      },
    },
    {
      label: 'Show All Notes',
      click: () => {
        for (const win of windows.values()) {
          if (!win.isDestroyed()) win.show();
        }
      },
    },
    { type: 'separator' },
    {
      label: 'Quit Sticky Notes',
      click: () => {
        app.quit();
      },
    },
  ]);

  tray.setContextMenu(contextMenu);
  tray.on('double-click', () => {
    for (const win of windows.values()) {
      if (!win.isDestroyed()) win.show();
    }
  });
}

ipcMain.handle('note:get', (_event, id) => {
  return notes.find((n) => n.id === id) || null;
});

ipcMain.on('note:update', (_event, payload) => {
  const target = notes.find((n) => n.id === payload.id);
  if (!target) return;
  if (typeof payload.text === 'string') target.text = payload.text;
  if (typeof payload.color === 'string') target.color = payload.color;
  if (typeof payload.tilt === 'number') target.tilt = payload.tilt;
  saveNotes();
});

ipcMain.on('note:create', (_event, fromId) => {
  const parent = notes.find((n) => n.id === fromId);
  const note = createDefaultNote(30);
  if (parent) {
    note.x = parent.x + 28;
    note.y = parent.y + 28;
    note.color = parent.color;
  }
  notes.push(note);
  saveNotes();
  createNoteWindow(note);
});

ipcMain.on('note:delete', (_event, id) => {
  notes = notes.filter((n) => n.id !== id);
  saveNotes();
  const win = windows.get(id);
  if (win && !win.isDestroyed()) {
    win.close();
  }
});

app.whenReady().then(() => {
  loadNotes();
  createTray();
  for (const note of notes) {
    createNoteWindow(note);
  }
});

app.on('window-all-closed', (e) => {
  // Keep running in system tray even if all notes are closed
  e.preventDefault();
});
