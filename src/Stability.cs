using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Text.RegularExpressions;

namespace ManagerIA
{
    // Um acontecimento da linha do tempo (tela azul, desligamento, erro de disco, programa que fechou…).
    class StabEvent
    {
        public DateTime When;
        public string Kind = "", Title = "", Detail = "";
        public int Level;   // 1 atenção, 2 crítico
    }

    class StabReport
    {
        public int Days = 30;
        public List<StabEvent> Events = new List<StabEvent>();
        public List<Advice> Findings = new List<Advice>();
        public double Index = -1;        // índice de estabilidade do Windows (1 a 10), -1 = não disponível
        public double BootSec = -1;      // última inicialização medida pelo Windows
        public int Bsod, Shutdowns, Video, Disk, Hardware, AppCrash, AppHang, Services;
    }

    // Diagnóstico de travamentos: lê os registros de eventos do próprio Windows (só leitura, sem driver).
    static class Stability
    {
        static StabReport cache;
        static DateTime cacheAt;
        static readonly object lk = new object();

        // Guardado por 2 minutos: a aba Informações e a aba Travamentos usam a mesma leitura.
        public static StabReport Get(bool refresh)
        {
            lock (lk)
            {
                if (!refresh && cache != null && (DateTime.Now - cacheAt).TotalMinutes < 2) return cache;
                var r = Run(30);
                cache = r; cacheAt = DateTime.Now;
                return r;
            }
        }

        static string Since(int days) { return "TimeCreated[timediff(@SystemTime) <= " + ((long)days * 86400000L) + "]"; }

        static IEnumerable<EventRecord> Read(string log, string xpath, int max)
        {
            var list = new List<EventRecord>();
            try
            {
                var q = new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true };
                using (var rd = new EventLogReader(q))
                {
                    EventRecord e;
                    while (list.Count < max && (e = rd.ReadEvent()) != null) list.Add(e);
                }
            }
            catch { }
            return list;
        }

        static string Prop(EventRecord e, int i)
        {
            try { return i < e.Properties.Count ? Convert.ToString(e.Properties[i].Value) ?? "" : ""; } catch { return ""; }
        }

        static string Named(EventRecord e, string name)
        {
            try
            {
                using (var sel = new EventLogPropertySelector(new[] { "Event/EventData/Data[@Name='" + name + "']" }))
                {
                    var v = ((EventLogRecord)e).GetPropertyValues(sel);
                    return v.Count > 0 && v[0] != null ? Convert.ToString(v[0]) : "";
                }
            }
            catch { return ""; }
        }

        static DateTime When(EventRecord e) { return e.TimeCreated.HasValue ? e.TimeCreated.Value : DateTime.MinValue; }

