using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ManagerIA
{
    class InfoPage : UserControl
    {
        readonly TableLayoutPanel grid;
        readonly Button refresh;

        readonly bool onboarding;
        TextBox hostBox;
        Label hostStatus, entraStatus;
        Button hostBtn, entraBtn, entraRefresh;
        LogBox setupLog;
        string pendingName;

        public InfoPage() : this(false) { }

        public InfoPage(bool onboarding)
        {
            this.onboarding = onboarding;
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Informações da máquina"), out actions);
            refresh = Ui.Btn(L.T("Atualizar"), "secondary");
            refresh.Click += delegate { Reload(); };
            actions.Controls.Add(refresh);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, BackColor = Theme.Bg, Margin = Padding.Empty, Padding = Padding.Empty
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            scroll.Controls.Add(grid);
            if (onboarding) scroll.Controls.Add(BuildSetup()); // fica acima dos cartões (último Dock.Top adicionado vai para cima)

            Controls.Add(scroll); Controls.Add(header);
            scroll.BringToFront();
            Reload();
            if (onboarding) RefreshEntra();
        }

        // ---------- Onboarding: nome do computador e Microsoft Entra ID ----------

        Control BuildSetup()
        {
            var holder = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Bg, Padding = Padding.Empty };
            holder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var c = new Card(L.T("Configuração da máquina"));
            c.SetPill(L.T("Implantação"), Theme.Accent);

            var r1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Surface, Margin = new Padding(0, Theme.S(2), 0, 0) };
            var l1 = Ui.Lbl(L.T("Nome do computador"), Theme.Bold, Theme.Fg); l1.Width = Theme.S(170); l1.AutoSize = false; l1.Height = Theme.S(26); l1.TextAlign = ContentAlignment.MiddleLeft;
            hostBox = new TextBox { Width = Theme.S(220), Font = Theme.Body, MaxLength = 15, Text = Environment.MachineName, Margin = new Padding(0, Theme.S(2), 0, 0), CharacterCasing = CharacterCasing.Upper };
            hostBtn = Ui.Btn(L.T("Alterar nome"), "primary");
            r1.Controls.Add(l1); r1.Controls.Add(hostBox); r1.Controls.Add(hostBtn);
            c.AddRow(r1, true);
            hostStatus = Ui.Lbl(L.T("Até 15 caracteres: letras, números e hífen. Vale depois de reiniciar."), Theme.Small, Theme.Muted);
            hostStatus.Margin = new Padding(Theme.S(170), 0, 0, Theme.S(10));
            c.AddRow(hostStatus, true);

            var r2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Surface };
            var l2 = Ui.Lbl("Microsoft Entra ID", Theme.Bold, Theme.Fg); l2.Width = Theme.S(170); l2.AutoSize = false; l2.Height = Theme.S(26); l2.TextAlign = ContentAlignment.MiddleLeft;
            entraStatus = Ui.Lbl(L.T("Verificando…"), Theme.Body, Theme.Muted); entraStatus.Margin = new Padding(0, Theme.S(5), Theme.S(12), 0);
            entraBtn = Ui.Btn(L.T("Entrar no Entra ID"), "primary");
            entraRefresh = Ui.Btn(L.T("Atualizar situação"), "secondary");
            r2.Controls.Add(l2); r2.Controls.Add(entraStatus); r2.Controls.Add(entraBtn); r2.Controls.Add(entraRefresh);
            c.AddRow(r2, true);
            var note = Ui.Lbl(L.T("Abre a tela do Windows \"Acessar trabalho ou escola\". Clique em Conectar → \"Ingressar este dispositivo no Microsoft Entra ID\" e entre com a conta Microsoft 365 da empresa.\nSe trocou o nome do computador, reinicie antes para a máquina entrar no Entra ID já com o nome novo."), Theme.Small, Theme.Muted);
            note.Margin = new Padding(Theme.S(170), Theme.S(2), 0, Theme.S(6)); note.MaximumSize = new Size(Theme.S(760), 0);
            c.AddRow(note, true);

            setupLog = new LogBox { Dock = DockStyle.None, Height = Theme.S(70), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Area = L.T("Informações"), Visible = false };
            c.AddRow(setupLog, true);
            holder.Controls.Add(c, 0, 0);

            hostBtn.Click += delegate { Rename(); };
            entraBtn.Click += delegate
            {
                try
                {
                    System.Diagnostics.Process.Start("ms-settings:workplace");
                    Log(L.T("Tela \"Acessar trabalho ou escola\" aberta. Depois de entrar, clique em Atualizar situação."), false);
                }
                catch (Exception ex) { Log(L.T("Não foi possível abrir as Configurações: ") + ex.Message, true); }
            };
            entraRefresh.Click += delegate { RefreshEntra(); };
            return holder;
        }

        void Log(string text, bool err)
        {
            setupLog.Visible = true;
            if (err) setupLog.Err(text); else setupLog.Line(text);
        }

        void RefreshEntra()
        {
            entraStatus.Text = L.T("Verificando…"); entraStatus.ForeColor = Theme.Muted;
            Bg.Run(this, () =>
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Shell.Run(Shell.Sys("dsregcmd.exe"), "/status", l =>
                {
                    int i = l.IndexOf(" : ");
                    if (i > 0) { string k = l.Substring(0, i).Trim(); if (!d.ContainsKey(k)) d[k] = l.Substring(i + 3).Trim(); }
                });
                string reg = UserContext.TenantName();
                if (reg.Length > 0) d["TenantName"] = reg;
                return d;
            }, d =>
            {
                string joined, tenant, domain, domName;
                d.TryGetValue("AzureAdJoined", out joined); d.TryGetValue("TenantName", out tenant);
                d.TryGetValue("DomainJoined", out domain); d.TryGetValue("DomainName", out domName);
                if (joined == "YES")
                {
                    entraStatus.Text = L.T("Ingressada") + (string.IsNullOrEmpty(tenant) ? "" : L.T(" em ") + tenant);
                    entraStatus.ForeColor = Theme.Ok; entraBtn.Visible = false;
                    SessionLog.Set(L.T("Usuário"), "Microsoft Entra ID", L.T("Ingressada") + (string.IsNullOrEmpty(tenant) ? "" : L.T(" em ") + tenant));
                }
                else
                {
                    entraStatus.Text = L.T("Não ingressada") + (domain == "YES" ? L.T(" (está no domínio ") + domName + ")" : "");
                    entraStatus.ForeColor = Theme.Warn; entraBtn.Visible = true;
                }
            }, () => { entraStatus.Text = L.T("Não foi possível verificar"); });
        }

        void Rename()
        {
            string name = hostBox.Text.Trim().ToUpperInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Z0-9]([A-Z0-9-]{0,13}[A-Z0-9])?$") || System.Text.RegularExpressions.Regex.IsMatch(name, "^[0-9]+$"))
            { hostStatus.Text = L.T("Nome inválido: use até 15 letras, números e hífen (não pode ser só números nem começar/terminar com hífen)."); hostStatus.ForeColor = Theme.Danger; return; }
            string current = pendingName ?? Environment.MachineName;
            if (name.Equals(current, StringComparison.OrdinalIgnoreCase)) { hostStatus.Text = L.T("O computador já tem esse nome."); hostStatus.ForeColor = Theme.Muted; return; }
            var r = MessageBox.Show(FindForm(), L.T("Trocar o nome do computador de ") + current + L.T(" para ") + name + L.T("?\n\nO nome novo vale depois de reiniciar."), L.T("Alterar nome"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            hostBtn.Enabled = false;
            Bg.Run(this, () =>
            {
                foreach (var cs in Wmi.Query("SELECT * FROM Win32_ComputerSystem"))
                    return Convert.ToUInt32(cs.InvokeMethod("Rename", new object[] { name, null, null }));
                return 1u;
            }, code =>
            {
                hostBtn.Enabled = true;
                if (code == 0)
                {
                    hostStatus.Text = L.T("Nome alterado para ") + name + L.T(". Vale depois de reiniciar."); hostStatus.ForeColor = Theme.Ok;
                    Log(L.T("Nome do computador alterado de ") + current + L.T(" para ") + name + ".", false);
                    SessionLog.Change(L.T("Informações"), L.T("Nome do computador alterado de ") + current + L.T(" para ") + name + L.T(" (vale após reiniciar)"));
                    pendingName = name;
                    var rb = MessageBox.Show(FindForm(), L.T("Reiniciar agora para o nome novo valer?\n\nRecomendado antes de entrar no Microsoft Entra ID. O relatório da sessão será salvo em Downloads antes."),
                        L.T("Reiniciar"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (rb == DialogResult.Yes) Reboot.Schedule(setupLog, L.T("troca do nome do computador"));
                }
                else
                {
                    string why = code == 5 ? L.T(" (máquina em domínio: renomeie pelo Painel com uma conta do domínio)") : code == 1326 ? L.T(" (precisa de credencial do domínio)") : "";
                    hostStatus.Text = L.T("O Windows recusou a troca do nome (código ") + code + ")" + why + "."; hostStatus.ForeColor = Theme.Danger;
                    Log(L.T("Falha ao trocar o nome do computador (código ") + code + ")" + why, true);
                }
            }, () => hostBtn.Enabled = true);
        }

        void Reload()
        {
            refresh.Enabled = false;
            generation++;
            grid.SuspendLayout();
            grid.Controls.Clear(); grid.RowStyles.Clear(); grid.RowCount = 1;
            grid.Controls.Add(Ui.Lbl(L.T("Lendo informações da máquina…"), Theme.Body, Theme.Muted), 0, 0);
            grid.ResumeLayout();
            bool refreshAll = loadedOnce;
            loadedOnce = true;
            if (refreshAll) UserContext.Reset();
            int round = ++reloads;
            bool built = false;
            // o usuário é lido em cerca de 1 s e o hardware em 5 s: mostra cada parte assim que fica pronta
            Bg.Run(this, () => UserContext.Get(), u => { if (!built && round == reloads) ShowUserFirst(u); }, null);
            Bg.Run(this, () => Tuple.Create(UserContext.Get(), HardwareInfo.Get(refreshAll)),
                r => { if (round != reloads) return; built = true; Build(r.Item1, r.Item2); refresh.Enabled = true; },
                () => { refresh.Enabled = true; });
        }

        void ShowUserFirst(UserContext u)
        {
            grid.SuspendLayout();
            grid.Controls.Clear(); grid.RowStyles.Clear(); grid.RowCount = 2;
            for (int i = 0; i < 2; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var user = UserCard(u);
            user.ResumeLayout(false);
            grid.Controls.Add(user, 0, 0); grid.SetColumnSpan(user, 2);
            var wait = Ui.Lbl(L.T("Lendo o hardware…"), Theme.Body, Theme.Muted);
            wait.Margin = new Padding(Theme.S(8));
            grid.Controls.Add(wait, 0, 1); grid.SetColumnSpan(wait, 2);
            grid.ResumeLayout(true);
        }

        // O cartão volta com o layout suspenso: quem coloca na tela chama ResumeLayout.
        static Card UserCard(UserContext u)
        {
            var user = new Card(L.T("Usuário"));
            user.SuspendLayout();
            if (u.Email.Length > 0) user.SetPill(L.T("Conta Microsoft conectada"), Theme.Ok);
            else user.SetPill(L.T("Sem conta Microsoft no Windows"), Theme.Muted);
            user.KV(L.T("Usuário do Windows"), u.UserName);
            user.KV(L.T("Conta Microsoft"), u.Email.Length > 0 ? u.Email : L.T("Nenhuma"));
            if (u.OfficeEmails.Count > 0) user.KV(L.T("Contas no Microsoft 365 (Office)"), string.Join("\n", u.OfficeEmails.ToArray()));
            user.KV(L.T("Tipo de conta"), u.AccountType);
            if (u.Tenant.Length > 0) user.KV(L.T("Organização (Entra ID)"), u.Tenant);
            user.KV(L.T("Computador"), u.Machine);
            user.KV("Windows", u.WindowsName + (u.Build > 0 ? " (build " + u.Build + ")" : ""));
            return user;
        }

        void Build(UserContext u, HwInfo h)
        {
            grid.SuspendLayout();
            grid.Controls.Clear(); grid.RowStyles.Clear();
            grid.RowCount = 4;
            for (int i = 0; i < 4; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // os cartões são preenchidos com o layout suspenso e calculados uma vez só, no fim
            var cards = new List<Card>();
            Func<string, Card> card = title => { var x = new Card(title); x.SuspendLayout(); cards.Add(x); return x; };

            // Usuário
            var user = UserCard(u); cards.Add(user);
            grid.Controls.Add(user, 0, 0); grid.SetColumnSpan(user, 2);

            // CPU
            var cpu = card("CPU");
            if (h.CpuYear > 0) cpu.SetPill(L.T("Lançado em ~") + h.CpuYear, Theme.Muted);
            cpu.KV(L.T("Modelo"), h.CpuName);
            cpu.KV(L.T("Núcleos / threads"), h.CpuCores);
            cpu.KV(L.T("Frequência máxima"), h.CpuClock);
            cpu.KV(L.T("Ano de lançamento"), h.CpuYear > 0 ? h.CpuYear + L.T(" (estimado pela geração)") : L.T("Não identificado"));
            grid.Controls.Add(cpu, 0, 3);

            // Placa-mãe
            var board = card(L.T("Placa-mãe"));
            board.KV(L.T("Fabricante"), h.BoardMaker);
            board.KV(L.T("Modelo"), h.BoardModel);
            if (h.SystemModel.Length > 0) board.KV(L.T("Equipamento"), h.SystemModel);
            board.KV("BIOS", h.Bios);
            grid.Controls.Add(board, 1, 3);

            // Memória
            var ram = card(L.T("Memória RAM"));
            double pct = h.RamVisible > 0 ? (double)h.RamUsed / h.RamVisible : 0;
            bool hi = pct >= 0.8;
            ram.SetPill(Math.Round(pct * 100) + L.T("% em uso"), hi ? Theme.Warn : Theme.Ok);
            ram.KV("Total", Ui.Size(h.RamTotal));
            ram.KV(L.T("Em uso"), Ui.Size(h.RamUsed));
            ram.KV(L.T("Velocidade"), h.RamSpeed);
            ram.KV("Slots", h.SlotsText());
            ram.AddMeter(pct, hi);
            foreach (var m in h.Modules) ram.KV(m.Slot, m.Desc);
            int free = h.SlotsKnown ? h.SlotsTotal - h.SlotsUsed : 0;
            if (free > 0) ram.KV(L.T("Slots livres"), free.ToString());
            grid.Controls.Add(ram, 0, 4);

            // Armazenamento
            var disk = card(L.T("Armazenamento"));
            bool anyFull = false, anyBad = false;
            for (int i = 0; i < h.Disks.Count; i++)
            {
                var d = h.Disks[i];
                disk.KV(L.T("Disco ") + (i + 1), d.Model + (d.Kind.Length > 0 ? " (" + d.Kind + ")" : "") + " · " + Ui.Size(d.Size));
                var hh = d.Health;
                if (hh != null)
                {
                    anyBad |= hh.Problem;
                    // mesmos campos do CrystalDiskInfo
                    disk.KV(L.T("   Status de saúde"), hh.Status + (hh.Life >= 0 ? " " + hh.Life + "%" : "") + (hh.Notes.Count > 0 ? " (" + string.Join("; ", hh.Notes.ToArray()) + ")" : ""),
                        hh.Status == L.T("Ruim") ? Theme.Danger : hh.Problem ? Theme.Warn : hh.Status == L.T("Saudável") ? Theme.Ok : Theme.Fg);
                    if (hh.Temp >= 0) disk.KV(L.T("   Temperatura"), hh.Temp + " °C" + (hh.TempMax > 0 ? L.T(" (máxima registrada ") + hh.TempMax + " °C)" : ""), hh.Temp >= 70 ? Theme.Danger : Theme.Fg);
                    if (hh.Firmware.Length > 0) disk.KV("   Firmware", hh.Firmware);
                    if (hh.Serial.Length > 0) disk.KV(L.T("   Número de série"), hh.Serial);
                    if (hh.Interface.Length > 0) disk.KV("   Interface", hh.Interface);
                    if (hh.Transfer.Length > 0) disk.KV(L.T("   Modo de transferência"), hh.Transfer);
                    if (hh.Standard.Length > 0) disk.KV(L.T("   Padrão"), hh.Standard);
                    if (hh.Features.Length > 0) disk.KV(L.T("   Recursos suportados"), hh.Features);
                    if (hh.ReadGB >= 0) disk.KV(L.T("   Total lido (host)"), Ui.Num((long)Math.Round(hh.ReadGB)) + " GB");
                    if (hh.WrittenGB >= 0) disk.KV(L.T("   Total gravado (host)"), Ui.Num((long)Math.Round(hh.WrittenGB)) + " GB");
                    if (hh.Rotation.Length > 0) disk.KV(L.T("   Rotação"), hh.Rotation);
                    if (hh.Cycles >= 0) disk.KV(L.T("   Nº de vezes ligado"), Ui.Num(hh.Cycles) + L.T(" vezes"));
                    if (hh.Hours >= 0) disk.KV(L.T("   Nº de horas ligado"), Ui.Num(hh.Hours) + L.T(" horas (") + Ui.Num(hh.Hours / 24) + L.T(" dias)"));
                    if (hh.UnsafeShutdowns >= 0) disk.KV(L.T("   Desligamentos inesperados"), Ui.Num(hh.UnsafeShutdowns));
                    if (hh.MediaErrors >= 0) disk.KV(L.T("   Erros de mídia"), Ui.Num(hh.MediaErrors), hh.MediaErrors > 0 ? Theme.Danger : Theme.Fg);
                    if (!hh.FromNvme && (hh.ReadErr >= 0 || hh.WriteErr >= 0)) disk.KV(L.T("   Erros de leitura / gravação"), (hh.ReadErr >= 0 ? Ui.Num(hh.ReadErr) : "—") + " / " + (hh.WriteErr >= 0 ? Ui.Num(hh.WriteErr) : "—"));
                    if (!hh.FromNvme && hh.Interface == "NVM Express") disk.Note(L.T("   Abra o Manager IA como administrador para ler o SMART completo do SSD."));
                }
                foreach (var v in d.Volumes)
                {
                    double used = v.Size > 0 ? 1 - (double)v.Free / v.Size : 0;
                    bool full = used >= 0.9; anyFull |= full;
                    disk.KV("   " + v.Letter + (v.Label.Length > 0 ? " " + v.Label : ""), Ui.Size(v.Free) + L.T(" livres de ") + Ui.Size(v.Size));
                    disk.AddMeter(used, full);
                }
            }
            if (h.Disks.Count == 0) disk.Note(L.T("Nenhum disco encontrado."));
            if (anyBad) disk.SetPill(L.T("Disco com problema"), Theme.Danger);
            else if (anyFull) disk.SetPill(L.T("Disco quase cheio"), Theme.Warn);
            else if (h.Disks.Count > 0) disk.SetPill(L.T("Saúde boa"), Theme.Ok);
            grid.Controls.Add(disk, 1, 4);

            if (!onboarding) { score = null; ShowScore(); }
            // Recomendações: primeiro com o uso da CPU medido por alguns segundos, depois com o tamanho do Windows
            ShowAdvice(new List<Advice> { new Advice { Level = 0, Text = L.T("Analisando o uso da CPU, da memória e do disco…") } }, true);
            foreach (var x in cards) x.ResumeLayout(false);
            grid.ResumeLayout(true);
            SessionLog.RecordMachine(u, h);

            int gen = ++generation;
            Bg.Run(this, () =>
            {
                // nota da máquina (só no Verification): segurança e última atualização são lidas ao mesmo tempo que a medição da CPU
                System.Threading.Tasks.Task<List<SecCheck>> tSec = null; System.Threading.Tasks.Task<DateTime> tLast = null; System.Threading.Tasks.Task<StabReport> tStab = null;
                if (!onboarding)
                {
                    tSec = System.Threading.Tasks.Task.Factory.StartNew(() => { try { return SecurityInfo.Run(); } catch { return (List<SecCheck>)null; } }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                    tLast = System.Threading.Tasks.Task.Factory.StartNew(() => WinUpdate.LastInstall(), System.Threading.Tasks.TaskCreationOptions.LongRunning);
                    tStab = System.Threading.Tasks.Task.Factory.StartNew(() => { try { return Stability.Get(false); } catch { return (StabReport)null; } }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                }
                double cpuAvg = Advisor.SampleCpu();
                var bat = Sensors.Battery();
                return Tuple.Create(cpuAvg, bat, tSec == null ? null : tSec.Result, tLast == null ? DateTime.MinValue : tLast.Result, tStab == null ? null : tStab.Result);
            }, r =>
            {
                if (gen != generation) return;
                if (!onboarding)
                {
                    int total;
                    score = MachineScore.Compute(h, r.Item1, r.Item2, u, r.Item3, r.Item4, out total);
                    scoreTotal = total;
                    SessionLog.Clear(L.T("Nota da máquina"));
                    SessionLog.Set(L.T("Nota da máquina"), L.T("Nota"), total + "/100 (" + MachineScore.Grade(total) + ")");
                    foreach (var p in score) SessionLog.Set(L.T("Nota da máquina"), p.Name, (p.Max > 0 ? p.Points + "/" + p.Max : p.Points.ToString()) + " · " + p.Note);
                    ShowScore();
                }
                var first = Advisor.Analyze(h, r.Item1, r.Item2, WindowsSize.Value);
                // Recomendações = só hardware. Os travamentos ficam na aba Travamentos; aqui só vão para o relatório da sessão.
                if (r.Item5 != null) Stability.Record(r.Item5);
                ShowAdvice(first, false);
                SessionLog.SetAttention(first);
                // O tamanho da pasta do Windows não é mais medido automaticamente: percorrer o C:\Windows inteiro
                // ocupava um núcleo por cerca de um minuto e, em prioridade baixa, travava a tela durante a coleta de memória.
            }, null);
        }

        List<ScorePart> score;
        int scoreTotal = -1;

        int generation, reloads;
        bool loadedOnce;

        // Nota da máquina: cartão próprio, só com o gráfico (anel com a nota + barras de cada parte).
        void ShowScore()
        {
            var old = grid.GetControlFromPosition(0, 1);
            var c = new Card(L.T("Nota da máquina"));
            if (score == null || scoreTotal < 0)
            {
                c.SetPill(L.T("Analisando…"), Theme.Muted);
                c.Note(L.T("Calculando a nota da máquina…"));
            }
            else
            {
                c.SetPill(scoreTotal + "/100 · " + MachineScore.Grade(scoreTotal), MachineScore.Color(scoreTotal));
                var chart = new ScoreChart(scoreTotal, score) { Dock = DockStyle.Fill, Height = Theme.S(176), Margin = new Padding(0, Theme.S(6), 0, Theme.S(2)) };
                c.AddRow(chart, true);
            }
            grid.SuspendLayout();
            if (old != null) { grid.Controls.Remove(old); old.Dispose(); }
            grid.Controls.Add(c, 0, 1); grid.SetColumnSpan(c, 2);
            grid.ResumeLayout();
        }

        // Peça compatível com esta máquina: links de compra do catálogo de afiliados, abertos no navegador do usuário.
        static void AddShop(Card c, ShopItem it)
        {
            var title = Ui.Lbl(L.T("Link de compras para melhorias que resolvem os problemas encontrados"), Theme.Body, Theme.Fg);
            title.Margin = new Padding(Theme.S(18), Theme.S(2), 0, 0);
            c.AddRow(title, true);
            var note = Ui.Lbl(L.T("Compatível com esta máquina: ") + it.Label + L.T(" · links de afiliado do Mercado Livre"), Theme.Small, Theme.Muted);
            note.Margin = new Padding(Theme.S(18), 0, 0, Theme.S(4));
            c.AddRow(note, true);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Surface, MaximumSize = new System.Drawing.Size(Theme.S(1100), 0), Margin = new Padding(Theme.S(10), 0, 0, Theme.S(8)) };
            for (int i = 0; i < it.Options.Count; i++)
            {
                var o = it.Options[i];
                var b = Ui.Btn(o.Name, "secondary");
                b.Margin = new Padding(Theme.S(8), 0, 0, Theme.S(4));
                string url = o.Url;
                b.Click += (s, e) => Shop.Open(url);
                row.Controls.Add(b);
            }
            c.AddRow(row, true);
        }

        void ShowAdvice(List<Advice> list, bool loading)
        {
            var old = grid.GetControlFromPosition(0, 2);
            var c = new Card(L.T("Recomendações"));
            int crit = 0, warn = 0;
            var shown = new HashSet<string> { "" };
            foreach (var a in list)
            {
                if (a.Level == 2) crit++; else if (a.Level == 1) warn++;
                string prefix = loading ? "" : a.Level == 2 ? L.T("●  Crítico · ") : a.Level == 1 ? L.T("●  Atenção · ") : "●  OK · ";
                var l = Ui.Lbl(prefix + (a.Area.Length > 0 ? a.Area + ": " : "") + a.Text, Theme.Body,
                    loading ? Theme.Muted : a.Level == 2 ? Theme.Danger : a.Level == 1 ? Theme.Warn : Theme.Ok);
                l.MaximumSize = new System.Drawing.Size(Theme.S(1100), 0);
                l.Margin = new Padding(0, Theme.S(3), 0, Theme.S(3));
                c.AddRow(l, true);
                if (!loading && a.Level > 0 && !shown.Contains(a.Shop ?? ""))
                {
                    var it = Shop.Get(a.Shop);
                    if (it != null) { shown.Add(a.Shop); AddShop(c, it); }
                }
            }
            if (loading) c.SetPill(L.T("Analisando…"), Theme.Muted);
            else if (crit > 0) c.SetPill(crit + L.T(" crítica(s)") + (warn > 0 ? " · " + warn + L.T(" de atenção") : ""), Theme.Danger);
            else if (warn > 0) c.SetPill(warn + L.T(" de atenção"), Theme.Warn);
            else c.SetPill(L.T("Tudo certo"), Theme.Ok);
            grid.SuspendLayout();
            if (old != null) { grid.Controls.Remove(old); old.Dispose(); }
            grid.Controls.Add(c, 0, 2); grid.SetColumnSpan(c, 2);
            grid.ResumeLayout();
        }
    }

    // Gráfico da nota: anel de 0 a 100 à esquerda, barras das partes à direita.
    class ScoreChart : Control
    {
        readonly int total;
        readonly List<ScorePart> parts;
        public ScoreChart(int total, List<ScorePart> parts)
        {
            this.total = total; this.parts = parts;
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        static System.Drawing.Color PartColor(ScorePart p)
        {
            if (p.Max <= 0) return Theme.Warn;
            return p.Points >= p.Max * 0.75 ? Theme.Ok : p.Points >= p.Max * 0.5 ? Theme.Warn : Theme.Danger;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var col = MachineScore.Color(total);

            // anel
            int d = Math.Min(Height - Theme.S(8), Theme.S(160)), th = Theme.S(16);
            var ring = new System.Drawing.Rectangle(Theme.S(4) + th / 2, (Height - d) / 2 + th / 2, d - th, d - th);
            using (var bg = new System.Drawing.Pen(Theme.Line, th)) g.DrawArc(bg, ring, 135, 270);
            using (var fg = new System.Drawing.Pen(col, th) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                if (total > 0) g.DrawArc(fg, ring, 135, 270f * Math.Min(100, total) / 100f);
            using (var big = new System.Drawing.Font("Segoe UI Semibold", 28f))
            using (var b = new System.Drawing.SolidBrush(col))
            using (var m = new System.Drawing.SolidBrush(Theme.Muted))
            {
                var sf = new System.Drawing.StringFormat { Alignment = System.Drawing.StringAlignment.Center, LineAlignment = System.Drawing.StringAlignment.Center };
                var mid = new System.Drawing.RectangleF(ring.X, ring.Y - Theme.S(8), ring.Width, ring.Height);
                g.DrawString(total.ToString(), big, b, mid, sf);
                var low = new System.Drawing.RectangleF(ring.X, ring.Y + ring.Height / 2f + Theme.S(16), ring.Width, Theme.S(22));
                g.DrawString("/100 · " + MachineScore.Grade(total), Theme.Body, m, low, sf);
            }

            // barras das partes
            if (parts == null || parts.Count == 0) return;
            int x0 = d + Theme.S(36), labelW = Theme.S(130), valW = Theme.S(60);
            int barX = x0 + labelW, barW = Math.Max(Theme.S(60), Width - barX - valW - Theme.S(10));
            int rowH = Math.Min(Theme.S(28), (Height - Theme.S(8)) / parts.Count);
            int y = (Height - rowH * parts.Count) / 2;
            using (var mu = new System.Drawing.SolidBrush(Theme.Muted))
            using (var fgb = new System.Drawing.SolidBrush(Theme.Fg))
            using (var track = new System.Drawing.SolidBrush(Theme.Surface2))
            {
                var vf = new System.Drawing.StringFormat { LineAlignment = System.Drawing.StringAlignment.Center, Trimming = System.Drawing.StringTrimming.EllipsisCharacter, FormatFlags = System.Drawing.StringFormatFlags.NoWrap };
                foreach (var p in parts)
                {
                    var c = PartColor(p);
                    g.DrawString(p.Name, Theme.Body, mu, new System.Drawing.RectangleF(x0, y, labelW - Theme.S(8), rowH), vf);
                    int bh = Theme.S(10), by = y + (rowH - bh) / 2;
                    string val;
                    if (p.Max > 0)
                    {
                        g.FillRectangle(track, barX, by, barW, bh);
                        using (var cb = new System.Drawing.SolidBrush(c))
                            g.FillRectangle(cb, barX, by, (int)Math.Round(barW * Math.Max(0, Math.Min(1.0, (double)p.Points / p.Max))), bh);
                        val = p.Points + "/" + p.Max;
                    }
                    else val = p.Points.ToString();
                    using (var cb = new System.Drawing.SolidBrush(p.Max > 0 ? Theme.Fg : c))
                        g.DrawString(val, Theme.Bold, cb, new System.Drawing.RectangleF(barX + barW + Theme.S(8), y, valW, rowH), vf);
                    y += rowH;
                }
            }
        }
    }
}