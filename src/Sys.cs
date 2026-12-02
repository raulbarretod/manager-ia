using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace ManagerIA
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public FILETIME ftCreationTime;
            public FILETIME ftLastAccessTime;
            public FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData, int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);
        [DllImport("kernel32.dll")]
        public static extern bool FindClose(IntPtr hFindFile);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFileW(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool RemoveDirectoryW(string lpPathName);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetFileAttributesW(string lpFileName, uint dwFileAttributes);
        [DllImport("kernel32.dll")]
        public static extern uint WTSGetActiveConsoleSessionId();

        public static readonly IntPtr Invalid = new IntPtr(-1);
    }

    static class FS
    {
        const uint AttrReadOnly = 0x1, AttrDir = 0x10, AttrReparse = 0x400, AttrOffline = 0x1000, AttrRecall = 0x400000;
        const uint TagMountPoint = 0xA0000003, TagSymlink = 0xA000000C;

        public struct Entry
        {
            public string Name; public uint Attr; public uint Tag; public long Size; public DateTime WriteUtc;
            public bool IsDir { get { return (Attr & AttrDir) != 0; } }
            public bool IsReparse { get { return (Attr & AttrReparse) != 0; } }
            // junção ou link simbólico: nunca seguir (pode apontar para fora da pasta)
            public bool IsLink { get { return IsReparse && (Tag == TagMountPoint || Tag == TagSymlink); } }
            // arquivo da nuvem que não está baixado (não ocupa espaço no disco)
            public bool IsCloudOnly { get { return (Attr & (AttrOffline | AttrRecall)) != 0; } }
        }

        public class DelResult { public long Bytes; public int Files; public int Failed; }

        public static string LP(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
            return @"\\?\" + p;
        }

        public static string Join(string dir, string name)
        {
            return dir.EndsWith("\\") ? dir + name : dir + "\\" + name;
        }

        public static List<Entry> List(string dir)
        {
            bool ok; return List(dir, out ok);
        }

        public static List<Entry> List(string dir, out bool ok)
        {
            var r = new List<Entry>();
            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileExW(LP(Join(dir, "*")), 1, out fd, 0, IntPtr.Zero, 2);
            if (h == Native.Invalid)
            {
                int err = Marshal.GetLastWin32Error();
                ok = err == 2 || err == 18;
                return r;
            }
            ok = true;
            try
            {
                do
                {
                    string n = fd.cFileName;
                    if (n == "." || n == "..") continue;
                    var e = new Entry();
                    e.Name = n; e.Attr = fd.dwFileAttributes;
                    e.Tag = (e.Attr & AttrReparse) != 0 ? fd.dwReserved0 : 0;
                    e.Size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    long ft = ((long)(uint)fd.ftLastWriteTime.dwHighDateTime << 32) | (uint)fd.ftLastWriteTime.dwLowDateTime;
                    try { e.WriteUtc = DateTime.FromFileTimeUtc(ft); } catch { e.WriteUtc = DateTime.MinValue; }
                    r.Add(e);
                } while (Native.FindNextFileW(h, out fd));
            }
            finally { Native.FindClose(h); }
            return r;
        }

        public static long DirSize(string dir) { return DirSize(dir, null); }

        public static long DirSize(string dir, Func<Entry, bool> fileFilter)
        {
            long t = 0;
            foreach (var e in List(dir))
            {
                if (e.IsDir) { if (!e.IsLink) t += DirSize(Join(dir, e.Name), fileFilter); }
                else if (fileFilter == null || fileFilter(e)) t += e.Size;
            }
            return t;
        }

        // ---------- exclusão segura (o programa roda como administrador) ----------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, StringBuilder buf, uint len, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, int cls, ref byte deleteFile, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);
        [StructLayout(LayoutKind.Sequential)]
        struct BY_HANDLE_FILE_INFORMATION { public uint Attr; public FILETIME C, A, W; public uint Vol, SizeHigh, SizeLow, Links, IdxHigh, IdxLow; }

        const uint DELETE = 0x10000, READ_ATTR = 0x80, SHARE_ALL = 7, OPEN_EXISTING = 3, BACKUP_SEMANTICS = 0x02000000, OPEN_REPARSE = 0x00200000;

        // Caminho real (já resolvidas junções e links) de um item aberto; null se não abrir.
        static string FinalPath(Microsoft.Win32.SafeHandles.SafeFileHandle h)
        {
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n >= sb.Capacity) return null;
            var s = sb.ToString();
            return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s;
        }

        public static string FinalPathOf(string path)
        {
            using (var h = CreateFileW(LP(path), READ_ATTR, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, BACKUP_SEMANTICS, IntPtr.Zero))
                return h.IsInvalid ? null : FinalPath(h);
        }

        static bool Under(string final, string root)
        {
            return final != null && final.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // Abre o próprio item (sem seguir link), confere que ele ainda está dentro da pasta raiz e não virou link, e apaga pelo handle.
        static bool DeleteByHandle(string path, string rootFinal, bool isDir)
        {
            using (var h = CreateFileW(LP(path), DELETE | READ_ATTR, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, OPEN_REPARSE | (isDir ? BACKUP_SEMANTICS : 0), IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                BY_HANDLE_FILE_INFORMATION info;
                if (!GetFileInformationByHandle(h, out info) || (info.Attr & AttrReparse) != 0) return false;
                if (!Under(FinalPath(h), rootFinal)) return false;
                byte del = 1;
                return SetFileInformationByHandle(h, 4 /* FileDispositionInfo */, ref del, 1);
            }
        }

        // Apaga o conteúdo da pasta (não a pasta). Nunca segue junções/links e nunca apaga arquivos da nuvem.
        // Se a própria pasta (ou um caminho acima dela) foi trocada por um atalho para outro lugar, não apaga nada.
        public static void DeleteContents(string dir, Func<Entry, bool> fileFilter, bool removeEmptyDirs, DelResult r)
        {
            string final = FinalPathOf(dir);
            if (final == null) return;
            string expected;
            try { expected = Path.GetFullPath(dir).TrimEnd('\\'); } catch { return; }
            if (!string.Equals(final.TrimEnd('\\'), expected, StringComparison.OrdinalIgnoreCase)) return; // redirecionada
            DeleteTree(dir, final, final, fileFilter, removeEmptyDirs, r);
        }

        static void DeleteTree(string dir, string dirFinal, string rootFinal, Func<Entry, bool> fileFilter, bool removeEmptyDirs, DelResult r)
        {
            foreach (var e in List(dir))
            {
                string p = Join(dir, e.Name);
                if (e.IsReparse) continue;
                if (e.IsDir)
                {
                    // a subpasta precisa continuar sendo a mesma subpasta real (não trocada por junção depois da listagem)
                    string sub = FinalPathOf(p);
                    if (sub == null || !string.Equals(sub, Join(dirFinal, e.Name), StringComparison.OrdinalIgnoreCase)) continue;
                    DeleteTree(p, sub, rootFinal, fileFilter, removeEmptyDirs, r);
                    if (removeEmptyDirs) DeleteByHandle(p, rootFinal, true);
                }
                else
                {
                    if (fileFilter != null && !fileFilter(e)) continue;
                    if ((e.Attr & AttrReadOnly) != 0 && Under(FinalPathOf(p), rootFinal)) Native.SetFileAttributesW(LP(p), 0x80);
                    if (DeleteByHandle(p, rootFinal, false)) { r.Bytes += e.Size; r.Files++; }
                    else r.Failed++;
                }
            }
        }
    }

    static class Wmi
    {
        public static List<ManagementObject> Query(string q) { return Query(@"root\cimv2", q); }

        public static List<ManagementObject> Query(string scope, string q)
        {
            var r = new List<ManagementObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(scope, q))
                    foreach (ManagementObject o in s.Get()) r.Add(o);
            }
            catch { }
            return r;
        }

        public static string Str(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? "" : v.ToString().Trim(); } catch { return ""; }
        }

        public static long Long(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? 0 : Convert.ToInt64(v); } catch { return 0; }
        }

        public static bool Bool(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v != null && Convert.ToBoolean(v); } catch { return false; }
        }
    }

    static class Reg
    {
        public static RegistryKey LM()
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        }

        public static string Get(RegistryKey root, string path, string name)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                {
                    if (k == null) return "";
                    var v = k.GetValue(name);
                    return v == null ? "" : v.ToString();
                }
            }
            catch { return ""; }
        }

        public static string[] SubKeys(RegistryKey root, string path)
        {
            try
            {
                using (var k = root.OpenSubKey(path)) return k == null ? new string[0] : k.GetSubKeyNames();
            }
            catch { return new string[0]; }
        }
    }

    static class Shell
    {
        public static int Run(string file, string args, Action<string> onLine)
        {
            return Run(file, args, onLine, Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage));
        }

        public static int Run(string file, string args, Action<string> onLine, Encoding enc)
        {
            var psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            // processos filhos nunca procuram programas na pasta atual (que pode ser gravável por um usuário comum)
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.EnvironmentVariables["NoDefaultCurrentDirectoryInExePath"] = "1";
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc;
            using (var p = new Process())
            {
                p.StartInfo = psi;
                DataReceivedEventHandler h = delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null || onLine == null) return;
                    var t = e.Data.Trim();
                    if (t.Length > 0) onLine(t);
                };
                p.OutputDataReceived += h; p.ErrorDataReceived += h;
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static int Cmd(string command, Action<string> onLine)
        {
            return Run(Sys("cmd.exe"), "/c " + command, onLine);
        }

        public static string Sys(string exe) { return Path.Combine(Environment.SystemDirectory, exe); }
        public static string Explorer { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); } }
    }

    static class Svc
    {
        public static void Stop(string name, LogBox log)
        {
            try
            {
                using (var s = new ServiceController(name))
                {
                    if (s.Status != ServiceControllerStatus.Stopped)
                    {
                        s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
                    }
                }
            }
            catch (Exception ex) { if (log != null) log.Line(L.T("  Aviso ao parar o serviço ") + name + ": " + ex.Message); }
        }

        public static void Start(string name, LogBox log)
        {
            try
            {
                using (var s = new ServiceController(name))
                {
                    if (s.Status != ServiceControllerStatus.Running)
                    {
                        s.Start(); s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
                    }
                }
            }
            catch (Exception ex) { if (log != null) log.Line(L.T("  Aviso ao iniciar o serviço ") + name + ": " + ex.Message); }
        }
    }

    // Usuário logado na máquina (dono do explorer.exe da sessão do console),
    // que pode ser diferente da conta que abriu o ManagerIA como administrador.
    class UserContext
    {
        public string Machine = "", UserName = "", ShortName = "", Sid = "", ProfilePath = "", Email = "", AccountType = "", Tenant = "";
        public string WindowsName = "", EditionId = "";
        public int Build;
        public List<string> OfficeEmails = new List<string>();

        static UserContext cur;
        static readonly object lk = new object();

        static volatile int gen;
        public static UserContext Get()
        {
            lock (lk)
            {
                var c = cur;
                if (c != null) return c;
                int g = gen;
                c = Load();
                if (g == gen) cur = c;
                return c;
            }
        }
        // Sem lock: não espera uma leitura em andamento (ela é descartada).
        public static void Reset() { gen++; cur = null; }

        // Nome da organização no Entra ID lido do registro (Unicode: mantém acentos, ex.: "São João").
        // A saída do dsregcmd vem em código de página que varia entre máquinas e estraga os acentos.
        public static string TenantName()
        {
            try
            {
                var lm = Reg.LM();
                string cdj = @"SYSTEM\CurrentControlSet\Control\CloudDomainJoin";
                foreach (var t in Reg.SubKeys(lm, cdj + @"\TenantInfo"))
                {
                    var n = Reg.Get(lm, cdj + @"\TenantInfo\" + t, "DisplayName");
                    if (n.Length > 0) return n;
                }
            }
            catch { }
            return "";
        }

        static UserContext Load()
        {
            var c = new UserContext();
            c.Machine = Environment.MachineName;
            uint console = 0xFFFFFFFF;
            try { console = Native.WTSGetActiveConsoleSessionId(); } catch { }
            foreach (var p in Wmi.Query("SELECT Handle, SessionId FROM Win32_Process WHERE Name='explorer.exe'"))
            {
                try
                {
                    uint sess = Convert.ToUInt32(p["SessionId"]);
                    if (c.Sid.Length > 0 && sess != console) continue;
                    var s = p.InvokeMethod("GetOwnerSid", null, null);
                    var o = p.InvokeMethod("GetOwner", null, null);
                    if (s == null || s["Sid"] == null) continue;
                    c.Sid = s["Sid"].ToString();
                    c.ShortName = Convert.ToString(o["User"]);
                    c.UserName = Convert.ToString(o["Domain"]) + "\\" + c.ShortName;
                    if (sess == console) break;
                }
                catch { }
            }
            if (c.Sid.Length == 0)
            {
                var id = WindowsIdentity.GetCurrent();
                c.Sid = id.User.Value; c.UserName = id.Name;
                c.ShortName = id.Name.Substring(id.Name.IndexOf('\\') + 1);
            }

            var lm = Reg.LM();
            c.ProfilePath = Environment.ExpandEnvironmentVariables(Reg.Get(lm, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + c.Sid, "ProfileImagePath"));
            c.Email = Reg.Get(lm, @"SOFTWARE\Microsoft\IdentityStore\Cache\" + c.Sid + @"\IdentityCache\" + c.Sid, "UserName");

            string cdj = @"SYSTEM\CurrentControlSet\Control\CloudDomainJoin";
            foreach (var t in Reg.SubKeys(lm, cdj + @"\TenantInfo"))
            {
                var n = Reg.Get(lm, cdj + @"\TenantInfo\" + t, "DisplayName");
                if (n.Length > 0) { c.Tenant = n; break; }
            }
            if (c.Email.Length == 0 && c.Sid.StartsWith("S-1-12-1-"))
            {
                foreach (var j in Reg.SubKeys(lm, cdj + @"\JoinInfo"))
                {
                    var e = Reg.Get(lm, cdj + @"\JoinInfo\" + j, "UserEmail");
                    if (e.Length > 0) { c.Email = e; break; }
                }
            }

            try
            {
                using (var k = Registry.Users.OpenSubKey(c.Sid + @"\Software\Microsoft\Office\16.0\Common\Identity\Identities"))
                {
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            using (var s = k.OpenSubKey(n))
                            {
                                var e = s == null ? null : s.GetValue("EmailAddress") as string;
                                if (string.IsNullOrEmpty(e)) continue;
                                bool dup = false;
                                foreach (var x in c.OfficeEmails) if (x.Equals(e, StringComparison.OrdinalIgnoreCase)) dup = true;
                                if (!dup) c.OfficeEmails.Add(e);
                            }
                }
            }
            catch { }

            bool local = c.UserName.StartsWith(c.Machine + "\\", StringComparison.OrdinalIgnoreCase);
            if (c.Sid.StartsWith("S-1-12-1-")) c.AccountType = L.T("Microsoft Entra ID (corporativa)");
            else if (local && c.Email.Length > 0) c.AccountType = L.T("Conta Microsoft pessoal");
            else if (local) c.AccountType = L.T("Conta local");
            else c.AccountType = L.T("Conta de domínio");

            string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string prod = Reg.Get(lm, cv, "ProductName");
            int.TryParse(Reg.Get(lm, cv, "CurrentBuildNumber"), out c.Build);
            if (c.Build >= 22000) prod = prod.Replace("Windows 10", "Windows 11");
            string disp = Reg.Get(lm, cv, "DisplayVersion");
            if (disp.Length == 0) disp = Reg.Get(lm, cv, "ReleaseId");
            if (disp.Length == 0) disp = Reg.Get(lm, cv, "CSDVersion");
            c.WindowsName = (prod + " " + disp).Trim();
            c.EditionId = Reg.Get(lm, cv, "EditionID");
            return c;
        }
    }
}
