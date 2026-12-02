using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ManagerIA
{
    class InstallPage : UserControl
    {
        readonly ListView list;
        readonly Button installBtn, refreshBtn, manageBtn;
        readonly Label count;
        readonly LogBox log;
        List<Pkg> pkgs = ProgramList.Load().All();

        public InstallPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Instalar programas"), out actions);
            refreshBtn = Ui.Btn(L.T("Atualizar situação"), "secondary");
            list = Ui.List(new[] { L.T("Programa"), L.T("Categoria"), L.T("Descrição"), L.T("Situação") }, new[] { 24, 14, 44, 18 }, true);
            manageBtn = Ui.Btn(L.T("Gerenciar programas"), "secondary");
            actions.Controls.Add(manageBtn);
            actions.Controls.Add(Ui.CheckAllBtn(list));
            actions.Controls.Add(refreshBtn);

            var hint = Ui.Lbl(L.T("Marque o que deseja instalar. Os programas são instalados um por vez, na ordem da lista."), Theme.Body, Theme.Muted);
            hint.Dock = DockStyle.Top; hint.Margin = Padding.Empty; hint.Padding = new Padding(0, 0, 0, Theme.S(8));

            var foot = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface2,
                Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8))
            };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            count = Ui.Lbl(L.T("Nenhum selecionado"), Theme.Bold, Theme.Fg); count.Anchor = AnchorStyles.Left;
            installBtn = Ui.Btn(L.T("Instalar selecionados"), "primary"); installBtn.Anchor = AnchorStyles.Right;
            foot.Controls.Add(count, 0, 0); foot.Controls.Add(installBtn, 1, 0);

            log = new LogBox { Height = Theme.S(170), Area = L.T("Instalar programas") };

            Controls.Add(list); Controls.Add(Ui.Spacer(10)); Controls.Add(foot); Controls.Add(Ui.Spacer(10)); Controls.Add(log);
            Controls.Add(hint); Controls.Add(header);
            list.BringToFront();

            list.ItemChecked += delegate { UpdateCount(); };
            refreshBtn.Click += delegate { RefreshList(); };
            installBtn.Click += delegate { InstallSelected(); };
            manageBtn.Click += delegate { Manage(); };
            RefreshList();
        }

        void Manage()
        {
            using (var d = new ProgramsDialog())
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
            }
            pkgs = ProgramList.Load().All();
            RefreshList();
        }

        void SetBusy(bool b) { installBtn.Enabled = !b; refreshBtn.Enabled = !b; manageBtn.Enabled = !b; list.Enabled = !b; }

        void UpdateCount()
        {
            int n = 0;
            foreach (ListViewItem it in list.Items) if (it.Checked) n++;
            count.Text = n == 0 ? L.T("Nenhum selecionado") : n + (n > 1 ? L.T(" selecionados") : L.T(" selecionado"));
        }

        void RefreshList()
        {
            SetBusy(true);
            Bg.Run(this, () =>
            {
                foreach (var p in pkgs) p.Installed = Installer.FindInstalled(p);
                return true;
            }, ok =>
            {
                list.Items.Clear();
                SessionLog.Clear(L.T("Programas"));
                foreach (var p in pkgs)
                {
                    bool inst = p.Installed != null;
                    var it = Ui.Item(p.Name, p.Category, inst ? p.Installed : p.Desc, inst ? L.T("Já instalado") : p.Mode);
                    it.Tag = p; it.ToolTipText = inst ? p.Installed : p.Desc;
                    if (inst) { Ui.Lock(it); it.SubItems[3].ForeColor = Theme.Ok; }
                    else if (p.Tool) it.SubItems[3].ForeColor = Theme.Accent;
                    else if (p.Mode == L.T("Interativo")) it.SubItems[3].ForeColor = Theme.Warn;
                    list.Items.Add(it);
                    if (!p.Tool) SessionLog.Set(L.T("Programas"), p.Name, inst ? L.T("Instalado: ") + p.Installed : L.T("Não instalado"));
                }
                SetBusy(false); UpdateCount();
            }, () => SetBusy(false));
        }

        void InstallSelected()
        {
            var sel = new List<Pkg>();
            foreach (ListViewItem it in list.Items) if (it.Checked && it.Name != "locked") sel.Add((Pkg)it.Tag);
            if (sel.Count == 0) { log.Warn(L.T("Nada selecionado. Marque pelo menos um programa.")); return; }
            SetBusy(true);
            log.Clear();
            Bg.Run(this, () =>
            {
                int i = 0;
                foreach (var p in sel)
                {
                    i++;
                    log.Line("[" + i + "/" + sel.Count + L.T("] Instalando ") + p.Name + "…");
                    try { Installer.Install(p, log); }
                    catch (Exception ex) { log.Err("  ✗ " + ex.Message); }
                }
                return true;
            }, ok =>
            {
                log.Ok(L.T("Todas as instalações terminaram."));
                RefreshList();
            }, () => SetBusy(false));
        }
    }
}
