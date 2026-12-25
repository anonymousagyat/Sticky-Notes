#!/usr/bin/env python3
"""Sticky Notes — Native Ubuntu/Linux desktop widget (GTK 3 + Cairo)."""

import json
import math
import os
import random
import signal
import sys
import uuid

import cairo
import gi

gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
gi.require_version("Pango", "1.0")
gi.require_version("PangoCairo", "1.0")
from gi.repository import Gdk, GLib, Gtk, Pango, PangoCairo  # noqa: E402

try:
    gi.require_version("AyatanaAppIndicator3", "0.1")
    from gi.repository import AyatanaAppIndicator3 as AppIndicator3  # noqa: E402
    HAS_INDICATOR = True
except (ImportError, ValueError):
    try:
        gi.require_version("AppIndicator3", "0.1")
        from gi.repository import AppIndicator3  # noqa: E402
        HAS_INDICATOR = True
    except (ImportError, ValueError):
        HAS_INDICATOR = False

APP_DIR = os.path.dirname(os.path.abspath(__file__))
ICON_PATH = os.path.join(APP_DIR, "icon.png")
CONFIG_DIR = os.path.join(
    os.environ.get("XDG_CONFIG_HOME", os.path.expanduser("~/.config")),
    "sticky-notes-native",
)
NOTES_FILE = os.path.join(CONFIG_DIR, "notes.json")
AUTO_NOTES_FILE = os.path.join(CONFIG_DIR, "auto_notes.txt")
USED_FILE = os.path.join(CONFIG_DIR, "used_quotes.txt")

PALETTES = {
    "yellow": {
        "base": (248, 227, 108),
        "highlight": (255, 244, 162),
        "shadow": (220, 194, 68),
        "underside": (210, 184, 60),
        "ink": (38, 35, 30),
    },
    "pink": {
        "base": (246, 196, 210),
        "highlight": (254, 222, 232),
        "shadow": (218, 162, 178),
        "underside": (206, 150, 166),
        "ink": (43, 32, 36),
    },
    "blue": {
        "base": (194, 222, 242),
        "highlight": (222, 240, 252),
        "shadow": (160, 192, 218),
        "underside": (148, 180, 206),
        "ink": (30, 39, 46),
    },
    "mint": {
        "base": (198, 232, 204),
        "highlight": (224, 246, 228),
        "shadow": (164, 202, 172),
        "underside": (152, 190, 160),
        "ink": (30, 42, 33),
    },
    "lavender": {
        "base": (220, 206, 240),
        "highlight": (238, 228, 252),
        "shadow": (188, 172, 212),
        "underside": (176, 160, 200),
        "ink": (37, 32, 45),
    },
    "peach": {
        "base": (248, 210, 178),
        "highlight": (255, 230, 206),
        "shadow": (220, 178, 144),
        "underside": (208, 166, 132),
        "ink": (45, 35, 28),
    },
}

DEFAULT_QUOTES = [
    "Stop trading your future for five seconds of cheap dopamine.",
    "Every time you give in, you vote for the weakest version of yourself.",
    "Boredom is not an emergency. Sit with it.",
    "Discipline is doing what you swore you'd do long after the urge starts screaming.",
    "You don't need motivation. You need a backbone.",
    "An urge is not an order.",
    "Close the tab. Stand up. Break the pattern.",
    "The urge will pass whether you obey it or not.",
    "Self-respect is built in private, one refused urge at a time.",
    "Discipline hurts once. Regret keeps coming back.",
    "Your standards collapse whenever nobody is watching.",
    "You are not tired. You are undisciplined.",
    "Comfort is making you soft. Get uncomfortable.",
    "The clock is moving. Your life isn't waiting.",
    "Master your impulses before they master your life.",
    "Be harder to tempt.",
    "The weak excuse. The disciplined execute.",
    "No one is coming to save you from yourself.",
    "Act like your time is running out. Because it is.",
    "Your actions are the only proof.",
]

CSS = b"""
window, window.background {
    background-color: transparent;
}
.note-editor, .note-editor text {
    background-color: transparent;
    border: none;
    box-shadow: none;
    caret-color: #26231e;
}
.tool-btn {
    background: transparent;
    border: none;
    box-shadow: none;
    padding: 0 3px;
    min-width: 20px;
    min-height: 20px;
    color: rgba(40, 36, 30, 0.85);
    font-size: 13px;
}
.tool-btn:hover {
    background: rgba(0, 0, 0, 0.08);
    border-radius: 3px;
}
.tool-btn.pinned {
    background: rgba(0, 0, 0, 0.18);
    border-radius: 3px;
}
"""


