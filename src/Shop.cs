using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace ManagerIA
{
    class ShopOption { public string Name = "", Url = ""; }

    class ShopItem
    {
        public string Id = "", Type = "", Form = "", Capacity = "";
        public List<ShopOption> Options = new List<ShopOption>();
        public string Label { get { return (Type + " " + Form + " " + Capacity).Trim(); } }
    }

    // Catálogo de links de afiliado do Mercado Livre (resources\catalogo-afiliados.csv, embutido no exe).
    // Só escolhe o item compatível com a máquina; nenhum dado da máquina sai daqui.
    static class Shop
    {
        static Dictionary<string, ShopItem> items;
        static readonly object lk = new object();
        static readonly Regex SafeUrl = new Regex(@"^https://meli\.la/[A-Za-z0-9]{4,20}$");

        static Dictionary<string, ShopItem> Items
        {
            get
            {
                lock (lk)
                {
                    if (items == null) items = Load();
                    return items;
                }
            }
        }

        static Dictionary<string, ShopItem> Load()
        {
            var r = new Dictionary<string, ShopItem>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ManagerIA.Catalogo.csv"))
                {
                    if (s == null) return r;
                    using (var rd = new StreamReader(s, System.Text.Encoding.UTF8, true))
                    {
                        string line; bool header = true;
                        while ((line = rd.ReadLine()) != null)
                        {
                            if (header) { header = false; continue; }
                            var f = line.Split(';');
                            if (f.Length < 14 || f[0].Trim().Length == 0) continue;
                            var it = new ShopItem { Id = f[0].Trim(), Type = f[2].Trim(), Form = f[3].Trim(), Capacity = f[4].Trim() };
                            var opts = new List<Tuple<decimal, int, string, string>>();
                            for (int i = 8; i + 1 < f.Length && i <= 12; i += 2)
                            {
                                string url = f[i + 1].Trim(), name = f[i].Trim();
                                if (!SafeUrl.IsMatch(url)) continue;
                                // preço anotado no catálogo, ex.: "(R$ 1.049)"; sem preço vai para o fim
                                decimal price = decimal.MaxValue;
                                var pm = Regex.Match(name, @"\(R\$\s*([\d.]+)(?:,(\d+))?\)");
                                if (pm.Success) price = decimal.Parse(pm.Groups[1].Value.Replace(".", "") + (pm.Groups[2].Success ? "." + pm.Groups[2].Value : ""), System.Globalization.CultureInfo.InvariantCulture);
                                name = Regex.Replace(name, @"\s*\(R\$[^)]*\)\s*$", "");
                                name = Regex.Replace(name, @"^(Mais em conta|Recomendado|Superior)\s*:\s*", "", RegexOptions.IgnoreCase);
                                opts.Add(Tuple.Create(price, i, name, url));
                            }
                            // Links em ordem de preço, sem rótulo de nível.
                            opts.Sort((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : a.Item2.CompareTo(b.Item2));
                            for (int k = 0; k < opts.Count && k < 3; k++)
                                it.Options.Add(new ShopOption { Name = opts[k].Item3, Url = opts[k].Item4 });
                            if (it.Options.Count > 0) r[it.Id] = it;
                        }
                    }
                }
            }
            catch { }
            return r;
        }

        public static ShopItem Get(string id)
        {
            ShopItem it;
            return !string.IsNullOrEmpty(id) && Items.TryGetValue(id, out it) ? it : null;
        }

        static string First(params string[] ids)
        {
            foreach (var id in ids) if (Get(id) != null) return id;
            return "";
        }

        // Pente de memória compatível. Memória soldada (LPDDR) ou formato desconhecido: sem indicação.
        public static string ForRam(HwInfo h)
        {
            string t = h.RamType ?? "", f = h.RamForm ?? "";
            if (t.Length == 0 || f.Length == 0 || t.StartsWith("LP")) return "";
            long gb = (long)Math.Round(h.RamTotal / 1073741824.0);
            string form = f == "SODIMM" ? "sodimm" : "dimm";
            if (t == "DDR3") return form == "sodimm" ? First("ram-ddr3l-sodimm-8gb", "ram-ddr3l-sodimm-4gb") : "";
            if (t != "DDR4" && t != "DDR5") return "";
            string p = "ram-" + t.ToLowerInvariant() + "-" + form + "-";
            return gb < 8 ? First(p + "8gb", p + "16gb") : First(p + "16gb", p + "8gb");
        }

        // SSD para trocar o disco do Windows: NVMe pela geração do PCIe, senão SATA. Disco USB: sem indicação.
        public static string ForDisk(DiskInfo d)
        {
            string k = d.Kind ?? "", iface = d.Health != null ? d.Health.Interface : "";
            if (k.Contains("USB") || iface == "USB") return "";
            bool small = d.Size <= 300L * 1000 * 1000 * 1000;
            if (k.Contains("NVMe") || iface == "NVM Express")
            {
                string cur = d.Health != null ? (d.Health.Transfer ?? "").Split('|')[0] : "";
                if (cur.Contains("PCIe 4") || cur.Contains("PCIe 5")) return First("ssd-nvme-gen4-1tb", "ssd-nvme-gen3-1tb");
                return small ? First("ssd-nvme-gen3-512gb", "ssd-nvme-gen3-1tb") : First("ssd-nvme-gen3-1tb", "ssd-nvme-gen4-1tb");
            }
            if (k.StartsWith("SSD") || k.StartsWith("HD") || iface == "Serial ATA" || iface == "ATA")
                return small ? First("ssd-sata-480gb", "ssd-sata-1tb") : First("ssd-sata-1tb", "ssd-sata-480gb");
            return "";
        }

        // Abre o link pelo Explorer do usuário (navegador padrão, sem elevação). Só aceita links meli.la.
        public static void Open(string url)
        {
            if (url == null || !SafeUrl.IsMatch(url)) return;
            try { System.Diagnostics.Process.Start(Shell.Explorer, "\"" + url + "\""); } catch { }
        }
    }
}
