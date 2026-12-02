using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ManagerIA
{
    class WingetResult { public string Name = "", Id = "", Version = ""; }

    // O que aparece em "Instalar programas": os incluídos no Manager IA (que podem ser excluídos da lista) e os que o
    // técnico adicionou do repositório oficial do winget. Fica em ManagerIA-programas.txt, ao lado do .exe,
    // para acompanhar o pendrive ou a pasta do técnico.
    // O arquivo não é cifrado: por isso só guarda IDs do winget validados e nomes. Nada de caminho, endereço,
    // argumento ou comando, e o ID aparece na tela antes de instalar.
    class ProgramList
    {
        public readonly List<Pkg> Added = new List<Pkg>();
        public readonly HashSet<string> Removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // incluídos que o técnico excluiu

        public static string PathOverride; // só para testes
        public static string FilePath { get { return PathOverride ?? Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "ManagerIA-programas.txt"); } }

        const int MaxAdded = 100;
        static readonly Regex SafeId = new Regex(@"^[A-Za-z0-9][A-Za-z0-9_+\-]*(\.[A-Za-z0-9_+\-]+)+\z");

        public static bool ValidId(string id) { return id != null && id.Length <= 128 && SafeId.IsMatch(id); }

        static string CleanName(string name)
        {
            var b = new StringBuilder();
            foreach (char c in name ?? "") if (!char.IsControl(c) && c != ';' && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format) b.Append(c);
            var s = b.ToString().Trim();
            return s.Length > 60 ? s.Substring(0, 59).Trim() + "…" : s;
        }

        static Pkg Make(string id, string name)
        {
            bool cut = name.EndsWith("…");
            var stem = name.TrimEnd('…').Trim();
            return new Pkg
            {
                Id = "winget:" + id, Name = name, Category = L.T("Adicionado"), Mode = L.T("Automático"), Custom = true, WingetId = id,
                Desc = L.T("Adicionado pelo técnico · winget: ") + id,
                Match = new Regex("^" + Regex.Escape(stem) + (cut ? "" : @"(?![\p{L}\p{Nd}])"), RegexOptions.IgnoreCase)
            };
        }

        // Adiciona um programa do winget. false = inválido ou já está na lista.
        public bool Add(string id, string name)
        {
            name = CleanName(name);
            if (!ValidId(id) || name.TrimEnd('…').Trim().Length < 2 || Added.Count >= MaxAdded) return false;
            if (Contains(id)) return false;
            // um incluído que tinha sido excluído volta como era, com o instalador original
            foreach (var p in Installer.Packages())
                if (Removed.Contains(p.Id) && string.Equals(p.WingetId, id, StringComparison.OrdinalIgnoreCase)) { Removed.Remove(p.Id); return true; }
            Added.Add(Make(id, name));
            return true;
        }

        public bool Contains(string wingetId)
        {
            foreach (var p in All()) if (string.Equals(p.WingetId, wingetId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Exclui da lista. Os adicionados somem de vez; os incluídos podem voltar por "Restaurar excluídos".
        public void Delete(Pkg p)
        {
            if (p.Custom) Added.RemoveAll(x => x.Id == p.Id); else Removed.Add(p.Id);
        }

        // A lista de "Instalar programas": tudo o que não foi excluído (ordem da lista = ordem de instalação).
        public List<Pkg> All()
        {
            var r = Installer.Packages();
            r.RemoveAll(p => Removed.Contains(p.Id));
            r.AddRange(Added);
            return r;
        }

        public static ProgramList Load()
        {
            var r = new ProgramList();
            try
            {
                var f = new FileInfo(FilePath);
                if (!f.Exists || f.Length > 64 * 1024) return r;
                foreach (var line in File.ReadAllLines(f.FullName, Encoding.UTF8))
                {
                    var c = line.Split(';');
                    // "oculto" vem de listas salvas pela versão anterior
                    if (c.Length == 2 && (c[0] == "excluido" || c[0] == "oculto")) r.Removed.Add(c[1].Trim());
                    else if (c.Length == 3 && c[0] == "winget") r.Add(c[1].Trim(), c[2]);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return r;
        }

        public void Save()
        {
            var lines = new List<string> { "# Manager IA - programas de Instalar programas" };
            foreach (var p in Installer.Packages()) if (Removed.Contains(p.Id)) lines.Add("excluido;" + p.Id);
            foreach (var p in Added) lines.Add("winget;" + p.WingetId + ";" + p.Name);
            File.WriteAllLines(FilePath, lines.ToArray(), new UTF8Encoding(true));
        }

        // Lê a tabela do "winget search": as colunas começam onde começam as palavras do cabeçalho.
        public static List<WingetResult> ParseSearch(List<string> lines)
        {
            var r = new List<WingetResult>();
            int sep = lines.FindIndex(l => Regex.IsMatch(l, @"^-{10,}$"));
            if (sep < 1) return r;
            var header = lines[sep - 1];
            header = header.Substring(header.LastIndexOf('\r') + 1);
            var cols = Regex.Matches(header, @"\S+");
            if (cols.Count < 3) return r;
            int name = cols[0].Index, id = cols[1].Index - name, ver = cols[2].Index - name;
            int next = cols.Count > 3 ? cols[3].Index - name : int.MaxValue;
            for (int i = sep + 1; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Length <= ver) continue;
                var x = new WingetResult
                {
                    Name = CleanName(l.Substring(0, id)),
                    Id = l.Substring(id, ver - id).Trim(),
                    Version = l.Substring(ver, Math.Min(next, l.Length) - ver).Trim()
                };
                if (ValidId(x.Id) && x.Name.Length > 1) r.Add(x);
            }
            return r;
        }

        public static string CleanQuery(string q)
        {
            return Regex.Replace(q ?? "", @"[^\p{L}\p{Nd} .+\-_#]", "").Trim();
        }
    }
}
