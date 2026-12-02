using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace ManagerIA
{
    class CleanItem
    {
        public string Id = "", Name = "", Detail = "";
        public bool Recommended, Caution;
        public Func<long> Measure;
        public Func<LogBox, long> Run;
        public long Size = -1;
    }

    static class Cleaner
    {
        static string Win { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }

        public static List<string> Profiles()
        {
            var r = new List<string>();
            var lm = Reg.LM();
            string pl = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
            foreach (var sid in Reg.SubKeys(lm, pl))
            {
                if (!(sid.StartsWith("S-1-5-21-") || sid.StartsWith("S-1-12-1-"))) continue;
                var p = Environment.ExpandEnvironmentVariables(Reg.Get(lm, pl + "\\" + sid, "ProfileImagePath"));
                if (p.Length > 0 && Directory.Exists(p) && !r.Contains(p)) r.Add(p);
            }
            return r;
        }

        static long SumDirs(IEnumerable<string> dirs, Func<FS.Entry, bool> f)
        {
            long t = 0;
            foreach (var d in dirs) if (Directory.Exists(d)) t += FS.DirSize(d, f);
            return t;
        }

        static long CleanDirs(IEnumerable<string> dirs, Func<FS.Entry, bool> f, bool removeDirs, LogBox log)
        {
            var r = new FS.DelResult();
            foreach (var d in dirs) if (Directory.Exists(d)) FS.DeleteContents(d, f, removeDirs, r);
            if (r.Failed > 0) log.Line("  " + Ui.Num(r.Failed) + L.T(" arquivo(s) em uso foram ignorados."));
            return r.Bytes;
        }

        static CleanItem Dirs(string id, string name, string detail, Func<List<string>> dirs, Func<FS.Entry, bool> filter, bool removeDirs)
        {
            return new CleanItem
            {
                Id = id, Name = name, Detail = detail, Recommended = true,
                Measure = () => SumDirs(dirs(), filter),
                Run = log => CleanDirs(dirs(), filter, removeDirs, log)
            };
        }

        static List<string> One(string p) { return new List<string> { p }; }

        public static List<CleanItem> Items(UserContext ctx)
        {
            var profiles = Profiles();
            string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            DateTime limit = DateTime.UtcNow.AddDays(-30);
            var list = new List<CleanItem>();

            list.Add(Dirs("tmpu", L.T("Temporários dos usuários"), L.T("Pasta %TEMP% de todos os usuários da máquina"),
                () => profiles.Select(p => p + @"\AppData\Local\Temp").ToList(), null, true));
            list.Add(Dirs("tmpw", L.T("Temporários do Windows"), Win + @"\Temp", () => One(Win + @"\Temp"), null, true));
            list.Add(Dirs("bin", L.T("Lixeira"), L.T("Lixeira de todos os usuários, em todas as unidades"), BinDirs,
                e => !e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase), true));
            list.Add(WindowsUpdateCache());
            list.Add(Dirs("pf", "Prefetch", Win + @"\Prefetch", () => One(Win + @"\Prefetch"),
                e => e.Name.EndsWith(".pf", StringComparison.OrdinalIgnoreCase), false));
            list.Add(Dirs("br", L.T("Cache de navegadores"), L.T("Chrome, Edge, Brave e Firefox de todos os usuários. Não apaga senhas, favoritos nem histórico"),
                () => BrowserCaches(profiles), null, true));
            list.Add(Dirs("th", L.T("Miniaturas"), L.T("Cache de miniaturas do Explorer (thumbcache)"),
                () => profiles.Select(p => p + @"\AppData\Local\Microsoft\Windows\Explorer").ToList(),
                e => e.Name.StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase), false));
            list.Add(Dirs("wer", L.T("Relatórios de erro"), L.T("Relatórios do Windows Error Reporting e despejos de falha de programas"),
                () => WerDirs(pd, profiles), null, true));
            list.Add(Dirs("log", L.T("Logs antigos"), L.T("Logs do Windows com mais de 30 dias (") + Win + @"\Logs)",
                () => One(Win + @"\Logs"), e => e.WriteUtc < limit, false));
            list.Add(WindowsOld());
            list.Add(OneDrive(ctx));
            return list;
        }

        static List<string> BinDirs()
        {
            var r = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    var p = d.RootDirectory.FullName + "$Recycle.Bin";
                    if (Directory.Exists(p)) r.Add(p);
                }
                catch { }
            }
            return r;
        }

        static CleanItem WindowsUpdateCache()
        {
            string dir = Win + @"\SoftwareDistribution\Download";
            return new CleanItem
            {
                Id = "wu", Name = L.T("Cache do Windows Update"), Detail = L.T("Atualizações já baixadas (") + dir + ")", Recommended = true,
                Measure = () => Directory.Exists(dir) ? FS.DirSize(dir) : 0,
                Run = log =>
                {
                    if (!Directory.Exists(dir)) return 0;
                    Svc.Stop("wuauserv", log); Svc.Stop("bits", log);
                    try
                    {
                        var r = new FS.DelResult();
                        FS.DeleteContents(dir, null, true, r);
                        return r.Bytes;
                    }
                    finally { Svc.Start("wuauserv", log); }
                }
            };
        }

        static string[] SafeDirs(string d)
        {
            try { return Directory.GetDirectories(d); } catch { return new string[0]; }
        }

        static List<string> BrowserCaches(List<string> profiles)
        {
            var r = new List<string>();
            string[] chromium = { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data" };
            string[] sub = { "Cache", "Code Cache", "GPUCache" };
            foreach (var p in profiles)
            {
                string local = p + @"\AppData\Local\";
                foreach (var c in chromium)
                {
                    var ud = local + c;
                    if (!Directory.Exists(ud)) continue;
                    foreach (var prof in SafeDirs(ud))
                        foreach (var s in sub)
                        {
                            var x = Path.Combine(prof, s);
                            if (Directory.Exists(x)) r.Add(x);
                        }
                }
                var ff = local + @"Mozilla\Firefox\Profiles";
                if (Directory.Exists(ff))
                    foreach (var prof in SafeDirs(ff))
                    {
                        var x = Path.Combine(prof, "cache2");
                        if (Directory.Exists(x)) r.Add(x);
                    }
            }
            return r;
        }

        static List<string> WerDirs(string pd, List<string> profiles)
        {
            var r = new List<string>();
            foreach (var s in new[] { "ReportArchive", "ReportQueue", "Temp" }) r.Add(pd + @"\Microsoft\Windows\WER\" + s);
            foreach (var p in profiles)
            {
                r.Add(p + @"\AppData\Local\Microsoft\Windows\WER\ReportArchive");
                r.Add(p + @"\AppData\Local\Microsoft\Windows\WER\ReportQueue");
                r.Add(p + @"\AppData\Local\CrashDumps");
            }
            return r;
        }

        static CleanItem WindowsOld()
        {
            string dir = Path.GetPathRoot(Win) + "Windows.old";
            return new CleanItem
            {
                Id = "old", Name = L.T("Instalação anterior do Windows"), Caution = true,
                Detail = L.T("Windows.old. Remove a opção de voltar à versão anterior do Windows"),
                Measure = () => Directory.Exists(dir) ? FS.DirSize(dir) : 0,
                Run = log =>
                {
                    if (!Directory.Exists(dir)) { log.Line(L.T("  Não existe Windows.old nesta máquina.")); return 0; }
                    long before = FS.DirSize(dir);
                    string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Previous Installations";
                    using (var lm = Reg.LM())
                    using (var k = lm.OpenSubKey(key, true))
                    {
                        if (k == null) { log.Warn(L.T("  A Limpeza de Disco do Windows não oferece essa opção nesta máquina.")); return 0; }
                        k.SetValue("StateFlags0777", 2, RegistryValueKind.DWord);
                    }
                    log.Line(L.T("  Executando a Limpeza de Disco do Windows (pode levar alguns minutos)…"));
                    Shell.Run(Shell.Sys("cleanmgr.exe"), "/sagerun:777", null);
                    using (var lm = Reg.LM())
                    using (var k = lm.OpenSubKey(key, true))
                        if (k != null) k.DeleteValue("StateFlags0777", false);
                    long after = Directory.Exists(dir) ? FS.DirSize(dir) : 0;
                    return Math.Max(0, before - after);
                }
            };
        }

        static List<string> OneDriveFolders(UserContext ctx)
        {
            var r = new List<string>();
            try
            {
                using (var k = Registry.Users.OpenSubKey(ctx.Sid + @"\Software\Microsoft\OneDrive\Accounts"))
                {
                    if (k != null)
                        foreach (var a in k.GetSubKeyNames())
                            using (var s = k.OpenSubKey(a))
                            {
                                var f = s == null ? null : s.GetValue("UserFolder") as string;
                                // o caminho vem do registro do usuário: só vale se for uma pasta real (não atalho/junção)
                                // dentro do perfil dele, sem aspas, e o attrib elevado não segue para outro lugar
                                if (string.IsNullOrEmpty(f) || f.IndexOf('"') >= 0 || !Directory.Exists(f) || r.Contains(f)) continue;
                                string full = Path.GetFullPath(f).TrimEnd('\\'), real = FS.FinalPathOf(f);
                                if (real == null || !string.Equals(real.TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase)) continue;
                                if (ctx.ProfilePath.Length == 0 || !full.StartsWith(ctx.ProfilePath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                                r.Add(f);
                            }
                }
            }
            catch { }
            return r;
        }

        static CleanItem OneDrive(UserContext ctx)
        {
            Func<FS.Entry, bool> local = e => !e.IsCloudOnly;
            return new CleanItem
            {
                Id = "cloud", Name = L.T("Arquivos do OneDrive"),
                Detail = L.T("OneDrive do usuário logado: deixa os arquivos já sincronizados como \"somente online\". Nada é apagado da nuvem"),
                Measure = () => SumDirs(OneDriveFolders(ctx), local),
                Run = log =>
                {
                    var folders = OneDriveFolders(ctx);
                    if (folders.Count == 0) { log.Line(L.T("  Nenhuma pasta do OneDrive encontrada para o usuário logado.")); return 0; }
                    long before = SumDirs(folders, local);
                    foreach (var f in folders)
                    {
                        log.Line("  " + f);
                        Shell.Run(Shell.Sys("attrib.exe"), "+U -P \"" + f + "\\*\" /S /D", null);
                    }
                    log.Line(L.T("  O OneDrive libera o espaço em segundo plano. Pode levar alguns minutos para terminar."));
                    Thread.Sleep(5000);
                    long after = SumDirs(folders, local);
                    return Math.Max(0, before - after);
                }
            };
        }
    }

    // Otimização de disco pelo próprio Windows: TRIM no SSD e desfragmentação no HD (defrag /O escolhe sozinho).
    static class DiskOptimizer
    {
        public static void Run(LogBox log)
        {
            var hw = HardwareInfo.Get(false);
            int build = UserContext.Get().Build;
            foreach (var d in hw.Disks)
            {
                foreach (var v in d.Volumes)
                {
                    string kind = d.Kind.Length > 0 ? d.Kind : L.T("tipo não identificado");
                    bool ssd = d.Kind.StartsWith("SSD");
                    string args;
                    if (build >= 9200) args = v.Letter + " /O /U /V";
                    else if (ssd) { log.Line(v.Letter + " (" + kind + L.T("): no Windows 7 o SSD não deve ser desfragmentado. Pulando.")); continue; }
                    else args = v.Letter + " /U /V";
                    log.Line(v.Letter + " – " + d.Model + " (" + kind + "): " + (ssd ? L.T("otimizando (TRIM)…") : L.T("otimizando (desfragmentação)…")));
                    int code = Shell.Run(Shell.Sys("defrag.exe"), args, line =>
                    {
                        // ignora as linhas de progresso que se repetem
                        if (line.Contains("%") && !line.Contains(":")) return;
                        log.Line("    " + line);
                    });
                    if (code == 0) { log.Ok("  ✓ " + v.Letter + L.T(" otimizado")); SessionLog.Change(L.T("Otimizar disco"), v.Letter + L.T(" otimizado (") + kind + (ssd ? ", TRIM" : L.T(", desfragmentação")) + ")"); }
                    else log.Warn(L.T("  O otimizador do Windows terminou com o código ") + code + L.T(" em ") + v.Letter + ".");
                }
            }
        }
    }

    class UserRow
    {
        public string Sid = "", Name = "", Kind = "", ProfilePath = "", Status = "";
        public bool Protected, HasProfile, IsLocal, Loaded;
        public long Size = -1;
        public string ShortName { get { int i = Name.LastIndexOf('\\'); return i >= 0 ? Name.Substring(i + 1) : Name; } }
    }

    static class UsersManager
    {
        // Contas criadas pelo próprio Windows que não têm RID fixo.
        static readonly HashSet<string> SystemAccounts = new HashSet<string>
        {
            "wsiaccount", "wdagutilityaccount", "defaultaccount", "sshd", "homegroupuser$", "__vmware_user__", "asp.net", "iusr"
        };

        public static List<UserRow> List(UserContext ctx)
        {
            var map = new Dictionary<string, UserRow>(StringComparer.OrdinalIgnoreCase);
            string machineDomain = null;
            foreach (var a in Wmi.Query("SELECT * FROM Win32_UserAccount WHERE LocalAccount=True"))
            {
                var r = new UserRow { Sid = Wmi.Str(a, "SID"), Name = Wmi.Str(a, "Name"), IsLocal = true };
                if (r.Sid.Length == 0) continue;
                map[r.Sid] = r;
                if (machineDomain == null)
                {
                    try { machineDomain = new SecurityIdentifier(r.Sid).AccountDomainSid.Value; } catch { }
                }
            }
            foreach (var p in Wmi.Query("SELECT * FROM Win32_UserProfile"))
            {
                string sid = Wmi.Str(p, "SID");
                if (Wmi.Bool(p, "Special")) continue;
                if (!sid.StartsWith("S-1-5-21-") && !sid.StartsWith("S-1-12-1-")) continue;
                UserRow r;
                if (!map.TryGetValue(sid, out r)) { r = new UserRow { Sid = sid }; map[sid] = r; }
                r.HasProfile = true;
                r.ProfilePath = Wmi.Str(p, "LocalPath");
                r.Loaded = Wmi.Bool(p, "Loaded");
            }

            string me = WindowsIdentity.GetCurrent().User.Value;
            var list = new List<UserRow>();
            foreach (var r in map.Values)
            {
                if (r.Name.Length == 0)
                {
                    try { r.Name = new SecurityIdentifier(r.Sid).Translate(typeof(NTAccount)).Value; }
                    catch { r.Name = r.ProfilePath.Length > 0 ? Path.GetFileName(r.ProfilePath) : r.Sid; }
                }
                int rid = 0;
                int.TryParse(r.Sid.Substring(r.Sid.LastIndexOf('-') + 1), out rid);
                if (r.Sid.StartsWith("S-1-12-1-")) r.Kind = L.T("Microsoft 365 / Entra ID (só o perfil)");
                else if (r.IsLocal) r.Kind = r.HasProfile ? L.T("Conta local") : L.T("Conta local (sem perfil)");
                else if (machineDomain != null && r.Sid.StartsWith(machineDomain + "-")) r.Kind = L.T("Perfil de conta local já removida");
                else r.Kind = L.T("Conta de domínio (só o perfil)");

                if (r.Sid.Equals(ctx.Sid, StringComparison.OrdinalIgnoreCase)) Protect(r, L.T("Usuário logado"));
                else if (r.Sid.Equals(me, StringComparison.OrdinalIgnoreCase)) Protect(r, L.T("Executando o Manager IA"));
                else if (r.IsLocal && AdminUser.IsSupportAccount(r.ShortName)) Protect(r, L.T("Suporte Manager IA"));
                else if (r.IsLocal && (rid == 500 || rid == 501 || rid == 503 || rid == 504)) Protect(r, L.T("Conta interna do Windows"));
                else if (r.IsLocal && SystemAccounts.Contains(r.ShortName.ToLowerInvariant())) Protect(r, L.T("Conta interna do Windows"));
                else if (r.Loaded) Protect(r, L.T("Perfil em uso"));
                else r.Status = L.T("Pode excluir");
                list.Add(r);
            }
            list.Sort((a, b) => a.Protected == b.Protected ? string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) : (a.Protected ? -1 : 1));
            return list;
        }

        static void Protect(UserRow r, string why) { r.Protected = true; r.Status = why; }

        public static void Delete(UserRow r, LogBox log)
        {
            if (r.Protected) throw new InvalidOperationException(L.T("Este usuário é protegido e não pode ser excluído."));
            if (r.HasProfile)
            {
                using (var mo = new ManagementObject(@"root\cimv2:Win32_UserProfile.SID='" + r.Sid + "'")) mo.Delete();
                log.Line(L.T("  Perfil removido: ") + r.ProfilePath);
            }
            if (r.IsLocal)
            {
                using (var m = new DirectoryEntry("WinNT://" + Environment.MachineName + ",computer"))
                using (var u = m.Children.Find(r.ShortName, "user"))
                    m.Children.Remove(u);
                log.Line(L.T("  Conta local removida: ") + r.ShortName);
            }
        }
    }
}
