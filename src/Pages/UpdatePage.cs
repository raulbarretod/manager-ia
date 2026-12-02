using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace ManagerIA
{
    class UpdatePage : UserControl
    {
        readonly Section wuSec, drSec, edSec;
        readonly ListView wuList, drList;
        readonly TextBox crashBox;
        readonly Button wuCheck, wuInstall, drCheck, drFix, proBtn, rebootBtn;
        volatile bool updated; // alguma atualização foi instalada nesta sessão: libera o reiniciar
        readonly Label edText;
        readonly LogBox log;
        List<UpdateInfo> wuUpdates = new List<UpdateInfo>();
        bool busy;

        public UpdatePage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Atualizações"), out actions);
            rebootBtn = Ui.Btn(L.T("Reiniciar máquina"), "secondary"); rebootBtn.Enabled = false;
            // bloqueado: cinza; liberado (depois de uma atualização): vermelho
            rebootBtn.EnabledChanged += delegate
            {
                Ui.Style(rebootBtn, rebootBtn.Enabled ? "danger" : "secondary");
                if (!rebootBtn.Enabled) { rebootBtn.BackColor = Theme.Surface2; rebootBtn.ForeColor = Theme.Muted; rebootBtn.FlatAppearance.BorderColor = Theme.Line; }
            };
            rebootBtn.BackColor = Theme.Surface2; rebootBtn.ForeColor = Theme.Muted; rebootBtn.FlatAppearance.BorderColor = Theme.Line;
            new ToolTip().SetToolTip(rebootBtn, L.T("Fica disponível depois que alguma atualização for instalada."));
            actions.Controls.Add(rebootBtn);

            // Windows Update
            wuSec = new Section("Windows Update");
            wuCheck = Ui.Btn(L.T("Verificar atualizações"), "primary");
            wuInstall = Ui.Btn(L.T("Atualizar agora"), "primary"); wuInstall.Visible = false;
            wuCancel = Ui.Btn(L.T("Cancelar espera"), "secondary"); wuCancel.Visible = false;
            wuSec.Actions.Controls.Add(wuCancel); wuSec.Actions.Controls.Add(wuCheck); wuSec.Actions.Controls.Add(wuInstall);
            wuTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            wuTimer.Tick += delegate { wuSec.Pill.Set(L.T("Verificando… ") + Elapsed(DateTime.Now - wuStarted), Theme.Muted); };
            Disposed += delegate { wuTimer.Dispose(); };
            wuCancel.Click += delegate { CancelWU(); };
            wuList = Ui.List(new[] { L.T("Atualização"), L.T("Tamanho") }, new[] { 84, 16 }, false);
            wuSec.Body.Controls.Add(wuList);
            wuSec.Pill.Set(L.T("Não verificado"), Theme.Muted);

            // Drivers
            drSec = new Section("Drivers");
            drCheck = Ui.Btn(L.T("Verificar drivers"), "primary");
            drFix = Ui.Btn(L.T("Atualizar e corrigir selecionados"), "primary"); drFix.Visible = false;
            drList = Ui.List(new[] { L.T("Categoria"), L.T("Dispositivo"), L.T("Situação"), L.T("Versão") }, new[] { 14, 38, 28, 20 }, true);
            drSec.Actions.Controls.Add(Ui.CheckAllBtn(drList));
            drSec.Actions.Controls.Add(drCheck); drSec.Actions.Controls.Add(drFix);
            crashBox = new TextBox
            {
                Multiline = true, ReadOnly = true, Dock = DockStyle.Bottom, Height = Theme.S(84), BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface2, Font = Theme.Small, ScrollBars = ScrollBars.Vertical, Visible = false
            };
            var gap = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(8), BackColor = Theme.Surface };
            drSec.Body.Controls.Add(drList); drSec.Body.Controls.Add(gap); drSec.Body.Controls.Add(crashBox);
            drList.BringToFront();
            drSec.Pill.Set(L.T("Não verificado"), Theme.Muted);

            // Edição
            edSec = new Section(L.T("Edição do Windows"));
            proBtn = Ui.Btn(L.T("Atualizar para Windows Pro"), "primary"); proBtn.Visible = false;
            edSec.Actions.Controls.Add(proBtn);
            edText = Ui.Lbl(L.T("Lendo a edição do Windows…"), Theme.Body, Theme.Muted);
            edSec.Body.Controls.Add(edText);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(128)));
            table.Controls.Add(wuSec, 0, 0); table.Controls.Add(drSec, 0, 1); table.Controls.Add(edSec, 0, 2);

            log = new LogBox { Height = Theme.S(120), Area = L.T("Atualizações") };

            Controls.Add(table); Controls.Add(log); Controls.Add(header);
            table.BringToFront();

            wuCheck.Click += delegate { CheckWU(); };
            wuInstall.Click += delegate { InstallWU(); };
            drCheck.Click += delegate { CheckDrivers(); };
            drFix.Click += delegate { FixDrivers(); };
            proBtn.Click += delegate { UpgradePro(); };
            rebootBtn.Click += delegate
            {
                if (!updated || busy) return;
                if (MessageBox.Show(FindForm(), L.T("Reiniciar a máquina agora para concluir as atualizações?\n\nO relatório da sessão é salvo antes e a máquina reinicia em 30 segundos."),
                    L.T("Reiniciar máquina"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                rebootBtn.Enabled = false;
                Reboot.Schedule(log, L.T("atualização"));
            };
            ShowEdition();
        }

        void SetBusy(bool b)
        {
            busy = b;
            wuCheck.Enabled = !b; wuInstall.Enabled = !b; drCheck.Enabled = !b; drFix.Enabled = !b; proBtn.Enabled = !b; rebootBtn.Enabled = !b && updated;
            drList.Enabled = !b;
        }

        // ---------- Windows Update ----------

        readonly Button wuCancel;
        readonly System.Windows.Forms.Timer wuTimer;
        DateTime wuStarted;
        int wuRound;

        static string Elapsed(TimeSpan t) { return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        void EndWait() { wuTimer.Stop(); wuCancel.Visible = false; }

        // A busca do Windows não pode ser abortada com segurança: só a tela deixa de esperar por ela.
        void CancelWU()
        {
            wuRound++;
            EndWait();
            SetBusy(false);
            wuSec.Pill.Set(L.T("Espera cancelada"), Theme.Muted);
            log.Warn(L.T("A busca continua no Windows em segundo plano. Clique em Verificar atualizações para ver o resultado quando terminar."));
        }

        void CheckWU()
        {
            if (busy) return;
            SetBusy(true);
            wuSec.Pill.Set(L.T("Verificando…"), Theme.Muted);
            wuList.Items.Clear(); wuInstall.Visible = false;
            log.Line(L.T("Procurando atualizações no Windows Update. Pode levar alguns minutos…"));
            int round = ++wuRound;
            wuStarted = DateTime.Now; wuCancel.Visible = true; wuTimer.Start();
            Bg.Run(this, () => WinUpdate.Search("Software"), list =>
            {
                if (round != wuRound) return;
                EndWait();
                log.Line(L.T("Busca concluída em ") + Elapsed(DateTime.Now - wuStarted) + ".");
                wuUpdates = list;
                SessionLog.Clear("Windows Update");
                SessionLog.Set("Windows Update", L.T("Atualizações pendentes"), list.Count == 0 ? L.T("Nenhuma (Windows atualizado)") : string.Join("\n", list.ConvertAll(x => x.Title).ToArray()));
                if (list.Count == 0)
                {
                    wuSec.Pill.Set(L.T("Windows atualizado"), Theme.Ok);
                    var it = Ui.Item(L.T("Nenhuma atualização pendente. O Windows está atualizado."), "");
                    Ui.Tint(it, Theme.Ok);
                    wuList.Items.Add(it);
                    log.Ok(L.T("Windows atualizado."));
                }
                else
                {
                    wuSec.Pill.Set(list.Count + (list.Count > 1 ? L.T(" disponíveis") : L.T(" disponível")), Theme.Warn);
                    foreach (var u in list) wuList.Items.Add(Ui.Item(u.Title, u.Size > 0 ? Ui.Size(u.Size) : "—"));
                    wuInstall.Visible = true;
                    log.Warn(list.Count + L.T(" atualização(ões) encontrada(s)."));
                }
                SetBusy(false);
            }, () => { if (round != wuRound) return; EndWait(); SetBusy(false); wuSec.Pill.Set(L.T("Erro na verificação"), Theme.Danger); });
        }

        void InstallWU()
        {
            if (busy || wuUpdates.Count == 0) return;
            SetBusy(true);
            var list = new List<UpdateInfo>(wuUpdates);
            Bg.Run(this, () =>
            {
                bool reboot = false; int i = 0, ok = 0;
                foreach (var u in list)
                {
                    i++;
                    log.Line("[" + i + "/" + list.Count + L.T("] Baixando e instalando ") + u.Title + "…");
                    bool rb; string err;
                    if (WinUpdate.InstallOne(u, out rb, out err)) { ok++; reboot |= rb; updated = true; log.Ok(L.T("  ✓ Instalada")); SessionLog.Change("Windows Update", L.T("Atualização instalada: ") + u.Title); }
                    else log.Err(L.T("  ✗ Falhou: ") + err);
                }
                return Tuple.Create(ok, reboot);
            }, r =>
            {
                SetBusy(false);
                wuInstall.Visible = false;
                if (r.Item2) { log.Warn(L.T("Reinicie a máquina para concluir as atualizações.")); wuSec.Pill.Set(L.T("Reinício pendente"), Theme.Warn); }
                else wuSec.Pill.Set(r.Item1 + L.T(" instalada(s)"), Theme.Ok);
            }, () => SetBusy(false));
        }

        // ---------- Drivers ----------

        void CheckDrivers()
        {
            if (busy) return;
            SetBusy(true);
            drSec.Pill.Set(L.T("Verificando…"), Theme.Muted);
            drList.Items.Clear(); crashBox.Visible = false; drFix.Visible = false;
            log.Line(L.T("Procurando drivers no Windows Update e lendo os dispositivos e travamentos…"));
            Bg.Run(this, () =>
            {
                // dispositivos com erro, travamentos e versões instaladas são lidos enquanto o Windows Update busca
                var r = new DriverScan();
                var tProb = System.Threading.Tasks.Task.Factory.StartNew(() => Drivers.Problems(), System.Threading.Tasks.TaskCreationOptions.LongRunning);
                var tCrash = System.Threading.Tasks.Task.Factory.StartNew(() => Drivers.Crashes(30), System.Threading.Tasks.TaskCreationOptions.LongRunning);
                var tInst = System.Threading.Tasks.Task.Factory.StartNew(() => Drivers.InstalledVersions(), System.Threading.Tasks.TaskCreationOptions.LongRunning);
                try { r.Updates = WinUpdate.Search("Driver"); }
                catch (Exception ex) { r.UpdateError = ex.Message; }
                r.Problems = tProb.Result;
                r.Crashes = tCrash.Result;
                r.Installed = tInst.Result;
                return r;
            }, r =>
            {
                if (r.UpdateError != null) log.Err(L.T("Não foi possível consultar o Windows Update: ") + r.UpdateError);
                foreach (var u in r.Updates)
                {
                    string cur;
                    r.Installed.TryGetValue(u.DriverModel, out cur);
                    string ver = (string.IsNullOrEmpty(cur) ? "" : cur + " → ") + (u.NewVersion.Length > 0 ? u.NewVersion : "nova");
                    var it = Ui.Item(Drivers.Category(u.DriverClass), u.DriverModel.Length > 0 ? u.DriverModel : u.Title, L.T("Atualização disponível"), ver);
                    it.Tag = u; it.Checked = true; it.ToolTipText = u.Title;
                    it.SubItems[2].ForeColor = Theme.Warn;
                    drList.Items.Add(it);
                }
                foreach (var p in r.Problems)
                {
                    var it = Ui.Item(p.Category, p.Name, p.Message, "—");
                    it.Tag = p; it.Checked = true; it.ToolTipText = p.Message;
                    it.SubItems[2].ForeColor = Theme.Danger;
                    drList.Items.Add(it);
                }
                int pend = r.Updates.Count + r.Problems.Count;
                if (pend == 0)
                {
                    var it = Ui.Item("—", L.T("Nenhum driver desatualizado ou dispositivo com erro"), L.T("Em dia"), "");
                    Ui.Lock(it); it.SubItems[2].ForeColor = Theme.Ok;
                    drList.Items.Add(it);
                    drSec.Pill.Set(L.T("Drivers em dia"), Theme.Ok);
                    log.Ok(L.T("Drivers em dia."));
                }
                else
                {
                    drSec.Pill.Set(pend + L.T(" com problema"), Theme.Warn);
                    drFix.Visible = true;
                    log.Warn(pend + L.T(" item(ns) de driver para corrigir. Os itens com problema já vêm marcados."));
                }

                var sb = new StringBuilder();
                if (r.Crashes.Count == 0) sb.Append(L.T("Nenhum travamento ou tela azul registrado nos últimos 30 dias."));
                else
                {
                    sb.Append(L.T("Travamentos e telas azuis nos últimos 30 dias:"));
                    foreach (var c in r.Crashes) sb.Append("\r\n• " + c.When.ToString("dd/MM/yyyy HH:mm") + " – " + c.Text);
                }
                crashBox.Text = sb.ToString();
                SessionLog.Clear("Drivers");
                SessionLog.Set("Drivers", L.T("Atualizações de driver"), r.Updates.Count == 0 ? L.T("Nenhuma") : string.Join("\n", r.Updates.ConvertAll(x => x.Title).ToArray()));
                SessionLog.Set("Drivers", L.T("Dispositivos com erro"), r.Problems.Count == 0 ? L.T("Nenhum") : string.Join("\n", r.Problems.ConvertAll(x => x.Name + " – " + x.Message).ToArray()));
                SessionLog.Set("Drivers", L.T("Travamentos (30 dias)"), r.Crashes.Count == 0 ? L.T("Nenhum") : string.Join("\n", r.Crashes.ConvertAll(x => x.When.ToString("dd/MM/yyyy HH:mm") + " – " + x.Text).ToArray()));
                crashBox.ForeColor = r.Crashes.Count == 0 ? Theme.Ok : Theme.Fg;
                crashBox.Visible = true;
                SetBusy(false);
            }, () => { SetBusy(false); drSec.Pill.Set(L.T("Erro na verificação"), Theme.Danger); });
        }

        void FixDrivers()
        {
            if (busy) return;
            var ups = new List<UpdateInfo>();
            var probs = new List<DeviceProblem>();
            foreach (ListViewItem it in drList.Items)
            {
                if (!it.Checked) continue;
                if (it.Tag is UpdateInfo) ups.Add((UpdateInfo)it.Tag);
                else if (it.Tag is DeviceProblem) probs.Add((DeviceProblem)it.Tag);
            }
            if (ups.Count == 0 && probs.Count == 0) { log.Warn(L.T("Nada selecionado.")); return; }
            SetBusy(true);
            Bg.Run(this, () =>
            {
                bool reboot = false; int i = 0;
                foreach (var u in ups)
                {
                    i++;
                    log.Line("[" + i + "/" + ups.Count + L.T("] Instalando driver: ") + u.Title);
                    bool rb; string err;
                    if (WinUpdate.InstallOne(u, out rb, out err)) { reboot |= rb; updated = true; log.Ok(L.T("  ✓ Instalado")); SessionLog.Change("Drivers", L.T("Driver instalado: ") + u.Title); }
                    else log.Err(L.T("  ✗ Falhou: ") + err);
                }
                if (probs.Count > 0)
                {
                    if (UserContext.Get().Build >= 19041)
                    {
                        log.Line(L.T("Procurando drivers para os dispositivos com erro…"));
                        Shell.Run(Shell.Sys("pnputil.exe"), "/scan-devices", l => log.Line("  " + l));
                    }
                    else log.Warn(L.T("Para os dispositivos com erro, baixe o driver no site do fabricante."));
                }
                return reboot;
            }, rb =>
            {
                if (rb) log.Warn(L.T("Reinicie a máquina para concluir a instalação dos drivers."));
                SetBusy(false);
                log.Line(L.T("Verificando de novo…"));
                CheckDrivers();
            }, () => SetBusy(false));
        }

        // ---------- Edição ----------

        static bool IsPro(string ed)
        {
            ed = ed ?? "";
            return ed.StartsWith("Professional") || ed.StartsWith("Enterprise") || ed.StartsWith("Education")
                || ed.StartsWith("Server") || ed.StartsWith("IoTEnterprise") || ed == "Ultimate";
        }

        void ShowEdition()
        {
            Bg.Run(this, () => UserContext.Get(), c =>
            {
                SessionLog.Set("Windows", L.T("Edição"), c.WindowsName + " (" + c.EditionId + ")");
                if (IsPro(c.EditionId))
                {
                    edSec.Pill.Set(c.WindowsName, Theme.Ok);
                    edText.Text = L.T("O Windows já está na versão Pro (ou superior). Nada a fazer.");
                    proBtn.Visible = false;
                }
                else if (c.Build < 10240)
                {
                    edSec.Pill.Set(c.WindowsName, Theme.Warn);
                    edText.Text = L.T("A troca para Pro por este método só funciona no Windows 10 e 11.");
                    proBtn.Visible = false;
                }
                else
                {
                    edSec.Pill.Set(c.WindowsName, Theme.Warn);
                    edText.Text = L.T("Esta máquina não está com Windows Pro (edição ") + c.EditionId + L.T("). Você pode atualizar para Pro.");
                    proBtn.Visible = true;
                }
            }, null);
        }

        void UpgradePro()
        {
            if (busy) return;
            var r = MessageBox.Show(FindForm(),
                L.T("A máquina vai mudar para Windows Pro e precisará reiniciar no final.\nSalve os arquivos abertos antes de continuar.\n\nContinuar?"),
                L.T("Atualizar para Windows Pro"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            SetBusy(true);
            Bg.Run(this, () =>
            {
                log.Line(L.T("Verificando as edições disponíveis (DISM)…"));
                var outp = new StringBuilder();
                Shell.Run(Shell.Sys("dism.exe"), "/Online /Get-TargetEditions", l => { outp.AppendLine(l); log.Line("  " + l); });
                if (outp.ToString().IndexOf("Professional", StringComparison.OrdinalIgnoreCase) < 0)
                    log.Warn(L.T("  A edição Professional não apareceu na lista. Continuando mesmo assim."));
                log.Line(L.T("Ativando o serviço LicenseManager…"));
                Shell.Run(Shell.Sys("sc.exe"), "config LicenseManager start= auto", l => log.Line("  " + l));
                Shell.Run(Shell.Sys("net.exe"), "start LicenseManager", l => log.Line("  " + l));
                log.Line(L.T("Ativando o serviço Windows Update (wuauserv)…"));
                Shell.Run(Shell.Sys("sc.exe"), "config wuauserv start= auto", l => log.Line("  " + l));
                Shell.Run(Shell.Sys("net.exe"), "start wuauserv", l => log.Line("  " + l));
                log.Line(L.T("Aplicando a chave da edição Pro (changepk)…"));
                return Shell.Run(Shell.Sys("changepk.exe"), "/productkey VK7JG-NPHTM-C97JM-9MPGT-3V66T", l => log.Line("  " + l));
            }, code =>
            {
                log.Line(L.T("changepk finalizado (código ") + code + L.T("). O Windows conclui a troca e reinicia a máquina."));
                SessionLog.Change("Windows", L.T("Troca para Windows Pro aplicada (changepk, código ") + code + ")");
                updated = true;
                SetBusy(false);
            }, () => SetBusy(false));
        }
    }
}
