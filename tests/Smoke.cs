using System;
using System.Linq;
using System.Text;

internal static class Smoke
{
    static string[] Type(Engine ime, string code)
    {
        ime.Clear();
        foreach (char c in code) ime.Key(c);
        string[] words = ime.Candidates();
        Console.WriteLine("{0,-17} {1}", code, string.Join(" | ", words));
        return words;
    }

    static void Check(bool passed, string item)
    {
        if (!passed) throw new Exception("Failed: " + item);
    }

    static void Corrections(Engine ime)
    {
        Check(ime.CorrectionEnabled, "correction default");
        Check(Type(ime, "jiantiebanlishi").First() == "剪贴板历史", "clipboard vocabulary");
        Check(Type(ime, "kaitibaogao").First() == "开题报告", "research vocabulary");
        Check(Type(ime, "nihap").First() == "你好", "neighboring key");
        Check(ime.Key(' ') == "你好" && ime.Candidates().First() == "呀", "predict after correction");
        Check(Type(ime, "niihao").First() == "你好", "repeated key");
        Check(Type(ime, "niho").Contains("你好") && ime.Candidates().First() == "霓虹",
            "preserve first choice for short ambiguous input");
        Check(Type(ime, "zohngguo").First() == "中国", "transposition");
        Check(Type(ime, "pinynjiucuo").First() == "拼音纠错", "omission");
        Check(Type(ime, "jiantieabnlishi").First() == "剪贴板历史", "extended vocabulary correction");
        Check(Type(ime, "wohao").First() == "我好", "exact phrase stays first");
        Check(Type(ime, "ni'hao").First() == "你好", "explicit segmentation");
        ime.CorrectionEnabled = false;
        Check(!Type(ime, "zohngguo").Contains("中国"), "correction disabled");
        ime.CorrectionEnabled = true;
    }

    static void UniqueWords(Engine ime)
    {
        foreach (var code in new[] { "houxuanci", "kaifahuanjing", "jiqixuexi", "shenduxueximoxing" })
        {
            var first = Type(ime, code);
            Check(first.Distinct().Count() == first.Length && first.Length == 5, "deduplicate after conversion");
            Check(ime.Candidates(true, true).Last() == "⚙", "count only distinct candidates before gear");
            Check(ime.MorePages && ime.Key('=') == "", "page after deduplication");
            Check(!ime.Candidates().Intersect(first).Any(), "duplicate across pages");
            Check(ime.Key('-') == "" && ime.Candidates().SequenceEqual(first), "restore distinct first page");
        }
    }

    static void Predictions(Engine ime)
    {
        Check(ime.PredictionEnabled, "prediction default");
        Type(ime, "nihao");
        Check(ime.Key(' ') == "你好", "commit only selected word");
        var menu = ime.Candidates();
        Console.WriteLine("你好 → " + string.Join(" | ", menu));
        Check(menu.SequenceEqual(new[] { "呀", "吗", "世界", "啊", "朋友" }), "next word menu");
        Check(ime.MorePages && ime.Key('=') == "", "prediction page down");
        var second = ime.Candidates();
        Check(ime.Page == 1 && second.First() == "请问" && ime.MorePages, "second prediction page");
        Check(ime.Key(0xff56) == "", "prediction Next key");
        var all = menu.Concat(second).Concat(ime.Candidates()).ToList();
        for (int page = 3; page <= 5; ++page)
        {
            Check(ime.MorePages && ime.Key('=') == "", "extended predictions");
            all.AddRange(ime.Candidates());
            Check(ime.Page == page, "prediction page index");
        }
        Check(!ime.MorePages && all.Distinct().Count() == 30, "prediction end / duplicates");
        for (int page = 5; page > 2; --page) Check(ime.Key('-') == "", "back through extended pages");
        Check(ime.Key(0xff55) == "" && ime.Candidates().SequenceEqual(second), "prediction page up");
        Check(ime.Key('-') == "" && ime.Candidates().SequenceEqual(menu), "prediction first again");
        Check(ime.Key('3') == "世界", "append suggestion only");
        Type(ime, "nihao");
        Check(ime.Key(' ') == "你好" && ime.Key('=') == "" && ime.Key('1') == "请问",
            "second page selection");
        Check(ime.Candidates().First() == "一下", "continue after paging");
        Type(ime, "jiantieban");
        Check(ime.Key(' ') == "剪贴板", "clipboard predictions");
        for (int n = 0; n < 4; ++n) Check(ime.Key('=') == "", "clipboard page");
        Check(ime.Candidates().SequenceEqual(new[] { "界面" }) && !ime.MorePages, "short final page");
        Check(ime.Key('5') == "" && !ime.Handled && !ime.Candidates().Any(),
            "empty slot must not select a word from another page");

        Type(ime, "wo");
        Check(ime.Key('1') == "我" && ime.Key(' ') == "想", "select by space");
        Check(ime.Key('1') == "去" && ime.Key('1') == "吃饭", "multi-step context");
        Type(ime, "jintian");
        Check(ime.Key(' ') == "今天" && ime.Key('1') == "天气", "first continuation");
        Check(ime.Candidates().First() == "真好", "longer match wins");
        Type(ime, "zhonghua");
        Check(ime.Key(' ') == "中华" && ime.Candidates().Contains("人民共和国"),
              "frequency fallback with simplified characters");

        Type(ime, "nihao");
        ime.Key(' ');
        ime.Key('=');
        foreach (char c in "shurufa") Check(ime.Key(c) == "", "no accidental commit");
        Check(ime.Key(' ') == "输入法", "continue typing without losing first key");
        Check(ime.Key(',') == "，" && !ime.Candidates().Any(), "punctuation replaces suggestions");
        foreach (int key in new[] { 0xff1b, 0xff08, 0xff0d, (int)'6' })
        {
            Type(ime, "nihao");
            ime.Key(' ');
            Check(ime.Key(key) == "" && !ime.Candidates().Any(), "dismiss " + key);
            Check(ime.Handled == (key == 0xff1b || key == 0xff08), "forward or consume " + key);
        }
        Type(ime, "nihao");
        ime.Key(' ');
        ime.PredictionEnabled = false;
        Check(!ime.Candidates().Any(), "toggle hides current predictions");
        Type(ime, "nihao");
        Check(ime.Key(' ') == "你好" && !ime.Candidates().Any(), "disabled");
        ime.PredictionEnabled = true;
        Type(ime, "nihao");
        Check(ime.Key(' ') == "你好" && ime.Candidates().Any(), "re-enabled");
        ime.Clear();
        Check(!ime.Candidates().Any(), "cleared prediction stays dismissed");
        Type(ime, "vrq");
        Check(ime.Key(' ').Length == 10 && !ime.Candidates().Any(), "no date prediction");
        Type(ime, "banbenguanli");
        Check(ime.Key(' ') == "版本管理" && ime.Candidates().First() == "自定联想",
              "local preference");
    }