        public static StabReport Run(int days)
        {
            var r = new StabReport { Days = days };
            var since = Since(days);

            // ---- Sistema: telas azuis, desligamentos, vídeo, disco, serviços
            var unexpected = new List<DateTime>();
            string sysQ = "*[System[(EventID=1001 or EventID=41 or EventID=6008 or EventID=4101 or EventID=7 or EventID=11 or EventID=51 or EventID=153 or EventID=129 or EventID=55" +
                          " or EventID=7000 or EventID=7009 or EventID=7011 or EventID=7023 or EventID=7024 or EventID=7026 or EventID=7031 or EventID=7034) and " + since + "]]";
            var svc = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Read("System", sysQ, 3000))
            {
                using (e)
                {
                    string prov = e.ProviderName ?? "";
                    var t = When(e);
                    switch (e.Id)
                    {
                        case 1001:
                            if (prov.Contains("WER-SystemErrorReporting") || prov == "BugCheck")
                            {
                                string txt = Drivers.BugCheckText(e);
                                int c = txt.IndexOf(": ");
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Tela azul"), Title = c > 0 ? txt.Substring(0, c) : txt, Detail = c > 0 ? txt.Substring(c + 2) : "", Level = 2 });
                                r.Bsod++;
                            }
                            break;
                        case 41:
                            if (prov.Contains("Kernel-Power"))
                            {
                                string bc = Named(e, "BugcheckCode");
                                if (bc.Length == 0 || bc == "0") unexpected.Add(t);   // com código de erro, a tela azul já entrou pelo 1001
                            }
                            break;
                        case 6008:
                            if (prov == "EventLog") unexpected.Add(t);
                            break;
                        case 4101:
                            if (prov == "Display")
                            {
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Vídeo"), Title = L.T("O driver de vídeo parou de responder e foi recuperado"), Detail = Prop(e, 0), Level = 1 });
                                r.Video++;
                            }
                            break;
                        case 7: case 11: case 51: case 153:
                            if (prov == "disk" || prov.StartsWith("Microsoft-Windows-Disk", StringComparison.OrdinalIgnoreCase))
                            {
                                string title = e.Id == 7 ? L.T("Setor danificado encontrado no disco") : e.Id == 11 ? L.T("Erro do controlador ao acessar o disco") :
                                               e.Id == 51 ? L.T("Erro ao gravar a memória virtual no disco") : L.T("O disco demorou e a leitura/gravação precisou ser repetida");
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Disco"), Title = title, Detail = Prop(e, 0), Level = e.Id == 153 ? 1 : 2 });
                                r.Disk++;
                            }
                            break;
                        case 129:
                            if (prov.StartsWith("stor", StringComparison.OrdinalIgnoreCase) || prov.StartsWith("iaStor", StringComparison.OrdinalIgnoreCase) || prov.Contains("nvme"))
                            {
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Disco"), Title = L.T("O controlador do disco travou e precisou ser reiniciado"), Detail = prov, Level = 1 });
                                r.Disk++;
                            }
                            break;
                        case 55:
                            if (prov.Contains("Ntfs"))
                            {
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Disco"), Title = L.T("Estrutura do sistema de arquivos corrompida"), Detail = Prop(e, 0), Level = 2 });
                                r.Disk++;
                            }
                            break;
                        default:
                            if (prov == "Service Control Manager")
                            {
                                string name = Prop(e, 0);
                                if (name.Length == 0) break;
                                int n; svc.TryGetValue(name, out n); svc[name] = n + 1;
                                string title = e.Id == 7026 ? L.T("Driver não carregou ao ligar") : e.Id == 7031 || e.Id == 7034 ? L.T("Serviço parou inesperadamente") : L.T("Serviço não iniciou");
                                r.Events.Add(new StabEvent { When = t, Kind = L.T("Serviço"), Title = title, Detail = name, Level = 1 });
                                r.Services++;
                            }
                            break;
                    }
                }
            }

            // Desligamentos: o Windows registra o mesmo incidente em dois eventos (41 e 6008); junta os que estão a menos de 10 min.
            unexpected.Sort();
            DateTime last = DateTime.MinValue;
            foreach (var t in unexpected)
            {
                if ((t - last).TotalMinutes < 10) continue;
                last = t;
                r.Events.Add(new StabEvent { When = t, Kind = L.T("Desligamento"), Title = L.T("Desligamento inesperado"), Detail = L.T("travou, reiniciou sozinha, faltou energia ou foi desligada no botão"), Level = 1 });
                r.Shutdowns++;
            }

            // ---- Erros de hardware (processador, memória, PCIe) registrados pelo próprio hardware
            foreach (var e in Read("System", "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and " + since + "]]", 500))
                using (e)
                {
                    bool fatal = e.Id == 1 || e.Id == 18 || e.Id == 20 || e.Id == 46;
                    r.Events.Add(new StabEvent { When = When(e), Kind = "Hardware", Title = fatal ? L.T("Erro grave de hardware (processador, memória ou placa)") : L.T("Erro de hardware corrigido automaticamente"), Detail = "WHEA " + e.Id, Level = fatal ? 2 : 1 });
                    r.Hardware++;
                }

