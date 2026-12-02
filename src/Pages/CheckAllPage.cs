using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ManagerIA
{
    class DirNode
    {
        public string Name = "", Path = "";
        public long Size, LooseBytes;
        public int LooseCount;
        public bool IsFile;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
    }

    // Varredura em paralelo: as pastas dos primeiros níveis são lidas ao mesmo tempo por várias threads.
    class DiskScanner
    {
        public volatile string Current = "";
        public volatile bool Cancel;
        public volatile int Percent = -1; // andamento conhecido só na leitura pela MFT
        public long Folders, Files, Denied;
        const long BigFile = 256L * 1024 * 1024;
        const int ParallelDepth = 7;
        readonly ParallelOptions popts = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Math.Min(16, Environment.ProcessorCount * 2)) };

        public string Method = "", Fallback = "";

        public DirNode Scan(string root)
        {
            // 1º: leitura rápida pela MFT (NTFS + administrador)
            try
            {
                if (new DriveInfo(root).DriveFormat == "NTFS")
                {
                    var r = MftScanner.Scan(root, this);
                    Method = L.T("leitura rápida pela MFT");
                    return r;
                }
            }
            catch (OperationCanceledException) { return new DirNode { Name = root, Path = root }; }
            catch (Exception ex) { Fallback = ex.Message; }

            // 2º: pasta a pasta, em paralelo
            Folders = 0; Files = 0; Denied = 0; Percent = -1;
            Method = L.T("leitura pasta a pasta");
            int w, io; ThreadPool.GetMinThreads(out w, out io);
            ThreadPool.SetMinThreads(Math.Max(w, 32), io);
            var n = new DirNode { Name = root, Path = root };
            Walk(n, 0);
            return n;
        }

        // Só pasta a pasta (para medir uma pasta específica, como C:\Windows).
        public long FolderSize(string path)
        {
            var n = new DirNode { Name = path, Path = path };
            Walk(n, 0);
            return n.Size;
        }

        void Walk(DirNode node, int depth)
        {
            if (Cancel) return;
            Current = node.Path;
            Interlocked.Increment(ref Folders);
            bool ok;
            var list = FS.List(node.Path, out ok);
            if (!ok) { Interlocked.Increment(ref Denied); return; }
            var dirs = new List<DirNode>();
            long files = 0;
            foreach (var e in list)
            {
                if (e.IsDir)
                {
                    if (e.IsLink) continue;
                    dirs.Add(new DirNode { Name = e.Name, Path = FS.Join(node.Path, e.Name), Parent = node });
                }
                else
                {
                    files++;
                    long size = e.IsCloudOnly ? 0 : e.Size;
                    node.Size += size;
                    if (size >= BigFile)
                        node.Children.Add(new DirNode { Name = e.Name, Path = FS.Join(node.Path, e.Name), Size = size, IsFile = true, Parent = node });
                    else { node.LooseBytes += size; node.LooseCount++; }
                }
            }
            Interlocked.Add(ref Files, files);
            if (depth < ParallelDepth && dirs.Count > 1)
                Parallel.ForEach(dirs, popts, c => Walk(c, depth + 1));
            else
                foreach (var c in dirs) { if (Cancel) break; Walk(c, depth + 1); }
            foreach (var c in dirs) { node.Size += c.Size; node.Children.Add(c); }
        }
    }

    class CheckAllPage : UserControl
    {
        readonly ComboBox drives;
        readonly List<string> roots = new List<string>();
        readonly Button scanBtn, stopBtn, backBtn, openBtn, descBtn, ascBtn, allBtn;
        readonly Panel chartHost;
        bool showAll;
        readonly ProgressBar prog;
        readonly Label status, pathLbl;
        readonly BarChart chart;
        readonly System.Windows.Forms.Timer timer;
        DiskScanner scanner;
        DirNode current;
        bool desc = true;
        DateTime started;

        public CheckAllPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Análise de disco"), out actions);
            drives = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(250), Font = Theme.Body, Margin = new Padding(0, Theme.S(3), 0, 0) };
            scanBtn = Ui.Btn(L.T("Verificar disco"), "primary");
            stopBtn = Ui.Btn(L.T("Parar"), "secondary"); stopBtn.Visible = false;
            actions.Controls.Add(drives); actions.Controls.Add(scanBtn); actions.Controls.Add(stopBtn);

            var info = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Bg };
            prog = new ProgressBar { Style = ProgressBarStyle.Marquee, Height = Theme.S(6), Dock = DockStyle.Fill, Visible = false, MarqueeAnimationSpeed = 30, Margin = new Padding(0, 0, 0, Theme.S(4)) };
            status = Ui.Lbl(L.T("Escolha a unidade e clique em Verificar disco."), Theme.Body, Theme.Muted);
            status.MaximumSize = new System.Drawing.Size(Theme.S(900), 0);
            info.Controls.Add(prog, 0, 0); info.Controls.Add(status, 0, 1);

            var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, BackColor = Theme.Bg, Padding = new Padding(0, Theme.S(8), 0, Theme.S(8)) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            backBtn = Ui.Btn(L.T("← Voltar"), "secondary"); backBtn.Enabled = false; backBtn.Margin = Padding.Empty;
            pathLbl = new Label { AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, Font = Theme.Bold, ForeColor = Theme.Fg, UseMnemonic = false, Margin = new Padding(Theme.S(10), 0, 0, 0) };
            var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Bg };
            descBtn = Ui.Btn(L.T("Mais ocupam"), "toggle-on");
            ascBtn = Ui.Btn(L.T("Menos ocupam"), "secondary");
            allBtn = Ui.Btn(L.T("Mostrar tudo"), "secondary");
            openBtn = Ui.Btn(L.T("Abrir no Explorer"), "secondary"); openBtn.Enabled = false;
            right.Controls.Add(descBtn); right.Controls.Add(ascBtn); right.Controls.Add(allBtn); right.Controls.Add(openBtn);
            bar.Controls.Add(backBtn, 0, 0); bar.Controls.Add(pathLbl, 1, 0); bar.Controls.Add(right, 2, 0);

            var box = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(Theme.S(8)) };
            box.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var p = new System.Drawing.Pen(Theme.Line)) e.Graphics.DrawRectangle(p, 0, 0, box.Width - 1, box.Height - 1);
            };
            chartHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
            chart = new BarChart { Location = System.Drawing.Point.Empty, Empty = L.T("Clique em Verificar disco para ver o que ocupa espaço.\nDepois, dê duplo clique numa pasta para ver o que tem dentro.") };
            chartHost.Controls.Add(chart);
            chartHost.Resize += delegate { FitChart(); };
            box.Controls.Add(chartHost);

            Controls.Add(box); Controls.Add(bar); Controls.Add(info); Controls.Add(header);
            box.BringToFront();

            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    roots.Add(d.RootDirectory.FullName);
                    drives.Items.Add(d.Name.TrimEnd('\\') + "  (" + Ui.Size(d.TotalSize) + ", " + Ui.Size(d.AvailableFreeSpace) + L.T(" livres)"));
                }
                catch { }
            }
            if (drives.Items.Count > 0) drives.SelectedIndex = 0;

            timer = new System.Windows.Forms.Timer { Interval = 300 };
            Disposed += delegate { timer.Stop(); timer.Dispose(); };
            timer.Tick += delegate
            {
                if (scanner == null) return;
                double secs = (DateTime.Now - started).TotalSeconds;
                int pct = scanner.Percent;
                if (pct < 0)
                {
                    if (prog.Style != ProgressBarStyle.Marquee) prog.Style = ProgressBarStyle.Marquee;
                    status.Text = L.T("Verificando… ") + (int)secs + " s · " + Ui.Num(scanner.Folders) + L.T(" pastas, ") + Ui.Num(scanner.Files) + L.T(" arquivos · ") + scanner.Current;
                    return;
                }
                if (prog.Style != ProgressBarStyle.Continuous) prog.Style = ProgressBarStyle.Continuous;
                prog.Value = Math.Min(100, pct);
                string left = pct >= 5 && pct < 100 ? L.T(" · faltam cerca de ") + (int)Math.Ceiling(secs * (100 - pct) / pct) + " s" : "";
                status.Text = L.T("Verificando… ") + (int)secs + " s" + left + " · " + scanner.Current;
            };

            scanBtn.Click += delegate { StartScan(); };
            stopBtn.Click += delegate { if (scanner != null) scanner.Cancel = true; };
            backBtn.Click += delegate { if (current != null && current.Parent != null) ShowNode(current.Parent); };
            openBtn.Click += delegate
            {
                if (current == null) return;
                try { Process.Start(Shell.Explorer, "\"" + current.Path + "\""); } catch { }
            };
            allBtn.Click += delegate
            {
                showAll = !showAll;
                Ui.Style(allBtn, showAll ? "toggle-on" : "secondary");
                if (current != null) ShowNode(current);
            };
            descBtn.Click += delegate { SetOrder(true); };
            ascBtn.Click += delegate { SetOrder(false); };
            chart.RowActivated += r =>
            {
                var n = r.Tag as DirNode;
                if (n != null && !n.IsFile) ShowNode(n);
            };
        }

        void SetOrder(bool d)
        {
            desc = d;
            Ui.Style(descBtn, d ? "toggle-on" : "secondary");
            Ui.Style(ascBtn, d ? "secondary" : "toggle-on");
            if (current != null) ShowNode(current);
        }

        void StartScan()
        {
            if (drives.SelectedIndex < 0) return;
            string path = roots[drives.SelectedIndex];
            var sc = new DiskScanner();
            scanner = sc; started = DateTime.Now;
            scanBtn.Visible = false; stopBtn.Visible = true; drives.Enabled = false; prog.Style = ProgressBarStyle.Marquee; prog.Visible = true;
            chart.SetRows(new List<BarChart.Row>()); chart.Empty = L.T("Verificando o disco…"); pathLbl.Text = "";
            backBtn.Enabled = false; openBtn.Enabled = false;
            var t = new Thread(() =>
            {
                DirNode r = null;
                try { r = sc.Scan(path); } catch { }
                Ui.OnUi(this, () => Done(sc, r));
            }, 64 * 1024 * 1024);
            t.IsBackground = true;
            t.Start();
            timer.Start();
        }

        void Done(DiskScanner sc, DirNode r)
        {
            timer.Stop();
            scanBtn.Visible = true; stopBtn.Visible = false; drives.Enabled = true; prog.Visible = false;
            if (r == null) { status.Text = L.T("Não foi possível verificar a unidade."); return; }
            var el = DateTime.Now - started;
            string dur = el.TotalMinutes >= 1 ? (int)el.TotalMinutes + " min " + el.Seconds + " s" : Math.Max(1, (int)el.TotalSeconds) + " s";
            status.Text = (sc.Cancel ? L.T("Verificação interrompida") : L.T("Verificação concluída")) + ": " + Ui.Size(r.Size) + L.T(" em ")
                + Ui.Num(sc.Files) + L.T(" arquivos e ") + Ui.Num(sc.Folders) + L.T(" pastas (") + dur + ", " + sc.Method + ")."
                + (sc.Denied > 0 ? " " + Ui.Num(sc.Denied) + L.T(" pastas sem permissão de leitura foram ignoradas.") : "");
            chart.Empty = L.T("Nenhum arquivo encontrado.");
            ShowNode(r);
            var top = new List<DirNode>(r.Children);
            top.Sort((a, b) => b.Size.CompareTo(a.Size));
            var lines = new List<string>();
            for (int i = 0; i < top.Count && i < 8; i++) lines.Add(top[i].Path + " – " + Ui.Size(top[i].Size));
            SessionLog.Set(L.T("Análise de disco"), r.Path, status.Text + L.T("\nMaiores itens:\n") + string.Join("\n", lines.ToArray()));
        }

        void ShowNode(DirNode n)
        {
            current = n;
            var all = new List<BarChart.Row>();
            foreach (var c in n.Children)
            {
                if (showAll && c.IsFile) continue; // no L.T("Mostrar tudo") os arquivos vêm da listagem abaixo
                all.Add(new BarChart.Row
                {
                    Label = c.IsFile ? c.Name : c.Name + "\\", Value = c.Size, Tag = c, Detail = c.Path,
                    Drillable = !c.IsFile && (c.Children.Count > 0 || c.LooseCount > 0)
                });
            }
            if (showAll)
            {
                // todos os arquivos desta pasta, um por um
                foreach (var e in FS.List(n.Path))
                    if (!e.IsDir)
                        all.Add(new BarChart.Row { Label = e.Name, Value = e.IsCloudOnly ? 0 : e.Size, Detail = FS.Join(n.Path, e.Name) });
            }
            else if (n.LooseCount > 0)
                all.Add(new BarChart.Row { Label = "(" + Ui.Num(n.LooseCount) + L.T(" arquivos soltos nesta pasta)"), Value = n.LooseBytes, Detail = n.Path });
            all.Sort((a, b) => desc ? b.Value.CompareTo(a.Value) : a.Value.CompareTo(b.Value));
            if (!showAll && all.Count > 25) all = all.GetRange(0, 25);
            chart.SetRows(all);
            chartHost.AutoScrollPosition = System.Drawing.Point.Empty;
            FitChart();
            pathLbl.Text = n.Path + "   ·   " + Ui.Size(n.Size) + (showAll ? "   ·   " + Ui.Num(all.Count) + L.T(" itens") : "");
            backBtn.Enabled = n.Parent != null;
            openBtn.Enabled = true;
        }

        void FitChart()
        {
            int h = Math.Max(chartHost.ClientSize.Height, chart.RowCount * Theme.S(28) + Theme.S(4));
            int w = chartHost.ClientSize.Width;
            if (h > chartHost.ClientSize.Height && !chartHost.VerticalScroll.Visible) w -= SystemInformation.VerticalScrollBarWidth;
            chart.Size = new System.Drawing.Size(Math.Max(100, w), h);
        }
    }
}