def _clamp(v):
    return max(0, min(255, int(v)))


def _rgba(rgb, a=1.0):
    return (rgb[0] / 255.0, rgb[1] / 255.0, rgb[2] / 255.0, a)


class PaperTextureCache:
    """Cached procedural matte paper textures with grain and fine fibres."""

    _cache = {}

    @classmethod
    def get(cls, color_key, seed):
        key = (color_key, seed % 7)
        if key in cls._cache:
            return cls._cache[key]

        pal = PALETTES.get(color_key, PALETTES["yellow"])
        base_r, base_g, base_b = pal["base"]
        size = 256
        rng = random.Random(seed)
        buf = bytearray(size * size * 4)

        for y in range(size):
            for x in range(size):
                idx = (y * size + x) * 4
                n = (rng.random() - 0.5) * 14.0
                wave = math.sin(x * 0.045 + seed) * math.cos(y * 0.04 + seed) * 5.0
                buf[idx] = _clamp(base_b + n + wave * 0.8)
                buf[idx + 1] = _clamp(base_g + n + wave)
                buf[idx + 2] = _clamp(base_r + n + wave)
                buf[idx + 3] = 255

        for _ in range(420):
            fx = rng.random() * size
            fy = rng.random() * size
            angle = rng.random() * math.tau
            length = rng.randint(4, 12)
            delta = 8 if rng.random() > 0.45 else -9
            for s in range(length):
                px = int(fx + math.cos(angle) * s) % size
                py = int(fy + math.sin(angle) * s) % size
                idx = (py * size + px) * 4
                buf[idx] = _clamp(buf[idx] + delta)
                buf[idx + 1] = _clamp(buf[idx + 1] + delta)
                buf[idx + 2] = _clamp(buf[idx + 2] + delta)

        surface = cairo.ImageSurface.create_for_data(
            buf, cairo.FORMAT_ARGB32, size, size, size * 4
        )
        cls._cache[key] = (surface, buf)  # keep buf alive
        return cls._cache[key]


class AutoNoteLibrary:
    """Loads non-repeating quotes from ~/.config/sticky-notes-native/auto_notes.txt."""

    def __init__(self):
        self._quotes = []
        self._used = set()
        self._loaded = False

    def _ensure_loaded(self):
        if self._loaded:
            return
        self._loaded = True
        try:
            if os.path.isfile(AUTO_NOTES_FILE):
                with open(AUTO_NOTES_FILE, "r", encoding="utf-8") as f:
                    self._quotes = [line.strip() for line in f if line.strip()]
        except OSError:
            pass
        if not self._quotes:
            self._quotes = list(DEFAULT_QUOTES)
        try:
            if os.path.isfile(USED_FILE):
                with open(USED_FILE, "r", encoding="utf-8") as f:
                    for line in f:
                        line = line.strip()
                        if line.isdigit():
                            idx = int(line)
                            if 0 <= idx < len(self._quotes):
                                self._used.add(idx)
        except OSError:
            pass

    def _save_used(self):
        try:
            os.makedirs(CONFIG_DIR, exist_ok=True)
            with open(USED_FILE, "w", encoding="utf-8") as f:
                for idx in sorted(self._used):
                    f.write(f"{idx}\n")
        except OSError:
            pass

    def next_quote(self):
        self._ensure_loaded()
        if len(self._used) >= len(self._quotes):
            self._used.clear()
        remaining = [i for i in range(len(self._quotes)) if i not in self._used]
        pick = random.choice(remaining)
        self._used.add(pick)
        self._save_used()
        return self._quotes[pick]


def new_note_data(x=100, y=100, color="yellow", text="", tilt=0.0):
    return {
        "id": uuid.uuid4().hex,
        "name": "",
        "text": text,
        "color": color,
        "x": float(x),
        "y": float(y),
        "width": 300.0,
        "height": 310.0,
        "tilt": float(tilt),
        "font_size": 18.0,
        "auto_notes": False,
        "pinned": False,
        "seed": random.randint(1, 999999),
    }


def _trace_paper(ctx, w, h, peel):
    ctx.new_path()
    ctx.move_to(2, 0)
    ctx.line_to(w - 2, 1)
    ctx.curve_to(
        w + 1.0, (h - peel) * 0.35,
        w + 1.5, (h - peel) * 0.65,
        w + 0.5, h - peel,
    )
    ctx.curve_to(
        w - peel * 0.25, h - peel * 0.35,
        w - peel * 0.55, h - peel * 0.15,
        w - peel, h - 1,
    )
    ctx.curve_to(
        (w - peel) * 0.65, h + 2.0,
        (w - peel) * 0.32, h + 1.0,
        0, h - 2,
    )
    ctx.curve_to(
        -1.2, h * 0.68,
        -1.0, h * 0.35,
        2, 0,
    )
    ctx.close_path()


