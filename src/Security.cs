using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Microsoft.Win32;

namespace ManagerIA
{
    class SecCheck
    {
        public string Name = "", Result = "", Detail = "";
        public int Level;          // 0 ok, 1 atenção, 2 crítico, 3 informação
        public int Points, Max;    // contribuição para a nota de segurança
    }

    class ThreatInfo { public DateTime When; public string Name = "", Severity = "", Resource = "", Action = ""; }

    static class SecurityInfo
    {
        static SecCheck C(string name, int level, string result, string detail, int points, int max)
        {
            return new SecCheck { Name = name, Level = level, Result = result, Detail = detail, Points = points, Max = max };
        }

        // Decodifica o productState da Central de Segurança: ligado e definições em dia.
        static void State(long ps, out bool on, out bool fresh)
        {
            long b2 = (ps >> 8) & 0xFF, b3 = ps & 0xFF;
            on = b2 == 0x10 || b2 == 0x11;
            fresh = b3 == 0x00;
        }

        // Resultado guardado por 2 minutos: a nota da máquina e a aba Segurança usam a mesma leitura.
        static List<SecCheck> cached; static DateTime cachedAt; static readonly object ck = new object();
        public static void Reset() { lock (ck) cached = null; }
        public static List<SecCheck> Run() { return Run(false); }
        public static List<SecCheck> Run(bool fresh)
        {
            lock (ck)
            {
                if (!fresh && cached != null && (DateTime.Now - cachedAt).TotalMinutes < 2) return new List<SecCheck>(cached);
                var res = RunNow();
                cached = res; cachedAt = DateTime.Now;
                return new List<SecCheck>(res);
            }
        }

        static System.Threading.Tasks.Task<T> Go<T>(Func<T> f) { return System.Threading.Tasks.Task.Factory.StartNew(f, System.Threading.Tasks.TaskCreationOptions.LongRunning); }

