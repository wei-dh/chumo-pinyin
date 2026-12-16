using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Data.Text;
using Windows.Foundation;

internal sealed class ClipItem
{
    public readonly string Value, Kind;
    public readonly bool Generated;
    public bool IsText { get { return Kind == "文字"; } }

    public ClipItem(string text, string kind = "文字", bool generated = false)
    {
        Value = text; Kind = kind; Generated = generated;
    }

    public static ClipItem FileName(string path)
    {
        // Never retain the directory or follow a path on disk.
        string name = path.Substring(Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/')) + 1);
        int dot = name.LastIndexOf('.');
        string ext = dot < 0 ? "" : name.Substring(dot).ToLowerInvariant();
        bool image = Array.IndexOf(new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff",
            ".webp", ".heic", ".avif", ".svg", ".ico", ".jfif" }, ext) >= 0;
        return new ClipItem(name, image ? "图片" : "文件");
    }
}

// Read on demand, only when the clipboard tab is opened or refreshed.
// No clipboard listener, simulated Ctrl+V, or persistent second history.
internal sealed class ClipPage
{
    public readonly List<ClipItem> Items = new List<ClipItem>();
    public string Notice = "";
    const int MaxRows = 50;
    const uint UnicodeText = 13, FileDrop = 15;

    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
    static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder buffer, uint length);

    static bool Excluded()
    {
        if (IsClipboardFormatAvailable(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"))) return true;
        uint flag = RegisterClipboardFormat("CanIncludeInClipboardHistory");
        if (!IsClipboardFormatAvailable(flag)) return false;
        IntPtr h = GetClipboardData(flag);
        if (h == IntPtr.Zero || GlobalSize(h).ToUInt64() < 4) return true;
        IntPtr p = GlobalLock(h);
        if (p == IntPtr.Zero) return true;
        try { return Marshal.ReadInt32(p) != 1; }
        finally { GlobalUnlock(h); }
    }

    static string UnicodeBlock(uint format)
    {
        IntPtr h = GetClipboardData(format);
        if (h == IntPtr.Zero) return null;
        ulong chars = GlobalSize(h).ToUInt64() / 2;
        if (chars > 1024 * 1024 || chars == 0) return null;
        IntPtr p = GlobalLock(h);
        if (p == IntPtr.Zero) return null;
        try {
            string value = Marshal.PtrToStringUni(p, (int)chars);
            int end = value.IndexOf('\0');
            return end < 0 ? value : value.Substring(0, end);
        }
        finally { GlobalUnlock(h); }
    }

    public void Add(ClipItem item)
    {
        if (item == null || String.IsNullOrEmpty(item.Value) || Items.Count >= MaxRows) return;
        if (item.IsText && Items.Exists(x => x.IsText && x.Value == item.Value)) return;
        Items.Add(item);
    }

    void ReadCurrent()
    {
        for (int attempt = 0; !OpenClipboard(IntPtr.Zero); ++attempt)
        {
            if (attempt == 4) { Notice = "剪贴板正忙，请刷新"; return; }
            Thread.Sleep(30);
        }
        try {
            if (Excluded()) { Notice = "当前内容已由来源应用保护"; return; }
            if (IsClipboardFormatAvailable(FileDrop))
            {
                IntPtr drop = GetClipboardData(FileDrop);
                if (drop == IntPtr.Zero) return;
                uint count = DragQueryFile(drop, UInt32.MaxValue, null, 0);
                for (uint i = 0; i < Math.Min(count, MaxRows); ++i)
                {
                    uint size = DragQueryFile(drop, i, null, 0);
                    if (size == 0 || size > 32767) continue;
                    var path = new StringBuilder((int)size + 1);
                    if (DragQueryFile(drop, i, path, size + 1) > 0) Add(ClipItem.FileName(path.ToString()));
                }
                if (count > MaxRows) Notice = "已显示前 50 个文件";
                return;
            }
            uint file = RegisterClipboardFormat("FileNameW");
            if (IsClipboardFormatAvailable(file))
            {
                string path = UnicodeBlock(file);
                if (!String.IsNullOrEmpty(path)) { Add(ClipItem.FileName(path)); return; }
            }
            string ext = IsClipboardFormatAvailable(RegisterClipboardFormat("PNG")) ||
                IsClipboardFormatAvailable(RegisterClipboardFormat("image/png")) ? ".png" :
                IsClipboardFormatAvailable(RegisterClipboardFormat("JFIF")) ||
                IsClipboardFormatAvailable(RegisterClipboardFormat("image/jpeg")) ? ".jpg" : null;
            if (ext != null) { Add(new ClipItem("剪贴板图片" + ext, "图片", true)); return; }
            if (IsClipboardFormatAvailable(UnicodeText))
            {
                string text = UnicodeBlock(UnicodeText);
                if (text == null) Notice = "当前文字过长或暂时无法读取";
                else Add(new ClipItem(text));
            }
            if (Items.Count == 0 && (IsClipboardFormatAvailable(8) || IsClipboardFormatAvailable(2) || IsClipboardFormatAvailable(17)))
                Add(new ClipItem("剪贴板图片.bmp", "图片", true));
        }
        finally { CloseClipboard(); }
    }

    // Resolve WinRT operations using the metadata included with Windows.
    // No Windows SDK or external segmentation library is required.
    static Task<T> Result<T>(IAsyncOperation<T> operation)
    {
        var task = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed = (op, status) => {
            try { task.TrySetResult(op.GetResults()); }
            catch (Exception e) { task.TrySetException(e); }
        };
        return task.Task;
    }

    internal async Task AddHistory(DataPackageView data, bool first, DateTimeOffset timestamp)
    {
        if (data.Contains(StandardDataFormats.StorageItems))
        {
            foreach (var file in await Result(data.GetStorageItemsAsync()))
                Add(ClipItem.FileName(file.Name));
        }
        else if (data.Contains(StandardDataFormats.Bitmap))
        {
            if (first && Items.Count > 0 && Items[0].Kind == "图片") return;
            Add(new ClipItem("剪贴板图片 " + timestamp.ToLocalTime().ToString("HH-mm-ss") + ".bmp", "图片", true));
        }
        else if (data.Contains(StandardDataFormats.Text))
            Add(new ClipItem(await Result(data.GetTextAsync())));
    }

    public static async Task<ClipPage> Read(CancellationToken token)
    {
        var page = new ClipPage();
        // Direct Win32 reads can block on the copying application. WinRT's
        // clipboard class must instead be activated on the WPF STA thread.
        await Task.Run(() => page.ReadCurrent(), token);
        token.ThrowIfCancellationRequested();
        try {
            var result = await Result(Clipboard.GetHistoryItemsAsync());
            if (result.Status != ClipboardHistoryItemsResultStatus.Success)
            {
                if (page.Notice == "") page.Notice = "历史不可用 · 可按 Win + V 查看";
                return page;
            }
            bool first = true;
            foreach (var item in result.Items)
            {
                if (token.IsCancellationRequested || page.Items.Count >= MaxRows) break;
                try { await page.AddHistory(item.Content, first, item.Timestamp); }
                catch (Exception) { page.Notice = "部分历史内容不可用"; }
                first = false;
            }
        }
        catch (Exception) { if (page.Notice == "") page.Notice = "历史不可用 · 可按 Win + V 查看"; }
        return page;
    }
}

internal static class ClipWords
{
    // Keep every gap between Windows word ranges, including spaces, line
    // breaks, emoji and punctuation. Selecting all must recover the original.
    static int ElementEnd(string text, int start)
    {
        if (text[start] == '\r' && start + 1 < text.Length && text[start+1] == '\n') return start + 2;
        int end = start + StringInfo.GetNextTextElement(text, start).Length;
        while (end < text.Length)
        {
            if (text[end] == '\u200d' && end + 1 < text.Length)
                end += 1 + StringInfo.GetNextTextElement(text, end+1).Length;
            else if (end+1 < text.Length && text[end] == '\ud83c' && text[end+1] >= '\udffb' && text[end+1] <= '\udfff')
                end += 2;
            else break;
        }
        return end;
    }

    public static int PageEnd(string text, int start)
    {
        if (text.Length - start <= 256) return text.Length;
        int pos = start, boundary = start;
        while (pos < text.Length)
        {
            int end = ElementEnd(text, pos);
            if (end - start > 256)
                return boundary > start ? boundary : pos > start ? pos : end;
            if (end - start > 192 && (Char.IsWhiteSpace(text[pos]) || Char.IsPunctuation(text[pos]))) boundary = end;
            pos = end;
        }
        return pos;
    }

    public static List<string> Split(string text, bool characters)
    {
        var result = new List<string>();
        var ranges = new Dictionary<int,int>();
        if (!characters)
        {
            try {
                foreach (var word in new WordsSegmenter("zh-Hans").GetTokens(text))
                {
                    var part = word.SourceTextSegment;
                    ranges[(int)part.StartPosition] = (int)(part.StartPosition + part.Length);
                }
            }
            catch (Exception) { ranges.Clear(); } // Character mode on minimal language installations.
        }
        for (int pos = 0; pos < text.Length; )
        {
            int end;
            if (!ranges.TryGetValue(pos, out end) || end <= pos || end > text.Length || end - pos > 64)
                end = ElementEnd(text, pos);
            result.Add(text.Substring(pos, end - pos));
            pos = end;
        }
        return result;
    }
}
