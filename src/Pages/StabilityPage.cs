using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ManagerIA
{
    // Diagnóstico de travamentos: o que aconteceu com a máquina nos últimos 30 dias, lido dos registros do Windows.
    class StabilityPage : UserControl
    {
        readonly Section sumSec, lineSec;
        readonly FlowLayoutPanel findings;
        readonly ListView list;
        readonly Button refresh, monitor;
        bool busy;

        public StabilityPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Diagnóstico de travamentos"), out actions);
            monitor = Ui.Btn(L.T("Monitor de Confiabilidade"), "secondary");
            refresh = Ui.Btn(L.T("Atualizar"), "secondary");
            actions.Controls.Add(monitor); actions.Controls.Add(refresh);

            sumSec = new Section(L.T("Diagnóstico dos últimos 30 dias"));
            findings = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Surface };
            findings.Resize += delegate { foreach (Control c in findings.Controls) c.MaximumSize = new Size(Math.Max(100, findings.ClientSize.Width - Theme.S(20)), 0); };
            sumSec.Body.Controls.Add(findings);

            lineSec = new Section(L.T("Linha do tempo"));
            list = Ui.List(new[] { L.T("Data"), L.T("Tipo"), L.T("O que aconteceu"), L.T("Detalhe") }, new[] { 14, 17, 38, 31 }, false);
            lineSec.Body.Controls.Add(list);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Bg };
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 64));
            table.Controls.Add(sumSec, 0, 0); table.Controls.Add(lineSec, 0, 1);
            Controls.Add(table); Controls.Add(header);
            table.BringToFront();

            refresh.Click += delegate { Reload(true); };
            monitor.Click += delegate { try { Process.Start(Shell.Sys("perfmon.exe"), "/rel"); } catch { } };
            Reload(false);
        }

        void Note(string text, Color color)
        {
            var l = Ui.Lbl(text, Theme.Body, color);
            l.Margin = new Padding(0, Theme.S(3), 0, Theme.S(3));
            l.MaximumSize = new Size(Math.Max(100, findings.ClientSize.Width - Theme.S(20)), 0);
            findings.Controls.Add(l);
        }

        void Reload(bool force)
        {
            if (busy) return;
            busy = true; refresh.Enabled = false;
            sumSec.Pill.Set(L.T("Lendo os registros do Windows…"), Theme.Muted);
            lineSec.Pill.Set("", Theme.Muted);
            findings.Controls.Clear(); list.Items.Clear();
            Note(L.T("Lendo telas azuis, desligamentos, erros de disco e de hardware, programas que fecharam e o tempo para ligar…"), Theme.Muted);
            Bg.Run(this, () => Stability.Get(force), r =>
            {
                busy = false; refresh.Enabled = true;
                Fill(r);
            }, () =>
            {
                busy = false; refresh.Enabled = true;
                findings.Controls.Clear();
                Note(L.T("Não foi possível ler os registros do Windows."), Theme.Danger);
                sumSec.Pill.Set(L.T("Erro"), Theme.Danger);
            });
        }

        void Fill(StabReport r)
        {
            findings.SuspendLayout();
            findings.Controls.Clear();
            int crit = 0, warn = 0;
            foreach (var a in r.Findings)
            {
                if (a.Level == 2) crit++; else if (a.Level == 1) warn++;
                string prefix = a.Level == 2 ? L.T("●  Crítico · ") : a.Level == 1 ? L.T("●  Atenção · ") : "●  OK · ";
                Note(prefix + a.Text, a.Level == 2 ? Theme.Danger : a.Level == 1 ? Theme.Warn : Theme.Ok);
            }
            var facts = L.T("Índice de estabilidade do Windows: ") + (r.Index >= 0 ? r.Index.ToString("0.0") + " / 10" : L.T("não disponível")) +
                        "   ·   " + L.T("Tempo para ligar: ") + (r.BootSec > 0 ? Math.Round(r.BootSec) + " s" : L.T("não medido")) +
                        "   ·   " + L.T("Telas azuis: ") + r.Bsod + "   ·   " + L.T("Desligamentos inesperados: ") + r.Shutdowns +
                        "   ·   " + L.T("Avisos de disco: ") + r.Disk + "   ·   " + L.T("Programas que fecharam/travaram: ") + (r.AppCrash + r.AppHang);
            var fl = Ui.Lbl(facts, Theme.Small, Theme.Muted);
            fl.Margin = new Padding(0, Theme.S(8), 0, 0);
            fl.MaximumSize = new Size(Math.Max(100, findings.ClientSize.Width - Theme.S(20)), 0);
            findings.Controls.Add(fl);
            findings.ResumeLayout();

            Color pc = crit > 0 ? Theme.Danger : warn > 0 ? Theme.Warn : Theme.Ok;
            string pill = crit > 0 ? crit + L.T(" crítico(s)") + (warn > 0 ? " · " + warn + L.T(" de atenção") : "") : warn > 0 ? warn + L.T(" de atenção") : L.T("Estável");
            if (r.Index >= 0) pill = L.T("Índice ") + r.Index.ToString("0.0") + " · " + pill;
            sumSec.Pill.Set(pill, pc);

            list.BeginUpdate(); list.Items.Clear();
            foreach (var e in r.Events)
            {
                if (list.Items.Count >= 500) break;
                var it = Ui.Item(e.When.ToString("dd/MM/yyyy HH:mm"), e.Kind, e.Title, e.Detail);
                it.ToolTipText = e.Title + (e.Detail.Length > 0 ? " — " + e.Detail : "");
                it.SubItems[1].ForeColor = e.Level == 2 ? Theme.Danger : Theme.Warn;
                list.Items.Add(it);
            }
            list.EndUpdate();
            lineSec.Pill.Set(r.Events.Count == 0 ? L.T("Nada registrado") : r.Events.Count + L.T(" acontecimento(s)"), r.Events.Count == 0 ? Theme.Ok : Theme.Muted);

            Stability.Record(r);
        }
    }
}
