using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ManagerIA
{
    class Advice
    {
        public int Level;   // 0 tudo certo, 1 atenção, 2 crítico
        public string Area = "", Text = "";
        public string Shop = "";   // id no catálogo de afiliados (Shop) do item indicado, se houver
    }

    class ScorePart { public string Name = "", Note = ""; public int Points, Max; }

    // Nota geral da máquina de 0 a 100: processador 20, memória 20, disco 25, Windows 15, segurança 20 (bateria gasta desconta até 5).
    static class MachineScore
    {
        public static string Grade(int s)
        {
            return s >= 85 ? L.T("Ótima") : s >= 70 ? L.T("Boa") : s >= 50 ? L.T("Regular") : L.T("Ruim");
        }

        public static System.Drawing.Color Color(int s) { return s >= 70 ? Theme.Ok : s >= 50 ? Theme.Warn : Theme.Danger; }

        public static List<ScorePart> Compute(HwInfo h, double cpu, BatteryInfo bat, UserContext u, List<SecCheck> sec, DateTime lastUpdate, out int total)
        {
            var r = new List<ScorePart>();
            int year = DateTime.Now.Year;

            // processador
            int age = h.CpuYear > 0 ? year - h.CpuYear : -1;
            int p = age < 0 ? 12 : age <= 3 ? 20 : age <= 5 ? 16 : age <= 7 ? 11 : age <= 9 ? 6 : 3;
            if (cpu >= 80) p = Math.Max(0, p - 4);
            r.Add(new ScorePart { Name = L.T("Processador"), Points = p, Max = 20,
                Note = (h.CpuYear > 0 ? L.T("lançado em ~") + h.CpuYear : L.T("ano não identificado")) + (cpu >= 0 ? " · " + Math.Round(cpu) + L.T("% de uso") : "") });

            // memória
            double gb = h.RamTotal / 1073741824.0;
            double use = h.RamVisible > 0 ? (double)h.RamUsed / h.RamVisible : 0;
            int m = gb >= 15.5 ? 20 : gb >= 11.5 ? 17 : gb >= 7.5 ? 14 : gb >= 5.5 ? 9 : gb >= 3.5 ? 6 : 3;
            m = Math.Max(0, m - (use >= 0.85 ? 5 : use >= 0.75 ? 2 : 0));
            r.Add(new ScorePart { Name = L.T("Memória"), Points = m, Max = 20, Note = Math.Round(gb) + " GB · " + Math.Round(use * 100) + L.T("% em uso") });

            // disco do Windows
            string sys = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            int d = 0; string dn = "";
            foreach (var disk in h.Disks)
                foreach (var v in disk.Volumes)
                {
                    if (!v.Letter.Equals(sys, StringComparison.OrdinalIgnoreCase)) continue;
                    d += disk.Kind.StartsWith("SSD") ? 10 : disk.Kind.StartsWith("HD") ? 3 : 7;
                    var hh = disk.Health;
                    if (hh == null) d += 7;
                    else if (hh.Status == L.T("Ruim")) d += 0;
                    else if (hh.Problem) d += 4;
                    else d += hh.Life < 0 ? 9 : hh.Life >= 50 ? 10 : hh.Life >= 20 ? 7 : hh.Life >= 10 ? 4 : 2;
                    double free = v.Size > 0 ? (double)v.Free / v.Size : 0;
                    d += free >= 0.25 ? 5 : free >= 0.15 ? 3 : free >= 0.10 ? 1 : 0;
                    dn = (disk.Kind.Length > 0 ? disk.Kind : L.T("Disco")) + (hh != null && hh.Life >= 0 ? " · " + L.T("vida") + " " + hh.Life + "%" : "") + " · " + Ui.Size(v.Free) + L.T(" livres");
                }
            r.Add(new ScorePart { Name = L.T("Disco"), Points = Math.Min(25, d), Max = 25, Note = dn });

            // Windows
            int w = u.Build >= 22000 ? 8 : u.Build >= 19045 ? 7 : u.Build >= 10240 ? 4 : 0;
            int days = lastUpdate > DateTime.MinValue ? (int)(DateTime.Now - lastUpdate).TotalDays : -1;
            w += days < 0 ? 3 : days <= 35 ? 7 : days <= 60 ? 4 : days <= 120 ? 2 : 0;
            r.Add(new ScorePart { Name = "Windows", Points = w, Max = 15,
                Note = u.WindowsName + " · " + (days < 0 ? L.T("última atualização não informada") : (L.En ? "last update " + days + " day(s) ago" : "última atualização há " + days + " dia(s)")) });

            // segurança
            int s = sec != null ? SecurityInfo.Score(sec) : 10;
            int bad = sec != null ? sec.Count(x => x.Level == 2) : 0;
            r.Add(new ScorePart { Name = L.T("Segurança"), Points = s, Max = 20, Note = bad > 0 ? bad + L.T(" item(ns) crítico(s) na aba Segurança") : L.T("sem itens críticos") });

            // bateria (só desconta)
            if (bat != null && bat.Present && bat.Design > 0 && bat.Full > 0)
            {
                int health = (int)Math.Round(100.0 * bat.Full / bat.Design);
                int minus = health < 60 ? 5 : health < 80 ? 2 : 0;
                if (minus > 0) r.Add(new ScorePart { Name = L.T("Bateria"), Points = -minus, Max = 0, Note = health + L.T("% da capacidade original") });
            }
            total = Math.Max(0, Math.Min(100, r.Sum(x => x.Points)));
            return r;
        }
    }

    // Recomendações a partir do que foi lido: memória, processador, disco, bateria.
    static class Advisor
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        // Uso médio da CPU em ~3 s, direto do Windows (GetSystemTimes). Não usa os contadores de desempenho (PDH):
        // na primeira vez eles carregam os módulos de contadores de todos os programas instalados e podiam travar o programa por ~20 s.
        public static double SampleCpu()
        {
            long i0, k0, u0, i1, k1, u1;
            if (!GetSystemTimes(out i0, out k0, out u0)) return -1;
            System.Threading.Thread.Sleep(3000);
            if (!GetSystemTimes(out i1, out k1, out u1)) return -1;
            long idle = i1 - i0, total = (k1 - k0) + (u1 - u0); // o tempo de kernel já inclui o ocioso
            return total > 0 ? Math.Max(0, Math.Min(100, 100.0 * (total - idle) / total)) : -1;
        }

        static string Gb(long b) { return Ui.Size(b); }

        public static List<Advice> Analyze(HwInfo h, double cpuAvg, BatteryInfo bat, long winSize)
        {
            var r = new List<Advice>();
            int year = DateTime.Now.Year;

            // Memória
            double ramPct = h.RamVisible > 0 ? (double)h.RamUsed / h.RamVisible : 0;
            long gb = (long)Math.Round(h.RamTotal / 1073741824.0);
            string target = gb < 8 ? L.T("8 GB ou mais") : gb < 16 ? "16 GB" : "32 GB";
            int freeSlots = h.SlotsTotal - h.SlotsUsed;
            string how = !h.SlotsKnown ? L.T("A placa não informa quantos slots existem: abra a tampa ou consulte o manual para ver se há slot livre; se não houver, troque os pentes por outros de maior capacidade.") : freeSlots > 0 ? L.T("Há ") + freeSlots + L.T(" slot(s) livre(s): dá para adicionar um pente.") : L.T("Todos os slots estão ocupados: troque os pentes por outros de maior capacidade.");
            if (ramPct >= 0.85)
                r.Add(new Advice { Level = 2, Area = L.T("Memória"), Shop = Shop.ForRam(h), Text = L.T("Memória RAM com uso alto (") + Math.Round(ramPct * 100) + L.T("% de ") + gb + L.T(" GB). Recomendado upgrade para ") + target + ". " + how });
            else if (gb > 0 && gb < 8)
                r.Add(new Advice { Level = 1, Area = L.T("Memória"), Shop = Shop.ForRam(h), Text = L.T("Pouca memória para o Windows atual (") + gb + L.T(" GB). Recomendado upgrade para 8 GB ou mais. ") + how });
            else if (ramPct >= 0.75)
                r.Add(new Advice { Level = 1, Area = L.T("Memória"), Shop = Shop.ForRam(h), Text = L.T("Memória RAM com uso moderado (") + Math.Round(ramPct * 100) + L.T("% de ") + gb + L.T(" GB). Se a máquina ficar lenta, considere upgrade para ") + target + "." });
            else
                r.Add(new Advice { Level = 0, Area = L.T("Memória"), Text = L.T("Memória RAM adequada (") + Math.Round(ramPct * 100) + L.T("% de ") + gb + L.T(" GB em uso).") });

            // Processador
            int age = h.CpuYear > 0 ? year - h.CpuYear : -1;
            bool old = age >= 8, aging = age >= 6 && age < 8;
            if (old)
                r.Add(new Advice { Level = 2, Area = L.T("Processador"), Text = L.T("Processador antigo (lançado em ~") + h.CpuYear + L.T(", há ") + age + L.T(" anos). Recomendada a troca da máquina.") });
            if (cpuAvg >= 80)
                r.Add(new Advice { Level = old ? 2 : 1, Area = L.T("Processador"), Text = "CPU com uso alto agora (" + Math.Round(cpuAvg) + L.T("% em média). Verifique os programas abertos e possíveis vírus; se continuar alto mesmo com a máquina parada, recomendamos formatar") + (old ? L.T(" ou, melhor, trocar a máquina.") : ".") });
            if (aging)
                r.Add(new Advice { Level = 1, Area = L.T("Processador"), Text = L.T("Processador com ") + age + L.T(" anos (lançado em ~") + h.CpuYear + L.T("). Ainda atende, mas vale planejar a troca da máquina.") });
            if (!old && !aging && cpuAvg < 80)
                r.Add(new Advice { Level = 0, Area = L.T("Processador"), Text = L.T("Processador sem alertas") + (cpuAvg >= 0 ? " (" + Math.Round(cpuAvg) + L.T("% de uso agora)") : "") + (h.CpuYear > 0 ? L.T(", lançado em ~") + h.CpuYear : "") + "." });

            // Armazenamento (disco do Windows)
            string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
            bool diskOk = true;
            foreach (var d in h.Disks)
            {
                if (d.Health != null && d.Health.Problem)
                {
                    diskOk = false;
                    r.Add(new Advice { Level = 2, Area = L.T("Disco"), Shop = Shop.ForDisk(d), Text = L.T("O disco ") + d.Model + L.T(" está com problema de saúde (") + d.Health.Summary() + L.T("). Faça backup e troque o disco.") });
                }
                foreach (var v in d.Volumes)
                {
                    if (!v.Letter.Equals(sys, StringComparison.OrdinalIgnoreCase) || v.Size <= 0) continue;
                    double used = 1 - (double)v.Free / v.Size;
                    string win = winSize > 0 ? L.T(" O Windows (pasta ") + sys + "\\Windows) ocupa " + Gb(winSize) + " (" + Math.Round(100.0 * winSize / v.Size) + L.T("% do disco).") : "";
                    string upg = d.Size <= 300L * 1000 * 1000 * 1000 ? L.T("um SSD de 512 GB") : L.T("um SSD de 1 TB");
                    if (used >= 0.9)
                    { diskOk = false; r.Add(new Advice { Level = 2, Area = L.T("Disco"), Shop = Shop.ForDisk(d), Text = L.T("Disco ") + sys + L.T(" quase cheio: ") + Gb(v.Free) + L.T(" livres de ") + Gb(v.Size) + " (" + Math.Round(used * 100) + L.T("% usado).") + win + L.T(" Rode a Limpeza; se continuar acima de 85%, recomendado upgrade para ") + upg + "." }); }
                    else if (used >= 0.8)
                    { diskOk = false; r.Add(new Advice { Level = 1, Area = L.T("Disco"), Shop = Shop.ForDisk(d), Text = L.T("Disco ") + sys + L.T(" com ") + Math.Round(used * 100) + L.T("% usado (") + Gb(v.Free) + L.T(" livres).") + win + L.T(" Faça a limpeza e acompanhe; se passar de 85%, recomendado upgrade para ") + upg + "." }); }
                    if (d.Size <= 130L * 1000 * 1000 * 1000)
                    { diskOk = false; r.Add(new Advice { Level = 1, Area = L.T("Disco"), Shop = Shop.ForDisk(d), Text = L.T("Disco de ") + Gb(d.Size) + L.T(" é pequeno para o Windows atual. Recomendado upgrade para um SSD de 256 GB ou mais.") }); }
                    if (d.Kind.StartsWith("HD"))
                    { diskOk = false; r.Add(new Advice { Level = 1, Area = L.T("Disco"), Shop = Shop.ForDisk(d), Text = L.T("O Windows está num HD (disco mecânico). Trocar por um SSD deixa a máquina muito mais rápida.") }); }
                    if (winSize > 40L * 1024 * 1024 * 1024)
                    { r.Add(new Advice { Level = 1, Area = L.T("Disco"), Text = L.T("A pasta do Windows está grande (") + Gb(winSize) + L.T("). Rode a Limpeza (cache do Windows Update e instalação anterior).") }); }
                    if (diskOk)
                        r.Add(new Advice { Level = 0, Area = L.T("Disco"), Text = L.T("Disco ") + sys + L.T(" com espaço suficiente: ") + Gb(v.Free) + L.T(" livres de ") + Gb(v.Size) + "." + (winSize > 0 ? win : "") });
                }
            }

            // Bateria
            if (bat != null && bat.Present && bat.Design > 0 && bat.Full > 0)
            {
                int health = (int)Math.Round(100.0 * bat.Full / bat.Design);
                if (health < 60) r.Add(new Advice { Level = 2, Area = L.T("Bateria"), Text = L.T("Bateria com só ") + health + L.T("% da capacidade original. Recomendada a troca da bateria.") });
                else if (health < 80) r.Add(new Advice { Level = 1, Area = L.T("Bateria"), Text = L.T("Bateria com ") + health + L.T("% da capacidade original. Desgaste moderado; a troca pode ser necessária em breve.") });
            }
            r.Sort((a, b) => b.Level.CompareTo(a.Level));
            return r;
        }
    }
}
