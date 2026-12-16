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

    TextBlock WordAt(int index)
    {
        var cell = (Grid)((Button)words.Children[index]).Content;
        var content = (StackPanel)cell.Children[0];
        return (TextBlock)content.Children[content.Children.Count - 1];
    }

    void CheckStrip()
    {
        var strip = Get<Grid>("Strip");
        Require(glass.CornerRadius == new CornerRadius(0) && panel.CornerRadius == new CornerRadius(0)
            && glass.BorderThickness == new Thickness(0), "候选栏不能有圆角或外边框");
        Require(glass.Width >= Math.Min(582, widthLimit) && glass.Width <= widthLimit && strip.MinHeight == 68 && strip.ColumnDefinitions.Count == 4,
            "单行尺寸或齿轮分隔发生变化");
        Require(Open || glass.ActualHeight == strip.ActualHeight, "背景越过横线");
        foreach (var name in new[] { "TopLine", "BottomLine" })
        {
            var line = Get<Border>(name);
            Point at = line.TranslatePoint(new Point(), glass);
            double expected = name == "TopLine" ? 0 : strip.ActualHeight - line.ActualHeight;
            Require(line.Height == 1 && line.Opacity == .35 && line.Background == window.Resources["Ink"],
                "上下线应使用文字色、1 像素线宽和 35% 不透明度");
            Require(at.X == 0 && Math.Abs(at.Y - expected) < .01 && line.ActualWidth == glass.ActualWidth,
                "上下线必须在直角处贴边");
        }
        var first = (Grid)((Button)words.Children[0]).Content;
        for (int i = 0; i < words.Children.Count; ++i)
        {
            var word = WordAt(i);
            Require(word.FontSize == 16 + fontPx.SelectedIndex && word.TextTrimming == TextTrimming.None &&
                word.ActualWidth > 0 && word.ActualHeight <= strip.ActualHeight, "候选字号或完整性错误");
        }
        var active = (Border)first.Children[1];
        Require(active.CornerRadius == new CornerRadius(0) && active.Height == 3 &&
            Math.Abs(active.TranslatePoint(new Point(0, active.ActualHeight), glass).Y - strip.ActualHeight) < .01,
            "首选高亮应贴住下沿");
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
        CheckStrip();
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
            drawing.DrawRectangle(background, null, new Rect(glass.RenderSize));
        }
        image.Render(wallpaper);
        image.Render(glass);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (Stream file = File.Create(path)) png.Save(file);
    }

    // Capture only the isolated TSF fixture, never an application or the desktop.
    void CheckServiceFrame(string committed)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        if (code == "nihao") Snapshot(Path.Combine(dir, "tsf-spelling.png"));
        if (code == "jintianwanshangwomenyiqiquchifanba") Snapshot(Path.Combine(dir, "tsf-sentence.png"));
        if (code == "shurufa") Require(floating.IsOpen && floatingReading, "替换选区时应显示独立拼音提示");
        if (code == "vcs" && pageStart == 0) Snapshot(Path.Combine(dir, "tsf-long.png"));
        if (committed != "你好") return;
        Snapshot(Path.Combine(dir, "tsf-preview.png"));
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Snapshot(Path.Combine(dir, "tsf-panel.png"));
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
        // A real keyboard returns control to WPF after each key. Rendering
        // only after the whole word misses cross-event edit transactions.
        var frame = new System.Windows.Threading.DispatcherFrame();
        editor.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
            new Action(delegate { frame.Continue = false; }));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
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
        string initialSettings = Settings();
        Require(initialSettings == "48,1,2,0,5,1,1", "初始样式没有采用深色磨砂和 21 px 字号");
        TypeCode("nihao");
        Require(window.IsVisible && new WindowInteropHelper(window).Handle != IntPtr.Zero, "未弹出真实候选窗");
        Require(FocusManager.GetFocusedElement(editorWindow) == editor, "候选窗夺取了编辑焦点");
        Require(code == "nihao" && !showingNext && words.Children.Count == 5, "全拼候选错误");
        Require(preedit == "ni'hao" && editor.GetLineText(0) == preedit && editor.CaretIndex == preedit.Length &&
            !nextMark.IsVisible && !floating.IsOpen && readingLine.Data != null && !readingLine.Data.IsEmpty(),
            "拼音应在正文光标处");
        Snapshot(Path.Combine(folder, "spelling.png"));
        Press(Key.Space);
        Require(editor.Text == "你好" && showingNext && nextMark.IsVisible && readingLine.Data == null,
            "没有把拼音送入正文");
        Snapshot(path);
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Open, "齿轮未打开面板");
        Snapshot(Path.Combine(folder, "panel.png"));
        Press(Key.Escape);
        Press(Key.Escape);
        editor.Select(0, 2);
        TypeCode("shi");
        Require(floating.IsOpen && editor.SelectedText == "你好" && editor.Text == "你好",
            "替换选区时保留原文，在候选栏外显示拼音");
        Press(Key.PageDown);
        Require(ime.Page == 1, "引擎下一页");
        Press(Key.PageUp);
        Require(ime.Page == 0, "引擎上一页");
        Press(Key.Escape);
        Require(editor.Text == "你好" && editor.SelectedText == "你好", "取消时应还原选区");
        editor.CaretIndex = 1;
        TypeCode("shijie");
        Require(editor.Text == "你shi'jie好", "行内拼音不应改变两侧正文");
        Press(Key.Escape);
        Require(editor.Text == "你好" && editor.CaretIndex == 1, "取消只应移除拼音");
        TypeCode("shijie");
        Press(Key.Space);
        Reset();
        Require(editor.Text == "你世界好" && editor.Undo() && editor.Text == "你好", "一次撤销应只移除刚选的词");
        editor.Clear();
        TypeCode("jintianwanshangwomenyiqiquchifanba");
        Require(preedit.Replace("'", "") == code && editor.GetLineText(0) == preedit, "长拼音被截断");
        Snapshot(Path.Combine(folder, "sentence.png"));
        Press(Key.Back);
        Require(preedit.Replace("'", "") == code, "长拼音退格");
        Press(Key.Escape);
        Require(editor.Text == "", "取消后有残留拼音");
        TypeCode("vcs");
        Require(pageCount == 5 && pageEnd < pageCount && glass.Width > NormalWidth, "长词应扩宽并分页");
        Snapshot(Path.Combine(folder, "long.png"));
        string[] all = ime.Candidates();
        int seen = 0;
        do
        {
            Require(pageStart == seen, "候选分页遗漏或重复");
            for (int i = 0; i < words.Children.Count; ++i) Require(WordAt(i).Text == all[seen++], "翻页顺序");
            if (seen < all.Length) Press(Key.PageDown);
        } while (seen < all.Length);
        while (pageStart != 0)
        {
            int old = pageStart;
            Press(Key.PageUp);
            Require(pageStart < old, "上一页未移动");
        }
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        int selected = pageStart;
        Require(selected > 0, "箭头翻页失败");
        Press(Key.Space);
        Require(editor.Text == all[selected], "翻页后空格选词错误");
        Reset();
        editor.Clear();
        TypeCode("vcs");
        Press(Key.OemPlus);
        ((Button)words.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(editor.Text == all[selected], "翻页后鼠标选词错误");
        Reset();
        editor.Clear();
        TypeCode("vcc");
        Snapshot(Path.Combine(folder, "wrapped.png"));
        Require(WordAt(0).Text.EndsWith("看日落。") && Get<Grid>("Strip").ActualHeight > 68, "超长单项应换行");
        Press(Key.Escape);
        TypeCode("jintianwanshangwomenyiqiquchifanbajintianwanshangwomenyiqiquchifanba");
        Require(code.Length > 64 && preedit.Replace("'", "") == code && editor.LineCount >= 2, "长拼音应随正文换行");
        Press(Key.Escape);
        TypeCode("nihao");
        Press(Key.Space);
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
        Require(showingNext && !EditorKey(Key.Return, ModifierKeys.None) && State == 0 &&
            editor.Text == "你好世界", "联想时回车应收起候选并交给编辑器");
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
        numbers.IsChecked = true;
        TypeCode("vcs");
        Require(WordAt(0).FontSize == 28 && pageEnd < 5, "字号应固定为 28 px");
        Snapshot(Path.Combine(folder, "large.png"));
        Press(Key.Escape);
        window.Close();
        editorWindow.Close();
        // Run the service comparison with the same preferences as the editor snapshots.
        File.WriteAllText(settingsFile, initialSettings);
        Console.WriteLine("Editor, preedit, click, selection, punctuation, cancellation and prediction checks passed.");
    }
}
