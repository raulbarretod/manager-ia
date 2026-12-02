using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ManagerIA
{
    class LanDevice
    {
        public IPAddress Ip;
        public string Name = "", Mac = "", Kind = "", Ports = "";
        public long Ms = -1;
        public bool Self, Gateway, RandomMac;
    }

    // Varredura dos equipamentos da rede local do cliente: ARP + ping em todos os endereços da sub-rede,
    // depois nome (DNS reverso) e algumas portas comuns para estimar o tipo do equipamento.
    static class LanScan
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        static extern int SendARP(uint destIp, uint srcIp, byte[] mac, ref uint len);

        public class Target
        {
            public IPAddress Self, Gateway;
            public string Adapter = "", Range = "", SelfMac = "";
            public bool Limited;
            public List<IPAddress> Hosts = new List<IPAddress>();
        }

        static readonly int[] Ports = { 22, 80, 443, 445, 554, 631, 3389, 8080, 9100 };

        static uint ToUInt(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static IPAddress FromUInt(uint v) { return new IPAddress(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }); }
        public static uint Sort(IPAddress a) { return ToUInt(a); }

        static string MacText(byte[] b, int len)
        {
            if (len < 6) return "";
            return string.Join("-", b.Take(6).Select(x => x.ToString("X2")).ToArray());
        }

        // Rede principal (adaptador com gateway, sem VPN/virtual). Sub-redes maiores que /24 são limitadas à /24 da máquina.
        public static Target FindTarget()
        {
            var skip = new[] { "vpn", "virtual", "vmware", "hyper-v", "tap", "fortinet", "wireguard", "tailscale", "zerotier", "openvpn", "loopback" };
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel || ni.NetworkInterfaceType == NetworkInterfaceType.Ppp) continue;
                string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                if (skip.Any(s => desc.Contains(s))) continue;
                var p = ni.GetIPProperties();
                var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                if (gw == null) continue;
                var ua = p.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null);
                if (ua == null) continue;

                uint ip = ToUInt(ua.Address), mask = ToUInt(ua.IPv4Mask);
                int prefix = 0; for (int i = 31; i >= 0 && ((mask >> i) & 1) == 1; i--) prefix++;
                var t = new Target { Self = ua.Address, Gateway = gw, Adapter = ni.Name };
                try { t.SelfMac = string.Join("-", ni.GetPhysicalAddress().GetAddressBytes().Select(x => x.ToString("X2")).ToArray()); } catch { }
                if (prefix < 24) { mask = 0xFFFFFF00; t.Limited = true; prefix = 24; }
                if (prefix > 30) continue;
                uint net = ip & mask, bc = net | ~mask;
                for (uint h = net + 1; h < bc; h++) t.Hosts.Add(FromUInt(h));
                t.Range = FromUInt(net) + "/" + prefix;
                return t;
            }
            return null;
        }

        public static List<LanDevice> Scan(Target t, Action<int, int> progress, Func<bool> cancel) { return Scan(t, progress, cancel, null); }

        // onFound: chamado assim que um equipamento responde, antes de resolver nome e portas.
        public static List<LanDevice> Scan(Target t, Action<int, int> progress, Func<bool> cancel, Action<LanDevice> onFound)
        {
            var found = new List<LanDevice>();
            var queue = new Queue<IPAddress>(t.Hosts);
            int done = 0, total = t.Hosts.Count;
            uint src = BitConverter.ToUInt32(t.Self.GetAddressBytes(), 0);
            var workers = new List<Thread>();
            for (int w = 0; w < Math.Min(254, total); w++)
            {
                var th = new Thread(() =>
                {
                    while (true)
                    {
                        IPAddress ip;
                        lock (queue) { if (queue.Count == 0 || (cancel != null && cancel())) return; ip = queue.Dequeue(); }
                        // um erro numa thread solta fecharia o programa: fica contido neste endereço
                        try
                        {
                            var d = Probe(ip, t, src);
                            if (d != null) { lock (found) found.Add(d); if (onFound != null) onFound(d); }
                            int n = Interlocked.Increment(ref done);
                            if (progress != null && (n % 8 == 0 || n == total)) progress(n, total);
                        }
                        catch { }
                    }
                }, 256 * 1024) { IsBackground = true };
                workers.Add(th); th.Start();
            }
            foreach (var th in workers) th.Join();

            // nome e portas (em paralelo, só nos equipamentos encontrados)
            var q2 = new Queue<LanDevice>(found);
            var w2 = new List<Thread>();
            for (int w = 0; w < Math.Min(32, found.Count); w++)
            {
                var th = new Thread(() =>
                {
                    while (true)
                    {
                        LanDevice d;
                        lock (q2) { if (q2.Count == 0 || (cancel != null && cancel())) return; d = q2.Dequeue(); }
                        try
                        {
                            d.Name = Name(d.Ip);
                            var open = OpenPorts(d.Ip);
                            d.Ports = string.Join(", ", open.Select(p => p.ToString()).ToArray());
                            d.Kind = Kind(d, open);
                        }
                        catch { }
                    }
                }) { IsBackground = true };
                w2.Add(th); th.Start();
            }
            foreach (var th in w2) th.Join();
            found.Sort((a, b) => ToUInt(a.Ip).CompareTo(ToUInt(b.Ip)));
            return found;
        }

        static LanDevice Probe(IPAddress ip, Target t, uint src)
        {
            var d = new LanDevice { Ip = ip, Self = ip.Equals(t.Self), Gateway = ip.Equals(t.Gateway) };
            if (d.Self) { d.Mac = t.SelfMac; d.Ms = 0; return d; }
            try
            {
                using (var p = new Ping())
                {
                    var r = p.Send(ip, 700);
                    if (r.Status == IPStatus.Success) d.Ms = r.RoundtripTime;
                }
            }
            catch { }
            try
            {
                var mac = new byte[6]; uint len = 6;
                if (SendARP(BitConverter.ToUInt32(ip.GetAddressBytes(), 0), src, mac, ref len) == 0 && len >= 6)
                {
                    d.Mac = MacText(mac, (int)len);
                    d.RandomMac = (mac[0] & 0x02) != 0; // endereço "local" = MAC aleatório (celulares e notebooks modernos)
                }
            }
            catch { }
            return d.Ms >= 0 || d.Mac.Length > 0 ? d : null;
        }

        static string Name(IPAddress ip)
        {
            try
            {
                var task = Task.Factory.StartNew(() => Dns.GetHostEntry(ip).HostName);
                if (task.Wait(1500))
                {
                    string n = task.Result ?? "";
                    return n == ip.ToString() ? "" : n;
                }
            }
            catch { }
            return "";
        }

        // Todas as portas são tentadas ao mesmo tempo, com um único prazo de 400 ms por equipamento.
        static List<int> OpenPorts(IPAddress ip)
        {
            var clients = new List<TcpClient>();
            var pending = new List<IAsyncResult>();
            var open = new List<int>();
            try
            {
                foreach (var port in Ports)
                {
                    var c = new TcpClient(); clients.Add(c);
                    try { pending.Add(c.BeginConnect(ip, port, null, null)); } catch { pending.Add(null); }
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int i = 0;
                foreach (var port in Ports)
                {
                    var ar = pending[i];
                    if (ar != null && ar.AsyncWaitHandle.WaitOne((int)Math.Max(0, 400 - sw.ElapsedMilliseconds)))
                        try { clients[i].EndConnect(ar); open.Add(port); } catch { }
                    i++;
                }
            }
            finally { foreach (var c in clients) c.Close(); }
            return open;
        }
        static string Kind(LanDevice d, List<int> open)
        {
            if (d.Self) return L.T("Esta máquina");
            if (d.Gateway) return L.T("Roteador / gateway");
            if (open.Contains(9100) || open.Contains(631)) return L.T("Impressora");
            if (open.Contains(554)) return L.T("Câmera / gravador (DVR/NVR)");
            if (open.Contains(3389) || open.Contains(445)) return L.T("Computador / servidor Windows");
            if (open.Contains(22) && !open.Contains(445)) return L.T("Linux / equipamento de rede");
            if (open.Contains(80) || open.Contains(443) || open.Contains(8080)) return L.T("Equipamento com página web");
            if (d.RandomMac) return L.T("Celular / notebook (MAC aleatório)");
            return L.T("Não identificado");
        }
    }
}
