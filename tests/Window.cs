using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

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
        if (code == "vclip")
        {
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ChooseSample();
            ClickControl("PasteSelection");
        }
        if (code == "nihao") Snapshot(Path.Combine(dir, "tsf-spelling.png"));
        if (showingNext && ime.Page == 1 && WordAt(0).Text == "请问")
            Snapshot(Path.Combine(dir, "tsf-next.png"));
        if (code == "jintianwanshangwomenyiqiquchifanba") Snapshot(Path.Combine(dir, "tsf-sentence.png"));
        if (code == "shurufa") Require(floating.IsOpen && floatingReading, "替换选区时应显示独立拼音提示");
        if (code == "vcs" && pageStart == 0) Snapshot(Path.Combine(dir, "tsf-long.png"));
        if (committed != "你好") return;
        Snapshot(Path.Combine(dir, "tsf-preview.png"));
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Snapshot(Path.Combine(dir, "tsf-panel.png"));
        ChooseSample(dir, "tsf-");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    static ClipPage SampleClips()
    {
        var page = new ClipPage();
        page.Add(new ClipItem("今天我们一起去图书馆学习，晚上六点见！"));
        page.Add(ClipItem.FileName(@"C:\Private\项目计划 v2.docx"));
        page.Add(ClipItem.FileName(@"D:\Images\山间日落.jpg"));
        page.Add(new ClipItem("会议室 B302\r\n请带上笔记本。"));
        return page;
    }

    void ClickControl(string name)
    {
        Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    void PickToken(string token)
    {
        foreach (Button b in Get<WrapPanel>("Tokens").Children)
            if (AutomationProperties.GetName(b) == token)
            {
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }
        throw new Exception("没有可选的词 " + token);
    }

    void ClickClipAction(int index, int action)
    {
        var row = (Border)Get<StackPanel>("ClipRows").Children[index];
        var buttons = (StackPanel)((Grid)row.Child).Children[2];
        ((Button)buttons.Children[action]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    void ChooseSample(string dir = null, string prefix = "")
    {
        ClickControl("ClipTab");
        Require(Get<StackPanel>("ClipRows").Children.Count == 4, "剪贴板列表");
        if (dir != null) Snapshot(Path.Combine(dir, prefix + "clipboard.png"));
        ClickClipAction(0, 0);
        Require(!Get<Button>("PasteSelection").IsEnabled, "未选时不应粘贴");
        // Chinese segmentation dictionaries differ between Windows images.
        // The same input can always be selected in character mode.
        var words = ClipWords.Split(splitSource, false);
        if (!words.Contains("图书馆") || !words.Contains("今天") || !words.Contains("去"))
        {
            ClickControl("ByChar");
            foreach (char c in "图书馆去今天") PickToken(c.ToString());
        }
        else { PickToken("图书馆"); PickToken("去"); PickToken("今天"); }
        Require(chosenText == "今天去图书馆", "乱序选择应保持原文顺序");
        if (dir != null) Snapshot(Path.Combine(dir, prefix + "split.png"));
    }

    void CheckClips()
    {
        var frame = new DispatcherFrame();
        Exception error = null;
        window.Dispatcher.BeginInvoke(new Action(async delegate {
            try { await CheckDataFormats(); }
            catch (Exception ex) { error = ex; }
            finally { frame.Continue = false; }
        }));
        Dispatcher.PushFrame(frame);
        if (error != null) throw error;
        var page = SampleClips();
        Require(page.Items[1].Value == "项目计划 v2.docx" && page.Items[1].Kind == "文件" &&
            page.Items[2].Value == "山间日落.jpg" && page.Items[2].Kind == "图片", "不得保留文件路径");
        page.Add(new ClipItem(page.Items[0].Value));
        Require(page.Items.Count == 4, "当前文字与历史重复");
        const string mixed = "中英  Hello, world!\r\n12.50\t👍🏽👩‍💻e\u0301";
        foreach (bool chars in new[] { false, true })
            Require(String.Concat(ClipWords.Split(mixed, chars)) == mixed, "分词后必须能逐字还原");
        Require(ClipWords.Split(mixed, true).Contains("👩‍💻") && ClipWords.Split(mixed, true).Contains("👍🏽"),
            "不应将组合表情拆开");
        editor.Text = "左旧右";
        editor.Select(1, 1);
        Require(EditorKey(Key.OemComma, ModifierKeys.Control), "设置快捷键未生效");
        ChooseSample();
        ClickControl("ByChar");
        Require(chosenText == "今天去图书馆", "切到按字后丢失选择");
        PickToken("天");
        Require(chosenText == "今去图书馆", "取消选择");
        ClickControl("PickNone");
        ClickControl("PickAll");
        Require(chosenText == page.Items[0].Value, "全选不能丢失标点");
        ClickControl("PickNone");
        PickToken("今"); PickToken("天");
        ClickControl("PasteSelection");
        Require(editor.Text == "左今天右" && State == 0 && !window.IsVisible && pendingPaste == null &&
            Get<StackPanel>("ClipRows").Children.Count == 0, "粘贴应仅替换选区并释放列表");
        Require(editor.Undo() && editor.Text == "左旧右", "剪贴板粘贴应只需一次撤销");
        editor.Clear();
        TypeCode("ni");
        ClickControl("Gear");
        ClickControl("ClipTab");
        ClickClipAction(3, 1);
        Require(editor.Text == page.Items[3].Value && State == 0, "整段粘贴应替换未上屏拼音并保留换行");
        editor.Clear();
        ClickControl("Gear");
        ClickControl("ClipTab");
        ClickClipAction(2, 0);
        Require(editor.Text == "山间日落.jpg", "粘贴文件名不应泄露路径");
        editor.Clear();
        ClickControl("Gear");
        ClickControl("ClipTab");
        BeginSplit(new String('甲',254) + "👩‍💻后");
        Require(clipBreaks[1] == 254, "不应在组合表情中间分页");
        ClickControl("PickAll");
        ClickControl("ClipNext");
        Require(chosenText == splitSource, "长文本翻页或表情边界");
        ClickControl("ClipBack");
        BeginSplit(new String('字', 4097));
        ClickControl("PickAll");
        Require(!Get<Button>("PasteSelection").IsEnabled, "超长粘贴必须提示，不能静默截断");
        Reset();
        Require(!Feed(PasteCommand) && editor.Text == "" && chosenText == null, "失焦后不能粘贴");
        Console.WriteLine("Clipboard names, composition, selection, Unicode, pagination and paste passed.");
    }

    static async Task CheckDataFormats()
    {
        const string sample = "初墨测试\r\n第二行";
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(sample);
        var history = new ClipPage();
        await history.AddHistory(package.GetView(), true, DateTimeOffset.Now);
        Require(history.Items.Count == 1 && history.Items[0].Value == sample, "无法读取 WinRT 文字格式");

        // Only the disposable GitHub-hosted runner may use a live clipboard.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return;
        Clipboard.SetText(sample);
        var page = await ClipPage.Read(CancellationToken.None);
        Require(page.Items.Count > 0 && page.Items[0].Value == sample, "系统剪贴板文字");
        var files = new System.Collections.Specialized.StringCollection();
        files.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "clipboard.png"));
        files.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Chumo.exe"));
        Clipboard.SetFileDropList(files);
        page = await ClipPage.Read(CancellationToken.None);
        Require(page.Items.Count > 1 && page.Items[0].Value == "clipboard.png" &&
            page.Items[1].Value == "Chumo.exe", "系统剪贴板多文件");
        Clipboard.SetImage(new WriteableBitmap(4,4,96,96,PixelFormats.Bgra32,null));
        page = await ClipPage.Read(CancellationToken.None);
        Require(page.Items.Count > 0 && page.Items[0].Kind == "图片" && page.Items[0].Generated, "无文件名位图");
        Console.WriteLine("Native clipboard text, file drop and bitmap passed on disposable runner.");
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

    void CheckLearning(string folder)
    {
        Reset();
        editor.Clear();
        Require(personal.Clear(), "初始化隔离学习文件");
        Action<string> type = keys => { foreach (char c in keys) Require(Feed(c), "学习测试按键"); };
        for (int i = 0; i < 3; ++i)
        {
            type("chumo");
            Require(WordAt(0).Text == "触摸", "不足三次不应改变首选");
            type("4zhoubao ");
            Require(editor.Text.EndsWith("初墨周报"), "两次选词上屏");
            Reset();
        }
        type("chumo");
        Require(WordAt(0).Text == "初墨" && ime.Candidates().Count(x => x == "初墨") == 1, "常用词前移去重");
        type(" ");
        Require(WordAt(0).Text == "周报" && showingNext, "分开输入应学会接续");
        Reset();
        type("chumozhoubao");
        Require(WordAt(0).Text == "初墨周报", "连续选择的词应加入全拼词库");
        type(" ");
        Require(editor.Text.EndsWith("初墨周报"), "学习词无法上屏");
        Reset();
        for (int i = 0; i < 3; ++i) { type("xiangmuzhoubao "); Reset(); }
        type("xiangmu ");
        Require(WordAt(0).Text == "周报", "整词学习未生成接续");
        Reset();
        for (int i = 0; i < 3; ++i) { type("nihao 3"); Reset(); }
        type("nihao ");
        Require(WordAt(0).Text == "世界", "反复选择联想词应前移");
        Reset();
        personal.Flush();
        Require(!personal.SaveError && !File.ReadAllText(Path.Combine(folder, "frequent.bin")).Contains("周报"),
            "学习数据必须由当前账户保护");
        type("chumo");
        ShowPanel(true);
        learning.IsChecked = false;
        learning.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(WordAt(0).Text == "触摸", "暂停时应立即停用个性化词库");
        ShowPanel(false);
        Reset();
        ReadSettings();
        Require(learning.IsChecked == false, "暂停学习未保存");
        for (int i = 0; i < 3; ++i) { type("xiangmu jihua "); Reset(); }
        ShowPanel(true);
        learning.IsChecked = true;
        learning.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShowPanel(false);
        type("xiangmu ");
        Require(WordAt(0).Text == "周报", "重新加载学习记录");
        Reset();
        ShowPanel(true);
        ClickControl("ClearLearning");
        Require(personal.Words > 0, "第一次点击不应清空");
        ClickControl("ClearLearning");
        Require(personal.Words == 0 && personal.Pairs == 0, "确认清空失败");
        ShowPanel(false);
        for (int i = 0; i < 3; ++i) { type("chumo4"); Reset(); type("zhoubao "); Reset(); }
        type("chumo ");
        Require(WordAt(0).Text == "拼音", "清空后或切换窗口不应串联");
        Reset();
        Require(personal.Clear(), "还原隔离词库");
        var peer = new PersonalLexicon(ime, folder);
        peer.Configure(true);
        personal.Select("xiangmu", "项目", "phrase");
        personal.Select("xiangmu", "项目", "phrase");
        peer.Select("xiangmu", "项目", "phrase");
        personal.Flush();
        peer.Flush();
        Require(!peer.SaveError && peer.Words == 1, "试打与系统版应合并增量");
        peer.Select("xiangmu", "项目", "phrase");
        Require(personal.Clear(), "共享学习文件清空失败");
        peer.Flush();
        Require(peer.Words == 0 && peer.Pairs == 0, "较早会话不应恢复已清空的记录");
        for (int i = 0; i < 3; i++)
        {
            personal.Select("nihao", "你好", "chumo_correction");
            personal.Select("vcs", "私人短语", "user_table");
            personal.Select("csdy", "私人短语", "user_table");
            personal.Select("abc", "abc", "phrase");
            personal.Select("vsd", "收到", "chumo");
        }
        Require(personal.Words == 0 && personal.Pairs == 0, "指令、纠错和私人短语不应进入个人词库");
        editor.Clear();
        Console.WriteLine("Personal dictionary, word pairs, compounds, persistence, pause and reset passed.");
    }

    static void CheckEarlyDisconnect()
    {
        string name = "ChumoPinyin.Probe." + Guid.NewGuid().ToString("N");
        // Reproduce the installer finding the host PID and immediately closing
        // its handle before the service thread has started waiting.
        for (int i = 0; i < 3; ++i)
        using (var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 256, 16384))
        {
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut))
            {
                client.Connect(1000);
                if (i == 2)
                {
                    client.WriteByte(42);
                    Require(AcceptClient(server) && server.ReadByte() == 42, "探测断开后无法收取正常请求");
                    break;
                }
            }
            Require(!AcceptClient(server), "提前关闭的探测连接应被丢弃");
        }
        Console.WriteLine("Early disconnect and subsequent pipe request passed.");
    }

    static Button RowAction(DependencyObject root, string tag)
    {
        var button = root as Button;
        if (button != null && (string)button.Tag == tag) return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
        {
            var found = RowAction(VisualTreeHelper.GetChild(root, i), tag);
            if (found != null) return found;
        }
        return null;
    }

    static void CaptureLexicon(Window view, string path)
    {
        view.UpdateLayout();
        var root = (FrameworkElement)view.Content;
        var image = new RenderTargetBitmap((int)root.ActualWidth * 2, (int)root.ActualHeight * 2,
            192, 192, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (Stream file = File.Create(path)) png.Save(file);
    }

    void CheckLexicon(string folder, string shots)
    {
        Require(Get<Button>("OpenLexicon") != null, "未找到个人词库入口");
        Require(personal.Clear(), "测试个人词库初始化失败");
        uint pid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        using (var marker = new Mutex(false, @"Local\ChumoPinyin.Lexicon." + pid))
        {
            editingLexicon = LexiconWindow.IsManager(pid);
            Require(editingLexicon, "未能识别个人词库窗口");
            for (int i = 0; i < 3; ++i) { TypeCode("nihao"); Press(Key.Space); Reset(); }
            Require(personal.Words == 0, "在词库内搜索不应增加初墨学习次数");
            editingLexicon = false;
        }
        editor.Clear();
        for (int i = 0; i < 5; ++i)
        {
            personal.BreakChain();
            personal.Select("chumo", "初墨", "phrase");
            personal.Select("zhoubao", "周报", "phrase");
        }
        for (int i = 0; i < 3; ++i)
        {
            personal.BreakChain();
            personal.Select("xiangmu", "项目", "phrase");
            personal.Select("jinzhan", "进展", "phrase");
        }
        personal.BreakChain();
        personal.Select("yici", "一次", "phrase");
        personal.Flush();
        var client = new PersonalLexicon(null, folder);
        Require(client.Reload() && client.Entries().Length == 8, "未达到门槛的选择不应显示");
        Require(client.Save(null, false, "chumo", "初墨") != null && client.Save(null, true, "相同", "相同") != null &&
            client.Save(null, false, "vcs", "指令") != null && client.Save(null, true, "项目", "12") != null &&
            client.Save(null, false, "u", "无法匹配") != null && client.Save(null, false, "ia", "无效拼音") != null,
            "无效或重复的词条未拦截");
        Require(client.Save(null, false, "xing he", "星禾") == null, "保存手动常用词");
        var view = new LexiconWindow(folder, true).View;
        view.ShowActivated = view.ShowInTaskbar = false;
        view.Opacity = 0;
        view.WindowStartupLocation = WindowStartupLocation.Manual;
        view.Left = -10000;
        view.Show();
        Action<Button> click = button => {
            Require(button != null && button.IsEnabled, "词库按钮不可用");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.UpdateLayout();
        };
        Action<string> hit = name => click((Button)view.FindName(name));
        var list = (ItemsControl)view.FindName("Rows");
        var search = (TextBox)view.FindName("Search");
        var first = (TextBox)view.FindName("First");
        var second = (TextBox)view.FindName("Second");
        var overlay = (Grid)view.FindName("Overlay");
        Action<string> action = tag => { view.UpdateLayout(); click(RowAction(list, tag)); };
        hit("Refresh");
        Require(list.Items.Count == 7, "词库列表缺少学习词或手动词");
        CaptureLexicon(view, Path.Combine(shots, "lexicon.png"));
        hit("Add");
        Require(!InputMethod.GetIsInputMethodEnabled(first) && InputMethod.GetIsInputMethodEnabled(second), "拼音和中文输入模式");
        first.Text = "bad!"; second.Text = "星图";
        hit("Save");
        Require(overlay.IsVisible && ((TextBlock)view.FindName("Error")).Text.Length > 0, "非法拼音应提示并保留输入");
        first.Text = "Xing'Tu"; second.Text = "星途";
        hit("Save");
        Require(!overlay.IsVisible && ((Button)view.FindName("Next")).IsEnabled, "添加词条后没有分页");
        hit("Next");
        Require(list.Items.Count == 1, "末页不正确");
        search.Text = "星途";
        action("Edit");
        Require(first.Text == "xingtu" && second.Text == "星途", "没有加载原词条");
        first.Text = "xinghe"; second.Text = "星禾";
        hit("Save");
        Require(overlay.IsVisible, "不应覆盖同名手动词");
        first.Text = "xingchen"; second.Text = "星宸";
        hit("Save");
        hit("Pairs");
        Require(list.Items.Count == 2, "未显示已学联想词");
        hit("Add");
        Require(InputMethod.GetIsInputMethodEnabled(first), "联想上文应能输入汉字");
        first.Text = "星宸"; second.Text = "计划";
        CaptureLexicon(view, Path.Combine(shots, "lexicon-add.png"));
        hit("Save");
        personal.Configure(false);
        TypeCode("xingchen");
        Require(WordAt(0).Text == "星宸", "暂停学习时仍应匹配手动拼音");
        Press(Key.Space);
        Require(WordAt(0).Text == "计划", "手动联想没有优先出现");
        Reset();
        personal.Configure(true);
        search.Text = "周报";
        action("Edit");
        Require(first.Text == "初墨", "联想搜索未命中上文");
        first.Text = "星宸"; second.Text = "日报";
        hit("Save");
        search.Text = "日报";
        action("Delete");
        hit("Cancel");
        Require(list.Items.Count == 1, "取消删除修改了词库");
        action("Delete");
        hit("Save");
        Require(list.Items.Count == 0, "删除联想失败");
        hit("Terms");
        personal.Configure(true);
        personal.Select("chumo", "初墨", "phrase");
        search.Text = "CHUMO";
        action("Delete");
        Require(((TextBlock)view.FindName("Summary")).Text.EndsWith("初墨"), "拼音搜索删除未命中");
        hit("Save");
        personal.Flush();
        Require(!personal.Entries().Any(e => e.Id == "chumo\t初墨"), "旧进程恢复了已删除学习词");
        search.Text = "星宸";
        action("Delete");
        hit("Save");
        view.Close();
        Require(client.Reload() && !client.Entries().Any(e => e.Text == "星宸" || e.Text == "星途" ||
            e.Text == "日报" || e.Id == "初墨\t周报"), "修改或删除后仍有旧词条");
        Require(personal.Clear() && personal.Entries().Length == 2 && personal.Entries().All(e => e.IsManual),
            "清空学习不应误删手动词条");
        var stale = personal.Entries()[0];
        foreach (var entry in personal.Entries()) Require(client.Delete(entry) == null, "删除手动词条失败");
        Require(personal.Delete(stale) != null && personal.Reload() && personal.Entries().Length == 0, "过期窗口重写了词库");
        var light = new LexiconWindow(folder, false).View;
        Require(((TextBlock)light.FindName("Empty")).Text.Length > 0, "浅色空状态");
        light.Close();
        editor.Clear();
        Console.WriteLine("Personal lexicon UI, editing, deletion, search, persistence and live suggestions passed.");
    }

    void Check(string path)
    {
        CheckEarlyDisconnect();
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
        Require(initialSettings == "48,1,2,0,5,1,1,1,1", "默认外观及联想、纠错、学习开关");
        File.WriteAllText(settingsFile, "35,1,2,0,5,1,1");
        ReadSettings();
        Require(trans.Value == 35 && ime.CorrectionEnabled && learning.IsChecked == true, "旧配置保留设置并开启学习");
        File.WriteAllText(settingsFile, initialSettings);
        ReadSettings();
        TypeCode("kshi");
        Require(prev.IsVisible && next.IsVisible && !prev.IsEnabled && next.IsEnabled, "首页应常驻双箭头");
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(ime.Page == 1 && prev.IsEnabled, "拼音鼠标翻页");
        prev.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(ime.Page == 0 && !prev.IsEnabled, "拼音回到首页");
        Press(Key.Escape);
        TypeCode("zohngguo");
        Require(WordAt(0).Text == "中国", "纠错候选未显示");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        correction.IsChecked = false;
        correction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(WordAt(0).Text != "中国", "关闭纠错未立即生效");
        Press(Key.Escape);
        ReadSettings();
        Require(!ime.CorrectionEnabled, "纠错偏好未保存");
        Press(Key.Return);
        Require(editor.Text == "zohngguo", "回车应保留原拼写");
        editor.Clear();
        File.WriteAllText(settingsFile, initialSettings);
        ReadSettings();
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
        Require(prev.IsVisible && next.IsVisible && !prev.IsEnabled && next.IsEnabled, "联想首页箭头");
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(WordAt(0).Text == "请问" && prev.IsEnabled && next.IsEnabled && editor.Text == "你好", "联想鼠标翻页");
        Snapshot(Path.Combine(folder, "next.png"));
        for (int i = 0; i < 4; ++i) Press(Key.PageDown);
        Require(prev.IsEnabled && !next.IsEnabled && next.IsVisible && ime.Page == 5, "联想末页按钮状态");
        Press(Key.PageDown);
        Require(ime.Page == 5 && editor.Text == "你好", "联想翻页越界");
        for (int i = 0; i < 4; ++i) Press(Key.PageUp);
        Press(Key.OemMinus);
        Require(ime.Page == 0 && WordAt(0).Text == "呀", "联想回到首页");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Open, "齿轮未打开面板");
        Snapshot(Path.Combine(folder, "panel.png"));
        ChooseSample(folder);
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
        Require(prev.IsVisible && next.IsVisible && !prev.IsEnabled && !next.IsEnabled, "单页也显示翻页按钮");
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
        CheckClips();
        File.WriteAllText(settingsFile, initialSettings);
        ReadSettings();
        CheckLearning(Path.GetDirectoryName(settingsFile));
        CheckLexicon(Path.GetDirectoryName(settingsFile), folder);
        window.Close();
        editorWindow.Close();
        // Run the service comparison with the same preferences as the editor snapshots.
        File.WriteAllText(settingsFile, initialSettings);
        Console.WriteLine("Editor, preedit, click, selection, punctuation, cancellation and prediction checks passed.");
    }
}
