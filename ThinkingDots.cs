using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace EX_1_ChatAI_Winform;

public sealed class ThinkingDots : Control
{
    private readonly System.Windows.Forms.Timer _timer;
    private int _phase;

    private int _dotDiameter = 6;
    private int _dotSpacing = 7;
    private Color _dotColor = Color.FromArgb(70, 80, 110);

    [Category("Appearance")]
    [DefaultValue(6)]
    public int DotDiameter
    {
        get => _dotDiameter;
        set { _dotDiameter = Math.Max(2, value); Invalidate(); }
    }

    [Category("Appearance")]
    [DefaultValue(7)]
    public int DotSpacing
    {
        get => _dotSpacing;
        set { _dotSpacing = Math.Max(0, value); Invalidate(); }
    }

    [Category("Appearance")]
    public Color DotColor
    {
        get => _dotColor;
        set { _dotColor = value; Invalidate(); }
    }

    public void ResetDotColor() => DotColor = Color.FromArgb(70, 80, 110);
    public bool ShouldSerializeDotColor() => DotColor != Color.FromArgb(70, 80, 110);

    public ThinkingDots()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor,
            true
        );
        BackColor = Color.Transparent;
        Size = new Size(54, 20);

        _timer = new System.Windows.Forms.Timer { Interval = 100 };
        _timer.Tick += (_, _) =>
        {
            _phase = (_phase + 1) % 9;
            // Invalidate only this control — invalidating the parent bubble every tick causes visible flicker.
            Invalidate();
        };
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateAnimationState();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateAnimationState();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        UpdateAnimationState();
    }

    private void UpdateAnimationState()
    {
        if (DesignMode)
        {
            _timer.Stop();
            return;
        }

        if (Visible && IsHandleCreated)
        {
            if (!_timer.Enabled) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var d = DotDiameter;
        var s = DotSpacing;

        var totalW = (3 * d) + (2 * s);
        var startX = (Width - totalW) / 2;
        var y = (Height - d) / 2;

        for (var i = 0; i < 3; i++)
        {
            // Very clear 3-step pulse per dot (visibly up/down).
            var activeDot = _phase / 3; // 0,1,2
            var sub = _phase % 3;       // 0,1,2

            var isActive = i == activeDot;
            var alpha = isActive ? (sub == 1 ? 240 : 190) : 75;
            var yOffset = isActive ? (sub == 1 ? -5 : -3) : 0;
            var sizeDelta = isActive ? (sub == 1 ? 2 : 1) : 0;

            using var brush = new SolidBrush(Color.FromArgb(alpha, DotColor));
            var dd = d + sizeDelta;
            e.Graphics.FillEllipse(brush, startX + i * (d + s), y + yOffset, dd, dd);
        }
    }
}

