using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

// Only the active window receives text. Nothing is written to the clipboard
// until the user explicitly requests a copy.
internal sealed partial class Preview
{
    readonly Window window;
    readonly Engine ime;
    readonly string settingsFile;
    readonly Border glass, panel;
    readonly Grid words;
    readonly TextBlock spelling, idle;
    readonly CheckBox prediction, numbers;
    readonly ComboBox theme, frost, typeface, fontPx;
    readonly Slider trans;
    readonly TextBox output;
    readonly Button gear, copy;
    readonly string[] faces = { "Microsoft YaHei UI", "SimHei", "KaiTi", "SimSun" };
    string code = "";
    bool showingNext, sample, loaded;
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
        spelling = Get<TextBlock>("Spelling");
        prediction = Get<CheckBox>("Prediction");
        numbers = Get<CheckBox>("Numbers");
        output = Get<TextBox>("Output");
        gear = Get<Button>("Gear");
        copy = Get<Button>("Copy");
        trans = Get<Slider>("Trans");
        frost = List("Frost", "关闭", "柔和", "浓郁");
        theme = List("Theme", "跟随系统", "浅色", "深色");
        typeface = List("Typeface", "默认", "黑体", "楷体", "宋体");
        fontPx = List("FontPx");
        for (int n = 16; n <= 28; ++n) fontPx.Items.Add(n + " px");
        ReadSettings();
        lastSaved = Settings();
        var examples = List("Examples", "试打示例", "nihao", "wo", "jintian", "xiexie", "shurufa", "vrq", "vsd");
        examples.SelectionChanged += delegate {
            if (examples.SelectedIndex <= 0) return;
            string example = examples.SelectedItem.ToString();
            examples.SelectedIndex = 0;
            ShowPanel(false);
            SetCode(example);
        };
        gear.Click += delegate { ShowPanel(!Open); };
        copy.Click += delegate { CopyResult(); };
        Get<Button>("Clear").Click += delegate { output.Clear(); SetCode(""); };
        Get<Button>("Quit").Click += delegate { window.Close(); };
        output.TextChanged += delegate { copy.Content = "复制"; };
        prediction.Click += delegate {
            ime.PredictionEnabled = prediction.IsChecked == true;
            if (ime.PredictionEnabled && code.Length == 0 && output.Text.Length == 0) Seed();
            ShowWords();
        };
        numbers.Click += delegate { ShowWords(); };
        trans.ValueChanged += delegate { Look(); };
        frost.SelectionChanged += delegate { Look(); };
        theme.SelectionChanged += delegate { Look(); };
        typeface.SelectionChanged += delegate { ShowWords(); };
        fontPx.SelectionChanged += delegate { ShowWords(); };
        window.PreviewKeyDown += KeyPressed;
        window.PreviewTextInput += delegate(object sender, TextCompositionEventArgs e) {
            if (Open || e.Text.Length != 1 || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
                || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            char c = Char.ToLowerInvariant(e.Text[0]);
            if ((c >= 'a' && c <= 'z') || c == '\'')
            {
                if (code.Length < 64) SetCode(code + c);
            }
            else if (",.?!:;".IndexOf(c) >= 0 && code.Length == 0)
            {
                if (sample) SetCode("");
                Commit(ime.Key(c));
            }
            else return;
            e.Handled = true;
        };
        window.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
            if (!Open && e.LeftButton == MouseButtonState.Pressed) window.DragMove();
        };
        window.SourceInitialized += delegate { loaded = true; Look(); };
        window.ContentRendered += delegate { window.Focus(); };
        window.SizeChanged += delegate {
            if (loaded) { DesktopGlass.Round(window); DesktopGlass.KeepVisible(window); }
        };
        window.Closed += delegate { WriteSettings(); };
        Look();
        if (ime.PredictionEnabled) Seed();
        ShowWords();
    }

    // Offer the sample without pre-filling the user's result.
    void Seed()
    {
        SetCode("nihao");
        sample = ime.Key(' ') == "你好";
        code = "";
        if (!sample) ime.Clear();
    }

    bool Open { get { return panel.Visibility == Visibility.Visible; } }

    void ReadSettings()
    {
        int[] values = { 48, 1, 0, 0, 4, 1, 1 };
        int[] max = { 68, 2, 2, 3, 12, 1, 1 };
        try
        {
            if (File.Exists(settingsFile))
            {
                string[] parts = File.ReadAllText(settingsFile).Trim().Split(',');
                if (parts.Length == values.Length)
                    for (int i = 0; i < values.Length; ++i)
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
    }

    string Settings()
    {
        return String.Join(",", new int[] { (int)trans.Value, frost.SelectedIndex, theme.SelectedIndex,
            typeface.SelectedIndex, fontPx.SelectedIndex, numbers.IsChecked == true ? 1 : 0,
            ime.PredictionEnabled ? 1 : 0 });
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

    void Look()
    {
        bool dark = theme.SelectedIndex == 2 || (theme.SelectedIndex == 0 &&
            Object.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1), 0));
        window.Resources["Ink"] = Paint(dark ? "#FBFCFF" : "#12161D");
        window.Resources["Dim"] = Paint(dark ? "#D6DCE8" : "#404958");
        window.Resources["Rule"] = Paint(dark ? "#33FFFFFF" : "#29131B2D");
        window.Resources["Wash"] = Paint(dark ? "#20FFFFFF" : "#16131B2D");
        window.Resources["Base"] = Paint(dark ? "#181C27" : "#FFFFFF");
        window.Resources["Edge"] = Paint(dark ? "#57FFFFFF" : "#4840546C");
        Get<TextBlock>("Percent").Text = (int)trans.Value + "%";
        var tint = (SolidColorBrush)window.Resources["Base"];
        glass.Background = new SolidColorBrush(tint.Color) { Opacity = 1.0 - trans.Value / 100.0 };
        panel.Background = new SolidColorBrush(tint.Color) { Opacity = .81 };
        if (loaded) DesktopGlass.Apply(window, trans.Value == 0 ? 0 : frost.SelectedIndex, dark);
    }

    void ShowPanel(bool open)
    {
        panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        gear.Background = open ? (Brush)window.Resources["Wash"] : Brushes.Transparent;
        if (!open) WriteSettings();
        if (loaded)
        {
            window.UpdateLayout();
            DesktopGlass.KeepVisible(window);
            if (open) trans.Focus(); else Keyboard.Focus(window);
        }
    }

    void CopyResult()
    {
        if (output.Text.Length == 0) return;
        try { Clipboard.SetText(output.Text); copy.Content = "已复制"; }
        catch (System.Runtime.InteropServices.ExternalException) { copy.Content = "请重试"; }
    }

    void SetCode(string value)
    {
        sample = false;
        code = value;
        ime.Clear();
        foreach (char c in code) ime.Key(c);
        ShowWords();
    }

    void ShowWords()
    {
        string[] list = ime.Candidates();
        showingNext = code.Length == 0 && list.Length != 0;
        if (!showingNext) sample = false;
        spelling.Visibility = code.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        spelling.Text = code.Length > 12 ? "…" + code.Substring(code.Length - 11) : code;
        spelling.ToolTip = code;
        idle.Visibility = list.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        idle.Text = code.Length > 0 ? "没有候选" : output.Text.Length == 0 ? "输入拼音" : output.Text;
        words.Children.Clear();
        words.ColumnDefinitions.Clear();
        if (list.Length == 0) return;
        spelling.Measure(new Size(160, 62));
        double available = glass.Width - 91 - spelling.DesiredSize.Width;
        var face = new FontFamily(faces[typeface.SelectedIndex]);
        for (int i = 0; i < list.Length; i++)
        {
            int index = i;
            words.ColumnDefinitions.Add(new ColumnDefinition());
            var button = new Button { Padding = new Thickness(0), Focusable = false };
            AutomationProperties.SetName(button, (i + 1) + " " + list[i]);
            button.Click += delegate { Choose(index); };
            var cell = new Grid();
            var content = new StackPanel { Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            bool numbered = numbers.IsChecked == true;
            if (numbered)
            {
                var label = new TextBlock { Text = (i + 1).ToString(), FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 7, 0) };
                label.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
                content.Children.Add(label);
            }
            double width = Math.Floor(available / list.Length) - (numbered ? 20 : 6);
            var word = new TextBlock { Text = list[i], FontFamily = face, MaxWidth = width,
                FontSize = Math.Min(fontPx.SelectedIndex + 16, Math.Max(14, Math.Floor((width - 5) / Math.Max(1, list[i].Length)))),
                FontWeight = i == 0 ? FontWeights.Bold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
            if (word.FontSize * list[i].Length + 5 > width) button.ToolTip = list[i];
            content.Children.Add(word);
            cell.Children.Add(content);
            if (i == 0)
            {
                var line = new Border { Height = 3, Width = Math.Min(64, available / list.Length * .68),
                    VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2) };
                line.SetResourceReference(Border.BackgroundProperty, "Ink");
                cell.Children.Add(line);
            }
            button.Content = cell;
            Grid.SetColumn(button, i);
            words.Children.Add(button);
        }
    }

    void Choose(int index)
    {
        if (index < 0 || index >= words.Children.Count) return;
        string text = ime.Key('1' + index);
        if (sample && text.Length > 0) output.AppendText("你好");
        Commit(text);
    }

    void Commit(string text)
    {
        if (text.Length > 0)
        {
            sample = false;
            output.AppendText(text);
            output.ScrollToEnd();
            code = "";
        }
        ShowWords();
    }

    void KeyPressed(object sender, KeyEventArgs e)
    {
        e.Handled = Handle(e.Key, Keyboard.Modifiers);
    }

    bool Handle(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (modifiers == ModifierKeys.Control && key == Key.OemComma) ShowPanel(!Open);
        else if (key == Key.Escape && Open) ShowPanel(false);
        else if (Open) return false;
        else if (modifiers == ModifierKeys.Control && key == Key.C) CopyResult();
        else if (modifiers != ModifierKeys.None) return false;
        else if (key == Key.Escape || (showingNext && (key == Key.Back || key == Key.Return))) SetCode("");
        else if (key == Key.Back)
        {
            if (code.Length != 0) SetCode(code.Substring(0, code.Length - 1));
            else if (output.Text.Length > 0)
            {
                int[] starts = System.Globalization.StringInfo.ParseCombiningCharacters(output.Text);
                output.Text = output.Text.Substring(0, starts[starts.Length - 1]);
                ShowWords();
            }
        }
        else if (key == Key.Space || key == Key.Return) Choose(0);
        else if (key >= Key.D1 && key <= Key.D5) Choose(key - Key.D1);
        else if (key >= Key.NumPad1 && key <= Key.NumPad5) Choose(key - Key.NumPad1);
        else if (key == Key.OemPlus || key == Key.OemMinus)
        {
            if (words.Children.Count > 0 && !showingNext)
            {
                ime.Key(key == Key.OemPlus ? '=' : '-');
                ShowWords();
            }
        }
        else return false;
        return true;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            using (var engine = new Engine(args[0], args[1]))
            {
                var app = new Preview(engine, Path.Combine(args[1], "appearance.txt"));
#if VERIFY
                app.Check(args[2]);
#else
                new Application().Run(app.window);
#endif
            }
            return 0;
        }
        catch (Exception e)
        {
            if (args.Length < 3) MessageBox.Show(e.GetBaseException().Message, "初墨试打");
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
}
