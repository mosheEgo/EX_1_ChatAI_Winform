using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace EX_1_ChatAI_Winform;

public enum BubbleTailSide
{
    Left = 1,
    Right = 2
}

public sealed class SpeechBubble : UserControl
{
    private Control? _content;
    private bool _stretchContent = true;

    public SpeechBubble()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

        BackColor = Color.Transparent;
        FillColor = Color.FromArgb(240, 242, 250);
        BorderColor = Color.FromArgb(225, 229, 239);

        Padding = new Padding(14, 12, 14, 12);
        TailSide = BubbleTailSide.Left;
        CornerRadius = 18;
        BorderThickness = 1;
        TailWidth = 12;
        TailHeight = 10;
        TailOffsetY = 16;

        MinimumSize = new Size(80, 40);
    }

    private BubbleTailSide _tailSide = BubbleTailSide.Left;
    private int _cornerRadius = 18;

    [Category("Appearance")]
    [DefaultValue(typeof(BubbleTailSide), "Left")]
    public BubbleTailSide TailSide
    {
        get => _tailSide;
        set { _tailSide = value; Invalidate(); PerformLayout(); }
    }

    [Category("Appearance")]
    [DefaultValue(18)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = Math.Max(0, value); Invalidate(); }
    }

    [Category("Appearance")]
    [DefaultValue(1)]
    public int BorderThickness { get; set; } = 1;

    [Category("Appearance")]
    public Color BorderColor { get; set; }
    public void ResetBorderColor() => BorderColor = Color.FromArgb(225, 229, 239);
    public bool ShouldSerializeBorderColor() => BorderColor != Color.FromArgb(225, 229, 239);

    [Category("Appearance")]
    public Color FillColor { get; set; }
    public void ResetFillColor() => FillColor = Color.FromArgb(240, 242, 250);
    public bool ShouldSerializeFillColor() => FillColor != Color.FromArgb(240, 242, 250);

    [Category("Appearance")]
    [DefaultValue(12)]
    public int TailWidth { get; set; } = 12;

    [Category("Appearance")]
    [DefaultValue(10)]
    public int TailHeight { get; set; } = 10;

    [Category("Appearance")]
    [DefaultValue(16)]
    public int TailOffsetY { get; set; } = 16;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? Content
    {
        get => _content;
        set
        {
            if (_content != null)
            {
                Controls.Remove(_content);
            }
            _content = value;
            if (_content != null)
            {
                _content.Margin = Padding.Empty;
                _content.Location = new Point(0, 0);
                Controls.Add(_content);
                _content.BringToFront();
            }
            PerformLayout();
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool StretchContent
    {
        get => _stretchContent;
        set
        {
            _stretchContent = value;
            PerformLayout();
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var extraW = Padding.Horizontal + TailWidth;
        var extraH = Padding.Vertical;

        var available = proposedSize;
        if (available.Width > 0)
        {
            available = new Size(Math.Max(0, available.Width - extraW), available.Height);
        }
        if (available.Height > 0)
        {
            available = new Size(available.Width, Math.Max(0, available.Height - extraH));
        }

        var contentPref = _content?.GetPreferredSize(available) ?? Size.Empty;
        // Height is content + padding only. Viewport clipping at the first overflow is handled in Form1
        // (manual scroll host + deferred settle); no extra "tailSafety" here — that inflated every row.
        return new Size(contentPref.Width + extraW, contentPref.Height + extraH);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_content == null) return;

        var leftInset = TailSide == BubbleTailSide.Left ? TailWidth : 0;
        var rightInset = TailSide == BubbleTailSide.Right ? TailWidth : 0;

        var rect = ClientRectangle;
        rect = Rectangle.FromLTRB(
            rect.Left + leftInset + Padding.Left,
            rect.Top + Padding.Top,
            rect.Right - rightInset - Padding.Right,
            rect.Bottom - Padding.Bottom
        );

        if (StretchContent)
        {
            _content.Bounds = rect;
        }
        else
        {
            var pref = _content.GetPreferredSize(rect.Size);
            var cw = Math.Min(rect.Width, pref.Width);
            var ch = Math.Min(rect.Height, pref.Height);
            _content.Bounds = new Rectangle(
                rect.Left + (rect.Width - cw) / 2,
                rect.Top + (rect.Height - ch) / 2,
                cw,
                ch
            );
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = ClientRectangle;
        rect.Width -= 1;
        rect.Height -= 1;

        using var path = CreateBubblePath(rect);
        using var fill = new SolidBrush(FillColor);
        e.Graphics.FillPath(fill, path);

        if (BorderThickness > 0)
        {
            using var pen = new Pen(BorderColor, BorderThickness);
            e.Graphics.DrawPath(pen, path);
        }
    }

    private GraphicsPath CreateBubblePath(Rectangle r)
    {
        var path = new GraphicsPath();

        var tailW = TailWidth;
        var tailH = TailHeight;
        var tailY = Math.Clamp(TailOffsetY, 8, Math.Max(8, r.Height - tailH - 8));

        var left = r.Left + (TailSide == BubbleTailSide.Left ? tailW : 0);
        var top = r.Top;
        var right = r.Right - (TailSide == BubbleTailSide.Right ? tailW : 0);
        var bottom = r.Bottom;

        var rr = Rectangle.FromLTRB(left, top, right, bottom);

        var radius = Math.Max(0, CornerRadius);
        var d = radius * 2;

        // Rounded rectangle
        if (radius == 0)
        {
            path.AddRectangle(rr);
        }
        else
        {
            path.AddArc(rr.X, rr.Y, d, d, 180, 90);
            path.AddArc(rr.Right - d, rr.Y, d, d, 270, 90);
            path.AddArc(rr.Right - d, rr.Bottom - d, d, d, 0, 90);
            path.AddArc(rr.X, rr.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }

        // Tail (simple triangular, WhatsApp-ish)
        if (TailSide == BubbleTailSide.Left)
        {
            path.AddPolygon(
                new[]
                {
                    new Point(rr.Left, tailY + 6),
                    new Point(r.Left + 2, tailY + tailH / 2),
                    new Point(rr.Left, tailY + tailH + 6),
                }
            );
        }
        else
        {
            path.AddPolygon(
                new[]
                {
                    new Point(rr.Right, tailY + 6),
                    new Point(r.Right - 2, tailY + tailH / 2),
                    new Point(rr.Right, tailY + tailH + 6),
                }
            );
        }

        return path;
    }
}

