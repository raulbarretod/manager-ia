using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Windows.Forms;

namespace ManagerIA
{
    class DevicesPage : UserControl
    {
        readonly Section devSec, sndSec, prnSec;
        readonly ListView devList, sndList, prnList;
        readonly Button refresh, addPrn, wizard, testPage;
        readonly LogBox log;

        public DevicesPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Dispositivos"), out actions);
            refresh = Ui.Btn(L.T("Atualizar"), "secondary");
            actions.Controls.Add(refresh);

            devSec = new Section(L.T("Dispositivos conectados"));
            devList = Ui.List(new[] { L.T("Tipo"), L.T("Dispositivo"), L.T("Fabricante"), L.T("Conexão"), L.T("Situação"), "Driver" }, new[] { 13, 33, 16, 14, 12, 12 }, false);
            devSec.Body.Controls.Add(devList);

            sndSec = new Section(L.T("Som"));
            sndList = Ui.List(new[] { L.T("Tipo"), L.T("Dispositivo"), L.T("Conexão"), L.T("Situação") }, new[] { 18, 48, 16, 18 }, false);
            sndSec.Body.Controls.Add(sndList);

            prnSec = new Section(L.T("Impressoras"));
            testPage = Ui.Btn(L.T("Página de teste"), "secondary");
            wizard = Ui.Btn(L.T("Assistente do Windows"), "secondary");
            addPrn = Ui.Btn(L.T("Adicionar impressora"), "primary");
            prnSec.Actions.Controls.Add(testPage); prnSec.Actions.Controls.Add(wizard); prnSec.Actions.Controls.Add(addPrn);
            prnList = Ui.List(new[] { L.T("Impressora"), L.T("Modelo (driver)"), L.T("Conexão"), L.T("Endereço / porta"), L.T("Situação") }, new[] { 26, 28, 15, 18, 13 }, false);
            prnSec.Body.Controls.Add(prnList);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 32));
            table.Controls.Add(devSec, 0, 0); table.Controls.Add(sndSec, 0, 1); table.Controls.Add(prnSec, 0, 2);

            log = new LogBox { Height = Theme.S(90), Area = L.T("Dispositivos") };
            Controls.Add(table); Controls.Add(log); Controls.Add(header);
            table.BringToFront();

            refresh.Click += delegate { Reload(true); };
            addPrn.Click += delegate { AddPrinter(); };
            wizard.Click += delegate
            {
                try { Process.Start(Shell.Sys("rundll32.exe"), "printui.dll,PrintUIEntry /il"); log.Line(L.T("Assistente de adicionar impressora do Windows aberto.")); }
                catch (Exception ex) { log.Err(ex.Message); }
            };
            testPage.Click += delegate
            {
                if (prnList.SelectedItems.Count == 0) { log.Warn(L.T("Selecione uma impressora na lista para imprimir a página de teste.")); return; }
                var p = (PrinterRow)prnList.SelectedItems[0].Tag;
                try { Process.Start(Shell.Sys("rundll32.exe"), "printui.dll,PrintUIEntry /k /n \"" + p.Name + "\""); log.Line(L.T("Página de teste enviada para ") + p.Name + "."); }
                catch (Exception ex) { log.Err(ex.Message); }
            };
            Reload();
        }

        void Reload() { Reload(false); }

        void Reload(bool refreshDrivers)
        {
            refresh.Enabled = false;
            devSec.Pill.Set(L.T("Lendo…"), Theme.Muted); sndSec.Pill.Set(L.T("Lendo…"), Theme.Muted); prnSec.Pill.Set(L.T("Lendo…"), Theme.Muted);
            Bg.Run(this, () => Tuple.Create(Devices.Connected(refreshDrivers), Devices.Sound(), Devices.Printers()), r =>
            {
                Fill(r.Item1, r.Item2, r.Item3);
                refresh.Enabled = true;
            }, () => refresh.Enabled = true);
        }

        void Fill(List<DevRow> devs, List<SoundRow> snd, List<PrinterRow> prn)
        {
            devList.BeginUpdate(); devList.Items.Clear();
            int bad = 0;
            foreach (var d in devs)
            {
                var it = Ui.Item(d.Category, d.Name, d.Maker, d.Conn, d.Status, d.Driver);
                it.Tag = d; it.ToolTipText = d.Name;
                if (d.Problem) { it.SubItems[4].ForeColor = Theme.Danger; bad++; } else it.SubItems[4].ForeColor = Theme.Ok;
                devList.Items.Add(it);
            }
            devList.EndUpdate();
            devSec.Pill.Set(devs.Count + L.T(" dispositivos") + (bad > 0 ? " · " + bad + L.T(" com erro") : ""), bad > 0 ? Theme.Danger : Theme.Ok);

            sndList.BeginUpdate(); sndList.Items.Clear();
            int sbad = 0;
            foreach (var s in snd)
            {
                var it = Ui.Item(s.Kind, s.Name, s.Conn, s.Status);
                it.Tag = s; it.ToolTipText = s.Flow + ": " + s.Name;
                if (s.Problem) { it.SubItems[3].ForeColor = Theme.Danger; sbad++; } else it.SubItems[3].ForeColor = Theme.Ok;
                sndList.Items.Add(it);
            }
            sndList.EndUpdate();
            sndSec.Pill.Set(snd.Count == 0 ? L.T("Nenhum dispositivo de som ativo") : sbad > 0 ? sbad + L.T(" com erro no driver") : "Drivers OK", snd.Count == 0 || sbad > 0 ? Theme.Warn : Theme.Ok);

            prnList.BeginUpdate(); prnList.Items.Clear();
            int pbad = 0;
            foreach (var p in prn)
            {
                var it = Ui.Item(p.Name + (p.Default ? L.T("  (padrão)") : ""), p.Model, p.Conn, p.Address, p.Status);
                it.Tag = p; it.ToolTipText = p.Name;
                if (p.Problem) { it.SubItems[4].ForeColor = Theme.Danger; pbad++; } else it.SubItems[4].ForeColor = Theme.Ok;
                prnList.Items.Add(it);
            }
            prnList.EndUpdate();
            prnSec.Pill.Set(prn.Count + L.T(" configurada(s)") + (pbad > 0 ? " · " + pbad + L.T(" com problema") : ""), pbad > 0 ? Theme.Warn : Theme.Muted);

            SessionLog.Clear(L.T("Dispositivos conectados")); SessionLog.Clear(L.T("Som")); SessionLog.Clear(L.T("Impressoras"));
            foreach (var d in devs) SessionLog.Set(L.T("Dispositivos conectados"), d.Category + ": " + d.Name, d.Conn + " · " + d.Status + (d.Driver.Length > 0 ? " · driver " + d.Driver : ""));
            foreach (var s in snd) SessionLog.Set(L.T("Som"), s.Kind + ": " + s.Name, s.Conn + " · " + s.Status);
            foreach (var p in prn) SessionLog.Set(L.T("Impressoras"), p.Name + (p.Default ? L.T(" (padrão)") : ""), p.Model + " · " + p.Conn + " · " + p.Address + " · " + p.Status);
        }

        void AddPrinter()
        {
            List<string> drivers = null;
            Cursor = Cursors.WaitCursor;
            try { drivers = Devices.PrinterDrivers(); } finally { Cursor = Cursors.Default; }
            using (var dlg = new AddPrinterDialog(drivers))
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                string ip = dlg.Ip, name = dlg.PrinterName, driver = dlg.Driver;
                addPrn.Enabled = false;
                Bg.Run(this, () => { Devices.AddPrinter(ip, name, driver, log); return true; }, ok =>
                {
                    addPrn.Enabled = true;
                    Reload();
                }, () => { addPrn.Enabled = true; log.Err(L.T("Não foi possível adicionar a impressora. Confira o driver ou use o Assistente do Windows.")); });
            }
        }
    }

    class AddPrinterDialog : Form
    {
        readonly TextBox ip, name;
        readonly ComboBox driver;
        public string Ip { get { return ip.Text.Trim(); } }
        public string PrinterName { get { return name.Text.Trim(); } }
        public string Driver { get { return driver.Text.Trim(); } }

        public AddPrinterDialog(List<string> drivers)
        {
            Text = L.T("Adicionar impressora por IP");
            Font = Theme.Body; BackColor = Theme.Surface;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.S(18));

            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            ip = new TextBox { Width = Theme.S(380) };
            name = new TextBox { Width = Theme.S(380) };
            driver = new ComboBox { Width = Theme.S(380), DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems };
            foreach (var d in drivers) driver.Items.Add(d);
            t.Controls.Add(Ui.Lbl(L.T("Endereço IP da impressora"), Theme.Bold, Theme.Fg)); t.Controls.Add(ip);
            t.Controls.Add(Ui.Lbl(L.T("Nome que vai aparecer no Windows"), Theme.Bold, Theme.Fg)); t.Controls.Add(name);
            t.Controls.Add(Ui.Lbl(L.T("Driver (modelo)"), Theme.Bold, Theme.Fg)); t.Controls.Add(driver);
            var hint = Ui.Lbl(L.T("Só aparecem os drivers já instalados nesta máquina. Se o modelo não estiver na lista,\ninstale o driver do fabricante ou use o Assistente do Windows."), Theme.Small, Theme.Muted);
            t.Controls.Add(hint);
            var err = Ui.Lbl("", Theme.Small, Theme.Danger);
            t.Controls.Add(err);
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.S(10), 0, 0) };
            var ok = Ui.Btn("Adicionar", "primary");
            var cancel = Ui.Btn(L.T("Cancelar"), "secondary");
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(ok); buttons.Controls.Add(cancel);
            t.Controls.Add(buttons);
            Controls.Add(t);
            AcceptButton = ok; CancelButton = cancel;
            Load += delegate { DarkMode.TitleBar(this); DarkMode.Apply(this); };

            ip.TextChanged += delegate { if (name.Text.Length == 0 || name.Text.StartsWith(L.T("Impressora "))) name.Text = L.T("Impressora ") + ip.Text.Trim(); };
            ok.Click += delegate
            {
                IPAddress a;
                if (!IPAddress.TryParse(Ip, out a)) { err.Text = L.T("Digite um endereço IP válido, por exemplo 192.168.0.50."); return; }
                if (PrinterName.Length == 0) { err.Text = L.T("Digite um nome para a impressora."); return; }
                if (Driver.Length == 0 || !driver.Items.Contains(Driver)) { err.Text = L.T("Escolha um driver da lista."); return; }
                DialogResult = DialogResult.OK;
                Close();
            };
        }
    }
}
