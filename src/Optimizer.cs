using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ManagerIA
{
    class OptContext
    {
        public LogBox Log;
        public UndoLog Undo;
        public UserContext User;
        public bool Notebook, SystemHdd;
        public string UserRoot { get { return User.Sid + "\\"; } } // caminho dentro de HKEY_USERS do usuário logado
    }

    class OptItem
    {
        public string Id = "", Group = "", Name = "", Detail = "", NotApplicable;
        public bool Recommended, Weak;
        public Action<OptContext> Apply;
    }

    // Guarda como estava cada coisa alterada, para o botão "Desfazer otimização".
    // Se otimizar de novo, mantém o valor original da primeira vez.
    class UndoLog
    {
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"ManagerIA"); } }
        public static string FilePath { get { return Path.Combine(Folder, "otimizacao-desfazer.txt"); } }
        public static bool Exists { get { return File.Exists(FilePath); } }

        readonly List<string> lines = new List<string>();
        readonly HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public UndoLog()
        {
            if (!Exists || !Trusted()) return; // arquivo que não foi gravado pelo administrador não é reaproveitado
            foreach (var l in File.ReadAllLines(FilePath, Encoding.UTF8)) if (l.Length > 0) { lines.Add(l); keys.Add(Key(l)); }
        }

        static string Key(string line)
        {
            var p = line.Split('\t');
            if (p[0] == "reg") return "reg|" + p[1] + "|" + p[2] + "|" + p[3];
            if (p[0] == "svc") return "svc|" + p[1];
            return p[0];
        }

        void Add(string line) { if (keys.Add(Key(line))) lines.Add(line); }

        public void Save() { Write(lines.ToArray()); }

        // A pasta do "desfazer" só pode ser gravada por Administradores e pelo Sistema
        // (ProgramData deixa qualquer usuário criar arquivos; aqui isso é bloqueado).
        // Só a pasta do programa tem as permissões ajustadas, nunca o próprio ProgramData.
        static void Write(string[] content)
        {
            SecureFiles.AppFolder();
            File.WriteAllLines(FilePath, content, Encoding.UTF8);
            try
            {
                var fs = File.GetAccessControl(FilePath);
                fs.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                File.SetAccessControl(FilePath, fs);
            }
            catch { }
        }

        // Traz o "desfazer" gravado por uma versão anterior do programa, que ficava em outra pasta do ProgramData.
        // O arquivo antigo é renomeado (não apagado), para não ser trazido de novo depois de desfeito.
        public static void ImportPrevious()
        {
            try
            {
                if (Exists) return;
                string old = FindPrevious(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
                if (old == null) return;
                Write(File.ReadAllLines(old, Encoding.UTF8));
                File.Move(old, old + ".importado");
            }
            catch { }
        }

        // Procura em <base>\*\*\ e só aceita arquivo que, junto com as duas pastas acima dele,
        // apenas administradores possam alterar. Havendo mais de um, vale o mais recente.
        static string FindPrevious(string baseDir)
        {
            string found = null;
            foreach (var parent in SubFolders(baseDir))
                foreach (var dir in SubFolders(parent))
                {
                    string file = Path.Combine(dir, "otimizacao-desfazer.txt");
                    if (!File.Exists(file) || SecureFiles.IsReparse(file)) continue;
                    if (SecureFiles.WritableByNonAdmins(parent) || SecureFiles.WritableByNonAdmins(dir) || SecureFiles.WritableByNonAdmins(file)) continue;
                    if (found == null || File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(found)) found = file;
                }
            return found;
        }

        static IEnumerable<string> SubFolders(string path)
        {
            var list = new List<string>();
            try { foreach (var d in Directory.GetDirectories(path)) if (!SecureFiles.IsReparse(d)) list.Add(d); }
            catch { }
            return list;
        }

        // Confia no arquivo só se ele e a pasta forem do Administradores/Sistema e ninguém mais puder gravar na pasta.
        public static bool Trusted()
        {
            try
            {
                Func<IdentityReference, bool> privileged = id =>
                {
                    var s = id as SecurityIdentifier; if (s == null) return false;
                    return s.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || s.IsWellKnown(WellKnownSidType.LocalSystemSid) || s.IsWellKnown(WellKnownSidType.CreatorOwnerSid);
                };
                if (!privileged(File.GetAccessControl(FilePath).GetOwner(typeof(SecurityIdentifier)))) return false;
                var ds = Directory.GetAccessControl(Folder);
                if (!privileged(ds.GetOwner(typeof(SecurityIdentifier)))) return false;
                const FileSystemRights write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes;
                foreach (FileSystemAccessRule r in ds.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & write) != 0 && !privileged(r.IdentityReference)) return false;
                foreach (FileSystemAccessRule r in File.GetAccessControl(FilePath).GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & write) != 0 && !privileged(r.IdentityReference)) return false;
                return true;
            }
            catch { return false; }
        }

        // nenhum campo pode quebrar a linha ou criar campos novos (nomes vindos do registro do usuário, por exemplo)
        static string F(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }
        static readonly System.Text.RegularExpressions.Regex SvcName = new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_.\-]{1,256}$");
        static readonly System.Text.RegularExpressions.Regex Guid = new System.Text.RegularExpressions.Regex(@"^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$");

        public void Service(string name, string start, string delayed) { Add("svc\t" + F(name) + "\t" + F(start) + "\t" + F(delayed)); }
        public void Power(string guid) { Add("power\t" + F(guid)); }
        public void Hibernate(string enabled) { Add("hib\t" + F(enabled)); }

        public void RegValue(string root, string path, string name, object old, RegistryValueKind kind)
        {
            string v;
            if (old == null) v = "<none>";
            else if (kind == RegistryValueKind.Binary) v = "bin:" + Convert.ToBase64String((byte[])old);
            else if (kind == RegistryValueKind.DWord || kind == RegistryValueKind.QWord) v = (kind == RegistryValueKind.DWord ? "dw:" : "qw:") + Convert.ToInt64(old);
            else if (kind == RegistryValueKind.ExpandString) v = "ex:" + Convert.ToString(old);
            else v = "sz:" + Convert.ToString(old);
            Add("reg\t" + F(root) + "\t" + F(path) + "\t" + F(name) + "\t" + F(v));
        }

        static RegistryKey Root(string name) { return name == "HKU" ? Registry.Users : Reg.LM(); }

        static string ScMode(string start, string delayed)
        {
            if (start == "2") return delayed == "1" ? "delayed-auto" : "auto";
            if (start == "3") return "demand";
            if (start == "4") return "disabled";
            return null;
        }

        // Volta tudo como estava, na ordem inversa.
        public static void Restore(LogBox log)
        {
            if (!Exists) { log.Warn(L.T("Não há otimização para desfazer nesta máquina.")); return; }
            if (!Trusted())
            {
                log.Err(L.T("O arquivo de desfazer não foi criado pelo Manager IA como administrador (dono ou permissões diferentes). Por segurança ele não foi aplicado: ") + FilePath);
                return;
            }
            var all = new List<string>(File.ReadAllLines(FilePath, Encoding.UTF8));
            all.Reverse();
            foreach (var line in all)
            {
                if (line.Length == 0) continue;
                var p = line.Split('\t');
                try
                {
                    // cada tipo de linha tem campos fixos e valores conferidos antes de virar comando ou registro
                    if (p[0] == "svc")
                    {
                        if (p.Length != 4 || !SvcName.IsMatch(p[1])) { log.Warn(L.T("  Linha ignorada (formato inválido)")); continue; }
                        string mode = ScMode(p[2], p[3]);
                        if (mode == null) continue;
                        Shell.Run(Shell.Sys("sc.exe"), "config " + p[1] + " start= " + mode, null);
                        log.Line(L.T("  Serviço ") + p[1] + L.T(" voltou para \"") + mode + "\"");
                    }
                    else if (p[0] == "power")
                    {
                        if (p.Length != 2 || !Guid.IsMatch(p[1])) { log.Warn(L.T("  Linha ignorada (formato inválido)")); continue; }
                        Shell.Run(Shell.Sys("powercfg.exe"), "/setactive " + p[1], null);
                        log.Line(L.T("  Plano de energia original restaurado"));
                    }
                    else if (p[0] == "hib")
                    {
                        if (p[1] == "1") { Shell.Run(Shell.Sys("powercfg.exe"), "/h on", null); log.Line(L.T("  Hibernação e inicialização rápida religadas")); }
                    }
                    else if (p[0] == "reg")
                    {
                        if (p.Length != 5 || (p[1] != "HKU" && p[1] != "HKLM")) { log.Warn(L.T("  Linha ignorada (formato inválido)")); continue; }
                        using (var k = Root(p[1]).CreateSubKey(p[2]))
                        {
                            string v = p[4];
                            if (v == "<none>") k.DeleteValue(p[3], false);
                            else if (v.StartsWith("bin:")) k.SetValue(p[3], Convert.FromBase64String(v.Substring(4)), RegistryValueKind.Binary);
                            else if (v.StartsWith("dw:")) k.SetValue(p[3], (int)long.Parse(v.Substring(3)), RegistryValueKind.DWord);
                            else if (v.StartsWith("qw:")) k.SetValue(p[3], long.Parse(v.Substring(3)), RegistryValueKind.QWord);
                            else if (v.StartsWith("ex:")) k.SetValue(p[3], v.Substring(3), RegistryValueKind.ExpandString);
                            else k.SetValue(p[3], v.Substring(3), RegistryValueKind.String);
                        }
                    }
                }
                catch (Exception ex) { log.Err(L.T("  Não foi possível desfazer: ") + line.Split('\t')[0] + " " + (p.Length > 1 ? p[1] : "") + " (" + ex.Message + ")"); }
            }
            File.Move(FilePath, FilePath.Replace(".txt", "-desfeito-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt"));
            log.Ok(L.T("Configuração original restaurada. Reinicie a máquina para concluir."));
            SessionLog.Change(L.T("Otimização"), L.T("Otimização desfeita (configuração original restaurada)"));
        }
    }

    static class Optimizer
    {
        // ---------- utilitários ----------

        static void SetReg(OptContext c, bool user, string path, string name, object value, RegistryValueKind kind)
        {
            string full = user ? c.UserRoot + path : path;
            RegistryKey root = user ? Registry.Users : Reg.LM();
            using (var k = root.CreateSubKey(full))
            {
                object old = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                RegistryValueKind ok = old == null ? RegistryValueKind.Unknown : k.GetValueKind(name);
                c.Undo.RegValue(user ? "HKU" : "HKLM", full, name, old, ok);
                k.SetValue(name, value, kind);
            }
        }

        static void Dw(OptContext c, bool user, string path, string name, int v) { SetReg(c, user, path, name, v, RegistryValueKind.DWord); }

        static bool SetService(OptContext c, string name, string mode)
        {
            string key = @"SYSTEM\CurrentControlSet\Services\" + name;
            string start, delayed;
            using (var lm = Reg.LM())
            using (var k = lm.OpenSubKey(key))
            {
                if (k == null) { c.Log.Line("    " + name + L.T(": não existe nesta máquina")); return false; }
                start = Convert.ToString(k.GetValue("Start", ""));
                delayed = Convert.ToString(k.GetValue("DelayedAutostart", "0"));
            }
            if ((mode == "disabled" && start == "4") || (mode == "delayed-auto" && start == "2" && delayed == "1"))
            { c.Log.Line("    " + name + L.T(": já estava assim")); return false; }
            c.Undo.Service(name, start, delayed);
            int code = Shell.Run(Shell.Sys("sc.exe"), "config " + name + " start= " + mode, null);
            if (code != 0) { c.Log.Warn("    " + name + L.T(": o Windows recusou a mudança (código ") + code + ")"); return false; }
            if (mode == "disabled") Svc.Stop(name, null);
            c.Log.Line("    " + name + ": " + (mode == "disabled" ? L.T("desativado") : L.T("início atrasado")));
            return true;
        }

        static void Services(OptContext c, string label, string mode, params string[] names)
        {
            int n = 0;
            foreach (var s in names) if (SetService(c, s, mode)) n++;
            if (n > 0) SessionLog.Change(L.T("Otimização"), label + ": " + n + L.T(" serviço(s) ") + (mode == "disabled" ? L.T("desativado(s)") : L.T("com início atrasado")) + " (" + string.Join(", ", names) + ")");
        }

        static void Run(OptContext c, string exe, string args, Encoding enc)
        {
            Shell.Run(Shell.Sys(exe), args, line =>
            {
                string t = line.Replace("\0", "").Trim();
                if (t.Length < 3 || t.StartsWith("[") || Regex.IsMatch(t, @"^\d+([.,]\d+)?\s*%")) return; // barras de progresso
                c.Log.Line("    " + t);
            }, enc ?? Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage));
        }

        // O Windows tem trabalho para fazer no próximo reinício? (deixa o reinício lento e às vezes duplo)
        public static string PendingServicing()
        {
            var r = new List<string>();
            using (var lm = Reg.LM())
            {
                if (Reg.SubKeys(lm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending").Length > 0
                    || lm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") != null)
                    r.Add(L.T("componentes do Windows"));
                if (lm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") != null)
                    r.Add("Windows Update");
                using (var k = lm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager"))
                    if (k != null && k.GetValue("PendingFileRenameOperations") != null) r.Add(L.T("arquivos a substituir"));
            }
            return string.Join(", ", r.ToArray());
        }

        public static bool HasBattery()
        {
            foreach (var b in Wmi.Query("SELECT BatteryStatus FROM Win32_Battery")) return true;
            return false;
        }

        // ---------- ponto de restauração ----------

        public static bool RestorePoint(LogBox log)
        {
            string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
            object oldFreq = null;
            try
            {
                using (var lm = Reg.LM())
                using (var k = lm.CreateSubKey(key))
                {
                    oldFreq = k.GetValue("SystemRestorePointCreationFrequency");
                    k.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord); // permite mais de um no mesmo dia
                }
                using (var mc = new ManagementClass(@"\\.\root\default", "SystemRestore", null))
                {
                    Func<uint> create = () =>
                    {
                        var inP = mc.GetMethodParameters("CreateRestorePoint");
                        inP["Description"] = "Manager IA - antes da otimização";
                        inP["RestorePointType"] = 12;
                        inP["EventType"] = 100;
                        var outP = mc.InvokeMethod("CreateRestorePoint", inP, null);
                        return Convert.ToUInt32(outP["ReturnValue"]);
                    };
                    uint rv = create();
                    if (rv != 0)
                    {
                        log.Line(L.T("  A Restauração do Sistema estava desligada no disco do Windows. Ligando…"));
                        string drive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                        var en = mc.GetMethodParameters("Enable");
                        en["Drive"] = drive;
                        mc.InvokeMethod("Enable", en, null);
                        rv = create();
                    }
                    if (rv == 0) { log.Ok(L.T("  ✓ Ponto de restauração criado")); SessionLog.Change(L.T("Otimização"), L.T("Ponto de restauração criado antes da otimização")); return true; }
                    log.Warn(L.T("  Não foi possível criar o ponto de restauração (código ") + rv + ").");
                    return false;
                }
            }
            catch (Exception ex) { log.Warn(L.T("  Não foi possível criar o ponto de restauração: ") + ex.Message); return false; }
            finally
            {
                try
                {
                    using (var lm = Reg.LM())
                    using (var k = lm.CreateSubKey(key))
                    {
                        if (oldFreq == null) k.DeleteValue("SystemRestorePointCreationFrequency", false);
                        else k.SetValue("SystemRestorePointCreationFrequency", oldFreq, RegistryValueKind.DWord);
                    }
                }
                catch { }
            }
        }

        // ---------- itens ----------

        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

        static string ActivePlan()
        {
            string guid = "";
            Shell.Run(Shell.Sys("powercfg.exe"), "/getactivescheme", l =>
            {
                var m = Regex.Match(l, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                if (m.Success) guid = m.Value.ToLowerInvariant();
            });
            return guid;
        }

        static void Power(OptContext c)
        {
            string cur = ActivePlan();
            string target = c.Notebook ? Balanced : HighPerf;
            if (cur == target) { c.Log.Line(L.T("    O plano de energia já estava certo")); return; }
            if (cur.Length > 0) c.Undo.Power(cur);
            int code = Shell.Run(Shell.Sys("powercfg.exe"), "/setactive " + target, null);
            if (code != 0 && !c.Notebook)
            {
                // alguns notebooks/PCs novos não têm o plano Alto desempenho: cria uma cópia dele
                string created = "";
                Shell.Run(Shell.Sys("powercfg.exe"), "-duplicatescheme " + HighPerf, l =>
                {
                    var m = Regex.Match(l, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                    if (m.Success) created = m.Value;
                });
                if (created.Length > 0) code = Shell.Run(Shell.Sys("powercfg.exe"), "/setactive " + created, null);
            }
            if (code == 0)
            {
                c.Log.Line(L.T("    Plano ") + (c.Notebook ? L.T("Equilibrado (notebook)") : L.T("Alto desempenho")) + L.T(" ativado"));
                SessionLog.Change(L.T("Otimização"), L.T("Plano de energia: ") + (c.Notebook ? L.T("Equilibrado") : L.T("Alto desempenho")));
            }
            else c.Log.Warn(L.T("    Não foi possível trocar o plano de energia"));
        }

        static void Visual(OptContext c)
        {
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3);
            SetReg(c, true, @"Control Panel\Desktop", "UserPreferencesMask", new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 }, RegistryValueKind.Binary);
            SetReg(c, true, @"Control Panel\Desktop", "FontSmoothing", "2", RegistryValueKind.String);           // mantém fonte suavizada
            SetReg(c, true, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", RegistryValueKind.String);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "IconsOnly", 0);             // mantém miniaturas
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ListviewAlphaSelect", 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ListviewShadow", 0);
            Dw(c, true, @"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
            c.Log.Line(L.T("    Animações e transparência desligadas (fonte suavizada e miniaturas mantidas)"));
            SessionLog.Change(L.T("Otimização"), L.T("Efeitos visuais ajustados para desempenho"));
        }

        static void Ads(OptContext c)
        {
            string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
            foreach (var v in new[] { "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-353694Enabled",
                                      "SubscribedContent-353696Enabled", "SubscribedContent-310093Enabled", "SubscribedContent-338393Enabled",
                                      "SystemPaneSuggestionsEnabled", "SilentInstalledAppsEnabled", "SoftLandingEnabled", "PreInstalledAppsEnabled", "OemPreInstalledAppsEnabled" })
                Dw(c, true, cdm, v, 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 0);
            Dw(c, true, @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0);
            c.Log.Line(L.T("    Dicas, sugestões e anúncios desligados"));
            SessionLog.Change(L.T("Otimização"), L.T("Dicas, sugestões e anúncios do Windows desligados"));
        }

        static void Widgets(OptContext c)
        {
            Dw(c, false, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);                    // Windows 11
            Dw(c, false, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0);            // Windows 10
            c.Log.Line(L.T("    Widgets e notícias da barra de tarefas desligados"));
            SessionLog.Change(L.T("Otimização"), L.T("Widgets e notícias da barra de tarefas desligados"));
        }

        static void Hibernation(OptContext c)
        {
            string cur = Reg.Get(Reg.LM(), @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");
            if (cur == "0") { c.Log.Line(L.T("    A hibernação já estava desligada")); return; }
            string hib = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "hiberfil.sys");
            long size = 0;
            foreach (var e in FS.List(Path.GetPathRoot(hib))) if (e.Name.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)) size = e.Size;
            c.Undo.Hibernate("1");
            Shell.Run(Shell.Sys("powercfg.exe"), "/h off", null);
            c.Log.Line(L.T("    Hibernação e inicialização rápida desligadas") + (size > 0 ? " (" + Ui.Size(size) + L.T(" liberados)") : ""));
            SessionLog.Change(L.T("Otimização"), L.T("Hibernação e inicialização rápida desligadas") + (size > 0 ? " (" + Ui.Size(size) + L.T(" liberados)") : ""));
        }

        static void Delivery(OptContext c)
        {
            Dw(c, false, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 1);
            c.Log.Line(L.T("    O Windows Update só compartilha atualizações na rede local, não pela internet"));
            SessionLog.Change(L.T("Otimização"), L.T("Otimização de entrega do Windows Update limitada à rede local"));
        }

        static void QuickClean(OptContext c)
        {
            long total = 0;
            foreach (var ci in Cleaner.Items(c.User))
            {
                if (ci.Id != "tmpu" && ci.Id != "tmpw" && ci.Id != "bin" && ci.Id != "wu") continue;
                long f = 0;
                try { f = ci.Run(c.Log); } catch (Exception ex) { c.Log.Warn("    " + ci.Name + ": " + ex.Message); }
                total += f;
                c.Log.Line("    " + ci.Name + ": " + Ui.Size(f));
            }
            SessionLog.Change(L.T("Otimização"), L.T("Limpeza rápida: ") + Ui.Size(total) + L.T(" liberados"));
        }

        public static List<OptItem> Items(bool notebook, bool systemHdd, int build)
        {
            var r = new List<OptItem>();
            Func<string, string, string, string, bool, bool, Action<OptContext>, OptItem> add = (id, grp, name, detail, rec, weak, apply) =>
            {
                var it = new OptItem { Id = id, Group = grp, Name = name, Detail = detail, Recommended = rec, Weak = weak, Apply = apply };
                r.Add(it); return it;
            };
            string D = L.T("Desempenho"), S = L.T("Serviços"), R = L.T("Reparo e saúde");

            add("power", D, L.T("Plano de energia"), notebook ? L.T("Equilibrado (notebook, para não gastar a bateria)") : L.T("Alto desempenho"), true, true, Power);
            add("visual", D, L.T("Efeitos visuais"), L.T("Tira animações e transparência; mantém fonte suavizada e miniaturas"), false, true, Visual);
            add("ads", D, L.T("Dicas, sugestões e anúncios"), L.T("Desliga apps sugeridos, dicas e conteúdo patrocinado no Iniciar"), true, true, Ads);
            add("widgets", D, L.T("Widgets e notícias"), L.T("Desliga os widgets/notícias da barra de tarefas (consomem memória)"), true, true, Widgets);
            var hib = add("hiber", D, L.T("Hibernação e inicialização rápida"), L.T("Libera o hiberfil.sys e evita travamentos depois de \"desligar\""), true, true, Hibernation);
            if (notebook) hib.NotApplicable = L.T("Não se aplica a notebook");
            add("delivery", D, L.T("Otimização de entrega"), L.T("Impede a máquina de enviar atualizações para outros PCs pela internet"), true, true, Delivery);

            add("telemetry", S, L.T("Telemetria"), L.T("DiagTrack e dmwappushservice (enviam dados de uso para a Microsoft)"), true, true,
                c => Services(c, L.T("Telemetria"), "disabled", "DiagTrack", "dmwappushservice"));
            add("xbox", S, "Xbox", L.T("4 serviços do Xbox (máquina de trabalho sem jogos)"), true, true,
                c => Services(c, "Xbox", "disabled", "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc"));
            add("misc", S, L.T("Serviços pouco usados"), L.T("Mapas offline, demonstração de loja, compartilhamento do Media Player, Windows Insider"), true, true,
                c => Services(c, L.T("Serviços pouco usados"), "disabled", "MapsBroker", "RetailDemo", "WMPNetworkSvc", "wisvc"));
            add("fax", S, "Fax", L.T("Serviço de fax"), true, true, c => Services(c, "Fax", "disabled", "Fax"));
            add("remreg", S, L.T("Registro remoto"), L.T("Desativar também melhora a segurança"), true, true, c => Services(c, L.T("Registro remoto"), "disabled", "RemoteRegistry"));
            var sm = add("sysmain", S, "SysMain (Superfetch)", L.T("Com HD, causa o disco em 100%"), systemHdd, systemHdd, c => Services(c, "SysMain", "disabled", "SysMain"));
            if (!systemHdd) sm.NotApplicable = L.T("Não necessário: o Windows está num SSD");
            add("wsearch", S, L.T("Windows Search (indexação)"), L.T("Início atrasado. Não desativa: a busca do Outlook depende dele"), false, true,
                c => Services(c, "Windows Search", "delayed-auto", "WSearch"));

            add("dismclean", R, L.T("Limpar componentes do Windows"), L.T("DISM /StartComponentCleanup (reduz a pasta WinSxS). Pode deixar o reinício mais demorado"), true, true, c =>
            {
                Run(c, "dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", null);
                SessionLog.Change(L.T("Otimização"), L.T("Limpeza de componentes do Windows (DISM)"));
            });
            add("repair", R, L.T("Reparar arquivos do Windows"), L.T("DISM /RestoreHealth + sfc /scannow (10 a 30 min)"), false, false, c =>
            {
                c.Log.Line("    DISM /RestoreHealth…");
                Run(c, "dism.exe", "/Online /Cleanup-Image /RestoreHealth", null);
                c.Log.Line("    sfc /scannow…");
                Run(c, "sfc.exe", "/scannow", Encoding.Unicode);
                SessionLog.Change(L.T("Otimização"), L.T("Reparo dos arquivos do Windows (DISM RestoreHealth + sfc)"));
            });
            add("chkdsk", R, L.T("Verificar erros no disco"), build >= 9200 ? L.T("chkdsk /scan (só leitura, com a máquina ligada)") : L.T("chkdsk só leitura"), true, true, c =>
            {
                string drv = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                Run(c, "chkdsk.exe", drv + (build >= 9200 ? " /scan" : ""), null);
            });
            add("dns", R, L.T("Limpar o cache de DNS"), L.T("ipconfig /flushdns (não derruba conexões)"), true, true, c =>
            {
                Run(c, "ipconfig.exe", "/flushdns", null);
                SessionLog.Change(L.T("Otimização"), L.T("Cache de DNS limpo"));
            });
            add("clean", R, L.T("Limpeza rápida"), L.T("Temporários, lixeira e cache do Windows Update"), true, true, QuickClean);
            add("defrag", R, L.T("Otimizar disco"), L.T("TRIM no SSD / desfragmentação no HD"), true, true, c => DiskOptimizer.Run(c.Log));
            return r;
        }
    }

    // ---------- programas que abrem com o Windows ----------

    class StartupEntry
    {
        public string Name = "", Source = "", Command = "";
        public string ApprovedRoot = "", ApprovedPath = "";   // onde o Windows guarda ligado/desligado (como o Gerenciador de Tarefas)
        public bool Enabled, Locked;
    }

    static class Startup
    {
        static readonly Regex Protected = new Regex("SecurityHealth|Windows Defender|MsMpEng|ESET|egui|ekrn|PawnIO", RegexOptions.IgnoreCase);
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static bool Supported { get { return UserContext.Get().Build >= 9200; } }

        static bool IsEnabled(RegistryKey root, string path, string name)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                {
                    var b = k == null ? null : k.GetValue(name) as byte[];
                    return b == null || b.Length == 0 || (b[0] & 1) == 0;
                }
            }
            catch { return true; }
        }

        public static List<StartupEntry> List(UserContext u)
        {
            var r = new List<StartupEntry>();
            Action<RegistryKey, string, string, string, string> fromRun = (root, path, source, apRoot, apPath) =>
            {
                try
                {
                    using (var k = root.OpenSubKey(path))
                    {
                        if (k == null) return;
                        foreach (var n in k.GetValueNames())
                        {
                            if (n.Length == 0) continue;
                            var e = new StartupEntry { Name = n, Source = source, Command = Convert.ToString(k.GetValue(n)), ApprovedRoot = apRoot, ApprovedPath = apPath };
                            e.Enabled = IsEnabled(apRoot == "HKU" ? Registry.Users : Reg.LM(), apPath, n);
                            e.Locked = Protected.IsMatch(n + " " + e.Command);
                            r.Add(e);
                        }
                    }
                }
                catch { }
            };
            string su = u.Sid + "\\";
            fromRun(Registry.Users, su + Run, L.T("Usuário (registro)"), "HKU", su + Approved + "Run");
            using (var lm = Reg.LM()) fromRun(lm, Run, L.T("Todos os usuários (registro)"), "HKLM", Approved + "Run");
            using (var lm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)) fromRun(lm32, Run, L.T("Todos os usuários (32 bits)"), "HKLM", Approved + "Run32");

            Action<string, string, string, string> fromFolder = (dir, source, apRoot, apPath) =>
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir))
                {
                    string n = Path.GetFileName(f);
                    if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var e = new StartupEntry { Name = Path.GetFileNameWithoutExtension(f), Source = source, Command = f, ApprovedRoot = apRoot, ApprovedPath = apPath };
                    e.Enabled = IsEnabled(apRoot == "HKU" ? Registry.Users : Reg.LM(), apPath, n);
                    e.Locked = Protected.IsMatch(n);
                    e.Name = n; // o valor no registro usa o nome do arquivo
                    r.Add(e);
                }
            };
            if (u.ProfilePath.Length > 0)
                fromFolder(Path.Combine(u.ProfilePath, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup"), L.T("Usuário (pasta Inicializar)"), "HKU", su + Approved + "StartupFolder");
            fromFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), L.T("Todos os usuários (pasta Inicializar)"), "HKLM", Approved + "StartupFolder");
            r.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return r;
        }

        // Liga/desliga do mesmo jeito que o Gerenciador de Tarefas (reversível).
        public static void Set(StartupEntry e, bool enable, UndoLog undo, LogBox log)
        {
            RegistryKey root = e.ApprovedRoot == "HKU" ? Registry.Users : Reg.LM();
            using (var k = root.CreateSubKey(e.ApprovedPath))
            {
                object old = k.GetValue(e.Name);
                undo.RegValue(e.ApprovedRoot, e.ApprovedPath, e.Name, old, old == null ? RegistryValueKind.Unknown : RegistryValueKind.Binary);
                var b = new byte[12];
                b[0] = (byte)(enable ? 2 : 3);
                if (!enable) Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()), 0, b, 4, 8);
                k.SetValue(e.Name, b, RegistryValueKind.Binary);
            }
            log.Line("    " + e.Name + ": " + (enable ? L.T("volta a abrir com o Windows") : L.T("não abre mais com o Windows")));
            SessionLog.Change(L.T("Otimização"), L.T("Inicialização: ") + e.Name + (enable ? L.T(" reativado") : L.T(" desativado")));
        }
    }
}
