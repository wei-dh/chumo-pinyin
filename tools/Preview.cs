using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

// The standalone editor and the installed Windows text service share this
// controller, the Rime session, the non-activating window and all its actions.
internal sealed partial class Preview
{
    readonly Window window;
    readonly Engine ime;
    readonly string settingsFile;
    readonly Border glass, panel;
    readonly Grid words;
    readonly TextBlock idle;
    readonly FrameworkElement nextMark;
    readonly Button prev, next;
    readonly Popup floating;
    readonly CheckBox prediction, correction, numbers, learning;
    readonly PersonalLexicon personal;
    bool confirmClear;
    readonly ComboBox theme, frost, typeface, fontPx;
    readonly Slider trans;
    readonly Button gear;
    readonly string[] faces = { "Microsoft YaHei UI", "SimHei", "KaiTi", "SimSun" };
    string code = "", preedit = "";
    const double NormalWidth = 582, MaxWidth = 840;
    double widthLimit = MaxWidth;
    int pageStart, pageEnd, previousStart, pageCount;
    bool floatingReading;
    bool showingNext, loaded;
    Action<string> insert;
    Action refresh;
    Action<int> clicked;
    string lastSaved;

    T Get<T>(string name) where T : FrameworkElement { return (T)window.FindName(name); }

    ComboBox List(string name, params string[] labels)
    {
        ComboBox control = Get<ComboBox>(name);
        foreach (var label in labels) control.Items.Add(label);
        control.SelectedIndex = 0;
        return control;
    }

    Preview(Engine engine, string file)
    {
        ime = engine;
        settingsFile = file;
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Bar.xaml"))
            window = (Window)XamlReader.Load(stream);
        glass = Get<Border>("Glass");
        panel = Get<Border>("Panel");
        words = Get<Grid>("Words");
        idle = Get<TextBlock>("Idle");
        nextMark = Get<FrameworkElement>("NextMark");
        prev = Get<Button>("Prev");
        next = Get<Button>("Next");
        floating = Get<Popup>("Floating");
        prev.Click += delegate { SendKey('-'); };
        next.Click += delegate { SendKey('='); };
        prediction = Get<CheckBox>("Prediction");
        correction = Get<CheckBox>("Correction");
        learning = Get<CheckBox>("Learning");
        personal = new PersonalLexicon(ime, Path.GetDirectoryName(file));
        numbers = Get<CheckBox>("Numbers");
        gear = Get<Button>("Gear");
        trans = Get<Slider>("Trans");
        frost = List("Frost", "关闭", "柔和", "浓郁");
        theme = List("Theme", "跟随系统", "浅色", "深色");
        typeface = List("Typeface", "默认", "黑体", "楷体", "宋体");
        fontPx = List("FontPx");
        for (int n = 16; n <= 28; ++n) fontPx.Items.Add(n + " px");
        ReadSettings();
        lastSaved = Settings();
        InitClipboardPanel();
        Get<Button>("OpenLexicon").Click += delegate { OpenLexicon(); };
        gear.Click += delegate { ShowPanel(!Open); };
        prediction.Click += delegate {
            personal.BreakChain();
            ime.PredictionEnabled = prediction.IsChecked == true;
            ShowWords();
        };
        learning.Click += delegate {
            personal.Configure(learning.IsChecked == true);
            RefreshLearning();
            WriteSettings();
        };
        Get<Button>("ClearLearning").Click += delegate {
            if (!confirmClear)
            {
                confirmClear = true;
                Get<Button>("ClearLearning").Content = "确认清空";
                Get<TextBlock>("LearningStatus").Text = "再点一次清空学习，保留手动词条";
                return;
            }
            bool cleared = personal.Clear();
            RefreshLearning();
            Get<TextBlock>("LearningStatus").Text = cleared ? "学习记录已清空" : "清空失败，请重试";
        };
        correction.Click += delegate {
            ime.CorrectionEnabled = correction.IsChecked == true;
            if (code.Length > 0) SetCode(code);
            else ShowWords();
        };
        numbers.Click += delegate { ShowWords(); };
        trans.ValueChanged += delegate { Look(); };
        frost.SelectionChanged += delegate { Look(); };
        theme.SelectionChanged += delegate { Look(); };
        typeface.SelectionChanged += delegate { ShowWords(); };
        fontPx.SelectionChanged += delegate { ShowWords(); };
        window.SourceInitialized += delegate { loaded = true; DesktopGlass.NoActivate(window); Look(); };
        window.SizeChanged += delegate {
            if (loaded) DesktopGlass.KeepVisible(window);
        };
        window.IsVisibleChanged += delegate { if (!window.IsVisible) floating.IsOpen = false; };
        window.Closed += delegate { WriteSettings(); personal.Flush(); };
        Look();
        ShowWords();
    }

