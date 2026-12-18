using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class Preview
{
    // This command is internal to the non-activating window. No clipboard
    // data is accessible through the public keyboard request range (0..257).
    const int PasteCommand = 259, PasteLimit = 4096;
    CancellationTokenSource clipLoad;
    string pendingPaste, splitSource, chosenText;
    bool[] chosen;
    bool byCharacter;
    int clipIndex;
    readonly List<int> clipBreaks = new List<int>();

    void InitClipboardPanel()
    {
        Get<Button>("GeneralTab").Click += delegate { LeaveClipboard(); };
        Get<Button>("ClipTab").Click += delegate { OpenClipboardTab(); };
        Get<Button>("ClipRefresh").Click += delegate { OpenClipboardTab(); };
        Get<Button>("ClipBack").Click += delegate { EndSplit(); };
        Get<Button>("ByWord").Click += delegate { byCharacter = false; RenderTokens(); };
        Get<Button>("ByChar").Click += delegate { byCharacter = true; RenderTokens(); };
        Get<Button>("PickAll").Click += delegate { PickAll(true); };
        Get<Button>("PickNone").Click += delegate { PickAll(false); };
        Get<Button>("PasteSelection").Click += delegate { PasteClip(chosenText); };
        Get<Button>("ClipPrev").Click += delegate { --clipIndex; RenderTokens(); };
        Get<Button>("ClipNext").Click += delegate { ++clipIndex; RenderTokens(); };
        SetClipTab(false);
    }

    void SetClipTab(bool active)
    {
        LearningStatus();
        foreach (string name in new[] { "General", "Clip" })
        {
            bool selected = (name == "Clip") == active;
            var tab = Get<Button>(name + "Tab");
            tab.SetResourceReference(Control.ForegroundProperty, selected ? "Accent" : "Dim");
            tab.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
            Get<Border>(name + "Line").Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
        Get<Grid>("GeneralPane").Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        Get<StackPanel>("ClipPane").Visibility = Get<StackPanel>("ClipTools").Visibility =
            active ? Visibility.Visible : Visibility.Collapsed;
    }

    void EndSplit()
    {
        Get<WrapPanel>("Tokens").Children.Clear();
        Get<TextBlock>("SelectionPreview").Text = "";
        Get<StackPanel>("SplitPane").Visibility = Visibility.Collapsed;
        Get<StackPanel>("ClipPane").Visibility = Get<StackPanel>("ClipTools").Visibility = Visibility.Visible;
        chosen = null;
        splitSource = chosenText = null;
        clipBreaks.Clear();
    }

    void LeaveClipboard()
    {
        if (clipLoad != null) { clipLoad.Cancel(); clipLoad.Dispose(); clipLoad = null; }
        pendingPaste = null;
        EndSplit();
        Get<StackPanel>("ClipRows").Children.Clear();
        SetClipTab(false);
    }

    async void OpenClipboardTab()
    {
        if (!Open) return;
        LeaveClipboard();
        SetClipTab(true);
        Get<TextBlock>("ClipEmpty").Text = "正在读取剪贴板";
        Get<TextBlock>("ClipCount").Text = Get<TextBlock>("ClipNotice").Text = "";
        Get<ScrollViewer>("ClipScroll").ScrollToTop();
        var load = clipLoad = new CancellationTokenSource();
        var token = load.Token;
        ClipPage page;
        try {
#if VERIFY
            // Never inspect the real clipboard in screenshots or integration tests.
            page = SampleClips();
            await Task.FromResult(true);
#else
            var task = ClipPage.Read(token);
            if (await Task.WhenAny(task, Task.Delay(4000, token)) != task)
            {
                if (token.IsCancellationRequested) return;
                load.Cancel();
                Get<TextBlock>("ClipEmpty").Text = "读取超时，请刷新重试";
                return;
            }
            page = await task;
#endif
        }
        catch (OperationCanceledException) { return; }
        catch (Exception) { page = new ClipPage { Notice = "暂时无法读取，请刷新重试" }; }
        if (!token.IsCancellationRequested && Open && clipLoad == load) RenderClips(page);
    }

    Button ClipButton(string title, Action action)
    {
        var button = new Button { Content = title, Style = (Style)window.Resources["ClipAction"],
            VerticalAlignment = VerticalAlignment.Center };
        button.Click += delegate { action(); };
        return button;
    }

    void RenderClips(ClipPage page)
    {
        var rows = Get<StackPanel>("ClipRows");
        Get<TextBlock>("ClipCount").Text = page.Items.Count + " 条";
        Get<TextBlock>("ClipEmpty").Text = page.Items.Count == 0 ? "暂无可显示的复制内容" : "";
        Get<TextBlock>("ClipNotice").Text = page.Notice != "" ? page.Notice :
            "仅在此页读取  ·  拆词可多选  ·  无文件名的图片按格式临时命名";
        foreach (var item in page.Items)
        {
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(49) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = item.Kind, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            grid.Children.Add(label);
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15 };
            text.Text = item.Value.Length > 320 && item.IsText ?
                item.Value.Substring(0, Char.IsHighSurrogate(item.Value[319]) ? 319 : 320) : item.Value;
            body.Children.Add(text);
            if (item.IsText && text.Text.Length != item.Value.Length)
            {
                var more = ClipButton("共 " + item.Value.Length + " 字符 · 拆词查看全文", () => BeginSplit(item.Value));
                more.HorizontalAlignment = HorizontalAlignment.Left;
                more.Padding = new Thickness(0,5,0,0);
                body.Children.Add(more);
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);
            if (item.IsText) actions.Children.Add(ClipButton("拆词", () => BeginSplit(item.Value)));
            if (!item.Generated && item.Value.Length <= PasteLimit)
            {
                var paste = ClipButton(item.IsText ? "粘贴" : "粘贴名称", () => PasteClip(item.Value));
                paste.SetResourceReference(Control.BackgroundProperty, "Wash");
                actions.Children.Add(paste);
            }
            var row = new Border { Child = grid, BorderThickness = new Thickness(0,0,0,1) };
            row.SetResourceReference(Border.BorderBrushProperty, "Rule");
            rows.Children.Add(row);
        }
    }

    void BeginSplit(string original)
    {
        splitSource = original;
        chosen = new bool[original.Length];
        byCharacter = false;
        clipIndex = 0;
        clipBreaks.Clear();
        clipBreaks.Add(0);
        // Bound WPF control count for long articles. Keep selection offsets
        // in the original UTF-16 string when changing pages or word mode.
        for (int i = 0; i < original.Length; )
        {
            int end = ClipWords.PageEnd(original, i);
            clipBreaks.Add(end);
            i = end;
        }
        Get<StackPanel>("ClipPane").Visibility = Get<StackPanel>("ClipTools").Visibility = Visibility.Collapsed;
        Get<StackPanel>("SplitPane").Visibility = Visibility.Visible;
        RenderTokens();
    }

    static void Highlight(Button button, bool on)
    {
        button.SetResourceReference(Control.BackgroundProperty, on ? "Accent" : "Wash");
        button.SetResourceReference(Control.ForegroundProperty, on ? "OnAccent" : "Ink");
    }

    void RenderTokens()
    {
        Highlight(Get<Button>("ByWord"), !byCharacter);
        Highlight(Get<Button>("ByChar"), byCharacter);
        var wrap = Get<WrapPanel>("Tokens");
        wrap.Children.Clear();
        int offset = clipBreaks[clipIndex];
        string block = splitSource.Substring(offset, clipBreaks[clipIndex+1] - offset);
        foreach (string word in ClipWords.Split(block, byCharacter))
        {
            int at = offset;
            offset += word.Length;
            string visible = word == " " ? "空格" : word == "\r\n" || word == "\r" || word == "\n" ? "换行" :
                word == "\t" ? "制表符" : word;
            var button = new Button { Style = (Style)window.Resources["ClipAction"], Padding = new Thickness(10,6,10,6),
                Margin = new Thickness(0,0,6,7), Content = new TextBlock { Text = visible, FontSize = 15,
                    TextWrapping = TextWrapping.Wrap, MaxWidth = Math.Max(120, glass.Width - 100) } };
            AutomationProperties.SetName(button, visible);
            Action paint = delegate {
                int picked = 0;
                for (int j = at; j < at + word.Length; ++j) if (chosen[j]) ++picked;
                Highlight(button, picked > 0);
                button.Opacity = picked > 0 && picked < word.Length ? .66 : 1;
            };
            button.Click += delegate {
                bool select = Array.IndexOf(chosen, false, at, word.Length) >= 0;
                for (int j = at; j < at + word.Length; ++j) chosen[j] = select;
                paint();
                UpdateSelection();
            };
            paint();
            wrap.Children.Add(button);
        }
        Get<ScrollViewer>("TokenScroll").ScrollToTop();
        Get<FrameworkElement>("ClipPages").Visibility = clipBreaks.Count > 2 ? Visibility.Visible : Visibility.Collapsed;
        Get<Button>("ClipPrev").IsEnabled = clipIndex > 0;
        Get<Button>("ClipNext").IsEnabled = clipIndex + 2 < clipBreaks.Count;
        Get<TextBlock>("ClipPageNo").Text = (clipIndex + 1) + " / " + (clipBreaks.Count - 1);
        UpdateSelection();
    }

    void PickAll(bool value)
    {
        for (int i = 0; i < chosen.Length; ++i) chosen[i] = value;
        RenderTokens();
    }

    void UpdateSelection()
    {
        var text = new StringBuilder();
        for (int i = 0; i < chosen.Length && text.Length <= PasteLimit; ++i)
            if (chosen[i]) text.Append(splitSource[i]);
        bool over = text.Length > PasteLimit;
        chosenText = over ? null : text.ToString();
        var preview = Get<TextBlock>("SelectionPreview");
        preview.Text = over ? "所选内容超过 4096 个字符，请分段粘贴" :
            text.Length == 0 ? "点选词语，按原文顺序组合" : chosenText;
        preview.SetResourceReference(TextBlock.ForegroundProperty, text.Length == 0 ? "Dim" : "Ink");
        var paste = Get<Button>("PasteSelection");
        paste.IsEnabled = !over && text.Length > 0;
        paste.Content = "粘贴所选";
    }

    void PasteClip(string text)
    {
        if (!Open || String.IsNullOrEmpty(text) || text.Length > PasteLimit || pendingPaste != null) return;
        pendingPaste = text;
        SendKey(PasteCommand);
    }

    bool CommitClipboard()
    {
        if (pendingPaste == null || !Open || insert == null) return false;
        string value = pendingPaste;
        pendingPaste = null;
        SetCode("");
        insert(value);
        ShowPanel(false);
        return true;
    }
}
