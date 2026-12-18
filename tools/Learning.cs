using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;

// Aggregate selected words and transitions. A key is either an exact spelling
// or a Chinese word. No ordered input history or document text is retained.
internal sealed class PersonalLexicon
{
    // Automatic counts are capped at 9999 in all versions. A manual row
    // sorts ahead of them and is never incremented or evicted by learning.
    const int Threshold = 3, Manual = 10000, Capacity = 4096, PerKey = 30;
    readonly string path;
    readonly Engine ime;
    readonly DispatcherTimer timer;
    readonly Dictionary<string, int> pending = new Dictionary<string, int>();
    Dictionary<string, int> counts = new Dictionary<string, int>();
    readonly Dictionary<string, string> published = new Dictionary<string, string>();
    string previous, previousCode;
    readonly Stopwatch interval = new Stopwatch();
    Guid generation;
    DateTime stamp;
    bool enabled;
    public bool SaveError { get; private set; }
    public int Words { get; private set; }
    public int Pairs { get; private set; }

    public PersonalLexicon(Engine engine, string folder)
    {
        ime = engine;
        path = Path.Combine(folder, "frequent.bin");
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += delegate { Flush(); };
    }

    public void BreakChain()
    {
        previous = previousCode = null;
        interval.Reset();
    }

    public void Configure(bool active)
    {
        bool changed = active != enabled;
        enabled = active;
        if (changed) BreakChain();
        try
        {
            if (changed || stamp != File.GetLastWriteTimeUtc(path) || SaveError) Sync(false);
        }
        catch (IOException) { SaveError = true; }
        catch (UnauthorizedAccessException) { SaveError = true; }
        if (changed && SaveError) Publish();
    }

    static bool Word(string text)
    {
        return !String.IsNullOrEmpty(text) && text.Length <= 8 && text.All(c => c >= '\u3400' && c <= '\u9fff');
    }

    static bool Spelling(string code)
    {
        return !String.IsNullOrEmpty(code) && code.Length <= 48 && code[0] != 'v' &&
            code.All(c => c >= 'a' && c <= 'z');
    }

    public sealed class Entry
    {
        public readonly string Id, Key, Text;
        public readonly int Count;
        public bool IsPair { get { return Word(Key); } }
        public bool IsManual { get { return Count == Manual; } }
        public string Input { get { return Key; } }
        public string Output { get { return Text; } }
        public string Source { get { return IsManual ? "手动" : "学习 · " + Count + " 次"; } }

        public Entry(string row, int count)
        {
            Id = row;
            string[] parts = row.Split('\t');
            Key = parts[0];
            Text = parts[1];
            Count = count;
        }
    }

