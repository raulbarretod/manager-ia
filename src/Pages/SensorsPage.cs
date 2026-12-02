using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ManagerIA
{
    class SensorsPage : UserControl
    {
        readonly TableLayoutPanel grid;
        readonly Button refresh, pawnBtn;
        readonly LogBox log;
        readonly System.Windows.Forms.Timer timer;
        Label cpuUse, cpuMhz, ramUse, batCharge, cpuTemp;
        Meter cpuMeter, ramMeter;
        Card tempCard;
        List<Label> tempLabels = new List<Label>();
        long baseMhz;
        bool reading, ready;

        public SensorsPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Sensores"), out actions);
            refresh = Ui.Btn(L.T("Atualizar"), "secondary");
            refresh.Click += delegate { Reload(); };
            pawnBtn = Ui.Btn(L.T("Instalar PawnIO"), "primary"); pawnBtn.Visible = false;
            pawnBtn.Click += delegate { InstallPawn(); };
            actions.Controls.Add(pawnBtn);
            actions.Controls.Add(refresh);
            log = new LogBox { Height = Theme.S(70), Area = L.T("Sensores") };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
            grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = Theme.Bg };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            scroll.Controls.Add(grid);
            Controls.Add(scroll); Controls.Add(log); Controls.Add(header);
            scroll.BringToFront();

            timer = new System.Windows.Forms.Timer { Interval = 1500 };
            // só lê os sensores quando esta aba está na frente (as outras abas ficam montadas atrás dela)
            timer.Tick += delegate { if (Parent != null && Parent.Controls.Count > 0 && Parent.Controls[0] == this) Tick(); };
            Disposed += delegate { timer.Stop(); timer.Dispose(); };
            VisibleChanged += delegate { timer.Enabled = Visible && ready; };
            // A primeira leitura só acontece quando a aba é aberta: os contadores de desempenho do Windows (frequência e uso)
            // demoram para carregar na 1ª vez e não devem pesar na abertura do programa.
            grid.Controls.Add(Ui.Lbl(L.T("Abra esta aba para ler os sensores…"), Theme.Body, Theme.Muted), 0, 0);
            var first = new System.Windows.Forms.Timer { Interval = 300 };
            first.Tick += delegate
            {
                if (Parent == null || !Visible || Parent.Controls.Count == 0 || Parent.Controls[0] != this) return;
                first.Stop(); first.Dispose();
                Reload();
            };
            Disposed += delegate { first.Dispose(); };
            first.Start();
        }

        void Reload()
        {
            refresh.Enabled = false; ready = false; timer.Stop();
            grid.Controls.Clear(); grid.RowStyles.Clear();
            grid.Controls.Add(Ui.Lbl(L.T("Lendo os sensores…"), Theme.Body, Theme.Muted), 0, 0);
            Bg.Run(this, () =>
            {
                long mhz;
                var cpu = Sensors.Cpu(out mhz);
                var hw = HardwareInfo.Get(false);
                return new object[] { cpu, mhz, Sensors.Gpus(), Sensors.Battery(), hw, Sensors.ReadLive(mhz) };
            }, r =>
            {
                Build((List<KeyValuePair<string, string>>)r[0], (long)r[1], (List<GpuInfo>)r[2], (BatteryInfo)r[3], (HwInfo)r[4], (LiveData)r[5]);
                refresh.Enabled = true; ready = true; timer.Enabled = Visible;
            }, () => refresh.Enabled = true);
        }

        void Build(List<KeyValuePair<string, string>> cpu, long mhz, List<GpuInfo> gpus, BatteryInfo bat, HwInfo hw, LiveData live)
        {
            baseMhz = mhz;
            grid.SuspendLayout();
            grid.Controls.Clear(); grid.RowStyles.Clear(); grid.RowCount = 3;
            for (int i = 0; i < 3; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            SessionLog.Clear(L.T("Sensores"));

            var cards = new List<Card>();
            Func<string, Card> card = title => { var x = new Card(title); x.SuspendLayout(); cards.Add(x); return x; };

            var c = card(L.T("Processador"));
            c.SetPill(L.T("Ao vivo"), Theme.Accent);
            foreach (var kv in cpu) { c.KV(kv.Key, kv.Value); SessionLog.Set(L.T("Sensores"), "CPU · " + kv.Key, kv.Value); }
            cpuMhz = c.KV(L.T("Clock atual"), "—");
            cpuUse = c.KV(L.T("Uso"), "—");
            cpuMeter = c.AddMeter(0, false);
            grid.Controls.Add(c, 0, 0);

            tempCard = card(L.T("Temperaturas"));
            tempLabels.Clear();
            cpuTemp = tempCard.KV(L.T("Processador"), CpuTemp.Status.Length > 0 ? CpuTemp.Status : L.T("Lendo…"), Theme.Muted);
            pawnBtn.Visible = !CpuTemp.Installed;
            foreach (var t in live.Temps)
                if (t.Key == L.T("Processador")) { SessionLog.Set(L.T("Sensores"), L.T("Temperatura do processador"), Temp(t.Value)); tempCard.SetPill(L.T("Ao vivo"), Theme.Accent); }
            foreach (var t in live.Temps) if (t.Key != L.T("Processador")) tempLabels.Add(tempCard.KV(t.Key, Temp(t.Value)));
            for (int i = 0; i < hw.Disks.Count; i++)
            {
                var d = hw.Disks[i];
                if (d.Health != null && d.Health.Temp >= 0)
                {
                    tempCard.KV(L.T("Disco ") + (i + 1) + " (" + d.Model + ")", d.Health.Temp + " °C" + (d.Health.TempMax > 0 ? L.T(" · máx. ") + d.Health.TempMax + " °C" : ""), d.Health.Temp >= 70 ? Theme.Danger : Theme.Fg);
                    SessionLog.Set(L.T("Sensores"), L.T("Temperatura disco ") + (i + 1), d.Health.Temp + " °C");
                }
            }
            grid.Controls.Add(tempCard, 1, 0);

            var g = card(gpus.Count > 1 ? L.T("Placas de vídeo") : L.T("Placa de vídeo"));
            for (int i = 0; i < gpus.Count; i++)
            {
                var x = gpus[i];
                string p = gpus.Count > 1 ? (i + 1) + " · " : "";
                g.KV(p + L.T("Modelo"), x.Name);
                if (x.Memory.Length > 0) g.KV(p + L.T("Memória"), x.Memory);
                g.KV(p + "Driver", x.Driver);
                if (x.Resolution.Length > 0) g.KV(p + L.T("Resolução"), x.Resolution);
                SessionLog.Set(L.T("Sensores"), L.T("Vídeo ") + (i + 1), x.Name + " · " + x.Memory + " · driver " + x.Driver);
            }
            grid.Controls.Add(g, 0, 1);

            var m = card(L.T("Memória"));
            m.KV(L.T("Instalada"), Ui.Size(hw.RamTotal));
            m.KV(L.T("Velocidade"), hw.RamSpeed);
            m.KV("Slots", hw.SlotsText());
            ramUse = m.KV(L.T("Em uso"), "—");
            ramMeter = m.AddMeter(0, false);
            grid.Controls.Add(m, 1, 1);

            if (bat.Present)
            {
                var b = card(L.T("Bateria"));
                batCharge = b.KV(L.T("Carga"), "—");
                if (bat.Chemistry.Length > 0) b.KV(L.T("Tipo"), bat.Chemistry);
                if (bat.Design > 0) b.KV(L.T("Capacidade de fábrica"), Ui.Num(bat.Design) + " mWh");
                if (bat.Full > 0) b.KV(L.T("Capacidade atual"), Ui.Num(bat.Full) + " mWh");
                if (bat.Design > 0 && bat.Full > 0)
                {
                    int health = (int)Math.Round(100.0 * bat.Full / bat.Design);
                    b.KV(L.T("Saúde"), Math.Min(100, health) + "%", health < 60 ? Theme.Danger : health < 80 ? Theme.Warn : Theme.Ok);
                    b.SetPill(health < 60 ? L.T("Bateria gasta") : health < 80 ? L.T("Desgaste moderado") : L.T("Bateria boa"), health < 60 ? Theme.Danger : health < 80 ? Theme.Warn : Theme.Ok);
                    SessionLog.Set(L.T("Sensores"), L.T("Bateria"), L.T("Saúde ") + health + "% (" + Ui.Num(bat.Full) + L.T(" de ") + Ui.Num(bat.Design) + " mWh)" + (bat.Cycles > 0 ? " · " + bat.Cycles + L.T(" ciclos") : ""));
                }
                if (bat.Cycles > 0) b.KV(L.T("Ciclos de carga"), Ui.Num(bat.Cycles));
                grid.Controls.Add(b, 0, 2);
            }
            foreach (var x in cards) x.ResumeLayout(false);
            grid.ResumeLayout(true);
            Apply(live);
        }

        void InstallPawn()
        {
            var r = MessageBox.Show(FindForm(),
                L.T("Instalar o driver PawnIO 2.2.0 para ler a temperatura do processador?\n\nÉ um driver assinado e de código aberto, usado também pelo LibreHardwareMonitor. A janela do instalador oficial vai abrir para você confirmar."),
                L.T("Instalar PawnIO"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            pawnBtn.Enabled = false; refresh.Enabled = false;
            Bg.Run(this, () => CpuTemp.Install(log), ok => { pawnBtn.Enabled = true; Reload(); }, () => { pawnBtn.Enabled = true; refresh.Enabled = true; });
        }

        static string Temp(double c) { return c.ToString("0.#", Ui.Pt) + " °C"; }

        void Tick()
        {
            if (reading) return;
            reading = true;
            long mhz = baseMhz;
            Bg.Run(this, () => Sensors.ReadLive(mhz), d => { reading = false; Apply(d); }, () => { reading = false; timer.Stop(); });
        }

        void Apply(LiveData d)
        {
            if (cpuUse == null) return;
            if (d.CpuUse >= 0)
            {
                cpuUse.Text = d.CpuUse.ToString("0") + "%";
                cpuMeter.Value = d.CpuUse / 100.0; cpuMeter.Bar = d.CpuUse >= 90 ? Theme.Warn : Theme.Accent; cpuMeter.Invalidate();
            }
            if (d.CpuMhz > 0) cpuMhz.Text = Math.Round(d.CpuMhz) + " MHz";
            if (d.RamTotal > 0)
            {
                double p = (double)d.RamUsed / d.RamTotal;
                ramUse.Text = Ui.Size(d.RamUsed) + L.T(" de ") + Ui.Size(d.RamTotal) + " (" + Math.Round(p * 100) + "%)";
                ramMeter.Value = p; ramMeter.Bar = p >= 0.8 ? Theme.Warn : Theme.Accent; ramMeter.Invalidate();
            }
            int ti = 0;
            foreach (var t in d.Temps)
            {
                if (t.Key == L.T("Processador")) { cpuTemp.Text = Temp(t.Value); cpuTemp.ForeColor = t.Value >= 90 ? Theme.Danger : t.Value >= 80 ? Theme.Warn : Theme.Ok; continue; }
                if (ti < tempLabels.Count) tempLabels[ti++].Text = Temp(t.Value);
            }
            if (batCharge != null && d.Battery >= 0) batCharge.Text = d.Battery + "%" + (d.OnAC ? L.T(" · na tomada") : L.T(" · na bateria"));
        }
    }
}
