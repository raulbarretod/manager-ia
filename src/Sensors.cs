using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ManagerIA
{
    class GpuInfo { public string Name = "", Memory = "", Driver = "", Resolution = ""; }
    class BatteryInfo { public bool Present; public int Charge = -1; public bool OnAC; public long Design = -1, Full = -1, Cycles = -1; public string Chemistry = ""; }

    class LiveData
    {
        public double CpuUse = -1, CpuMhz = -1;
        public long RamUsed, RamTotal;
        public List<KeyValuePair<string, double>> Temps = new List<KeyValuePair<string, double>>();
        public int Battery = -1; public bool OnAC;
    }

    // Temperatura real do processador pelo driver PawnIO (assinado, código aberto).
    // Intel: MSR 0x1B1/0x19C com TjMax do 0x1A2. AMD Ryzen (família 17h+): registrador SMN 0x59800.
    static class CpuTemp
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, IntPtr ov);

        const uint IoctlLoad = 0xA1B22084, IoctlExecute = 0xA1B22104;
        static readonly object lk = new object();
        static SafeFileHandle dev;
        static bool tried, intel, amd;
        static double tjMax = 100, amdOffset;
        public static string Status = "";

        public static bool Installed
        {
            get
            {
                using (var lm = Reg.LM()) if (Reg.Get(lm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO", "DisplayVersion").Length > 0) return true;
                using (var h = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 3, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) return !h.IsInvalid;
            }
        }

        public static void Reset() { lock (lk) { if (dev != null) dev.Dispose(); dev = null; tried = false; } }

        static long[] Exec(string fn, long[] input, int outLen)
        {
            var inBuf = new byte[32 + input.Length * 8];
            var nameBytes = Encoding.ASCII.GetBytes(fn);
            Buffer.BlockCopy(nameBytes, 0, inBuf, 0, Math.Min(31, nameBytes.Length));
            Buffer.BlockCopy(input, 0, inBuf, 32, input.Length * 8);
            var outBuf = new byte[outLen * 8];
            int ret;
            if (!DeviceIoControl(dev, IoctlExecute, inBuf, inBuf.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            var r = new long[Math.Max(outLen, ret / 8)];
            Buffer.BlockCopy(outBuf, 0, r, 0, Math.Min(outBuf.Length, ret));
            return r;
        }

        static byte[] Module(string name)
        {
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ManagerIA.PawnIO." + name))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m); var b = m.ToArray();
                // o módulo só vai para o driver se for idêntico ao conferido no build
                string expected;
                using (var h = System.Security.Cryptography.SHA256.Create())
                {
                    var sb = new System.Text.StringBuilder(); foreach (var x in h.ComputeHash(b)) sb.Append(x.ToString("X2"));
                    if (!BuildHashes.Expected.TryGetValue(name, out expected) || !string.Equals(sb.ToString(), expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(L.T("Módulo do PawnIO não confere com o original: ") + name);
                }
                return b;
            }
        }

        static void Init()
        {
            tried = true;
            string vendor = "", caption = "", name = "";
            foreach (var c in Wmi.Query("SELECT Manufacturer, Caption, Name FROM Win32_Processor"))
            { vendor = Wmi.Str(c, "Manufacturer"); caption = Wmi.Str(c, "Caption"); name = Wmi.Str(c, "Name"); break; }
            int family = 0;
            var fm = System.Text.RegularExpressions.Regex.Match(caption, @"Family (\d+)");
            if (fm.Success) family = int.Parse(fm.Groups[1].Value);
            intel = vendor == "GenuineIntel";
            amd = vendor == "AuthenticAMD" && family >= 0x17;
            if (!intel && !amd) { Status = L.T("Processador sem suporte para leitura de temperatura (") + vendor + L.T(" família ") + family + ")"; return; }
            if (!Installed) { Status = L.T("Instale o driver de temperatura (botão \"Instalar PawnIO\" acima)"); return; }
            var h = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 3, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h.IsInvalid) { Status = L.T("Não foi possível abrir o driver PawnIO (erro ") + Marshal.GetLastWin32Error() + L.T("). Reinicie a máquina após instalar."); h.Dispose(); return; }
            byte[] bin;
            try { bin = Module(intel ? "IntelMSR.bin" : "AMDFamily17.bin"); }
            catch (Exception ex) { Status = ex.Message; h.Dispose(); return; }
            int ret;
            if (!DeviceIoControl(h, IoctlLoad, bin, bin.Length, null, 0, out ret, IntPtr.Zero))
            { Status = L.T("O driver PawnIO recusou o módulo de leitura (erro ") + Marshal.GetLastWin32Error() + ")"; h.Dispose(); return; }
            dev = h;
            if (intel)
            {
                try
                {
                    long v = Exec("ioctl_read_msr", new long[] { 0x1A2 }, 1)[0];
                    long t = (v >> 16) & 0xFF;
                    if (t >= 50 && t <= 130) tjMax = t;
                }
                catch { }
            }
            else
            {
                if (name.Contains("1600X") || name.Contains("1700X") || name.Contains("1800X")) amdOffset = -20;
                else if (name.Contains("Threadripper 19") || name.Contains("Threadripper 29")) amdOffset = -27;
                else if (name.Contains("2700X")) amdOffset = -10;
            }
            Status = "";
        }

        // Temperatura do processador em °C, ou -1 se não der para ler.
        public static double Read()
        {
            lock (lk)
            {
                try
                {
                    if (!tried) Init();
                    if (dev == null) return -1;
                    if (intel)
                    {
                        long v = Exec("ioctl_read_msr", new long[] { 0x1B1 }, 1)[0]; // pacote
                        if ((v & 0x80000000L) == 0) v = Exec("ioctl_read_msr", new long[] { 0x19C }, 1)[0]; // núcleo
                        if ((v & 0x80000000L) == 0) return -1;
                        return tjMax - ((v >> 16) & 0x7F);
                    }
                    // AMD: usa o mesmo mutex global das outras ferramentas para acessar o barramento PCI
                    using (var mx = new Mutex(false, @"Global\Access_PCI"))
                    {
                        bool got = false;
                        try { got = mx.WaitOne(50); } catch (AbandonedMutexException) { got = true; }
                        try
                        {
                            uint raw = (uint)Exec("ioctl_read_smn", new long[] { 0x00059800 }, 1)[0];
                            bool minus49 = (raw & 0x80000) != 0 || (raw & 0x30000) == 0x30000;
                            double t = (raw >> 21) * 0.125 + (minus49 ? -49 : 0) + amdOffset;
                            return t > 0 && t < 130 ? Math.Round(t, 1) : -1;
                        }
                        finally { if (got) mx.ReleaseMutex(); }
                    }
                }
                catch (Exception ex) { Status = L.T("Falha na leitura: ") + ex.Message; return -1; }
            }
        }

        // Instala o driver (o instalador oficial abre a janela para confirmar).
        public static bool Install(LogBox log)
        {
            // pasta nova e aleatória só de administradores; hash e assinatura conferidos antes de executar
            string dir = SecureFiles.NewPrivateDir();
            string path = Path.Combine(dir, "PawnIO_setup.exe");
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ManagerIA.PawnIO.PawnIO_setup.exe"))
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) s.CopyTo(f);
            try { SecureFiles.Verify(path, "PawnIO_setup.exe"); }
            catch { SecureFiles.DeleteDir(dir); throw; }
            log.Line(L.T("Abrindo o instalador do PawnIO 2.2.0. Conclua a instalação na janela dele…"));
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = dir }))
            {
                p.WaitForExit();
                log.Line(L.T("  Instalador finalizado (código ") + p.ExitCode + ").");
            }
            SecureFiles.DeleteDir(dir);
            Reset();
            bool ok = Installed;
            if (ok) { log.Ok(L.T("  ✓ Driver PawnIO instalado")); SessionLog.Change(L.T("Sensores"), L.T("Driver de temperatura PawnIO 2.2.0 instalado")); } else log.Warn(L.T("  O PawnIO não aparece como instalado."));
            return ok;
        }
    }

    static class Sensors
    {
        public static List<KeyValuePair<string, string>> Cpu(out long baseMhz)
        {
            var r = new List<KeyValuePair<string, string>>();
            baseMhz = 0;
            var cpus = Wmi.Query("SELECT * FROM Win32_Processor");
            if (cpus.Count == 0) return r;
            var c = cpus[0];
            Action<string, string> add = (k, v) => { if (!string.IsNullOrEmpty(v)) r.Add(new KeyValuePair<string, string>(k, v)); };
            add(L.T("Modelo"), System.Text.RegularExpressions.Regex.Replace(Wmi.Str(c, "Name"), @"\s+", " "));
            add(L.T("Fabricante"), Wmi.Str(c, "Manufacturer"));
            add(L.T("Identificação"), Wmi.Str(c, "Caption"));
            add(L.T("Soquete"), Wmi.Str(c, "SocketDesignation"));
            long cores = 0, threads = 0;
            foreach (var x in cpus) { cores += Wmi.Long(x, "NumberOfCores"); threads += Wmi.Long(x, "NumberOfLogicalProcessors"); }
            add(L.T("Núcleos / threads"), cores + " / " + threads);
            baseMhz = Wmi.Long(c, "MaxClockSpeed");
            if (baseMhz > 0) add(L.T("Clock base"), baseMhz + " MHz");
            long l2 = Wmi.Long(c, "L2CacheSize"), l3 = Wmi.Long(c, "L3CacheSize");
            if (l2 > 0) add("Cache L2", l2 >= 1024 ? (l2 / 1024.0).ToString("0.#", Ui.Pt) + " MB" : l2 + " KB");
            if (l3 > 0) add("Cache L3", l3 >= 1024 ? (l3 / 1024.0).ToString("0.#", Ui.Pt) + " MB" : l3 + " KB");
            add(L.T("Arquitetura"), Wmi.Long(c, "AddressWidth") == 64 ? "64 bits" : "32 bits");
            try
            {
                var v = c["VirtualizationFirmwareEnabled"];
                if (v != null) add(L.T("Virtualização (BIOS)"), Convert.ToBoolean(v) ? L.T("Ativada") : L.T("Desativada"));
            }
            catch { }
            long volt = Wmi.Long(c, "CurrentVoltage");
            if (volt > 0) add(L.T("Tensão informada"), (volt / 10.0).ToString("0.0", Ui.Pt) + " V");
            return r;
        }

        public static List<GpuInfo> Gpus()
        {
            var mem = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            string cls = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using (var lm = Reg.LM())
                foreach (var sub in Reg.SubKeys(lm, cls))
                {
                    try
                    {
                        using (var k = lm.OpenSubKey(cls + "\\" + sub))
                        {
                            if (k == null) continue;
                            string desc = Convert.ToString(k.GetValue("DriverDesc") ?? "");
                            object q = k.GetValue("HardwareInformation.qwMemorySize");
                            if (q == null) q = k.GetValue("HardwareInformation.MemorySize");
                            long size = 0;
                            if (q is byte[]) { var b = (byte[])q; size = b.Length >= 8 ? BitConverter.ToInt64(b, 0) : b.Length >= 4 ? BitConverter.ToUInt32(b, 0) : 0; }
                            else if (q != null) size = Convert.ToInt64(q);
                            if (desc.Length > 0 && size > 0) mem[desc] = size;
                        }
                    }
                    catch { }
                }
            var r = new List<GpuInfo>();
            foreach (var v in Wmi.Query("SELECT * FROM Win32_VideoController"))
            {
                var g = new GpuInfo { Name = Wmi.Str(v, "Name"), Driver = Wmi.Str(v, "DriverVersion") };
                string dd = Wmi.Str(v, "DriverDate");
                if (dd.Length >= 8) g.Driver += " (" + dd.Substring(6, 2) + "/" + dd.Substring(4, 2) + "/" + dd.Substring(0, 4) + ")";
                long m;
                if (!mem.TryGetValue(g.Name, out m)) m = Wmi.Long(v, "AdapterRAM");
                if (m > 0) g.Memory = Ui.Size(m);
                long w = Wmi.Long(v, "CurrentHorizontalResolution"), h = Wmi.Long(v, "CurrentVerticalResolution"), hz = Wmi.Long(v, "CurrentRefreshRate");
                if (w > 0) g.Resolution = w + " x " + h + (hz > 1 ? " @ " + hz + " Hz" : "");
                r.Add(g);
            }
            return r;
        }

        public static BatteryInfo Battery()
        {
            var b = new BatteryInfo();
            foreach (var x in Wmi.Query("SELECT * FROM Win32_Battery"))
            {
                b.Present = true;
                b.Charge = (int)Wmi.Long(x, "EstimatedChargeRemaining");
                b.OnAC = Wmi.Long(x, "BatteryStatus") == 2;
                long chem = Wmi.Long(x, "Chemistry");
                b.Chemistry = chem == 6 ? L.T("Íon de lítio") : chem == 8 ? L.T("Polímero de lítio") : chem == 4 ? L.T("Níquel-metal hidreto") : "";
                break;
            }
            if (!b.Present) return b;
            foreach (var x in Wmi.Query(@"root\wmi", "SELECT * FROM BatteryStaticData")) { b.Design = Wmi.Long(x, "DesignedCapacity"); break; }
            foreach (var x in Wmi.Query(@"root\wmi", "SELECT * FROM BatteryFullChargedCapacity")) { b.Full = Wmi.Long(x, "FullChargedCapacity"); break; }
            foreach (var x in Wmi.Query(@"root\wmi", "SELECT * FROM BatteryCycleCount")) { long c = Wmi.Long(x, "CycleCount"); if (c > 0) b.Cycles = c; break; }
            return b;
        }

        // ---- leituras ao vivo leves: contadores nativos (PDH) e APIs do Windows, sem WMI ----

        [StructLayout(LayoutKind.Explicit)]
        struct PdhValue { [FieldOffset(0)] public uint CStatus; [FieldOffset(8)] public double Double; }
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string src, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter, uint fmt, IntPtr type, out PdhValue v);

        [StructLayout(LayoutKind.Sequential)]
        struct MemStatus { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExt; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte ACLine, BatteryFlag, BatteryLife, SystemStatus; public int LifeTime, FullLifeTime; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus p);

        static readonly object liveLock = new object();
        static IntPtr pdhQuery, cUse, cPerf, cFreq;
        static bool pdhTried, acpiChecked, acpiPresent;

        static void PdhInit()
        {
            pdhTried = true;
            if (PdhOpenQueryW(null, IntPtr.Zero, out pdhQuery) != 0) { pdhQuery = IntPtr.Zero; return; }
            if (PdhAddEnglishCounterW(pdhQuery, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out cUse) != 0)
                if (PdhAddEnglishCounterW(pdhQuery, @"\Processor(_Total)\% Processor Time", IntPtr.Zero, out cUse) != 0) cUse = IntPtr.Zero;
            if (PdhAddEnglishCounterW(pdhQuery, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out cPerf) != 0) cPerf = IntPtr.Zero;
            if (PdhAddEnglishCounterW(pdhQuery, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out cFreq) != 0) cFreq = IntPtr.Zero;
            PdhCollectQueryData(pdhQuery); // a primeira coleta só serve de base
        }

        static double Counter(IntPtr c)
        {
            PdhValue v;
            if (c == IntPtr.Zero || PdhGetFormattedCounterValue(c, 0x200 | 0x8000, IntPtr.Zero, out v) != 0 || v.CStatus > 1) return -1;
            return v.Double;
        }

        public static LiveData ReadLive(long baseMhz)
        {
            var d = new LiveData();
            lock (liveLock)
            {
                if (!pdhTried) { PdhInit(); System.Threading.Thread.Sleep(250); }
                if (pdhQuery != IntPtr.Zero && PdhCollectQueryData(pdhQuery) == 0)
                {
                    double use = Counter(cUse), perf = Counter(cPerf), freq = Counter(cFreq);
                    if (use >= 0) d.CpuUse = Math.Min(100, use);
                    if (freq <= 0) freq = baseMhz;
                    if (freq > 0 && perf > 0) d.CpuMhz = freq * perf / 100.0;
                }
            }
            var m = new MemStatus { Length = (uint)Marshal.SizeOf(typeof(MemStatus)) };
            if (GlobalMemoryStatusEx(ref m)) { d.RamTotal = (long)m.TotalPhys; d.RamUsed = (long)(m.TotalPhys - m.AvailPhys); }
            PowerStatus ps;
            if (GetSystemPowerStatus(out ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != 255 && ps.BatteryLife <= 100)
            { d.Battery = ps.BatteryLife; d.OnAC = ps.ACLine == 1; }

            double ct = CpuTemp.Read();
            if (ct > 0) d.Temps.Add(new KeyValuePair<string, double>(L.T("Processador"), ct));
            // zonas térmicas ACPI: só continua consultando se a máquina tiver
            if (!acpiChecked || acpiPresent)
            {
                int zone = 0;
                foreach (var z in Wmi.Query(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    double c = Wmi.Long(z, "CurrentTemperature") / 10.0 - 273.15;
                    zone++;
                    if (c > 5 && c < 125) d.Temps.Add(new KeyValuePair<string, double>(L.T("Zona térmica ") + zone + " (ACPI)", Math.Round(c, 1)));
                }
                acpiChecked = true; acpiPresent = zone > 0;
            }
            return d;
        }
    }
}
