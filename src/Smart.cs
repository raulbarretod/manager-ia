using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ManagerIA
{
    // Leitura direta do SSD NVMe (como o CrystalDiskInfo): registro de saúde (SMART, página 02h) e identificação do controlador.
    // Usa IOCTL_STORAGE_QUERY_PROPERTY com o protocolo NVMe, que o próprio driver do Windows (stornvme) atende. Precisa de administrador.
    static class NvmeSmart
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, IntPtr ov);

        const uint IoctlStorageQueryProperty = 0x002D1400;
        const int ProtocolTypeNvme = 3, DataTypeIdentify = 1, DataTypeLogPage = 2;
        const int PropAdapterProtocol = 49, PropDeviceProtocol = 50;

        public class Data
        {
            public int CriticalWarning, Temp = -1, Spare = -1, SpareThreshold = -1, PercentUsed = -1;
            public double ReadGB = -1, WrittenGB = -1;
            public long PowerCycles = -1, Hours = -1, UnsafeShutdowns = -1, MediaErrors = -1;
            public string Firmware = "", Serial = "", Model = "", Version = "";
            public bool Trim, WriteCache;
        }

        static byte[] Query(SafeFileHandle h, int prop, int dataType, int requestValue, int length)
        {
            // STORAGE_PROPERTY_QUERY (8 bytes até AdditionalParameters) + STORAGE_PROTOCOL_SPECIFIC_DATA (40) + dados
            var buf = new byte[8 + 40 + length];
            BitConverter.GetBytes(prop).CopyTo(buf, 0);            // PropertyId
            BitConverter.GetBytes(0).CopyTo(buf, 4);               // PropertyStandardQuery
            BitConverter.GetBytes(ProtocolTypeNvme).CopyTo(buf, 8);
            BitConverter.GetBytes(dataType).CopyTo(buf, 12);
            BitConverter.GetBytes(requestValue).CopyTo(buf, 16);   // CNS 1 (identificar controlador) ou página de log 2 (SMART)
            BitConverter.GetBytes(0).CopyTo(buf, 20);              // sub-valor (namespace / offset)
            BitConverter.GetBytes(40).CopyTo(buf, 24);             // ProtocolDataOffset
            BitConverter.GetBytes(length).CopyTo(buf, 28);         // ProtocolDataLength
            int ret;
            if (!DeviceIoControl(h, IoctlStorageQueryProperty, buf, buf.Length, buf, buf.Length, out ret, IntPtr.Zero)) return null;
            // saída: STORAGE_PROTOCOL_DATA_DESCRIPTOR = Version(4) + Size(4) + STORAGE_PROTOCOL_SPECIFIC_DATA
            int off = BitConverter.ToInt32(buf, 8 + 16), len = BitConverter.ToInt32(buf, 8 + 20);
            if (off <= 0 || len <= 0 || 8 + off + len > buf.Length) return null;
            var data = new byte[len];
            Buffer.BlockCopy(buf, 8 + off, data, 0, len);
            return data;
        }

        static double Units(byte[] b, int at)
        {
            // contador de 128 bits em unidades de 1000 setores de 512 bytes (mostrado em GB como o CrystalDiskInfo: base 1024)
            double v = BitConverter.ToUInt64(b, at) + BitConverter.ToUInt64(b, at + 8) * 18446744073709551616.0;
            return v * 512000.0 / 1073741824.0;
        }

        static long Long(byte[] b, int at) { return (long)BitConverter.ToUInt64(b, at); }

        static string Ascii(byte[] b, int at, int len) { return Encoding.ASCII.GetString(b, at, len).Trim(' ', '\0'); }

        public static Data Read(int diskIndex)
        {
            using (var h = Open(diskIndex))
            {
                if (h == null) return null;
                byte[] log = Query(h, PropDeviceProtocol, DataTypeLogPage, 2, 512) ?? Query(h, PropAdapterProtocol, DataTypeLogPage, 2, 512);
                if (log == null || log.Length < 200) return null;
                var d = new Data
                {
                    CriticalWarning = log[0],
                    Temp = BitConverter.ToUInt16(log, 1) - 273,
                    Spare = log[3], SpareThreshold = log[4], PercentUsed = log[5],
                    ReadGB = Units(log, 32), WrittenGB = Units(log, 48),
                    PowerCycles = Long(log, 112), Hours = Long(log, 128),
                    UnsafeShutdowns = Long(log, 144), MediaErrors = Long(log, 160)
                };
                byte[] id = Query(h, PropAdapterProtocol, DataTypeIdentify, 1, 4096) ?? Query(h, PropDeviceProtocol, DataTypeIdentify, 1, 4096);
                if (id != null && id.Length >= 4096)
                {
                    d.Serial = Ascii(id, 4, 20); d.Model = Ascii(id, 24, 40); d.Firmware = Ascii(id, 64, 8);
                    uint ver = BitConverter.ToUInt32(id, 80);
                    if (ver != 0) d.Version = "NVM Express " + (ver >> 16) + "." + ((ver >> 8) & 0xFF) + ((ver & 0xFF) != 0 ? "." + (ver & 0xFF) : "");
                    d.Trim = (BitConverter.ToUInt16(id, 520) & 0x4) != 0;   // ONCS: Dataset Management
                    d.WriteCache = (id[525] & 0x1) != 0;                     // VWC
                }
                return d;
            }
        }

        static SafeFileHandle Open(int index)
        {
            foreach (uint access in new uint[] { 0xC0000000, 0x80000000 })
            {
                var h = CreateFileW(@"\\.\PhysicalDrive" + index, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!h.IsInvalid) return h;
                h.Dispose();
            }
            return null;
        }
    }

    // Velocidade do barramento PCIe do controlador do disco ("PCIe 3.0 x4 | PCIe 4.0 x4" = atual | máximo).
    static class PcieLink
    {
        static Dictionary<string, object> Props(string pnpId, params string[] keys)
        {
            var r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Wmi.Query("SELECT * FROM Win32_PnPEntity WHERE PNPDeviceID='" + pnpId.Replace("\\", "\\\\").Replace("'", "\\'") + "'"))
            {
                try
                {
                    var inP = e.GetMethodParameters("GetDeviceProperties");
                    inP["devicePropertyKeys"] = keys;
                    var outP = e.InvokeMethod("GetDeviceProperties", inP, null);
                    var arr = outP["deviceProperties"] as ManagementBaseObject[];
                    if (arr != null)
                        foreach (var p in arr)
                        {
                            var k = Convert.ToString(p["KeyName"]);
                            var d = p["Data"];
                            if (k.Length > 0 && d != null) r[k] = d;
                        }
                }
                catch { }
                break;
            }
            return r;
        }

        static string Gen(object speed)
        {
            switch (Convert.ToInt32(speed))
            {
                case 1: return "PCIe 1.0";
                case 2: return "PCIe 2.0";
                case 3: return "PCIe 3.0";
                case 4: return "PCIe 4.0";
                case 5: return "PCIe 5.0";
                case 6: return "PCIe 6.0";
                default: return "";
            }
        }

        public static string For(string diskPnpId)
        {
            try
            {
                var p = Props(diskPnpId, "DEVPKEY_Device_Parent");
                object parent;
                if (!p.TryGetValue("DEVPKEY_Device_Parent", out parent)) return "";
                string pid = Convert.ToString(parent);
                if (!pid.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) return "";
                var l = Props(pid, "DEVPKEY_PciDevice_CurrentLinkSpeed", "DEVPKEY_PciDevice_CurrentLinkWidth", "DEVPKEY_PciDevice_MaxLinkSpeed", "DEVPKEY_PciDevice_MaxLinkWidth");
                object cs, cw, ms, mw;
                l.TryGetValue("DEVPKEY_PciDevice_CurrentLinkSpeed", out cs); l.TryGetValue("DEVPKEY_PciDevice_CurrentLinkWidth", out cw);
                l.TryGetValue("DEVPKEY_PciDevice_MaxLinkSpeed", out ms); l.TryGetValue("DEVPKEY_PciDevice_MaxLinkWidth", out mw);
                string cur = cs != null ? Gen(cs) + (cw != null ? " x" + Convert.ToInt32(cw) : "") : "";
                string max = ms != null ? Gen(ms) + (mw != null ? " x" + Convert.ToInt32(mw) : "") : "";
                if (cur.Length == 0) return max;
                return max.Length > 0 && max != cur ? cur + " | " + max : cur;
            }
            catch { return ""; }
        }
    }
}