    static void Gear(Engine ime)
    {
        var menu = Type(ime, "nihao");
        Check(menu.Length == 5, "5 selectable words");
        string[] labels = ime.Candidates(true, true);
        Console.WriteLine("Menu comments: " + string.Join(" | ", labels));
        Check(labels.Length == 6 && labels[5] == "⚙" && ime.Candidates(true)[5] == "", "gear, no text");
        Check(ime.Label(4) == "5" && ime.Label(5) == " ", "gear has no numeric label");
        Check(ime.Click(5) == "" && ime.Handled, "gear does not commit");
        Console.WriteLine("Settings: " + string.Join(" | ", ime.Candidates(true, true)));
        Check(ime.Candidates(true, true).First() == "关闭联想", "settings open");
        Check(ime.Click(4) == "" && ime.Candidates().SequenceEqual(menu), "return to spelling");
        Check(ime.Click(0) == "你好", "mouse commit");
        Check(ime.Candidates(true, true).Last() == "⚙", "gear in predictions");
        Check(ime.Click(5) == "" && ime.Key(0xff1b) == "" && ime.Candidates().First() == "呀", "return to predictions");
        Check(ime.Click(5) == "" && ime.Click(0) == "" && !ime.PredictionEnabled, "turn off in menu");
        Check(!ime.Candidates(true).Any(), "no stale predictions");
        Type(ime, "nihao");
        Check(ime.Click(5) == "" && ime.Click(0) == "" && ime.PredictionEnabled, "turn on in menu");
        Check(ime.Key(' ') == "你好" && ime.Key('3') == "世界", "preserve input after settings");
        Type(ime, "vxq");
        Check(ime.Key(',', 4) == "" && ime.Candidates(true, true).First() == "关闭联想", "Ctrl+, short page");
        Check(ime.Key('5') == "" && ime.Candidates().Length == 2, "close options via keyboard");
        Type(ime, "shi");
        ime.Key('=');
        Check(ime.Candidates().Length == 5 && ime.Candidates(true, true).Last() == "⚙", "gear after page down");
        Check(ime.Click(5) == "" && ime.Candidates(true, true).Last() == "返回", "gear on second page");
        Check(ime.Key(0xff1b) == "" && ime.Candidates().Any(), "restore spelling after paging");
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            using (var ime = new Engine(args[0], args[1]))
            {
                Check(Type(ime, "nihao").Contains("你好"), "nihao");
                Check(Type(ime, "shurufa").Contains("输入法"), "simplified Chinese");
                Check(Type(ime, "chumopinyin").First() == "初墨拼音", "project vocabulary");
                Check(ime.Key(' ') == "初墨拼音", "space commit");
                Check(Type(ime, "banbenguanli").Contains("版本管理"), "public dictionary");
                Check(Type(ime, "vcs").First() == "初墨私有测试", "private phrase");
                Check(!Type(ime, "vc").Contains("初墨私有测试"), "private prefix");
                Check(Type(ime, "vhelp").Length == 5, "help menu");
                Check(Type(ime, "vrq").First() == DateTime.Now.ToString("yyyy-MM-dd"), "date");
                Check(Type(ime, "vsj").First().Length == 5, "time");
                Check(Type(ime, "vxq").First().StartsWith("星期"), "weekday");
                Check(Type(ime, "vsd").First() == "收到，谢谢！", "quick replies");
                Check(ime.Key('2') == "收到，我看一下。", "number commit");
                var first = Type(ime, "shi");
                Check(first.Length == 5, "page size");
                ime.Key('=');
                Check(ime.Candidates().Length == 5 && !ime.Candidates().SequenceEqual(first), "next page");
                ime.Key('-');
                Check(ime.Candidates().SequenceEqual(first), "previous page");
                ime.Key(0xff1b);
                Check(ime.Candidates().Length == 0, "escape");
                Corrections(ime);
                UniqueWords(ime);
                Predictions(ime);
                Gear(ime);
            }
            Console.WriteLine("Rime smoke tests passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
