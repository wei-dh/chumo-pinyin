using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

internal sealed partial class Preview
{
    Window editorWindow;
    TextBox editor;
    bool inserting;

    // The document lives in its own window, like an ordinary target application.
    // Bar.xaml is exactly the same popup used by the system service.
    void CreateEditor()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Editor.xaml"))
            editorWindow = (Window)XamlReader.Load(stream);
        editor = (TextBox)editorWindow.FindName("Editor");
        var copy = (Button)editorWindow.FindName("Copy");
        var guide = (TextBlock)editorWindow.FindName("Guide");
        insert = delegate(string text) {
            inserting = true;
            try
            {
                int start = editor.SelectionStart;
                editor.SelectedText = text;
                editor.CaretIndex = start + text.Length;
                editor.ScrollToLine(editor.GetLineIndexFromCharacterIndex(editor.CaretIndex));
            }
            finally { inserting = false; }
        };
        refresh = delegate {
            guide.Visibility = editor.Text.Length == 0 && State == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!editorWindow.IsVisible) return;
            if (State == 0) { window.Hide(); return; }
            editor.UpdateLayout();
            Rect caret = editor.GetRectFromCharacterIndex(editor.CaretIndex);
            Place(editor.PointToScreen(caret.IsEmpty ? new Point(0, 28) : caret.BottomLeft));
        };
        ((Button)editorWindow.FindName("Erase")).Click += delegate { Reset(); editor.Clear(); editor.Focus(); refresh(); };
        ((Button)editorWindow.FindName("Options")).Click += delegate { editor.Focus(); ShowPanel(!Open); };
        copy.Click += delegate {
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
            if (!inserting && State != 0) Reset();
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
            if (State != 0) Reset();
            return false;
        }
        if (key >= Key.A && key <= Key.Z) return Feed('a' + (key - Key.A));
        if (key == Key.OemComma) return Feed(',');
        if (key == Key.OemPeriod) return Feed('.');
        if (key == Key.OemSemicolon) return Feed(';');
        if (State == 0) return false;
        if (key >= Key.D1 && key <= Key.D5) return Feed('1' + (key - Key.D1));
        if (key >= Key.NumPad1 && key <= Key.NumPad5) return Feed('1' + (key - Key.NumPad1));
        if (key == Key.OemQuotes) return Feed('\'');
        if (key == Key.OemPlus || key == Key.OemMinus) return Feed(key == Key.OemPlus ? '=' : '-');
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
