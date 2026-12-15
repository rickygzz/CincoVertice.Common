using CincoVertice.Common.Ui.Win.Controls.Rtf.Core;
using CincoVertice.Common.WinApi.Libs;
using CincoVertice.Common.WinApi.Libs.Structs;

namespace CincoVertice.Common.Ui.Win.Controls.Rtf;

/// <summary>
///     A RichTextBox for plain text that's colored as it's typed: the code editor's and the notes'. Its colors are no
///     step of undo, which it keeps itself (<see cref="CodeUndoHistory" />, RichTextBox's own off), it takes only plain
///     text from the clipboard, and RichTextBox's shortcuts to align the text do nothing. Subclasses color through
///     <see cref="Recolor" />, which leaves the selection and the scroll as they were and draws once.
/// </summary>
public class UndoableRichTextBox : RichTextBox
{
    private readonly CodeUndoHistory _history = new();

    // While undo puts back a text it has recorded already; while a text is put here that is no edit
    private bool _isUndoing;
    private bool _isUnrecorded;

    /// <summary>
    ///     Whether colors are being applied, which selects text: text and selection changes are then none of the user's.
    /// </summary>
    protected bool IsRecoloring { get; private set; }

    /// <summary>Whether undo or redo is putting a text back: no step of its own, but a change of the text.</summary>
    protected bool IsUndoing => _isUndoing;

    /// <summary>Whether a text is being put here that is no edit (<see cref="WithoutRecording" />).</summary>
    protected bool IsUnrecorded => _isUnrecorded;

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

    /// <summary>The clipboard's text, its line breaks as \n, over the selection; nothing when it has none.</summary>
    public virtual void PasteText()
    {
        if (!ReadOnly && Clipboard.ContainsText())
        {
            SelectedText = Clipboard.GetText().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }
    }

    /// <summary>A change of the text, or of the window, that isn't an edit: no step of undo.</summary>
    protected void WithoutRecording(Action change)
    {
        bool was = _isUnrecorded;
        _isUnrecorded = true;

        try
        {
            change();
        }
        finally
        {
            _isUnrecorded = was;
        }
    }

    /// <summary>A new text, that undo starts from.</summary>
    protected void StartText(string text)
    {
        WithoutRecording(() => Text = text);
        _history.Reset(Text);
    }

    /// <summary>
    ///     Applies colors, which select text, drawn once when done, then puts back the selection and where the text was
    ///     scrolled to, unless <paramref name="keepsView" /> is false, when <paramref name="apply" /> chose them.
    ///     Repaints the whole box, or only <paramref name="repainted" />, when given, the area <paramref name="apply" />
    ///     changed: a full repaint at every key blinks what's drawn over the text.
    ///     Drawing is stopped only while shown: turning it on again would show a hidden window behind WinForms' back.
    /// </summary>
    protected void Recolor(Action apply, bool keepsView = true, Func<Rectangle>? repainted = null)
    {
        int selectionStart = SelectionStart;
        int selectionLength = SelectionLength;
        var scroll = default(POINT);

        _ = User32.SendMessage(Handle, User32.EM_GETSCROLLPOS, 0, ref scroll);
        bool isDrawn = User32.IsWindowVisible(Handle);

        if (isDrawn)
        {
            _ = User32.SendMessage(Handle, User32.WM_SETREDRAW, 0, 0);
        }

        IsRecoloring = true;

        try
        {
            apply();

            if (keepsView)
            {
                Select(selectionStart, selectionLength);
                _ = User32.SendMessage(Handle, User32.EM_SETSCROLLPOS, 0, ref scroll);
            }
        }
        finally
        {
            IsRecoloring = false;

            if (isDrawn)
            {
                _ = User32.SendMessage(Handle, User32.WM_SETREDRAW, 1, 0);
            }

            if (repainted is null)
            {
                Invalidate();
            }
            else
            {
                Invalidate(repainted());
            }
        }
    }

    /// <summary>Undo, redo and paste as plain text; RichTextBox's shortcuts to align the text, none.</summary>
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

            case Keys.Control | Keys.L:
            case Keys.Control | Keys.R:
            case Keys.Control | Keys.E:
            case Keys.Control | Keys.J:
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Each color would be a step of its undo, so there's none: CodeUndoHistory does it
        _ = User32.SendMessage(Handle, User32.EM_SETUNDOLIMIT, 0, 0);
    }

    /// <summary>An edit is recorded for undo, then TextChanged raised; while recoloring, neither.</summary>
    protected override void OnTextChanged(EventArgs e)
    {
        if (IsRecoloring)
        {
            return;
        }

        if (!_isUndoing && !_isUnrecorded)
        {
            _history.Record(Text, SelectionStart);
        }

        base.OnTextChanged(e);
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

        _isUndoing = true;

        try
        {
            Select(prefix, text.Length - prefix - suffix);
            SelectedText = replacement;
        }
        finally
        {
            _isUndoing = false;
        }

        // Where the change is, so it can be seen
        Select(prefix + replacement.Length, 0);
        ScrollToCaret();
    }
}
