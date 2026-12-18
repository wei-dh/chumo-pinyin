using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

internal sealed partial class Preview
{
    // Local, per-session connection. No application text or document contents
    // cross it. The foreground TSF client submits one IME command at a time.
    const int Signature = 0x434D0400, Poll = 257, ClickMessage = 0x84b1;
    const int Inline = 0x10000, Reading = 16;
    static readonly string Pipe = "ChumoPinyin.040." + Process.GetCurrentProcess().SessionId;
    IntPtr owner;
    uint ownerProcess;
    Point anchor;
    int pending = -1;
    bool testHost, editingLexicon;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle h, out uint pid);

    static string UserFolder()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChumoPinyin");
        Directory.CreateDirectory(path);
        return path;
    }

    static string Preferences() { return Path.Combine(UserFolder(), "appearance.txt"); }

    bool Foreground(uint pid)
    {
        uint foreground;
        return testHost || (GetWindowThreadProcessId(GetForegroundWindow(), out foreground) != 0 && foreground == pid);
    }

    void Forget()
    {
        pending = -1;
        owner = IntPtr.Zero;
        ownerProcess = 0;
        editingLexicon = false;
        Reset();
    }

    byte[] DispatchKey(uint pid, int[] req)
    {
        IntPtr client = new IntPtr(req[1]);
        uint actual;
        int key = req[2] & ~Inline;
        if (req[0] != Signature || client == IntPtr.Zero ||
            GetWindowThreadProcessId(client, out actual) == 0 || actual != pid) return null;
        if (key == 0)
        {
            if (owner == client && pid == ownerProcess) Forget();
            return new byte[8];
        }
        if (!Foreground(pid) || key < 0 || key > Poll) return null;
        if (client != owner || pid != ownerProcess)
        {
            if (key == Poll) return null;
            Forget();
            owner = client;
            ownerProcess = pid;
            editingLexicon = LexiconWindow.IsManager(pid);
            ReadSettings();
            lastSaved = Settings();
        }
        anchor = new Point(req[3], req[4]);
        floatingReading = (req[2] & Inline) == 0;
        if (key == Poll)
        {
            if (pending < 0) return null;
            key = pending;
        }
        pending = -1;
        string commit = "";
        insert = delegate(string text) { commit = text; };
        bool used = Feed(key);
        insert = null;
#if VERIFY
        if (testHost) CheckServiceFrame(commit);
#endif
        bool composing = !floatingReading && preedit.Length > 0 && commit.Length == 0;
        var data = Encoding.Unicode.GetBytes(composing ? preedit : commit);
        if (data.Length > 8192) { Forget(); return null; }
        var reply = new byte[8 + data.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(State | (used ? 8 : 0) | (composing ? Reading : 0)), 0, reply, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(data.Length), 0, reply, 4, 4);
        Buffer.BlockCopy(data, 0, reply, 8, data.Length);
        return reply;
    }

    static bool ReadRequest(Stream stream, byte[] bytes)
    {
        int start = 0;
        while (start < bytes.Length)
        {
            var read = stream.BeginRead(bytes, start, bytes.Length - start, null, null);
            if (!read.AsyncWaitHandle.WaitOne(800)) return false;
            int count = stream.EndRead(read);
            if (count == 0) return false;
            start += count;
        }
        return true;
    }

    static bool AcceptClient(NamedPipeServerStream server)
    {
        // A startup probe can connect and close before WaitForConnection.
        // In that case .NET Framework throws before the stream is connected,
        // so we must dispose it and create a fresh instance, not Disconnect it.
        try { server.WaitForConnection(); return true; }
        catch (IOException) { return false; }
    }

    void Listen()
    {
        var acl = new PipeSecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
            PipeAccessRights.FullControl, AccessControlType.Allow));
        for (;;)
        using (var server = new NamedPipeServerStream(testHost ? Pipe + ".test" : Pipe, PipeDirection.InOut,
            1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 256, 16384, acl))
        {
            while (AcceptClient(server))
            {
                try
                {
                    uint pid;
                    var bytes = new byte[20];
                    if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out pid) || !ReadRequest(server, bytes)) continue;
                    var req = new int[5];
                    Buffer.BlockCopy(bytes, 0, req, 0, bytes.Length);
#if VERIFY
                    if (testHost && req[0] == Signature && req[2] == 258)
                    {
                        server.Write(new byte[8], 0, 8);
                        ReadRequest(server, new byte[1]);
                        window.Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
                        return;
                    }
#endif
                    byte[] response = window.Dispatcher.Invoke(new Func<byte[]>(()=>DispatchKey(pid, req)));
                    if (response == null) continue;
                    server.Write(response, 0, response.Length);
                    // Client acknowledges the reply before the reusable pipe is disconnected.
                    ReadRequest(server, new byte[1]);
                }
                catch (IOException) { }
                catch (OperationCanceledException) { return; }
                finally
                {
                    // A client can close its pipe at any point, even before
                    // sending the request. Reset broken pipes as well.
                    try { server.Disconnect(); }
                    catch (IOException) { }
                }
            }
        }
    }

    void Serve(Application app, bool test)
    {
        testHost = test;
        // Create the compositor and load WPF templates before accepting the
        // first synchronous TSF edit. The foreground app must not wait for JIT.
        window.Opacity = 0;
        window.Left = -10000;
        window.Show();
        window.UpdateLayout();
        window.Hide();
        if (!testHost) window.Opacity = 1;
        refresh = delegate { Place(anchor); };
        clicked = delegate(int key) {
            if (owner == IntPtr.Zero || !Foreground(ownerProcess)) return;
            pending = key;
            PostMessage(owner, ClickMessage, IntPtr.Zero, IntPtr.Zero);
        };
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        expiry.Tick += delegate {
            if (owner != IntPtr.Zero && !Foreground(ownerProcess)) Forget();
        };
        expiry.Start();
        var worker = new Thread(Listen) { IsBackground = true };
        worker.Start();
        if (test)
        {
            var stop = new DispatcherTimer { Interval = TimeSpan.FromSeconds(40) };
            stop.Tick += delegate { app.Shutdown(); };
            stop.Start();
        }
        app.Run();
    }

    static void PrepareProfile(string home, string profile)
    {
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(Path.Combine(profile, "lua"));
        foreach (string file in new[] { "chumo_pinyin.schema.yaml", "chumo_pinyin.dict.yaml",
            "lua/chumo_model.lua", "lua/chumo_phrases.lua", "lua/chumo_predict.lua", "lua/chumo_quick.lua",
            "lua/chumo_correct.lua", "lua/chumo_common.lua" })
            File.Copy(Path.Combine(home, "src", file), Path.Combine(profile, file), true);
        File.WriteAllText(Path.Combine(profile, "default.custom.yaml"), "patch:\n  schema_list:\n    - schema: chumo_pinyin\n");
        string custom = Path.Combine(profile, "chumo_pinyin.custom.yaml");
        if (!File.Exists(custom)) File.WriteAllText(custom, "patch:\n  menu/page_size: 5\n");
        string phrases = Path.Combine(profile, "chumo_private.txt");
        if (!File.Exists(phrases)) File.WriteAllText(phrases, "# 私人短语\n");
    }

    static int RunService(Application app)
    {
        bool first;
        using (var mutex = new Mutex(true, "Local\\" + Pipe, out first))
        {
            if (!first) return 0;
            string home = AppDomain.CurrentDomain.BaseDirectory;
            string profile = Path.Combine(UserFolder(), "profile");
            PrepareProfile(home, profile);
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + Pipe + ".quit"))
            using (var engine = new Engine(Path.Combine(home, "data"), profile))
            {
                var bar = new Preview(engine, Preferences());
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                // Wait for the current spelling to be committed or cancelled.
                // Do not abandon an inline composition during a service update.
                timer.Tick += delegate { if (bar.code.Length == 0 && quit.WaitOne(0)) app.Shutdown(); };
                timer.Start();
                try { bar.Serve(app, false); }
                finally { bar.personal.Flush(); }
            }
        }
        return 0;
    }

    static int StopService()
    {
        // The previous version owns the same per-session pipe until the
        // dispatcher and Rime have both shut down. Do not race its shutdown.
        EventWaitHandle stop = null;
        var elapsed = Stopwatch.StartNew();
        try
        {
            while (elapsed.ElapsedMilliseconds < 10000)
            {
                Mutex running;
                if (!Mutex.TryOpenExisting("Local\\" + Pipe, out running)) return 0;
                running.Dispose();
                if (stop == null && EventWaitHandle.TryOpenExisting("Local\\" + Pipe + ".quit", out stop))
                    stop.Set();
                Thread.Sleep(100);
            }
            if (stop != null) stop.Reset(); // A timed-out update must not quit later.
            return 1;
        }
        finally { if (stop != null) stop.Dispose(); }
    }
}