    bool Open { get { return panel.Visibility == Visibility.Visible; } }

    void LearningStatus()
    {
        confirmClear = false;
        Get<Button>("ClearLearning").Content = "清空学习";
        Get<TextBlock>("LearningStatus").Text = personal.SaveError ? "学习文件读写失败，请稍后重试" :
            learning.IsChecked != true ? "已暂停学习，手动词条仍可用" :
            personal.Words + personal.Pairs == 0 ? "本机学习，选满 3 次优先推荐" :
            String.Format("已学 {0} 个词 · {1} 组联想", personal.Words, personal.Pairs);
    }

    void RefreshLearning()
    {
        LearningStatus();
        // Drop previously rendered learned choices without changing the document.
        SetCode(code);
        if (refresh != null) refresh();
    }

    void ReadSettings()
    {
        // Match the approved dark preview for new users. Saved choices still win.
        int[] values = { 48, 1, 2, 0, 5, 1, 1, 1, 1 };
        int[] max = { 68, 2, 2, 3, 12, 1, 1, 1, 1 };
        try
        {
            if (File.Exists(settingsFile))
            {
                string[] parts = File.ReadAllText(settingsFile).Trim().Split(',');
                if (parts.Length >= 7 && parts.Length <= values.Length)
                    for (int i = 0; i < parts.Length; ++i)
                    {
                        int n;
                        if (Int32.TryParse(parts[i], out n) && n >= 0 && n <= max[i]) values[i] = n;
                    }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        trans.Value = values[0];
        frost.SelectedIndex = values[1];
        theme.SelectedIndex = values[2];
        typeface.SelectedIndex = values[3];
        fontPx.SelectedIndex = values[4];
        numbers.IsChecked = values[5] == 1;
        prediction.IsChecked = values[6] == 1;
        if (ime.PredictionEnabled != (values[6] == 1)) ime.PredictionEnabled = values[6] == 1;
        correction.IsChecked = values[7] == 1;
        if (ime.CorrectionEnabled != (values[7] == 1)) ime.CorrectionEnabled = values[7] == 1;
        learning.IsChecked = values[8] == 1;
        personal.Configure(values[8] == 1);
    }

    string Settings()
    {
        return String.Join(",", new int[] { (int)trans.Value, frost.SelectedIndex, theme.SelectedIndex,
            typeface.SelectedIndex, fontPx.SelectedIndex, numbers.IsChecked == true ? 1 : 0,
            ime.PredictionEnabled ? 1 : 0, ime.CorrectionEnabled ? 1 : 0, learning.IsChecked == true ? 1 : 0 });
    }

    void WriteSettings()
    {
        string settings = Settings();
        if (settings == lastSaved) return;
        try
        {
            // Fixed numeric fields only. No input, candidates or result text.
            File.WriteAllText(settingsFile, settings);
            lastSaved = settings;
        }
        catch (IOException) { window.Title = "初墨拼音 · 本次偏好未保存"; }
        catch (UnauthorizedAccessException) { window.Title = "初墨拼音 · 偏好文件只读"; }
    }

    static Brush Paint(string value) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }

    bool DarkTheme()
    {
        return theme.SelectedIndex == 2 || (theme.SelectedIndex == 0 &&
            Object.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1), 0));
    }

    void Look()
    {
        bool dark = DarkTheme();
        window.Resources["Ink"] = Paint(dark ? "#FBFCFF" : "#11151C");
        window.Resources["Dim"] = Paint(dark ? "#DCE3F3" : "#3C4652");
        window.Resources["Rule"] = Paint(dark ? "#33FFFFFF" : "#29131B2D");
        window.Resources["Wash"] = Paint(dark ? "#20FFFFFF" : "#16131B2D");
        window.Resources["Base"] = Paint(dark ? "#151B37" : "#FFFFFF");
        window.Resources["Accent"] = Paint(dark ? "#B5D9FF" : "#205AA1");
        window.Resources["OnAccent"] = Paint(dark ? "#10274A" : "#FFFFFF");
        Get<TextBlock>("Percent").Text = (int)trans.Value + "%";
        var tint = (SolidColorBrush)window.Resources["Base"];
        glass.Background = new SolidColorBrush(tint.Color) { Opacity = 1.0 - trans.Value / 100.0 };
        panel.Background = new SolidColorBrush(tint.Color) { Opacity = .81 };
        if (loaded) DesktopGlass.Apply(window, trans.Value == 0 ? 0 : frost.SelectedIndex, dark);
    }

    void ShowPanel(bool open)
    {
        if (open) LearningStatus();
        panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        gear.Background = open ? (Brush)window.Resources["Wash"] : Brushes.Transparent;
        if (!open) { LeaveClipboard(); WriteSettings(); }
        if (refresh != null) refresh();
    }

    void SetCode(string value)
    {
        code = value;
        ime.Clear();
        foreach (char c in code) ime.Key(c);
        ShowWords();
    }

    void SendKey(int key)
    {
        if (clicked != null) clicked(key);
        else Feed(key);
    }

    // Partition one Rime menu into whole-word pages. Measure using the
    // actual typeface and reserve enough space for a new bold first item.
    void ShowWords(int start = 0)
    {
        string[] list = ime.Candidates();
        preedit = code.Length == 0 ? "" : String.IsNullOrEmpty(ime.Preedit) ? code : ime.Preedit;
        showingNext = code.Length == 0 && list.Length != 0;
        nextMark.Visibility = showingNext ? Visibility.Visible : Visibility.Collapsed;
        prev.IsEnabled = next.IsEnabled = false;
        idle.Visibility = list.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        idle.Text = code.Length > 0 ? "没有候选" : "";
        words.Children.Clear();
        words.ColumnDefinitions.Clear();
        pageStart = pageEnd = previousStart = 0;
        pageCount = list.Length;
        glass.Width = Math.Min(NormalWidth, widthLimit);
        if (list.Length == 0) return;
        var face = new FontFamily(faces[typeface.SelectedIndex]);
        bool numbered = numbers.IsChecked == true;
        double size = fontPx.SelectedIndex + 16;
        double fixedWidth = gear.Width + prev.Width + next.Width + words.Margin.Left + words.Margin.Right;
        if (showingNext) fixedWidth += nextMark.Width + nextMark.Margin.Left + nextMark.Margin.Right;
        var widths = new double[list.Length];
        var measure = new TextBlock { FontFamily = face, FontSize = size, FontWeight = FontWeights.Bold };
        double total = 0;
        for (int i = 0; i < list.Length; ++i)
        {
            measure.Text = list[i];
            measure.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            widths[i] = Math.Ceiling(measure.DesiredSize.Width) + (numbered ? 36 : 20);
            total += widths[i];
        }
        double limit = widthLimit - fixedWidth;
        double used = 0;
        for (int i = 0; i < list.Length; ++i)
        {
            if (i > pageStart && used + widths[i] > limit)
            {
                if (i > start) break;
                previousStart = pageStart;
                pageStart = i;
                used = 0;
            }
            used += widths[i];
            pageEnd = i + 1;
        }
        prev.IsEnabled = pageStart > 0 || ime.Page > 0;
        next.IsEnabled = pageEnd < pageCount || ime.MorePages;
        glass.Width = Math.Min(widthLimit, Math.Max(glass.Width, total + fixedWidth));
        double available = glass.Width - fixedWidth;
        // Share spare room equally, but leave longer words their natural width.
        double equal = available / (pageEnd - pageStart);
        var sorted = new double[pageEnd - pageStart];
        Array.Copy(widths, pageStart, sorted, 0, sorted.Length);
        Array.Sort(sorted);
        double remaining = available;
        for (int i = sorted.Length - 1; i > 0 && sorted[i] > equal; --i)
        {
            remaining -= sorted[i];
            equal = remaining / i;
        }
        for (int i = pageStart; i < pageEnd; i++)
        {
            int index = i - pageStart;
            double width = Math.Min(available, Math.Max(equal, widths[i]));
            words.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            var button = new Button { Padding = new Thickness(0), Focusable = false };
            AutomationProperties.SetName(button, (index + 1) + " " + list[i]);
            button.Click += delegate { SendKey('1' + index); };
            var cell = new Grid();
            var content = new StackPanel { Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 9, 0, 9), VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center };
            if (numbered)
            {
                var label = new TextBlock { Text = (index + 1).ToString(), FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 7, 0) };
                label.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
                content.Children.Add(label);
            }
            var word = new TextBlock { Text = list[i], FontFamily = face, FontSize = size,
                FontWeight = index == 0 ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap, MaxWidth = width - (numbered ? 30 : 14) };
            content.Children.Add(word);
            cell.Children.Add(content);
            if (index == 0)
            {
                var line = new Border { Height = 3, Width = Math.Min(68, width * .68),
                    VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
                line.SetResourceReference(Border.BackgroundProperty, "Ink");
                cell.Children.Add(line);
            }
            button.Content = cell;
            Grid.SetColumn(button, index);
            words.Children.Add(button);
        }
    }

    const int Options = 256;
    int State { get { return (code.Length > 0 ? 1 : showingNext ? 2 : 0) | (Open ? 4 : 0); } }

    void Reset()
    {
        personal.BreakChain();
        if (Open) ShowPanel(false);
        SetCode("");
        if (editor != null) UpdateReading();
        if (window.IsVisible) window.Hide();
    }

    // A key is consumed only when the active input method actually uses it.
    // Ordinary editing, including Ctrl+C/V and selection, stays with the target.
    bool Feed(int key)
    {
        if (key == PasteCommand) { personal.BreakChain(); return CommitClipboard(); }
        pendingPaste = null;
        if (key == Options) { ShowPanel(!Open); return true; }
        if (Open) { ShowPanel(false); if (key == 27) return true; }
        bool handled = true;
        string result = "";
        int start = 0;
        if ((key >= 'a' && key <= 'z') || (key == '\'' && code.Length != 0))
        {
            if (code.Length >= 256) return true;
            result = ime.Key(key);
            if (ime.Handled && result.Length == 0) code += (char)key;
            handled = ime.Handled;
        }
        else if (key == 27 || (key == 8 && showingNext) || (key == 13 && showingNext))
        {
            personal.BreakChain();
            handled = State != 0 && key != 13;
            ime.Clear();
            code = "";
        }
        else if (key == 8 && code.Length != 0)
        {
            if (code.Length == 1) personal.BreakChain();
            SetCode(code.Substring(0, code.Length - 1));
        }
        else if (key == 13 && code.Length != 0)
        {
            personal.BreakChain();
            result = code;
            ime.Clear();
        }
        else if (pageEnd > pageStart && (key == ' ' || (key >= '1' && key < '1' + pageEnd - pageStart)))
        {
            result = ime.Key(pageStart + (key == ' ' ? '1' : key));
            handled = ime.Handled;
            if (!editingLexicon && result.Length != 0 && handled) personal.Select(code, result, ime.Source());
        }
        else if (code.Length > 0 && key >= '1' && key <= '5') return true;
        else if ((key == '=' || key == '-') && (code.Length > 0 || showingNext))
        {
            if (key == '=' && pageEnd < pageCount) start = pageEnd;
            else if (key == '-' && pageStart > 0) start = previousStart;
            else if (key == '=' ? ime.MorePages : ime.Page > 0)
            {
                result = ime.Key(key);
                if (key == '-') start = Int32.MaxValue;
            }
            else return true;
        }
        else if (key > 0 && key < 128 && ",.?!:;".IndexOf((char)key) >= 0)
        {
            if (code.Length > 0)
            {
                result = words.Children.Count == 0 ? code : ime.Key('1' + pageStart);
                if (!editingLexicon && words.Children.Count != 0 && result.Length > 0) personal.Select(code, result, ime.Source());
                if (result.Length == 0) result = code;
                ime.Clear();
            }
            personal.BreakChain();
            string punctuation = ime.Key(key);
            if (punctuation.Length == 0) { ime.Clear(); punctuation = ((char)key).ToString(); }
            result += punctuation;
        }
        else { Reset(); return false; }
        if (result.Length > 0)
        {
            code = "";
            insert(result);
        }
        ShowWords(start);
        if (refresh != null) refresh();
        return handled;
    }

    void Place(Point caret)
    {
        if (State == 0) { window.Hide(); return; }
        double limit = Math.Min(MaxWidth, DesktopGlass.UsableWidth(window, caret));
        if (limit != widthLimit) { widthLimit = limit; ShowWords(pageStart); }
        DesktopGlass.Position(window, caret);
        if (floatingReading && preedit.Length > 0)
        {
            var reading = Get<TextBlock>("Reading");
            reading.MaxWidth = widthLimit - 16;
            reading.Text = preedit;
            floating.IsOpen = true;
        }
        else floating.IsOpen = false;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (args.Length == 1 && args[0] == "--service") return RunService(application);
            if (args.Length == 1 && args[0] == "--stop") return StopService();
            if (args.Length == 1 && (args[0] == "--lexicon" || args[0] == "--lexicon-dark"))
                return LexiconWindow.Run(application, UserFolder(), args[0] == "--lexicon-dark");
            if (args.Length == 1 && args[0] == "--self-check")
            {
                string home = AppDomain.CurrentDomain.BaseDirectory;
                string profile = Path.Combine(Path.GetTempPath(), "chumo-check-" + Guid.NewGuid().ToString("N"));
                PrepareProfile(home, profile);
                using (var engine = new Engine(Path.Combine(home, "data"), profile))
                {
                    var bar = new Preview(engine, Path.Combine(profile, "appearance.txt"));
                    string actual = "";
                    bar.insert = s => actual += s;
                    foreach (char c in "nihao 3nihap =1") bar.Feed(c);
                    return actual == "你好世界你好请问" ? 0 : 1;
                }
            }
            if (args.Length < 2) return 1;
            using (var engine = new Engine(args[0], args[1]))
            {
#if VERIFY
                // Test clients share the Rime files, but each one starts with a fresh learning file.
                string prefs = args[1];
                if (args[2] == "--bridge-test")
                    prefs = Directory.CreateDirectory(Path.Combine(prefs, Guid.NewGuid().ToString("N"))).FullName;
                var bar = new Preview(engine, Path.Combine(prefs, "appearance.txt"));
                if (args[2] == "--bridge-test") { bar.Serve(application, true); return 0; }
                bar.Check(args[2]);
#else
                var bar = new Preview(engine, Preferences());
                bar.RunEditor(application);
#endif
            }
            return 0;
        }
        catch (Exception e)
        {
            if (args.Length == 2 || (args.Length == 1 && (args[0] == "--service" || args[0].StartsWith("--lexicon"))))
                MessageBox.Show(e.GetBaseException().Message, "初墨拼音");
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
}
