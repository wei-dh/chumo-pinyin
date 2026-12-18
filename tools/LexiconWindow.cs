using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Entry = PersonalLexicon.Entry;

internal sealed partial class Preview
{
    Process manager;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle, int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);

    void OpenLexicon()
    {
        // The candidate bar must never take keyboard focus. Run in a normal
        // process so Chinese edits can make synchronous calls to this service.
        personal.Flush();
        WriteSettings();
        try
        {
            if (manager != null && !manager.HasExited)
            {
                manager.Refresh();
                var handle = manager.MainWindowHandle;
                if (IsIconic(handle)) ShowWindowAsync(handle, 9);
                SetForegroundWindow(handle);
                return;
            }
            if (manager != null) manager.Dispose();
            manager = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                DarkTheme() ? "--lexicon-dark" : "--lexicon") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            LeaveClipboard();
            Get<TextBlock>("LearningStatus").Text = "无法打开个人词库，请稍后重试";
        }
    }
}

internal sealed class LexiconWindow
{
    // The editor and the service can both launch the manager. Mark the
    // manager's process while it is open, without inspecting window text.
    const string Marker = @"Local\ChumoPinyin.Lexicon.";
    public static int Run(Application application, string directory, bool dark)
    {
        using (var marker = new Mutex(false, Marker + Process.GetCurrentProcess().Id))
        {
            application.ShutdownMode = ShutdownMode.OnMainWindowClose;
            return application.Run(new LexiconWindow(directory, dark).View);
        }
    }