        static List<SecCheck> RunNow()
        {
            var r = new List<SecCheck>();
            var lm = Reg.LM();
            // consultas lentas começam todas juntas (antes uma esperava a outra)
            string sysDrive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            var tAv = Go(() => Wmi.Query(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct"));
            var tMp = Go(() => Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT AMRunningMode, RealTimeProtectionEnabled, AntivirusEnabled, AntivirusSignatureAge, QuickScanAge, IsTamperProtected FROM MSFT_MpComputerStatus"));
            var tFw = Go(() => Wmi.Query(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct"));
            var tBl = Go(() => Wmi.Query(@"root\cimv2\Security\MicrosoftVolumeEncryption", "SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='" + sysDrive + "'"));
            var tTpm = Go(() => Wmi.Query(@"root\cimv2\Security\MicrosoftTpm", "SELECT IsEnabled_InitialValue, IsActivated_InitialValue, SpecVersion FROM Win32_Tpm"));
            var tGuest = Go(() => Wmi.Query("SELECT Name, Disabled, SID FROM Win32_UserAccount WHERE LocalAccount=True AND SID LIKE '%-501'"));
            var tAdm = Go(() => LocalAdmins());

            // ---- antivírus (Central de Segurança do Windows: inclui ESET e outros)
            var avs = tAv.Result;
            var activeAv = new List<string>(); bool anyFresh = false, anyStale = false;
            foreach (var a in avs)
            {
                bool on, fresh; State(Wmi.Long(a, "productState"), out on, out fresh);
                if (on) { activeAv.Add(Wmi.Str(a, "displayName")); if (fresh) anyFresh = true; else anyStale = true; }
            }
            if (avs.Count == 0 && Reg.Get(lm, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "InstallationType") == "Server")
                r.Add(C(L.T("Antivírus"), 3, L.T("Não verificado"), L.T("Windows Server não tem a Central de Segurança; confira o antivírus instalado"), 0, 0));
            else if (activeAv.Count == 0)
                r.Add(C(L.T("Antivírus"), 2, L.T("Nenhum antivírus ativo"), L.T("A máquina está sem proteção em tempo real"), 0, 6));
            else
                r.Add(C(L.T("Antivírus"), anyStale && !anyFresh ? 1 : 0, string.Join(", ", activeAv.ToArray()),
                    anyFresh ? L.T("Ativo e com definições atualizadas") : L.T("Ativo, mas com definições desatualizadas"), anyFresh ? 6 : 4, 6));

            // ---- Microsoft Defender
            var mp = tMp.Result;
            if (mp.Count > 0)
            {
                var m = mp[0];
                string mode = Wmi.Str(m, "AMRunningMode");
                bool rt = Wmi.Bool(m, "RealTimeProtectionEnabled"), av = Wmi.Bool(m, "AntivirusEnabled");
                long sigAge = Wmi.Long(m, "AntivirusSignatureAge");
                long quickAge = Wmi.Long(m, "QuickScanAge");
                bool tamper = Wmi.Bool(m, "IsTamperProtected");
                bool passive = mode.IndexOf("Passive", StringComparison.OrdinalIgnoreCase) >= 0 || mode.IndexOf("Passivo", StringComparison.OrdinalIgnoreCase) >= 0 || (!av && activeAv.Count > 0);
                bool stopped = mode.IndexOf("Not running", StringComparison.OrdinalIgnoreCase) >= 0 || mode.IndexOf("Não", StringComparison.OrdinalIgnoreCase) >= 0;
                if (stopped && activeAv.Count > 0)
                    r.Add(C("Microsoft Defender", 3, L.T("Desligado"), L.T("O antivírus ativo é ") + string.Join(", ", activeAv.ToArray()) + L.T("; as varreduras devem ser feitas por ele"), 0, 0));
                else if (passive)
                    r.Add(C("Microsoft Defender", 3, L.T("Modo passivo"), L.T("Outro antivírus está protegendo a máquina; o Defender só faz varreduras manuais"), 0, 0));
                else
                {
                    r.Add(C(L.T("Defender: proteção em tempo real"), rt ? 0 : 2, rt ? L.T("Ativa") : L.T("Desligada"), rt ? "" : L.T("Ligue em Segurança do Windows > Proteção contra vírus e ameaças"), 0, 0));
                    r.Add(C(L.T("Defender: definições"), sigAge <= 3 ? 0 : sigAge <= 7 ? 1 : 2, sigAge >= 0 && sigAge < 65000 ? sigAge + L.T(" dia(s) atrás") : L.T("Não informado"),
                        sigAge > 3 ? L.T("Use \"Atualizar definições\"") : "", sigAge <= 3 ? 2 : sigAge <= 7 ? 1 : 0, 2));
                    r.Add(C(L.T("Defender: última verificação rápida"), quickAge <= 14 ? 0 : 1, quickAge >= 0 && quickAge < 65000 ? quickAge + L.T(" dia(s) atrás") : L.T("Nunca"), "", 0, 0));
                    r.Add(C(L.T("Defender: proteção contra adulteração"), tamper ? 0 : 1, tamper ? L.T("Ativa") : L.T("Desligada"), tamper ? "" : L.T("Impede que vírus desliguem o Defender"), 0, 0));
                }
            }

            // ---- Firewall
            string fw = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
            var names = new[] { new[] { "DomainProfile", L.T("Domínio") }, new[] { "StandardProfile", L.T("Privada") }, new[] { "PublicProfile", L.T("Pública") } };
            var off = names.Where(p => Reg.Get(lm, fw + p[0], "EnableFirewall") == "0").Select(p => p[1]).ToList();
            var thirdFw = tFw.Result
                .Where(f => { bool on, fr; State(Wmi.Long(f, "productState"), out on, out fr); return on; }).Select(f => Wmi.Str(f, "displayName")).ToList();
            if (off.Count == 0) r.Add(C(L.T("Firewall do Windows"), 0, L.T("Ativo nos 3 perfis"), L.T("Domínio, Privada e Pública"), 4, 4));
            else if (thirdFw.Count > 0) r.Add(C(L.T("Firewall do Windows"), 0, L.T("Outro firewall ativo"), string.Join(", ", thirdFw.ToArray()), 4, 4));
            else r.Add(C(L.T("Firewall do Windows"), off.Count == 3 ? 2 : 1, L.T("Desligado em: ") + string.Join(", ", off.ToArray()), L.T("Ligue o firewall em todos os perfis"), off.Count == 3 ? 0 : 2, 4));

            // ---- BitLocker (disco do Windows)
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            var bl = tBl.Result;
            if (bl.Count > 0)
            {
                long ps = Wmi.Long(bl[0], "ProtectionStatus");
                r.Add(C("BitLocker (" + sys + ")", ps == 1 ? 0 : 1, ps == 1 ? L.T("Ativo") : L.T("Desligado"), ps == 1 ? L.T("O disco está criptografado") : L.T("Se o notebook for perdido, os dados podem ser lidos"), ps == 1 ? 2 : 0, 2));
            }
            else r.Add(C("BitLocker (" + sys + ")", 3, L.T("Não disponível"), L.T("Esta edição do Windows não tem BitLocker"), 0, 0));

            // ---- UAC
            string lua = Reg.Get(lm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
            string prompt = Reg.Get(lm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin");
            if (lua == "0") r.Add(C(L.T("Controle de Conta de Usuário (UAC)"), 2, L.T("Desligado"), L.T("Programas rodam como administrador sem avisar"), 0, 2));
            else if (prompt == "0") r.Add(C(L.T("Controle de Conta de Usuário (UAC)"), 1, L.T("Nunca notificar"), L.T("Ligado, mas não pede confirmação"), 1, 2));
            else r.Add(C(L.T("Controle de Conta de Usuário (UAC)"), 0, L.T("Ativo"), "", 2, 2));

            // ---- Secure Boot e TPM
            string sb = Reg.Get(lm, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            r.Add(C("Secure Boot", sb == "1" ? 0 : 1, sb == "1" ? L.T("Ativo") : sb == "0" ? L.T("Desligado") : L.T("Não suportado (BIOS legado)"), sb == "1" ? "" : L.T("Protege a inicialização contra rootkits; ligue na BIOS"), sb == "1" ? 1 : 0, 1));
            var tpm = tTpm.Result;
            if (tpm.Count > 0)
            {
                bool en = Wmi.Bool(tpm[0], "IsEnabled_InitialValue"), act = Wmi.Bool(tpm[0], "IsActivated_InitialValue");
                string spec = Wmi.Str(tpm[0], "SpecVersion"); int comma = spec.IndexOf(','); if (comma > 0) spec = spec.Substring(0, comma);
                r.Add(C("TPM", en && act ? 0 : 1, en && act ? L.T("Ativo") + (spec.Length > 0 ? " (" + spec + ")" : "") : L.T("Desligado"), en && act ? "" : L.T("Necessário para BitLocker e Windows 11"), en && act ? 1 : 0, 1));
            }
            else r.Add(C("TPM", 1, L.T("Não encontrado"), L.T("Sem TPM ou desligado na BIOS"), 0, 1));

            // ---- Integridade de memória (HVCI)
            string hvci = Reg.Get(lm, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            r.Add(C(L.T("Integridade de memória"), hvci == "1" ? 0 : 3, hvci == "1" ? L.T("Ativa") : L.T("Desligada"), hvci == "1" ? "" : L.T("Isolamento de núcleo: bloqueia drivers maliciosos (pode ser incompatível com drivers antigos)"), 0, 0));

            // ---- SMBv1
            // SMBv1: driver do cliente (mrxsmb10) instalado e não desativado, ou servidor com SMB1 ligado (leitura rápida pelo registro)
            string mrx = Reg.Get(lm, @"SYSTEM\CurrentControlSet\Services\mrxsmb10", "Start");
            bool smb1 = (mrx.Length > 0 && mrx != "4") || Reg.Get(lm, @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1") == "1";
            r.Add(C("SMBv1", smb1 ? 2 : 0, smb1 ? L.T("Ativo") : L.T("Desativado"), smb1 ? L.T("Protocolo antigo usado pelo WannaCry. Desative se não houver equipamentos antigos na rede") : "", smb1 ? 0 : 1, 1));

            // ---- Área de Trabalho Remota
            bool rdp = Reg.Get(lm, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") == "0";
            bool nla = Reg.Get(lm, @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp", "UserAuthentication") != "0";
            r.Add(C(L.T("Área de Trabalho Remota (RDP)"), rdp ? (nla ? 3 : 2) : 0, rdp ? L.T("Ativa") + (nla ? L.T(" (com NLA)") : L.T(" (sem NLA)")) : L.T("Desativada"),
                rdp ? (nla ? L.T("Confira se é necessária; nunca exponha a porta 3389 na internet") : L.T("Ative a autenticação no nível da rede (NLA)")) : "", rdp && !nla ? 0 : 1, 1));

            // ---- Contas
            foreach (var g in tGuest.Result)
                if (Wmi.Str(g, "SID").EndsWith("-501"))
                {
                    bool dis = Wmi.Bool(g, "Disabled");
                    r.Add(C(L.T("Conta Convidado"), dis ? 0 : 2, dis ? L.T("Desativada") : L.T("Ativa"), dis ? "" : L.T("Qualquer pessoa pode entrar sem senha"), dis ? 1 : 0, 1));
                }
            var admins = tAdm.Result;
            if (admins.Count > 0)
                r.Add(C(L.T("Administradores locais"), admins.Count > 3 ? 1 : 3, admins.Count.ToString(), string.Join(", ", admins.ToArray()), 0, 0));
            return r;
        }

        static List<string> LocalAdmins()
        {
            var r = new List<string>();
            try
            {
                string g = AdminUser.AdminGroupName();
                using (var m = new DirectoryEntry("WinNT://" + Environment.MachineName + ",computer"))
                using (var grp = m.Children.Find(g, "group"))
                {
                    var members = grp.Invoke("Members") as System.Collections.IEnumerable;
                    if (members != null)
                        foreach (var o in members)
                            using (var d = new DirectoryEntry(o)) r.Add(Friendly(d.Name));
                }
            }
            catch { }
            return r;
        }

        // Membros do Entra ID chegam como SID: tenta mostrar o nome.
        static string Friendly(string n)
        {
            if (!n.StartsWith("S-1-")) return n;
            try { return new SecurityIdentifier(n).Translate(typeof(NTAccount)).Value; }
            catch { return n.StartsWith("S-1-12-1-") ? L.T("Grupo/usuário do Entra ID") : n; }
        }

        // Nota de segurança de 0 a 20 para a nota da máquina.
        public static int Score(List<SecCheck> list)
        {
            int max = list.Sum(x => x.Max), pts = list.Sum(x => x.Points);
            return max == 0 ? 10 : (int)Math.Round(20.0 * pts / max);
        }

        // ---------- Defender: ameaças e varreduras ----------

        public static List<ThreatInfo> Threats(int days)
        {
            var names = new Dictionary<long, Tuple<string, long>>();
            foreach (var t in Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT ThreatID, ThreatName, SeverityID FROM MSFT_MpThreat"))
                names[Wmi.Long(t, "ThreatID")] = Tuple.Create(Wmi.Str(t, "ThreatName"), Wmi.Long(t, "SeverityID"));
            var r = new List<ThreatInfo>();
            var limit = DateTime.Now.AddDays(-days);
            foreach (var d in Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT * FROM MSFT_MpThreatDetection"))
            {
                DateTime when = DateTime.MinValue;
                try { when = System.Management.ManagementDateTimeConverter.ToDateTime(Wmi.Str(d, "InitialDetectionTime")); } catch { }
                if (when < limit) continue;
                Tuple<string, long> n;
                names.TryGetValue(Wmi.Long(d, "ThreatID"), out n);
                string res = "";
                try { var arr = d["Resources"] as string[]; if (arr != null && arr.Length > 0) res = arr[0]; } catch { }
                long sev = n != null ? n.Item2 : 0;
                r.Add(new ThreatInfo
                {
                    When = when, Name = n != null ? n.Item1 : L.T("Ameaça"), Resource = res.Replace("file:_", ""),
                    Severity = sev >= 5 ? L.T("Grave") : sev >= 4 ? L.T("Alta") : sev >= 2 ? L.T("Média") : L.T("Baixa"),
                    Action = Wmi.Bool(d, "ActionSuccess") ? L.T("Removida / em quarentena") : L.T("Pendente")
                });
            }
            r.Sort((a, b) => b.When.CompareTo(a.When));
            return r;
        }

        public static string MpCmdRun()
        {
            try
            {
                string plat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(plat))
                {
                    var dirs = Directory.GetDirectories(plat); Array.Sort(dirs);
                    for (int i = dirs.Length - 1; i >= 0; i--) { var p = Path.Combine(dirs[i], "MpCmdRun.exe"); if (File.Exists(p)) return p; }
                }
            }
            catch { }
            var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
            return File.Exists(pf) ? pf : null;
        }

        // Por que o Defender não consegue varrer (null = pode varrer).
        public static string DefenderBlocker()
        {
            if (MpCmdRun() == null) return L.T("O Microsoft Defender não está instalado nesta máquina.");
            var mp = Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT AMRunningMode, AntivirusEnabled FROM MSFT_MpComputerStatus");
            if (mp.Count == 0) return null; // não deu para ler: tenta varrer e confere o resultado
            string mode = Wmi.Str(mp[0], "AMRunningMode");
            bool passive = mode.IndexOf("Passive", StringComparison.OrdinalIgnoreCase) >= 0;
            bool stopped = mode.IndexOf("Not running", StringComparison.OrdinalIgnoreCase) >= 0 || (!passive && !Wmi.Bool(mp[0], "AntivirusEnabled"));
            if (!stopped) return null;
            var other = Wmi.Query(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct")
                .Where(a => { bool on, fr; State(Wmi.Long(a, "productState"), out on, out fr); return on; })
                .Select(a => Wmi.Str(a, "displayName")).Where(n => n.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (other.Count > 0)
                return L.T("O Microsoft Defender está desligado porque o antivírus ativo é o ") + string.Join(", ", other.ToArray()) +
                       L.T(". A varredura precisa ser feita pelo próprio ") + other[0] + ".";
            return L.T("O Microsoft Defender está desligado nesta máquina e nenhum outro antivírus está ativo. Ligue-o em Segurança do Windows antes de varrer.");
        }

        public class ScanResult { public bool Ok; public int Code; public string Error = ""; public TimeSpan Took; public bool Confirmed; }

        // Varredura ou atualização do Defender. type: "quick", "full", "folder", "update".
        // Só conta como feita se o MpCmdRun terminar sem falha e, nas varreduras, o Defender registrar o fim dela.
        public static ScanResult Defender(string type, string folder, LogBox log)
        {
            var res = new ScanResult();
            string exe = MpCmdRun();
            if (exe == null) { res.Error = L.T("O Microsoft Defender não está disponível nesta máquina."); return res; }
            string field = type == "full" ? "FullScanEndTime" : type == "quick" ? "QuickScanEndTime" : null;
            string before = field == null ? "" : ScanEnd(field);
            string args = type == "update" ? "-SignatureUpdate" : type == "full" ? "-Scan -ScanType 2" : type == "folder" ? "-Scan -ScanType 3 -File \"" + folder + "\"" : "-Scan -ScanType 1";
            string fail = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            res.Code = Shell.Run(exe, args, l =>
            {
                if (l.Length > 2) log.Line("    " + l);
                if (fail == null && (l.IndexOf("[Failed]", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("hr = 0x", StringComparison.OrdinalIgnoreCase) >= 0)) fail = l.Trim();
            }, System.Text.Encoding.Default);
            res.Took = sw.Elapsed;
            if (fail != null) { res.Error = fail; return res; }
            if (res.Code != 0 && res.Code != 2) { res.Error = L.T("código ") + res.Code + " (0x" + res.Code.ToString("X8") + ")"; return res; }
            if (field != null)
            {
                string after = ScanEnd(field);
                res.Confirmed = after.Length > 0 && after != before;
                if (!res.Confirmed && res.Took.TotalSeconds < 10) { res.Error = L.T("o Defender não registrou a varredura (terminou em ") + Math.Round(res.Took.TotalSeconds, 1) + " s)"; return res; }
            }
            res.Ok = true;
            return res;
        }

        static string ScanEnd(string field)
        {
            var mp = Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT " + field + " FROM MSFT_MpComputerStatus");
            return mp.Count > 0 ? Wmi.Str(mp[0], field) : "";
        }
    }}