            // ---- Programas que fecharam sozinhos ou pararam de responder
            var apps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var appMod = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Read("Application", "*[System[(EventID=1000 or EventID=1002) and " + since + "]]", 1500))
                using (e)
                {
                    string prov = e.ProviderName ?? "";
                    if (prov != "Application Error" && prov != "Application Hang") continue;
                    string app = Prop(e, 0);
                    if (app.Length == 0) continue;
                    bool hang = e.Id == 1002;
                    string mod = hang ? "" : Prop(e, 3);
                    int n; apps.TryGetValue(app, out n); apps[app] = n + 1;
                    if (mod.Length > 0 && !appMod.ContainsKey(app)) appMod[app] = mod;
                    r.Events.Add(new StabEvent { When = When(e), Kind = hang ? L.T("Programa travou") : L.T("Programa fechou"), Title = app, Detail = mod.Length > 0 ? L.T("falha em ") + mod : "", Level = 1 });
                    if (hang) r.AppHang++; else r.AppCrash++;
                }

            // ---- Tempo para ligar (o Windows mede em cada inicialização)
            foreach (var e in Read("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[EventID=100]]", 1))
                using (e)
                {
                    double ms;
                    if (double.TryParse(Named(e, "BootTime"), out ms) && ms > 0) r.BootSec = ms / 1000.0;
                }

            // ---- Índice de estabilidade (o mesmo do Monitor de Confiabilidade)
            try
            {
                string best = null; double idx = -1;
                foreach (var m in Wmi.Query("SELECT SystemStabilityIndex, TimeGenerated FROM Win32_ReliabilityStabilityMetrics"))
                {
                    string tg = Wmi.Str(m, "TimeGenerated");
                    if (best == null || string.CompareOrdinal(tg, best) > 0)
                    {
                        best = tg;
                        try { idx = Convert.ToDouble(m["SystemStabilityIndex"]); } catch { }
                    }
                }
                r.Index = idx;
            }
            catch { }

            r.Events.Sort((a, b) => b.When.CompareTo(a.When));
            Conclude(r, apps, appMod, svc);
            return r;
        }

        static void Conclude(StabReport r, Dictionary<string, int> apps, Dictionary<string, string> appMod, Dictionary<string, int> svc)
        {
            string area = L.T("Estabilidade"), per = L.T(" nos últimos ") + r.Days + L.T(" dias");
            var f = r.Findings;

            if (r.Bsod > 0)
            {
                var top = r.Events.Where(e => e.Kind == L.T("Tela azul")).GroupBy(e => e.Title).OrderByDescending(g => g.Count()).First();
                string hint = top.First().Detail;
                f.Add(new Advice { Level = r.Bsod >= 2 ? 2 : 1, Area = area, Text = r.Bsod + L.T(" tela(s) azul(is)") + per + L.T(". A mais frequente: ") + top.Key + (top.Count() > 1 ? " (" + top.Count() + "x)" : "") + (hint.Length > 0 ? " — " + hint : "") + "." });
            }
            bool hwFatal = r.Events.Any(e => e.Kind == "Hardware" && e.Level == 2);
            if (hwFatal || r.Hardware >= 5)   // um ou outro erro corrigido é normal; só alerta se for grave ou repetido
            {
                bool fatal = hwFatal;
                f.Add(new Advice { Level = fatal ? 2 : 1, Area = area, Text = r.Hardware + L.T(" erro(s) de hardware registrados pelo processador/placa") + per + L.T(". Verifique temperatura, memória RAM (teste de memória) e atualize a BIOS.") });
            }
            if (r.Disk > 0)
            {
                bool bad = r.Events.Any(e => e.Kind == L.T("Disco") && e.Level == 2);
                f.Add(new Advice { Level = bad ? 2 : 1, Area = area, Text = r.Disk + L.T(" aviso(s) de disco") + per + (bad ? L.T(" (setor danificado ou sistema de arquivos corrompido). Faça backup agora e confira a saúde do disco; pode ser hora de trocar.") : L.T(". Confira a saúde do disco, o cabo/conector e o driver de armazenamento.")) });
            }
            if (r.Shutdowns >= 2)
                f.Add(new Advice { Level = r.Shutdowns >= 5 ? 2 : 1, Area = area, Text = r.Shutdowns + L.T(" desligamento(s) inesperado(s)") + per + L.T(". Sem tela azul registrada, costuma ser energia (fonte, bateria, tomada/nobreak), superaquecimento ou a máquina desligada no botão por travar.") });
            if (r.Video >= 2)
                f.Add(new Advice { Level = 1, Area = area, Text = L.T("O driver de vídeo travou ") + r.Video + L.T(" vez(es)") + per + L.T(". Atualize o driver de vídeo (aba Atualizações → Drivers).") });
            foreach (var kv in apps.OrderByDescending(x => x.Value).Take(3))
            {
                if (kv.Value < 3) break;
                string mod; appMod.TryGetValue(kv.Key, out mod);
                f.Add(new Advice { Level = 1, Area = area, Text = kv.Key + L.T(" fechou ou travou ") + kv.Value + L.T(" vezes") + per + (string.IsNullOrEmpty(mod) ? "" : L.T(" (falha em ") + mod + ")") + L.T(". Atualize ou reinstale o programa.") });
            }
            foreach (var kv in svc.OrderByDescending(x => x.Value).Take(2))
            {
                if (kv.Value < 3) break;
                f.Add(new Advice { Level = 1, Area = area, Text = L.T("O serviço/driver \"") + kv.Key + L.T("\" falhou ") + kv.Value + L.T(" vezes") + per + L.T(". Atualize ou reinstale o programa/driver dono dele.") });
            }
            if (r.BootSec >= 120)
                f.Add(new Advice { Level = 1, Area = area, Text = L.T("A máquina levou ") + Math.Round(r.BootSec) + L.T(" s para ligar na última vez. Revise os programas que iniciam com o Windows (aba Otimização) e a saúde do disco.") });

            if (f.Count == 0)
                f.Add(new Advice { Level = 0, Area = area, Text = L.T("Nenhum travamento, tela azul ou erro de disco registrado") + per + "." });
            // ordem estável: mais grave primeiro, mantendo a ordem de importância dentro de cada nível
            var sorted = f.OrderByDescending(a => a.Level).ToList();
            f.Clear(); f.AddRange(sorted);
        }

        // Resumo para o relatório da sessão e para os pontos de atenção.
        public static void Record(StabReport r)
        {
            string area = L.T("Estabilidade (últimos 30 dias)");
            SessionLog.Clear(area);
            if (r.Index >= 0) SessionLog.Set(area, L.T("Índice de estabilidade"), r.Index.ToString("0.0") + " / 10");
            SessionLog.Set(area, L.T("Telas azuis"), r.Bsod.ToString());
            SessionLog.Set(area, L.T("Desligamentos inesperados"), r.Shutdowns.ToString());
            SessionLog.Set(area, L.T("Avisos de disco"), r.Disk.ToString());
            SessionLog.Set(area, L.T("Erros de hardware"), r.Hardware.ToString());
            SessionLog.Set(area, L.T("Programas que fecharam/travaram"), (r.AppCrash + r.AppHang).ToString());
            if (r.BootSec > 0) SessionLog.Set(area, L.T("Tempo para ligar"), Math.Round(r.BootSec) + " s");
            int i = 0;
            foreach (var a in r.Findings) if (a.Level > 0) SessionLog.Set(area, L.T("Diagnóstico ") + (++i), a.Text);
            SessionLog.SetAttention("stability", r.Findings);
        }
    }
}
