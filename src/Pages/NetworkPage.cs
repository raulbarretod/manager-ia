using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ManagerIA
{
    class NetworkPage : UserControl
    {
        readonly TableLayoutPanel cards;
        readonly ListView tests, services, devList;
        readonly Section devSec;
        readonly Button scanBtn;
        volatile bool scanStop;
        readonly Button runBtn, refreshBtn, customBtn;
        readonly TextBox hostBox, portBox;
        readonly LogBox log;
        List<AdapterInfo> adapters = new List<AdapterInfo>();
        PublicInfo pub;
        readonly List<NetResult> allResults = new List<NetResult>();
        bool busy;

        public NetworkPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Rede"), out actions);
            refreshBtn = Ui.Btn(L.T("Atualizar conexão"), "secondary");
            runBtn = Ui.Btn(L.T("Executar testes"), "primary");
            actions.Controls.Add(refreshBtn); actions.Controls.Add(runBtn);

            cards = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Theme.S(6)) };

            var testSec = new Section(L.T("Testes de conexão"));
            tests = Ui.List(new[] { L.T("Teste"), L.T("Resultado"), L.T("Detalhe") }, new[] { 30, 22, 48 }, false);
            testSec.Body.Controls.Add(tests);
            testSec.Pill.Set(L.T("Não executado"), Theme.Muted);
            testSec.Margin = new Padding(0, 0, Theme.S(6), 0);

            var svcSec = new Section(L.T("Serviços usados pela Manager IA"));
            services = Ui.List(new[] { L.T("Serviço"), L.T("Resultado"), L.T("Endereço") }, new[] { 38, 30, 32 }, false);
            var custom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, BackColor = Theme.Surface, Padding = new Padding(0, Theme.S(8), 0, 0) };
            var cl = Ui.Lbl(L.T("Testar endereço:"), Theme.Body, Theme.Muted); cl.Margin = new Padding(0, Theme.S(6), Theme.S(6), 0);
            hostBox = new TextBox { Width = Theme.S(180), Font = Theme.Body, Margin = new Padding(0, Theme.S(3), Theme.S(4), 0) };
            var pl = Ui.Lbl(L.T("porta"), Theme.Body, Theme.Muted); pl.Margin = new Padding(0, Theme.S(6), Theme.S(4), 0);
            portBox = new TextBox { Width = Theme.S(60), Font = Theme.Body, Text = "443", Margin = new Padding(0, Theme.S(3), 0, 0) };
            customBtn = Ui.Btn(L.T("Testar"), "secondary");
            custom.Controls.Add(cl); custom.Controls.Add(hostBox); custom.Controls.Add(pl); custom.Controls.Add(portBox); custom.Controls.Add(customBtn);
            svcSec.Body.Controls.Add(services); svcSec.Body.Controls.Add(custom); services.BringToFront();
            svcSec.Pill.Set(L.T("Não executado"), Theme.Muted);
            svcSec.Margin = new Padding(Theme.S(6), 0, 0, 0);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            split.Controls.Add(testSec, 0, 0); split.Controls.Add(svcSec, 1, 0);

            // Equipamentos da mesma rede (varredura)
            devSec = new Section(L.T("Equipamentos na rede"));
            scanBtn = Ui.Btn(L.T("Varrer rede"), "primary");
            devSec.Actions.Controls.Add(scanBtn);
            devList = Ui.List(new[] { "IP", L.T("Nome"), "MAC", L.T("Tipo provável"), L.T("Portas abertas"), L.T("Resposta") }, new[] { 13, 22, 16, 23, 14, 12 }, false);
            devSec.Body.Controls.Add(devList);
            devSec.Pill.Set(L.T("Não executado"), Theme.Muted);
            devSec.Margin = new Padding(0, Theme.S(8), 0, 0);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            body.Controls.Add(cards, 0, 0); body.Controls.Add(split, 0, 1); body.Controls.Add(devSec, 0, 2);
            // a aba ficou alta: com a janela pequena, rola em vez de espremer as listas
            body.Dock = DockStyle.Top;
            AutoScroll = true;
            Resize += delegate { FitBody(body); };

            log = new LogBox { Height = Theme.S(64), Area = L.T("Rede") };
            Controls.Add(body); Controls.Add(Ui.Spacer(8)); Controls.Add(log); Controls.Add(header);
            body.BringToFront();

            refreshBtn.Click += delegate { LoadConnection(); };
            runBtn.Click += delegate { RunAll(); };
            customBtn.Click += delegate { Custom(); };
            scanBtn.Click += delegate { ScanLan(); };
            Disposed += delegate { scanStop = true; };
            LoadConnection();
        }

        void SetBusy(bool b) { busy = b; runBtn.Enabled = !b; refreshBtn.Enabled = !b; customBtn.Enabled = !b; scanBtn.Enabled = !b; }

        void FitBody(Control body)
        {
            int other = 0;
            foreach (Control c in Controls) if (c != body && c.Visible && (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom)) other += c.Height;
            body.Height = Math.Max(Theme.S(860), ClientSize.Height - other);
        }

        // ---------- 4. equipamentos na rede ----------

        void ScanLan()
        {
            if (busy) return;
            var target = LanScan.FindTarget();
            if (target == null) { log.Warn(L.T("Nenhuma rede local com gateway encontrada para varrer.")); return; }
            SetBusy(true);
            devList.Items.Clear();
            devSec.Pill.Set(L.T("Varrendo…"), Theme.Muted);
            log.Line(L.T("Varrendo a rede ") + target.Range + " (" + target.Adapter + ")" + (target.Limited ? L.T(" · rede grande: só a faixa /24 desta máquina") : "") + "…");
            Bg.Run(this, () => LanScan.Scan(target, (n, total) => Ui.OnUi(this, () => devSec.Pill.Set(L.T("Varrendo… ") + n + "/" + total, Theme.Muted)), () => scanStop,
                d => Ui.OnUi(this, () => devList.Items.Add(Ui.Item(d.Ip.ToString(), L.T("identificando…"), d.Mac.Length > 0 ? d.Mac : "—", "—", "—", d.Self ? L.T("esta máquina") : d.Ms >= 0 ? d.Ms + " ms" : L.T("só ARP (bloqueia ping)"))))), list =>
            {
                devList.BeginUpdate();
                devList.Items.Clear();
                foreach (var d in list)
                {
                    var it = Ui.Item(d.Ip.ToString(), d.Name.Length > 0 ? d.Name : "—", d.Mac.Length > 0 ? d.Mac : "—", d.Kind, d.Ports.Length > 0 ? d.Ports : "—",
                        d.Self ? L.T("esta máquina") : d.Ms >= 0 ? d.Ms + " ms" : L.T("só ARP (bloqueia ping)"));
                    if (d.Self || d.Gateway) it.Font = Theme.Bold;
                    devList.Items.Add(it);
                }
                devList.EndUpdate();
                devSec.Pill.Set(list.Count + L.T(" equipamento(s) em ") + target.Range, Theme.Ok);
                log.Ok(L.T("Varredura concluída: ") + list.Count + L.T(" equipamento(s) encontrado(s)."));
                var kinds = list.GroupBy(d => d.Kind).OrderByDescending(g => g.Count()).Select(g => g.Count() + " × " + g.Key).ToArray();
                SessionLog.Set(L.T("Rede"), L.T("Equipamentos na rede"), list.Count + L.T(" em ") + target.Range + (kinds.Length > 0 ? " · " + string.Join(", ", kinds) : ""));
                SetBusy(false);
            }, () => { SetBusy(false); devSec.Pill.Set(L.T("Erro na varredura"), Theme.Danger); });
        }

        // ---------- 1. conexão ----------

        void LoadConnection()
        {
            SetBusy(true);
            cards.Controls.Clear(); cards.ColumnStyles.Clear(); cards.ColumnCount = 1;
            cards.Controls.Add(Ui.Lbl(L.T("Lendo a conexão…"), Theme.Body, Theme.Muted), 0, 0);
            Bg.Run(this, () => Tuple.Create(NetTools.Adapters(), NetTools.Public()), r =>
            {
                adapters = r.Item1; pub = r.Item2;
                BuildCards();
                SetBusy(false);
            }, () => SetBusy(false));
        }

        void BuildCards()
        {
            cards.SuspendLayout();
            cards.Controls.Clear(); cards.ColumnStyles.Clear();
            var list = new List<Card>();
            foreach (var a in adapters.Take(2))
            {
                var c = new Card(a.Name);
                if (a.Wifi && a.SignalPct >= 0) c.SetPill(L.T("Wi-Fi · sinal ") + a.Signal, a.SignalPct >= 60 ? Theme.Ok : a.SignalPct >= 40 ? Theme.Warn : Theme.Danger);
                else c.SetPill(a.Type, a.Vpn ? Theme.Accent : Theme.Ok);
                c.KV(L.T("Tipo"), a.Type + (a.Speed.Length > 0 ? " · " + a.Speed : ""));
                if (a.Wifi)
                {
                    if (a.Ssid.Length > 0) c.KV(L.T("Rede Wi-Fi"), a.Ssid);
                    var w = new List<string>();
                    if (a.Band.Length > 0) w.Add(a.Band);
                    if (a.Channel.Length > 0) w.Add(L.T("canal ") + a.Channel);
                    if (a.Radio.Length > 0) w.Add(a.Radio);
                    if (w.Count > 0) c.KV(L.T("Faixa / padrão"), string.Join(" · ", w.ToArray()));
                    if (a.Rate.Length > 0) c.KV(L.T("Taxa de recepção"), a.Rate);
                    if (a.WifiNote.Length > 0) c.Note(a.WifiNote);
                }
                c.KV(L.T("IP / máscara"), a.Address);
                c.KV("Gateway", a.Gateway.Length > 0 ? a.Gateway : L.T("Nenhum"));
                c.KV("DNS", a.Dns);
                c.KV(L.T("Endereço"), a.Mode);
                c.KV("MAC", a.Mac);
                list.Add(c);
                SessionLog.Set(L.T("Rede"), a.Name, a.Type + (a.Speed.Length > 0 ? " " + a.Speed : "") + (a.Ssid.Length > 0 ? " · " + a.Ssid : "") + (a.Signal.Length > 0 ? L.T(" (sinal ") + a.Signal + ")" : "")
                    + " · IP " + a.Address + " · gateway " + a.Gateway + " · DNS " + a.Dns + " · " + a.Mode);
            }
            var net = new Card("Internet");
            if (pub == null || pub.Error.Length > 0) { net.SetPill(L.T("Sem acesso"), Theme.Danger); net.Note(L.T("Não foi possível consultar o IP público") + (pub != null ? ": " + pub.Error : "")); }
            else
            {
                net.SetPill(L.T("Conectada"), Theme.Ok);
                net.KV(L.T("IP público"), pub.Ip);
                net.KV(L.T("Provedor"), pub.Isp);
                if (pub.Place.Length > 0) net.KV(L.T("Local aproximado"), pub.Place);
                SessionLog.Set(L.T("Rede"), "Internet", L.T("IP público ") + pub.Ip + L.T(" · provedor ") + pub.Isp);
            }
            list.Add(net);
            if (adapters.Count == 0) { var none = new Card(L.T("Conexão")); none.SetPill(L.T("Sem rede"), Theme.Danger); none.Note(L.T("Nenhum adaptador de rede conectado.")); list.Insert(0, none); }
            cards.ColumnCount = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / list.Count));
                cards.Controls.Add(list[i], i, 0);
            }
            cards.ResumeLayout();
        }

        // ---------- 2 e 3. testes ----------

        static void AddRows(ListView lv, IEnumerable<NetResult> rows, bool addrSecond)
        {
            foreach (var x in rows)
            {
                var it = addrSecond ? Ui.Item(x.Test, x.Result, x.Address) : Ui.Item(x.Test, x.Result, x.Detail);
                it.ToolTipText = (x.Detail.Length > 0 ? x.Detail : x.Result) + (x.Address.Length > 0 ? "\n" + x.Address : "");
                it.SubItems[1].ForeColor = x.Level == 0 ? Theme.Ok : x.Level == 1 ? Theme.Warn : x.Level == 2 ? Theme.Danger : Theme.Muted;
                if (x.Test == L.T("Diagnóstico")) it.Font = Theme.Bold;
                lv.Items.Add(it);
            }
        }

        void RunAll()
        {
            if (busy) return;
            SetBusy(true);
            tests.Items.Clear(); services.Items.Clear(); allResults.Clear();
            var testSec = (Section)tests.Parent.Parent; var svcSec = (Section)services.Parent.Parent;
            testSec.Pill.Set(L.T("Executando…"), Theme.Muted); svcSec.Pill.Set(L.T("Executando…"), Theme.Muted);
            log.Clear();
            var main = adapters.FirstOrDefault(a => a.Gateways.Count > 0 && !a.Vpn) ?? adapters.FirstOrDefault();
            Action<List<NetResult>, ListView, bool> add = (rows, lv, second) => Ui.OnUi(this, () => { allResults.AddRange(rows); AddRows(lv, rows, second); });
            Bg.Run(this, () =>
            {
                // tudo que não mede velocidade roda ao mesmo tempo; o teste de velocidade fica sozinho no fim
                log.Line(L.T("Ping em cadeia, serviços, DNS, rota e qualidade (ao mesmo tempo, cerca de 5 s)…"));
                Func<Func<List<NetResult>>, System.Threading.Tasks.Task<List<NetResult>>> go = fn => System.Threading.Tasks.Task.Factory.StartNew(fn, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                var tChain = go(() => NetTools.Chain(main));
                var tSvc = go(() => NetTools.Services(adapters));
                var tQual = go(() => NetTools.Quality(main));
                var tDns = go(() => NetTools.DnsSpeed(main));
                var tRoute = go(() => new List<NetResult> { NetTools.Route("8.8.8.8", log) });
                add(tChain.Result, tests, false);
                add(tSvc.Result, services, true);
                add(tDns.Result, tests, false);
                add(tRoute.Result, tests, false);
                add(tQual.Result, tests, false);
                add(NetTools.SpeedTest(log), tests, false);
                return true;
            }, ok =>
            {
                SetBusy(false);
                Summarize(testSec, svcSec);
                log.Ok(L.T("Testes concluídos."));
            }, () => SetBusy(false));
        }

        void Summarize(Section testSec, Section svcSec)
        {
            Func<ListView, int> bad = lv => lv.Items.Cast<ListViewItem>().Count(i => i.SubItems[1].ForeColor == Theme.Danger);
            Func<ListView, int> warn = lv => lv.Items.Cast<ListViewItem>().Count(i => i.SubItems[1].ForeColor == Theme.Warn);
            int tb = bad(tests), tw = warn(tests), sb = bad(services), sw = warn(services);
            testSec.Pill.Set(tb > 0 ? tb + L.T(" com falha") : tw > 0 ? tw + L.T(" de atenção") : L.T("Tudo certo"), tb > 0 ? Theme.Danger : tw > 0 ? Theme.Warn : Theme.Ok);
            svcSec.Pill.Set(sb > 0 ? sb + L.T(" bloqueado(s)") : sw > 0 ? sw + L.T(" de atenção") : L.T("Tudo liberado"), sb > 0 ? Theme.Danger : sw > 0 ? Theme.Warn : Theme.Ok);

            // relatório: velocidade e qualidade nas especificações; falhas e alertas nos pontos de atenção
            foreach (var x in allResults.Where(x => x.Test.StartsWith(L.T("Velocidade")) || x.Test.StartsWith(L.T("Qualidade")) || x.Test == L.T("Diagnóstico")))
                SessionLog.Set(L.T("Rede"), x.Test, x.Result + (x.Detail.Length > 0 ? " · " + x.Detail : ""));
            SessionLog.SetAttention(L.T("Rede"), allResults.Where(x => x.Level == 1 || x.Level == 2)
                .Select(x => new Advice { Area = L.T("Rede"), Level = x.Level == 2 ? 2 : 1, Text = x.Test + ": " + x.Result + (x.Detail.Length > 0 ? " (" + x.Detail + ")" : "") }).ToList());
        }

        void Custom()
        {
            string host = hostBox.Text.Trim();
            int port;
            if (host.Length == 0 || !int.TryParse(portBox.Text.Trim(), out port) || port < 1 || port > 65535) { log.Warn(L.T("Digite um endereço e uma porta entre 1 e 65535.")); return; }
            SetBusy(true);
            Bg.Run(this, () => NetTools.Tcp(L.T("Teste: ") + host, host, port), r =>
            {
                AddRows(services, new[] { r }, true);
                (r.Level == 0 ? (Action<string>)log.Ok : log.Err)(r.Test + ":" + port + " → " + r.Result + (r.Detail.Length > 0 ? " (" + r.Detail + ")" : ""));
                SetBusy(false);
            }, () => SetBusy(false));
        }
    }
}
