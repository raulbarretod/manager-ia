using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ManagerIA
{
    class Pkg
    {
        public string Id = "", Name = "", Category = "", Desc = "", Mode = "", FileName = "";
        public Regex Match;       // nome em "Aplicativos instalados"; null = não dá para detectar
        public bool Tool;         // programa portátil/ferramenta: só abre, não fica instalado
        public bool Custom;       // adicionado pelo técnico em Gerenciar programas (ProgramList)
        public string WingetId, WingetExtra = "", ManualUrl = "";   // instalado pelo winget (repositório oficial "winget")
        public string Installed;
        public string Resource { get { return "ManagerIA.Inst." + FileName; } }
    }

    static class Installer
    {
        static Pkg P(string id, string cat, string name, string file, string mode, string desc, string match)
        {
            return new Pkg { Id = id, Category = cat, Name = name, FileName = file, Mode = mode, Desc = desc,
                Match = match == null ? null : new Regex(match, RegexOptions.IgnoreCase) };
        }

        static Pkg W(string id, string cat, string name, string wingetId, string extra, string desc, string match, string manual)
        {
            return new Pkg { Id = id, Category = cat, Name = name, Mode = L.T("Automático"), Desc = desc, WingetId = wingetId, WingetExtra = extra, ManualUrl = manual,
                Match = new Regex(match, RegexOptions.IgnoreCase) };
        }

        // Ordem da lista = ordem de instalação.
        public static List<Pkg> Packages()
        {
            return new List<Pkg>
            {
                P("m365", L.T("Escritório"), "Microsoft 365", "OfficeSetup.exe", L.T("Automático"),
                    L.T("Instala sem perguntas e baixa o Office da Microsoft"),
                    @"^Microsoft (365|Office (365|Professional|Profissional|Standard|Padrão|Home|Casa|Business|Pequenas|LTSC))"),
                W("winrar", L.T("Compactador"), "WinRAR", "RARLab.WinRAR", "--locale pt-BR", L.T("Em português, pelo winget. Teste de 40 dias: uso em empresa exige licença"), @"^WinRAR", "https://www.win-rar.com/"),
                W("7zip", L.T("Compactador"), L.T("7-Zip (gratuito)"), "7zip.7zip", "", L.T("Abre .zip, .rar e .7z. Baixado pelo winget"), @"^7-Zip", "https://www.7-zip.org/"),
                W("chrome", L.T("Navegador"), "Google Chrome", "Google.Chrome", "", L.T("Baixado do Google pelo winget, para todos os usuários"), @"^Google Chrome$", "https://www.google.com/chrome/"),
                W("adobe", "PDF", L.T("Adobe Acrobat Reader (gratuito)"), "Adobe.Acrobat.Reader.64-bit", "", L.T("Baixado da Adobe pelo winget na hora da instalação"), @"^Adobe Acrobat", "https://get.adobe.com/br/reader/")
            };
        }

        public static string FindInstalled(Pkg p)
        {
            var found = FindInstalled(p.Match);
            // nos adicionados, o nome no Windows pode ser diferente do nome no winget: pergunta pelo ID
            if (found == null && p.Custom && ProgramList.ValidId(p.WingetId))
            {
                var winget = FindWinget();
                if (winget != null && Shell.Run(winget, "list --id " + p.WingetId + " -e --source winget --accept-source-agreements", null, Encoding.UTF8) == 0)
                    found = L.T("Instalado (confirmado pelo winget)");
            }
            return found;
        }

        const string Un = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static string FindInstalled(Regex rx)
        {
            if (rx == null) return null;
            var places = new List<KeyValuePair<RegistryKey, string>>();
            places.Add(new KeyValuePair<RegistryKey, string>(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), Un));
            places.Add(new KeyValuePair<RegistryKey, string>(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), Un));
            try
            {
                foreach (var sid in Registry.Users.GetSubKeyNames())
                    if (!sid.EndsWith("_Classes")) places.Add(new KeyValuePair<RegistryKey, string>(Registry.Users, sid + "\\" + Un));
            }
            catch { }
            foreach (var kv in places)
            {
                try
                {
                    using (var k = kv.Key.OpenSubKey(kv.Value))
                    {
                        if (k == null) continue;
                        foreach (var n in k.GetSubKeyNames())
                            using (var s = k.OpenSubKey(n))
                            {
                                if (s == null) continue;
                                var name = s.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(name) || !rx.IsMatch(name)) continue;
                                var ver = s.GetValue("DisplayVersion") as string;
                                return name + (string.IsNullOrEmpty(ver) ? "" : L.T(" · versão ") + ver);
                            }
                    }
                }
                catch { }
            }
            return null;
        }

        static string Extract(Pkg p)
        {
            // pasta nova, de nome aleatório, que só administradores acessam (nunca uma pasta fixa que o usuário possa preparar)
            string dir = SecureFiles.NewPrivateDir();
            string path = Path.Combine(dir, p.FileName);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(p.Resource))
            {
                if (s == null) throw new InvalidOperationException(L.T("O instalador ") + p.FileName + L.T(" não está incluído neste Manager IA."));
                using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) s.CopyTo(f);
            }
            // confere hash fixado no build e assinatura digital antes de executar
            try { SecureFiles.Verify(path, p.FileName); }
            catch { SecureFiles.DeleteDir(dir); throw; }
            return path;
        }

        public static bool Install(Pkg p, LogBox log)
        {
            if (p.WingetId != null) return InstallWinget(p, log);
            string path = Extract(p);
            log.Line(p.Tool ? L.T("  Abrindo a ferramenta…") : L.T("  Instalador extraído. Iniciando…"));
            var psi = new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) };
            using (var proc = Process.Start(psi))
            {
                if (p.Tool) log.Warn(L.T("  Aguardando você fechar o ") + p.Name + "…");
                else if (p.Mode == L.T("Interativo")) log.Warn(L.T("  Aguardando você concluir a instalação na janela do ") + p.Name + "…");
                proc.WaitForExit();
                log.Line((p.Tool ? L.T("  Ferramenta fechada") : L.T("  Instalador finalizado")) + L.T(" (código ") + proc.ExitCode + ").");
            }
            if (p.Id == "m365") WaitOffice(log);
            Thread.Sleep(p.Tool ? 500 : 3000);
            SecureFiles.DeleteDir(Path.GetDirectoryName(path));
            if (p.Tool) return true;
            if (p.Match == null) { log.Line(L.T("  Não dá para conferir automaticamente se este programa ficou instalado.")); return true; }
            string inst = FindInstalled(p.Match);
            if (inst != null) { log.Ok("  ✓ " + inst); SessionLog.Change(L.T("Instalar programas"), p.Name + L.T(" instalado (") + inst + ")"); return true; }
            log.Warn(L.T("  O programa não apareceu na lista de instalados. Confira na máquina."));
            SessionLog.Change(L.T("Instalar programas"), p.Name + L.T(": instalador executado, mas o programa não apareceu como instalado"));
            return false;
        }

        static bool Running(string name)
        {
            var ps = Process.GetProcessesByName(name);
            foreach (var x in ps) x.Dispose();
            return ps.Length > 0;
        }

        static void WaitOffice(LogBox log)
        {
            var until = DateTime.Now.AddMinutes(90);
            bool said = false;
            while (DateTime.Now < until)
            {
                if (!Running("OfficeC2RClient") && !Running("OfficeSetup")) break;
                if (!said) { log.Line(L.T("  O Office está sendo baixado e instalado. Isso pode levar vários minutos…")); said = true; }
                Thread.Sleep(5000);
            }
        }

        // winget só da pasta do sistema (Program Files\WindowsApps, que usuário comum não altera) e com assinatura
        // válida da Microsoft. Antes havia um caminho reserva na pasta do usuário logado, que ele mesmo podia trocar.
        static string FindWinget()
        {
            try
            {
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
                var dirs = Directory.GetDirectories(root, "Microsoft.DesktopAppInstaller_*_8wekyb3d8bbwe");
                Array.Sort(dirs);
                for (int i = dirs.Length - 1; i >= 0; i--)
                {
                    var w = Path.Combine(dirs[i], "winget.exe");
                    string who;
                    if (File.Exists(w) && SecureFiles.SignatureValid(w, out who) && who.IndexOf("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0) return w;
                }
            }
            catch { }
            return null;
        }
        // Busca no repositório oficial do winget. null = winget indisponível.
        public static List<WingetResult> Search(string query)
        {
            var winget = FindWinget();
            if (winget == null) return null;
            var lines = new List<string>();
            Shell.Run(winget, "search --query \"" + ProgramList.CleanQuery(query) + "\" --source winget --count 40 --accept-source-agreements",
                l => { lock (lines) lines.Add(l); }, Encoding.UTF8);
            return ProgramList.ParseSearch(lines);
        }

        static bool Done(Pkg p, LogBox log, string failMsg)
        {
            string inst = FindInstalled(p);
            if (inst != null) { log.Ok("  ✓ " + inst); SessionLog.Change(L.T("Instalar programas"), p.Name + L.T(" instalado (") + inst + ")"); return true; }
            log.Err(failMsg);
            if (p.ManualUrl.Length > 0) log.Line(L.T("  Se precisar, baixe manualmente em ") + p.ManualUrl);
            SessionLog.Change(L.T("Instalar programas"), p.Name + L.T(": não ficou instalado"));
            return false;
        }

        // Programas do repositório oficial do winget (só a origem "winget", que não depende da Microsoft Store).
        static bool InstallWinget(Pkg p, LogBox log)
        {
            string winget = FindWinget();
            if (winget == null)
            {
                log.Err(L.T("  O winget não está disponível nesta máquina (precisa do Windows 10 1809 ou mais novo com o Instalador de Aplicativos)."));
                if (p.ManualUrl.Length > 0) log.Line(L.T("  Baixe manualmente em ") + p.ManualUrl);
                return false;
            }
            log.Line(L.T("  Baixando e instalando pelo winget. Pode demorar alguns minutos…"));
            int code = Shell.Run(winget,
                "install --id " + p.WingetId + " -e --source winget --silent --accept-package-agreements --accept-source-agreements" + (p.WingetExtra.Length > 0 ? " " + p.WingetExtra : ""),
                line => { if (Useful(line)) log.Line("    " + line); }, Encoding.UTF8);
            return Done(p, log, L.T("  O winget terminou com o código ") + code + L.T(" e o ") + p.Name + L.T(" não apareceu como instalado."));
        }

        static bool Useful(string line)
        {
            if (line.Length < 3) return false;
            foreach (char c in line) if (c == '█' || c == '▒' || c == '░' || c == '▓') return false;
            return true;
        }
    }
}
