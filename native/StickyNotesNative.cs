using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Xml.Serialization;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace StickyNotesNative
{
    public class NoteData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Text { get; set; }
        public string ColorKey { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Tilt { get; set; }
        public double FontSize { get; set; }
        public bool AutoNotes { get; set; }
        public bool Pinned { get; set; }
        public int Seed { get; set; }

        public NoteData()
        {
            Id = Guid.NewGuid().ToString("N");
            Text = "";
            ColorKey = "yellow";
            X = 100;
            Y = 100;
            Width = 300;
            Height = 310;
            Tilt = 0;
            FontSize = 18;
            AutoNotes = false;
            Pinned = false;
            Seed = new Random().Next(1, 999999);
        }
    }

    public static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int GWL_STYLE = -16;
        public const int GWL_HWNDPARENT = -8;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static void AttachToDesktop(IntPtr hwnd)
        {
            // Hide from Alt+Tab and taskbar
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

            // Set Progman as the OWNER (GWL_HWNDPARENT = -8), NOT SetParent/WS_CHILD.
            // Owned layered WPF windows stay visible AND survive Win+D!
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                SetWindowLong(hwnd, GWL_HWNDPARENT, progman.ToInt32());
            }

            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    public struct PaperPalette
    {
        public Color Base;
        public Color Highlight;
        public Color Shadow;
        public Color Underside;
        public Color Ink;
    }

    public static class PaperTextureFactory
    {
        public static readonly Dictionary<string, PaperPalette> Palettes = new Dictionary<string, PaperPalette>
        {
            { "yellow",   new PaperPalette { Base = Color.FromRgb(248,227,108), Highlight = Color.FromRgb(255,244,162), Shadow = Color.FromRgb(220,194,68),  Underside = Color.FromRgb(210,184,60),  Ink = Color.FromRgb(38,35,30) } },
            { "pink",     new PaperPalette { Base = Color.FromRgb(246,196,210), Highlight = Color.FromRgb(254,222,232), Shadow = Color.FromRgb(218,162,178), Underside = Color.FromRgb(206,150,166), Ink = Color.FromRgb(43,32,36) } },
            { "blue",     new PaperPalette { Base = Color.FromRgb(194,222,242), Highlight = Color.FromRgb(222,240,252), Shadow = Color.FromRgb(160,192,218), Underside = Color.FromRgb(148,180,206), Ink = Color.FromRgb(30,39,46) } },
            { "mint",     new PaperPalette { Base = Color.FromRgb(198,232,204), Highlight = Color.FromRgb(224,246,228), Shadow = Color.FromRgb(164,202,172), Underside = Color.FromRgb(152,190,160), Ink = Color.FromRgb(30,42,33) } },
            { "lavender", new PaperPalette { Base = Color.FromRgb(220,206,240), Highlight = Color.FromRgb(238,228,252), Shadow = Color.FromRgb(188,172,212), Underside = Color.FromRgb(176,160,200), Ink = Color.FromRgb(37,32,45) } },
            { "peach",    new PaperPalette { Base = Color.FromRgb(248,210,178), Highlight = Color.FromRgb(255,230,206), Shadow = Color.FromRgb(220,178,144), Underside = Color.FromRgb(208,166,132), Ink = Color.FromRgb(45,35,28) } },
        };

        private static readonly Dictionary<string, WriteableBitmap> Cache = new Dictionary<string, WriteableBitmap>();

        public static PaperPalette GetPalette(string key)
        {
            if (key != null && Palettes.ContainsKey(key)) return Palettes[key];
            return Palettes["yellow"];
        }

        public static WriteableBitmap GetPaperBitmap(string colorKey, int seed)
        {
            string cacheKey = colorKey + "_" + (seed % 7);
            if (Cache.ContainsKey(cacheKey)) return Cache[cacheKey];

            var pal = GetPalette(colorKey);
            int size = 256;
            var bmp = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
            byte[] pixels = new byte[size * size * 4];
            var rand = new Random(seed);

            // Base matte paper + fine grain
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = (y * size + x) * 4;
                    double n = (rand.NextDouble() - 0.5) * 14.0;
                    // Subtle macro tonal variation
                    double wave = Math.Sin(x * 0.045 + seed) * Math.Cos(y * 0.04 + seed) * 5.0;
                    int r = Clamp(pal.Base.R + n + wave);
                    int g = Clamp(pal.Base.G + n + wave);
                    int b = Clamp(pal.Base.B + n + wave * 0.8);
                    pixels[idx] = (byte)b;
                    pixels[idx + 1] = (byte)g;
                    pixels[idx + 2] = (byte)r;
                    pixels[idx + 3] = 255;
                }
            }

            // Fine irregular paper fibres
            for (int i = 0; i < 420; i++)
            {
                double fx = rand.NextDouble() * size;
                double fy = rand.NextDouble() * size;
                double angle = rand.NextDouble() * Math.PI * 2;
                int len = 4 + rand.Next(9);
                bool light = rand.NextDouble() > 0.45;
                for (int s = 0; s < len; s++)
                {
                    int px = ((int)(fx + Math.Cos(angle) * s) % size + size) % size;
                    int py = ((int)(fy + Math.Sin(angle) * s) % size + size) % size;
                    int idx = (py * size + px) * 4;
                    int delta = light ? 8 : -9;
                    pixels[idx] = (byte)Clamp(pixels[idx] + delta);
                    pixels[idx + 1] = (byte)Clamp(pixels[idx + 1] + delta);
                    pixels[idx + 2] = (byte)Clamp(pixels[idx + 2] + delta);
                }
            }

            bmp.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
            bmp.Freeze();
            Cache[cacheKey] = bmp;
            return bmp;
        }

        private static int Clamp(double v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (int)v;
        }
    }

    public class NoteWindow : Window
    {
        private readonly NoteData _data;
        private readonly Action _onSave;
        private readonly Action<NoteData> _onCreateNew;
        private readonly Action<NoteWindow> _onDelete;

        private Grid _outer;
        private System.Windows.Shapes.Path _shadowShape;
        private System.Windows.Shapes.Path _contactShape;
        private System.Windows.Shapes.Path _paperPath;
        private System.Windows.Shapes.Path _lightingPath;
        private System.Windows.Shapes.Path _foldFlap;
        private System.Windows.Shapes.Path _foldShadow;
        private Border _topBar;
        private Border _resizeGrip;
        private Grid _toolbar;
        private Grid _rootGrid;
        private TextBox _editor;
        private RotateTransform _rotate;
        private bool _isEditing = false;
        private bool _isRotating = false;
        private double _rotStartAngle = 0;
        private double _rotStartTilt = 0;
        private bool _isDragging = false;
        private Point _dragStartScreen;
        private double _dragStartLeft;
        private double _dragStartTop;
        private bool _isResizing = false;
        private Point _resizeStartScreen;
        private double _resizeStartW;
        private double _resizeStartH;
        private System.Windows.Threading.DispatcherTimer _saveTimer;

        public NoteWindow(NoteData data, Action onSave, Action<NoteData> onCreateNew, Action<NoteWindow> onDelete)
        {
            _data = data;
            _onSave = onSave;
            _onCreateNew = onCreateNew;
            _onDelete = onDelete;

            Title = "Sticky Note";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            double paperW = Math.Max(180, _data.Width);
            double paperH = Math.Max(180, _data.Height);
            double diag = Math.Ceiling(Math.Sqrt(paperW * paperW + paperH * paperH)) + 44;
            Left = _data.X;
            Top = _data.Y;
            Width = diag;
            Height = diag;

            _saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); _onSave(); };

            BuildUI();
            ApplyColor(_data.ColorKey);
            ApplyTilt(_data.Tilt);

            SourceInitialized += (s, e) =>
            {
                var helper = new WindowInteropHelper(this);
                NativeMethods.AttachToDesktop(helper.Handle);
                var source = HwndSource.FromHwnd(helper.Handle);
                if (source != null) source.AddHook(WndProc);
            };

            PreviewKeyDown += (s, e) =>
            {
                if (_isEditing && e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    e.Handled = true;
                    Left = SystemParameters.WorkArea.Width - Width - 20;
                    Top = 40;
                    _data.X = Left;
                    _data.Y = Top;
                    _onSave();
                }
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING)
            {
                var pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
            return IntPtr.Zero;
        }

        private Geometry BuildOrganicPaperGeometry(double w, double h, double peel)
        {
            var g = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(2, 0), IsClosed = true, IsFilled = true };
            // Top edge: pressed flat against the wall
            fig.Segments.Add(new LineSegment(new Point(w - 2, 1), true));
            // Right edge: flares/bows very slightly outward toward bottom peel
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w + 1.5, (h - peel) * 0.55),
                new Point(w + 0.5, h - peel),
                true));
            // Smooth curved bottom-right peeled corner
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.35, h - peel * 0.35),
                new Point(w - peel, h - 1),
                true));
            // Bottom edge: gentle natural wave/lift
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point((w - peel) * 0.48, h + 2.5),
                new Point(0, h - 2),
                true));
            // Left edge: very slight organic bow
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(-1.2, h * 0.52),
                new Point(2, 0),
                true));
            g.Figures.Add(fig);
            return g;
        }

        private Geometry BuildFoldFlapGeometry(double w, double h, double peel)
        {
            var g = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(w + 0.5, h - peel), IsClosed = true, IsFilled = true };
            // Outer curved bend of the lifted paper corner
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.35, h - peel * 0.35),
                new Point(w - peel, h - 1),
                true));
            // Inner curled underside tip
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.72, h - peel * 0.52),
                new Point(w - peel * 0.78, h - peel * 0.78),
                true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.5, h - peel * 0.72),
                new Point(w + 0.5, h - peel),
                true));
            g.Figures.Add(fig);
            return g;
        }

        private Geometry BuildFoldShadowGeometry(double w, double h, double peel)
        {
            var g = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(w + 1, h - peel + 2), IsClosed = true, IsFilled = true };
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.2, h - peel * 0.15),
                new Point(w - peel + 2, h + 2),
                true));
            fig.Segments.Add(new QuadraticBezierSegment(
                new Point(w - peel * 0.7, h - peel * 0.75),
                new Point(w + 1, h - peel + 2),
                true));
            g.Figures.Add(fig);
            return g;
        }

        private void UpdatePaperGeometry()
        {
            double paperW = Math.Max(180, _data.Width);
            double paperH = Math.Max(180, _data.Height);
            double diag = Math.Ceiling(Math.Sqrt(paperW * paperW + paperH * paperH)) + 44;
            double peel = Math.Min(34, Math.Max(22, Math.Min(paperW, paperH) * 0.11));

            Width = diag;
            Height = diag;
            _outer.Width = paperW;
            _outer.Height = paperH;

            var paperGeom = BuildOrganicPaperGeometry(paperW, paperH, peel);
            _shadowShape.Data = paperGeom;
            _contactShape.Data = paperGeom;
            _paperPath.Data = paperGeom;
            _lightingPath.Data = paperGeom;
            _foldShadow.Data = BuildFoldShadowGeometry(paperW, paperH, peel);
            _foldFlap.Data = BuildFoldFlapGeometry(paperW, paperH, peel);
            AutoFitFontSize();
        }

        public void SetEditMode(bool editing)
        {
            _isEditing = editing;
            _toolbar.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            _resizeGrip.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            _topBar.Cursor = editing ? Cursors.SizeAll : Cursors.Arrow;
            _editor.IsReadOnly = !editing;
            _editor.IsHitTestVisible = editing;
            _editor.Focusable = editing;
            _editor.Cursor = editing ? Cursors.IBeam : Cursors.Arrow;
            if (editing)
            {
                Activate();
                _editor.Focus();
            }
        }

        private void BuildUI()
        {
            double paperW = Math.Max(180, _data.Width);
            double paperH = Math.Max(180, _data.Height);
            double peel = Math.Min(34, Math.Max(22, Math.Min(paperW, paperH) * 0.11));

            _rotate = new RotateTransform(_data.Tilt);
            _outer = new Grid
            {
                Width = paperW,
                Height = paperH,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = _rotate,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            var paperGeom = BuildOrganicPaperGeometry(paperW, paperH, peel);

            // Soft natural shadow underneath the bowed paper
            _shadowShape = new System.Windows.Shapes.Path
            {
                Data = paperGeom,
                Fill = new SolidColorBrush(Color.FromArgb(85, 0, 0, 0)),
                Margin = new Thickness(1, 5, -1, -5),
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = 14 }
            };
            _outer.Children.Add(_shadowShape);

            // Tighter contact shadow near glued top
            _contactShape = new System.Windows.Shapes.Path
            {
                Data = paperGeom,
                Fill = new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)),
                Margin = new Thickness(0, 2, 0, -2),
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = 4 }
            };
            _outer.Children.Add(_contactShape);

            // Main organic fibrous paper surface
            _paperPath = new System.Windows.Shapes.Path
            {
                Data = paperGeom,
                Stroke = new SolidColorBrush(Color.FromArgb(42, 0, 0, 0)),
                StrokeThickness = 0.8
            };
            _outer.Children.Add(_paperPath);

            // Diffused indoor lighting + adhesive top band curvature
            var lightBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0.9, 1.0),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(42, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(14, 0, 0, 0), 0.11),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.25),
                    new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.65),
                    new GradientStop(Color.FromArgb(30, 0, 0, 0), 1.0)
                }
            };
            _lightingPath = new System.Windows.Shapes.Path
            {
                Data = paperGeom,
                Fill = lightBrush,
                IsHitTestVisible = false
            };
            _outer.Children.Add(_lightingPath);

            // Subtle shadow beneath lifted bottom-right corner
            _foldShadow = new System.Windows.Shapes.Path
            {
                Data = BuildFoldShadowGeometry(paperW, paperH, peel),
                Fill = new SolidColorBrush(Color.FromArgb(65, 0, 0, 0)),
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = 5 }
            };
            _outer.Children.Add(_foldShadow);

            // Realistic curved folded corner flap
            _foldFlap = new System.Windows.Shapes.Path
            {
                Data = BuildFoldFlapGeometry(paperW, paperH, peel),
                Stroke = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0)),
                StrokeThickness = 0.6,
                IsHitTestVisible = false
            };
            _outer.Children.Add(_foldFlap);

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top drag strip + toolbar (only visible in edit mode)
            _topBar = new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow
            };
            _topBar.MouseLeftButtonDown += (s, e) =>
            {
                if (_isEditing && e.ButtonState == MouseButtonState.Pressed)
                {
                    _isDragging = true;
                    _dragStartScreen = PointToScreen(e.GetPosition(this));
                    _dragStartLeft = Left;
                    _dragStartTop = Top;
                    _topBar.CaptureMouse();
                }
            };
            _topBar.MouseMove += (s, e) =>
            {
                if (!_isDragging) return;
                Point cur = PointToScreen(e.GetPosition(this));
                Left = _dragStartLeft + (cur.X - _dragStartScreen.X);
                Top = _dragStartTop + (cur.Y - _dragStartScreen.Y);
            };
            _topBar.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isDragging) return;
                _isDragging = false;
                _topBar.ReleaseMouseCapture();
                _data.X = Left;
                _data.Y = Top;
                _onSave();
            };

            _toolbar = new Grid
            {
                Margin = new Thickness(6, 2, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftBtns = new StackPanel { Orientation = Orientation.Horizontal };
            leftBtns.Children.Add(MakeBtn("+", "New Note", () => _onCreateNew(_data)));
            Grid.SetColumn(leftBtns, 0);
            _toolbar.Children.Add(leftBtns);

            var colorDots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var key in new[] { "yellow", "pink", "blue", "mint", "lavender", "peach" })
            {
                string ck = key;
                var pal = PaperTextureFactory.GetPalette(ck);
                var dot = new Ellipse
                {
                    Width = 13,
                    Height = 13,
                    Fill = new SolidColorBrush(pal.Base),
                    Stroke = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)),
                    StrokeThickness = 1,
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = ck
                };
                dot.MouseLeftButtonDown += (s, e) => { e.Handled = true; ApplyColor(ck); _onSave(); };
                colorDots.Children.Add(dot);
            }
            Grid.SetColumn(colorDots, 1);
            _toolbar.Children.Add(colorDots);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            // Single drag-to-rotate handle
            var rotHandle = new Border
            {
                Width = 20,
                Height = 20,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Hold & drag to rotate",
                Child = new TextBlock
                {
                    Text = "↻",
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(40, 36, 30)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            rotHandle.MouseLeftButtonDown += (s, e) =>
            {
                if (!_isEditing) return;
                e.Handled = true;
                _isRotating = true;
                _rotStartAngle = PointToScreen(e.GetPosition(this)).X;
                _rotStartTilt = _data.Tilt;
                rotHandle.CaptureMouse();
            };
            rotHandle.MouseMove += (s, e) =>
            {
                if (!_isRotating) return;
                double curX = PointToScreen(e.GetPosition(this)).X;
                double deltaX = curX - _rotStartAngle;
                ApplyTilt(_rotStartTilt + deltaX * 0.35);
            };
            rotHandle.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isRotating) return;
                _isRotating = false;
                rotHandle.ReleaseMouseCapture();
                _onSave();
            };
            rightBtns.Children.Add(rotHandle);

            // Pin button (locks this note's text permanently so Auto Notes won't replace it)
            Button pinBtn = null;
            pinBtn = MakeBtn("📌", "Pin text (prevent auto-change)", () =>
            {
                _data.Pinned = !_data.Pinned;
                pinBtn.Opacity = _data.Pinned ? 1.0 : 0.45;
                pinBtn.Background = _data.Pinned
                    ? new SolidColorBrush(Color.FromArgb(45, 0, 0, 0))
                    : Brushes.Transparent;
                _onSave();
            });
            pinBtn.FontFamily = new FontFamily("Segoe UI Emoji");
            pinBtn.FontSize = 11;
            pinBtn.Opacity = _data.Pinned ? 1.0 : 0.45;
            pinBtn.Background = _data.Pinned
                ? new SolidColorBrush(Color.FromArgb(45, 0, 0, 0))
                : Brushes.Transparent;
            rightBtns.Children.Add(pinBtn);

            // Save button (saves changes and locks note back onto desktop)
            rightBtns.Children.Add(MakeBtn("✓", "Save & Lock", () =>
            {
                _data.Text = _editor.Text;
                _data.X = Left;
                _data.Y = Top;
                _onSave();
                SetEditMode(false);
            }));

            rightBtns.Children.Add(MakeBtn("×", "Close Note", () => _onDelete(this)));
            Grid.SetColumn(rightBtns, 2);
            _toolbar.Children.Add(rightBtns);

            _topBar.Child = _toolbar;
            Grid.SetRow(_topBar, 0);
            _rootGrid.Children.Add(_topBar);

            // Handwritten editor (supports Ctrl + Mouse Wheel font sizing in edit mode)
            _editor = new TextBox
            {
                Text = _data.Text ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 10, 16, 22),
                FontFamily = new FontFamily("Segoe Print, Segoe UI Emoji, Comic Sans MS"),
                FontSize = _data.FontSize > 8 ? _data.FontSize : 18,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden
            };
            _editor.Loaded += (s, e) => AutoFitFontSize();
            _editor.TextChanged += (s, e) =>
            {
                _data.Text = _editor.Text;
                _saveTimer.Stop();
                _saveTimer.Start();
            };
            _editor.PreviewMouseWheel += (s, e) =>
            {
                if (_isEditing && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    e.Handled = true;
                    double delta = e.Delta > 0 ? 1.5 : -1.5;
                    double newSize = Math.Max(10, Math.Min(48, _editor.FontSize + delta));
                    _editor.FontSize = newSize;
                    _data.FontSize = newSize;
                    _onSave();
                }
            };
            Grid.SetRow(_editor, 1);
            _rootGrid.Children.Add(_editor);

            // Bottom-right resize grip (only visible in edit mode)
            _resizeGrip = new Border
            {
                Width = 18,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Cursor = Cursors.SizeNWSE,
                ToolTip = "Drag to resize",
                Visibility = Visibility.Collapsed,
                Child = new TextBlock
                {
                    Text = "◢",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromArgb(110, 40, 36, 30)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom
                }
            };
            _resizeGrip.MouseLeftButtonDown += (s, e) =>
            {
                if (!_isEditing) return;
                e.Handled = true;
                _isResizing = true;
                _resizeStartScreen = PointToScreen(e.GetPosition(this));
                _resizeStartW = _data.Width;
                _resizeStartH = _data.Height;
                _resizeGrip.CaptureMouse();
            };
            _resizeGrip.MouseMove += (s, e) =>
            {
                if (!_isResizing) return;
                Point cur = PointToScreen(e.GetPosition(this));
                _data.Width = Math.Max(180, _resizeStartW + (cur.X - _resizeStartScreen.X));
                _data.Height = Math.Max(180, _resizeStartH + (cur.Y - _resizeStartScreen.Y));
                UpdatePaperGeometry();
            };
            _resizeGrip.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isResizing) return;
                _isResizing = false;
                _resizeGrip.ReleaseMouseCapture();
                _onSave();
            };
            Grid.SetRow(_resizeGrip, 1);
            _rootGrid.Children.Add(_resizeGrip);

            _outer.Children.Add(_rootGrid);
            Content = _outer;

            // Default: rigid and uneditable until selected from Tray -> Edit
            SetEditMode(false);
        }

        private Button MakeBtn(string text, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Width = 20,
                Height = 20,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(40, 36, 30)),
                FontSize = 13,
                Cursor = Cursors.Hand,
                Padding = new Thickness(0)
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private void ApplyColor(string colorKey)
        {
            _data.ColorKey = colorKey;
            var pal = PaperTextureFactory.GetPalette(colorKey);
            var bmp = PaperTextureFactory.GetPaperBitmap(colorKey, _data.Seed);
            _paperPath.Fill = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            _editor.Foreground = new SolidColorBrush(pal.Ink);
            var foldBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(pal.Underside, 0.0),
                    new GradientStop(pal.Highlight, 0.52),
                    new GradientStop(pal.Shadow, 1.0)
                }
            };
            _foldFlap.Fill = foldBrush;
        }

        private void ApplyTilt(double deg)
        {
            _data.Tilt = Math.Round(deg, 2);
            _rotate.Angle = _data.Tilt;
        }

        private void AutoFitFontSize()
        {
            if (_editor == null) return;
            string text = _editor.Text ?? "";
            double targetSize = _data.FontSize > 8 ? _data.FontSize : 18;
            if (text.Length == 0)
            {
                _editor.FontSize = targetSize;
                return;
            }

            double maxW = Math.Max(100, _data.Width - 40);
            double maxH = Math.Max(100, _data.Height - 70);
            var typeface = new Typeface(_editor.FontFamily, _editor.FontStyle, _editor.FontWeight, _editor.FontStretch);

            double size = targetSize;
            while (size > 10)
            {
                var ft = new FormattedText(
                    text,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    size,
                    Brushes.Black)
                {
                    MaxTextWidth = maxW,
                    Trimming = TextTrimming.None
                };

                if (ft.Height <= maxH) break;
                size -= 1.0;
            }

            _editor.FontSize = Math.Max(10, size);
        }

        public void ApplyAutoText(string text)
        {
            if (_isEditing || _data.Pinned) return;
            _data.Text = text;
            _editor.Text = text;
            _saveTimer.Stop();
            AutoFitFontSize();
        }

        public NoteData Data { get { return _data; } }
    }

    public static class AutoNoteLibrary
    {
        private static readonly string UsedFile = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StickyNotesNative", "used_quotes.txt");

        private static readonly string[] Quotes = new string[]
        {
            "Stop trading your future for five seconds of cheap dopamine.",
            "Every time you give in, you vote for the weakest version of yourself.",
            "You said 'last time' last time. Prove it right now or stop lying to yourself.",
            "Boredom is not an emergency. Sit with it.",
            "Five minutes of impulse. Hours of regret. Do the math.",
            "Discipline is doing what you swore you'd do long after the urge starts screaming.",
            "You don't need motivation. You need a backbone.",
            "A pixel on a screen should not be able to command your hands.",
            "Real relief comes from walking away, not starting over at Day 0.",
            "Your standards are whatever you tolerate when nobody is watching.",
            "Don't let your lowest impulse keep rewriting your character.",
            "You know the exact feeling waiting for you two minutes after. Refuse it.",
            "Every urge peaks and dies. You only lose if you negotiate with it.",
            "Stop financing short-term numbness with long-term self-respect.",
            "Lock the phone down. Stand up. Leave the room. Now.",
            "Excuses are just relapse dressed up in polite language.",
            "Who runs this mind—you, or a craving that lasts ten minutes?",
            "You didn't come this far just to cave over a quiet evening.",
            "Comfort is a cage when it keeps you repeating the same mistake.",
            "Do the hard thing now so you don't hate the easy choice later.",
            "Your brain is lying about how good it'll feel. Remember the crash.",
            "One 'quick peek' is never one peek. Cut it at the root.",
            "Self-respect is built in private, one refused urge at a time.",
            "Put the energy into something that actually makes you proud tomorrow.",
            "If it always leaves you emptier than before, it's not a reward—it's a trap.",
            "Stop negotiating with a habit that has never once made your life better.",
            "Day 0 feels the same every single time. You don't need another reminder.",
            "You want a stronger life? Start by winning the battle in this chair.",
            "An urge is just noise. You don't have to answer every knock at the door.",
            "Trade the easy exit for a clear head tonight.",
            "Kill the loophole before the loophole kills your streak.",
            "Nobody is coming to snatch the phone out of your hand. Be your own guard.",
            "You can beat this urge in 15 minutes—or spend the next 24 hours wishing you had.",
            "Weak moments don't have to become weak decisions.",
            "Ask yourself: will the man I want to be proud of do this right now?",
            "Cheap pleasure always collects full price in focus, drive, and pride.",
            "Don't celebrate wanting to change. Prove it when the urge hits.",
            "A habit breaks the day you stop rewarding it.",
            "Get off the screen. Drink water. Do twenty pushups. Reset.",
            "Your future self is watching what you choose in the next 60 seconds.",
            "Silence the excuse. Close the tab. Walk away.",
            "You don't actually want it—you just want to avoid feeling restless.",
            "Stop resetting the clock because you didn't want to feel uncomfortable for ten minutes.",
            "Real freedom is being able to say no to yourself and mean it.",
            "Don't let boredom make a fool out of your discipline.",
            "Every time you resist, the chain gets thinner. Keep pulling.",
            "Temporary urges don't deserve permanent control over your habits.",
            "Look past the impulse to the empty silence after. Skip it completely.",
            "Strength isn't loud. It's closing the screen and going back to work.",
            "You're not powerless—you're just used to saying yes too fast.",
            "Hold the line right now. Tomorrow morning you will be grateful you did.",
            "Don't betray a week of effort for a moment you'll forget by noon.",
            "If you always quit when it gets hard, you'll never find out who you are.",
            "The urge will pass whether you obey it or not. Let it pass without obeying.",
            "Stop letting pixels steal your time, your edge, and your sleep.",
            "Discipline hurts for minutes. Giving in lingers for days.",
            "Make your next decision one you'd be willing to say out loud.",
            "No negotiations. No 'just once.' Walk away right now.",
            "You know the script by heart. Change the ending this time.",
            "Control your inputs and you control your mind. Shut it down."
        };

        private static readonly string QuotesFile = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StickyNotesNative", "auto_notes.txt");

        private static readonly List<string> DynamicQuotes = new List<string>();
        private static readonly HashSet<int> Used = new HashSet<int>();
        private static readonly Random Rng = new Random();
        private static bool _loaded = false;

        private static string[] GetActiveQuotes()
        {
            if (DynamicQuotes.Count > 0) return DynamicQuotes.ToArray();
            return Quotes;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (File.Exists(QuotesFile))
                {
                    foreach (var line in File.ReadAllLines(QuotesFile))
                    {
                        var trimmed = line.Trim();
                        if (trimmed.Length > 0) DynamicQuotes.Add(trimmed);
                    }
                }
            }
            catch { }
            try
            {
                if (File.Exists(UsedFile))
                {
                    int max = GetActiveQuotes().Length;
                    foreach (var line in File.ReadAllLines(UsedFile))
                    {
                        int idx;
                        if (int.TryParse(line.Trim(), out idx) && idx >= 0 && idx < max)
                        {
                            Used.Add(idx);
                        }
                    }
                }
            }
            catch { }
        }

        private static void SaveUsed()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(UsedFile));
                var lines = new List<string>();
                foreach (var idx in Used) lines.Add(idx.ToString());
                File.WriteAllLines(UsedFile, lines.ToArray());
            }
            catch { }
        }

        public static string NextQuote()
        {
            EnsureLoaded();
            var pool = GetActiveQuotes();
            if (Used.Count >= pool.Length)
            {
                Used.Clear();
            }

            var remaining = new List<int>();
            for (int i = 0; i < pool.Length; i++)
            {
                if (!Used.Contains(i)) remaining.Add(i);
            }

            int pick = remaining[Rng.Next(remaining.Count)];
            Used.Add(pick);
            SaveUsed();
            return pool[pick];
        }
    }

    public class Program
    {
        private static readonly string DataDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StickyNotesNative");
        private static readonly string DataFile = System.IO.Path.Combine(DataDir, "notes.xml");
        private static List<NoteData> _notes = new List<NoteData>();
        private static List<NoteWindow> _windows = new List<NoteWindow>();
        private static Application _app;

        [STAThread]
        public static void Main()
        {
            _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            LoadNotes();

            var tray = new WinForms.NotifyIcon
            {
                Icon = Drawing.Icon.ExtractAssociatedIcon(WinForms.Application.ExecutablePath) ?? Drawing.SystemIcons.Application,
                Text = "Sticky Notes (Native)",
                Visible = true
            };
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("New Sticky Note", null, (s, e) => _app.Dispatcher.Invoke(() => CreateNote(null)));

            var editMenu = new WinForms.ToolStripMenuItem("Edit");
            editMenu.DropDownOpening += (s, e) =>
            {
                editMenu.DropDownItems.Clear();
                for (int i = 0; i < _windows.Count; i++)
                {
                    var targetWin = _windows[i];
                    var label = !string.IsNullOrWhiteSpace(targetWin.Data.Name)
                        ? targetWin.Data.Name
                        : "Sticky Note " + (i + 1);
                    var item = new WinForms.ToolStripMenuItem(label);
                    item.Checked = targetWin.Data.AutoNotes;
                    item.MouseDown += (s2, e2) =>
                    {
                        if (e2.Button == WinForms.MouseButtons.Right)
                        {
                            var pos = WinForms.Cursor.Position;
                            menu.Close();
                            ShowNoteOptionsMenu(targetWin, label, pos);
                        }
                        else if (e2.Button == WinForms.MouseButtons.Left)
                        {
                            menu.Close();
                            _app.Dispatcher.Invoke(() => targetWin.SetEditMode(true));
                        }
                    };
                    editMenu.DropDownItems.Add(item);
                }
                if (_windows.Count == 0)
                {
                    var emptyItem = new WinForms.ToolStripMenuItem("(No notes)") { Enabled = false };
                    editMenu.DropDownItems.Add(emptyItem);
                }
            };
            menu.Items.Add(editMenu);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) => { tray.Visible = false; _app.Shutdown(); });
            tray.ContextMenuStrip = menu;

            foreach (var n in _notes) OpenWindow(n);

            // Auto-notes timer: rotates enabled notes every 15 minutes with non-repeating lines
            var autoTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(15)
            };
            autoTimer.Tick += (s, e) =>
            {
                bool changed = false;
                foreach (var w in _windows)
                {
                    if (w.Data.AutoNotes && !w.Data.Pinned)
                    {
                        w.ApplyAutoText(AutoNoteLibrary.NextQuote());
                        changed = true;
                    }
                }
                if (changed) SaveNotes();
            };
            autoTimer.Start();

            _app.Run();
        }

        private static void ShowNoteOptionsMenu(NoteWindow targetWin, string label, Drawing.Point screenPos)
        {
            var opts = new WinForms.ContextMenuStrip();
            opts.Items.Add("Rename", null, (s, e) =>
                _app.Dispatcher.Invoke(() => PromptRename(targetWin, label)));

            var autoItem = new WinForms.ToolStripMenuItem("Auto Notes")
            {
                Checked = targetWin.Data.AutoNotes
            };
            autoItem.Click += (s, e) =>
                _app.Dispatcher.Invoke(() =>
                {
                    targetWin.Data.AutoNotes = !targetWin.Data.AutoNotes;
                    if (targetWin.Data.AutoNotes)
                    {
                        targetWin.ApplyAutoText(AutoNoteLibrary.NextQuote());
                    }
                    SaveNotes();
                });
            opts.Items.Add(autoItem);
            opts.Show(screenPos);
        }

        private static void PromptRename(NoteWindow win, string currentName)
        {
            var dlg = new Window
            {
                Title = "Rename Sticky Note",
                Width = 280,
                Height = 125,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                Topmost = true
            };
            var stack = new StackPanel { Margin = new Thickness(12) };
            var tb = new TextBox { Text = currentName, Margin = new Thickness(0, 0, 0, 10) };
            tb.SelectAll();
            var ok = new Button { Content = "Save", Width = 70, HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
            ok.Click += (s, e) =>
            {
                win.Data.Name = tb.Text.Trim();
                SaveNotes();
                dlg.Close();
            };
            stack.Children.Add(tb);
            stack.Children.Add(ok);
            dlg.Content = stack;
            dlg.Loaded += (s, e) => tb.Focus();
            dlg.ShowDialog();
        }

        private static void OpenWindow(NoteData data, bool startInEditMode = false)
        {
            var win = new NoteWindow(data, SaveNotes, CreateNote, DeleteNote);
            _windows.Add(win);
            win.Show();
            if (startInEditMode) win.SetEditMode(true);
        }

        private static void CreateNote(NoteData from)
        {
            var n = new NoteData
            {
                X = from != null ? from.X + 30 : SystemParameters.WorkArea.Width - 360,
                Y = from != null ? from.Y + 30 : 80,
                ColorKey = from != null ? from.ColorKey : "yellow",
                Tilt = (new Random().NextDouble() - 0.5) * 3.0
            };
            _notes.Add(n);
            SaveNotes();
            OpenWindow(n, true);
        }

        private static void DeleteNote(NoteWindow win)
        {
            _notes.Remove(win.Data);
            _windows.Remove(win);
            SaveNotes();
            win.Close();
        }

        private static void LoadNotes()
        {
            try
            {
                if (File.Exists(DataFile))
                {
                    var ser = new XmlSerializer(typeof(List<NoteData>));
                    using (var fs = File.OpenRead(DataFile))
                    {
                        var loaded = ser.Deserialize(fs) as List<NoteData>;
                        if (loaded != null && loaded.Count > 0)
                        {
                            _notes = loaded;
                            return;
                        }
                    }
                }
            }
            catch { }

            _notes = new List<NoteData>
            {
                new NoteData
                {
                    Text = "Write something...",
                    ColorKey = "yellow",
                    X = SystemParameters.WorkArea.Width - 360,
                    Y = 80,
                    Tilt = -1.2
                }
            };
            SaveNotes();
        }

        private static void SaveNotes()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var ser = new XmlSerializer(typeof(List<NoteData>));
                using (var fs = File.Create(DataFile))
                {
                    ser.Serialize(fs, _notes);
                }
            }
            catch { }
        }
    }
}
