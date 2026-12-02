using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics.Eventing.Reader;
using System.Text.RegularExpressions;

namespace ManagerIA
{
    class UpdateInfo
    {
        public dynamic Obj;
        public string Title = "", DriverClass = "", DriverModel = "", NewVersion = "";
        public long Size;
    }

    // Windows Update pela API oficial (Windows Update Agent). Sempre chamado fora da thread da tela.
    static class WinUpdate
    {
        static dynamic session;

        static dynamic Session()
        {
            if (session == null)
            {
                session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
                try { session.ClientApplicationID = "Manager IA"; } catch { }
            }
            return session;
        }

        // Uma busca só no Windows Update traz atualizações e drivers; o resultado vale 5 minutos
        // (verificar drivers logo depois de verificar o Windows não busca de novo).
        static List<KeyValuePair<string, UpdateInfo>> all;
        static DateTime allAt;
        static readonly object wl = new object();
        public static void Invalidate() { all = null; } // sem lock: não espera uma busca em andamento

        public static List<UpdateInfo> Search(string type)
        {
            lock (wl)
            {
                var cur = all;
                if (cur == null || (DateTime.Now - allAt).TotalMinutes > 5) { cur = SearchAll(); all = cur; allAt = DateTime.Now; }
                return cur.Where(x => x.Key == type).Select(x => x.Value).ToList();
            }
        }

        static List<KeyValuePair<string, UpdateInfo>> SearchAll()
        {
            dynamic searcher = Session().CreateUpdateSearcher();
            dynamic res = searcher.Search("IsInstalled=0 and IsHidden=0");
            dynamic ups = res.Updates;
            int n = (int)ups.Count;
            var list = new List<KeyValuePair<string, UpdateInfo>>();
            for (int i = 0; i < n; i++)
            {
                dynamic u = ups[i];
                var info = new UpdateInfo { Obj = u, Title = (string)u.Title };
                int kind = 1; try { kind = (int)u.Type; } catch { }
                string type = kind == 2 ? "Driver" : "Software";
                list.Add(new KeyValuePair<string, UpdateInfo>(type, info));
                try { info.Size = Convert.ToInt64(u.MaxDownloadSize); } catch { }
                if (type == "Driver")
                {
                    try { info.DriverClass = (string)u.DriverClass ?? ""; } catch { }
                    try { info.DriverModel = (string)u.DriverModel ?? ""; } catch { }
                    var m = Regex.Match(info.Title, @"\d+(\.\d+){2,}");
                    if (m.Success) info.NewVersion = m.Value;
                    else { try { info.NewVersion = ((DateTime)u.DriverVerDate).ToString("dd/MM/yyyy"); } catch { } }
                }
            }
            return list;
        }

