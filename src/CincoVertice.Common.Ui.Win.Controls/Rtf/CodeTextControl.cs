using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CincoVertice.Common.Ui.Win.Controls.Rtf.Core;
using CincoVertice.Common.Utils.Highlighting;

namespace CincoVertice.Common.Ui.Win.Controls.Rtf;

/// <summary>
/// A RichTextBox for code, with line numbers, syntax colors (SetHighlights) and squiggly lines under the problems given
/// to SetMarks. Numbers and marks are painted over the control, so they don't change the text. Marks and colors stay
/// where they are while the text is edited: give new ones after checking again. WordWrap stays off, since the numbers
/// count display lines. It keeps its own undo (CodeUndoHistory), because RichTextBox's would also undo the colors,
/// and it only takes plain text, so a paste can't bring in other fonts.
/// </summary>
public class CodeTextControl : RichTextBox
{
    private const int WM_SETREDRAW = 0x000B;
    private const int WM_PAINT = 0x000F;
    private const int WM_HSCROLL = 0x0114;
    private const int WM_VSCROLL = 0x0115;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int EM_SETMARGINS = 0x00D3;
    private const int EC_LEFTMARGIN = 1;
    private const int EM_SETUNDOLIMIT = 0x0452;
    private const int EM_GETSCROLLPOS = 0x04DD;
    private const int EM_SETSCROLLPOS = 0x04DE;

    private const int MinGutterDigits = 2;
    private const int GutterPadding = 6;
    private const int TextGap = 4;
    private const int SquiggleStep = 2;
    private const int SquiggleHeight = 2;
    private const int BlankMarkWidth = 8;

    private static readonly Color LightGutterBack = Color.FromArgb(240, 240, 240);
    private static readonly Color LightGutterFore = Color.FromArgb(110, 110, 110);
    private static readonly Color DarkBack = Color.FromArgb(30, 30, 30);
    private static readonly Color DarkFore = Color.FromArgb(212, 212, 212);
    private static readonly Color DarkGutterBack = Color.FromArgb(37, 37, 38);
    private static readonly Color DarkGutterFore = Color.FromArgb(133, 133, 133);
    private static readonly Color DarkSquiggle = Color.FromArgb(244, 71, 71);

    private readonly ToolTip _toolTip = new();
    private readonly CodeUndoHistory _history = new();
    private readonly CodeGutter _gutter;

    private IReadOnlyList<CodeMark> _marks = [];
    private IReadOnlyList<CodeSpan> _colored = [];
    private IReadOnlyList<CodeBackground> _backgrounds = [];
    private int _coloredLength;
    private bool _isDark;
    private int _gutterWidth;
    private int _gutterDigits;
    private bool _hadSelection;
    private string? _shownMessage;
    private float _zoom = 1;
    private Font? _zoomedFont;

