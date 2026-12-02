using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace ManagerIA
{
    // Relatório da sessão: o que foi mudado, pontos de atenção e especificações da máquina.
    static class SessionLog
    {
        public class Act { public DateTime When; public string Area, Text, Kind; }
        class Group { public string Area; public List<KeyValuePair<string, string>> Items = new List<KeyValuePair<string, string>>(); }

        static readonly object lk = new object();
        static readonly List<Group> found = new List<Group>();
        static readonly List<Act> actions = new List<Act>();
        static List<Advice> attention;
        public static readonly DateTime Started = DateTime.Now;
        public static string Mode = "";
        static string[] SpecAreas { get { return new[] { L.T("Nota da máquina"), L.T("Usuário"), "Hardware", L.T("Armazenamento"), L.T("Rede"), L.T("Segurança") }; } }
        // Troca de idioma: apaga as especificações gravadas no idioma anterior (são lidas de novo).
        public static void ResetSpecs() { lock (lk) { found.Clear(); attention = null; extraAttention.Clear(); } }

        public static void Set(string area, string key, string value)
        {
            if (Array.IndexOf(SpecAreas, area) < 0) return; // o relatório só leva as especificações
            lock (lk)
            {
                Group g = found.Find(x => x.Area == area);
                if (g == null) { g = new Group { Area = area }; found.Add(g); }
                int i = g.Items.FindIndex(x => x.Key == key);
                var kv = new KeyValuePair<string, string>(key, value ?? "");
                if (i >= 0) g.Items[i] = kv; else g.Items.Add(kv);
            }
        }

        public static void Clear(string area) { lock (lk) { found.RemoveAll(x => x.Area == area); } }

        public static bool HasChanges { get { lock (lk) { return actions.Exists(a => a.Kind == "change"); } } }

        // Algo que foi alterado na máquina.
        public static void Change(string area, string text) { Action(area, text, "change"); }

        public static void Action(string area, string text, string kind)
        {
            lock (lk) { actions.Add(new Act { When = DateTime.Now, Area = area, Text = (text ?? "").Trim(), Kind = kind }); }
        }

        public static void SetAttention(List<Advice> list)
        {
            lock (lk) { attention = list.FindAll(a => a.Level > 0); }
        }

        // Pontos de atenção de outras abas (ex.: Rede), somados aos da aba Informações.
        static readonly Dictionary<string, List<Advice>> extraAttention = new Dictionary<string, List<Advice>>();
        public static void SetAttention(string source, List<Advice> list)
        {
            lock (lk) { extraAttention[source] = list.FindAll(a => a.Level > 0); }
        }

        static string E(string s) { return WebUtility.HtmlEncode(s ?? "").Replace("\n", "<br>"); }

        // Pasta Downloads do usuário logado na máquina (não de quem abriu o programa como administrador).
        // O caminho vem do registro do usuário, que ele mesmo pode alterar: só é aceito se for uma pasta real,
        // dentro do perfil dele, sem atalhos (junções) no caminho. Senão o relatório vai para a pasta protegida do programa.
        public static string DownloadsFolder(UserContext u)
        {
            var candidates = new List<string>();
            try
            {
                using (var k = Registry.Users.OpenSubKey(u.Sid + @"\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    var v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if (!string.IsNullOrEmpty(v)) candidates.Add(Environment.ExpandEnvironmentVariables(v.Replace("%USERPROFILE%", u.ProfilePath)));
                }
            }
            catch { }
            if (u.ProfilePath.Length > 0) candidates.Add(Path.Combine(u.ProfilePath, "Downloads"));
            foreach (var c in candidates) if (SafeUserFolder(c, u.ProfilePath)) return c;
            string safe = Path.Combine(SecureFiles.AppFolder(), "Relatorios");
            Directory.CreateDirectory(safe);
            return safe;
        }

        static bool SafeUserFolder(string path, string profile)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || profile.Length == 0 || !Directory.Exists(path)) return false;
                string full = Path.GetFullPath(path).TrimEnd('\\'), real = FS.FinalPathOf(path);
                if (real == null || !string.Equals(real.TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase)) return false;
                string prof = FS.FinalPathOf(profile);
                return prof != null && full.StartsWith(prof.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static string Save()
        {
            var u = UserContext.Get();
            string dir = DownloadsFolder(u);
            string baseName = L.T("Relatório Manager IA - ") + u.Machine + " - " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            string file = Path.Combine(dir, baseName + ".html");
            for (int n = 2; File.Exists(file) || Directory.Exists(file); n++) file = Path.Combine(dir, baseName + " (" + n + ").html");
            // cria um arquivo novo (nunca sobrescreve nem segue um link já existente com esse nome)
            using (var fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(fs, new UTF8Encoding(true))) w.Write(Html(u));
            return file;
        }
        // Nome do técnico (perguntado antes de gerar o relatório).
        public static string Technician = "";

        // Pergunta o nome do técnico (uma vez por sessão; dá para corrigir na próxima). false = cancelou.
        public static bool AskTechnician(System.Windows.Forms.IWin32Window owner)
        {
            var name = TextPrompt.Ask(owner, L.T("Relatório da sessão"), L.T("Nome do técnico que fez o atendimento:"), Technician);
            if (name == null) return false;
            Technician = name;
            return true;
        }

        static string LogoData()
        {
            try
            {
                using (var b = Logo.Full(96, true))
                using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()); }
            }
            catch { return ""; }
        }

        public static string Html(UserContext u)
        {
            List<Advice> att;
            lock (lk) { att = attention; }
            if (att == null)
            {
                // a análise da aba Informações ainda não terminou: faz uma versão rápida agora
                try { att = Advisor.Analyze(HardwareInfo.Get(false), -1, Sensors.Battery(), -1).FindAll(a => a.Level > 0); }
                catch { att = new List<Advice>(); }
            }
            att = new List<Advice>(att);
            lock (lk) { foreach (var l in extraAttention.Values) att.AddRange(l); }
            att.Sort((a, b) => b.Level.CompareTo(a.Level));
            List<Group> groups; List<Act> acts;
            lock (lk) { groups = new List<Group>(found); acts = new List<Act>(actions); }
            var changes = acts.FindAll(a => a.Kind == "change");
            var errors = acts.FindAll(a => a.Kind == "err");
            int crit = att.FindAll(a => a.Level == 2).Count, warn = att.Count - crit;

            // nota da máquina (se a aba Informações calculou)
            int score = -1; string grade = "";
            var sg = groups.Find(x => x.Area == L.T("Nota da máquina"));
            if (sg != null)
            {
                var n = sg.Items.Find(x => x.Key == L.T("Nota"));
                if (n.Value != null)
                {
                    int slash = n.Value.IndexOf('/');
                    if (slash > 0) int.TryParse(n.Value.Substring(0, slash), out score);
                    int p1 = n.Value.IndexOf('('), p2 = n.Value.IndexOf(')');
                    if (p1 > 0 && p2 > p1) grade = n.Value.Substring(p1 + 1, p2 - p1 - 1);
                }
            }

            var sb = new StringBuilder();
            string ver = Assembly.GetExecutingAssembly().GetName().Version.ToString(2);
            DateTime end = DateTime.Now;
            string lang = L.En ? "en" : "pt-BR";
            sb.Append("<!doctype html><html lang=\"").Append(lang).Append("\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>")
              .Append(E(L.T("Relatório de atendimento"))).Append(" – ").Append(E(u.Machine)).Append("</title><style>");
            sb.Append(":root{--bg:#eef1f5;--card:#fff;--fg:#16202e;--mut:#5b6778;--line:#e3e7ee;--blue:#1e88e5;--ok:#1d7f4e;--warn:#b26a00;--err:#b3261e}");
            sb.Append("*{box-sizing:border-box}body{font-family:'Segoe UI',Arial,sans-serif;background:var(--bg);color:var(--fg);margin:0;font-size:14px;line-height:1.5}");
            sb.Append(".hero{background:linear-gradient(120deg,#070b14 0%,#0d1526 55%,#10264a 100%);color:#fff;padding:34px 0 84px}");
            sb.Append(".w{max-width:1000px;margin:0 auto;padding:0 24px}.top{display:flex;justify-content:space-between;align-items:center;gap:24px;flex-wrap:wrap}");
            sb.Append(".logo{height:48px}.doc{text-align:right}.doc .t{font-size:22px;font-weight:600}.doc .d{color:#9fb0c8;font-size:13px}");
            sb.Append(".sum{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-top:-58px}");
            sb.Append(".box{background:var(--card);border-radius:12px;padding:16px 18px;box-shadow:0 6px 20px rgba(16,24,40,.08)}");
            sb.Append(".box .l{color:var(--mut);font-size:12px;text-transform:uppercase;letter-spacing:.06em}.box .v{font-size:26px;font-weight:600;margin-top:2px}.box .s{color:var(--mut);font-size:12.5px}");
            sb.Append(".ring{--p:0;--c:var(--ok);width:64px;height:64px;border-radius:50%;background:conic-gradient(var(--c) calc(var(--p)*1%),#e8ecf2 0);display:grid;place-items:center;float:right}");
            sb.Append(".ring i{width:48px;height:48px;border-radius:50%;background:#fff;display:grid;place-items:center;font-style:normal;font-weight:700;font-size:16px}");
            sb.Append("h2{font-size:17px;margin:30px 0 12px;display:flex;align-items:center;gap:10px}h2:before{content:'';width:4px;height:18px;border-radius:2px;background:var(--blue)}");
            sb.Append(".card{background:var(--card);border-radius:12px;padding:6px 20px;margin:0 0 14px;box-shadow:0 2px 8px rgba(16,24,40,.05)}");
            sb.Append(".card h3{font-size:14px;margin:12px 0 4px;color:var(--mut);text-transform:uppercase;letter-spacing:.05em}");
            sb.Append("table{width:100%;border-collapse:collapse}td,th{padding:9px 6px;border-bottom:1px solid var(--line);text-align:left;vertical-align:top}tr:last-child td{border-bottom:0}");
            sb.Append("th{font-size:12px;color:var(--mut);font-weight:600;text-transform:uppercase;letter-spacing:.05em}td.k{color:var(--mut);width:32%}.tm{white-space:nowrap;color:var(--mut);font-variant-numeric:tabular-nums;width:60px}");
            sb.Append(".area{white-space:nowrap;font-weight:600;width:140px}.err{color:var(--err)}.empty{color:var(--mut);padding:14px 0}.good{color:var(--ok);padding:14px 0;font-weight:600}");
            sb.Append(".tag{display:inline-block;font-size:11.5px;font-weight:700;padding:2px 10px;border-radius:99px;white-space:nowrap}.tag.c{background:#fde8e6;color:var(--err)}.tag.a{background:#fff1dc;color:var(--warn)}.tag.f{background:#fde8e6;color:var(--err)}.tag.k{background:#e3f4ea;color:var(--ok)}");
            sb.Append(".grid{display:grid;grid-template-columns:1fr 1fr;gap:14px}.grid .card{margin:0}");
            sb.Append(".sign{display:flex;justify-content:space-between;gap:24px;margin:34px 0 10px;flex-wrap:wrap}.sign div{flex:1;min-width:240px;border-top:1px solid #9aa5b5;padding-top:6px;color:var(--mut);font-size:12.5px}");
            sb.Append(".foot{color:var(--mut);font-size:12px;text-align:center;padding:18px 0 34px}");
            sb.Append("@media(max-width:760px){.sum{grid-template-columns:1fr 1fr}.grid{grid-template-columns:1fr}.doc{text-align:left}}");
            sb.Append("@media print{body{background:#fff}.hero{-webkit-print-color-adjust:exact;print-color-adjust:exact}.box,.card{box-shadow:none;border:1px solid var(--line);break-inside:avoid}}");
            sb.Append("</style></head><body>");

            // cabeçalho
            sb.Append("<div class=\"hero\"><div class=\"w\"><div class=\"top\"><img class=\"logo\" alt=\"Manager IA\" src=\"").Append(LogoData()).Append("\">");
            sb.Append("<div class=\"doc\"><div class=\"t\">").Append(E(L.T("Relatório de atendimento"))).Append("</div><div class=\"d\">")
              .Append(E(u.Machine)).Append(" · ").Append(end.ToString("dd/MM/yyyy HH:mm")).Append(Mode.Length > 0 ? " · " + E(Mode) : "").Append("</div></div></div></div></div>");

            // resumo
            sb.Append("<div class=\"w\"><div class=\"sum\">");
            sb.Append("<div class=\"box\">");
            if (score >= 0)
            {
                string c = score >= 80 ? "var(--ok)" : score >= 60 ? "var(--warn)" : "var(--err)";
                sb.Append("<div class=\"ring\" style=\"--p:").Append(score).Append(";--c:").Append(c).Append("\"><i>").Append(score).Append("</i></div>");
            }
            sb.Append("<div class=\"l\">").Append(E(L.T("Nota da máquina"))).Append("</div><div class=\"v\">").Append(score >= 0 ? score + "<span class=\"s\">/100</span>" : "—")
              .Append("</div><div class=\"s\">").Append(E(score >= 0 ? grade : L.T("Não calculada"))).Append("</div></div>");
            sb.Append("<div class=\"box\"><div class=\"l\">").Append(E(L.T("Alterações"))).Append("</div><div class=\"v\">").Append(changes.Count)
              .Append("</div><div class=\"s\">").Append(errors.Count > 0 ? errors.Count + E(L.T(" falha(s)")) : E(L.T("sem falhas"))).Append("</div></div>");
            sb.Append("<div class=\"box\"><div class=\"l\">").Append(E(L.T("Pontos de atenção"))).Append("</div><div class=\"v\" style=\"color:")
              .Append(crit > 0 ? "var(--err)" : warn > 0 ? "var(--warn)" : "var(--ok)").Append("\">").Append(att.Count).Append("</div><div class=\"s\">")
              .Append(crit).Append(E(L.T(" crítico(s) · "))).Append(warn).Append(E(L.T(" de atenção"))).Append("</div></div>");
            sb.Append("<div class=\"box\"><div class=\"l\">").Append(E(L.T("Técnico"))).Append("</div><div class=\"v\" style=\"font-size:18px;margin-top:8px\">")
              .Append(E(Technician.Length > 0 ? Technician : "—")).Append("</div><div class=\"s\">").Append(E(Started.ToString("dd/MM/yyyy HH:mm") + L.T(" até ") + end.ToString("HH:mm"))).Append("</div></div>");
            sb.Append("</div>");

            // dados do atendimento
            sb.Append("<h2>").Append(E(L.T("Atendimento"))).Append("</h2><div class=\"card\"><table>");
            Meta(sb, L.T("Máquina"), u.Machine);
            if (Mode.Length > 0) Meta(sb, L.T("Modo"), Mode);
            Meta(sb, L.T("Técnico"), Technician.Length > 0 ? Technician : "—");
            Meta(sb, L.T("Usuário logado"), u.UserName + (u.Email.Length > 0 ? " (" + u.Email + ")" : ""));
            Meta(sb, L.T("Executado pela conta"), WindowsIdentity.GetCurrent().Name);
            Meta(sb, L.T("Sessão"), Started.ToString("dd/MM/yyyy HH:mm") + L.T(" até ") + end.ToString("HH:mm"));
            sb.Append("</table></div>");

            // 1. O que foi mudado
            sb.Append("<h2>").Append(E(L.T("O que foi mudado"))).Append("</h2><div class=\"card\">");
            if (changes.Count == 0 && errors.Count == 0) sb.Append("<div class=\"empty\">").Append(E(L.T("Nenhuma alteração foi feita nesta máquina durante a sessão."))).Append("</div>");
            else
            {
                sb.Append("<table><tr><th>").Append(E(L.T("Hora"))).Append("</th><th>").Append(E(L.T("Área"))).Append("</th><th>").Append(E(L.T("Alteração"))).Append("</th><th></th></tr>");
                foreach (var a in changes)
                    sb.Append("<tr><td class=\"tm\">").Append(a.When.ToString("HH:mm")).Append("</td><td class=\"area\">").Append(E(a.Area)).Append("</td><td>").Append(E(a.Text))
                      .Append("</td><td><span class=\"tag k\">").Append(E(L.T("Feito"))).Append("</span></td></tr>");
                foreach (var a in errors)
                    sb.Append("<tr><td class=\"tm\">").Append(a.When.ToString("HH:mm")).Append("</td><td class=\"area\">").Append(E(a.Area)).Append("</td><td class=\"err\">").Append(E(a.Text.TrimStart('✗', ' ')))
                      .Append("</td><td><span class=\"tag f\">").Append(E(L.T("Falha"))).Append("</span></td></tr>");
                sb.Append("</table>");
            }
            sb.Append("</div>");

            // 2. Pontos de atenção
            sb.Append("<h2>").Append(E(L.T("Pontos de atenção"))).Append("</h2><div class=\"card\">");
            if (att.Count == 0) sb.Append("<div class=\"good\">").Append(E(L.T("Nenhum ponto de atenção encontrado."))).Append("</div>");
            else
            {
                sb.Append("<table>");
                foreach (var a in att)
                    sb.Append("<tr><td style=\"width:110px\"><span class=\"tag ").Append(a.Level == 2 ? "c\">" + E(L.T("Crítico")) : "a\">" + E(L.T("Atenção"))).Append("</span></td><td class=\"area\">")
                      .Append(E(a.Area)).Append("</td><td>").Append(E(a.Text)).Append("</td></tr>");
                sb.Append("</table>");
            }
            sb.Append("</div>");
            ShopLinks(sb, att);

            // 3. Especificações (em duas colunas)
            sb.Append("<h2>").Append(E(L.T("Especificações da máquina"))).Append("</h2><div class=\"grid\">");
            foreach (var area in SpecAreas)
            {
                var g = groups.Find(x => x.Area == area);
                if (g == null) continue;
                sb.Append("<div class=\"card\"><h3>").Append(E(g.Area)).Append("</h3><table>");
                foreach (var kv in g.Items) sb.Append("<tr><td class=\"k\">").Append(E(kv.Key)).Append("</td><td>").Append(E(kv.Value)).Append("</td></tr>");
                sb.Append("</table></div>");
            }
            sb.Append("</div>");

            // assinatura
            sb.Append("<div class=\"sign\"><div>").Append(E(L.T("Técnico"))).Append(Technician.Length > 0 ? ": " + E(Technician) : "").Append("</div><div>")
              .Append(E(L.T("Responsável pela máquina"))).Append("</div></div>");
            sb.Append("<div class=\"foot\">").Append(E(L.T("Gerado pelo Manager IA"))).Append(" · ").Append(E(L.T("versão "))).Append(ver).Append(" · ").Append(end.ToString("dd/MM/yyyy HH:mm")).Append("</div>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        // Links de compra das peças que resolvem os pontos de atenção (os mesmos da aba Informações).
        // O endereço aparece escrito para continuar útil no relatório impresso ou em PDF.
        static void ShopLinks(StringBuilder sb, List<Advice> att)
        {
            var ids = new List<string>();
            foreach (var a in att) if (a.Level > 0 && Shop.Get(a.Shop) != null && !ids.Contains(a.Shop)) ids.Add(a.Shop);
            if (ids.Count == 0) return;
            sb.Append("<h2>").Append(E(L.T("Link de compras para melhorias que resolvem os problemas encontrados"))).Append("</h2><div class=\"card\">");
            foreach (var id in ids)
            {
                var it = Shop.Get(id);
                var areas = new List<string>();
                foreach (var a in att) if (a.Shop == id && !areas.Contains(a.Area)) areas.Add(a.Area);
                sb.Append("<h3>").Append(E(string.Join(" · ", areas.ToArray()) + ": " + it.Label)).Append("</h3><table>");
                foreach (var o in it.Options)
                    sb.Append("<tr><td style=\"width:55%\">").Append(E(o.Name)).Append("</td><td><a href=\"").Append(E(o.Url))
                      .Append("\" target=\"_blank\" rel=\"noopener noreferrer\">").Append(E(o.Url)).Append("</a></td></tr>");
                sb.Append("</table>");
            }
            sb.Append("<div class=\"empty\">").Append(E(L.T("Links de afiliado do Mercado Livre. Confira a compatibilidade e o preço antes de comprar."))).Append("</div></div>");
        }

        static void Meta(StringBuilder sb, string k, string v)
        {
            sb.Append("<tr><td class=\"k\">").Append(E(k)).Append("</td><td><b>").Append(E(v)).Append("</b></td></tr>");
        }
        // Especificações (registradas na abertura e ao atualizar a aba Informações).
        public static void RecordMachine(UserContext u, HwInfo h)
        {
            Clear(L.T("Usuário")); Clear("Hardware"); Clear(L.T("Armazenamento"));
            Set(L.T("Usuário"), L.T("Usuário do Windows"), u.UserName);
            Set(L.T("Usuário"), L.T("Conta Microsoft"), u.Email.Length > 0 ? u.Email : L.T("Nenhuma"));
            if (u.OfficeEmails.Count > 0) Set(L.T("Usuário"), L.T("Contas no Microsoft 365 (Office)"), string.Join(", ", u.OfficeEmails.ToArray()));
            Set(L.T("Usuário"), L.T("Tipo de conta"), u.AccountType);
            if (u.Tenant.Length > 0) Set(L.T("Usuário"), L.T("Organização (Entra ID)"), u.Tenant);
            Set(L.T("Usuário"), "Windows", u.WindowsName + " (build " + u.Build + L.T(", edição ") + u.EditionId + ")");

            Set("Hardware", L.T("Equipamento"), h.SystemModel);
            Set("Hardware", L.T("Processador"), h.CpuName + " · " + h.CpuCores + (h.CpuYear > 0 ? L.T(" · lançado em ~") + h.CpuYear : ""));
            Set("Hardware", L.T("Placa-mãe"), (h.BoardMaker + " " + h.BoardModel).Trim());
            Set("Hardware", "BIOS", h.Bios);
            Set("Hardware", L.T("Memória RAM"), Ui.Size(h.RamTotal) + " · " + h.RamSpeed + " · " + L.T("slots: ") + h.SlotsText());
            for (int i = 0; i < h.Disks.Count; i++)
            {
                var d = h.Disks[i];
                var sb = new StringBuilder(d.Model + (d.Kind.Length > 0 ? " (" + d.Kind + ")" : "") + " · " + Ui.Size(d.Size));
                if (d.Health != null) sb.Append(L.T(" · Saúde: ") + d.Health.Summary());
                foreach (var v in d.Volumes) sb.Append("\n" + v.Letter + " " + Ui.Size(v.Free) + L.T(" livres de ") + Ui.Size(v.Size));
                Set(L.T("Armazenamento"), L.T("Disco ") + (i + 1), sb.ToString());
            }
        }
    }
}
