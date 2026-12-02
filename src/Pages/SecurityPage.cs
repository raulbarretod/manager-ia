using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ManagerIA
{
    class SecurityPage : UserControl
    {
        readonly Section protSec, threatSec;
        readonly ListView prot, threats;
        readonly Button refresh, update, quick, full, folder;
        readonly LogBox log;
        bool busy;
        string blocker;
        bool loadedOnce;

        public SecurityPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Segurança"), out actions);
            refresh = Ui.Btn(L.T("Atualizar"), "secondary");
            actions.Controls.Add(refresh);

            protSec = new Section(L.T("Proteções do Windows"));
            prot = Ui.List(new[] { L.T("Proteção"), L.T("Situação"), L.T("Detalhe") }, new[] { 30, 24, 46 }, false);
            protSec.Body.Controls.Add(prot);
            protSec.Pill.Set(L.T("Lendo…"), Theme.Muted);

            threatSec = new Section(L.T("Varreduras do Microsoft Defender"));
            update = Ui.Btn(L.T("Atualizar definições"), "secondary");
            folder = Ui.Btn(L.T("Verificar pasta…"), "secondary");
            full = Ui.Btn(L.T("Verificação completa"), "secondary");
            quick = Ui.Btn(L.T("Verificação rápida"), "primary");
            threatSec.Actions.Controls.Add(update); threatSec.Actions.Controls.Add(folder); threatSec.Actions.Controls.Add(full); threatSec.Actions.Controls.Add(quick);
            threats = Ui.List(new[] { L.T("Data"), L.T("Ameaça"), L.T("Gravidade"), L.T("Arquivo"), L.T("Ação") }, new[] { 14, 26, 10, 34, 16 }, false);
            threatSec.Body.Controls.Add(threats);


            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Bg };
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            table.Controls.Add(protSec, 0, 0); table.Controls.Add(threatSec, 0, 1);

            log = new LogBox { Height = Theme.S(110), Area = L.T("Segurança") };
            Controls.Add(table); Controls.Add(log); Controls.Add(header);
            table.BringToFront();

            refresh.Click += delegate { Reload(); };
            update.Click += delegate { Scan("update", null); };
            quick.Click += delegate { Scan("quick", null); };
            full.Click += delegate
            {
                if (MessageBox.Show(FindForm(), L.T("A verificação completa analisa todos os arquivos e pode levar mais de uma hora. Dá para usar a máquina enquanto isso.\n\nContinuar?"),
                    L.T("Verificação completa"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Scan("full", null);
            };
            folder.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog { Description = L.T("Escolha a pasta ou unidade (ex.: um pendrive) para verificar") })
                    if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Scan("folder", dlg.SelectedPath);
            };
            Reload();
        }

        void SetBusy(bool b) { busy = b; refresh.Enabled = !b; update.Enabled = !b; quick.Enabled = !b; full.Enabled = !b; folder.Enabled = !b; }

        void Reload()
        {
            bool fresh = loadedOnce; loadedOnce = true; // 1ª vez aproveita a leitura feita para a nota da máquina; "Atualizar" lê de novo
            SetBusy(true);
            protSec.Pill.Set(L.T("Lendo…"), Theme.Muted);
            Bg.Run(this, () => SecurityInfo.Run(fresh), checks => { FillChecks(checks); LoadThreats(); }, () => SetBusy(false));
        }

        void LoadThreats()
        {
            Bg.Run(this, () => Tuple.Create(SecurityInfo.Threats(30), SecurityInfo.DefenderBlocker()), r =>
            {
                FillThreats(r.Item1);
                SetBusy(false);
                blocker = r.Item2;
                if (blocker != null)
                {
                    // sem Defender ativo não há varredura de verdade: esconde os botões e explica na lista
                    threatSec.Actions.Visible = false;
                    threatSec.Pill.Set(L.T("Defender desligado"), Theme.Warn);
                    var it = Ui.Item("—", blocker, "", "", "");
                    Ui.Tint(it, Theme.Warn); it.ToolTipText = blocker;
                    threats.Items.Insert(0, it);
                    log.Warn(blocker);
                }
                else { threatSec.Actions.Visible = true; threatSec.Pill.Set(L.T("Defender pronto"), Theme.Ok); }
            }, () => SetBusy(false));
        }

        void FillChecks(List<SecCheck> checks)
        {
            prot.BeginUpdate(); prot.Items.Clear();
            foreach (var c in checks)
            {
                var it = Ui.Item(c.Name, c.Result, c.Detail);
                it.ToolTipText = c.Detail;
                it.SubItems[1].ForeColor = c.Level == 0 ? Theme.Ok : c.Level == 1 ? Theme.Warn : c.Level == 2 ? Theme.Danger : Theme.Muted;
                prot.Items.Add(it);
            }
            prot.EndUpdate();
            int crit = checks.Count(c => c.Level == 2), warn = checks.Count(c => c.Level == 1), score = SecurityInfo.Score(checks);
            protSec.Pill.Set(L.T("Nota ") + score * 5 + "/100" + (crit > 0 ? " · " + crit + L.T(" crítica(s)") : "") + (warn > 0 ? " · " + warn + L.T(" de atenção") : ""),
                crit > 0 ? Theme.Danger : warn > 0 ? Theme.Warn : Theme.Ok);

            SessionLog.SetAttention(L.T("Segurança"), checks.Where(c => c.Level == 1 || c.Level == 2)
                .Select(c => new Advice { Area = L.T("Segurança"), Level = c.Level, Text = c.Name + ": " + c.Result + (c.Detail.Length > 0 ? " (" + c.Detail + ")" : "") }).ToList());
            SessionLog.Set(L.T("Segurança"), L.T("Nota de segurança"), score * 5 + "/100");
            SessionLog.Set(L.T("Segurança"), L.T("Antivírus"), checks.Where(c => c.Name == L.T("Antivírus")).Select(c => c.Result).FirstOrDefault() ?? "");
        }

        void FillThreats(List<ThreatInfo> found)
        {
            threats.BeginUpdate(); threats.Items.Clear();
            foreach (var t in found)
            {
                var it = Ui.Item(t.When.ToString("dd/MM/yyyy HH:mm"), t.Name, t.Severity, t.Resource, t.Action);
                it.ToolTipText = t.Resource;
                it.SubItems[4].ForeColor = t.Action == L.T("Pendente") ? Theme.Danger : Theme.Ok;
                threats.Items.Add(it);
            }
            if (found.Count == 0)
            {
                var it = Ui.Item("—", L.T("Nenhuma ameaça detectada pelo Defender nos últimos 30 dias"), "", "", "");
                Ui.Tint(it, Theme.Ok); threats.Items.Add(it);
            }
            threats.EndUpdate();
            if (found.Count > 0) log.Warn(found.Count + L.T(" ameaça(s) em 30 dias"));
        }

        void Scan(string type, string path)
        {
            if (busy) return;
            SetBusy(true);
            string label = type == "update" ? L.T("Atualizando as definições do Defender…") : type == "full" ? L.T("Verificação completa do Defender (pode levar mais de uma hora)…")
                : type == "folder" ? L.T("Verificando a pasta ") + path + "…" : L.T("Verificação rápida do Defender…");
            log.Line(label);
            int before = 0; string blocked = null;
            Bg.Run(this, () =>
            {
                blocked = SecurityInfo.DefenderBlocker();
                if (blocked != null) return null;
                before = SecurityInfo.Threats(1).Count;
                var res = SecurityInfo.Defender(type, path, log);
                int after = SecurityInfo.Threats(1).Count;
                return Tuple.Create(res, after - before);
            }, r =>
            {
                string what = type == "update" ? L.T("Definições do Defender atualizadas") : type == "full" ? L.T("Verificação completa do Defender")
                    : type == "folder" ? L.T("Verificação da pasta ") + path : L.T("Verificação rápida do Defender");
                if (r == null)
                {
                    log.Err(L.T("Varredura não feita: ") + blocked);
                    SessionLog.Action(L.T("Segurança"), what + L.T(" não feita: ") + blocked, "err");
                }
                else if (r.Item1.Ok)
                {
                    string took = r.Item1.Took.TotalMinutes >= 1 ? Math.Round(r.Item1.Took.TotalMinutes, 1) + " min" : Math.Round(r.Item1.Took.TotalSeconds) + " s";
                    string res = type == "update" ? "" : r.Item2 > 0 ? " · " + r.Item2 + L.T(" ameaça(s) encontrada(s)") : L.T(" · nenhuma ameaça encontrada");
                    string text = what + res + L.T(" (duração ") + took + ")";
                    if (r.Item2 > 0) log.Err(text); else log.Ok(text);
                    SessionLog.Change(L.T("Segurança"), text);
                }
                else
                {
                    log.Err(what + L.T(" falhou: ") + r.Item1.Error);
                    SessionLog.Action(L.T("Segurança"), what + L.T(" falhou: ") + r.Item1.Error, "err");
                }
                SetBusy(false);
                Reload();
            }, () => SetBusy(false));
        }
    }}
