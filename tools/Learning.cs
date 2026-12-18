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
    const int Threshold = 3, Capacity = 4096;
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
        if (!enabled) { if (changed) Publish(); return; }
        try
        {
            if (changed || stamp != File.GetLastWriteTimeUtc(path) || SaveError) Sync(false);
        }
        catch (IOException) { SaveError = true; }
        catch (UnauthorizedAccessException) { SaveError = true; }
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
        // Synchronous TSF request: update only the affected key, never sort
        // the whole dictionary while the foreground application is waiting.
        string prefix = key + "\t";
        var top = counts.Where(x => x.Value >= Threshold && x.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Take(Spelling(key) ? 5 : 30).Select(x => x.Key.Substring(prefix.Length)).ToArray();
        string old;
        int added = top.Length - (published.TryGetValue(key, out old) ? old.Split(' ').Length : 0);
        if (Spelling(key)) Words += added; else Pairs += added;
        string choices = String.Join(" ", top);
        if (old != choices) ime.SetFrequent(key, published[key] = choices);
    }

    void Publish()
    {
        var next = new Dictionary<string, string>();
        Words = Pairs = 0;
        if (enabled)
        {
            var rows = counts.Where(x => x.Value >= Threshold).OrderByDescending(x => x.Value)
                .ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key.Split('\t'));
            foreach (var group in rows.GroupBy(x => x[0]))
            {
                bool spelling = Spelling(group.Key);
                var top = group.Take(spelling ? 5 : 30).Select(x => x[1]).ToArray();
                if (spelling) Words += top.Length; else Pairs += top.Length;
                next[group.Key] = String.Join(" ", top);
            }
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

    bool Sync(bool clear)
    {
        try
        {
            using (File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var merged = new Dictionary<string, int>();
                Guid disk = Guid.Empty;
                if (!clear && File.Exists(path))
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
                                value < 1 || value > 9999 || merged.Count >= Capacity)
                                throw new InvalidDataException();
                            merged[fields[0] + "\t" + fields[1]] = value;
                        }
                    }
                }
                if (clear) disk = Guid.NewGuid();
                if (disk != generation) BreakChain();
                if (clear || (disk == generation && pending.Count != 0))
                {
                    if (!clear)
                        foreach (var item in pending)
                        {
                            int count;
                            merged.TryGetValue(item.Key, out count);
                            merged[item.Key] = Math.Min(9999, count + item.Value);
                        }
                    if (merged.Count > Capacity)
                    {
                        // Reserve room for new habits even when every older
                        // entry has a higher count than a first selection.
                        var keep = merged.Where(x => !pending.ContainsKey(x.Key))
                            .OrderByDescending(x => x.Value).Take(Capacity * 7 / 8);
                        merged = merged.Where(x => pending.ContainsKey(x.Key)).Concat(keep)
                            .Take(Capacity).ToDictionary(x => x.Key, x => x.Value);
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
