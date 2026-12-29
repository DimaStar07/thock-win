using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ThockWin.UI
{
    /// <summary>
    /// Win32 dark-mode helpers: ask DWM for a dark title bar and uxtheme for dark scrollbars
    /// (Windows 10 1809+ / Windows 11). Silently no-ops on older builds.
    /// </summary>
    internal static class NativeTheme
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;

        public static void EnableDark(Form form)
        {
            try
            {
                if (form == null || !form.IsHandleCreated) return;
                int on = 1;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
                try { SetWindowTheme(form.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        public static void DarkenScrollbars(Control c)
        {
            try
            {
                if (c == null || !c.IsHandleCreated) return;
                SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
            catch (Exception) { }
        }
    }

    /// <summary>Owner-drawn checkbox that actually looks right on a dark background.</summary>
    public sealed class DarkCheckBox : CheckBox
    {
        public DarkCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font;
            Cursor = Cursors.Hand;
            AutoSize = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int box = 16;
            int top = (Height - box) / 2;
            var r = new Rectangle(2, top, box, box);
            using (var path = Theme.RoundedRect(r, 3))
            {
                using var fill = new SolidBrush(Checked ? Theme.Accent : Theme.Card);
                g.FillPath(fill, path);
                if (!Checked)
                {
                    using var pen = new Pen(Theme.Border, 1.2f);
                    g.DrawPath(pen, path);
                }
            }
            if (Checked)
            {
                using var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, new[]
                {
                    new PointF(r.Left + 3.5f, r.Top + 8f),
                    new PointF(r.Left + 6.5f, r.Top + 11.5f),
                    new PointF(r.Left + 12.5f, r.Top + 4.5f),
                });
            }
            var textRect = new Rectangle(box + 8, 0, Math.Max(0, Width - box - 8), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            ForeColor = Color.White;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            ForeColor = Theme.Text;
            Invalidate();
        }
    }

    /// <summary>Owner-drawn horizontal slider (replaces the bright native TrackBar on dark UI).</summary>
    public sealed class DarkSlider : Control
    {
        private int _min = 0, _max = 100, _value = 0;
        private bool _dragging;
        private const int ThumbRadius = 7;
        private const int TrackHeight = 4;

        public event EventHandler Scroll;

        public DarkSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            Height = 28;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Minimum
        {
            get => _min;
            set { _min = value; if (_max < _min) _max = _min; ClampValue(); Invalidate(); }
        }

        public int Maximum
        {
            get => _max;
            set { _max = value; if (_max < _min) _min = _max; ClampValue(); Invalidate(); }
        }

        public int Value
        {
            get => _value;
            set
            {
                int v = Math.Max(_min, Math.Min(_max, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
                Scroll?.Invoke(this, EventArgs.Empty);
            }
        }

        private void ClampValue()
        {
            if (_value < _min) _value = _min;
            if (_value > _max) _value = _max;
        }

        private float ValueToX(int v)
        {
            float pad = ThumbRadius + 1;
            float w = Math.Max(1f, Width - pad * 2);
            float t = _max == _min ? 0f : (v - _min) / (float)(_max - _min);
            return pad + t * w;
        }

        private void SetFromMouse(int x)
        {
            float pad = ThumbRadius + 1;
            float w = Math.Max(1f, Width - pad * 2);
            float t = Math.Max(0f, Math.Min(1f, (x - pad) / w));
            int v = (int)Math.Round(_min + t * (_max - _min));
            if (v != _value) Value = v;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left) { _dragging = true; SetFromMouse(e.X); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) SetFromMouse(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Value = _value + (e.Delta > 0 ? 1 : -1);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value = _value - 1;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value = _value + 1;
            else if (e.KeyCode == Keys.Home) Value = _min;
            else if (e.KeyCode == Keys.End) Value = _max;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int cy = Height / 2;
            float x = ValueToX(_value);
            // track
            using (var track = new SolidBrush(Theme.Card))
                g.FillRectangle(track, ThumbRadius, cy - TrackHeight / 2f, Width - ThumbRadius * 2, TrackHeight);
            // filled portion
            using (var fill = new SolidBrush(Theme.Accent))
            {
                float fillW = Math.Max(0, x - ThumbRadius);
                if (fillW > 0) g.FillRectangle(fill, ThumbRadius, cy - TrackHeight / 2f, fillW, TrackHeight);
            }
            // thumb
            using (var thumb = new SolidBrush(Focused ? Color.FromArgb(126, 158, 255) : Theme.Accent))
                g.FillEllipse(thumb, x - ThumbRadius, cy - ThumbRadius, ThumbRadius * 2, ThumbRadius * 2);
            using (var ring = new SolidBrush(Theme.Bg))
                g.FillEllipse(ring, x - 3, cy - 3, 6, 6);
        }
    }

    /// <summary>Panel with dark scrollbars (AutoScroll lists).</summary>
    public sealed class DarkPanel : Panel
    {
        public DarkPanel()
        {
            DoubleBuffered = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeTheme.DarkenScrollbars(this);
        }
    }

    /// <summary>
    /// Fully owner-drawn dropdown list (replacement for the native ComboBox whose arrow
    /// button stays light even with owner-draw). Same small API surface: Items, AddRange,
    /// SelectedIndex, SelectedIndexChanged; click opens a dark ContextMenuStrip.
    /// </summary>
    public sealed class DarkSelect : Control
    {
        private readonly List<string> _items = new List<string>();
        private int _selectedIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public IReadOnlyList<string> Items => _items;
        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                int v = value < -1 ? -1 : (value >= _items.Count ? _items.Count - 1 : value);
                if (v == _selectedIndex) return;
                _selectedIndex = v;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public string SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

        public DarkSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Font = Theme.Font;
            Height = 28;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public void AddRange(object[] items)
        {
            if (items == null) return;
            foreach (var o in items) _items.Add(o?.ToString() ?? "");
            Invalidate();
        }

        public void Clear()
        {
            _items.Clear();
            _selectedIndex = -1;
            Invalidate();
        }

        private void OpenMenu()
        {
            var menu = new ContextMenuStrip
            {
                BackColor = Theme.Panel,
                ForeColor = Theme.Text,
                Font = Theme.Font,
                ShowImageMargin = false,
                Renderer = new DarkMenuRenderer(),
                Padding = new Padding(2),
            };
            for (int i = 0; i < _items.Count; i++)
            {
                int idx = i;
                var item = new ToolStripMenuItem(_items[i]) { ForeColor = Theme.Text, BackColor = Theme.Panel, Checked = i == _selectedIndex, Padding = new Padding(2) };
                item.Click += (s, e) => SelectedIndex = idx;
                menu.Items.Add(item);
            }
            menu.Closed += (s, e) => BeginInvoke(new Action(() => menu.Dispose()));
            menu.Show(this, new Point(0, Height + 2));
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            OpenMenu();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down) SelectedIndex = Math.Min(_items.Count - 1, _selectedIndex + 1);
            else if (e.KeyCode == Keys.Up) SelectedIndex = Math.Max(0, _selectedIndex - 1);
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OpenMenu();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Card)) g.FillRectangle(bg, ClientRectangle);
            using (var pen = new Pen(Theme.Border, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            string text = SelectedItem ?? "";
            var tr = new Rectangle(8, 0, Math.Max(0, Width - 30), Height);
            TextRenderer.DrawText(g, text, Font, tr, Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            // chevron
            int cx = Width - 15, cy = Height / 2;
            using var chev = new SolidBrush(Theme.Muted);
            g.FillPolygon(chev, new[]
            {
                new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3)
            });
        }
    }

    /// <summary>Dark renderer for ContextMenuStrip (tray menu, dropdown lists).</summary>
    public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            bool hot = e.Item.Selected && e.Item.Enabled;
            using (var b = new SolidBrush(hot ? Theme.CardHover : Theme.Panel))
                e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // simple accent square for checked items instead of the default glyph
            var r = new Rectangle(e.ImageRectangle.Left - 2, e.ImageRectangle.Top, 14, 14);
            using var bg = new SolidBrush(Theme.Accent);
            e.Graphics.FillRectangle(bg, r);
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            public override Color MenuItemSelected => Theme.CardHover;
            public override Color MenuItemSelectedGradientBegin => Theme.CardHover;
            public override Color MenuItemSelectedGradientEnd => Theme.CardHover;
            public override Color MenuItemBorder => Theme.Accent;
            public override Color MenuBorder => Theme.Border;
            public override Color ToolStripDropDownBackground => Theme.Panel;
            public override Color ImageMarginGradientBegin => Theme.Panel;
            public override Color ImageMarginGradientMiddle => Theme.Panel;
            public override Color ImageMarginGradientEnd => Theme.Panel;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Border;
        }
    }
}