        // Data da última atualização do Windows instalada com sucesso (ignora as definições do antivírus).
        public static DateTime LastInstall()
        {
            try
            {
                dynamic s = Session().CreateUpdateSearcher();
                int n = (int)s.GetTotalHistoryCount();
                if (n <= 0) return DateTime.MinValue;
                dynamic hist = s.QueryHistory(0, Math.Min(n, 150));
                DateTime best = DateTime.MinValue;
                int c = (int)hist.Count;
                for (int i = 0; i < c; i++)
                {
                    dynamic e = hist[i];
                    int op = (int)e.Operation, rc = (int)e.ResultCode;
                    string title = (string)e.Title ?? "";
                    if (op != 1 || (rc != 2 && rc != 3)) continue;
                    if (title.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("KB2267602", StringComparison.OrdinalIgnoreCase) >= 0
                        || title.IndexOf("Intelligence", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("Inteligência", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    DateTime d = ((DateTime)e.Date).ToLocalTime();
                    if (d > best) best = d;
                }
                return best;
            }
            catch { return DateTime.MinValue; }
        }

        public static bool InstallOne(UpdateInfo u, out bool reboot, out string error)
        {
            reboot = false; error = null;
            Invalidate(); // depois de instalar, a próxima verificação busca de novo
            try
            {
                dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
                if (!(bool)u.Obj.EulaAccepted) u.Obj.AcceptEula();
                coll.Add(u.Obj);
                dynamic dl = Session().CreateUpdateDownloader();
                dl.Updates = coll;
                dl.Download();
                dynamic ins = Session().CreateUpdateInstaller();
                ins.Updates = coll;
                dynamic r = ins.Install();
                int code = (int)r.ResultCode;
                reboot = (bool)r.RebootRequired;
                if (code == 2 || code == 3) return true;
                error = L.T("o Windows Update retornou o código ") + code + " (0x" + ((int)r.HResult).ToString("X8") + ")";
                return false;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }

    class DeviceProblem { public string Name = "", Category = "", Message = ""; public int Code; }
    class CrashEvent { public DateTime When; public string Text = ""; }
    class DriverScan
    {
        public List<UpdateInfo> Updates = new List<UpdateInfo>();
        public List<DeviceProblem> Problems = new List<DeviceProblem>();
        public List<CrashEvent> Crashes = new List<CrashEvent>();
        public Dictionary<string, string> Installed = new Dictionary<string, string>();
        public string UpdateError;
    }

    static class Drivers
    {
        public static string Category(string cls)
        {
            string c = (cls ?? "").ToLowerInvariant();
            if (c == "media" || c.Contains("audio")) return L.T("Áudio");
            if (c == "display") return L.T("Vídeo");
            if (c == "net" || c.Contains("network")) return L.T("Rede");
            if (c.Contains("bluetooth")) return "Bluetooth";
            if (c == "system" || c.Contains("chipset")) return "Chipset";
            if (c == "usb") return "USB";
            if (c == "hidclass" || c == "keyboard" || c == "mouse") return L.T("Teclado/Mouse");
            if (c == "camera" || c == "image") return L.T("Câmera");
            if (c == "printer" || c == "printqueue") return L.T("Impressora");
            if (c == "scsiadapter" || c == "hdc" || c == "hdcontroller" || c == "diskdrive") return L.T("Armazenamento");
            if (c == "firmware") return "Firmware/BIOS";
            if (c == "biometric") return L.T("Biometria");
            if (c.Length == 0) return L.T("Outros");
            return cls;
        }

        static string ErrorText(int code)
        {
            switch (code)
            {
                case 1: return "não está configurado corretamente";
                case 3: return "driver corrompido ou falta de memória";
                case 10: return "não pode ser iniciado";
                case 12: return "conflito de recursos";
                case 14: return "precisa reiniciar a máquina";
                case 18: return "o driver precisa ser reinstalado";
                case 19: return "configuração do registro com problema";
                case 24: return "não presente ou não funcionando";
                case 28: return "driver não instalado";
                case 31: return "não está funcionando corretamente";
                case 32: return "driver desativado";
                case 37: return "o driver falhou ao iniciar";
                case 39: return "driver corrompido ou ausente";
                case 41: return "driver carregado, mas o dispositivo não foi encontrado";
                case 43: return "o Windows parou o dispositivo porque ele relatou problemas";
                case 48: return "driver bloqueado por incompatibilidade";
                case 52: return "assinatura do driver não verificada";
                default: return L.T("erro ") + code;
            }
        }

        public static List<DeviceProblem> Problems()
        {
            var r = new List<DeviceProblem>();
            foreach (var d in Wmi.Query("SELECT * FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
            {
                int code = (int)Wmi.Long(d, "ConfigManagerErrorCode");
                if (code == 0 || code == 22 || code == 45) continue; // desativado pelo usuário / desconectado
                string name = Wmi.Str(d, "Name");
                r.Add(new DeviceProblem
                {
                    Name = name.Length > 0 ? name : L.T("Dispositivo desconhecido"),
                    Category = Category(Wmi.Str(d, "PNPClass")),
                    Code = code,
                    Message = L.T("Com erro (código ") + code + "): " + ErrorText(code)
                });
            }
            return r;
        }

        public static Dictionary<string, string> InstalledVersions()
        {
            Dictionary<string, string> byId, byName;
            Devices.SignedDrivers(true, out byId, out byName); // após verificar drivers, sempre a versão atual
            return byName;
        }

        public static List<CrashEvent> Crashes(int days)
        {
            var r = new List<CrashEvent>();
            try
            {
                string q = "*[System[(EventID=1001 or EventID=41 or EventID=4101) and TimeCreated[timediff(@SystemTime) <= " + ((long)days * 86400000L) + "]]]";
                var query = new EventLogQuery("System", PathType.LogName, q) { ReverseDirection = true };
                using (var reader = new EventLogReader(query))
                {
                    EventRecord e;
                    while (r.Count < 40 && (e = reader.ReadEvent()) != null)
                    {
                        using (e)
                        {
                            string prov = e.ProviderName ?? "";
                            DateTime when = e.TimeCreated.HasValue ? e.TimeCreated.Value : DateTime.MinValue;
                            if (e.Id == 1001 && (prov.Contains("WER-SystemErrorReporting") || prov == "BugCheck"))
                                r.Add(new CrashEvent { When = when, Text = BugCheckText(e) });
                            else if (e.Id == 41 && prov.Contains("Kernel-Power"))
                                r.Add(new CrashEvent { When = when, Text = L.T("Desligamento inesperado: a máquina travou, reiniciou sozinha ou ficou sem energia") });
                            else if (e.Id == 4101 && prov == "Display")
                                r.Add(new CrashEvent { When = when, Text = L.T("O driver de vídeo parou de responder e foi recuperado") + FirstArg(e) + L.T(". Atualizar o driver de vídeo costuma resolver") });
                        }
                    }
                }
            }
            catch { }
            return r;
        }

        static string FirstArg(EventRecord e)
        {
            try
            {
                if (e.Properties.Count > 0)
                {
                    var s = Convert.ToString(e.Properties[0].Value);
                    if (!string.IsNullOrEmpty(s)) return " (" + s + ")";
                }
            }
            catch { }
            return "";
        }

        internal static string BugCheckText(EventRecord e)
        {
            string raw = "";
            try { if (e.Properties.Count > 0) raw = Convert.ToString(e.Properties[0].Value); } catch { }
            if (!Regex.IsMatch(raw, "0x[0-9a-fA-F]+"))
            {
                try { raw = e.FormatDescription() ?? ""; } catch { }
            }
            var m = Regex.Match(raw, @"0x([0-9a-fA-F]{1,8})\b");
            if (!m.Success) return L.T("Tela azul (erro grave do Windows)");
            uint code = Convert.ToUInt32(m.Groups[1].Value, 16);
            string name, hint;
            BugInfo(code, out name, out hint);
            return L.T("Tela azul ") + (name.Length > 0 ? name + " " : "") + "(0x" + code.ToString("X") + ")" + (hint.Length > 0 ? ": " + hint : "");
        }

        static void BugInfo(uint code, out string name, out string hint)
        {
            switch (code)
            {
                case 0x116: name = "VIDEO_TDR_FAILURE"; hint = "driver de vídeo. Atualize o driver de vídeo"; return;
                case 0x117: name = "VIDEO_TDR_TIMEOUT_DETECTED"; hint = "driver de vídeo. Atualize o driver de vídeo"; return;
                case 0xD1: name = "DRIVER_IRQL_NOT_LESS_OR_EQUAL"; hint = "falha em um driver. Atualize os drivers, principalmente rede e vídeo"; return;
                case 0x9F: name = "DRIVER_POWER_STATE_FAILURE"; hint = "driver com problema ao suspender/hibernar. Atualize os drivers"; return;
                case 0x7E: name = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED"; hint = "falha em um driver. Atualize os drivers"; return;
                case 0x3B: name = "SYSTEM_SERVICE_EXCEPTION"; hint = "falha em driver ou serviço do sistema"; return;
                case 0x1E: name = "KMODE_EXCEPTION_NOT_HANDLED"; hint = "falha em um driver"; return;
                case 0x50: name = "PAGE_FAULT_IN_NONPAGED_AREA"; hint = "memória RAM ou driver com problema"; return;
                case 0x1A: name = "MEMORY_MANAGEMENT"; hint = "possível problema na memória RAM. Teste a memória"; return;
                case 0xA: name = "IRQL_NOT_LESS_OR_EQUAL"; hint = "driver ou memória com problema"; return;
                case 0xEF: name = "CRITICAL_PROCESS_DIED"; hint = "processo essencial do Windows parou. Verifique o disco e os arquivos do sistema"; return;
                case 0xF4: name = "CRITICAL_OBJECT_TERMINATION"; hint = "processo essencial parou. Verifique o disco"; return;
                case 0x133: name = "DPC_WATCHDOG_VIOLATION"; hint = "driver travado, comum em SSD ou chipset. Atualize os drivers de armazenamento e chipset"; return;
                case 0x124: name = "WHEA_UNCORRECTABLE_ERROR"; hint = "erro de hardware (processador, memória ou temperatura)"; return;
                case 0x7A: name = "KERNEL_DATA_INPAGE_ERROR"; hint = "erro ao ler o disco. Verifique a saúde do disco"; return;
                case 0x7F: name = "UNEXPECTED_KERNEL_MODE_TRAP"; hint = "hardware ou driver com problema"; return;
                case 0xC2: name = "BAD_POOL_CALLER"; hint = "falha em um driver"; return;
                case 0x139: name = "KERNEL_SECURITY_CHECK_FAILURE"; hint = "driver incompatível ou memória com problema"; return;
                case 0x101: name = "CLOCK_WATCHDOG_TIMEOUT"; hint = "processador travou. Verifique temperatura e BIOS"; return;
                case 0x1000007E: name = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED"; hint = "falha em um driver. Atualize os drivers"; return;
                case 0x100000EA: name = "THREAD_STUCK_IN_DEVICE_DRIVER"; hint = "driver de vídeo travado. Atualize o driver de vídeo"; return;
                default: name = ""; hint = ""; return;
            }
        }
    }
}