    // While colors are applied, which selects text; and while undo puts back a text, which it has already recorded
    private bool _isColoring;
    private bool _isRestoring;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern nint SendMessage(nint hWnd, int wMsg, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern nint SendMessage(nint hWnd, int wMsg, nint wParam, ref Point lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUpdateRect(nint hWnd, out UpdateRect rect, [MarshalAs(UnmanagedType.Bool)] bool erase);

    public CodeTextControl()
    {
        Multiline = true;
        WordWrap = false;
        ScrollBars = RichTextBoxScrollBars.Both;
        DetectUrls = false;
        HideSelection = false;
        AcceptsTab = true;
        Font = new Font("Consolas", 10);

        // Beside it on its parent, not inside it: it moves the windows inside it when it scrolls
        _gutter = new CodeGutter(this);
    }

    /// <summary>Raised when the zoom changes, as with Ctrl+wheel, which RichTextBox does itself.</summary>
    public event EventHandler? ZoomChanged;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ZoomPercent => (int)Math.Round(_zoom * 100);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public Color GutterBackColor { get; set; } = LightGutterBack;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public Color GutterForeColor { get; set; } = LightGutterFore;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public Color SquiggleColor { get; set; } = Color.Red;

    /// <summary>
    ///     Light text on a dark background, with the colors of the code to match; false for dark on white. Changing it
    ///     sets the background, the text's color, the gutter's and the squiggles', and colors the code again.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsDark
    {
        get => _isDark;
        set
        {
            if (value == _isDark)
            {
                return;
            }

            _isDark = value;
            BackColor = value ? DarkBack : SystemColors.Window;
            ForeColor = value ? DarkFore : SystemColors.WindowText;
            GutterBackColor = value ? DarkGutterBack : LightGutterBack;
            GutterForeColor = value ? DarkGutterFore : LightGutterFore;
            SquiggleColor = value ? DarkSquiggle : Color.Red;
            ColorAgain();
            _gutter.Invalidate();
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<CodeMark> Marks => _marks;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int GutterWidth => _gutterWidth;

    /// <summary>
    ///     Shows these marks instead. All the control is painted again, but only when they changed: they're checked again
    ///     after each pause in typing, and usually come back the same. A mark that moved may have left its line's pixels
    ///     behind, moved with the text by a line added above it.
    /// </summary>
    public void SetMarks(IEnumerable<CodeMark> marks)
    {
        List<CodeMark> given = [.. marks];

        if (given.SequenceEqual(_marks))
        {
            return;
        }

        _marks = given;
        Invalidate();
    }

    public void ClearMarks() => SetMarks([]);

    /// <summary>Shows a new text, without colors or marks, that undo can't go back from.</summary>
    public void SetCode(string text)
    {
        _isRestoring = true;

        try
        {
            Text = text;
        }
        finally
        {
            _isRestoring = false;
        }

        _history.Reset(Text);
        _marks = [];
        _colored = [];
        _backgrounds = [];
        _coloredLength = TextLength;
        Select(0, 0);
        ScrollToCaret();
    }

    /// <summary>
    ///     Colors the background of these parts, in order, a later one over an earlier one, and of nothing else; drawn
    ///     once when all are colored. Like the text's colors, they're no step of undo and leave the text unchanged.
    /// </summary>
    public void SetBackgrounds(IReadOnlyList<CodeBackground> backgrounds)
    {
        _backgrounds = backgrounds;

        int selectionStart = SelectionStart;
        int selectionLength = SelectionLength;
        var scroll = default(Point);

        _ = SendMessage(Handle, EM_GETSCROLLPOS, 0, ref scroll);
        bool isDrawn = StopDrawing();
        _isColoring = true;

        try
        {
            Select(0, TextLength);
            SelectionBackColor = BackColor;

            foreach (CodeBackground background in backgrounds)
            {
                int start = Math.Clamp(background.Start, 0, TextLength);

                Select(start, Math.Clamp(background.Length, 0, TextLength - start));
                SelectionBackColor = background.Color;
            }

            Select(selectionStart, selectionLength);
            _ = SendMessage(Handle, EM_SETSCROLLPOS, 0, ref scroll);
        }
        finally
        {
            _isColoring = false;
            DrawAgain(isDrawn);
            Invalidate();
        }
    }

    /// <summary>
    ///     Stops the text box drawing, while it's colored, when it's shown; whether it was. Not when it isn't: drawing
    ///     on again makes its window visible, and WinForms, not told, then never showed it, nor the gutter that follows
    ///     it (as when the font changed before the window first showed, on a monitor with other scaling).
    /// </summary>
    private bool StopDrawing()
    {
        bool isDrawn = IsWindowVisible(Handle);

        if (isDrawn)
        {
            _ = SendMessage(Handle, WM_SETREDRAW, 0, 0);
        }

        return isDrawn;
    }

    private void DrawAgain(bool isDrawn)
    {
        if (isDrawn)
        {
            _ = SendMessage(Handle, WM_SETREDRAW, 1, 0);
        }
    }

    /// <summary>Colors the text as given, and everything else with ForeColor.</summary>
    public void SetHighlights(IReadOnlyList<CodeSpan> spans)
    {
        int selectionStart = SelectionStart;
        int selectionLength = SelectionLength;
        var scroll = default(Point);

        _ = SendMessage(Handle, EM_GETSCROLLPOS, 0, ref scroll);
        bool isDrawn = StopDrawing();
        _isColoring = true;

        try
        {
            ApplyColors(spans);
            _colored = spans;
            _coloredLength = TextLength;

            Select(selectionStart, selectionLength);
            _ = SendMessage(Handle, EM_SETSCROLLPOS, 0, ref scroll);
        }
        finally
        {
            _isColoring = false;
            DrawAgain(isDrawn);
            Invalidate();
        }
    }

    public void UndoEdit()
    {
        if (_history.Undo() is CodeTextState state)
        {
            Restore(state);
        }
    }

    public void RedoEdit()
    {
        if (_history.Redo() is CodeTextState state)
        {
            Restore(state);
        }
    }

    public void PasteText()
    {
        if (!ReadOnly && Clipboard.ContainsText())
        {
            SelectedText = Clipboard.GetText().Replace("\r\n", "\n");
        }
    }

    public void ResetZoom()
    {
        // Read first: the setter does nothing when the value is the last one it read, and Ctrl+wheel doesn't update that
        _ = ZoomFactor;
        ZoomFactor = 1;
        CheckZoom();
    }

    public void GoToLine(int line)
    {
        int start = GetFirstCharIndexFromLine(Math.Max(0, line - 1));

        if (start >= 0)
        {
            Select(start, 0);
            ScrollToCaret();
            Focus();
        }
    }

    /// <summary>
    ///     What to show when the pointer rests on a character, given its index in the text; null for nothing. The marks'
    ///     messages come first.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, string?>? HoverText { get; set; }

    /// <summary>What <see cref="HoverText"/> says of the character at a point; null when it's on none.</summary>
    public string? HoverTextAt(Point point)
    {
        if (HoverText is null || point.X < _gutterWidth || TextLength == 0)
        {
            return null;
        }

        int index = GetCharIndexFromPosition(point);
        string text = Text;

        if (index >= text.Length || text[index] is '\n' or '\r')
        {
            return null;
        }

        // Past the end of a line, the nearest character is its last one: only a point on it counts
        Point start = GetPositionFromCharIndex(index);
        int width = TextRenderer.MeasureText(text[index].ToString(), Font, Size.Empty, TextFormatFlags.NoPadding).Width;

        return point.X >= start.X && point.X <= start.X + width * _zoom + 1 ? HoverText(index) : null;
    }

    /// <summary>The message of the marks at a point of the control, or null when there are none.</summary>
    public string? MessageAt(Point point)
    {
        if (_marks.Count == 0 || point.X < _gutterWidth)
        {
            return null;
        }

        int index = GetCharIndexFromPosition(point);
        int line = GetLineFromCharIndex(index);
        string text = Text;
        int column = index - GetFirstCharIndexFromLine(line);
        string lineText = LineText(text, line);

        List<string> messages = [.. _marks
            .Where(mark => mark.Line == line + 1 && Covers(mark.FindRange(lineText), column))
            .Select(mark => mark.Message)];

        return messages.Count == 0 ? null : string.Join(Environment.NewLine, messages);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Z:
                UndoEdit();
                return true;

            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                RedoEdit();
                return true;

            case Keys.Control | Keys.V:
            case Keys.Shift | Keys.Insert:
                PasteText();
                return true;

            // RichTextBox's own shortcuts to align the text, and for line spacing: this text only has colors
            case Keys.Control | Keys.L:
            case Keys.Control | Keys.R:
            case Keys.Control | Keys.E:
            case Keys.Control | Keys.J:
            case Keys.Control | Keys.D1:
            case Keys.Control | Keys.D2:
            case Keys.Control | Keys.D5:
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_PAINT)
        {
            // Read before RichTextBox paints, which empties it
            Rectangle painted = GetUpdateRect(Handle, out UpdateRect area, false)
                ? Rectangle.FromLTRB(area.Left, area.Top, area.Right, area.Bottom)
                : Rectangle.Empty;

            base.WndProc(ref m);

            if (!painted.IsEmpty)
            {
                // Only where RichTextBox painted: elsewhere the marks are there already, and drawn again over
                // themselves, their smoothed edges would grow darker
                using Graphics graphics = Graphics.FromHwnd(Handle);
                graphics.SetClip(painted);
                DrawOverlay(graphics);
            }

            return;
        }

        base.WndProc(ref m);

        switch (m.Msg)
        {
            // Scrolling moves the pixels of what was painted over the control, without a full paint
            case WM_HSCROLL:
                InvalidateMarks();
                break;

            case WM_VSCROLL:
                InvalidateMarks();
                _gutter.Invalidate();
                break;

            case WM_MOUSEWHEEL:
                CheckZoom();
                InvalidateMarks();
                _gutter.Invalidate();
                break;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Each color would be a step of its undo, so there's none: CodeUndoHistory does it
        _ = SendMessage(Handle, EM_SETUNDOLIMIT, 0, 0);

        UpdateGutterWidth(force: true);
        PlaceGutter();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);

        _zoomedFont?.Dispose();
        _zoomedFont = null;
        UpdateGutterWidth(force: true);

        // RichTextBox sets the new font over all its text, with ForeColor and no background: as when WinForms
        // rescales it on a monitor with other scaling
        ColorAgain();
    }

    /// <summary>All the colors and backgrounds given last, on all the text, not only where they changed.</summary>
    private void ColorAgain()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        IReadOnlyList<CodeSpan> spans = _colored;

        _colored = [];
        SetHighlights(spans);

        // Which also sets the background where there's none, from the BackColor before
        SetBackgrounds(_backgrounds);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        if (_isColoring)
        {
            return;
        }

        if (!_isRestoring)
        {
            _history.Record(Text, SelectionStart);
        }

        base.OnTextChanged(e);

        UpdateGutterWidth(force: false);
        InvalidateMarks();
        _gutter.Invalidate();
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);

        PlaceGutter();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);

        PlaceGutter();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        // Placed again: setting the text before the form is shown creates the window before the form lays it out,
        // so it was placed while it had no size yet
        PlaceGutter();
        _gutter.Visible = Visible;
    }

