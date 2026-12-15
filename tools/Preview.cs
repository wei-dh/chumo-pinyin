using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// A small, local candidate viewer. The system input method is left untouched.
internal sealed class Preview : Form
{
    readonly Engine ime;
    readonly TextBox input = new TextBox();
    readonly TextBox output = new TextBox();
    readonly FlowLayoutPanel row = new FlowLayoutPanel();
    readonly Label hint;
    readonly Button copy;
    static readonly Color Paper = Color.FromArgb(245, 247, 243);
    static readonly Color Ink = Color.FromArgb(26, 48, 47);
    static readonly Color Green = Color.FromArgb(13, 105, 91);
    static readonly Color Tint = Color.FromArgb(222, 238, 230);
    static readonly Color Gray = Color.FromArgb(83, 104, 100);

    static Font Face(float size, bool bold = false)
    {
        return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }

    Label Caption(Control parent, string s, Rectangle bounds, int size, Color color, bool bold = false)
    {
        var l = new Label {
            Text = s, Bounds = bounds, ForeColor = color, Font = Face(size, bold),
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };
        parent.Controls.Add(l);
        return l;
    }

    static Button ActionButton(string text, bool primary, EventHandler action)
    {
        var b = new Button {
            Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseMnemonic = false,
            BackColor = primary ? Green : Tint, ForeColor = primary ? Color.White : Green,
            Font = Face(15, primary), TabStop = false, Margin = new Padding(0, 0, 8, 6)
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += action;
        return b;
    }

    Preview(Engine engine)
    {
        ime = engine;
        Text = "初墨拼音  ·  本地试打";
        Font = Face(15);
        ForeColor = Ink;
        BackColor = Paper;
        ClientSize = new Size(804, 522);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ImeMode = ImeMode.Disable;

        Label seal = Caption(this, "墨", new Rectangle(32, 26, 44, 44), 25, Color.White, true);
        seal.TextAlign = ContentAlignment.MiddleCenter;
        seal.BackColor = Green;
        Caption(this, "初墨拼音", new Rectangle(90, 23, 150, 46), 26, Ink, true);
        Caption(this, "本地试打", new Rectangle(220, 32, 120, 32), 16, Gray);
        var right = Caption(this, "仅在此窗口生效", new Rectangle(552, 30, 220, 36), 14, Gray);
        right.TextAlign = ContentAlignment.MiddleRight;

        var editor = new Panel { Bounds = new Rectangle(32, 96, 740, 174), BackColor = Color.White };
        Controls.Add(editor);
        Caption(editor, "全拼", new Rectangle(20, 10, 62, 46), 15, Gray, true);
        input.SetBounds(84, 14, 632, 36);
        input.BorderStyle = BorderStyle.None;
        input.Font = new Font("Consolas", 27, FontStyle.Regular, GraphicsUnit.Pixel);
        input.ForeColor = Ink;
        input.CharacterCasing = CharacterCasing.Lower;
        input.MaxLength = 64;
        input.TabIndex = 0;
        input.TextChanged += delegate { UpdateCode(); };
        input.KeyDown += KeyPressed;
        editor.Controls.Add(input);
        editor.Controls.Add(new Panel { Bounds = new Rectangle(20, 57, 700, 1), BackColor = Tint });
        row.SetBounds(20, 72, 708, 98);
        row.AutoScroll = true;
        editor.Controls.Add(row);

        Caption(this, "试一试", new Rectangle(32, 284, 72, 36), 15, Gray);
        string[] examples = { "nihao", "chumopinyin", "vrq", "vsj", "vxq", "vsd", "vxx" };
        int x = 104;
        foreach (string code in examples)
        {
            string value = code;
            var example = ActionButton(code, false, delegate {
                input.Text = value;
                input.Focus();
                input.SelectAll();
            });
            int width = code.Length > 6 ? 152 : code.Length > 3 ? 98 : 73;
            example.SetBounds(x, 284, width, 36);
            Controls.Add(example);
            x += width + 9;
        }

        Caption(this, "已选文字", new Rectangle(32, 341, 140, 32), 16, Ink, true);
        var clear = ActionButton("清空", false, delegate { output.Clear(); input.Focus(); });
        clear.SetBounds(626, 340, 68, 32);
        Controls.Add(clear);
        copy = ActionButton("复制", true, delegate {
            if (output.TextLength > 0)
            {
                try { Clipboard.SetText(output.Text); copy.Text = "已复制"; }
                catch (System.Runtime.InteropServices.ExternalException) { copy.Text = "请重试"; }
            }
            input.Focus();
        });
        copy.SetBounds(702, 340, 70, 32);
        Controls.Add(copy);
        var paper = new Panel { Bounds = new Rectangle(32, 384, 740, 74), BackColor = Color.White };
        Controls.Add(paper);
        output.SetBounds(16, 10, 708, 54);
        output.Multiline = true;
        output.ScrollBars = ScrollBars.None;
        output.BorderStyle = BorderStyle.None;
        output.Font = Face(19);
        output.ForeColor = Ink;
        output.TextChanged += delegate { copy.Text = "复制"; };
        paper.Controls.Add(output);

        hint = Caption(this, "", new Rectangle(32, 468, 740, 34), 14, Gray);
        input.Text = "nihao";
        Shown += delegate { input.Focus(); input.SelectAll(); };
    }

    void UpdateCode()
    {
        string code = Regex.Replace(input.Text, "[^a-z']", "");
        if (code != input.Text)
        {
            input.Text = code;
            input.SelectionStart = code.Length;
            return;
        }
        ime.Clear();
        foreach (char c in code) ime.Key(c);
        ShowWords();
    }

    void ShowWords()
    {
        row.SuspendLayout();
        while (row.Controls.Count > 0) row.Controls[0].Dispose();
        var words = ime.Candidates();
        for (int i = 0; i < words.Length; i++)
        {
            int index = i;
            var item = ActionButton((i + 1) + "   " + words[i], i == 0, delegate { Choose(index); });
            item.Font = Face(18, i == 0);
            item.Size = new Size(Math.Min(665, TextRenderer.MeasureText(item.Text, item.Font).Width + 32), 40);
            row.Controls.Add(item);
        }
        row.ResumeLayout();
        hint.Text = "空格选首项     1–5 选词     − / = 翻页     Esc 取消     试打不会修改系统词库";
        if (words.Length == 0)
            Caption(row, input.TextLength == 0 ? "输入拼音，或点击下方示例" : "没有候选，请检查拼写",
                new Rectangle(0, 0, 580, 42), 16, Gray);
    }

    void Choose(int index)
    {
        if (ime.Candidates().Length <= index) return;
        string word = ime.Key('1' + index);
        if (word.Length > 0)
        {
            output.AppendText(word);
            input.Clear();
        }
        else ShowWords(); // A prefix was selected. Rime still holds the rest.
        input.Focus();
    }

    void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Modifiers != Keys.None) return;
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Choose(0);
        else if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D5) Choose(e.KeyCode - Keys.D1);
        else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad5) Choose(e.KeyCode - Keys.NumPad1);
        else if (e.KeyCode == Keys.Escape) input.Clear();
        else if (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.OemMinus)
        {
            if (ime.Candidates().Length > 0)
            {
                ime.Key(e.KeyCode == Keys.Oemplus ? '=' : '-');
                ShowWords();
            }
        }
        else return;
        e.SuppressKeyPress = true;
    }

    static void PrepareHandles(Control root)
    {
        IntPtr unused = root.Handle;
        foreach (Control child in root.Controls) PrepareHandles(child);
        root.PerformLayout();
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            using (var engine = new Engine(args[0], args[1]))
            using (var window = new Preview(engine))
            {
                if (args.Length == 3)
                {
                    // Exercise selection and rendering without opening a window in CI.
                    window.FormBorderStyle = FormBorderStyle.None;
                    PrepareHandles(window);
                    window.Choose(0);
                    if (window.output.Text != "你好") throw new Exception("首选词验证失败");
                    window.input.Text = "chumopinyin";
                    PrepareHandles(window);
                    using (var image = new Bitmap(window.ClientSize.Width, window.ClientSize.Height))
                    {
                        window.DrawToBitmap(image, window.ClientRectangle);
                        image.Save(args[2], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                else Application.Run(window);
            }
            return 0;
        }
        catch (Exception e)
        {
            if (args.Length < 3) MessageBox.Show(e.Message, "初墨试打");
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
}
