using System;
using System.Collections.Generic;
using System.Management;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ManagerIA
{
    class DevRow { public string Category = "", Name = "", Maker = "", Conn = "", Status = "", Driver = ""; public bool Problem; }
    class SoundRow { public string Kind = "", Name = "", Adapter = "", Conn = "", Status = "", Flow = ""; public bool Problem; }
    class PrinterRow { public string Name = "", Model = "", Conn = "", Address = "", Status = ""; public bool Default, Problem; }

    static class Devices
    {
        // ---------- Dispositivos conectados ----------

        static readonly Dictionary<string, string> ClassGuids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "{4d36e96b-e325-11ce-bfc1-08002be10318}", "Keyboard" }, { "{4d36e96f-e325-11ce-bfc1-08002be10318}", "Mouse" },
            { "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}", "HIDClass" }, { "{4d36e96e-e325-11ce-bfc1-08002be10318}", "Monitor" },
            { "{6bdd1fc6-810f-11d0-bec7-08002be2092f}", "Image" }, { "{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}", "Camera" },
            { "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}", "Bluetooth" }, { "{4d36e96c-e325-11ce-bfc1-08002be10318}", "MEDIA" },
            { "{4d36e979-e325-11ce-bfc1-08002be10318}", "Printer" }, { "{4d36e967-e325-11ce-bfc1-08002be10318}", "DiskDrive" },
            { "{eec5ad98-8080-425f-922a-dabf3de3f69a}", "WPD" }, { "{53d29ef7-377c-4d14-864b-eb3a85769359}", "Biometric" },
            { "{50dd5230-ba8a-11d1-bf5d-0000f805f530}", "SmartCardReader" }, { "{4d36e972-e325-11ce-bfc1-08002be10318}", "Net" },
            { "{4d36e968-e325-11ce-bfc1-08002be10318}", "Display" }, { "{36fc9e60-c465-11cf-8056-444553540000}", "USB" }
        };

        static readonly Dictionary<string, string> Cats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Keyboard", L.T("Teclado") }, { "Mouse", "Mouse" }, { "HIDClass", L.T("Entrada (HID)") }, { "Monitor", "Monitor" },
            { "Image", L.T("Câmera / scanner") }, { "Camera", L.T("Câmera") }, { "Bluetooth", "Bluetooth" }, { "MEDIA", L.T("Áudio") },
            { "Printer", L.T("Impressora") }, { "DiskDrive", L.T("Disco") }, { "WPD", L.T("Celular / portátil") }, { "Biometric", L.T("Biometria") },
            { "SmartCardReader", L.T("Leitor de cartão / token") }, { "SmartCard", L.T("Token / certificado") }, { "Net", L.T("Rede") },
            { "Display", L.T("Placa de vídeo") }, { "USB", "USB" }
        };

        static readonly Regex Noise = new Regex(
            "root hub|hub usb|usb hub|hub raiz|generic usb hub|composite|composto|vendor-defined|definido pelo fornecedor|host controller|controlador de host|" +
            "enumerator|enumerador|xhci|ehci|consumer control|controle do consumidor|system controller|controlador do sistema|" +
            "wan miniport|miniporta|virtual|loopback|kernel debug|depuração|microsoft wi-fi direct|bluetooth device \\(personal|rfcomm|" +
            "dispositivo bluetooth \\(rfcomm|le enumerator|teredo|isatap|6to4|hyper-v|vmware|npcap|tap-windows",
            RegexOptions.IgnoreCase);

        static string Conn(string id, string cat)
        {
            string u = id.ToUpperInvariant();
            if (u.StartsWith("BTHENUM\\") || u.StartsWith("BTHLE\\") || u.StartsWith("BTHLEDEVICE\\") || u.StartsWith("BTHHFENUM\\")
                || u.StartsWith("HID\\{00001124") || u.StartsWith("HID\\{00001812") || u.Contains("_VID&0002") || u.Contains("BTHLE")) return "Bluetooth";
            if (u.StartsWith("USB\\") || u.StartsWith("USBSTOR\\") || u.StartsWith("HID\\VID_") || u.Contains("USB")) return "USB";
            if (u.StartsWith("DISPLAY\\")) return L.T("Vídeo (HDMI/DP/VGA/interno)");
            if (u.StartsWith("PCI\\")) return L.T("Interno (PCI)");
            if (u.StartsWith("HDAUDIO\\") || u.StartsWith("INTELAUDIO\\") || u.StartsWith("SOUNDWIRE") || u.StartsWith("ACP")) return L.T("Interno");
            if (u.StartsWith("ACPI\\") || u.StartsWith("HID\\") || u.StartsWith("SCSI\\") || u.StartsWith("STORAGE\\")) return L.T("Interno");
            if (u.StartsWith("SWD\\WPDBUSENUM") || u.StartsWith("WPDBUSENUM")) return "USB";
            return L.T("Outro");
        }

        static string Maker(string m)
        {
            if (string.IsNullOrEmpty(m)) return "";
            if (m.StartsWith("(")) return "";
            return m;
        }

        // Versões de driver (consulta pesada do WMI): lida uma vez e guardada; refresh = ler de novo.
        static Dictionary<string, string> drvById, drvByName;
        static readonly object drvLock = new object();
        public static void SignedDrivers(bool refresh, out Dictionary<string, string> byId, out Dictionary<string, string> byName)
        {
            lock (drvLock)
            {
                if (refresh || drvById == null)
                {
                    var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var b = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var x in Wmi.Query("SELECT DeviceID, DeviceName, DriverVersion FROM Win32_PnPSignedDriver"))
                    {
                        string id = Wmi.Str(x, "DeviceID"), n = Wmi.Str(x, "DeviceName"), v = Wmi.Str(x, "DriverVersion");
                        if (id.Length > 0 && !a.ContainsKey(id)) a[id] = v;
                        if (n.Length > 0 && !b.ContainsKey(n)) b[n] = v;
                    }
                    drvById = a; drvByName = b;
                }
                byId = drvById; byName = drvByName;
            }
        }

        public static List<DevRow> Connected(bool refresh)
        {
            Dictionary<string, string> drivers, byName;
            SignedDrivers(refresh, out drivers, out byName);
            var monitors = MonitorNames();
            var rows = new List<DevRow>();
            var seen = new HashSet<string>();
            foreach (var d in Wmi.Query("SELECT * FROM Win32_PnPEntity"))
            {
                string id = Wmi.Str(d, "PNPDeviceID");
                string cls = Wmi.Str(d, "PNPClass");
                if (cls.Length == 0) ClassGuids.TryGetValue(Wmi.Str(d, "ClassGuid"), out cls);
                string cat;
                if (string.IsNullOrEmpty(cls) || !Cats.TryGetValue(cls, out cat)) continue;
                cat = L.T(cat);
                string u = id.ToUpperInvariant();
                if (u.StartsWith("ROOT\\") || u.StartsWith("SWD\\MMDEVAPI") || u.StartsWith("SW\\")) continue;
                if (cls == "Net" && !(u.StartsWith("PCI\\") || u.StartsWith("USB\\") || u.StartsWith("BTH"))) continue;
                if (cls == "USB" && !u.StartsWith("USB\\VID_")) continue;
                if (cls == "Bluetooth" && !(u.StartsWith("BTHENUM\\DEV_") || u.StartsWith("BTHLE\\DEV_") || u.StartsWith("USB\\") || u.StartsWith("PCI\\"))) continue;
                string name = Wmi.Str(d, "Name");
                if (name.Length == 0 || Noise.IsMatch(name)) continue;
                if (cls == "Monitor")
                {
                    string friendly;
                    if (monitors.TryGetValue(id, out friendly) && friendly.Length > 0) name = friendly;
                }
                int code = (int)Wmi.Long(d, "ConfigManagerErrorCode");
                var r = new DevRow
                {
                    Category = cat, Name = name, Maker = Maker(Wmi.Str(d, "Manufacturer")), Conn = Conn(id, cls),
                    Problem = code != 0 && code != 22,
                    Status = code == 0 ? "OK" : code == 22 ? L.T("Desativado") : L.T("Com erro (código ") + code + ")"
                };
                string dv; if (drivers.TryGetValue(id, out dv)) r.Driver = dv;
                string key = r.Category + "|" + r.Name + "|" + r.Conn;
                if (!seen.Add(key)) continue;
                rows.Add(r);
            }
            rows.Sort((a, b) =>
            {
                int c = string.Compare(a.Category, b.Category, StringComparison.CurrentCulture);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            });
            return rows;
        }

        // Nome comercial dos monitores (ex.: "DELL P2422H") a partir do EDID.
        static Dictionary<string, string> MonitorNames()
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in Wmi.Query(@"root\wmi", "SELECT * FROM WmiMonitorID"))
            {
                try
                {
                    string inst = Wmi.Str(m, "InstanceName");
                    int us = inst.LastIndexOf('_');
                    if (us > 0) inst = inst.Substring(0, us);
                    string name = Decode(m["UserFriendlyName"] as ushort[]);
                    string maker = Decode(m["ManufacturerName"] as ushort[]);
                    if (name.Length == 0) continue;
                    r[inst] = (maker.Length > 0 && !name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? maker + " " : "") + name;
                }
                catch { }
            }
            return r;
        }

        static string Decode(ushort[] a)
        {
            if (a == null) return "";
            var chars = new List<char>();
            foreach (var c in a) if (c != 0) chars.Add((char)c);
            return new string(chars.ToArray()).Trim();
        }

        // ---------- Som ----------

        const string KDesc = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
        const string KAdapter = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
        const string KFormFactor = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},0";
        const string KEnum = "{a45c254e-df1c-4efd-8020-67d146a850e0},24";

        static string FormFactor(int ff, bool capture)
        {
            switch (ff)
            {
                case 1: return "Alto-falantes";
                case 2: return capture ? "Entrada de linha" : "Saída de linha";
                case 3: return "Fone de ouvido";
                case 4: return "Microfone";
                case 5: return capture ? "Headset (microfone)" : "Headset (fone)";
                case 6: return "Telefone / viva-voz";
                case 7: case 8: return "Digital (S/PDIF)";
                case 9: return "HDMI / monitor";
                case 0: return "Áudio de rede";
                default: return capture ? L.T("Entrada de áudio") : L.T("Saída de áudio");
            }
        }

        public static List<SoundRow> Sound()
        {
            var adapters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in Wmi.Query("SELECT * FROM Win32_SoundDevice"))
            {
                var n = Wmi.Str(s, "Name");
                if (n.Length > 0) adapters[n] = (int)Wmi.Long(s, "ConfigManagerErrorCode");
            }
            var rows = new List<SoundRow>();
            var usedAdapters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
            using (var lm = Reg.LM())
            {
                foreach (var flow in new[] { "Render", "Capture" })
                {
                    foreach (var ep in Reg.SubKeys(lm, root + flow))
                    {
                        try
                        {
                            using (var k = lm.OpenSubKey(root + flow + "\\" + ep))
                            using (var p = lm.OpenSubKey(root + flow + "\\" + ep + "\\Properties"))
                            {
                                if (k == null || p == null) continue;
                                int state = Convert.ToInt32(k.GetValue("DeviceState", 0));
                                if (state != 1) continue; // só os ativos (plugados e funcionando)
                                bool capture = flow == "Capture";
                                string desc = Convert.ToString(p.GetValue(KDesc) ?? "");
                                string adapter = Convert.ToString(p.GetValue(KAdapter) ?? "");
                                string en = Convert.ToString(p.GetValue(KEnum) ?? "").ToUpperInvariant();
                                int ff = -1;
                                var ffv = p.GetValue(KFormFactor);
                                if (ffv != null) try { ff = Convert.ToInt32(ffv); } catch { }
                                string all = (desc + " " + adapter).ToUpperInvariant();
                                string conn;
                                if (en.StartsWith("BTH") || all.Contains("BLUETOOTH") || all.Contains("HANDS-FREE") || all.Contains("VIVA-VOZ")) conn = "Bluetooth";
                                else if (en == "USB" || all.Contains("USB")) conn = "USB";
                                else if (ff == 9 || all.Contains("HDMI") || all.Contains("DISPLAY AUDIO") || all.Contains("DISPLAYPORT")) conn = "HDMI / DisplayPort";
                                else if (ff == 3 || ff == 5 || ff == 2) conn = L.T("P2 (conector de 3,5 mm)");
                                else conn = L.T("Interna");
                                int code;
                                bool known = adapters.TryGetValue(adapter, out code);
                                if (known) usedAdapters.Add(adapter);
                                rows.Add(new SoundRow
                                {
                                    Flow = capture ? L.T("Entrada") : L.T("Saída"),
                                    Kind = FormFactor(ff, capture),
                                    Name = desc + (adapter.Length > 0 ? " (" + adapter + ")" : ""),
                                    Adapter = adapter, Conn = conn,
                                    Problem = known && code != 0,
                                    Status = known && code != 0 ? L.T("Driver com erro (código ") + code + ")" : L.T("Ativo · driver OK")
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            // placas de som com erro que não aparecem como dispositivo ativo
            foreach (var kv in adapters)
                if (kv.Value != 0 && kv.Value != 22 && !usedAdapters.Contains(kv.Key))
                    rows.Add(new SoundRow { Flow = "—", Kind = L.T("Placa de som"), Name = kv.Key, Conn = "—", Problem = true, Status = L.T("Driver com erro (código ") + kv.Value + ")" });
            return rows;
        }

        // ---------- Impressoras ----------

        static Dictionary<string, string> WsdAddresses()
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string root = @"SYSTEM\CurrentControlSet\Enum\SWD\DAFWSDProvider";
            using (var lm = Reg.LM())
                foreach (var id in Reg.SubKeys(lm, root))
                {
                    string name = Reg.Get(lm, root + "\\" + id, "FriendlyName");
                    string loc = Reg.Get(lm, root + "\\" + id, "LocationInformation");
                    var m = Regex.Match(loc, @"//\[?([0-9a-fA-F\.:]+)\]?[:/]");
                    if (name.Length > 0 && m.Success) r[name] = m.Groups[1].Value;
                }
            return r;
        }

        static readonly string[] VirtualPorts = { "PORTPROMPT:", "NUL:", "SHRFAX:", "FILE:", "XPSPORT:" };

        public static List<PrinterRow> Printers()
        {
            var tcp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Wmi.Query("SELECT * FROM Win32_TCPIPPrinterPort"))
                tcp[Wmi.Str(p, "Name")] = Wmi.Str(p, "HostAddress") + ":" + Wmi.Long(p, "PortNumber");
            var wsd = WsdAddresses();
            var rows = new List<PrinterRow>();
            foreach (var p in Wmi.Query("SELECT * FROM Win32_Printer"))
            {
                var r = new PrinterRow { Name = Wmi.Str(p, "Name"), Model = Wmi.Str(p, "DriverName"), Default = Wmi.Bool(p, "Default") };
                string port = Wmi.Str(p, "PortName");
                string addr;
                if (Wmi.Bool(p, "Network") || r.Name.StartsWith("\\\\"))
                {
                    r.Conn = L.T("Rede (compartilhada)");
                    r.Address = Wmi.Str(p, "ServerName").Length > 0 ? Wmi.Str(p, "ServerName") + "\\" + Wmi.Str(p, "ShareName") : r.Name;
                }
                else if (tcp.TryGetValue(port, out addr)) { r.Conn = L.T("Rede (TCP/IP)"); r.Address = addr; }
                else if (port.StartsWith("WSD", StringComparison.OrdinalIgnoreCase))
                {
                    r.Conn = L.T("Rede (WSD)");
                    string ip; r.Address = wsd.TryGetValue(r.Name, out ip) ? ip : L.T("descoberta automática");
                }
                else if (port.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) { r.Conn = "USB"; r.Address = port; }
                else if (port.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) { r.Conn = L.T("Paralela (LPT)"); r.Address = port; }
                else if (Array.IndexOf(VirtualPorts, port.ToUpperInvariant()) >= 0 || Regex.IsMatch(r.Name, "PDF|OneNote|XPS|Fax", RegexOptions.IgnoreCase))
                { r.Conn = "Virtual"; r.Address = port; }
                else { r.Conn = L.T("Outra"); r.Address = port; }
                bool offline = Wmi.Bool(p, "WorkOffline");
                int code = (int)Wmi.Long(p, "PrinterStatus"); // 3 = ociosa, 4 = imprimindo, 7 = offline
                long err = Wmi.Long(p, "DetectedErrorState");
                r.Problem = offline || code == 7 || err > 2;
                r.Status = offline || code == 7 ? "Offline" : code == 4 ? L.T("Imprimindo") : err > 2 ? L.T("Com erro") : L.T("Pronta");
                rows.Add(r);
            }
            rows.Sort((a, b) => a.Default == b.Default ? string.Compare(a.Name, b.Name, StringComparison.CurrentCulture) : (a.Default ? -1 : 1));
            return rows;
        }

        public static List<string> PrinterDrivers()
        {
            var r = new List<string>();
            foreach (var d in Wmi.Query("SELECT Name FROM Win32_PrinterDriver"))
            {
                string n = Wmi.Str(d, "Name");
                int c = n.IndexOf(',');
                if (c > 0) n = n.Substring(0, c);
                if (n.Length > 0 && !r.Contains(n)) r.Add(n);
            }
            r.Sort(StringComparer.CurrentCultureIgnoreCase);
            return r;
        }

        // Adiciona uma impressora de rede por IP (porta TCP/IP 9100 + impressora com o driver escolhido).
        public static void AddPrinter(string ip, string name, string driver, LogBox log)
        {
            log.Line(L.T("Testando a comunicação com ") + ip + "…");
            try
            {
                using (var ping = new Ping())
                {
                    var rep = ping.Send(ip, 1500);
                    if (rep.Status == IPStatus.Success) log.Ok(L.T("  ✓ A impressora respondeu (") + rep.RoundtripTime + " ms)");
                    else log.Warn(L.T("  A impressora não respondeu ao ping. Continuando mesmo assim."));
                }
            }
            catch { log.Warn(L.T("  Não foi possível testar o ping. Continuando mesmo assim.")); }

            var opts = new ConnectionOptions { EnablePrivileges = true, Impersonation = ImpersonationLevel.Impersonate };
            var scope = new ManagementScope(@"\\.\root\cimv2", opts);
            scope.Connect();
            string portName = "IP_" + ip;
            bool exists = Wmi.Query("SELECT Name FROM Win32_TCPIPPrinterPort WHERE Name='" + portName.Replace("'", "") + "'").Count > 0;
            if (!exists)
            {
                using (var cls = new ManagementClass(scope, new ManagementPath("Win32_TCPIPPrinterPort"), null))
                using (var port = cls.CreateInstance())
                {
                    port["Name"] = portName; port["Protocol"] = 1; port["HostAddress"] = ip; port["PortNumber"] = 9100; port["SNMPEnabled"] = false;
                    port.Put();
                }
                log.Ok(L.T("  ✓ Porta ") + portName + L.T(" criada"));
            }
            else log.Line(L.T("  A porta ") + portName + L.T(" já existia"));
            using (var cls = new ManagementClass(scope, new ManagementPath("Win32_Printer"), null))
            using (var pr = cls.CreateInstance())
            {
                pr["DeviceID"] = name; pr["DriverName"] = driver; pr["PortName"] = portName; pr["Network"] = true; pr["Shared"] = false;
                pr.Put();
            }
            log.Ok(L.T("  ✓ Impressora \"") + name + L.T("\" adicionada com o driver ") + driver);
            SessionLog.Change(L.T("Impressoras"), L.T("Impressora \"") + name + L.T("\" adicionada (IP ") + ip + ", driver " + driver + ")");
        }
    }
}