    // The manager uses the same encrypted file and lock, but never opens
    // a second Rime session against the active service's profile.
    public Entry[] Entries()
    {
        return counts.Where(x => x.Value >= Threshold).OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => new Entry(x.Key, x.Value)).ToArray();
    }

    public bool Reload() { return Sync(false); }

    public static string Normalize(string code)
    {
        return code.Trim().ToLowerInvariant().Replace(" ", "").Replace("'", "").Replace('ü', 'v');
    }

    public string Save(Entry original, bool pair, string key, string text)
    {
        key = pair ? key.Trim() : Normalize(key);
        text = text.Trim();
        // The pinyin engine has no initial syllables starting with i or u.
        // v is reserved for the existing shortcut commands.
        if (!pair && (!Spelling(key) || key[0] == 'i' || key[0] == 'u'))
            return "请输入 1 至 48 个拼音字母，不能以 i、u 或 v 开头";
        if (pair && !Word(key)) return "上一个词应为 1 至 8 个汉字";
        if (!Word(text)) return (pair ? "联想词" : "常用词") + "应为 1 至 8 个汉字";
        if (pair && key == text) return "上一个词和联想词不能相同";
        return Edit(original, key + "\t" + text);
    }

    public string Delete(Entry original) { return Edit(original, null); }

    string Edit(Entry original, string replacement)
    {
        string error = null;
        bool ok = Sync(false, delegate(Dictionary<string, int> rows) {
            int old;
            if (original != null)
            {
                if (!rows.TryGetValue(original.Id, out old) || old < Threshold || original.IsManual != (old == Manual))
                    error = "这条记录已发生变化，请刷新词库";
                else if (original.Id == replacement) error = "请先修改词条内容";
                if (error != null) return false;
                rows.Remove(original.Id);
            }
            if (replacement != null)
            {
                string prefix = replacement.Substring(0, replacement.IndexOf('\t') + 1);
                if (rows.TryGetValue(replacement, out old) && old >= Threshold)
                    error = "词库中已有这条记录";
                else if (rows.Count(x => x.Value == Manual && x.Key.StartsWith(prefix, StringComparison.Ordinal)) >= PerKey)
                    error = "同一拼音或上文最多手动添加 30 条";
                else if (rows.Count(x => x.Value == Manual) >= Capacity)
                    error = "个人词库已满，请先删除不需要的条目";
                if (error != null) return false;
                rows[replacement] = Manual;
            }
            return true;
        }, original != null);
        return ok ? null : error ?? "暂时无法保存，请稍后重试";
    }

    public void Select(string spelling, string text, string source)
    {
        if (!enabled || !Word(text)) { BreakChain(); return; }
        var parts = source.Split('/');
        string kind = parts[0];
        string code = spelling.Replace("'", "");
        bool prediction = kind == "prediction";
        if (!prediction && (!Spelling(code) ||
            (kind != "phrase" && kind != "sentence" && kind != "user_phrase" && kind != "chumo_learned")))
        {
            BreakChain();
            return;
        }
        if (!prediction)
        {
            Count(code, text);
            if (parts.Length == 2 && text.StartsWith(parts[1], StringComparison.Ordinal) && parts[1].Length < text.Length)
                Count(parts[1], text.Substring(parts[1].Length));
        }
        if (previous != null && previous != text && interval.Elapsed.TotalSeconds < 15)
        {
            Count(previous, text);
            // Two separately confirmed words also form a new single candidate.
            if (!prediction && previousCode != null && previous.Length + text.Length <= 8 &&
                previousCode.Length + code.Length <= 48)
                Count(previousCode + code, previous + text);
        }
        previous = text;
        previousCode = prediction ? null : code;
        interval.Restart();
        if (pending.Count > 0 && !timer.IsEnabled) timer.Start();
    }

    void Count(string key, string value)
    {
        string row = key + "\t" + value;
        int count, delta;
        counts.TryGetValue(row, out count);
        pending.TryGetValue(row, out delta);
        if (count >= 9999 || (count == 0 && counts.Count >= Capacity + 64)) return;
        counts[row] = count + 1;
        pending[row] = delta + 1;
        if (count + 1 < Threshold) return;
        if (count + 1 == Threshold) { if (Spelling(key)) ++Words; else ++Pairs; }
        // Synchronous TSF request: update only the affected key, never sort
        // the whole dictionary while the foreground application is waiting.
        string prefix = key + "\t";
        var top = counts.Where(x => x.Value >= Threshold && x.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Take(PerKey).Select(x => x.Key.Substring(prefix.Length)).ToArray();
        string old;
        string choices = String.Join(" ", top);
        if (!published.TryGetValue(key, out old) || old != choices) ime.SetFrequent(key, published[key] = choices);
    }

    void Publish()
    {
        if (ime == null) return;
        var next = new Dictionary<string, string>();
        var entries = Entries();
        Words = entries.Count(x => !x.IsManual && !x.IsPair);
        Pairs = entries.Count(x => !x.IsManual && x.IsPair);
        foreach (var group in entries.Where(x => x.IsManual || enabled).GroupBy(x => x.Key))
        {
            next[group.Key] = String.Join(" ", group.Take(PerKey).Select(x => x.Text));
        }
        foreach (var key in published.Keys.Except(next.Keys)) ime.SetFrequent(key, "");
        foreach (var item in next)
        {
            string old;
            if (!published.TryGetValue(item.Key, out old) || item.Value != old)
                ime.SetFrequent(item.Key, item.Value);
        }
        published.Clear();
        foreach (var item in next) published.Add(item.Key, item.Value);
    }

    // The editor and service may be open at once. Merge increments under a
    // short lock. Clearing changes the generation so stale writes cannot undo it.
    public void Flush()
    {
        timer.Stop();
        if (pending.Count != 0) Sync(false);
    }

    public bool Clear()
    {
        BreakChain();
        return Sync(true);
    }

    bool Sync(bool clear, Func<Dictionary<string, int>, bool> edit = null, bool invalidate = false)
    {
        try
        {
            using (File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var merged = new Dictionary<string, int>();
                Guid disk = Guid.Empty;
                if (File.Exists(path))
                {
                    if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException();
                    var data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                    using (var reader = new StringReader(Encoding.UTF8.GetString(data)))
                    {
                        if (!Guid.TryParse(reader.ReadLine(), out disk)) throw new InvalidDataException();
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            var fields = line.Split('\t');
                            int value;
                            if (fields.Length != 3 || !(Word(fields[0]) || Spelling(fields[0])) ||
                                !Word(fields[1]) || !Int32.TryParse(fields[2], out value) ||
                                value < 1 || value > Manual || merged.Count >= Capacity)
                                throw new InvalidDataException();
                            merged[fields[0] + "\t" + fields[1]] = value;
                        }
                    }
                }
                if (disk != generation) BreakChain();
                if (clear || edit != null || (disk == generation && pending.Count != 0))
                {
                    if (clear)
                        merged = merged.Where(x => x.Value == Manual).ToDictionary(x => x.Key, x => x.Value);
                    else if (disk == generation)
                        foreach (var item in pending)
                        {
                            int count;
                            merged.TryGetValue(item.Key, out count);
                            if (count != Manual) merged[item.Key] = Math.Min(9999, count + item.Value);
                        }
                    if (edit != null && !edit(merged)) return false;
                    if (clear || invalidate) { disk = Guid.NewGuid(); BreakChain(); }
                    if (merged.Count > Capacity)
                    {
                        var rows = merged.OrderByDescending(x => x.Value == Manual)
                            .ThenByDescending(x => pending.ContainsKey(x.Key)).ThenByDescending(x => x.Value);
                        merged = rows.Take(Capacity).ToDictionary(x => x.Key, x => x.Value);
                    }
                    var buffer = new StringBuilder().AppendLine(disk.ToString());
                    foreach (var item in merged) buffer.Append(item.Key).Append('\t').AppendLine(item.Value.ToString());
                    var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(buffer.ToString()), null, DataProtectionScope.CurrentUser);
                    string temp = path + ".tmp";
                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                stamp = File.GetLastWriteTimeUtc(path);
                counts = merged;
                generation = disk;
                pending.Clear();
            }
        }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException ||
                ex is CryptographicException)) throw;
            SaveError = true;
            if (pending.Count > 0 && ex is IOException && !(ex is InvalidDataException))
            {
                timer.Interval = TimeSpan.FromSeconds(5);
                timer.Start();
            }
            return false;
        }
        SaveError = false;
        timer.Interval = TimeSpan.FromSeconds(1);
        Publish();
        return true;
    }
}
