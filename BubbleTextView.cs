using System.Drawing.Text;
using System.ComponentModel;

namespace EX_1_ChatAI_Winform;

public sealed class BubbleTextView : Control
{
    private string _bubbleText = string.Empty;
    private int _maxTextWidth = 320;

    /// <summary>True when wrapped layout resolves to a single text line (user + AI tail placement).</summary>
    [Browsable(false)]
    public bool IsSingleLine { get; private set; }

    public BubbleTextView()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.Opaque,
            true
        );

        BackColor = Color.White;
        ForeColor = Color.FromArgb(55, 63, 89);
        RightToLeft = RightToLeft.Yes;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BubbleText
    {
        get => _bubbleText;
        set
        {
            _bubbleText = value ?? string.Empty;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MaxTextWidth
    {
        get => _maxTextWidth;
        set => _maxTextWidth = Math.Max(120, value);
    }

    public bool RecalculateSize()
    {
        var pref = GetPreferredSize(new Size(MaxTextWidth, int.MaxValue));
        var changed = Size != pref;
        Size = pref;
        Invalidate();
        return changed;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var (size, _) = MeasureForWidth(proposedSize.Width > 0 ? proposedSize.Width : MaxTextWidth);
        return size;
    }

    private (Size Size, bool SingleLine) MeasureForWidth(int proposedWidth)
    {
        var width = proposedWidth > 0 ? Math.Min(MaxTextWidth, proposedWidth) : MaxTextWidth;
        width = Math.Max(90, width);

        var singleLineW = TextRenderer.MeasureText(
            BubbleText,
            Font,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.Right | TextFormatFlags.RightToLeft
        );

        const int horzPadTight = 8;
        const int horzPadWrap = 16;
        var flagsWrap = TextFormatFlags.WordBreak | TextFormatFlags.Right | TextFormatFlags.RightToLeft;

        // True single-line Hebrew: keep bubble width close to text (fixes first-bubble "inflated" width).
        var isShortSingleLine = !string.IsNullOrEmpty(BubbleText) && singleLineW.Height <= Font.Height + 4;
        var targetWidth = isShortSingleLine
            ? Math.Max(90, Math.Min(width, singleLineW.Width + horzPadTight))
            : Math.Max(90, Math.Min(width, singleLineW.Width + horzPadWrap));

        var measured = TextRenderer.MeasureText(
            BubbleText,
            Font,
            new Size(targetWidth, int.MaxValue),
            flagsWrap
        );

        // Hard cap — bad GDI+ measurements must not blow up chat scroll range.
        const int maxTextHeight = 32000;
        if (measured.Height > maxTextHeight)
        {
            measured.Height = maxTextHeight;
        }

        var singleLine = string.IsNullOrEmpty(BubbleText) || measured.Height <= Font.Height + 8;
        var h = Math.Max(Font.Height + 2, measured.Height + 2);
        IsSingleLine = singleLine;
        return (new Size(targetWidth, h), singleLine);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        using (var bg = new SolidBrush(BackColor))
        {
            e.Graphics.FillRectangle(bg, ClientRectangle);
        }

        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var flags = TextFormatFlags.WordBreak | TextFormatFlags.Right | TextFormatFlags.RightToLeft;
        var w = Math.Max(1, ClientSize.Width);
        var sz = TextRenderer.MeasureText(
            e.Graphics,
            BubbleText,
            Font,
            new Size(w, int.MaxValue),
            flags
        );
        if (sz.Height > 32000)
        {
            sz.Height = 32000;
        }

        var y = Math.Max(0, (ClientRectangle.Height - sz.Height) / 2);
        var drawRect = new Rectangle(ClientRectangle.X, ClientRectangle.Y + y, w, Math.Min(sz.Height, ClientRectangle.Height - y));
        TextRenderer.DrawText(e.Graphics, BubbleText, Font, drawRect, ForeColor, flags);
    }
}