def _trace_fold_flap(ctx, w, h, peel):
    ctx.new_path()
    ctx.move_to(w + 0.5, h - peel)
    ctx.curve_to(
        w - peel * 0.25, h - peel * 0.35,
        w - peel * 0.55, h - peel * 0.15,
        w - peel, h - 1,
    )
    ctx.curve_to(
        w - peel * 0.78, h - peel * 0.42,
        w - peel * 0.78, h - peel * 0.62,
        w - peel * 0.78, h - peel * 0.78,
    )
    ctx.curve_to(
        w - peel * 0.58, h - peel * 0.72,
        w - peel * 0.25, h - peel * 0.85,
        w + 0.5, h - peel,
    )
    ctx.close_path()


class NoteWindow(Gtk.Window):
    def __init__(self, app, data):
        super().__init__(type=Gtk.WindowType.TOPLEVEL)
        self.app = app
        self.data = data
        self.is_editing = False
        self._dragging = False
        self._drag_start = (0, 0)
        self._drag_origin = (0, 0)
        self._rotating = False
        self._rot_start_x = 0.0
        self._rot_start_tilt = 0.0
        self._resizing = False
        self._resize_start = (0, 0)
        self._resize_origin = (0, 0)
        self._save_timer_id = None

        self.set_title("Sticky Note")
        self.set_decorated(False)
        self.set_app_paintable(True)
        self.set_skip_taskbar_hint(True)
        self.set_skip_pager_hint(True)
        self.set_type_hint(Gdk.WindowTypeHint.DESKTOP)
        self.set_resizable(False)

        screen = self.get_screen()
        visual = screen.get_rgba_visual()
        if visual is not None:
            self.set_visual(visual)

        self.canvas = Gtk.DrawingArea()
        self.canvas.add_events(
            Gdk.EventMask.BUTTON_PRESS_MASK
            | Gdk.EventMask.BUTTON_RELEASE_MASK
            | Gdk.EventMask.POINTER_MOTION_MASK
            | Gdk.EventMask.SCROLL_MASK
        )
        self.canvas.connect("draw", self._on_draw)

        self.overlay = Gtk.Overlay()
        self.overlay.add(self.canvas)

        # Toolbar + Editor live inside a Fixed/Box centered over the paper
        self.ui_box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=0)
        self.ui_box.set_halign(Gtk.Align.CENTER)
        self.ui_box.set_valign(Gtk.Align.CENTER)

        self._build_toolbar()
        self._build_editor()
        self._build_resize_grip()

        self.overlay.add_overlay(self.ui_box)
        self.add(self.overlay)

        self.connect("key-press-event", self._on_key_press)
        self.connect("realize", lambda *_: self.move(int(self.data["x"]), int(self.data["y"])))

        self._sync_window_size()
        self.set_edit_mode(False)
        self.show_all()
        self._update_edit_widgets()

    def _build_toolbar(self):
        self.top_bar = Gtk.EventBox()
        self.top_bar.set_visible_window(False)
        self.top_bar.set_size_request(-1, 30)
        self.top_bar.add_events(
            Gdk.EventMask.BUTTON_PRESS_MASK
            | Gdk.EventMask.BUTTON_RELEASE_MASK
            | Gdk.EventMask.POINTER_MOTION_MASK
        )
        self.top_bar.connect("button-press-event", self._on_drag_press)
        self.top_bar.connect("motion-notify-event", self._on_drag_motion)
        self.top_bar.connect("button-release-event", self._on_drag_release)

        self.toolbar = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=2)
        self.toolbar.set_margin_start(6)
        self.toolbar.set_margin_end(6)
        self.toolbar.set_margin_top(4)

        btn_new = self._make_btn("+", "New Note", lambda *_: self.app.create_note(self.data))
        self.toolbar.pack_start(btn_new, False, False, 0)

        dots_box = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=4)
        dots_box.set_halign(Gtk.Align.CENTER)
        for key in ("yellow", "pink", "blue", "mint", "lavender", "peach"):
            dot = Gtk.DrawingArea()
            dot.set_size_request(14, 14)
            dot.set_tooltip_text(key.capitalize())
            dot.add_events(Gdk.EventMask.BUTTON_PRESS_MASK)
            dot.connect("draw", self._draw_color_dot, key)
            dot.connect("button-press-event", self._on_color_click, key)
            dots_box.pack_start(dot, False, False, 0)
        self.toolbar.pack_start(dots_box, True, True, 0)

        # Single drag-to-rotate handle (horizontal mouse drag)
        rot_box = Gtk.EventBox()
        rot_box.set_visible_window(False)
        rot_box.set_tooltip_text("Hold & drag left/right to rotate")
        rot_lbl = Gtk.Label(label="↻")
        rot_lbl.set_size_request(20, 20)
        rot_box.add(rot_lbl)
        rot_box.add_events(
            Gdk.EventMask.BUTTON_PRESS_MASK
            | Gdk.EventMask.BUTTON_RELEASE_MASK
            | Gdk.EventMask.POINTER_MOTION_MASK
        )
        rot_box.connect("button-press-event", self._on_rot_press)
        rot_box.connect("motion-notify-event", self._on_rot_motion)
        rot_box.connect("button-release-event", self._on_rot_release)
        self.toolbar.pack_start(rot_box, False, False, 0)

        self.pin_btn = self._make_btn("📌", "Pin text (prevent auto-change)", self._on_toggle_pin)
        self._style_pin_btn()
        self.toolbar.pack_start(self.pin_btn, False, False, 0)

        btn_save = self._make_btn("✓", "Save & Lock", self._on_save_and_lock)
        self.toolbar.pack_start(btn_save, False, False, 0)

        btn_del = self._make_btn("×", "Close Note", lambda *_: self.app.delete_note(self))
        self.toolbar.pack_start(btn_del, False, False, 0)

        self.top_bar.add(self.toolbar)
        self.ui_box.pack_start(self.top_bar, False, False, 0)

    def _build_editor(self):
        self.buffer = Gtk.TextBuffer()
        self.buffer.set_text(self.data.get("text", ""))
        self.buffer.connect("changed", self._on_text_changed)

        self.editor = Gtk.TextView(buffer=self.buffer)
        self.editor.set_wrap_mode(Gtk.WrapMode.WORD_CHAR)
        self.editor.set_left_margin(16)
        self.editor.set_right_margin(16)
        self.editor.set_top_margin(8)
        self.editor.set_bottom_margin(18)
        self.editor.get_style_context().add_class("note-editor")
        self.editor.add_events(Gdk.EventMask.SCROLL_MASK | Gdk.EventMask.SMOOTH_SCROLL_MASK)
        self.editor.connect("scroll-event", self._on_editor_scroll)
        self._apply_editor_font(self.data.get("font_size", 18.0))

        self.editor_wrap = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        self.editor_wrap.pack_start(self.editor, True, True, 0)
        self.ui_box.pack_start(self.editor_wrap, True, True, 0)

    def _build_resize_grip(self):
        self.resize_box = Gtk.EventBox()
        self.resize_box.set_visible_window(False)
        self.resize_box.set_halign(Gtk.Align.END)
        self.resize_box.set_valign(Gtk.Align.END)
        self.resize_box.set_tooltip_text("Drag to resize")
        lbl = Gtk.Label(label="◢")
        lbl.set_size_request(18, 18)
        lbl.set_opacity(0.45)
        self.resize_box.add(lbl)
        self.resize_box.add_events(
            Gdk.EventMask.BUTTON_PRESS_MASK
            | Gdk.EventMask.BUTTON_RELEASE_MASK
            | Gdk.EventMask.POINTER_MOTION_MASK
        )
        self.resize_box.connect("button-press-event", self._on_resize_press)
        self.resize_box.connect("motion-notify-event", self._on_resize_motion)
        self.resize_box.connect("button-release-event", self._on_resize_release)
        self.ui_box.pack_start(self.resize_box, False, False, 0)

    def _make_btn(self, label, tooltip, callback):
        btn = Gtk.Button(label=label)
        btn.set_relief(Gtk.ReliefStyle.NONE)
        btn.set_tooltip_text(tooltip)
        btn.get_style_context().add_class("tool-btn")
        btn.connect("clicked", callback)
        return btn

    def _style_pin_btn(self):
        ctx = self.pin_btn.get_style_context()
        if self.data.get("pinned"):
            ctx.add_class("pinned")
            self.pin_btn.set_opacity(1.0)
        else:
            ctx.remove_class("pinned")
            self.pin_btn.set_opacity(0.45)

    def _draw_color_dot(self, widget, ctx, color_key):
        pal = PALETTES[color_key]
        ctx.arc(7, 7, 6, 0, math.tau)
        ctx.set_source_rgba(*_rgba(pal["base"]))
        ctx.fill_preserve()
        ctx.set_source_rgba(0, 0, 0, 0.42)
        ctx.set_line_width(1.0)
        ctx.stroke()
        return False

    def _on_color_click(self, widget, event, color_key):
        if event.button == 1:
            self.data["color"] = color_key
            self._apply_editor_font(self.data.get("font_size", 18.0))
            self.canvas.queue_draw()
            self.app.save_notes()
            return True
        return False

    def _sync_window_size(self):
        pw = max(180.0, float(self.data["width"]))
        ph = max(180.0, float(self.data["height"]))
        diag = int(math.ceil(math.hypot(pw, ph)) + 44)
        self.set_size_request(diag, diag)
        self.resize(diag, diag)
        self.ui_box.set_size_request(int(pw), int(ph))
        self.auto_fit_font_size()
        self.canvas.queue_draw()

    def _apply_editor_font(self, size):
        pal = PALETTES.get(self.data.get("color", "yellow"), PALETTES["yellow"])
        ink = pal["ink"]
        desc = Pango.FontDescription(f"Segoe Print, Comic Sans MS, Sans {size:.1f}")
        self.editor.override_font(desc)
        self.editor.override_color(
            Gtk.StateFlags.NORMAL,
            Gdk.RGBA(ink[0] / 255.0, ink[1] / 255.0, ink[2] / 255.0, 1.0),
        )

    def auto_fit_font_size(self):
        text = self.data.get("text", "")
        target = max(10.0, float(self.data.get("font_size", 18.0)))
        if not text:
            self._apply_editor_font(target)
            return

        max_w = max(100, int(self.data["width"] - 40))
        max_h = max(100, int(self.data["height"] - 72))
        ctx = self.editor.get_pango_context()
        layout = Pango.Layout(ctx)
        layout.set_width(max_w * Pango.SCALE)
        layout.set_wrap(Pango.WrapMode.WORD_CHAR)
        layout.set_text(text, -1)

        size = target
        while size > 10.0:
            layout.set_font_description(Pango.FontDescription(f"Segoe Print, Comic Sans MS, Sans {size:.1f}"))
            _, logical = layout.get_pixel_extents()
            if logical.height <= max_h:
                break
            size -= 1.0

        self._apply_editor_font(max(10.0, size))

    def set_edit_mode(self, editing):
        self.is_editing = bool(editing)
        self.editor.set_editable(self.is_editing)
        self.editor.set_cursor_visible(self.is_editing)
        self.editor.set_sensitive(True)
        self._update_edit_widgets()
        if self.is_editing:
            self.present()
            self.editor.grab_focus()
        self.canvas.queue_draw()

    def _update_edit_widgets(self):
        if self.is_editing:
            self.toolbar.show()
            self.resize_box.show()
        else:
            self.toolbar.hide()
            self.resize_box.hide()

    def apply_auto_text(self, text):
        if self.is_editing or self.data.get("pinned"):
            return
        self.data["text"] = text
        self.buffer.set_text(text)
        self.auto_fit_font_size()

    def _on_draw(self, widget, ctx):
        alloc = widget.get_allocation()
        cx = alloc.width / 2.0
        cy = alloc.height / 2.0
        pw = max(180.0, float(self.data["width"]))
        ph = max(180.0, float(self.data["height"]))
        peel = min(34.0, max(22.0, min(pw, ph) * 0.11))
        pal = PALETTES.get(self.data.get("color", "yellow"), PALETTES["yellow"])

        ctx.set_operator(cairo.OPERATOR_SOURCE)
        ctx.set_source_rgba(0, 0, 0, 0)
        ctx.paint()
        ctx.set_operator(cairo.OPERATOR_OVER)

        ctx.save()
        ctx.translate(cx, cy)
        ctx.rotate(math.radians(self.data.get("tilt", 0.0)))
        ctx.translate(-pw / 2.0, -ph / 2.0)

        # Soft layered shadow beneath bowed paper
        for offset_x, offset_y, expand, alpha in (
            (2.0, 7.0, 4.0, 0.11),
            (1.0, 4.0, 2.0, 0.14),
            (0.0, 2.0, 0.5, 0.18),
        ):
            ctx.save()
            ctx.translate(offset_x, offset_y)
            ctx.scale((pw + expand) / pw, (ph + expand) / ph)
            _trace_paper(ctx, pw, ph, peel)
            ctx.set_source_rgba(0, 0, 0, alpha)
            ctx.fill()
            ctx.restore()

        # Organic paper filled with cached matte fibrous texture
        tex_surface, _ = PaperTextureCache.get(self.data.get("color", "yellow"), int(self.data.get("seed", 42)))
        pat = cairo.SurfacePattern(tex_surface)
        pat.set_extend(cairo.EXTEND_REPEAT)

        _trace_paper(ctx, pw, ph, peel)
        ctx.save()
        ctx.clip_preserve()
        ctx.set_source(pat)
        ctx.paint()

        # Soft diffused indoor lighting + subtle adhesive top band
        lg = cairo.LinearGradient(0, 0, pw * 0.9, ph)
        lg.add_color_stop_rgba(0.0, 1, 1, 1, 0.16)
        lg.add_color_stop_rgba(0.11, 0, 0, 0, 0.05)
        lg.add_color_stop_rgba(0.25, 1, 1, 1, 0.0)
        lg.add_color_stop_rgba(0.65, 1, 1, 1, 0.09)
        lg.add_color_stop_rgba(1.0, 0, 0, 0, 0.12)
        ctx.set_source(lg)
        ctx.paint()
        ctx.restore()

        ctx.set_source_rgba(0, 0, 0, 0.16)
        ctx.set_line_width(0.8)
        ctx.stroke()

        # Subtle shadow beneath lifted bottom-right corner
        ctx.save()
        ctx.translate(1.5, 2.0)
        _trace_fold_flap(ctx, pw, ph, peel)
        ctx.set_source_rgba(0, 0, 0, 0.18)
        ctx.fill()
        ctx.restore()

        # Curved folded corner flap
        _trace_fold_flap(ctx, pw, ph, peel)
        fg = cairo.LinearGradient(pw - peel, ph - peel, pw, ph)
        fg.add_color_stop_rgba(0.0, *_rgba(pal["underside"]))
        fg.add_color_stop_rgba(0.52, *_rgba(pal["highlight"]))
        fg.add_color_stop_rgba(1.0, *_rgba(pal["shadow"]))
        ctx.set_source(fg)
        ctx.fill_preserve()
        ctx.set_source_rgba(0, 0, 0, 0.18)
        ctx.set_line_width(0.6)
        ctx.stroke()

        ctx.restore()
        return False

    def _on_text_changed(self, buf):
        start, end = buf.get_bounds()
        self.data["text"] = buf.get_text(start, end, True)
        if self._save_timer_id is not None:
            GLib.source_remove(self._save_timer_id)
        self._save_timer_id = GLib.timeout_add(250, self._flush_save)

    def _flush_save(self):
        self._save_timer_id = None
        self.app.save_notes()
        return False

    def _on_editor_scroll(self, widget, event):
        if self.is_editing and (event.state & Gdk.ModifierType.CONTROL_MASK):
            delta = 0.0
            if event.direction == Gdk.ScrollDirection.UP:
                delta = 1.5
            elif event.direction == Gdk.ScrollDirection.DOWN:
                delta = -1.5
            elif event.direction == Gdk.ScrollDirection.SMOOTH:
                _, _, dy = event.get_scroll_deltas()
                delta = -1.5 if dy > 0 else (1.5 if dy < 0 else 0.0)
            if delta != 0.0:
                new_size = max(10.0, min(48.0, float(self.data.get("font_size", 18.0)) + delta))
                self.data["font_size"] = new_size
                self._apply_editor_font(new_size)
                self.app.save_notes()
                return True
        return False

    def _on_key_press(self, widget, event):
        if self.is_editing and (event.state & Gdk.ModifierType.CONTROL_MASK):
            if event.keyval in (Gdk.KEY_r, Gdk.KEY_R):
                display = Gdk.Display.get_default()
                monitor = display.get_primary_monitor() or display.get_monitor(0)
                geom = monitor.get_workarea()
                w, _ = self.get_size()
                self.data["x"] = float(geom.x + geom.width - w - 20)
                self.data["y"] = float(geom.y + 40)
                self.move(int(self.data["x"]), int(self.data["y"]))
                self.app.save_notes()
                return True
        return False

    def _on_drag_press(self, widget, event):
        if self.is_editing and event.button == 1:
            self._dragging = True
            self._drag_start = (event.x_root, event.y_root)
            self._drag_origin = self.get_position()
            return True
        return False

    def _on_drag_motion(self, widget, event):
        if self._dragging:
            nx = int(self._drag_origin[0] + (event.x_root - self._drag_start[0]))
            ny = int(self._drag_origin[1] + (event.y_root - self._drag_start[1]))
            self.move(nx, ny)
            return True
        return False

    def _on_drag_release(self, widget, event):
        if self._dragging:
            self._dragging = False
            x, y = self.get_position()
            self.data["x"] = float(x)
            self.data["y"] = float(y)
            self.app.save_notes()
            return True
        return False

    def _on_rot_press(self, widget, event):
        if self.is_editing and event.button == 1:
            self._rotating = True
            self._rot_start_x = event.x_root
            self._rot_start_tilt = float(self.data.get("tilt", 0.0))
            return True
        return False

    def _on_rot_motion(self, widget, event):
        if self._rotating:
            delta_x = event.x_root - self._rot_start_x
            self.data["tilt"] = round(self._rot_start_tilt + delta_x * 0.35, 2)
            self.canvas.queue_draw()
            return True
        return False

    def _on_rot_release(self, widget, event):
        if self._rotating:
            self._rotating = False
            self.app.save_notes()
            return True
        return False

    def _on_resize_press(self, widget, event):
        if self.is_editing and event.button == 1:
            self._resizing = True
            self._resize_start = (event.x_root, event.y_root)
            self._resize_origin = (float(self.data["width"]), float(self.data["height"]))
            return True
        return False

    def _on_resize_motion(self, widget, event):
        if self._resizing:
            self.data["width"] = max(180.0, self._resize_origin[0] + (event.x_root - self._resize_start[0]))
            self.data["height"] = max(180.0, self._resize_origin[1] + (event.y_root - self._resize_start[1]))
            self._sync_window_size()
            return True
        return False

    def _on_resize_release(self, widget, event):
        if self._resizing:
            self._resizing = False
            self.app.save_notes()
            return True
        return False

    def _on_toggle_pin(self, *_):
        self.data["pinned"] = not self.data.get("pinned", False)
        self._style_pin_btn()
        self.app.save_notes()

    def _on_save_and_lock(self, *_):
        x, y = self.get_position()
        self.data["x"] = float(x)
        self.data["y"] = float(y)
        self.app.save_notes()
        self.set_edit_mode(False)


