using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ManagerIA
{
    class ModuleInfo { public string Slot = "", Desc = ""; }
    class VolInfo { public string Letter = "", Label = ""; public long Size, Free; }
    class DiskInfo { public string Model = "", Kind = ""; public long Size; public List<VolInfo> Volumes = new List<VolInfo>(); public DiskHealth Health; }

    // Saúde do disco (SMART / contadores de confiabilidade do Windows). -1 = não informado.
    class DiskHealth
    {
        public string Status = "";      // Saudável, Atenção, Ruim
        public bool Problem;
        public long Temp = -1, TempMax = -1, Life = -1, Hours = -1, Cycles = -1, ReadErr = -1, WriteErr = -1, ReadUncorrected = -1;
        // detalhes no estilo CrystalDiskInfo
        public string Firmware = "", Serial = "", Interface = "", Transfer = "", Standard = "", Features = "", Rotation = "";
        public double ReadGB = -1, WrittenGB = -1;
        public long UnsafeShutdowns = -1, MediaErrors = -1, Spare = -1;
        public bool FromNvme;
        public List<string> Notes = new List<string>();
        public string Summary()
        {
            var s = Status + (Life >= 0 ? L.T(" (vida restante ") + Life + "%)" : "");
            if (Temp >= 0) s += " · " + Temp + " °C";
            if (Hours >= 0) s += " · " + Ui.Num(Hours) + L.T(" h ligado");
            if (Notes.Count > 0) s += " · " + string.Join("; ", Notes.ToArray());
            return s;
        }
    }

    class HwInfo
    {
        public string CpuName = "", CpuCores = "", CpuClock = "";
        public int CpuYear;
        public string BoardMaker = "", BoardModel = "", Bios = "", SystemModel = "";
        public long RamTotal, RamVisible, RamUsed;
        public string RamSpeed = "";
        // Para indicar o pente certo: tipo (DDR3/DDR4/DDR5; LPDDR = soldada) e formato (SODIMM = notebook, DIMM = desktop).
        public string RamType = "", RamForm = "";
        public int SlotsTotal, SlotsUsed;
        public bool SlotsKnown;   // false = a placa não informa o total de slots de forma confiável
        public string SlotsText()
        {
            return SlotsKnown ? SlotsUsed + L.T(" em uso de ") + SlotsTotal : SlotsUsed + L.T(" em uso (total não informado pela placa)");
        }
        public List<ModuleInfo> Modules = new List<ModuleInfo>();
        public List<DiskInfo> Disks = new List<DiskInfo>();
    }

    // Tamanho da pasta do Windows: medido uma vez por sessão, numa thread de baixa prioridade.
    static class WindowsSize
    {
        public static long Value = -1;
        static readonly object lk = new object();
        public static long Measure()
        {
            lock (lk)
            {
                if (Value >= 0) return Value;
                // sem baixar a prioridade da thread: em prioridade mínima ela segurava a coleta de memória e travava a tela
                Value = FS.DirSize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                return Value;
            }
        }
    }

    static class HardwareInfo
    {
        static HwInfo cache;
        static readonly object lk = new object();

        static volatile int gen;
        // Sem lock: não espera uma leitura em andamento (ela é descartada).
        public static void Reset() { gen++; cache = null; }

        // Leitura guardada para a sessão inteira; refresh = ler tudo de novo.
        public static HwInfo Get(bool refresh)
        {
            lock (lk)
            {
                var c = cache;
                if (!refresh && c != null) return c;
                int g = gen;
                c = Collect();
                if (g == gen) cache = c;
                return c;
            }
        }

        public static HwInfo Collect()
        {
            var h = new HwInfo();

            var cpus = Wmi.Query("SELECT * FROM Win32_Processor");
            if (cpus.Count > 0)
            {
                var c = cpus[0];
                h.CpuName = Regex.Replace(Wmi.Str(c, "Name"), @"\s+", " ");
                long cores = 0, threads = 0;
                foreach (var x in cpus) { cores += Wmi.Long(x, "NumberOfCores"); threads += Wmi.Long(x, "NumberOfLogicalProcessors"); }
                h.CpuCores = cores + L.T(" núcleos / ") + threads + " threads" + (cpus.Count > 1 ? " (" + cpus.Count + L.T(" processadores)") : "");
                long mhz = Wmi.Long(c, "MaxClockSpeed");
                if (mhz > 0) h.CpuClock = (mhz / 1000.0).ToString("0.00", Ui.Pt) + " GHz";
                h.CpuYear = CpuYear.Guess(h.CpuName);
            }

            foreach (var b in Wmi.Query("SELECT * FROM Win32_BaseBoard"))
            {
                h.BoardMaker = Wmi.Str(b, "Manufacturer");
                string ver = Wmi.Str(b, "Version");
                h.BoardModel = Wmi.Str(b, "Product") + (Junk(ver) || ver.Length < 2 ? "" : " (" + ver + ")");
                break;
            }
            foreach (var b in Wmi.Query("SELECT * FROM Win32_BIOS"))
            {
                string v = Wmi.Str(b, "SMBIOSBIOSVersion");
                string d = Wmi.Str(b, "ReleaseDate");
                d = d.Length >= 8 ? d.Substring(6, 2) + "/" + d.Substring(4, 2) + "/" + d.Substring(0, 4) : "";
                h.Bios = v + (d.Length > 0 ? " (" + d + ")" : "");
                break;
            }
            foreach (var s in Wmi.Query("SELECT * FROM Win32_ComputerSystem"))
            {
                string mk = Wmi.Str(s, "Manufacturer"), md = Wmi.Str(s, "Model");
                if (!Junk(mk) && !Junk(md)) h.SystemModel = (mk + " " + md).Trim();
                h.RamTotal = Wmi.Long(s, "TotalPhysicalMemory");
                break;
            }
            foreach (var o in Wmi.Query("SELECT * FROM Win32_OperatingSystem"))
            {
                long tot = Wmi.Long(o, "TotalVisibleMemorySize") * 1024, free = Wmi.Long(o, "FreePhysicalMemory") * 1024;
                h.RamVisible = tot; h.RamUsed = tot - free;
                break;
            }

            long sumMods = 0;
            var speeds = new List<string>();
            foreach (var m in Wmi.Query("SELECT * FROM Win32_PhysicalMemory"))
            {
                long cap = Wmi.Long(m, "Capacity");
                sumMods += cap;
                long sp = Wmi.Long(m, "ConfiguredClockSpeed");
                if (sp <= 0) sp = Wmi.Long(m, "Speed");
                string type = MemType((int)Wmi.Long(m, "SMBIOSMemoryType"), (int)Wmi.Long(m, "MemoryType"));
                string slot = Wmi.Str(m, "DeviceLocator");
                if (slot.Length == 0) slot = Wmi.Str(m, "BankLabel");
                string maker = Wmi.Str(m, "Manufacturer");
                if (Junk(maker) || Regex.IsMatch(maker, "^[0-9A-Fa-f]+$")) maker = "";
                string desc = Ui.Size(cap) + (type.Length > 0 ? " " + type : "") + (sp > 0 ? " · " + sp + " MHz" : "") + (maker.Length > 0 ? " · " + maker : "");
                h.Modules.Add(new ModuleInfo { Slot = "Slot " + slot, Desc = desc });
                if (h.RamType.Length == 0 && type.Length > 0) h.RamType = type;
                if (h.RamForm.Length == 0)
                {
                    long ff = Wmi.Long(m, "FormFactor");
                    h.RamForm = ff == 12 ? "SODIMM" : ff == 8 ? "DIMM" : "";
                }
                string spd = (sp > 0 ? sp + " MHz" : "") + (type.Length > 0 ? " (" + type + ")" : "");
                if (spd.Length > 0 && !speeds.Contains(spd)) speeds.Add(spd);
            }
            if (sumMods > 0) h.RamTotal = sumMods;
            h.RamSpeed = speeds.Count > 0 ? string.Join(", ", speeds.ToArray()) : L.T("Não informado");
            h.SlotsUsed = h.Modules.Count;
            // Slots: o "MemoryDevices" do Win32_PhysicalMemoryArray costuma vir errado em notebook (BIOS informa 4, 6, 8…).
            // Primeiro conta os slots reais (DIMM/SO-DIMM) na tabela SMBIOS, como o CPU-Z; depois confere se o número é plausível.
            int smUsed, smSlots = SmbiosSlots(out smUsed);
            long slots = 0;
            if (smSlots > 0) { slots = smSlots; if (smUsed > 0) h.SlotsUsed = smUsed; }
            else
                foreach (var a in Wmi.Query("SELECT * FROM Win32_PhysicalMemoryArray"))
                {
                    long use = Wmi.Long(a, "Use");
                    if (use == 3 || use == 0) slots += Wmi.Long(a, "MemoryDevices");
                }
            bool notebook = h.RamForm == "SODIMM" || IsPortable();
            int max = notebook ? 4 : 8;   // notebook comum tem 1 ou 2 slots (workstation/gamer até 4); desktop até 8
            h.SlotsKnown = slots > 0 && slots <= max && !(notebook && slots == 3);
            h.SlotsTotal = h.SlotsKnown ? (int)Math.Max(slots, h.SlotsUsed) : 0;

            Disks(h);
            return h;
        }

        static void Disks(HwInfo h)
        {
            var kinds = new Dictionary<string, string>();
            var health = new Dictionary<string, DiskHealth>();
            foreach (var p in Wmi.Query(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
            {
                string id = Wmi.Str(p, "DeviceId");
                long mt = Wmi.Long(p, "MediaType"), bus = Wmi.Long(p, "BusType");
                string k = mt == 4 ? "SSD" : mt == 3 ? "HD" : "";
                if (bus == 17) k = (k.Length > 0 ? k : "SSD") + " NVMe";
                else if (bus == 7) k = (k + " USB").Trim();
                kinds[id] = k;
                health[id] = ReadHealth(p);
            }
            // Liga disco → partição → unidade pelas classes de associação (mais confiável que ASSOCIATORS OF).
            var partToDisk = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Wmi.Query("SELECT * FROM Win32_DiskDriveToDiskPartition"))
                partToDisk[PathId(Wmi.Str(r, "Dependent"))] = PathId(Wmi.Str(r, "Antecedent"));
            var logical = new Dictionary<string, System.Management.ManagementObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var ld in Wmi.Query("SELECT * FROM Win32_LogicalDisk")) logical[Wmi.Str(ld, "DeviceID")] = ld;
            var volsByDisk = new Dictionary<string, List<VolInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Wmi.Query("SELECT * FROM Win32_LogicalDiskToPartition"))
            {
                string disk, letter = PathId(Wmi.Str(r, "Dependent"));
                System.Management.ManagementObject ld;
                if (!partToDisk.TryGetValue(PathId(Wmi.Str(r, "Antecedent")), out disk) || !logical.TryGetValue(letter, out ld)) continue;
                List<VolInfo> vl;
                if (!volsByDisk.TryGetValue(disk, out vl)) { vl = new List<VolInfo>(); volsByDisk[disk] = vl; }
                vl.Add(new VolInfo { Letter = letter, Label = Wmi.Str(ld, "VolumeName"), Size = Wmi.Long(ld, "Size"), Free = Wmi.Long(ld, "FreeSpace") });
            }

            var disks = Wmi.Query("SELECT * FROM Win32_DiskDrive");
            disks.Sort((a, b) => Wmi.Long(a, "Index").CompareTo(Wmi.Long(b, "Index")));
            foreach (var d in disks)
            {
                long size = Wmi.Long(d, "Size");
                if (size <= 0) continue;
                var di = new DiskInfo { Model = Wmi.Str(d, "Model"), Size = size };
                string k, idx = Wmi.Long(d, "Index").ToString();
                if (!kinds.TryGetValue(idx, out k) || k.Length == 0)
                    k = Wmi.Str(d, "InterfaceType") == "USB" ? "USB" : "";
                di.Kind = k;
                DiskHealth dh;
                if (health.TryGetValue(idx, out dh))
                {
                    di.Health = dh;
                    if (dh.Interface == "NVM Express") EnrichNvme(dh, (int)Wmi.Long(d, "Index"), Wmi.Str(d, "PNPDeviceID"));
                    if (dh.Firmware.Length == 0) dh.Firmware = Wmi.Str(d, "FirmwareRevision");
                    if (dh.Serial.Length == 0) dh.Serial = Wmi.Str(d, "SerialNumber");
                    Evaluate(dh);
                }
                else
                {
                    // Windows 7: sem MSFT_PhysicalDisk, usa só o status SMART do próprio disco
                    string st = Wmi.Str(d, "Status");
                    di.Health = new DiskHealth { Status = st == "OK" ? L.T("Saudável") : st.Length > 0 ? L.T("Atenção (") + st + ")" : L.T("Não informado"), Problem = st.Length > 0 && st != "OK" };
                }
                List<VolInfo> vols;
                if (volsByDisk.TryGetValue(Wmi.Str(d, "DeviceID"), out vols))
                {
                    vols.Sort((a, b) => string.Compare(a.Letter, b.Letter, StringComparison.OrdinalIgnoreCase));
                    di.Volumes.AddRange(vols);
                }
                h.Disks.Add(di);
            }
        }

        static long N(System.Management.ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? -1 : Convert.ToInt64(v); } catch { return -1; }
        }

        static DiskHealth ReadHealth(System.Management.ManagementObject p)
        {
            var h = new DiskHealth();
            long hs = Wmi.Long(p, "HealthStatus");
            h.Status = hs == 0 ? L.T("Saudável") : hs == 1 ? L.T("Atenção") : hs == 2 ? L.T("Ruim") : L.T("Não informado");
            h.Problem = hs == 1 || hs == 2;
            long bus = Wmi.Long(p, "BusType"), spin = N(p, "SpindleSpeed"), media = Wmi.Long(p, "MediaType");
            h.Interface = bus == 17 ? "NVM Express" : bus == 11 ? "Serial ATA" : bus == 7 ? "USB" : bus == 10 ? "SAS" : bus == 8 ? "RAID" : bus == 3 ? "ATA" : bus == 1 ? "SCSI" : "";
            h.Rotation = media == 4 || spin == 0 ? "---- (SSD)" : spin > 0 && spin < 100000 ? Ui.Num(spin) + " RPM" : "";
            h.Firmware = Wmi.Str(p, "FirmwareVersion");
            h.Serial = Wmi.Str(p, "SerialNumber");
            if (bus == 11 || bus == 3) h.Features = "S.M.A.R.T.";
            try
            {
                foreach (System.Management.ManagementObject rc in p.GetRelated("MSFT_StorageReliabilityCounter"))
                {
                    h.Temp = N(rc, "Temperature"); h.TempMax = N(rc, "TemperatureMax");
                    h.Hours = N(rc, "PowerOnHours"); h.Cycles = N(rc, "StartStopCycleCount");
                    h.ReadErr = N(rc, "ReadErrorsTotal"); h.WriteErr = N(rc, "WriteErrorsTotal");
                    h.ReadUncorrected = N(rc, "ReadErrorsUncorrected");
                    long wear = N(rc, "Wear");
                    if (wear >= 0 && wear <= 100) h.Life = 100 - wear;
                    if (h.Temp == 0) h.Temp = -1;
                    if (h.TempMax == 0) h.TempMax = -1;
                    break;
                }
            }
            catch { }
            return h;
        }

        // Regras de alerta (depois de juntar contadores do Windows e o SMART do NVMe).
        static void Evaluate(DiskHealth h)
        {
            Action<string> warn = note => { h.Problem = true; h.Notes.Add(note); if (h.Status == L.T("Saudável")) h.Status = L.T("Atenção"); };
            if (h.Life >= 0 && h.Life < 10) warn(L.T("vida útil quase no fim"));
            if (h.ReadUncorrected > 0) warn(h.ReadUncorrected + L.T(" erros de leitura não corrigidos"));
            if (h.MediaErrors > 0) warn(h.MediaErrors + L.T(" erros de mídia"));
            if (h.Temp >= 70) warn(L.T("temperatura alta"));
        }

        // SMART direto do NVMe (o mesmo que o CrystalDiskInfo mostra). Sem administrador, fica com os contadores do Windows.
        static void EnrichNvme(DiskHealth h, int index, string pnpId)
        {
            h.Transfer = PcieLink.For(pnpId);
            NvmeSmart.Data n = null;
            try { n = NvmeSmart.Read(index); } catch { }
            if (n == null) return;
            h.FromNvme = true;
            if (n.PercentUsed >= 0) h.Life = Math.Max(0, 100 - n.PercentUsed);
            if (n.Temp > -200 && n.Temp < 150) h.Temp = n.Temp;
            h.Hours = n.Hours; h.Cycles = n.PowerCycles; h.ReadGB = n.ReadGB; h.WrittenGB = n.WrittenGB;
            h.UnsafeShutdowns = n.UnsafeShutdowns; h.MediaErrors = n.MediaErrors; h.Spare = n.Spare;
            if (n.Firmware.Length > 0) h.Firmware = n.Firmware;
            if (n.Serial.Length > 0) h.Serial = n.Serial;
            h.Standard = n.Version;
            var f = new List<string> { "S.M.A.R.T." };
            if (n.Trim) f.Add("TRIM");
            if (n.WriteCache) f.Add("VolatileWriteCache");
            h.Features = string.Join(", ", f.ToArray());
            if ((n.CriticalWarning & 0x0C) != 0) { h.Status = L.T("Ruim"); h.Problem = true; h.Notes.Add(L.T("o SSD avisou falha de confiabilidade ou modo somente leitura")); }
            else if (n.CriticalWarning != 0) { h.Problem = true; h.Notes.Add(L.T("o SSD emitiu um alerta crítico (código ") + n.CriticalWarning + ")"); if (h.Status == L.T("Saudável")) h.Status = L.T("Atenção"); }
            if (n.Spare >= 0 && n.SpareThreshold > 0 && n.Spare < n.SpareThreshold) { h.Problem = true; h.Notes.Add(L.T("área reserva abaixo do limite")); if (h.Status == L.T("Saudável")) h.Status = L.T("Atenção"); }
        }

        // Extrai o DeviceID de um caminho WMI como \\PC\root\cimv2:Win32_DiskDrive.DeviceID="\\\\.\\PHYSICALDRIVE0"
        static string PathId(string path)
        {
            var m = Regex.Match(path ?? "", "DeviceID=\"(.*)\"$");
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : "";
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[] buf, uint size);

        // Conta os soquetes de memória na tabela SMBIOS (estruturas tipo 17). Só DIMM (0x09) e SO-DIMM (0x0D) são slots;
        // memória soldada aparece como "Row of chips" ou "Die" e não conta. used = slots com pente (tamanho diferente de 0).
        static int SmbiosSlots(out int used)
        {
            used = 0;
            try
            {
                const uint RSMB = 0x52534D42;
                uint n = GetSystemFirmwareTable(RSMB, 0, null, 0);
                if (n < 8 || n > 1024 * 1024) return 0;
                var b = new byte[n];
                if (GetSystemFirmwareTable(RSMB, 0, b, n) != n) return 0;
                int len = BitConverter.ToInt32(b, 4), p = 8, end = Math.Min(b.Length, 8 + len), slots = 0;
                while (p + 4 <= end)
                {
                    int type = b[p], fl = b[p + 1];
                    if (fl < 4 || p + fl > end) break;
                    if (type == 17 && fl >= 0x0F)
                    {
                        int size = BitConverter.ToUInt16(b, p + 0x0C), ff = b[p + 0x0E];
                        if (ff == 0x09 || ff == 0x0D) { slots++; if (size != 0) used++; }
                    }
                    if (type == 127) break;
                    int q = p + fl;   // pula a área de textos (termina em dois zeros)
                    while (q + 1 < end && (b[q] != 0 || b[q + 1] != 0)) q++;
                    p = q + 2;
                }
                return slots;
            }
            catch { used = 0; return 0; }
        }

        static bool IsPortable()
        {
            try
            {
                foreach (var e in Wmi.Query("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                {
                    var t = e["ChassisTypes"] as ushort[];
                    if (t != null) foreach (var c in t) if (c == 8 || c == 9 || c == 10 || c == 14 || c == 30 || c == 31 || c == 32) return true;
                }
            }
            catch { }
            return false;
        }

        static string MemType(int smbios, int legacy)
        {
            switch (smbios)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
            }
            switch (legacy)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
            }
            return "";
        }

        public static bool Junk(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            string l = s.ToLowerInvariant();
            return l.Contains("o.e.m") || l.Contains("default string") || l == "system product name" || l == "system manufacturer"
                || l == "not applicable" || l == "unknown" || l == "undefined" || l == "none" || l == "to be filled";
        }
    }

    // Ano aproximado de lançamento, deduzido da geração no nome do processador.
    static class CpuYear
    {
        public static int Guess(string name)
        {
            string n = Regex.Replace(name ?? "", @"\((R|TM|C)\)", "", RegexOptions.IgnoreCase);
            Match m;

            m = Regex.Match(n, @"Core\s+Ultra\s+\d\s+(\d)\d\d", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[1].Value, "1:2023,2:2024,3:2025");

            m = Regex.Match(n, @"Core\s+[3579]\s+(\d)\d\d[A-Z]", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[1].Value, "1:2024,2:2025");

            m = Regex.Match(n, @"i[3579]-(\d{4,5})", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string num = m.Groups[1].Value;
                if (num.Length == 5 || num[0] == '1')
                    return Pick(num.Substring(0, 2), "10:2020,11:2021,12:2022,13:2023,14:2024");
                return Pick(num.Substring(0, 1), "2:2011,3:2012,4:2013,5:2015,6:2015,7:2017,8:2017,9:2018");
            }
            if (Regex.IsMatch(n, @"i[3579]\s*\d{3}\b", RegexOptions.IgnoreCase)) return 2009;
            if (Regex.IsMatch(n, @"Core\s*2", RegexOptions.IgnoreCase)) return 2007;

            m = Regex.Match(n, @"Ryzen\s+AI", RegexOptions.IgnoreCase);
            if (m.Success) return 2024;
            m = Regex.Match(n, @"Ryzen\s+(Threadripper\s+)?(PRO\s+)?\d*\s*(PRO\s+)?(\d)\d{3}", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[4].Value, "1:2017,2:2018,3:2019,4:2020,5:2021,6:2022,7:2022,8:2024,9:2024");

            m = Regex.Match(n, @"\bN(50|95|97|100|150|200|250|300|305|350|355)\b");
            if (m.Success) return 2023;
            m = Regex.Match(n, @"(Celeron|Pentium).*\bN(\d)\d{3}", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[2].Value, "2:2013,3:2016,4:2019,5:2021,6:2021");
            m = Regex.Match(n, @"(Celeron|Pentium).*\bJ(\d)\d{3}", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[2].Value, "1:2013,2:2014,3:2016,4:2018,6:2021");
            m = Regex.Match(n, @"(Celeron|Pentium).*\bG(\d)\d{3}", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[2].Value, "1:2013,3:2014,4:2016,5:2018,6:2020,7:2021");

            m = Regex.Match(n, @"Xeon.*E3-12\d\d\s*v(\d)", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[1].Value, "2:2012,3:2013,4:2015,5:2015,6:2016");
            if (Regex.IsMatch(n, @"Xeon.*E3-12\d\d\b", RegexOptions.IgnoreCase)) return 2011;
            m = Regex.Match(n, @"Xeon.*E-2(\d)\d\d", RegexOptions.IgnoreCase);
            if (m.Success) return Pick(m.Groups[1].Value, "1:2018,2:2019,3:2021,4:2024");
            return 0;
        }

        static int Pick(string key, string map)
        {
            foreach (var pair in map.Split(','))
            {
                var kv = pair.Split(':');
                if (kv[0] == key) return int.Parse(kv[1]);
            }
            return 0;
        }
    }
}
