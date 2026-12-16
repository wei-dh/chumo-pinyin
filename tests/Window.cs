using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

internal sealed partial class Preview
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    void Snapshot(string path)
    {
        glass.UpdateLayout();
        glass.InvalidateMeasure();
        glass.Measure(new Size(1000, 1000));
        glass.Arrange(new Rect(glass.DesiredSize));
        Console.WriteLine("{0} {1}x{2}", Path.GetFileName(path), glass.ActualWidth, glass.ActualHeight);
        Require(!Open || glass.ActualHeight > 220, "选项面板被裁剪");
        Require(gear.ActualWidth >= 40 && gear.Content is System.Windows.Shapes.Path, "齿轮必须是独立图标");
        Require(Open || glass.ActualHeight <= 68, "候选栏出现了第二行");
        var image = new RenderTargetBitmap((int)Math.Ceiling(glass.ActualWidth * 2),
            (int)Math.Ceiling(glass.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        // Supply a neutral desktop behind the translucent view. No screen capture.
        var wallpaper = new DrawingVisual();
        using (DrawingContext drawing = wallpaper.RenderOpen())
        {
            var background = new LinearGradientBrush();
            background.StartPoint = new Point(0, .1);
            background.EndPoint = new Point(1, .85);
            background.GradientStops.Add(new GradientStop(Color.FromRgb(91, 125, 148), 0));
            background.GradientStops.Add(new GradientStop(Color.FromRgb(60, 65, 136), .28));
            background.GradientStops.Add(new GradientStop(Color.FromRgb(103, 89, 139), .61));
            background.GradientStops.Add(new GradientStop(Color.FromRgb(64, 89, 154), 1));
            drawing.DrawRoundedRectangle(background, null, new Rect(glass.RenderSize), 14, 14);
        }
        image.Render(wallpaper);
        image.Render(glass);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (Stream file = File.Create(path)) png.Save(file);
    }

    void TypeCode(string text)
    {
        foreach (char c in text) Press(Key.A + (c - 'a'));
    }

    void Press(Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor),
            Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        editor.RaiseEvent(args);
        Require(args.Handled, "未处理按键 " + key);
    }

    void Check(string path)
    {
        CreateEditor();
        // Create real presentation sources, away from the user's work. Exercise
        // WPF key routing, placement and Show/Hide, including the first keystroke.
        editorWindow.WindowStartupLocation = WindowStartupLocation.Manual;
        editorWindow.Left = -10000;
        editorWindow.ShowInTaskbar = false;
        editorWindow.ShowActivated = false;
        editorWindow.Opacity = 0;
        window.Opacity = 0;
        editorWindow.Show();
        editorWindow.UpdateLayout();
        FocusManager.SetFocusedElement(editorWindow, editor);
        Require(!InputMethod.GetIsInputMethodEnabled(editor), "系统输入法不应抢先处理试打按键");
        var folder = Path.GetDirectoryName(path);
        Require(State == 0 && editor.Text == "" && words.Children.Count == 0, "不应预填联想");
        theme.SelectedIndex = 2;
        TypeCode("nihao");
        Require(window.IsVisible && new WindowInteropHelper(window).Handle != IntPtr.Zero, "未弹出真实候选窗");
        Require(FocusManager.GetFocusedElement(editorWindow) == editor, "候选窗夺取了编辑焦点");
        Require(code == "nihao" && !showingNext && words.Children.Count == 5, "全拼候选错误");
        Snapshot(Path.Combine(folder, "spelling.png"));
        Press(Key.Space);
        Require(editor.Text == "你好" && showingNext, "没有把拼音送入正文");
        Snapshot(path);
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Open, "齿轮未打开面板");
        Snapshot(Path.Combine(folder, "panel.png"));
        trans.Value = 35;
        Require(Math.Abs(glass.Background.Opacity - .65) < .01, "透明度未生效");
        theme.SelectedIndex = 1;
        fontPx.SelectedIndex = 12;
        numbers.IsChecked = false;
        numbers.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Feed(27) && !Open, "无法收起选项");
        ReadSettings();
        Require(trans.Value == 35 && fontPx.SelectedIndex == 12 && numbers.IsChecked == false, "偏好未保存");
        ((Button)words.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(editor.Text == "你好世界", "联想追加失败");
        TypeCode("wo");
        for (int i=0; i<4; i++) Feed(32);
        Require(editor.Text == "你好世界我想去吃饭", "连续联想失败");
        Feed('.');
        Require(editor.Text.EndsWith("吃饭。"), "标点上屏失败");
        editor.Select(2, 2);
        TypeCode("shurufa"); Feed('1');
        Require(editor.Text == "你好输入法我想去吃饭。", "替换选区失败");
        Feed(27);
        Require(!Feed(8) && !Feed(13) && !Feed(32), "空闲时应使用编辑器的正常编辑操作");
        editor.Clear();
        TypeCode("nih"); Feed(8); TypeCode("hao"); Feed(32);
        Require(editor.Text == "你好" && Feed(8) && !Feed(8), "退格或取消联想失败");
        prediction.IsChecked = false;
        prediction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        TypeCode("shijie"); Feed(32);
        Require(editor.Text == "你好世界" && State == 0, "停用联想也应能正常打字");
        TypeCode("abc"); Feed(13);
        Require(editor.Text.EndsWith("abc"), "回车原文失败");
        Require(!File.ReadAllText(settingsFile).Contains("你好"), "不得保存试打内容");
        Require(!window.IsVisible, "空闲状态应隐藏弹窗");
        prediction.IsChecked = true;
        prediction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Close();
        editorWindow.Close();
        Console.WriteLine("Editor, preedit, click, selection, punctuation, cancellation and prediction checks passed.");
    }
}
