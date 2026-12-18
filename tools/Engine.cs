using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// The editor and Windows input service use the same x86 Rime API.
internal sealed class Engine : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Traits
    {
        public int size;
        public IntPtr shared, user, name, code, version, app, modules;
        public int level;
        public IntPtr log, prebuilt, staging;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Context
    {
        public int size;
        // RimeComposition
        public int length, cursor, start, end;
        public IntPtr preedit;
        // RimeMenu
        public int pageSize, page, last, highlighted, count;
        public IntPtr candidates, keys;
        public IntPtr preview, labels;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Commit
    {
        public int size;
        public IntPtr text;
    }

    private const CallingConvention C = CallingConvention.Cdecl;
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeSetup(ref Traits t);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeInitialize(IntPtr t);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeStartMaintenance(int full);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeJoinMaintenanceThread();
    [DllImport("rime.dll", CallingConvention=C)] private static extern UIntPtr RimeCreateSession();
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeSelectSchema(UIntPtr id, string name);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeGetOption(UIntPtr id, string option);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeSetOption(UIntPtr id, string option, int value);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeSetProperty(UIntPtr id, byte[] name, byte[] value);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeGetProperty(UIntPtr id, string name, [Out] byte[] value, UIntPtr size);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeProcessKey(UIntPtr id, int code, int mask);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeSelectCandidateOnCurrentPage(UIntPtr id, UIntPtr index);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeClearComposition(UIntPtr id);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeGetContext(UIntPtr id, ref Context c);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeFreeContext(ref Context c);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeGetCommit(UIntPtr id, ref Commit c);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeFreeCommit(ref Commit c);
    [DllImport("rime.dll", CallingConvention=C)] private static extern int RimeDestroySession(UIntPtr id);
    [DllImport("rime.dll", CallingConvention=C)] private static extern void RimeFinalize();

    private readonly List<IntPtr> strings = new List<IntPtr>();
    private UIntPtr session;
    private bool initialized;

    private IntPtr Utf8(string s)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(s + "\0");
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length);
        strings.Add(ptr);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    private static string Read(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return "";
        int length = 0;
        while (Marshal.ReadByte(ptr, length) != 0) ++length;
        byte[] bytes = new byte[length];
        Marshal.Copy(ptr, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
    }

    public Engine(string shared, string user)
    {
        try
        {
            var t = new Traits {
                size = Marshal.SizeOf(typeof(Traits)) - 4,
                shared = Utf8(Path.GetFullPath(shared)), user = Utf8(Path.GetFullPath(user)),
                app = Utf8("rime.chumo"), log = Utf8(""), level = 2
            };
            RimeSetup(ref t);
            RimeInitialize(IntPtr.Zero);
            initialized = true;
            RimeStartMaintenance(1);
            RimeJoinMaintenanceThread();
            session = RimeCreateSession();
            if (session == UIntPtr.Zero || RimeSelectSchema(session, "chumo_pinyin") == 0)
                throw new InvalidOperationException("无法加载初墨拼音，请检查小狼毫版本和词库。");
        }
        catch { Dispose(); throw; }
    }

    public bool PredictionEnabled
    {
        get { return RimeGetOption(session, "chumo_prediction") != 0; }
        set { RimeSetOption(session, "chumo_prediction", value ? 1 : 0); }
    }

    public bool CorrectionEnabled
    {
        get { return RimeGetOption(session, "chumo_correction") != 0; }
        set { RimeSetOption(session, "chumo_correction", value ? 1 : 0); }
    }

    public void SetFrequent(string key, string choices)
    {
        RimeSetProperty(session, Encoding.UTF8.GetBytes("chumo_freq/" + key + "\0"),
            Encoding.UTF8.GetBytes(choices + "\0"));
    }

    public string Source()
    {
        var data = new byte[64];
        if (RimeGetProperty(session, "chumo_source", data, (UIntPtr)data.Length) == 0) return "";
        return Encoding.UTF8.GetString(data).TrimEnd('\0');
    }

    public bool Handled { get; private set; }
    public string Preedit { get; private set; }
    public int Page { get; private set; }
    public bool MorePages { get; private set; }

    public string Click(int index)
    {
        Handled = RimeSelectCandidateOnCurrentPage(session, new UIntPtr((uint)index)) != 0;
        return Result();
    }

    public string Key(int code, int mask = 0)
    {
        Handled = RimeProcessKey(session, code, mask) != 0;
        return Result();
    }

    private string Result()
    {
        var commit = new Commit { size = Marshal.SizeOf(typeof(Commit)) - 4 };
        if (RimeGetCommit(session, ref commit) == 0) return "";
        try { return Read(commit.text); }
        finally { RimeFreeCommit(ref commit); }
    }

    public void Clear() { RimeClearComposition(session); }

    public string Label(int index)
    {
        var ctx = new Context { size = Marshal.SizeOf(typeof(Context)) - 4 };
        if (RimeGetContext(session, ref ctx) == 0) return null;
        try
        {
            if (ctx.labels == IntPtr.Zero || index < 0 || index >= ctx.count) return null;
            return Read(Marshal.ReadIntPtr(ctx.labels, index * IntPtr.Size));
        }
        finally { RimeFreeContext(ref ctx); }
    }

    public string[] Candidates(bool includeActions = false, bool comments = false)
    {
        Preedit = "";
        Page = 0;
        MorePages = false;
        var ctx = new Context { size = Marshal.SizeOf(typeof(Context)) - 4 };
        if (RimeGetContext(session, ref ctx) == 0) return new string[0];
        try
        {
            // Keep segmentation (and already converted syllables) from the same
            // engine frame as the menu. Enter still commits the raw spelling.
            Preedit = Read(ctx.preedit).Replace(' ', '\'');
            Page = ctx.page;
            MorePages = ctx.last == 0 && ctx.count > 0;
            var words = new List<string>();
            // Each RimeCandidate stores three pointers (text, comment, reserved).
            for (int i = 0; i < ctx.count; ++i)
            {
                int offset = i * 3 * IntPtr.Size;
                string text = Read(Marshal.ReadIntPtr(ctx.candidates, offset));
                if (includeActions || text.Length != 0)
                    words.Add(comments ? Read(Marshal.ReadIntPtr(ctx.candidates, offset + IntPtr.Size)) : text);
            }
            return words.ToArray();
        }
        finally { RimeFreeContext(ref ctx); }
    }

    public void Dispose()
    {
        if (session != UIntPtr.Zero) RimeDestroySession(session);
        session = UIntPtr.Zero;
        if (initialized) RimeFinalize();
        initialized = false;
        foreach (IntPtr p in strings) Marshal.FreeHGlobal(p);
        strings.Clear();
    }
}
