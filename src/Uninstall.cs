using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ManagerIA
{
    class InstalledApp
    {
        public string Name = "", Version = "", Publisher = "", UninstallCmd = "", QuietCmd = "", MsiCode = "", Warning = "";
        public string RootName = "", KeyPath = "";
        public long SizeKb;
        public string Date = "";
        public bool Locked;
        public bool FromUser { get { return RootName == "HKU"; } } // entrada do registro do usuário logado (ele pode escrever ali)
    }

    static class Uninstaller
    {
        static readonly Regex Skip = new Regex(@"^(Security Update|Update for|Hotfix|Atualização (de Segurança )?para)|\bKB\d{6,}\b", RegexOptions.IgnoreCase);
        static readonly Regex Protected = new Regex("ESET|Windows Defender", RegexOptions.IgnoreCase);
        static readonly Regex Careful = new Regex(@"Visual C\+\+|\.NET|Runtime|Redistributable|Driver|Chipset|Realtek|Intel\(R\)|Microsoft Edge|WebView2|PawnIO", RegexOptions.IgnoreCase);
        const string Un = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<InstalledApp> List(UserContext u)
        {
            var r = new List<InstalledApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<RegistryKey, string, string> scan = (root, rootName, path) =>
            {
                try
                {
                    using (var k = root.OpenSubKey(path))
                    {
                        if (k == null) return;
                        foreach (var sub in k.GetSubKeyNames())
                        {
                            using (var s = k.OpenSubKey(sub))
                            {
                                if (s == null) continue;
                                string name = Convert.ToString(s.GetValue("DisplayName") ?? "").Trim();
                                if (name.Length == 0 || Skip.IsMatch(name)) continue;
                                if (Convert.ToString(s.GetValue("SystemComponent") ?? "") == "1") continue;
                                if (s.GetValue("ParentKeyName") != null) continue;
                                string rel = Convert.ToString(s.GetValue("ReleaseType") ?? "");
                                if (rel.Contains("Update") || rel.Contains("Hotfix")) continue;
                                string un = Convert.ToString(s.GetValue("UninstallString") ?? "").Trim();
                                bool msi = Convert.ToString(s.GetValue("WindowsInstaller") ?? "") == "1" || un.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
                                string code = "";
                                if (msi)
                                {
                                    var m = Regex.Match(sub + " " + un, @"\{[0-9A-Fa-f\-]{36}\}");
                                    if (m.Success) code = m.Value;
                                }
                                if (un.Length == 0 && code.Length == 0) continue;
                                var a = new InstalledApp
                                {
                                    Name = name, Version = Convert.ToString(s.GetValue("DisplayVersion") ?? ""),
                                    Publisher = Convert.ToString(s.GetValue("Publisher") ?? ""), UninstallCmd = un,
                                    QuietCmd = Convert.ToString(s.GetValue("QuietUninstallString") ?? "").Trim(), MsiCode = code,
                                    RootName = rootName, KeyPath = path + "\\" + sub
                                };
                                try { a.SizeKb = Convert.ToInt64(s.GetValue("EstimatedSize") ?? 0); } catch { }
                                string d = Convert.ToString(s.GetValue("InstallDate") ?? "");
                                if (d.Length == 8) a.Date = d.Substring(6, 2) + "/" + d.Substring(4, 2) + "/" + d.Substring(0, 4);
                                if (!seen.Add(a.Name + "|" + a.Version)) continue;
                                a.Locked = Protected.IsMatch(a.Name + " " + a.Publisher);
                                if (!a.Locked && Careful.IsMatch(a.Name)) a.Warning = L.T("Cuidado: outros programas ou o hardware dependem dele");
                                r.Add(a);
                            }
                        }
                    }
                }
                catch { }
            };
            using (var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) scan(lm, "HKLM64", Un);
            using (var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)) scan(lm, "HKLM32", Un);
            scan(Registry.Users, "HKU", u.Sid + "\\" + Un);
            r.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return r;
        }

        static bool StillInstalled(InstalledApp a)
        {
            RegistryKey root = a.RootName == "HKU" ? Registry.Users
                : RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, a.RootName == "HKLM32" ? RegistryView.Registry32 : RegistryView.Registry64);
            using (var k = root.OpenSubKey(a.KeyPath)) return k != null;
        }

        // Separa "C:\caminho\app.exe" /args  ou  C:\caminho\app.exe /args
        static void Split(string cmd, out string exe, out string args)
        {
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int q = cmd.IndexOf('"', 1);
                exe = cmd.Substring(1, q > 0 ? q - 1 : cmd.Length - 1);
                args = q > 0 ? cmd.Substring(q + 1).Trim() : "";
                return;
            }
            int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (i > 0) { exe = cmd.Substring(0, i + 4); args = cmd.Substring(i + 4).Trim(); return; }
            exe = cmd; args = "";
        }

        public static bool Remove(InstalledApp a, bool silent, LogBox log)
        {
            if (a.Locked) throw new InvalidOperationException(L.T("Programa protegido."));
            string exe, args;
            if (a.MsiCode.Length > 0)
            {
                exe = Shell.Sys("msiexec.exe");
                args = "/X" + a.MsiCode + (silent ? " /qn /norestart" : "");
            }
            else
            {
                Split(silent && a.QuietCmd.Length > 0 ? a.QuietCmd : a.UninstallCmd, out exe, out args);
                string why = UnsafeCommand(a, exe);
                if (why != null) throw new InvalidOperationException(why);
            }
            if (!silent || (a.MsiCode.Length == 0 && a.QuietCmd.Length == 0))
                log.Warn(L.T("  Conclua a desinstalação na janela do programa, se ela aparecer…"));
            int code;
            // CreateProcess direto no .exe conferido (sem o shell resolver .bat, .lnk ou associações)
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = SafeDir(exe) }))
            {
                p.WaitForExit();
                code = p.ExitCode;
            }
            // alguns desinstaladores continuam rodando depois que o processo inicial termina
            for (int i = 0; i < 30 && StillInstalled(a); i++) Thread.Sleep(2000);
            bool gone = !StillInstalled(a);
            if (gone)
            {
                log.Ok("  ✓ " + a.Name + L.T(" desinstalado") + (code == 3010 ? L.T(" (pede reinício)") : ""));
                SessionLog.Change(L.T("Desinstalar programas"), a.Name + (a.Version.Length > 0 ? " " + a.Version : "") + L.T(" desinstalado"));
            }
            else log.Warn("  O " + a.Name + L.T(" ainda aparece como instalado (código ") + code + L.T("). A desinstalação pode ter sido cancelada."));
            return gone;
        }

        // Programas que executam comandos ou scripts passados nos argumentos (ou instalam/baixam coisas).
        // Numa entrada do usuário logado, os argumentos são dele: com um destes, ele escolheria o que roda como administrador.
        static readonly HashSet<string> Interpreters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cmd.exe", "powershell.exe", "powershell_ise.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe",
            "rundll32.exe", "regsvr32.exe", "msiexec.exe", "conhost.exe", "explorer.exe", "forfiles.exe", "schtasks.exe",
            "at.exe", "sc.exe", "net.exe", "net1.exe", "reg.exe", "regedit.exe", "wmic.exe", "bitsadmin.exe", "certutil.exe",
            "curl.exe", "msbuild.exe", "installutil.exe", "regasm.exe", "regsvcs.exe", "cmstp.exe", "hh.exe", "control.exe",
            "pcalua.exe", "runas.exe", "wsl.exe", "bash.exe", "sh.exe", "python.exe", "pythonw.exe", "py.exe", "node.exe",
            "java.exe", "javaw.exe", "perl.exe", "ruby.exe", "php.exe", "wt.exe", "winget.exe", "dotnet.exe"
        };

        // O comando de desinstalação roda como administrador. Só aceita um .exe real, com caminho completo.
        // Se a entrada veio do registro do usuário logado (que ele mesmo pode editar, inclusive os argumentos):
        //  - o .exe precisa estar em Arquivos de Programas (a pasta do Windows não vale: tem cmd, powershell etc.
        //    e subpastas em que usuário comum grava, como C:\Windows\Temp);
        //  - não pode ser um interpretador ou ferramenta que executa comandos dos argumentos;
        //  - nem o .exe nem a pasta dele podem ser graváveis por quem não é administrador.
        static string UnsafeCommand(InstalledApp a, string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !Path.IsPathRooted(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
                    return L.T("O comando de desinstalação não aponta para um programa válido: ") + exe;
                if (!a.FromUser) return null;
                string full = Path.GetFullPath(exe);
                string blocked = L.T("Bloqueado por segurança: este programa foi instalado só para o usuário logado, que pode alterar o comando de desinstalação (") + full + L.T("). Desinstale-o entrando com a conta desse usuário, sem o Manager IA.");
                if (Interpreters.Contains(Path.GetFileName(full))) return blocked;
                bool inProgramFiles = false;
                foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                    if (root.Length > 0 && full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) inProgramFiles = true;
                if (!inProgramFiles) return blocked;
                if (SecureFiles.IsReparse(full) || SecureFiles.IsReparse(Path.GetDirectoryName(full))) return blocked;
                if (SecureFiles.WritableByNonAdmins(full) || SecureFiles.WritableByNonAdmins(Path.GetDirectoryName(full))) return blocked;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static string SafeDir(string exe)
        {
            try { var d = Path.GetDirectoryName(exe); return Directory.Exists(d) ? d : Environment.SystemDirectory; }
            catch { return Environment.SystemDirectory; }
        }
    }
}
