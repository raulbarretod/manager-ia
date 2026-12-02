using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Manager IA")]
[assembly: AssemblyProduct("Manager IA")]
[assembly: AssemblyCompany("Manager IA")]
[assembly: AssemblyDescription("Ferramenta de suporte da Manager IA")]
[assembly: AssemblyVersion("1.9.0.0")]
[assembly: AssemblyFileVersion("1.9.0.0")]

namespace ManagerIA
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            // a pasta atual do processo elevado vira a System32: nada é procurado na pasta de onde o .exe foi aberto
            try { Environment.CurrentDirectory = Environment.SystemDirectory; } catch { }
            Prefs.Load();
            L.En = Prefs.En;
            Theme.Apply(Prefs.Dark);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.Message, "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                MessageBox.Show(Convert.ToString(e.ExceptionObject), "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                MessageBox.Show(L.T("Abra o Manager IA como administrador."), "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UndoLog.ImportPrevious();
            Application.Run(new MainForm());
        }
    }

    // Item da barra lateral: fundo arredondado ao passar o mouse, destaque com barrinha à esquerda quando selecionado.
    class NavButton : Button
    {
        bool selected, hover;
        readonly string glyph;
        static Font iconFont;
        static Font IconFont()
        {
            if (iconFont == null)
            {
                string fam = "Segoe MDL2 Assets";
                foreach (var f in new System.Drawing.Text.InstalledFontCollection().Families) if (f.Name == "Segoe Fluent Icons") fam = f.Name;
                iconFont = new Font(fam, 11f);
            }
            return iconFont;
        }
        public NavButton(string text, string glyph) : this(text) { this.glyph = glyph; }
        public NavButton(string text)
        {
            Text = text; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            Height = Theme.S(36); Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 0, Theme.S(2));
            UseVisualStyleBackColor = false; UseMnemonic = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Selected = false;
        }
        protected override bool ShowFocusCues { get { return false; } }
        public override void NotifyDefault(bool value) { base.NotifyDefault(false); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        public bool Selected
        {
            get { return selected; }
            set { selected = value; Font = value ? Theme.Bold : Theme.Body; Invalidate(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (selected || hover)
                using (var b = new SolidBrush(selected ? Theme.AccentSoft : Theme.Surface2))
                using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(8))) g.FillPath(b, p);
            if (selected)
                using (var b = new SolidBrush(Theme.Dark ? Theme.Fg : Theme.Accent))
                using (var p = Ui.Round(new Rectangle(Theme.S(4), Theme.S(10), Theme.S(3), Height - Theme.S(20)), Theme.S(2))) g.FillPath(b, p);
            int textX = Theme.S(16);
            if (!string.IsNullOrEmpty(glyph))
            {
                // ícone de linha da fonte do Windows, mesma coluna em todas as linhas, cor do texto secundário
                var ir = new Rectangle(Theme.S(14), 0, Theme.S(20), Height);
                TextRenderer.DrawText(g, glyph, IconFont(), ir, selected ? Theme.Fg : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                textX = Theme.S(44);
            }
            var r = new Rectangle(textX, 0, Width - textX - Theme.S(4), Height);
            TextRenderer.DrawText(g, Text, Font, r, selected ? Theme.Fg : Theme.Mix(Theme.Fg, Theme.Muted, 0.6), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Cartão grande clicável da tela inicial.
    class ChoiceCard : Panel
    {
        public event EventHandler Chosen;
        bool hover;
        public ChoiceCard(string title, string text)
        {
            Size = new Size(Theme.S(340), Theme.S(168)); BackColor = Theme.Surface; Cursor = Cursors.Hand;
            Padding = new Padding(Theme.S(24), Theme.S(24), Theme.S(24), Theme.S(20));
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            var t = Ui.Lbl(title, new Font("Segoe UI Semibold", 16f), Theme.Fg); t.Dock = DockStyle.Top; t.AutoSize = false; t.Height = Theme.S(40);
            var d = Ui.Lbl(text, Theme.Body, Theme.Muted); d.Dock = DockStyle.Fill; d.AutoSize = false;
            var go = Ui.Lbl(L.T("Abrir") + "  →", Theme.Bold, Theme.Fg); go.Dock = DockStyle.Bottom; go.AutoSize = false; go.Height = Theme.S(24);
            Controls.Add(d); Controls.Add(go); Controls.Add(t);
            foreach (Control c in new Control[] { this, t, d, go })
            {
                c.Click += delegate { if (Chosen != null) Chosen(this, EventArgs.Empty); };
                c.MouseEnter += delegate { hover = true; Invalidate(); };
                c.MouseLeave += delegate { hover = ClientRectangle.Contains(PointToClient(Cursor.Position)); Invalidate(); };
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Ui.ParentBg(this));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new Rectangle(1, 1, Width - 3, Height - 3), Theme.S(16)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(hover ? (Theme.Dark ? Theme.Muted : Theme.Accent) : Theme.Line, hover ? 2 : 1)) g.DrawPath(p, path);
            }
        }
    }
    // Reinício agendado (salva o relatório antes).
    static class Reboot
    {
        public static void Schedule(LogBox log, string reason)
        {
            SessionLog.Change(L.T("Sistema"), L.T("Reinício agendado (") + reason + ")");
            SessionLog.AskTechnician(log != null ? log.FindForm() : null);
            try { var f = SessionLog.Save(); if (log != null) { log.Visible = true; log.Ok(L.T("Relatório salvo em ") + f); } } catch { }
            Shell.Run(Shell.Sys("shutdown.exe"), "/r /t 30 /c \"Manager IA: reinício para concluir a " + reason + ".\"", null);
            if (log != null) log.Warn(L.T("A máquina reinicia em 30 segundos (para cancelar: shutdown /a)."));
        }
    }

    class MainForm : Form
    {
        FlowLayoutPanel nav;
        Panel content;
        Label host;
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly Dictionary<string, Func<Control>> factories = new Dictionary<string, Func<Control>>();
        readonly List<NavButton> buttons = new List<NavButton>();

        public MainForm()
        {
            Ui.InitUiThread();
            Text = "Manager IA 1.9";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1180), Theme.S(760));
            MinimumSize = new Size(Theme.S(980), Theme.S(640));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BuildUi();
            Load += delegate { DarkMode.TitleBar(this); ShowLauncher(); LoadHost(); };
            FormClosing += OnClosing;
        }

        // Troca de idioma/tema: remonta a tela na hora, sem fechar o programa.
        void Relayout()
        {
            Prefs.Save();
            bool langChanged = L.En != Prefs.En;
            L.En = Prefs.En;
            Theme.Apply(Prefs.Dark);
            Cursor = Cursors.WaitCursor;
            Redraw(false); // monta tudo sem piscar e pinta uma vez só no fim
            SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            pages.Clear(); factories.Clear(); buttons.Clear();
            // só o idioma muda textos guardados; o tema não precisa ler a máquina de novo
            if (langChanged) { UserContext.Reset(); HardwareInfo.Reset(); SessionLog.ResetSpecs(); SecurityInfo.Reset(); }
            Text = "Manager IA 1.9";
            BuildUi();
            ResumeLayout(true);
            Redraw(true); Refresh();
            DarkMode.TitleBar(this);
            ShowLauncher(); LoadHost();
            Cursor = Cursors.Default;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        void Redraw(bool on) { if (IsHandleCreated) SendMessage(Handle, 0x000B, (IntPtr)(on ? 1 : 0), IntPtr.Zero); }

        void BuildUi()
        {
            Font = Theme.Body; BackColor = Theme.Bg; ForeColor = Theme.Fg;

            var side = new Panel { Dock = DockStyle.Left, Width = Theme.S(240), BackColor = Theme.Surface };
            side.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, side.Width - 1, 0, side.Width - 1, side.Height);
            };

            var brand = new Panel { Dock = DockStyle.Top, Height = Theme.S(92), BackColor = Theme.Surface };
            var logo = new LogoMark { Location = new Point(Theme.S(20), Theme.S(28)), Size = new Size(Theme.S(46), Theme.S(30)) };
            var name = Ui.Lbl("Manager IA", Theme.Brand, Theme.Fg); name.Location = new Point(Theme.S(72), Theme.S(20));
            var sub = Ui.Lbl(L.T("versão 1.9"), Theme.Small, Theme.Muted); sub.Location = new Point(Theme.S(76), Theme.S(50));
            brand.Controls.Add(logo); brand.Controls.Add(name); brand.Controls.Add(sub);

            nav = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Surface, AutoScroll = true,
                Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), 0)
            };

            host = Ui.Lbl(L.T("Lendo dados da máquina…"), Theme.Small, Theme.Muted);
            host.AutoSize = false; host.Dock = DockStyle.Bottom; host.Height = Theme.S(78); host.Margin = Padding.Empty;
            host.Padding = new Padding(Theme.S(20), Theme.S(12), Theme.S(12), Theme.S(12));

            // Encerrar sessão: mesmo efeito do X (pergunta do relatório e fecha)
            var endBox = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(52), BackColor = Theme.Surface, Padding = new Padding(Theme.S(12), Theme.S(4), Theme.S(12), Theme.S(8)) };
            var endBtn = Ui.Btn(L.T("Encerrar sessão"), "danger-quiet");
            endBtn.AutoSize = false; endBtn.Dock = DockStyle.Fill; endBtn.Margin = Padding.Empty;
            endBtn.Click += delegate { Close(); };
            endBox.Controls.Add(endBtn);

            // Logo da Manager IA acima do botão Encerrar sessão
            var logoBox = new PictureBox { Dock = DockStyle.Bottom, Height = Theme.S(60), BackColor = Theme.Surface, SizeMode = PictureBoxSizeMode.CenterImage };
            logoBox.Image = Logo.Full(Theme.S(26));

            logoBox.Visible = false; // a marca já aparece no topo da barra; repetir embaixo só disputa atenção
            side.Controls.Add(nav); side.Controls.Add(logoBox); side.Controls.Add(endBox); side.Controls.Add(host); side.Controls.Add(brand);
            nav.BringToFront();

            content = new Panel
            {
                Dock = DockStyle.Fill, BackColor = Theme.Bg,
                Padding = new Padding(Theme.S(32), Theme.S(24), Theme.S(32), Theme.S(24))
            };
            // só a aba da frente acompanha o tamanho da janela; as de trás se ajustam quando voltam para a frente
            content.Resize += delegate { if (content.Controls.Count > 0) { var f = content.Controls[0]; if (f.Bounds != content.DisplayRectangle) f.Bounds = content.DisplayRectangle; } };
            Controls.Add(content); Controls.Add(side);
            content.BringToFront();

            // Voltar para a tela inicial (trocar de modo)
            var homeBox = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(52), BackColor = Theme.Surface, Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(4)) };
            var homeBtn = Ui.Btn(L.T("← Tela inicial"), "secondary");
            homeBtn.AutoSize = false; homeBtn.Dock = DockStyle.Fill; homeBtn.Margin = Padding.Empty;
            homeBtn.Click += delegate { ShowLauncher(); };
            homeBox.Controls.Add(homeBtn);
            side.Controls.Add(homeBox);
            nav.Resize += delegate { FitNav(); };
            nav.BringToFront();
            side.Controls.SetChildIndex(homeBox, 1); // logo abaixo da lista de abas, acima da logo

            DarkMode.Apply(side); // se ainda assim precisar rolar, a barra do menu segue o tema
            this.side = side; this.subtitle = sub;
            launcher = BuildLauncher();
            Controls.Add(launcher);
            launcher.BringToFront();
        }

        Panel side, launcher;
        Label subtitle;

        // ---------- tela inicial ----------

        Panel BuildLauncher()
        {
            // tela inicial com a logo da Manager IA
            var root = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            var center = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Theme.Bg };
            center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            center.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var box = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Anchor = AnchorStyles.None, BackColor = Theme.Bg };
            var pic = new PictureBox { Image = Logo.Full(Theme.S(72)), SizeMode = PictureBoxSizeMode.AutoSize, Anchor = AnchorStyles.None, Margin = new Padding(0, 0, 0, Theme.S(14)) };
            var title = Ui.Lbl("Manager IA", new Font("Segoe UI Semibold", 30f), Theme.Fg); title.Anchor = AnchorStyles.None;
            var sub = Ui.Lbl(L.T("Ferramenta de suporte · versão 1.9"), Theme.Body, Theme.Muted); sub.Anchor = AnchorStyles.None; sub.Margin = new Padding(0, 0, 0, Theme.S(40));
            var choices = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, BackColor = Theme.Bg };
            var ver = new ChoiceCard(L.T("Verificação"), L.T("Verificar, limpar, otimizar e manter uma máquina que já está em uso."));
            var onb = new ChoiceCard(L.T("Implantação"), L.T("Configurar uma máquina do zero: usuário admin, nome, Entra ID e programas."));
            ver.Margin = new Padding(0, 0, Theme.S(24), 0);
            onb.Margin = new Padding(0);
            ver.Chosen += delegate { StartMode("Verification"); };
            onb.Chosen += delegate { StartMode("Onboarding"); };
            choices.Controls.Add(ver); choices.Controls.Add(onb);

            // Idioma e tema (a escolha fica salva; ao trocar, o programa abre de novo já com ela)
            var opts = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, BackColor = Theme.Bg, Margin = new Padding(0, Theme.S(40), 0, 0) };
            Func<string, Label> cap = t => { var l = Ui.Lbl(t, Theme.Body, Theme.Muted); l.Margin = new Padding(Theme.S(24), Theme.S(8), Theme.S(4), 0); return l; };
            Func<string, bool, Action, Button> opt = (t, on, act) =>
            {
                var b = Ui.Btn(t, on ? "toggle-on" : "secondary");
                b.Margin = new Padding(Theme.S(8), 0, 0, 0);
                b.Click += delegate { if (!on) act(); };
                return b;
            };
            Action restart = () => BeginInvoke((Action)Relayout); // depois do clique, para não descartar o botão em uso
            var langCap = cap(L.T("Idioma")); langCap.Margin = new Padding(0, Theme.S(8), Theme.S(4), 0);
            opts.Controls.Add(langCap);
            opts.Controls.Add(opt("Português", !L.En, () => { Prefs.En = false; restart(); }));
            opts.Controls.Add(opt("English", L.En, () => { Prefs.En = true; restart(); }));
            opts.Controls.Add(cap(L.T("Tema")));
            opts.Controls.Add(opt(L.T("Claro"), !Theme.Dark, () => { Prefs.Dark = false; restart(); }));
            opts.Controls.Add(opt(L.T("Escuro"), Theme.Dark, () => { Prefs.Dark = true; restart(); }));

            // o nome já está na logo, por isso não há título separado
            box.Controls.Add(pic); box.Controls.Add(sub); box.Controls.Add(choices); box.Controls.Add(opts);
            center.Controls.Add(box, 0, 0);
            root.Controls.Add(center);
            return root;
        }

        void ShowLauncher()
        {
            side.Visible = false; content.Visible = false;
            launcher.Visible = true; launcher.BringToFront();
        }

        void StartMode(string mode)
        {
            // troca de modo: recria as abas
            preload.Clear();
            foreach (var p in pages.Values) { content.Controls.Remove(p); p.Dispose(); }
            pages.Clear(); factories.Clear();
            foreach (var b in buttons) { nav.Controls.Remove(b); b.Dispose(); }
            buttons.Clear();
            string modeName = L.T(mode == "Onboarding" ? "Implantação" : "Verificação");
            SessionLog.Mode = modeName;
            subtitle.Text = modeName + " · " + L.T("versão 1.9");
            Text = "Manager IA 1.9 · " + modeName;
            if (mode == "Onboarding")
            {
                AddPage("admin", L.T("Criar usuário admin"), () => new AdminPage());
                AddPage("info", L.T("Informações"), () => new InfoPage(true));
                AddPage("install", L.T("Instalar programas"), () => new InstallPage());
                AddPage("update", L.T("Atualizações"), () => new UpdatePage());
                AddPage("security", L.T("Segurança"), () => new SecurityPage());
                AddPage("uninstall", L.T("Desinstalar programas"), () => new UninstallPage());
            }
            else
            {
                AddPage("info", L.T("Informações"), () => new InfoPage(false));
                AddPage("check", L.T("Análise de disco"), () => new CheckAllPage());
                AddPage("clean", L.T("Limpeza"), () => new CleaningPage());
                AddPage("optimizer", L.T("Otimização"), () => new OptimizerPage());
                AddPage("install", L.T("Instalar programas"), () => new InstallPage());
                AddPage("uninstall", L.T("Desinstalar programas"), () => new UninstallPage());
                AddPage("update", L.T("Atualizações"), () => new UpdatePage());
                AddPage("stability", L.T("Travamentos"), () => new StabilityPage());
                AddPage("network", L.T("Rede"), () => new NetworkPage());
                AddPage("security", L.T("Segurança"), () => new SecurityPage());
                AddPage("devices", L.T("Dispositivos"), () => new DevicesPage());
                AddPage("sensors", L.T("Sensores"), () => new SensorsPage());
                AddPage("admin", L.T("Criar usuário admin"), () => new AdminPage());
            }
            launcher.Visible = false;
            side.Visible = true; content.Visible = true;
            FitNav();
            ShowPage(mode == "Onboarding" ? "admin" : "info");
            StartPreload();
        }

        // Ao encerrar (botão ou X): pergunta se quer o relatório e salva na pasta Downloads do usuário logado.
        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown) return;
            var r = MessageBox.Show(this, L.T("Encerrar a sessão do Manager IA.\n\nDeseja salvar o relatório desta sessão?\nEle traz o que foi mudado, os pontos de atenção e as especificações da máquina, e vai para a pasta Downloads."),
                L.T("Encerrar sessão"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) { e.Cancel = true; return; }
            if (r != DialogResult.Yes) return;
            if (!SessionLog.AskTechnician(this)) { e.Cancel = true; return; }
            try
            {
                Cursor = Cursors.WaitCursor;
                string file = SessionLog.Save();
                Cursor = Cursors.Default;
                if (MessageBox.Show(this, L.T("Relatório salvo em:\n") + file + L.T("\n\nAbrir agora?"), L.T("Relatório da sessão"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    try { System.Diagnostics.Process.Start(Shell.Explorer, "\"" + file + "\""); } catch { } // abre pelo Explorer do usuário, sem elevação
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                var again = MessageBox.Show(this, L.T("Não foi possível salvar o relatório: ") + ex.Message + L.T("\n\nFechar mesmo assim?"), "Manager IA", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                if (again != DialogResult.Yes) e.Cancel = true;
            }
        }

        // ícones das abas (Segoe Fluent Icons / MDL2, um só conjunto)
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            { "info", "\uE946" }, { "check", "\uEDA2" }, { "clean", "\uE894" }, { "optimizer", "\uEC4A" },
            { "install", "\uE896" }, { "uninstall", "\uE74D" }, { "update", "\uE895" }, { "network", "\uE968" },
            { "security", "\uEA18" }, { "devices", "\uE772" }, { "sensors", "\uE9D9" }, { "admin", "\uE8FA" }, { "stability", "\uE7BA" }
        };

        void AddPage(string id, string text, Func<Control> factory)
        {
            factories[id] = factory;
            string g; Glyphs.TryGetValue(id, out g);
            var b = new NavButton(text, g) { Width = Theme.S(216), Tag = id };
            b.Click += delegate { ShowPage(id); };
            buttons.Add(b); nav.Controls.Add(b);
        }

        // Em janela baixa os botões do menu ficam mais finos, para todas as abas caberem sem rolagem.
        void FitNav()
        {
            if (nav == null || buttons.Count == 0 || nav.Height <= 0) return;
            int slot = (nav.Height - nav.Padding.Vertical) / buttons.Count;
            int h = Math.Max(Theme.S(22), Math.Min(Theme.S(36), slot - Theme.S(2)));
            if (buttons[0].Height == h) return;
            nav.SuspendLayout();
            foreach (var b in buttons) b.Height = h;
            nav.ResumeLayout(true);
        }

        Control CreatePage(string id, bool visible)
        {
            var page = factories[id]();
            page.Dock = DockStyle.None; page.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            page.Bounds = content.DisplayRectangle;
            DarkMode.Apply(page);
            pages[id] = page;
            content.Controls.Add(page);
            // As abas ficam todas montadas, uma atrás da outra; trocar de aba só traz a escolhida para a frente
            // (esconder e mostrar obrigava o Windows a refazer o layout inteiro da aba).
            if (visible) page.BringToFront();
            else
            {
                page.SendToBack(); page.CreateControl(); page.PerformLayout();
            }
            return page;
        }

        void ShowPage(string id)
        {
            Control page;
            if (!pages.TryGetValue(id, out page))
            {
                Cursor = Cursors.WaitCursor;
                page = CreatePage(id, true);
                Cursor = Cursors.Default;
            }
            // a aba que sai da frente para de acompanhar o tamanho da janela; a que entra volta a acompanhar
            // (se a janela não mudou de tamanho, não há nada para recalcular)
            if (page.Bounds != content.DisplayRectangle) page.Bounds = content.DisplayRectangle;
            page.BringToFront();
            foreach (var b in buttons) b.Selected = (string)b.Tag == id;
        }

        // Depois que a primeira aba aparece, as outras são montadas em segundo plano, uma por vez,
        // nos momentos em que a janela está parada: ao clicar nelas, abrem na hora.
        readonly Queue<string> preload = new Queue<string>();
        System.Windows.Forms.Timer preloadStart;

        void StartPreload()
        {
            preload.Clear();
            foreach (var b in buttons) { var id = (string)b.Tag; if (!pages.ContainsKey(id)) preload.Enqueue(id); }
            if (preloadStart != null) preloadStart.Dispose();
            // começa 1,2 s depois da primeira aba; depois uma aba a cada 250 ms
            preloadStart = new System.Windows.Forms.Timer { Interval = 1200 };
            preloadStart.Tick += delegate
            {
                preloadStart.Interval = 250;
                if (IsDisposed || preload.Count == 0 || !content.Visible) { preloadStart.Stop(); return; }
                if (MouseButtons != MouseButtons.None) return; // não atrapalha um clique ou arraste em andamento
                var id = preload.Dequeue();
                if (!pages.ContainsKey(id) && factories.ContainsKey(id)) CreatePage(id, false);
            };
            preloadStart.Start();
        }

        void LoadHost()
        {
            Bg.Run(this, () => UserContext.Get(), c =>
            {
                host.Text = L.T("Máquina: ") + c.Machine + L.T("\nUsuário: ") + c.ShortName + "\n" + c.WindowsName;
            }, null);
            // Registra os dados da máquina para o relatório logo na abertura, mesmo sem abrir as abas.
            Bg.Run(this, () => { var u = UserContext.Get(); SessionLog.RecordMachine(u, HardwareInfo.Get(false)); return true; }, ok => { }, null);
        }
    }
}
