using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ManagerIA
{
    class CleaningPage : UserControl
    {
        readonly ListView opts, users;
        readonly Label total;
        readonly Button cleanBtn, recBtn, recalcBtn, optBtn;
        readonly LogBox log;
        List<CleanItem> items = new List<CleanItem>();
        List<UserRow> rows = new List<UserRow>();
        bool filling;

        public CleaningPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Limpeza"), out actions);
            recBtn = Ui.Btn(L.T("Marcar recomendados"), "secondary");
            recalcBtn = Ui.Btn(L.T("Recalcular"), "secondary");
            optBtn = Ui.Btn(L.T("Otimizar disco"), "secondary");
            actions.Controls.Add(optBtn); actions.Controls.Add(recBtn); actions.Controls.Add(recalcBtn);

            opts = Ui.List(new[] { "Item", L.T("O que limpa"), L.T("Espaço") }, new[] { 28, 58, 14 }, true);
            users = Ui.List(new[] { L.T("Usuário"), L.T("Tipo"), L.T("Tamanho do perfil"), L.T("Situação") }, new[] { 30, 34, 16, 20 }, true);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Theme.Bg };
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            var ol = Ui.TitleRow(L.T("Limpeza de arquivos"), Ui.CheckAllBtn(opts));
            ol.Margin = new Padding(0, 0, 0, Theme.S(6));
            body.Controls.Add(ol, 0, 0);
            body.Controls.Add(opts, 0, 1);
            var ul = Ui.TitleRow(L.T("Excluir outros usuários"), Ui.CheckAllBtn(users));
            ul.Margin = new Padding(0, Theme.S(12), 0, Theme.S(6));
            body.Controls.Add(ul, 0, 2);
            body.Controls.Add(users, 0, 3);

            var foot = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface2,
                Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8))
            };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            total = Ui.Lbl(L.T("Espaço a liberar: 0 B"), Theme.Bold, Theme.Fg); total.Anchor = AnchorStyles.Left;
            cleanBtn = Ui.Btn(L.T("Limpar selecionados"), "primary"); cleanBtn.Anchor = AnchorStyles.Right;
            foot.Controls.Add(total, 0, 0); foot.Controls.Add(cleanBtn, 1, 0);

            log = new LogBox { Height = Theme.S(130), Area = L.T("Limpeza") };

            Controls.Add(body); Controls.Add(Ui.Spacer(10)); Controls.Add(foot); Controls.Add(Ui.Spacer(10)); Controls.Add(log); Controls.Add(header);
            body.BringToFront();

            opts.ItemChecked += delegate { if (!filling) UpdateTotal(); };
            users.ItemChecked += delegate { if (!filling) UpdateTotal(); };
            recBtn.Click += delegate
            {
                filling = true;
                foreach (ListViewItem it in opts.Items) it.Checked = ((CleanItem)it.Tag).Recommended;
                filling = false; UpdateTotal();
            };
            recalcBtn.Click += delegate { Reload(); };
            cleanBtn.Click += delegate { Clean(); };
            optBtn.Click += delegate
            {
                var r = MessageBox.Show(FindForm(),
                    L.T("Otimizar os discos desta máquina?\n\nSSD: o Windows faz o TRIM (alguns minutos).\nHD: o Windows desfragmenta (pode levar mais de uma hora).\n\nDá para continuar usando a máquina enquanto isso."),
                    L.T("Otimizar disco"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
                if (r != DialogResult.Yes) return;
                SetBusy(true);
                log.Line(L.T("Otimização de disco iniciada."));
                Bg.Run(this, () => { DiskOptimizer.Run(log); return true; }, ok => { log.Ok(L.T("Otimização de disco concluída.")); SetBusy(false); }, () => SetBusy(false));
            };
            Reload();
        }

        void SetBusy(bool b)
        {
            cleanBtn.Enabled = !b; recBtn.Enabled = !b; recalcBtn.Enabled = !b; optBtn.Enabled = !b;
            opts.Enabled = !b; users.Enabled = !b;
        }

        void Reload()
        {
            filling = true; opts.Items.Clear(); users.Items.Clear(); filling = false;
            SetBusy(true);
            total.Text = L.T("Calculando o espaço de cada item…");
            Bg.Run(this, () =>
            {
                var ctx = UserContext.Get();
                return Tuple.Create(Cleaner.Items(ctx), UsersManager.List(ctx));
            }, r =>
            {
                items = r.Item1; rows = r.Item2;
                filling = true;
                foreach (var ci in items)
                {
                    var it = Ui.Item(ci.Name, ci.Detail, L.T("calculando…"));
                    it.Tag = ci; it.ToolTipText = ci.Detail;
                    if (ci.Caution) it.SubItems[1].ForeColor = Theme.Warn;
                    opts.Items.Add(it);
                }
                foreach (var u in rows)
                {
                    var it = Ui.Item(u.Name, u.Kind, u.Protected ? "—" : L.T("calculando…"), u.Status);
                    it.Tag = u;
                    if (u.Protected) Ui.Lock(it);
                    else it.SubItems[3].ForeColor = Theme.Warn;
                    users.Items.Add(it);
                }
                filling = false;
                Measure();
            }, () => SetBusy(false));
        }

        void Measure()
        {
            Bg.Run(this, () =>
            {
                foreach (var ci in items)
                {
                    long s = 0;
                    try { s = ci.Measure(); } catch { }
                    ci.Size = s;
                    var c = ci;
                    Ui.OnUi(this, () => SetCell(opts, c, 2, Ui.Size(c.Size)));
                }
                foreach (var u in rows)
                {
                    if (u.Protected) continue;
                    u.Size = u.HasProfile && System.IO.Directory.Exists(u.ProfilePath) ? FS.DirSize(u.ProfilePath) : 0;
                    var x = u;
                    Ui.OnUi(this, () => SetCell(users, x, 2, x.HasProfile ? Ui.Size(x.Size) : L.T("sem perfil")));
                }
                return true;
            }, ok =>
            {
                SetBusy(false); UpdateTotal();
                SessionLog.Clear(L.T("Cleaning (espaço que pode ser liberado)"));
                long sum = 0;
                foreach (var ci in items) { if (ci.Size > 0) sum += ci.Size; SessionLog.Set("Cleaning (espaço que pode ser liberado)", ci.Name, Ui.Size(ci.Size)); }
                SessionLog.Set("Cleaning (espaço que pode ser liberado)", "Total", Ui.Size(sum));
                SessionLog.Clear(L.T("Usuários da máquina"));
                foreach (var u in rows) SessionLog.Set(L.T("Usuários da máquina"), u.Name, u.Kind + " · " + u.Status + (u.Size > 0 ? " · " + Ui.Size(u.Size) : ""));
            }, () => SetBusy(false));
        }

        static void SetCell(ListView lv, object tag, int col, string text)
        {
            foreach (ListViewItem it in lv.Items)
                if (it.Tag == tag) { it.SubItems[col].Text = text; return; }
        }

        List<CleanItem> SelItems()
        {
            var r = new List<CleanItem>();
            foreach (ListViewItem it in opts.Items) if (it.Checked) r.Add((CleanItem)it.Tag);
            return r;
        }

        List<UserRow> SelUsers()
        {
            var r = new List<UserRow>();
            foreach (ListViewItem it in users.Items) if (it.Checked && it.Name != "locked") r.Add((UserRow)it.Tag);
            return r;
        }

        void UpdateTotal()
        {
            long t = 0;
            foreach (var c in SelItems()) if (c.Size > 0) t += c.Size;
            foreach (var u in SelUsers()) if (u.Size > 0) t += u.Size;
            total.Text = L.T("Espaço a liberar: ") + Ui.Size(t);
        }

        void Clean()
        {
            var selItems = SelItems();
            var selUsers = SelUsers();
            if (selItems.Count == 0 && selUsers.Count == 0) { log.Warn(L.T("Nada selecionado. Marque pelo menos um item.")); return; }

            if (selUsers.Count > 0)
            {
                string names = string.Join("\n• ", selUsers.Select(u => u.Name + " (" + (u.Size >= 0 ? Ui.Size(u.Size) : "—") + ")").ToArray());
                var r = MessageBox.Show(FindForm(),
                    L.T("Os usuários abaixo e seus perfis serão excluídos desta máquina:\n\n• ") + names + L.T("\n\nEssa ação não pode ser desfeita. Continuar?"),
                    L.T("Excluir usuários"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
            }
            if (selItems.Any(i => i.Id == "old"))
            {
                var r = MessageBox.Show(FindForm(),
                    L.T("Remover a instalação anterior do Windows (Windows.old) tira a opção de voltar à versão anterior. Continuar?"),
                    "Windows.old", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
            }

            SetBusy(true);
            log.Clear();
            Bg.Run(this, () =>
            {
                long freed = 0;
                foreach (var ci in selItems)
                {
                    log.Line(L.T("Limpando ") + ci.Name + "…");
                    try { long f = ci.Run(log); freed += f; log.Ok("  ✓ " + Ui.Size(f) + L.T(" liberados")); SessionLog.Change(L.T("Limpeza"), ci.Name + ": " + Ui.Size(f) + L.T(" liberados")); }
                    catch (Exception ex) { log.Err("  ✗ " + ex.Message); }
                }
                foreach (var u in selUsers)
                {
                    log.Line(L.T("Excluindo o usuário ") + u.Name + "…");
                    try
                    {
                        UsersManager.Delete(u, log); if (u.Size > 0) freed += u.Size; log.Ok(L.T("  ✓ Usuário excluído"));
                        SessionLog.Change(L.T("Limpeza"), L.T("Usuário ") + u.Name + L.T(" excluído (") + u.Kind + (u.Size > 0 ? L.T(", perfil de ") + Ui.Size(u.Size) : "") + ")");
                    }
                    catch (Exception ex) { log.Err("  ✗ " + ex.Message); }
                }
                return freed;
            }, f =>
            {
                log.Ok(L.T("Concluído. ") + Ui.Size(f) + L.T(" liberados no total."));
                Reload();
            }, () => SetBusy(false));
        }
    }
}