    public static bool IsManager(uint pid)
    {
        try
        {
            Mutex marker;
            if (!Mutex.TryOpenExisting(Marker + pid, out marker)) return false;
            marker.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    const int PageSize = 7;
    public readonly Window View;
    readonly PersonalLexicon store;
    readonly TextBox search, first, second;
    readonly ItemsControl rows;
    Entry[] all = new Entry[0];
    Entry editing;
    int page;
    bool pairs, deleting, ready;
    string Kind { get { return pairs ? "联想词" : "常用词"; } }

    T Get<T>(string name) where T : FrameworkElement { return (T)View.FindName(name); }
    Button ButtonAt(string name) { return Get<Button>(name); }
    TextBlock Label(string name) { return Get<TextBlock>(name); }
    static Visibility Show(bool visible) { return visible ? Visibility.Visible : Visibility.Collapsed; }

    public LexiconWindow(string directory, bool dark)
    {
        store = new PersonalLexicon(null, directory);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lexicon.xaml"))
            View = (Window)XamlReader.Load(stream);
        if (dark)
        {
            ColorAt("Paper", "#151B32"); ColorAt("Card", "#1C2440");
            ColorAt("Ink", "#F3F6FF"); ColorAt("Muted", "#B4C1DC");
            ColorAt("Rule", "#35405D"); ColorAt("Hover", "#154DAAFF");
            ColorAt("Fill", "#263250"); ColorAt("Accent", "#ACD6FF");
            ColorAt("Contrast", "#102746"); ColorAt("Danger", "#FFACB2");
        }
        search = Get<TextBox>("Search");
        first = Get<TextBox>("First");
        second = Get<TextBox>("Second");
        rows = Get<ItemsControl>("Rows");
        ButtonAt("Terms").Click += delegate { SelectTab(false); };
        ButtonAt("Pairs").Click += delegate { SelectTab(true); };
        ButtonAt("Refresh").Click += delegate { Reload(null); };
        ButtonAt("ClearSearch").Click += delegate { search.Clear(); search.Focus(); };
        ButtonAt("Add").Click += delegate { ShowForm(null, false); };
        ButtonAt("Cancel").Click += delegate { CloseForm(); };
        ButtonAt("Save").Click += delegate { Save(); };
        ButtonAt("Prev").Click += delegate { --page; Render(null); };
        ButtonAt("Next").Click += delegate { ++page; Render(null); };
        search.TextChanged += delegate { page = 0; Render(null); };
        rows.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
            var button = e.OriginalSource as Button;
            if (button != null && button.DataContext is Entry)
                ShowForm((Entry)button.DataContext, (string)button.Tag == "Delete");
        }));
        View.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.Key == Key.Escape && Get<Grid>("Overlay").IsVisible) { CloseForm(); e.Handled = true; }
        };
        View.Activated += delegate { if (Get<Grid>("Body").IsEnabled) Reload(null); };
        SelectTab(false);
    }

    void ColorAt(string name, string color)
    {
        View.Resources[name] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    void SelectTab(bool isPair)
    {
        pairs = isPair;
        page = 0;
        search.Clear();
        ButtonAt("Terms").FontWeight = pairs ? FontWeights.Normal : FontWeights.Bold;
        ButtonAt("Pairs").FontWeight = pairs ? FontWeights.Bold : FontWeights.Normal;
        ButtonAt("Terms").SetResourceReference(Control.ForegroundProperty, pairs ? "Muted" : "Accent");
        ButtonAt("Pairs").SetResourceReference(Control.ForegroundProperty, pairs ? "Accent" : "Muted");
        Get<Border>("TermLine").Visibility = Show(!pairs);
        Get<Border>("PairLine").Visibility = Show(pairs);
        Label("Placeholder").Text = pairs ? "搜索上一个词或联想词" : "搜索拼音或常用词";
        Label("HeaderLeft").Text = pairs ? "上一个词" : "拼音";
        Label("HeaderRight").Text = Kind;
        ButtonAt("Add").Content = "＋  添加" + Kind;
        Reload(null);
    }

    void Reload(string notice)
    {
        ready = store.Reload();
        all = ready ? store.Entries() : new Entry[0];
        ButtonAt("Terms").Content = "常用词   " + all.Count(e => !e.IsPair);
        ButtonAt("Pairs").Content = "联想词   " + all.Count(e => e.IsPair);
        ButtonAt("Add").IsEnabled = ready;
        Render(notice);
    }

    void Render(string notice)
    {
        var query = PersonalLexicon.Normalize(search.Text);
        Label("Placeholder").Visibility = Show(search.Text.Length == 0);
        ButtonAt("ClearSearch").Visibility = Show(search.Text.Length != 0);
        var found = all.Where(e => e.IsPair == pairs && (e.Key.Contains(query) || e.Text.Contains(query))).ToArray();
        int pages = Math.Max(1, (found.Length + PageSize - 1) / PageSize);
        page = Math.Max(0, Math.Min(page, pages - 1));
        rows.ItemsSource = found.Skip(page * PageSize).Take(PageSize).ToArray();
        Get<ScrollViewer>("Scroll").ScrollToTop();
        Label("Page").Text = (page + 1) + " / " + pages;
        ButtonAt("Prev").IsEnabled = page > 0;
        ButtonAt("Next").IsEnabled = page + 1 < pages;
        Label("Empty").Text = !ready ? "暂时无法读取个人词库，请点击刷新重试" :
            found.Length != 0 ? "" : query.Length != 0 ? "没有匹配的" + Kind :
            "还没有" + Kind + "\n选满 3 次会自动收录，也可以手动添加";
        Label("Status").Text = !ready ? "读取失败，未修改本机数据" : notice ??
            (query.Length != 0 ? "找到 " + found.Length + " 条记录" : "手动词条优先，清空学习时保留");
    }

    void ShowForm(Entry entry, bool remove)
    {
        editing = entry;
        deleting = remove;
        Get<Grid>("Body").IsEnabled = false;
        Get<Grid>("Overlay").Visibility = Visibility.Visible;
        Get<StackPanel>("Fields").Visibility = Show(!remove);
        Label("Heading").Text = (remove ? "删除" : entry == null ? "添加" : "修改") + Kind;
        Label("Summary").Visibility = Show(remove);
        Label("Summary").Text = remove ? entry.Key + "   →   " + entry.Text : "";
        Label("LabelLeft").Text = pairs ? "上一个词" : "拼音";
        Label("LabelRight").Text = Kind;
        System.Windows.Automation.AutomationProperties.SetName(first, Label("LabelLeft").Text);
        System.Windows.Automation.AutomationProperties.SetName(second, Kind);
        InputMethod.SetIsInputMethodEnabled(first, pairs);
        first.IsUndoEnabled = second.IsUndoEnabled = false;
        first.Text = entry == null ? "" : entry.Key;
        second.Text = entry == null ? "" : entry.Text;
        first.IsUndoEnabled = second.IsUndoEnabled = true;
        Label("Hint").Text = remove ? "只删除这条个人记录。内置词库中相同的词仍可能出现。" :
            (pairs ? "两项各填 1 至 8 个汉字，如「初墨」→「周报」。" :
                     "拼音可用空格分隔，ü 写作 v。常用词限 1 至 8 个汉字。") +
            (entry != null && !entry.IsManual ? "修改后将保留为手动词条。" : "");
        Label("Error").Text = "";
        ButtonAt("Save").Content = remove ? "确认删除" : "保存";
        ButtonAt("Save").SetResourceReference(Control.BackgroundProperty, remove ? "Danger" : "Accent");
        if (remove) ButtonAt("Cancel").Focus();
        else { first.Focus(); first.SelectAll(); }
    }

    void CloseForm()
    {
        Get<Grid>("Overlay").Visibility = Visibility.Collapsed;
        Get<Grid>("Body").IsEnabled = true;
        first.Clear();
        second.Clear();
        editing = null;
        ButtonAt("Add").Focus();
    }

    void Save()
    {
        string message = deleting ? store.Delete(editing) : store.Save(editing, pairs, first.Text, second.Text);
        if (message != null) { Label("Error").Text = message; return; }
        string result = deleting ? "已删除" : editing == null ? "已添加" : "已修改";
        if (!deleting)
        {
            string key = pairs ? first.Text.Trim() : PersonalLexicon.Normalize(first.Text);
            string word = second.Text.Trim();
            search.Clear();
            page = Array.FindIndex(store.Entries().Where(e => e.IsPair == pairs).ToArray(),
                e => e.Key == key && e.Text == word) / PageSize;
        }
        CloseForm();
        Reload(result + Kind);
    }
}
