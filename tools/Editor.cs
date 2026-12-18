using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

internal sealed partial class Preview
{
    Window editorWindow;
    TextBox editor;
    bool inserting;
    int readingStart = -1;
    string displayed;
    System.Windows.Shapes.Path readingLine;

    // WPF suspends its dispatcher inside a change block. Finish the block
    // before returning from each keystroke. Remove the previous temporary
    // edit before writing the next one, so Undo never walks through syllables.
    void ReplaceReading(string value, bool finish)
    {
        inserting = true;
        try
        {
            if (readingStart >= 0)
            {
                int at = readingStart;
                int length = displayed.Length;
                readingStart = -1;
                displayed = null;
                if (editor.Undo()) editor.CaretIndex = at;
                else
                {
                    editor.Select(at, length);
                    editor.SelectedText = "";
                }
            }
            if (value.Length == 0) return;
            int start = editor.SelectionStart;
            using (editor.DeclareChangeBlock())
            {
                editor.SelectedText = value;
                editor.CaretIndex = start + value.Length;
            }
            if (!finish) { readingStart = start; displayed = value; }
            editor.ScrollToLine(editor.GetLineIndexFromCharacterIndex(editor.CaretIndex));
        }
        finally { inserting = false; }
    }

    void UpdateReading()
    {
        // Match the Windows service: a selection remains intact until commit.
        floatingReading = preedit.Length > 0 && readingStart < 0 && editor.SelectionLength > 0;
        if (floatingReading) return;
        if (preedit.Length > 0)
        {
            if (preedit != displayed) ReplaceReading(preedit, false);
        }
        else if (readingStart >= 0)
        {
            ReplaceReading("", true);
            readingLine.Data = null;
        }
    }

    void UnderlineReading()
    {
        readingLine.Data = null;
        if (readingStart < 0 || !editor.IsVisible) return;
        var lines = new GeometryGroup();
        int end = readingStart + displayed.Length;
        for (int pos = readingStart; pos < end; )
        {
            int line = editor.GetLineIndexFromCharacterIndex(pos);
            if (line < 0) break;
            int last = Math.Min(end, editor.GetCharacterIndexFromLineIndex(line) + editor.GetLineLength(line));
            if (last <= pos) break;
            Rect a = editor.GetRectFromCharacterIndex(pos);
            Rect b = editor.GetRectFromCharacterIndex(last - 1, true);
            if (!a.IsEmpty && !b.IsEmpty && a.Bottom > 0 && a.Bottom <= editor.ActualHeight)
                lines.Children.Add(new LineGeometry(a.BottomLeft, b.BottomLeft));
            pos = last;
        }
        readingLine.Data = lines;
    }

    // The document lives in its own window, like an ordinary target application.
    // Bar.xaml is exactly the same popup used by the system service.
    void CreateEditor()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Editor.xaml"))
            editorWindow = (Window)XamlReader.Load(stream);
        editor = (TextBox)editorWindow.FindName("Editor");
        readingLine = (System.Windows.Shapes.Path)editorWindow.FindName("ReadingLine");
        editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(
            delegate { if (readingStart >= 0) UnderlineReading(); }));
        var copy = (Button)editorWindow.FindName("Copy");
        var guide = (TextBlock)editorWindow.FindName("Guide");
        insert = delegate(string text) { ReplaceReading(text, true); };
        refresh = delegate {
            UpdateReading();
            UnderlineReading();
            guide.Visibility = editor.Text.Length == 0 && State == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!editorWindow.IsVisible) return;
            if (State == 0) { window.Hide(); return; }
            editor.UpdateLayout();
            int at = readingStart >= 0 ? readingStart : editor.CaretIndex;
            Rect caret = editor.GetRectFromCharacterIndex(at);
            Rect end = editor.GetRectFromCharacterIndex(editor.CaretIndex);
            if (!end.IsEmpty && (caret.IsEmpty || end.Bottom > caret.Bottom)) caret = end;
            Place(editor.PointToScreen(caret.IsEmpty ? new Point(0, 28) : caret.BottomLeft));
        };
        ((Button)editorWindow.FindName("Erase")).Click += delegate { Reset(); editor.Clear(); editor.Focus(); refresh(); };
        ((Button)editorWindow.FindName("Options")).Click += delegate { editor.Focus(); ShowPanel(!Open); };
        copy.Click += delegate {
            if (readingStart >= 0) Reset();
            if (editor.Text.Length > 0)
            {
                try { Clipboard.SetText(editor.Text); copy.Content = "已复制"; }
                catch (System.Runtime.InteropServices.ExternalException) { copy.Content = "请重试"; }
            }
            editor.Focus();
        };
        editor.TextChanged += delegate {
            copy.Content = "复制";
            guide.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!inserting) personal.BreakChain();
            if (!inserting && State != 0)
            {
                // A separate document edit owns the top of the undo stack.
                readingStart = -1;
                displayed = null;
                Reset();
            }
        };
        editor.PreviewMouseDown += delegate { Reset(); refresh(); };
        editor.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
            e.Handled = EditorKey(e.Key, Keyboard.Modifiers);
        };
        editorWindow.LocationChanged += delegate { if (State != 0) refresh(); };
        editorWindow.SizeChanged += delegate { if (State != 0) refresh(); };
        editorWindow.Deactivated += delegate { Reset(); refresh(); };
        editorWindow.Activated += delegate {
            if (State == 0) { ReadSettings(); lastSaved = Settings(); }
        };
        editorWindow.ContentRendered += delegate { editor.Focus(); };
    }

    bool EditorKey(Key key, ModifierKeys mods)
    {
        if (key == Key.OemComma && mods == ModifierKeys.Control) return Feed(Options);
        if (mods == ModifierKeys.Shift && (key == Key.D1 || key == Key.OemQuestion || key == Key.OemSemicolon))
            return Feed(key == Key.D1 ? '!' : key == Key.OemQuestion ? '?' : ':');
        if (key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl) return false;
        if (mods != ModifierKeys.None || Keyboard.IsKeyToggled(Key.CapsLock))
        {
            Reset();
            return false;
        }
        if (key >= Key.A && key <= Key.Z) return Feed('a' + (key - Key.A));
        if (key == Key.OemComma) return Feed(',');
        if (key == Key.OemPeriod) return Feed('.');
        if (key == Key.OemSemicolon) return Feed(';');
        if (State == 0) { personal.BreakChain(); return false; }
        if (key >= Key.D1 && key <= Key.D5) return Feed('1' + (key - Key.D1));
        if (key >= Key.NumPad1 && key <= Key.NumPad5) return Feed('1' + (key - Key.NumPad1));
        if (key == Key.OemQuotes) return Feed('\'');
        if (key == Key.OemPlus || key == Key.PageDown) return Feed('=');
        if (key == Key.OemMinus || key == Key.PageUp) return Feed('-');
        if (key == Key.Escape) return Feed(27);
        if (key == Key.Back) return Feed(8);
        if (key == Key.Return) return Feed(13);
        if (key == Key.Space) return Feed(32);
        Reset();
        return false;
    }

    void RunEditor(Application application)
    {
        CreateEditor();
        application.MainWindow = editorWindow;
        editorWindow.Closed += delegate { WriteSettings(); window.Close(); application.Shutdown(); };
        application.Run(editorWindow);
    }
}
