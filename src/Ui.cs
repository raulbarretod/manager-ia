using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ManagerIA
{
    static class Theme
    {
        // Paleta clara (padrão) e escura: cinzas neutros, um tom de destaque grafite e cores de estado suaves.
        public static bool Dark;
        public static Color Bg, Surface, Surface2, Fg, Muted, Line, Accent, AccentHover, AccentSoft, Bar2, Ok, Warn, Danger;
        static Theme() { Apply(false); }

        public static void Apply(bool dark)
        {
            Dark = dark;
            if (!dark)
            {
                Bg = Color.FromArgb(244, 246, 249); Surface = Color.White; Surface2 = Color.FromArgb(241, 243, 246);
                Fg = Color.FromArgb(17, 24, 39); Muted = Color.FromArgb(107, 114, 128); Line = Color.FromArgb(229, 231, 235);
                Accent = Color.FromArgb(55, 65, 81); AccentHover = Color.FromArgb(75, 85, 99); AccentSoft = Color.FromArgb(236, 238, 242);
                Bar2 = Color.FromArgb(156, 163, 175); Ok = Color.FromArgb(21, 128, 61); Warn = Color.FromArgb(180, 83, 9); Danger = Color.FromArgb(185, 28, 28);
                return;
            }
            Bg = Color.FromArgb(14, 17, 22); Surface = Color.FromArgb(22, 27, 34); Surface2 = Color.FromArgb(31, 37, 46);
            Fg = Color.FromArgb(230, 234, 240); Muted = Color.FromArgb(139, 149, 165); Line = Color.FromArgb(42, 50, 61);
            Accent = Color.FromArgb(75, 85, 99); AccentHover = Color.FromArgb(95, 105, 120); AccentSoft = Color.FromArgb(38, 45, 55);
            Bar2 = Color.FromArgb(75, 85, 99); Ok = Color.FromArgb(74, 222, 128); Warn = Color.FromArgb(251, 191, 36); Danger = Color.FromArgb(248, 113, 113);
        }

        // mistura duas cores (a = 0 → só b; a = 1 → só c)
        public static Color Mix(Color c, Color b, double a)
        {
            return Color.FromArgb((int)(c.R * a + b.R * (1 - a)), (int)(c.G * a + b.G * (1 - a)), (int)(c.B * a + b.B * (1 - a)));
        }

        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.75f);
        public static readonly Font SmallBold = new Font("Segoe UI Semibold", 8.25f);
        public static readonly Font H1 = new Font("Segoe UI Semibold", 18f);
        public static readonly Font H2 = new Font("Segoe UI Semibold", 11.5f);
        public static readonly Font Brand = new Font("Segoe UI Semibold", 14f);
        public static readonly Font Mono = new Font("Consolas", 9f);
        public static float Scale = 1f;
        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public const int Radius = 12;
    }
    static class Ui
    {
        public static CultureInfo Pt { get { return L.Culture; } } // formato de números do idioma escolhido

        public static Label Lbl(string text, Font font, Color color)
        {
            var l = new Label();
            l.Text = text; l.Font = font; l.ForeColor = color; l.AutoSize = true;
            l.BackColor = Color.Transparent; l.UseMnemonic = false;
            l.Margin = new Padding(0, Theme.S(2), 0, Theme.S(2));
            return l;
        }

        public static Button Btn(string text, string kind)
        {
            var b = new RButton();
            b.Text = text; b.AutoSize = true; b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.FlatStyle = FlatStyle.Flat; b.Font = Theme.Bold; b.Cursor = Cursors.Hand; b.UseMnemonic = false;
            b.Padding = new Padding(Theme.S(16), Theme.S(4), Theme.S(16), Theme.S(4));
            b.MinimumSize = new Size(0, Theme.S(36));
            b.Margin = new Padding(Theme.S(8), 0, 0, 0);
            b.UseVisualStyleBackColor = false;
            Style(b, kind);
            return b;
        }

        public static void Style(Button b, string kind)
        {
            if (kind == "primary")
            {
                b.BackColor = Theme.Accent; b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Theme.Accent; b.FlatAppearance.MouseOverBackColor = Theme.AccentHover; b.FlatAppearance.MouseDownBackColor = Theme.Accent;
            }
            else if (kind == "danger")
            {
                // no escuro, o vermelho de texto é claro demais para fundo de botão com letra branca
                var red = Theme.Dark ? Color.FromArgb(185, 28, 28) : Theme.Danger;
                b.BackColor = red; b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = red; b.FlatAppearance.MouseOverBackColor = Theme.Mix(Color.White, red, 0.12); b.FlatAppearance.MouseDownBackColor = Theme.Mix(Color.Black, red, 0.12);
            }
            else if (kind == "danger-quiet")
            {
                // ação de saída: sem bloco vermelho chamando atenção em toda tela; só o texto carrega o vermelho
                b.BackColor = Theme.Surface; b.ForeColor = Theme.Danger;
                b.FlatAppearance.BorderColor = Theme.Line; b.FlatAppearance.MouseOverBackColor = Theme.Mix(Theme.Danger, Theme.Surface, Theme.Dark ? 0.14 : 0.06); b.FlatAppearance.MouseDownBackColor = Theme.Mix(Theme.Danger, Theme.Surface, Theme.Dark ? 0.22 : 0.10);
            }
            else if (kind == "toggle-on")
            {
                b.BackColor = Theme.AccentSoft; b.ForeColor = Theme.Fg;
                b.FlatAppearance.BorderColor = Theme.Muted; b.FlatAppearance.MouseOverBackColor = Theme.AccentSoft; b.FlatAppearance.MouseDownBackColor = Theme.AccentSoft;
            }
            else
            {
                b.BackColor = Theme.Surface; b.ForeColor = Theme.Fg;
                b.FlatAppearance.BorderColor = Theme.Line; b.FlatAppearance.MouseOverBackColor = Theme.Surface2; b.FlatAppearance.MouseDownBackColor = Theme.Line;
            }
        }

        // Thread da tela (registrada na abertura). Tudo que mexe em controles vai para ela.
        static System.Threading.SynchronizationContext uiContext;
        static System.Threading.Thread uiThread;
        public static void InitUiThread()
        {
            if (uiContext != null) return;
            if (!(System.Threading.SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            uiContext = System.Threading.SynchronizationContext.Current;
            uiThread = System.Threading.Thread.CurrentThread;
        }

        // Roda a ação na thread da tela. Antes, se o controle ainda não tinha janela, a ação rodava na thread de segundo plano
        // e criava janelas nela: a tela depois travava esperando essa thread (até 30 s ao montar as abas).
        public static void OnUi(Control c, Action a)
        {
            if (c == null || c.IsDisposed) return;
            if (uiContext != null)
            {
                if (System.Threading.Thread.CurrentThread == uiThread) { a(); return; }
                uiContext.Post(delegate { if (!c.IsDisposed) a(); }, null);
                return;
            }
            try
            {
                if (c.InvokeRequired) c.BeginInvoke(a); else a();
            }
            catch (InvalidOperationException) { }
        }

        public static string Size(long bytes)
        {
            if (bytes < 0) return "—";
            double v = bytes; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
            while (v >= 1024 && i < 4) { v /= 1024; i++; }
            string s = v.ToString(i >= 3 ? "0.0" : "0", Pt);
            if (s.EndsWith(",0") || s.EndsWith(".0")) s = s.Substring(0, s.Length - 2);
            return s + " " + u[i];
        }

        public static string Num(long n) { return n.ToString("N0", Pt); }

        public static void Error(Control owner, Exception ex)
        {
            Form f = owner == null ? null : owner.FindForm();
            MessageBox.Show(f, ex.Message, "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static TableLayoutPanel Header(string title, out FlowLayoutPanel actions)
        {
            var t = new TableLayoutPanel();
            t.Dock = DockStyle.Top; t.AutoSize = true; t.ColumnCount = 2; t.RowCount = 1; t.BackColor = Theme.Bg;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.Padding = new Padding(0, 0, 0, Theme.S(20));
            var l = Lbl(title, Theme.H1, Theme.Fg); l.Anchor = AnchorStyles.Left; l.Margin = Padding.Empty;
            actions = new FlowLayoutPanel();
            actions.AutoSize = true; actions.WrapContents = false; actions.Anchor = AnchorStyles.Right; actions.Margin = Padding.Empty; actions.BackColor = Theme.Bg;
            t.Controls.Add(l, 0, 0); t.Controls.Add(actions, 1, 0);
            return t;
        }

        public static Panel Spacer(int h)
        {
            var p = new Panel(); p.Dock = DockStyle.Bottom; p.Height = Theme.S(h); p.BackColor = Theme.Bg;
            return p;
        }

        public static ListView List(string[] cols, int[] weights, bool checkboxes)
        {
            var lv = new ListView();
            lv.View = View.Details; lv.FullRowSelect = true; lv.CheckBoxes = checkboxes; lv.MultiSelect = false;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable; lv.BorderStyle = BorderStyle.None;
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, Theme.S(28)) }; // linhas mais altas
            lv.Font = Theme.Body; lv.HideSelection = true; lv.ShowItemToolTips = true; lv.Dock = DockStyle.Fill;
            lv.BackColor = Theme.Surface; lv.ForeColor = Theme.Fg;
            {
                // cabeçalho das colunas desenhado com as cores do tema (claro e escuro)
                lv.OwnerDraw = true;
                lv.DrawColumnHeader += (s, e) =>
                {
                    using (var b = new SolidBrush(Theme.Surface2)) e.Graphics.FillRectangle(b, e.Bounds);
                    using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    var r = new Rectangle(e.Bounds.X + Theme.S(8), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height);
                    TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.Small, r, Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                };
                lv.DrawItem += (s, e) => { e.DrawDefault = true; };
                lv.DrawSubItem += (s, e) => { e.DrawDefault = true; };
            }
            lv.HandleCreated += delegate { DarkMode.ListView(lv); };
            foreach (var c in cols) lv.Columns.Add(c);
            EventHandler fit = delegate
            {
                // reserva sempre a largura da barra de rolagem vertical, para não surgir rolagem horizontal
                int total = lv.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Theme.S(2);
                if (total <= 0) return;
                int sum = 0; foreach (var w in weights) sum += w;
                for (int i = 0; i < lv.Columns.Count && i < weights.Length; i++) lv.Columns[i].Width = total * weights[i] / sum;
            };
            lv.Resize += fit; lv.HandleCreated += fit;
            lv.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (lv.Items[e.Index].Name == "locked") e.NewValue = e.CurrentValue;
            };
            return lv;
        }

        // Marca todos os itens liberados da lista; se já estiverem todos marcados, desmarca.
        public static Button CheckAllBtn(ListView lv)
        {
            var b = Btn(L.T("Marcar todos"), "secondary");
            b.Click += delegate
            {
                bool all = true;
                foreach (ListViewItem it in lv.Items) if (it.Name != "locked" && !it.Checked) all = false;
                foreach (ListViewItem it in lv.Items) if (it.Name != "locked") it.Checked = !all;
            };
            return b;
        }

        // Linha com título à esquerda e botões à direita (usada acima das listas).
        public static TableLayoutPanel TitleRow(string title, params Control[] right)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Theme.Bg, Margin = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var l = Lbl(title, Theme.H2, Theme.Fg); l.Anchor = AnchorStyles.Left;
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Bg, Anchor = AnchorStyles.Right };
            foreach (var c in right) f.Controls.Add(c);
            t.Controls.Add(l, 0, 0); t.Controls.Add(f, 1, 0);
            return t;
        }

        public static ListViewItem Item(params string[] cells)
        {
            var it = new ListViewItem(cells[0]);
            for (int i = 1; i < cells.Length; i++) it.SubItems.Add(cells[i]);
            it.UseItemStyleForSubItems = false;
            return it;
        }

        public static void Tint(ListViewItem it, Color c)
        {
            foreach (ListViewItem.ListViewSubItem s in it.SubItems) s.ForeColor = c;
        }

        public static void Lock(ListViewItem it)
        {
            it.Name = "locked"; it.Checked = false;
            Tint(it, Theme.Muted);
        }

        // Cor de fundo visível atrás do controle (o primeiro pai com cor sólida).
        public static Color ParentBg(Control c)
        {
            var p = c.Parent;
            while (p != null && p.BackColor.A < 255) p = p.Parent;
            return p != null ? p.BackColor : Theme.Bg;
        }

        // Fundo de cartão: cantos arredondados, borda fina.
        public static void PaintPanel(Control c, Graphics g)
        {
            g.Clear(ParentBg(c));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, c.Width - 1, c.Height - 1);
            using (var path = Round(r, Theme.S(Theme.Radius)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Line)) g.DrawPath(p, path);
            }
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    static class Bg
    {
        public static void Run<T>(Control owner, Func<T> work, Action<T> done, Action fail)
        {
            Task.Factory.StartNew(work, TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                Ui.OnUi(owner, () =>
                {
                    if (t.IsFaulted)
                    {
                        if (fail != null) fail();
                        Ui.Error(owner, t.Exception.GetBaseException());
                    }
                    else done(t.Result);
                });
            });
        }
    }

    // Situação de uma seção: texto discreto com um pontinho de cor (a assinatura do Manager IA, como os LEDs de uma bancada).
    // Neutro (cinza) fica só o texto, sem ponto.
    class Pill : Label
    {
        public Color Fill = Theme.Surface2; // mantido por compatibilidade
        Color dot = Color.Empty;
        public Pill()
        {
            AutoSize = true; Font = Theme.Small; UseMnemonic = false;
            Margin = new Padding(Theme.S(12), Theme.S(4), 0, 0);
            BackColor = System.Drawing.Color.Transparent;
            Set("", Theme.Muted);
        }
        public void Set(string text, Color fg)
        {
            Text = text; Visible = text.Length > 0;
            bool neutral = fg == Theme.Muted;
            dot = neutral ? Color.Empty : fg;
            ForeColor = neutral ? Theme.Muted : Theme.Mix(Theme.Fg, Theme.Muted, 0.55);
            Padding = new Padding(neutral ? 0 : Theme.S(14), 0, 0, 0);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (!dot.IsEmpty)
            {
                int d = Theme.S(8);
                using (var b = new SolidBrush(dot)) e.Graphics.FillEllipse(b, 0, (Height - d) / 2, d, d);
            }
            var r = new Rectangle(Padding.Left, 0, Width - Padding.Left, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
    class Meter : Control
    {
        public double Value;
        public Color Bar = Theme.Accent;
        public Meter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(8); Margin = new Padding(0, Theme.S(4), 0, Theme.S(8));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.Surface2)) using (var p = Ui.Round(r, Height / 2)) g.FillPath(b, p);
            double v = Math.Max(0, Math.Min(1, Value));
            int w = (int)(r.Width * v);
            if (w > 0)
            {
                w = Math.Max(w, Height);
                using (var b = new SolidBrush(Bar)) using (var p = Ui.Round(new Rectangle(0, 0, w, r.Height), Height / 2)) g.FillPath(b, p);
            }
        }
    }

    class Card : TableLayoutPanel
    {
        readonly Pill pill;
        int row;
        public Card(string title)
        {
            ColumnCount = 2;
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Dock = DockStyle.Fill;
            BackColor = Theme.Surface;
            Padding = new Padding(Theme.S(20), Theme.S(16), Theme.S(20), Theme.S(16));
            Margin = new Padding(Theme.S(8));
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            var head = new FlowLayoutPanel();
            head.AutoSize = true; head.WrapContents = false; head.BackColor = Theme.Surface; head.Margin = new Padding(0, 0, 0, Theme.S(12));
            var t = Ui.Lbl(title, Theme.H2, Theme.Fg); t.Margin = Padding.Empty;
            pill = new Pill();
            head.Controls.Add(t); head.Controls.Add(pill);
            AddRow(head, true);
        }
        public void SetPill(string text, Color fg) { pill.Set(text, fg); }
        public void AddRow(Control c, bool span)
        {
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(c, 0, row);
            if (span) SetColumnSpan(c, 2);
            row++; RowCount = row;
        }
        public Label KV(string key, string value) { return KV(key, value, Theme.Fg); }

        public Label KV(string key, string value, Color color)
        {
            var a = Ui.Lbl(key, Theme.Body, Theme.Muted); a.Margin = new Padding(0, Theme.S(4), Theme.S(24), Theme.S(4));
            var b = Ui.Lbl(string.IsNullOrEmpty(value) ? "—" : value, Theme.Body, color);
            b.Margin = new Padding(0, Theme.S(4), 0, Theme.S(4));
            b.Anchor = AnchorStyles.Right | AnchorStyles.Top; b.TextAlign = ContentAlignment.TopRight;
            b.MaximumSize = new Size(Theme.S(360), 0);
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(a, 0, row); Controls.Add(b, 1, row);
            row++; RowCount = row;
            return b;
        }
        public Meter AddMeter(double v, bool warn)
        {
            var m = new Meter(); m.Value = v; m.Bar = warn ? Theme.Warn : Theme.Accent;
            m.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            AddRow(m, true);
            return m;
        }
        public void Note(string text)
        {
            var l = Ui.Lbl(text, Theme.Small, Theme.Muted); l.MaximumSize = new Size(Theme.S(520), 0);
            AddRow(l, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.PaintPanel(this, e.Graphics); }
    }

    class Section : Panel
    {
        public readonly FlowLayoutPanel Actions;
        public readonly Pill Pill;
        public readonly Panel Body;
        public Section(string title)
        {
            BackColor = Theme.Surface; Dock = DockStyle.Fill;
            Padding = new Padding(Theme.S(20), Theme.S(16), Theme.S(20), Theme.S(16));
            Margin = new Padding(0, 0, 0, Theme.S(16));
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            var head = new TableLayoutPanel();
            head.Dock = DockStyle.Top; head.AutoSize = true; head.ColumnCount = 3; head.BackColor = Theme.Surface;
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.Padding = new Padding(0, 0, 0, Theme.S(12));
            var t = Ui.Lbl(title, Theme.H2, Theme.Fg); t.Anchor = AnchorStyles.Left;
            Pill = new Pill(); Pill.Anchor = AnchorStyles.Left;
            Actions = new FlowLayoutPanel();
            Actions.AutoSize = true; Actions.WrapContents = false; Actions.Anchor = AnchorStyles.Right; Actions.Margin = Padding.Empty; Actions.BackColor = Theme.Surface;
            head.Controls.Add(t, 0, 0); head.Controls.Add(Pill, 1, 0); head.Controls.Add(Actions, 2, 0);
            Body = new Panel(); Body.Dock = DockStyle.Fill; Body.BackColor = Theme.Surface;
            Controls.Add(Body); Controls.Add(head); Body.BringToFront();
        }
        protected override void OnPaintBackground(PaintEventArgs e) { Ui.PaintPanel(this, e.Graphics); }
    }

    class LogBox : RichTextBox
    {
        // Nome da área no relatório da sessão (cada linha do registro também vai para o relatório).
        public string Area;
        public LogBox()
        {
            ReadOnly = true; BorderStyle = BorderStyle.None;
            BackColor = Theme.Surface2; ForeColor = Theme.Fg;
            Font = Theme.Mono; Dock = DockStyle.Bottom; Height = Theme.S(150); DetectUrls = false;
            ScrollBars = RichTextBoxScrollBars.Vertical; WordWrap = true;
        }

        // margem interna para o texto não encostar na borda
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref RECT r);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        void Inset()
        {
            if (!IsHandleCreated) return;
            var r = new RECT { Left = Theme.S(12), Top = Theme.S(8), Right = ClientSize.Width - Theme.S(12), Bottom = ClientSize.Height - Theme.S(8) };
            SendMessage(Handle, 0x00B3 /* EM_SETRECT */, IntPtr.Zero, ref r);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Inset(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Inset(); }
        public void Line(string text) { Write(text, Theme.Fg, "info"); }
        public void Ok(string text) { Write(text, Theme.Ok, "ok"); }
        public void Warn(string text) { Write(text, Theme.Warn, "warn"); }
        public void Err(string text) { Write(text, Theme.Danger, "err"); }
        void Write(string text, Color c, string kind)
        {
            // no relatório entram só as falhas daqui; as mudanças são registradas com SessionLog.Change
            if (Area != null && kind == "err") SessionLog.Action(Area, text, kind);
            Ui.OnUi(this, () =>
            {
                SelectionStart = TextLength; SelectionLength = 0; SelectionColor = c;
                AppendText(text + Environment.NewLine);
                SelectionStart = TextLength; ScrollToCaret();
            });
        }
    }

    class BarChart : Control
    {
        public class Row { public string Label; public long Value; public object Tag; public bool Drillable; public string Detail; }
        List<Row> rows = new List<Row>();
        int hover = -1;
        readonly ToolTip tip = new ToolTip();
        public string Empty = "";
        public event Action<Row> RowActivated;

        public BarChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface; Font = Theme.Body;
        }
        public void SetRows(List<Row> r) { rows = r; hover = -1; Invalidate(); }
        public int RowCount { get { return rows.Count; } }
        int RowH { get { return Theme.S(28); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (rows.Count == 0)
            {
                TextRenderer.DrawText(g, Empty, Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            long max = 1; foreach (var r in rows) max = Math.Max(max, r.Value);
            int labelW = Math.Min(Theme.S(340), Width * 2 / 5);
            int sizeW = Theme.S(90);
            int barX = labelW + Theme.S(14);
            int barW = Math.Max(10, Width - barX - sizeW - Theme.S(14));
            for (int i = 0; i < rows.Count; i++)
            {
                int y = i * RowH;
                if (y > Height) break;
                var r = rows[i];
                if (i == hover) using (var b = new SolidBrush(Theme.Surface2)) g.FillRectangle(b, 0, y, Width, RowH);
                TextRenderer.DrawText(g, r.Label, Font, new Rectangle(Theme.S(6), y, labelW - Theme.S(6), RowH), r.Drillable ? Theme.Fg : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int bh = Theme.S(14), by = y + (RowH - bh) / 2;
                using (var b = new SolidBrush(Theme.Surface2)) g.FillRectangle(b, barX, by, barW, bh);
                int w = (int)(barW * (double)r.Value / max);
                if (r.Value > 0) w = Math.Max(w, 2);
                using (var b = new SolidBrush(i < 3 ? Theme.Accent : Theme.Bar2)) g.FillRectangle(b, barX, by, w, bh);
                TextRenderer.DrawText(g, Ui.Size(r.Value), Font, new Rectangle(barX + barW, y, sizeW + Theme.S(8), RowH), Theme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = e.Y / RowH;
            if (i >= rows.Count) i = -1;
            if (i != hover)
            {
                hover = i; Invalidate();
                if (i >= 0)
                {
                    var r = rows[i];
                    tip.SetToolTip(this, (r.Detail ?? r.Label) + "\n" + Ui.Size(r.Value) + (r.Drillable ? L.T("\nDuplo clique para abrir") : ""));
                    Cursor = r.Drillable ? Cursors.Hand : Cursors.Default;
                }
                else { tip.SetToolTip(this, ""); Cursor = Cursors.Default; }
            }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = e.Y / RowH;
            if (i >= 0 && i < rows.Count && RowActivated != null) RowActivated(rows[i]);
        }
    }

    class LogoMark : Control
    {
        public LogoMark()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Surface;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            // "M" da Manager IA
            if (img == null || img.Width != Width || img.Height != Height) { if (img != null) img.Dispose(); img = Logo.Icon(Width, Height); }
            g.DrawImage(img, 0, 0);
        }
        Bitmap img;
        protected override void Dispose(bool disposing)
        {
            if (disposing && img != null) { img.Dispose(); img = null; }
            base.Dispose(disposing);
        }
    }

    // Caixa simples para digitar um texto (ex.: nome do técnico).
    static class TextPrompt
    {
        public static string Ask(IWin32Window owner, string title, string text, string initial) { return Ask(owner, title, text, initial, false); }

        public static string Ask(IWin32Window owner, string title, string text, string initial, bool password)
        {
            using (var f = new Form())
            {
                f.Text = title; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
                f.Font = Theme.Body; f.BackColor = Theme.Surface; f.ForeColor = Theme.Fg;
                f.ClientSize = new Size(Theme.S(420), Theme.S(150));
                var lbl = Ui.Lbl(text, Theme.Body, Theme.Fg); lbl.Location = new Point(Theme.S(20), Theme.S(16)); lbl.MaximumSize = new Size(Theme.S(384), 0);
                var box = new TextBox { Text = initial ?? "", Location = new Point(Theme.S(20), Theme.S(48)), Width = Theme.S(380), UseSystemPasswordChar = password };
                var ok = Ui.Btn("OK", "primary"); ok.DialogResult = DialogResult.OK;
                var cancel = Ui.Btn(L.T("Cancelar"), "secondary"); cancel.DialogResult = DialogResult.Cancel;
                var bar = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, Height = Theme.S(52), Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), 0), BackColor = Theme.Surface };
                bar.Controls.Add(ok); bar.Controls.Add(cancel);
                f.Controls.Add(lbl); f.Controls.Add(box); f.Controls.Add(bar);
                f.AcceptButton = ok; f.CancelButton = cancel;
                ok.Enabled = box.Text.Trim().Length > 0;
                box.TextChanged += delegate { ok.Enabled = box.Text.Trim().Length > 0; };
                f.Shown += delegate { DarkMode.TitleBar(f); box.Focus(); box.SelectAll(); };
                DarkMode.Apply(f);
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }

    // Botão com cantos arredondados (estados: normal, mouse em cima, pressionado, desativado).
    class RButton : Button
    {
        bool hover, down;
        public RButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        }
        protected override bool ShowFocusCues { get { return false; } }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bg = Ui.ParentBg(this);
            g.Clear(bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = down ? FlatAppearance.MouseDownBackColor : hover ? FlatAppearance.MouseOverBackColor : BackColor;
            if (fill.IsEmpty) fill = BackColor;
            Color border = FlatAppearance.BorderColor, fg = ForeColor;
            if (!Enabled) { fill = Theme.Mix(fill, bg, 0.45); border = Theme.Mix(border, bg, 0.45); fg = Theme.Mix(fg, fill, 0.5); }
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, Theme.S(8)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!border.IsEmpty && border != fill) using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}