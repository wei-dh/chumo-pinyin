using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
        Require(!Open || glass.ActualHeight > 300, "选项面板被裁剪");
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

    void Check(string path)
    {
        var folder = Path.GetDirectoryName(path);
        Require(!Open && sample && words.Children.Count == 5 && output.Text == "", "试打初始候选不正确");
        theme.SelectedIndex = 2;
        Snapshot(path);
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Open, "齿轮未打开面板");
        Snapshot(Path.Combine(folder, "panel.png"));
        trans.Value = 35;
        Require(Math.Abs(glass.Background.Opacity - .65) < .01, "透明度未生效");
        theme.SelectedIndex = 1;
        typeface.SelectedIndex = 2;
        fontPx.SelectedIndex = 12;
        numbers.IsChecked = false;
        numbers.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(Handle(Key.Escape) && !Open, "无法收起选项");
        Snapshot(Path.Combine(folder, "light.png"));
        ReadSettings();
        Require(trans.Value == 35 && fontPx.SelectedIndex == 12 && numbers.IsChecked == false, "偏好未保存");
        Handle(Key.D3);
        Require(output.Text == "你好世界", "联想未追加：" + output.Text);
        output.Clear();
        SetCode("nihao");
        Handle(Key.Space);
        Require(output.Text == "你好" && showingNext && words.Children.Count == 5, "拼音上屏联想失败");
        ((Button)words.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(output.Text == "你好世界", "鼠标选词失败");
        SetCode("wo");
        for (int i = 0; i < 4; ++i) Handle(Key.Space);
        Require(output.Text == "你好世界我想去吃饭", "连续联想失败");
        SetCode("nihao");
        Handle(Key.Space);
        prediction.IsChecked = false;
        prediction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(!showingNext && !ime.PredictionEnabled, "联想未关闭");
        prediction.IsChecked = true;
        prediction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SetCode("nihao");
        Handle(Key.Space);
        Handle(Key.Escape);
        Require(!showingNext && ime.Candidates().Length == 0, "收起联想失败");
        SetCode("nihao");
        Handle(Key.Space);
        string before = output.Text;
        Handle(Key.Back);
        Require(!showingNext && output.Text == before, "退格取消联想误删文字");
        Handle(Key.Back);
        Require(output.Text == before.Substring(0, before.Length - 1), "退格删除失败");
        SetCode("vsd");
        Snapshot(Path.Combine(folder, "long.png"));
        Require(!File.ReadAllText(settingsFile).Contains("你好"), "不得保存试打内容");
        Console.WriteLine("Single-line candidate, gear, preferences and input checks passed.");
    }
}
