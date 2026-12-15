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
            }
            Console.WriteLine("Rime smoke tests passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
