using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ManagerIA
{
    class AdapterInfo
    {
        public string Name = "", Desc = "", Type = "", Speed = "", Mac = "", Address = "", Gateway = "", Dns = "", Mode = "";
        public string Ssid = "", Signal = "", Band = "", Channel = "", Radio = "", Rate = "", WifiNote = "";
        public int SignalPct = -1;
        public bool Wifi, Vpn;
        public List<string> Gateways = new List<string>(), DnsServers = new List<string>();
    }

    class PublicInfo { public string Ip = "", Isp = "", Place = "", Error = ""; }

    class NetResult
    {
        public string Test = "", Result = "", Detail = "", Address = "";
        public int Level; // 0 ok, 1 atenção, 2 falha, 3 informação
    }

    class PingStats
    {
        public int Sent, Recv;
        public double Avg = -1, Min = -1, Max = -1, Jitter = -1;
        public double Loss { get { return Sent == 0 ? 100 : 100.0 * (Sent - Recv) / Sent; } }
    }

    static class NetTools
    {
        static readonly Regex VirtualAdapter = new Regex("Hyper-V|VMware|VirtualBox|Loopback|WAN Miniport|Bluetooth|vEthernet|Docker|WSL|Npcap|Teredo|isatap", RegexOptions.IgnoreCase);
        static readonly Regex VpnAdapter = new Regex("VPN|Fortinet|FortiClient|TAP-Windows|WireGuard|OpenVPN|Cisco AnyConnect|GlobalProtect", RegexOptions.IgnoreCase);

        static string Speed(long bps)
        {
            if (bps <= 0) return "";
            double m = bps / 1e6;
            return m >= 1000 ? (m / 1000).ToString("0.#", Ui.Pt) + " Gbps" : m.ToString("0.#", Ui.Pt) + " Mbps";
        }

        // ---------- 1. situação da conexão ----------

        public static List<AdapterInfo> Adapters()
        {
            var r = new List<AdapterInfo>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (VirtualAdapter.IsMatch(ni.Description + " " + ni.Name)) continue;
                var p = ni.GetIPProperties();
                var v4 = p.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).ToList();
                if (v4.Count == 0) continue;
                var a = new AdapterInfo { Name = ni.Name, Desc = ni.Description };
                a.Wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                a.Vpn = VpnAdapter.IsMatch(ni.Description);
                a.Type = a.Vpn ? "VPN" : a.Wifi ? "Wi-Fi" : L.T("Cabo (Ethernet)");
                a.Speed = Speed(ni.Speed);
                var mac = ni.GetPhysicalAddress().GetAddressBytes();
                a.Mac = string.Join("-", mac.Select(b => b.ToString("X2")).ToArray());
                a.Address = string.Join(", ", v4.Select(x => x.Address + (x.IPv4Mask != null ? " / " + x.IPv4Mask : "")).ToArray());
                a.Gateways = p.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)).Select(g => g.Address.ToString()).ToList();
                a.Gateway = string.Join(", ", a.Gateways.ToArray());
                a.DnsServers = p.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).Select(d => d.ToString()).ToList();
                a.Dns = string.Join(", ", a.DnsServers.ToArray());
                try { a.Mode = p.GetIPv4Properties().IsDhcpEnabled ? L.T("Automático (DHCP)") : L.T("Fixo (manual)"); } catch { }
                r.Add(a);
            }
            // adaptador com gateway primeiro (é o que leva à internet)
            r.Sort((x, y) => (y.Gateways.Count > 0 ? 1 : 0).CompareTo(x.Gateways.Count > 0 ? 1 : 0));
            FillWifi(r);
            return r;
        }

        static void FillWifi(List<AdapterInfo> list)
        {
            var wifi = list.Where(a => a.Wifi).ToList();
            if (wifi.Count == 0) return;
            var lines = new List<string>();
            Shell.Run(Shell.Sys("netsh.exe"), "wlan show interfaces", l => lines.Add(l));
            string all = string.Join("\n", lines.ToArray());
            AdapterInfo cur = wifi[0];
            foreach (var l in lines)
            {
                Match m;
                if ((m = Regex.Match(l, @"^(Nome|Name)\s*:\s*(.+)$")).Success) { var n = m.Groups[2].Value.Trim(); cur = wifi.FirstOrDefault(w => w.Name == n) ?? cur; }
                else if ((m = Regex.Match(l, @"^SSID\s*:\s*(.*)$")).Success) cur.Ssid = m.Groups[1].Value.Trim();
                else if ((m = Regex.Match(l, @"^(Sinal|Signal)\s*:\s*(\d+)\s*%")).Success) { cur.SignalPct = int.Parse(m.Groups[2].Value); cur.Signal = cur.SignalPct + "%"; }
                else if ((m = Regex.Match(l, @"^(Canal|Channel)\s*:\s*(\d+)")).Success) cur.Channel = m.Groups[2].Value;
                else if ((m = Regex.Match(l, @"^(Banda|Band)\s*:\s*(.+)$")).Success) cur.Band = m.Groups[2].Value.Trim();
                else if ((m = Regex.Match(l, @"^(Tipo de r.dio|Radio type)\s*:\s*(.+)$")).Success) cur.Radio = m.Groups[2].Value.Trim();
                else if ((m = Regex.Match(l, @"^(Taxa de recep..o|Receive rate)\s*\(Mbps\)\s*:\s*(.+)$")).Success) cur.Rate = m.Groups[2].Value.Trim() + " Mbps";
            }
            if (cur.Band.Length == 0 && cur.Channel.Length > 0)
            {
                int ch = int.Parse(cur.Channel);
                cur.Band = ch <= 14 ? "2,4 GHz" : ch < 200 ? "5 GHz" : "6 GHz";
            }
            if (wifi.All(w => w.Ssid.Length == 0) && Regex.IsMatch(all, "locali|location", RegexOptions.IgnoreCase))
            {
                // Windows 11 24H2+: o nome e o sinal do Wi-Fi exigem a permissão de Localização
                foreach (var w in wifi) w.WifiNote = L.T("Nome e sinal do Wi-Fi ocultos: o Windows exige a Localização ligada para mostrar.");
                foreach (var prof in Wmi.Query(@"root\StandardCimv2", "SELECT Name, InterfaceAlias FROM MSFT_NetConnectionProfile"))
                {
                    var w = wifi.FirstOrDefault(x => x.Name == Wmi.Str(prof, "InterfaceAlias"));
                    if (w != null) w.Ssid = Wmi.Str(prof, "Name");
                }
            }
        }

        public static PublicInfo Public()
        {
            var p = new PublicInfo();
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://ipinfo.io/json");
                req.Timeout = 6000; req.UserAgent = "ManagerIA";
                using (var resp = req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                {
                    string j = sr.ReadToEnd();
                    Func<string, string> get = k => { var m = Regex.Match(j, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; };
                    p.Ip = get("ip");
                    p.Isp = Regex.Replace(get("org"), @"^AS\d+\s+", "");
                    p.Place = string.Join(", ", new[] { get("city"), get("region") }.Where(s => s.Length > 0).ToArray());
                }
            }
            catch (Exception ex) { p.Error = ex.Message; }
            return p;
        }

        // ---------- 2. testes ----------

        static IPAddress Resolve(string host)
        {
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip)) return ip;
            return Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        }

        public static PingStats PingMany(string host, int count, int interval, int timeout)
        {
            var s = new PingStats();
            IPAddress ip;
            try { ip = Resolve(host); } catch { return s; }
            if (ip == null) return s;
            var times = new List<double>();
            using (var ping = new Ping())
            {
                for (int i = 0; i < count; i++)
                {
                    s.Sent++;
                    try
                    {
                        var rep = ping.Send(ip, timeout);
                        if (rep.Status == IPStatus.Success) { s.Recv++; times.Add(rep.RoundtripTime); }
                    }
                    catch { }
                    if (interval > 0 && i < count - 1) Thread.Sleep(interval);
                }
            }
            if (times.Count > 0)
            {
                s.Avg = times.Average(); s.Min = times.Min(); s.Max = times.Max();
                if (times.Count > 1) { double j = 0; for (int i = 1; i < times.Count; i++) j += Math.Abs(times[i] - times[i - 1]); s.Jitter = j / (times.Count - 1); }
            }
            return s;
        }

        static string Ms(double v) { return v < 0 ? "—" : (v < 1 ? "<1" : Math.Round(v).ToString()) + " ms"; }

        // Ping em cadeia: mostra em que ponto a conexão para.
        public static List<NetResult> Chain(AdapterInfo main)
        {
            var r = new List<NetResult>();
            string gw = main != null && main.Gateways.Count > 0 ? main.Gateways[0] : "";
            string dns = main != null && main.DnsServers.Count > 0 ? main.DnsServers[0] : "";
            var steps = new List<KeyValuePair<string, string>>();
            if (gw.Length > 0) steps.Add(new KeyValuePair<string, string>(L.T("Roteador (gateway)"), gw));
            if (dns.Length > 0 && dns != gw) steps.Add(new KeyValuePair<string, string>(L.T("Servidor DNS configurado"), dns));
            steps.Add(new KeyValuePair<string, string>("Internet (8.8.8.8)", "8.8.8.8"));
            steps.Add(new KeyValuePair<string, string>("Internet (1.1.1.1)", "1.1.1.1"));
            bool gwOk = true, netOk = false;
            // todos os pontos ao mesmo tempo (antes era um de cada vez)
            var pings = steps.Select(st => Task.Factory.StartNew(() => PingMany(st.Value, 4, 150, 1500), TaskCreationOptions.LongRunning)).ToList();
            var siteTask = Task.Factory.StartNew(() =>
            {
                try { var ip = Resolve("www.google.com"); var sp = PingMany(ip.ToString(), 4, 150, 1500); return Tuple.Create(sp.Avg, sp.Recv == 0 ? L.T("o site não respondeu") : null); }
                catch (Exception ex) { return Tuple.Create(-1.0, L.T("não resolveu o nome (") + ex.Message + ")"); }
            }, TaskCreationOptions.LongRunning);
            for (int si = 0; si < steps.Count; si++)
            {
                var st = steps[si];
                var p = pings[si].Result;
                bool ok = p.Recv > 0;
                if (st.Value == gw) gwOk = ok;
                if ((st.Value == "8.8.8.8" || st.Value == "1.1.1.1") && ok) netOk = true;
                r.Add(new NetResult { Test = "Ping: " + st.Key, Address = st.Value, Level = ok ? (p.Loss > 0 ? 1 : 0) : 2,
                    Result = ok ? Ms(p.Avg) + (p.Loss > 0 ? " · " + Math.Round(p.Loss) + L.T("% perda") : "") : L.T("Sem resposta"), Detail = st.Value });
            }
            // nome de site (resolve pelo DNS e pinga)
            string dnsErr = siteTask.Result.Item2; double siteMs = siteTask.Result.Item1;
            r.Add(new NetResult { Test = L.T("Ping: site pelo nome (google.com)"), Address = "www.google.com", Level = dnsErr == null ? 0 : 2,
                Result = dnsErr == null ? Ms(siteMs) : L.T("Falhou"), Detail = dnsErr ?? L.T("DNS e internet funcionando") });

            string diag; int lvl;
            if (gw.Length == 0) { diag = L.T("Sem gateway: a máquina não recebeu configuração de rede (cabo, Wi-Fi ou DHCP)."); lvl = 2; }
            else if (!gwOk) { diag = L.T("Sem comunicação com o roteador: verifique cabo, Wi-Fi ou o próprio roteador."); lvl = 2; }
            else if (!netOk) { diag = L.T("O roteador responde, mas não há internet: problema no roteador ou no provedor."); lvl = 2; }
            else if (dnsErr != null) { diag = L.T("A internet funciona, mas o DNS falha: troque o DNS ou verifique o roteador."); lvl = 2; }
            else { diag = L.T("Conexão funcionando do roteador até a internet."); lvl = 0; }
            r.Insert(0, new NetResult { Test = L.T("Diagnóstico"), Result = lvl == 0 ? "OK" : L.T("Problema"), Detail = diag, Level = lvl });
            return r;
        }

        // Perda e oscilação: 40 pings no roteador e na internet ao mesmo tempo.
        public static List<NetResult> Quality(AdapterInfo main)
        {
            var r = new List<NetResult>();
            string gw = main != null && main.Gateways.Count > 0 ? main.Gateways[0] : "";
            var tGw = gw.Length > 0 ? Task.Factory.StartNew(() => PingMany(gw, 40, 120, 1000), TaskCreationOptions.LongRunning) : null;
            var tNet = Task.Factory.StartNew(() => PingMany("8.8.8.8", 40, 120, 1500), TaskCreationOptions.LongRunning);
            if (tGw != null) r.Add(QualityRow(L.T("Qualidade: roteador"), gw, tGw.Result, main != null && main.Wifi ? 20 : 5));
            r.Add(QualityRow(L.T("Qualidade: internet"), "8.8.8.8", tNet.Result, 80));
            return r;
        }

        static NetResult QualityRow(string name, string addr, PingStats s, double slowMs)
        {
            int lvl = s.Recv == 0 ? 2 : s.Loss > 5 || s.Jitter > 50 ? 2 : s.Loss > 1 || s.Jitter > 20 || s.Avg > slowMs ? 1 : 0;
            string detail = s.Recv == 0 ? L.T("Sem resposta") :
                L.T("média ") + Ms(s.Avg) + L.T(" (mín. ") + Ms(s.Min) + ", máx. " + Ms(s.Max) + L.T(") · oscilação ") + Ms(s.Jitter) + " · " + s.Recv + "/" + s.Sent + L.T(" respostas");
            string res = s.Recv == 0 ? L.T("Sem resposta") : Math.Round(s.Loss, 1).ToString(Ui.Pt) + L.T("% perda · oscilação ") + Ms(s.Jitter);
            if (lvl > 0 && s.Recv > 0) detail += s.Loss > 1 ? L.T(" · perda de pacotes causa travamentos em chamadas e acesso remoto") : s.Jitter > 20 ? L.T(" · oscilação alta atrapalha Teams e chamadas") : L.T(" · atraso alto");
            return new NetResult { Test = name, Address = addr, Result = res, Detail = detail, Level = lvl };
        }

        // Pergunta direta a um servidor DNS (UDP 53), sem usar o cache do Windows.
        static double DnsQuery(IPAddress server, string name)
        {
            var q = new List<byte>();
            var rnd = new Random();
            int id = rnd.Next(1, 65535);
            q.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
            foreach (var part in name.Split('.')) { q.Add((byte)part.Length); q.AddRange(Encoding.ASCII.GetBytes(part)); }
            q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            using (var u = new UdpClient())
            {
                u.Client.ReceiveTimeout = 2000;
                var sw = Stopwatch.StartNew();
                u.Send(q.ToArray(), q.Count, new IPEndPoint(server, 53));
                var ep = new IPEndPoint(IPAddress.Any, 0);
                try
                {
                    var resp = u.Receive(ref ep);
                    sw.Stop();
                    if (resp.Length < 12 || resp[0] != (byte)(id >> 8) || resp[1] != (byte)id) return -1;
                    return sw.Elapsed.TotalMilliseconds;
                }
                catch { return -1; }
            }
        }

        public static List<NetResult> DnsSpeed(AdapterInfo main)
        {
            var r = new List<NetResult>();
            var servers = new List<KeyValuePair<string, string>>();
            if (main != null) foreach (var d in main.DnsServers.Take(2)) servers.Add(new KeyValuePair<string, string>(L.T("DNS atual (") + d + ")", d));
            servers.Add(new KeyValuePair<string, string>("Cloudflare (1.1.1.1)", "1.1.1.1"));
            servers.Add(new KeyValuePair<string, string>("Google (8.8.8.8)", "8.8.8.8"));
            string[] names = { "microsoft.com", "google.com.br", "office.com", "gov.br" };
            var times = new Dictionary<string, double>();
            foreach (var s in servers)
            {
                var vals = new List<double>();
                foreach (var n in names) { double t = DnsQuery(IPAddress.Parse(s.Value), n); if (t >= 0) vals.Add(t); }
                double avg = vals.Count > 0 ? vals.Average() : -1;
                times[s.Key] = avg;
                r.Add(new NetResult { Test = "DNS: " + s.Key, Address = s.Value, Level = avg < 0 ? 2 : avg > 150 ? 1 : 0,
                    Result = avg < 0 ? L.T("Não respondeu") : Ms(avg), Detail = vals.Count + L.T(" de ") + names.Length + L.T(" consultas respondidas") });
            }
            var cur = times.Where(k => k.Key.StartsWith(L.T("DNS atual"))).Select(k => k.Value).Where(v => v >= 0).DefaultIfEmpty(-1).Min();
            var best = times.Where(k => !k.Key.StartsWith(L.T("DNS atual")) && k.Value >= 0).OrderBy(k => k.Value).FirstOrDefault();
            if (cur > 0 && best.Key != null && cur > 60 && cur > best.Value * 2)
                r.Add(new NetResult { Test = L.T("DNS: sugestão"), Level = 1, Result = L.T("Trocar o DNS"), Detail = L.T("O DNS atual (") + Ms(cur) + L.T(") está mais lento que ") + best.Key + " (" + Ms(best.Value) + L.T("). Considere usar 1.1.1.1 e 8.8.8.8 no roteador.") });
            return r;
        }

        // Rota até a internet (tracert), feita com pings de TTL crescente.
        public static NetResult Route(string host, LogBox log)
        {
            var target = Resolve(host);
            var hops = new List<string>();
            double worst = -1; int worstHop = 0; bool reached = false;
            using (var ping = new Ping())
            {
                for (int ttl = 1; ttl <= 20; ttl++)
                {
                    var sw = Stopwatch.StartNew();
                    PingReply rep = null;
                    try { rep = ping.Send(target, 1500, new byte[32], new PingOptions(ttl, true)); } catch { }
                    sw.Stop();
                    string line;
                    if (rep == null || rep.Status == IPStatus.TimedOut) line = ttl + ". *";
                    else
                    {
                        double ms = rep.Status == IPStatus.Success ? rep.RoundtripTime : sw.Elapsed.TotalMilliseconds;
                        line = ttl + ". " + rep.Address + "  " + Ms(ms);
                        if (ms > worst) { worst = ms; worstHop = ttl; }
                        if (rep.Status == IPStatus.Success) { hops.Add(line); reached = true; break; }
                    }
                    hops.Add(line);
                }
            }
            log.Line(L.T("Rota até ") + host + ":");
            foreach (var h in hops) log.Line("    " + h);
            return new NetResult { Test = L.T("Rota até ") + host, Address = host, Level = reached ? (worst > 150 ? 1 : 0) : 1,
                Result = reached ? hops.Count + L.T(" saltos") : L.T("Não chegou ao destino"),
                Detail = (worst >= 0 ? L.T("maior atraso no salto ") + worstHop + " (" + Ms(worst) + ")" : "") + (reached ? "" : L.T(" · alguns roteadores bloqueiam o teste de rota")) };
        }

        // Velocidade com o servidor público da Cloudflare (4 conexões em paralelo).
        public static List<NetResult> SpeedTest(LogBox log)
        {
            var r = new List<NetResult>();
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 16);
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
            string errDown, errUp;
            log.Line(L.T("Medindo a velocidade de download…"));
            double down = Transfer(true, 7, out errDown);
            log.Line(L.T("Medindo a velocidade de upload…"));
            double up = Transfer(false, 7, out errUp);
            r.Add(new NetResult { Test = L.T("Velocidade: download"), Address = "speed.cloudflare.com", Level = down < 0 ? 1 : down < 10 ? 1 : 0,
                Result = down < 0 ? L.T("Não medido") : Mbps(down), Detail = down < 0 ? errDown : down < 10 ? L.T("Velocidade baixa para uso em escritório") : "" });
            r.Add(new NetResult { Test = L.T("Velocidade: upload"), Address = "speed.cloudflare.com", Level = up < 0 ? 1 : up < 5 ? 1 : 0,
                Result = up < 0 ? L.T("Não medido") : Mbps(up), Detail = up < 0 ? errUp : up < 5 ? L.T("Upload baixo atrapalha Teams, backup e envio de arquivos") : "" });
            return r;
        }

        static string HttpError(Exception ex)
        {
            var we = ex as WebException;
            var resp = we != null ? we.Response as HttpWebResponse : null;
            if (resp != null && (int)resp.StatusCode == 429) return L.T("o servidor de teste limitou os pedidos; tente de novo em 1 minuto");
            if (resp != null) return L.T("o servidor de teste recusou (HTTP ") + (int)resp.StatusCode + ")";
            return L.T("não foi possível acessar o servidor de teste (") + ex.Message + ")";
        }

        static string Mbps(double v) { return v.ToString(v >= 100 ? "0" : "0.0", Ui.Pt) + " Mbps"; }

        // 4 conexões; download em pedidos de 5 MB (o servidor limita pedidos maiores), upload em pedidos de 8 MB; para no primeiro erro.
        static double Transfer(bool download, int seconds, out string error)
        {
            long total = 0;
            var sw = Stopwatch.StartNew();
            var until = TimeSpan.FromSeconds(seconds);
            bool anyOk = false;
            string err = null;
            var tasks = new List<Task>();
            for (int i = 0; i < 4; i++)
            {
                tasks.Add(Task.Factory.StartNew(() =>
                {
                    var buf = new byte[64 * 1024];
                    for (int req = 0; req < (download ? 6 : 2) && sw.Elapsed < until && err == null; req++)
                    {
                        try
                        {
                            if (download)
                            {
                                var rq = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__down?bytes=5000000");
                                rq.Timeout = 15000;
                                using (var resp = rq.GetResponse())
                                using (var s = resp.GetResponseStream())
                                {
                                    int n;
                                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { Interlocked.Add(ref total, n); anyOk = true; if (sw.Elapsed >= until) break; }
                                }
                            }
                            else
                            {
                                var rq = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__up");
                                rq.Method = "POST"; rq.Timeout = 15000;
                                rq.ContentType = "application/octet-stream"; rq.AllowWriteStreamBuffering = false;
                                int size = 8 * 1024 * 1024;
                                rq.ContentLength = size;
                                using (var s = rq.GetRequestStream())
                                {
                                    int sent = 0;
                                    while (sent < size) { int n = Math.Min(buf.Length, size - sent); s.Write(buf, 0, n); sent += n; Interlocked.Add(ref total, n); }
                                }
                                using (rq.GetResponse()) { }
                                anyOk = true;
                            }
                        }
                        catch (Exception ex) { if (err == null) err = HttpError(ex); }
                    }
                }, TaskCreationOptions.LongRunning));
            }
            Task.WaitAll(tasks.ToArray());
            double secs = sw.Elapsed.TotalSeconds;
            error = err ?? L.T("sem resposta do servidor de teste");
            return anyOk && secs > 0 && total > 1000000 ? total * 8 / secs / 1e6 : -1;
        }

        // ---------- 3. serviços ----------

        public static NetResult Tcp(string name, string host, int port)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using (var c = new TcpClient())
                {
                    var ar = c.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(4000)) return new NetResult { Test = name, Address = host + ":" + port, Level = 2, Result = L.T("Sem resposta"), Detail = L.T("A conexão não abriu em 4 s (firewall ou bloqueio)") };
                    c.EndConnect(ar);
                    return new NetResult { Test = name, Address = host + ":" + port, Level = 0, Result = L.T("Liberado · ") + Ms(sw.Elapsed.TotalMilliseconds) };
                }
            }
            catch (SocketException ex)
            {
                string why = ex.SocketErrorCode == SocketError.HostNotFound ? L.T("o nome não foi encontrado no DNS") : ex.SocketErrorCode == SocketError.ConnectionRefused ? L.T("o servidor recusou a conexão") : ex.Message;
                return new NetResult { Test = name, Address = host + ":" + port, Level = 2, Result = L.T("Bloqueado"), Detail = why };
            }
            catch (Exception ex) { return new NetResult { Test = name, Address = host + ":" + port, Level = 2, Result = L.T("Falhou"), Detail = ex.Message }; }
        }

        // Conexões ativas de um programa (ex.: AnyDesk) pelo netstat.
        static int ActiveConnections(string processPattern, out bool running, out string remote)
        {
            running = false; remote = "";
            var pids = new HashSet<int>();
            foreach (var p in Process.GetProcesses())
            {
                try { if (Regex.IsMatch(p.ProcessName, processPattern, RegexOptions.IgnoreCase)) pids.Add(p.Id); } catch { }
                p.Dispose();
            }
            if (pids.Count == 0) return 0;
            running = true;
            int n = 0; var remotes = new List<string>();
            Shell.Run(Shell.Sys("netstat.exe"), "-ano -p TCP", l =>
            {
                var m = Regex.Match(l, @"^TCP\s+\S+\s+(\S+)\s+(ESTAB\S*)\s+(\d+)$", RegexOptions.IgnoreCase);
                int pid;
                if (m.Success && int.TryParse(m.Groups[3].Value, out pid) && pids.Contains(pid))
                {
                    var ra = m.Groups[1].Value;
                    if (ra.StartsWith("127.") || ra.StartsWith("[::1]")) return;
                    n++; if (remotes.Count < 2) remotes.Add(ra);
                }
            });
            remote = string.Join(", ", remotes.ToArray());
            return n;
        }

        static NetResult AgentRow(string name, string pattern)
        {
            bool running; string remote;
            int n = ActiveConnections(pattern, out running, out remote);
            if (!running) return new NetResult { Test = name, Level = 3, Result = L.T("Não está rodando"), Detail = L.T("O programa não está aberto nesta máquina") };
            return n > 0
                ? new NetResult { Test = name, Address = remote, Level = 0, Result = L.T("Conectado (") + n + L.T(" conexão(ões))"), Detail = L.T("O agente está conversando com o servidor") }
                : new NetResult { Test = name, Level = 2, Result = L.T("Rodando sem conexão"), Detail = L.T("O programa está aberto, mas sem conexão com a internet") };
        }

        public static List<NetResult> Services(List<AdapterInfo> adapters)
        {
            var checks = new List<Func<NetResult>>
            {
                () => Tcp("Microsoft 365: login", "login.microsoftonline.com", 443),
                () => Tcp("Microsoft 365: Outlook / Exchange", "outlook.office365.com", 443),
                () => Tcp("Microsoft 365: SharePoint / OneDrive", "microsoft.sharepoint.com", 443),
                () => Tcp("Microsoft Teams", "teams.microsoft.com", 443),
                () => Tcp("Windows Update", "download.windowsupdate.com", 443),
                () => Tcp(L.T("AnyDesk (servidor)"), "boot.net.anydesk.com", 443),
                () => AgentRow(L.T("AnyDesk (programa)"), "^anydesk$")
            };
            var tasks = checks.Select(f => Task.Factory.StartNew(f)).ToArray();
            Task.WaitAll(tasks);
            var r = tasks.Select(t => t.Result).ToList();
            var vpn = adapters.FirstOrDefault(a => a.Vpn);
            r.Add(vpn != null
                ? new NetResult { Test = "VPN", Address = vpn.Address, Level = 0, Result = L.T("Conectada"), Detail = vpn.Desc }
                : new NetResult { Test = "VPN", Level = 3, Result = L.T("Não conectada"),
                    Detail = L.T("Para testar o servidor da VPN, use o teste de endereço abaixo (ex.: vpn.cliente.com.br : 443)") });
            return r;
        }
    }
}