class StickyNotesApp:
    def __init__(self):
        self.notes = []
        self.windows = []
        self.auto_lib = AutoNoteLibrary()
        self._install_css()
        self.load_notes()
        self._setup_tray()

        for n in self.notes:
            self.open_window(n, start_editing=False)

        # Auto Notes rotation every 15 minutes
        GLib.timeout_add_seconds(15 * 60, self._on_auto_tick)

    def _install_css(self):
        provider = Gtk.CssProvider()
        provider.load_from_data(CSS)
        Gtk.StyleContext.add_provider_for_screen(
            Gdk.Screen.get_default(),
            provider,
            Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION,
        )

    def _setup_tray(self):
        self.menu = self._build_tray_menu()
        if HAS_INDICATOR:
            icon = ICON_PATH if os.path.isfile(ICON_PATH) else "accessories-text-editor"
            self.indicator = AppIndicator3.Indicator.new(
                "sticky-notes-native",
                icon,
                AppIndicator3.IndicatorCategory.APPLICATION_STATUS,
            )
            self.indicator.set_status(AppIndicator3.IndicatorStatus.ACTIVE)
            self.indicator.set_menu(self.menu)
        else:
            self.status_icon = Gtk.StatusIcon()
            if os.path.isfile(ICON_PATH):
                self.status_icon.set_from_file(ICON_PATH)
            else:
                self.status_icon.set_from_icon_name("accessories-text-editor")
            self.status_icon.set_tooltip_text("Sticky Notes")
            self.status_icon.connect(
                "popup-menu",
                lambda icon, btn, time: self._rebuild_and_popup(btn, time),
            )

    def _rebuild_and_popup(self, button, activate_time):
        self.menu = self._build_tray_menu()
        self.menu.show_all()
        self.menu.popup(None, None, None, None, button, activate_time)

    def _refresh_indicator_menu(self):
        if HAS_INDICATOR:
            self.menu = self._build_tray_menu()
            self.menu.show_all()
            self.indicator.set_menu(self.menu)

    def _build_tray_menu(self):
        menu = Gtk.Menu()

        new_item = Gtk.MenuItem(label="New Sticky Note")
        new_item.connect("activate", lambda *_: self.create_note(None))
        menu.append(new_item)

        edit_item = Gtk.MenuItem(label="Edit")
        edit_sub = Gtk.Menu()
        if not self.windows:
            empty = Gtk.MenuItem(label="(No notes)")
            empty.set_sensitive(False)
            edit_sub.append(empty)
        else:
            for idx, win in enumerate(self.windows):
                label = (win.data.get("name") or "").strip() or f"Sticky Note {idx + 1}"
                if win.data.get("auto_notes"):
                    label = f"✓ {label}"
                n_item = Gtk.MenuItem(label=label)
                n_sub = Gtk.Menu()

                do_edit = Gtk.MenuItem(label="Edit Note")
                do_edit.connect("activate", lambda *_, w=win: w.set_edit_mode(True))
                n_sub.append(do_edit)

                do_rename = Gtk.MenuItem(label="Rename")
                do_rename.connect(
                    "activate",
                    lambda *_, w=win, cur=label.lstrip("✓ "): self.prompt_rename(w, cur),
                )
                n_sub.append(do_rename)

                auto_lbl = "Disable Auto Notes" if win.data.get("auto_notes") else "Enable Auto Notes"
                do_auto = Gtk.MenuItem(label=auto_lbl)
                do_auto.connect("activate", lambda *_, w=win: self.toggle_auto_notes(w))
                n_sub.append(do_auto)

                n_item.set_submenu(n_sub)
                edit_sub.append(n_item)

        edit_item.set_submenu(edit_sub)
        menu.append(edit_item)

        menu.append(Gtk.SeparatorMenuItem())

        quit_item = Gtk.MenuItem(label="Quit")
        quit_item.connect("activate", lambda *_: Gtk.main_quit())
        menu.append(quit_item)

        menu.show_all()
        return menu

    def toggle_auto_notes(self, win):
        win.data["auto_notes"] = not win.data.get("auto_notes", False)
        if win.data["auto_notes"]:
            win.apply_auto_text(self.auto_lib.next_quote())
        self.save_notes()
        self._refresh_indicator_menu()

    def prompt_rename(self, win, current_name):
        dlg = Gtk.Dialog(title="Rename Sticky Note", flags=0)
        dlg.add_buttons(
            Gtk.STOCK_CANCEL, Gtk.ResponseType.CANCEL,
            Gtk.STOCK_SAVE, Gtk.ResponseType.OK,
        )
        dlg.set_default_size(280, 100)
        dlg.set_keep_above(True)
        entry = Gtk.Entry()
        entry.set_text(current_name)
        entry.set_activates_default(True)
        dlg.set_default_response(Gtk.ResponseType.OK)
        box = dlg.get_content_area()
        box.set_margin_start(12)
        box.set_margin_end(12)
        box.set_margin_top(12)
        box.set_margin_bottom(8)
        box.add(entry)
        dlg.show_all()

        if dlg.run() == Gtk.ResponseType.OK:
            win.data["name"] = entry.get_text().strip()
            self.save_notes()
            self._refresh_indicator_menu()
        dlg.destroy()

    def open_window(self, data, start_editing=False):
        win = NoteWindow(self, data)
        self.windows.append(win)
        if start_editing:
            win.set_edit_mode(True)
        self._refresh_indicator_menu()

    def create_note(self, from_data=None):
        if from_data:
            x = from_data["x"] + 30
            y = from_data["y"] + 30
            color = from_data["color"]
        else:
            display = Gdk.Display.get_default()
            monitor = display.get_primary_monitor() or display.get_monitor(0)
            geom = monitor.get_workarea()
            x = geom.x + geom.width - 420
            y = geom.y + 60
            color = "yellow"
        n = new_note_data(x=x, y=y, color=color, tilt=round((random.random() - 0.5) * 3.0, 2))
        self.notes.append(n)
        self.save_notes()
        self.open_window(n, start_editing=True)

    def delete_note(self, win):
        if win.data in self.notes:
            self.notes.remove(win.data)
        if win in self.windows:
            self.windows.remove(win)
        self.save_notes()
        win.destroy()
        self._refresh_indicator_menu()

    def _on_auto_tick(self):
        changed = False
        for w in self.windows:
            if w.data.get("auto_notes") and not w.data.get("pinned"):
                w.apply_auto_text(self.auto_lib.next_quote())
                changed = True
        if changed:
            self.save_notes()
        return True

    def load_notes(self):
        try:
            if os.path.isfile(NOTES_FILE):
                with open(NOTES_FILE, "r", encoding="utf-8") as f:
                    loaded = json.load(f)
                if isinstance(loaded, list) and loaded:
                    self.notes = loaded
                    return
        except (OSError, json.JSONDecodeError):
            pass

        display = Gdk.Display.get_default()
        monitor = display.get_primary_monitor() or display.get_monitor(0)
        geom = monitor.get_workarea()
        self.notes = [
            new_note_data(
                x=geom.x + geom.width - 420,
                y=geom.y + 60,
                color="yellow",
                text="Write something...",
                tilt=-1.2,
            )
        ]
        self.save_notes()

    def save_notes(self):
        try:
            os.makedirs(CONFIG_DIR, exist_ok=True)
            with open(NOTES_FILE, "w", encoding="utf-8") as f:
                json.dump(self.notes, f, indent=2, ensure_ascii=False)
        except OSError:
            pass


def main():
    signal.signal(signal.SIGINT, signal.SIG_DFL)
    StickyNotesApp()
    Gtk.main()


if __name__ == "__main__":
    main()
