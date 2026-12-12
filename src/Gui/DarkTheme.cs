using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoMediasDownloader
{
    internal static class DarkTheme
    {
        public static readonly Color WindowBg = Color.FromArgb(24, 26, 31);
        public static readonly Color PanelBg = Color.FromArgb(30, 33, 40);
        public static readonly Color ConsoleBg = Color.FromArgb(16, 18, 22);
        public static readonly Color InputBg = Color.FromArgb(34, 38, 46);
        public static readonly Color MenuHover = Color.FromArgb(50, 56, 68);
        public static readonly Color BorderColor = Color.FromArgb(54, 60, 72);

        public static readonly Color TextPrimary = Color.FromArgb(230, 237, 243);
        public static readonly Color TextMuted = Color.FromArgb(139, 148, 158);
        public static readonly Color AccentBlue = Color.FromArgb(56, 139, 253);
        public static readonly Color AccentCyan = Color.FromArgb(86, 212, 221);
        public static readonly Color AccentGreen = Color.FromArgb(63, 185, 80);
        public static readonly Color AccentYellow = Color.FromArgb(210, 153, 34);
        public static readonly Color AccentRed = Color.FromArgb(248, 81, 73);

        public static Font CreateMonoFont(float size, FontStyle style)
        {
            try
            {
                using (Font test = new Font("Cascadia Mono", size, style))
                {
                    if (test.Name.Equals("Cascadia Mono", StringComparison.OrdinalIgnoreCase))
                    {
                        return new Font("Cascadia Mono", size, style);
                    }
                }
            }
            catch { }

            return new Font("Consolas", size, style);
        }

        public static Font CreateUiFont(float size, FontStyle style)
        {
            return new Font("Segoe UI", size, style);
        }

        public static Color MapConsoleColor(ConsoleColor c)
        {
            switch (c)
            {
                case ConsoleColor.Cyan:
                case ConsoleColor.DarkCyan:
                    return AccentCyan;
                case ConsoleColor.Green:
                case ConsoleColor.DarkGreen:
                    return AccentGreen;
                case ConsoleColor.Yellow:
                case ConsoleColor.DarkYellow:
                    return AccentYellow;
                case ConsoleColor.Red:
                case ConsoleColor.DarkRed:
                    return AccentRed;
                case ConsoleColor.Blue:
                case ConsoleColor.DarkBlue:
                    return AccentBlue;
                case ConsoleColor.DarkGray:
                case ConsoleColor.Gray:
                    return TextMuted;
                default:
                    return TextPrimary;
            }
        }
    }

    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin { get { return DarkTheme.PanelBg; } }
        public override Color MenuStripGradientEnd { get { return DarkTheme.PanelBg; } }
        public override Color ToolStripDropDownBackground { get { return DarkTheme.PanelBg; } }
        public override Color ImageMarginGradientBegin { get { return DarkTheme.PanelBg; } }
        public override Color ImageMarginGradientMiddle { get { return DarkTheme.PanelBg; } }
        public override Color ImageMarginGradientEnd { get { return DarkTheme.PanelBg; } }
        public override Color MenuBorder { get { return DarkTheme.BorderColor; } }
        public override Color MenuItemBorder { get { return DarkTheme.BorderColor; } }
        public override Color MenuItemSelected { get { return DarkTheme.MenuHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return DarkTheme.MenuHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return DarkTheme.MenuHover; } }
        public override Color MenuItemPressedGradientBegin { get { return DarkTheme.MenuHover; } }
        public override Color MenuItemPressedGradientEnd { get { return DarkTheme.MenuHover; } }
        public override Color SeparatorDark { get { return DarkTheme.BorderColor; } }
        public override Color SeparatorLight { get { return DarkTheme.BorderColor; } }
        public override Color CheckBackground { get { return DarkTheme.InputBg; } }
        public override Color CheckSelectedBackground { get { return DarkTheme.MenuHover; } }
        public override Color CheckPressedBackground { get { return DarkTheme.MenuHover; } }
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? DarkTheme.TextPrimary : DarkTheme.TextMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = DarkTheme.TextPrimary;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle rect = e.ImageRectangle;
            using (Pen pen = new Pen(DarkTheme.AccentGreen, 2f))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLine(pen, rect.Left + 3, rect.Top + 8, rect.Left + 6, rect.Bottom - 4);
                e.Graphics.DrawLine(pen, rect.Left + 6, rect.Bottom - 4, rect.Right - 3, rect.Top + 4);
            }
        }
    }

    internal sealed class DarkProgressBar : Control
    {
        private double _value;
        private bool _indeterminate;
        private int _marqueeOffset;
        private readonly System.Windows.Forms.Timer _animTimer;

        public DarkProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Height = 14;
            _animTimer = new System.Windows.Forms.Timer();
            _animTimer.Interval = 45;
            _animTimer.Tick += delegate(object s, EventArgs e)
            {
                if (_indeterminate && Visible)
                {
                    _marqueeOffset = (_marqueeOffset + 8) % Math.Max(1, Width + 80);
                    Invalidate();
                }
            };
        }

        public void SetProgress(double? percent, bool active)
        {
            if (!active)
            {
                _indeterminate = false;
                _value = 0;
                _animTimer.Stop();
            }
            else if (!percent.HasValue)
            {
                _indeterminate = true;
                if (!_animTimer.Enabled) _animTimer.Start();
            }
            else
            {
                _indeterminate = false;
                _animTimer.Stop();
                double v = percent.Value;
                if (v < 0) v = 0;
                if (v > 100) v = 100;
                _value = v;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle bounds = ClientRectangle;
            using (SolidBrush bg = new SolidBrush(DarkTheme.ConsoleBg))
            {
                e.Graphics.FillRectangle(bg, bounds);
            }

            if (_indeterminate)
            {
                int barW = Math.Max(50, bounds.Width / 4);
                int x = _marqueeOffset - barW;
                Rectangle fill = new Rectangle(x, 1, barW, Math.Max(1, bounds.Height - 2));
                using (SolidBrush br = new SolidBrush(DarkTheme.AccentBlue))
                {
                    e.Graphics.FillRectangle(br, fill);
                }
            }
            else if (_value > 0)
            {
                int fillW = (int)Math.Round((bounds.Width - 2) * (_value / 100.0));
                if (fillW > 0)
                {
                    Color c = (_value >= 99.9) ? DarkTheme.AccentGreen : DarkTheme.AccentBlue;
                    using (SolidBrush br = new SolidBrush(c))
                    {
                        e.Graphics.FillRectangle(br, 1, 1, fillW, Math.Max(1, bounds.Height - 2));
                    }
                }
            }

            using (Pen border = new Pen(DarkTheme.BorderColor))
            {
                e.Graphics.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