    /// <summary>The gutter goes on the same parent, over this, so it covers the left margin.</summary>
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);

        _gutter.Parent = Parent;
        _gutter.BringToFront();
        PlaceGutter();
    }

    protected override void OnSelectionChanged(EventArgs e)
    {
        if (_isColoring)
        {
            return;
        }

        base.OnSelectionChanged(e);

        // Only a selection paints over the marks: repainting for every move of the caret would be wasted
        bool hasSelection = SelectionLength > 0;

        if (hasSelection || _hadSelection)
        {
            InvalidateMarks();
        }

        _hadSelection = hasSelection;
    }

    protected override void OnVScroll(EventArgs e)
    {
        base.OnVScroll(e);

        InvalidateMarks();
        _gutter.Invalidate();
    }

    protected override void OnHScroll(EventArgs e)
    {
        base.OnHScroll(e);

        InvalidateMarks();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        string? message = MessageAt(e.Location) ?? HoverTextAt(e.Location);

        if (message != _shownMessage)
        {
            _shownMessage = message;
            _toolTip.SetToolTip(this, message);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _zoomedFont?.Dispose();
            _gutter.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>What's painted over the text: the marks. The line numbers are in a window of their own (CodeGutter).</summary>
    protected void DrawOverlay(Graphics graphics)
    {
        (int firstLine, int lastLine) = ShownLines();

        DrawMarks(graphics, firstLine, lastLine);
    }

    /// <summary>The line numbers, for the gutter's window, which is where they're painted.</summary>
    internal void PaintGutter(Graphics graphics)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        (int firstLine, int lastLine) = ShownLines();

        DrawGutter(graphics, firstLine, lastLine);
    }

    /// <summary>
    ///     Paints again where the marks on the screen are, as RichTextBox may have painted over them, as it draws a key
    ///     typed or a selection at once; only there: painting all of it erases all of it first, which a slower computer
    ///     shows as the text blinking at every key, scroll or selection.
    /// </summary>
    private void InvalidateMarks()
    {
        if (_marks.Count == 0 || !IsHandleCreated)
        {
            return;
        }

        (int firstLine, int lastLine) = ShownLines();
        string text = Text;

        foreach (CodeMark mark in _marks.Where(mark => mark.Line - 1 >= firstLine && mark.Line - 1 <= lastLine))
        {
            (int left, int right, int bottom) = SquiggleOf(text, mark);

            Invalidate(Rectangle.FromLTRB(left - 1, bottom - SquiggleHeight - 1, right + 1, bottom + 2));
        }
    }

    private (int First, int Last) ShownLines() => (
        GetLineFromCharIndex(GetCharIndexFromPosition(new Point(_gutterWidth, 0))),
        GetLineFromCharIndex(GetCharIndexFromPosition(new Point(_gutterWidth, ClientSize.Height - 1))));

    /// <summary>
    ///     The gutter's window over the left of the inside, past the border, as wide as the numbers need. Its mouse
    ///     messages then have this one's points, so it passes them on unchanged.
    /// </summary>
    private void PlaceGutter()
    {
        if (Parent is not { } parent || !IsHandleCreated || !parent.IsHandleCreated)
        {
            return;
        }

        Rectangle inside = parent.RectangleToClient(RectangleToScreen(ClientRectangle));

        _gutter.Bounds = new Rectangle(inside.Location, new Size(_gutterWidth, inside.Height));
        _gutter.Visible = Visible;
        _gutter.Invalidate();
    }

    private Color ColorOf(CodeSpanKind kind) => _isDark ? DarkColorOf(kind) : LightColorOf(kind);

    // As Visual Studio Code's dark theme colors them
    private static Color DarkColorOf(CodeSpanKind kind) => kind switch
    {
        CodeSpanKind.Comment => Color.FromArgb(106, 153, 85),
        CodeSpanKind.Keyword => Color.FromArgb(86, 156, 214),
        CodeSpanKind.Text => Color.FromArgb(206, 145, 120),
        CodeSpanKind.Number => Color.FromArgb(181, 206, 168),
        CodeSpanKind.Function => Color.FromArgb(220, 220, 170),
        CodeSpanKind.Key => Color.FromArgb(156, 220, 254),
        _ => DarkFore,
    };

    private static Color LightColorOf(CodeSpanKind kind) => kind switch
    {
        CodeSpanKind.Comment => Color.FromArgb(0, 128, 0),
        CodeSpanKind.Keyword => Color.FromArgb(0, 0, 255),
        CodeSpanKind.Text => Color.FromArgb(163, 21, 21),
        CodeSpanKind.Number => Color.FromArgb(9, 134, 88),
        CodeSpanKind.Function => Color.FromArgb(116, 83, 31),
        CodeSpanKind.Key => Color.FromArgb(0, 16, 128),
        _ => Color.Black,
    };

    /// <summary>
    ///     Colors only between the spans that are the same as last time at the start and, moved by the edit, at the end.
    ///     Coloring takes a while per span, and typing usually changes one or two.
    /// </summary>
    private void ApplyColors(IReadOnlyList<CodeSpan> spans)
    {
        int shift = TextLength - _coloredLength;
        int maxSame = Math.Min(_colored.Count, spans.Count);
        int prefix = 0;

        while (prefix < maxSame && _colored[prefix] == spans[prefix])
        {
            prefix++;
        }

        int suffix = 0;

        while (suffix < maxSame - prefix
            && _colored[_colored.Count - suffix - 1] with { Start = _colored[_colored.Count - suffix - 1].Start + shift }
                == spans[spans.Count - suffix - 1])
        {
            suffix++;
        }

        int start = prefix == 0 ? 0 : spans[prefix - 1].Start + spans[prefix - 1].Length;
        int end = suffix == 0 ? TextLength : spans[spans.Count - suffix].Start;

        Select(start, end - start);
        SelectionColor = ForeColor;

        for (int i = prefix; i < spans.Count - suffix; i++)
        {
            Select(spans[i].Start, spans[i].Length);
            SelectionColor = ColorOf(spans[i].Kind);
        }
    }

    /// <summary>Puts back a text, replacing only what differs, so the colors of the rest stay.</summary>
    private void Restore(CodeTextState state)
    {
        string text = Text;
        int prefix = 0;
        int maxPrefix = Math.Min(text.Length, state.Text.Length);

        while (prefix < maxPrefix && text[prefix] == state.Text[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        int maxSuffix = maxPrefix - prefix;

        while (suffix < maxSuffix && text[^(suffix + 1)] == state.Text[^(suffix + 1)])
        {
            suffix++;
        }

        string replacement = state.Text[prefix..^suffix];

        _isRestoring = true;

        try
        {
            Select(prefix, text.Length - prefix - suffix);
            SelectedText = replacement;
        }
        finally
        {
            _isRestoring = false;
        }

        // Where the change is, so it can be seen
        Select(prefix + replacement.Length, 0);
        ScrollToCaret();
    }

    /// <summary>The font at the size the text shows now, for what's painted over it.</summary>
    private Font ShownFont
    {
        get
        {
            if (_zoom == 1)
            {
                return Font;
            }

            return _zoomedFont ??= new Font(Font.FontFamily, Font.Size * _zoom, Font.Style);
        }
    }

    private void CheckZoom()
    {
        float zoom = ZoomFactor;

        if (zoom == _zoom)
        {
            return;
        }

        _zoom = zoom;
        _zoomedFont?.Dispose();
        _zoomedFont = null;
        UpdateGutterWidth(force: true);
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    private void DrawGutter(Graphics graphics, int firstLine, int lastLine)
    {
        using var background = new SolidBrush(GutterBackColor);
        graphics.FillRectangle(background, 0, 0, _gutterWidth, ClientSize.Height);

        const TextFormatFlags flags = TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        for (int line = firstLine; line <= lastLine; line++)
        {
            int top = GetPositionFromCharIndex(GetFirstCharIndexFromLine(line)).Y;
            var bounds = new Rectangle(0, top, _gutterWidth - GutterPadding, ShownFont.Height);

            TextRenderer.DrawText(graphics, (line + 1).ToString(), ShownFont, bounds, GutterForeColor, flags);
        }
    }

    private void DrawMarks(Graphics graphics, int firstLine, int lastLine)
    {
        List<CodeMark> visible = [.. _marks.Where(mark => mark.Line - 1 >= firstLine && mark.Line - 1 <= lastLine)];

        if (visible.Count == 0)
        {
            return;
        }

        string text = Text;
        GraphicsState state = graphics.Save();

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.IntersectClip(new Rectangle(_gutterWidth, 0, ClientSize.Width - _gutterWidth, ClientSize.Height));

        foreach (CodeMark mark in visible)
        {
            DrawMark(graphics, text, mark);
        }

        graphics.Restore(state);
    }

    private void DrawMark(Graphics graphics, string text, CodeMark mark)
    {
        (int left, int right, int bottom) = SquiggleOf(text, mark);

        using var pen = new Pen(mark.Color ?? SquiggleColor);
        graphics.DrawLines(pen, SquigglePoints(left, right, bottom));
    }

    /// <summary>Where a mark's squiggle goes, under its part of its line, which must exist.</summary>
    private (int Left, int Right, int Bottom) SquiggleOf(string text, CodeMark mark)
    {
        int line = mark.Line - 1;
        int lineStart = GetFirstCharIndexFromLine(line);
        (int start, int length) = mark.FindRange(LineText(text, line));

        Point from = GetPositionFromCharIndex(lineStart + start);
        int right = length == 0 ? from.X + BlankMarkWidth : RightOf(text, lineStart + start + length - 1);

        return (from.X, right, from.Y + ShownFont.Height);
    }

    private int RightOf(string text, int index)
    {
        int left = GetPositionFromCharIndex(index).X;

        return left + TextRenderer.MeasureText(text[index].ToString(), ShownFont, Size.Empty, TextFormatFlags.NoPadding).Width;
    }

    private static Point[] SquigglePoints(int left, int right, int bottom)
    {
        List<Point> points = [];

        for (int x = left, i = 0; x < right || points.Count < 2; x += SquiggleStep, i++)
        {
            points.Add(new Point(x, bottom - (i % 2 * SquiggleHeight)));
        }

        return [.. points];
    }

    private string LineText(string text, int line)
    {
        int start = GetFirstCharIndexFromLine(line);
        int end = text.IndexOf('\n', start);

        return end < 0 ? text[start..] : text[start..end];
    }

    private static bool Covers((int Start, int Length) range, int column) =>
        range.Length == 0 || (column >= range.Start && column < range.Start + range.Length);

    private void UpdateGutterWidth(bool force)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        int lineCount = GetLineFromCharIndex(TextLength) + 1;
        int digits = Math.Max(MinGutterDigits, lineCount.ToString().Length);

        if (digits == _gutterDigits && !force)
        {
            return;
        }

        _gutterDigits = digits;
        _gutterWidth = TextRenderer.MeasureText(new string('9', digits), ShownFont).Width + (GutterPadding * 2);

        // RichTextBox zooms its margin too
        _ = SendMessage(Handle, EM_SETMARGINS, EC_LEFTMARGIN, (int)Math.Ceiling((_gutterWidth + TextGap) / _zoom));
        PlaceGutter();
        Invalidate();
    }

    // RECT, as GetUpdateRect writes it
    [StructLayout(LayoutKind.Sequential)]
    private struct UpdateRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
