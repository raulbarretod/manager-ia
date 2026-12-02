using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace ManagerIA
{
    class OptimizerPage : UserControl
    {
        readonly ListView items, startup;
        readonly Button recBtn, weakBtn, undoBtn, goBtn, cancelReboot;
        readonly CheckBox reboot;
        readonly Label startupNote;
        readonly LogBox log;
        List<OptItem> list = new List<OptItem>();
        List<StartupEntry> entries = new List<StartupEntry>();
        bool notebook, hdd;
        bool busy;

        public OptimizerPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Otimização"), out actions);
            undoBtn = Ui.Btn(L.T("Desfazer otimização"), "secondary");
            weakBtn = Ui.Btn(L.T("Máquina fraca"), "secondary");
            recBtn = Ui.Btn(L.T("Otimização recomendada"), "secondary");
            actions.Controls.Add(undoBtn); actions.Controls.Add(weakBtn); actions.Controls.Add(recBtn);

            items = Ui.List(new[] { L.T("Grupo"), "Item", L.T("O que faz"), L.T("Situação") }, new[] { 13, 22, 47, 18 }, true);
            startup = Ui.List(new[] { L.T("Programa"), L.T("Origem"), L.T("Comando") }, new[] { 24, 22, 54 }, true);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Theme.Bg };
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            var t1 = Ui.TitleRow(L.T("O que otimizar"), Ui.CheckAllBtn(items)); t1.Margin = new Padding(0, 0, 0, Theme.S(6));
            body.Controls.Add(t1, 0, 0);
            body.Controls.Add(items, 0, 1);
            var t2 = Ui.TitleRow(L.T("Programas que abrem com o Windows"), Ui.CheckAllBtn(startup)); t2.Margin = new Padding(0, Theme.S(12), 0, Theme.S(2));
            body.Controls.Add(t2, 0, 2);
            startupNote = Ui.Lbl(L.T("Marcado = abre junto com o Windows. Desmarque o que não precisa abrir sozinho. O antivírus fica protegido."), Theme.Small, Theme.Muted);
            startupNote.Margin = new Padding(0, 0, 0, Theme.S(6));
            body.Controls.Add(startupNote, 0, 3);
            body.Controls.Add(startup, 0, 4);

            var foot = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, BackColor = Theme.Surface2,
                Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(12), Theme.S(8))
            };
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            reboot = new CheckBox { Text = L.T("Reiniciar a máquina no final (60 segundos para salvar os arquivos)"), Checked = true, AutoSize = true, Font = Theme.Body, Anchor = AnchorStyles.Left, BackColor = Theme.Surface2 };
            cancelReboot = Ui.Btn(L.T("Cancelar reinício"), "secondary"); cancelReboot.Visible = false; cancelReboot.Anchor = AnchorStyles.Right;
            goBtn = Ui.Btn(L.T("Otimizar agora"), "primary"); goBtn.Anchor = AnchorStyles.Right;
            foot.Controls.Add(reboot, 0, 0); foot.Controls.Add(cancelReboot, 1, 0); foot.Controls.Add(goBtn, 2, 0);

            log = new LogBox { Height = Theme.S(150), Area = L.T("Otimização") };
            Controls.Add(body); Controls.Add(Ui.Spacer(10)); Controls.Add(foot); Controls.Add(Ui.Spacer(10)); Controls.Add(log); Controls.Add(header);
            body.BringToFront();

            recBtn.Click += delegate { Preset(false); };
            weakBtn.Click += delegate { Preset(true); };
            goBtn.Click += delegate { Start(); };
            undoBtn.Click += delegate { Undo(); };
            cancelReboot.Click += delegate
            {
                Shell.Run(Shell.Sys("shutdown.exe"), "/a", null);
                log.Ok(L.T("Reinício cancelado."));
                SessionLog.Change(L.T("Otimização"), L.T("Reinício cancelado"));
                cancelReboot.Visible = false;
            };
            Reload();
        }

        void SetBusy(bool b)
        {
            busy = b;
            goBtn.Enabled = !b; recBtn.Enabled = !b; weakBtn.Enabled = !b; undoBtn.Enabled = !b && UndoLog.Exists;
            items.Enabled = !b; startup.Enabled = !b;
        }

        void Reload()
        {
            SetBusy(true);
            Bg.Run(this, () =>
            {
                var u = UserContext.Get();
                bool nb = Optimizer.HasBattery();
                bool hd = false;
                string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                foreach (var d in HardwareInfo.Get(false).Disks)
                    foreach (var v in d.Volumes)
                        if (v.Letter.Equals(sys, StringComparison.OrdinalIgnoreCase) && d.Kind.StartsWith("HD")) hd = true;
                var st = Startup.Supported ? Startup.List(u) : new List<StartupEntry>();
                return new object[] { nb, hd, Optimizer.Items(nb, hd, u.Build), st };
            }, r =>
            {
                notebook = (bool)r[0]; hdd = (bool)r[1];
                list = (List<OptItem>)r[2]; entries = (List<StartupEntry>)r[3];
                items.BeginUpdate(); items.Items.Clear();
                foreach (var o in list)
                {
                    var it = Ui.Item(o.Group, o.Name, o.Detail, o.NotApplicable ?? (o.Recommended ? L.T("Recomendado") : o.Weak ? L.T("Máquina fraca") : L.T("Opcional")));
                    it.Tag = o; it.ToolTipText = o.Detail;
                    if (o.NotApplicable != null) Ui.Lock(it);
                    else { it.Checked = o.Recommended; it.SubItems[3].ForeColor = o.Recommended ? Theme.Ok : Theme.Muted; }
                    items.Items.Add(it);
                }
                items.EndUpdate();
                startup.BeginUpdate(); startup.Items.Clear();
                foreach (var e in entries)
                {
                    var it = Ui.Item(e.Name, e.Source, e.Command);
                    it.Tag = e; it.ToolTipText = e.Command; it.Checked = e.Enabled;
                    if (e.Locked) { it.Checked = true; it.Name = "locked"; Ui.Tint(it, Theme.Muted); it.SubItems[0].Text = e.Name + L.T("  (protegido)"); }
                    startup.Items.Add(it);
                }
                startup.EndUpdate();
                if (!Startup.Supported) startupNote.Text = L.T("No Windows 7 a lista de inicialização não está disponível aqui (use o msconfig).");
                SetBusy(false);
            }, () => SetBusy(false));
        }

        void Preset(bool weak)
        {
            foreach (ListViewItem it in items.Items)
            {
                if (it.Name == "locked") continue;
                var o = (OptItem)it.Tag;
                it.Checked = weak ? (o.Recommended || o.Weak) : o.Recommended;
            }
            Ui.Style(recBtn, weak ? "secondary" : "toggle-on");
            Ui.Style(weakBtn, weak ? "toggle-on" : "secondary");
        }

        void Start()
        {
            if (busy) return;
            var sel = new List<OptItem>();
            foreach (ListViewItem it in items.Items) if (it.Checked && it.Name != "locked") sel.Add((OptItem)it.Tag);
            var changes = new List<KeyValuePair<StartupEntry, bool>>();
            foreach (ListViewItem it in startup.Items)
            {
                var e = (StartupEntry)it.Tag;
                if (e.Locked) continue;
                if (it.Checked != e.Enabled) changes.Add(new KeyValuePair<StartupEntry, bool>(e, it.Checked));
            }
            if (sel.Count == 0 && changes.Count == 0) { log.Warn(L.T("Nada selecionado.")); return; }
            var names = sel.ConvertAll(o => "• " + o.Name);
            if (changes.Count > 0) names.Add(L.T("• Inicialização: ") + changes.Count + L.T(" programa(s) alterado(s)"));
            var r = MessageBox.Show(FindForm(),
                L.T("A Otimização vai criar um ponto de restauração e aplicar:\n\n") + string.Join("\n", names.ToArray()) +
                L.T("\n\nTudo pode ser desfeito pelo botão \"Desfazer otimização\".") + (reboot.Checked ? L.T("\nNo final a máquina reinicia em 60 segundos.") : "") + L.T("\n\nContinuar?"),
                L.T("Otimização"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;

            SetBusy(true);
            log.Clear();
            log.Line(L.T("Criando ponto de restauração…"));
            Bg.Run(this, () => Optimizer.RestorePoint(log), ok =>
            {
                if (!ok)
                {
                    var r2 = MessageBox.Show(FindForm(), L.T("Não foi possível criar o ponto de restauração.\nA configuração original continua guardada para o botão \"Desfazer otimização\".\n\nContinuar mesmo assim?"),
                        L.T("Otimização"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    if (r2 != DialogResult.Yes) { SetBusy(false); return; }
                }
                Apply(sel, changes);
            }, () => SetBusy(false));
        }

        void Apply(List<OptItem> sel, List<KeyValuePair<StartupEntry, bool>> changes)
        {
            bool doReboot = reboot.Checked;
            Bg.Run(this, () =>
            {
                var c = new OptContext { Log = log, Undo = new UndoLog(), User = UserContext.Get(), Notebook = notebook, SystemHdd = hdd };
                int i = 0;
                foreach (var o in sel)
                {
                    i++;
                    log.Line("[" + i + "/" + sel.Count + "] " + o.Name + "…");
                    try { o.Apply(c); }
                    catch (Exception ex) { log.Err("  ✗ " + o.Name + ": " + ex.Message); }
                    c.Undo.Save(); // salva a cada passo, para o desfazer funcionar mesmo se algo falhar no meio
                }
                if (changes.Count > 0)
                {
                    log.Line(L.T("Programas que abrem com o Windows…"));
                    foreach (var kv in changes)
                        try { Startup.Set(kv.Key, kv.Value, c.Undo, log); } catch (Exception ex) { log.Err("  ✗ " + kv.Key.Name + ": " + ex.Message); }
                    c.Undo.Save();
                }
                return true;
            }, ok =>
            {
                log.Ok(L.T("Otimização concluída."));
                SetBusy(false);
                if (doReboot) AskReboot();
                Reload();
            }, () => SetBusy(false));
        }

        void AskReboot()
        {
            string pending = Optimizer.PendingServicing();
            string slow = pending.Length > 0
                ? L.T("\n\nAtenção: o Windows tem manutenção pendente (") + pending + L.T(").\nNo reinício ele mostra \"Trabalhando em atualizações\", pode levar alguns minutos e reiniciar duas vezes. Não desligue a máquina.")
                : "";
            var r = MessageBox.Show(FindForm(), L.T("Otimização concluída.\n\nReiniciar a máquina agora? O Windows vai avisar e esperar 60 segundos para salvar os arquivos abertos.\nO relatório da sessão será salvo em Downloads antes.") + slow,
                L.T("Reiniciar"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) { log.Line(L.T("Reinício não feito. Reinicie depois para concluir as mudanças.")); return; }
            SessionLog.Change(L.T("Otimização"), L.T("Reinício agendado para concluir a otimização") + (pending.Length > 0 ? L.T(" (com manutenção pendente do Windows)") : ""));
            SessionLog.AskTechnician(FindForm());
            try { var f = SessionLog.Save(); log.Ok(L.T("Relatório salvo em ") + f); } catch (Exception ex) { log.Warn(L.T("Não foi possível salvar o relatório: ") + ex.Message); }
            int code = Shell.Run(Shell.Sys("shutdown.exe"), "/r /t 60 /c \"Manager IA: reinício para concluir a otimização da máquina.\"", null);
            if (code != 0 && code != 1190) // 1190 = já havia um desligamento agendado
            {
                log.Err(L.T("O Windows não aceitou o pedido de reinício (código ") + code + L.T("). Reinicie pelo menu Iniciar."));
                return;
            }
            log.Warn(L.T("Reinício pedido às ") + DateTime.Now.ToString("HH:mm:ss") + L.T(". A máquina reinicia em 60 segundos. Para cancelar, clique em \"Cancelar reinício\"."));
            if (pending.Length > 0) log.Warn(L.T("Com a manutenção pendente, o Windows pode ficar alguns minutos em \"Trabalhando em atualizações\" e reiniciar duas vezes. É normal."));
            cancelReboot.Visible = true;
        }

        void Undo()
        {
            if (busy || !UndoLog.Exists) return;
            var r = MessageBox.Show(FindForm(), L.T("Voltar serviços, inicialização, plano de energia, hibernação e ajustes do Windows para como estavam antes da otimização?\n\n(Os arquivos limpos não voltam.)"),
                L.T("Desfazer otimização"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            SetBusy(true);
            log.Clear();
            log.Line(L.T("Desfazendo a otimização…"));
            Bg.Run(this, () => { UndoLog.Restore(log); return true; }, ok => { SetBusy(false); Reload(); }, () => SetBusy(false));
        }
    }
}
