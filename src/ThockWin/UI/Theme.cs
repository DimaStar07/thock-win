using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ThockWin.UI
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(18, 18, 22);
        public static readonly Color Panel = Color.FromArgb(28, 28, 34);
        public static readonly Color Card = Color.FromArgb(36, 36, 44);
        public static readonly Color CardHover = Color.FromArgb(48, 48, 60);
        public static readonly Color CardSelected = Color.FromArgb(58, 72, 110);
        public static readonly Color Accent = Color.FromArgb(108, 142, 255);
        public static readonly Color Text = Color.FromArgb(235, 235, 245);
        public static readonly Color Muted = Color.FromArgb(150, 152, 170);
        public static readonly Color Green = Color.FromArgb(90, 200, 130);
        public static readonly Color Danger = Color.FromArgb(230, 100, 100);
        public static readonly Color Border = Color.FromArgb(46, 46, 58);
        public static readonly Font Font = new Font("Segoe UI", 9.5f);
        public static readonly Font FontBold = new Font("Segoe UI Semibold", 9.5f);
        public static readonly Font FontTitle = new Font("Segoe UI Semibold", 15f);
        public static readonly Font FontTab = new Font("Segoe UI Semibold", 10.5f);

        public static void StyleButton(Button b, bool primary = false)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(126, 158, 255) : CardHover;
            b.BackColor = primary ? Accent : Card;
            b.ForeColor = Text;
            b.Font = Font;
            b.Cursor = Cursors.Hand;
            b.Padding = new Padding(8, 3, 8, 3);
            b.Height = 30;
        }

        /// <summary>Dark-styled ComboBox (owner-drawn dropdown items + dark closed state).</summary>
        public static void StyleCombo(ComboBox cb)
        {
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = Card;
            cb.ForeColor = Text;
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.ItemHeight = Math.Max(18, cb.Font.Height + 4);
            cb.DrawItem += (s, e) =>
            {
                bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using (var bg = new SolidBrush(sel ? Accent : Card)) e.Graphics.FillRectangle(bg, e.Bounds);
                string text = (e.Index >= 0 && e.Index < cb.Items.Count) ? cb.GetItemText(cb.Items[e.Index]) : "";
                TextRenderer.DrawText(e.Graphics, text, cb.Font, e.Bounds, Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
        }

        /// <summary>Dark search box: bordered panel with a borderless text field and a clear (×) button inside.</summary>
        public static Panel MakeSearchBox(TextBox tb, int width)
        {
            var host = new Panel { Width = width, Height = 30, BackColor = Card };
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Card;
            tb.ForeColor = Text;
            tb.Font = Font;
            host.Controls.Add(tb);
            var clear = new Label
            {
                Text = "×", AutoSize = false, Size = new Size(22, 22), TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Muted, BackColor = Card, Cursor = Cursors.Hand, Visible = false, Font = new Font("Segoe UI", 12f),
            };
            clear.MouseEnter += (s, e) => clear.ForeColor = Text;
            clear.MouseLeave += (s, e) => clear.ForeColor = Muted;
            clear.Click += (s, e) => { tb.Text = ""; tb.Focus(); };
            host.Controls.Add(clear);
            tb.TextChanged += (s, e) => clear.Visible = tb.Text.Length > 0;
            host.Paint += (s, e) =>
            {
                using var pen = new Pen(Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
            };
            host.Resize += (s, e) =>
            {
                tb.Location = new Point(8, (host.Height - tb.Height) / 2);
                tb.Width = host.Width - 40;
                clear.Location = new Point(host.Width - 26, (host.Height - clear.Height) / 2);
            };
            tb.Location = new Point(8, 6);
            tb.Width = width - 40;
            clear.Location = new Point(width - 26, 4);
            return host;
        }

        /// <summary>Rounded rectangle path for cards.</summary>
        public static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
