using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ManagerIA
{
    // "Gerenciar programas": exclui o que não é usado em Instalar programas e busca novos no winget.
    class ProgramsDialog : Form
    {
        readonly ProgramList data = ProgramList.Load();
        readonly ListView mine, found;
        readonly TextBox query;
        readonly Button searchBtn, addBtn, removeBtn, restoreBtn;
        readonly Label status;

        public ProgramsDialog()
        {
            Text = L.T("Gerenciar programas"); ShowInTaskbar = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; Font = Theme.Body; BackColor = Theme.Bg; ForeColor = Theme.Fg;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Theme.S(900), area.Width - Theme.S(40)), Math.Min(Theme.S(660), area.Height - Theme.S(60)));
            MinimumSize = new Size(Math.Min(Theme.S(680), area.Width), Math.Min(Theme.S(520), area.Height));
            Padding = new Padding(Theme.S(16));

            var hint = Ui.Lbl(L.T("Estes programas aparecem em Instalar programas. Marque os que você não usa e exclua."), Theme.Body, Theme.Muted);

            mine = Ui.List(new[] { L.T("Programa"), L.T("Categoria"), L.T("Origem") }, new[] { 36, 18, 46 }, true);
            mine.HideSelection = false;

            var allBtn = Ui.CheckAllBtn(mine); allBtn.Text = L.T("Selecionar todos"); allBtn.Margin = Padding.Empty;
            removeBtn = Ui.Btn(L.T("Excluir selecionados"), "danger-quiet"); removeBtn.Enabled = false;
            restoreBtn = Ui.Btn(L.T("Restaurar excluídos"), "secondary");
            var removeRow = Row(allBtn, removeBtn, restoreBtn);

            var addTitle = Ui.Lbl(L.T("Adicionar programa do repositório oficial do winget"), Theme.H2, Theme.Fg);
            addTitle.Margin = new Padding(0, Theme.S(8), 0, Theme.S(6));
            query = new TextBox { Width = Theme.S(320), Anchor = AnchorStyles.Left, Margin = new Padding(0, Theme.S(6), 0, 0), BackColor = Theme.Surface, ForeColor = Theme.Fg, MaxLength = 60 };
            searchBtn = Ui.Btn(L.T("Buscar"), "secondary");
            addBtn = Ui.Btn(L.T("Adicionar à lista"), "secondary"); addBtn.Enabled = false;
            var searchRow = Row(query, searchBtn, addBtn);

            found = Ui.List(new[] { L.T("Programa"), L.T("ID no winget"), L.T("Versão") }, new[] { 42, 42, 16 }, false);
            found.HideSelection = false;

            status = Ui.Lbl("", Theme.Small, Theme.Muted); status.Anchor = AnchorStyles.Left; status.AutoSize = false; status.AutoEllipsis = true;
            status.Dock = DockStyle.Fill; status.TextAlign = ContentAlignment.MiddleLeft;
            var save = Ui.Btn(L.T("Salvar"), "primary");
            var cancel = Ui.Btn(L.T("Cancelar"), "secondary"); cancel.DialogResult = DialogResult.Cancel;
            var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, Theme.S(10), 0, 0) };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.Controls.Add(status, 0, 0); foot.Controls.Add(cancel, 1, 0); foot.Controls.Add(save, 2, 0);

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, BackColor = Theme.Bg };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(hint, 0, 0); t.Controls.Add(mine, 0, 1); t.Controls.Add(removeRow, 0, 2);
            t.Controls.Add(addTitle, 0, 3); t.Controls.Add(searchRow, 0, 4); t.Controls.Add(found, 0, 5); t.Controls.Add(foot, 0, 6);
            Controls.Add(t);
            CancelButton = cancel;

            Fill();
            mine.ItemChecked += delegate { UpdateRemove(); };
            mine.SelectedIndexChanged += delegate { UpdateRemove(); };
            removeBtn.Click += delegate
            {
                var sel = Targets();
                if (sel.Count == 0) return;
                foreach (var p in sel) data.Delete(p);
                mine.Items.Clear();
                Fill();
                status.Text = sel.Count == 1 ? sel[0].Name + L.T(" excluído da lista. Vale depois de Salvar.")
                    : sel.Count + L.T(" programas excluídos da lista. Vale depois de Salvar.");
            };
            restoreBtn.Click += delegate
            {
                data.Removed.Clear();
                Fill();
                status.Text = L.T("Programas incluídos de volta na lista. Vale depois de Salvar.");
            };
            searchBtn.Click += delegate { Search(); };
            query.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
            found.SelectedIndexChanged += delegate { addBtn.Enabled = found.SelectedItems.Count > 0; };
            found.DoubleClick += delegate { AddSelected(); };
            addBtn.Click += delegate { AddSelected(); };
            save.Click += delegate
            {
                try { data.Save(); }
                catch (Exception ex) { Ui.Error(this, new InvalidOperationException(L.T("Não foi possível salvar a lista ao lado do Manager IA: ") + ex.Message)); return; }
                DialogResult = DialogResult.OK;
            };
            Shown += delegate { DarkMode.TitleBar(this); };
            DarkMode.Apply(this);
        }

        static FlowLayoutPanel Row(params Control[] controls)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(6), 0, Theme.S(6)), BackColor = Theme.Bg };
            f.Controls.AddRange(controls);
            return f;
        }

        // O que o botão Excluir apaga: os marcados na caixinha; sem nenhum marcado, a linha clicada.
        List<Pkg> Targets()
        {
            var r = new List<Pkg>();
            foreach (ListViewItem it in mine.Items) if (it != null && it.Checked) r.Add((Pkg)it.Tag);
            if (r.Count == 0 && mine.SelectedItems.Count > 0) r.Add((Pkg)mine.SelectedItems[0].Tag);
            r.RemoveAll(p => p == null);
            return r;
        }

        void UpdateRemove() { removeBtn.Enabled = Targets().Count > 0; }

        void Fill()
        {
            var marked = new HashSet<string>();
            foreach (ListViewItem it in mine.Items) if (it.Checked) marked.Add(((Pkg)it.Tag).Id);
            mine.BeginUpdate();
            mine.Items.Clear();
            foreach (var p in data.All())
            {
                var it = Ui.Item(p.Name, p.Category, p.Custom ? "winget: " + p.WingetId : L.T("Incluído no Manager IA"));
                it.Checked = marked.Contains(p.Id);
                it.Tag = p;
                mine.Items.Add(it);
            }
            mine.EndUpdate();
            restoreBtn.Enabled = data.Removed.Count > 0;
            UpdateRemove();
        }

        void Search()
        {
            var q = ProgramList.CleanQuery(query.Text);
            if (q.Length < 2) { status.Text = L.T("Digite pelo menos 2 letras do nome do programa."); return; }
            if (!searchBtn.Enabled) return;
            searchBtn.Enabled = false; addBtn.Enabled = false;
            found.Items.Clear();
            status.Text = L.T("Buscando no winget…");
            Bg.Run(this, () => Installer.Search(q), list =>
            {
                searchBtn.Enabled = true;
                if (list == null) { status.Text = L.T("O winget não está disponível nesta máquina."); return; }
                foreach (var x in list)
                {
                    var it = Ui.Item(x.Name, x.Id, x.Version);
                    it.Tag = x;
                    if (data.Contains(x.Id)) Ui.Tint(it, Theme.Muted);
                    found.Items.Add(it);
                }
                status.Text = list.Count == 0 ? L.T("Nenhum programa encontrado.") : list.Count + L.T(" resultado(s). Confira o ID antes de adicionar.");
            }, () => searchBtn.Enabled = true);
        }

        void AddSelected()
        {
            if (found.SelectedItems.Count == 0) return;
            var x = (WingetResult)found.SelectedItems[0].Tag;
            if (!data.Add(x.Id, x.Name)) { status.Text = x.Name + L.T(" já está na lista."); return; }
            Fill();
            mine.EnsureVisible(mine.Items.Count - 1);
            Ui.Tint(found.SelectedItems[0], Theme.Muted);
            status.Text = x.Name + L.T(" adicionado. Vale depois de Salvar.");
        }
    }
}
