using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ManagerIA
{
    class UninstallPage : UserControl
    {
        readonly ListView list;
        readonly TextBox search;
        readonly Button refreshBtn, goBtn;
        readonly CheckBox silent;
        readonly Label count;
        readonly LogBox log;
        List<InstalledApp> apps = new List<InstalledApp>();
        readonly HashSet<InstalledApp> marked = new HashSet<InstalledApp>();
        bool filling;

        public UninstallPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Desinstalar programas"), out actions);
            var sl = Ui.Lbl(L.T("Buscar:"), Theme.Body, Theme.Muted); sl.Margin = new Padding(0, Theme.S(7), Theme.S(6), 0);
            search = new TextBox { Width = Theme.S(240), Font = Theme.Body, Margin = new Padding(0, Theme.S(4), 0, 0) };
            refreshBtn = Ui.Btn(L.T("Atualizar"), "secondary");
            actions.Controls.Add(sl); actions.Controls.Add(search); actions.Controls.Add(refreshBtn);

            list = Ui.List(new[] { L.T("Programa"), L.T("Versão"), L.T("Fabricante"), L.T("Tamanho"), L.T("Instalado em") }, new[] { 40, 14, 24, 10, 12 }, true);

            var foot = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, BackColor = Theme.Surface2,
                Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8))
            };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            count = Ui.Lbl(L.T("Nenhum selecionado"), Theme.Bold, Theme.Fg); count.Anchor = AnchorStyles.Left;
            silent = new CheckBox { Text = L.T("Desinstalar sem perguntas quando o programa permitir"), AutoSize = true, Font = Theme.Body, Anchor = AnchorStyles.Left, BackColor = Theme.Surface2, Margin = new Padding(Theme.S(20), Theme.S(4), 0, 0) };
            goBtn = Ui.Btn(L.T("Desinstalar selecionados"), "danger"); goBtn.Anchor = AnchorStyles.Right;
            foot.Controls.Add(count, 0, 0); foot.Controls.Add(silent, 1, 0); foot.Controls.Add(goBtn, 2, 0);

            log = new LogBox { Height = Theme.S(150), Area = L.T("Desinstalar programas") };
            Controls.Add(list); Controls.Add(Ui.Spacer(10)); Controls.Add(foot); Controls.Add(Ui.Spacer(10)); Controls.Add(log); Controls.Add(header);
            list.BringToFront();

            search.TextChanged += delegate { Fill(); };
            refreshBtn.Click += delegate { Reload(); };
            goBtn.Click += delegate { Remove(); };
            list.ItemChecked += (s, e) =>
            {
                if (filling) return;
                var a = (InstalledApp)e.Item.Tag;
                if (e.Item.Checked) marked.Add(a); else marked.Remove(a);
                UpdateCount();
            };
            Reload();
        }

        void SetBusy(bool b) { goBtn.Enabled = !b; refreshBtn.Enabled = !b; list.Enabled = !b; search.Enabled = !b; }

        void UpdateCount() { count.Text = marked.Count == 0 ? L.T("Nenhum selecionado") : marked.Count + (marked.Count > 1 ? L.T(" selecionados") : L.T(" selecionado")); }

        void Reload()
        {
            SetBusy(true);
            Bg.Run(this, () => Uninstaller.List(UserContext.Get()), r =>
            {
                apps = r; marked.Clear(); UpdateCount();
                Fill();
                SetBusy(false);
            }, () => SetBusy(false));
        }

        void Fill()
        {
            string q = search.Text.Trim();
            filling = true;
            list.BeginUpdate(); list.Items.Clear();
            foreach (var a in apps)
            {
                if (q.Length > 0 && a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0 && a.Publisher.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                var it = Ui.Item(a.Name + (a.Locked ? L.T("  (protegido)") : ""), a.Version, a.Publisher, a.SizeKb > 0 ? Ui.Size(a.SizeKb * 1024) : "", a.Date);
                it.Tag = a;
                it.ToolTipText = a.Warning.Length > 0 ? a.Warning : a.Name;
                if (a.Locked) Ui.Lock(it);
                else
                {
                    it.Checked = marked.Contains(a);
                    if (a.Warning.Length > 0) it.SubItems[0].ForeColor = Theme.Warn;
                }
                list.Items.Add(it);
            }
            list.EndUpdate();
            filling = false;
        }

        void Remove()
        {
            var sel = new List<InstalledApp>(marked);
            if (sel.Count == 0) { log.Warn(L.T("Marque pelo menos um programa.")); return; }
            // mostra de onde vem cada entrada: as do usuário logado podem ter sido criadas por ele
            var names = sel.ConvertAll(a => "• " + a.Name + (a.FromUser ? L.T("  (instalado só para o usuário logado)") : "") + (a.Warning.Length > 0 ? "  ⚠ " + a.Warning : ""));
            var r = MessageBox.Show(FindForm(), L.T("Desinstalar estes programas da máquina?\n\n") + string.Join("\n", names.ToArray()) + L.T("\n\nIsso não pode ser desfeito pelo Manager IA."),
                L.T("Desinstalar programas"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            bool quiet = silent.Checked;
            SetBusy(true);
            log.Clear();
            Bg.Run(this, () =>
            {
                int i = 0, ok = 0;
                foreach (var a in sel)
                {
                    i++;
                    log.Line("[" + i + "/" + sel.Count + L.T("] Desinstalando ") + a.Name + "…");
                    try { if (Uninstaller.Remove(a, quiet, log)) ok++; }
                    catch (Exception ex) { log.Err("  ✗ " + a.Name + ": " + ex.Message); }
                }
                return ok;
            }, ok =>
            {
                log.Line(ok + L.T(" de ") + sel.Count + L.T(" programa(s) desinstalado(s)."));
                Reload();
            }, () => SetBusy(false));
        }
    }
}
