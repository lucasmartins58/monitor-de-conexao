// Monitor de Conexão - teste contínuo de ping com relatório por rede.
// Compila com o csc.exe que já vem no Windows (.NET Framework 4). Veja build.bat.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Monitor de Conexão")]
[assembly: System.Reflection.AssemblyProduct("Monitor de Conexão")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace MonitorConexao
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            // Modo sem janela: MonitorConexao.exe --relatorio a.csv [b.csv ...] [--saida pasta]
            if (args.Length > 0 && args[0] == "--relatorio")
            {
                var files = new List<string>();
                string outDir = null;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] == "--saida" && i + 1 < args.Length) { outDir = args[++i]; }
                    else files.Add(args[i]);
                }
                try
                {
                    if (outDir != null) Directory.CreateDirectory(outDir);
                    ReportBuilder.Build(files, outDir ?? AppPaths.Reports);
                    return 0;
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "MonitorConexao_erro.txt"), ex.ToString());
                    return 1;
                }
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool autoStart = false;
            DateTime? autoEnd = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--iniciar") autoStart = true;
                else if (args[i] == "--ate" && i + 1 < args.Length)
                {
                    DateTime t;
                    if (DateTime.TryParse(args[i + 1], U.BR, DateTimeStyles.None, out t)) autoEnd = t;
                    i++;
                }
            }
            // Uma cópia só: abrir o app de novo traz a janela da cópia que já está rodando.
            bool created;
            var mutex = new Mutex(true, @"Local\MonitorConexao_UnicaInstancia", out created);
            if (!created)
            {
                try { using (var ev = EventWaitHandle.OpenExisting(@"Local\MonitorConexao_Mostrar")) ev.Set(); } catch { }
                return 0;
            }
            var showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MonitorConexao_Mostrar");
            Application.Run(new MainForm(autoStart, autoEnd, showEvt));
            GC.KeepAlive(mutex);
            return 0;
        }
    }

    // Ícone do app: usa app.ico embutido (se existir na compilação) ou desenha um padrão.
    static class AppIcon
    {
        static Icon cached;

        public static Icon Get()
        {
            if (cached != null) return cached;
            try
            {
                var st = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
                if (st != null) { cached = new Icon(st); return cached; }
            }
            catch { }
            cached = Draw();
            return cached;
        }

        public static Icon Small()
        {
            try { return new Icon(Get(), SystemInformation.SmallIconSize); } catch { return Get(); }
        }

        static Icon Draw()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var path = new GraphicsPath())
                {
                    float r = 7, x = 1, y = 1, w = 30, h = 30;
                    path.AddArc(x, y, r * 2, r * 2, 180, 90);
                    path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
                    path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
                    path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
                    path.CloseFigure();
                    using (var b = new SolidBrush(Color.FromArgb(42, 120, 214))) g.FillPath(b, path);
                }
                using (var wb = new SolidBrush(Color.White))
                    for (int i = 0; i < 4; i++)
                    {
                        int hgt = 6 + i * 5;
                        g.FillRectangle(wb, 6 + i * 6, 25 - hgt, 4, hgt);
                    }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }

    // ------------------------------------------------------------------ utilidades

    static class AppPaths
    {
        public static string Root
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Monitor de Conexao"); }
        }
        public static string Data
        {
            get { string p = Path.Combine(Root, "dados"); Directory.CreateDirectory(p); return p; }
        }
        public static string Reports
        {
            get { string p = Path.Combine(Root, "relatorios"); Directory.CreateDirectory(p); return p; }
        }
    }

    static class U
    {
        public static readonly CultureInfo BR = CultureInfo.GetCultureInfo("pt-BR");

        public static string F(double v, int d) { return double.IsNaN(v) ? "–" : v.ToString("N" + d, BR); }
        public static string Pct(double v) { return F(v, v > 0 && v < 1 ? 2 : 1) + "%"; }
        public static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }
        public static string D(DateTime t, string fmt) { return t.ToString(fmt, BR); }

        public static string Dur(double secs)
        {
            long s = (long)Math.Round(secs);
            if (s < 60) return s + " s";
            if (s < 3600) return (s / 60) + " min" + (s % 60 > 0 ? " " + (s % 60) + " s" : "");
            if (s < 86400) return (s / 3600) + " h " + ((s % 3600) / 60).ToString("00") + " min";
            return (s / 86400) + " d " + ((s % 86400) / 3600) + " h";
        }

        public static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "rede";
            var sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in s) sb.Append(Array.IndexOf(bad, c) >= 0 || c == ' ' ? '_' : c);
            string r = sb.ToString();
            return r.Length > 40 ? r.Substring(0, 40) : r;
        }

        public static double NiceCeil(double v)
        {
            if (v <= 0 || double.IsNaN(v)) return 1;
            double e = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new double[] { 1, 2, 2.5, 5, 10 })
                if (m * e >= v - 1e-9) return m * e;
            return 10 * e;
        }

        public static string Q(string s)
        {
            if (s == null) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        public static List<string> ParseCsv(string line)
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else q = false;
                    }
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == ',') { r.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(c);
            }
            r.Add(sb.ToString());
            return r;
        }

        public static string RunProcess(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            try { psi.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { }
            using (var p = Process.Start(psi))
            {
                var task = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return ""; }
                return task.Result;
            }
        }
    }

    // ------------------------------------------------------------------ rede

    class NetSnapshot
    {
        public string Name = "Sem rede detectada";
        public string Kind = "";
        public int Signal = -1;
        public string Ip = "", Gateway = "";
        public string Label { get { return Kind.Length > 0 ? Name + " (" + Kind + ")" : Name; } }
    }

    static class NetworkInfo
    {
        public static NetSnapshot Detect()
        {
            var snap = DetectName();
            try { FillAddress(snap); } catch { }
            return snap;
        }

        // IP local que o Windows usa para sair para a internet (a rota até 8.8.8.8)
        // e o gateway (roteador) dessa mesma placa de rede. Nada é enviado pela rede.
        static void FillAddress(NetSnapshot snap)
        {
            IPAddress local = null;
            using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
                System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp))
            {
                s.Connect(new IPEndPoint(IPAddress.Parse("8.8.8.8"), 53));
                local = ((IPEndPoint)s.LocalEndPoint).Address;
            }
            if (local == null || IPAddress.Any.Equals(local)) return;
            snap.Ip = local.ToString();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                var props = ni.GetIPProperties();
                if (!props.UnicastAddresses.Any(u => u.Address.Equals(local))) continue;
                var gw = props.GatewayAddresses.Select(x => x.Address)
                    .FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.Any.Equals(x));
                if (gw != null) snap.Gateway = gw.ToString();
                break;
            }
        }

        static NetSnapshot DetectName()
        {
            var snap = new NetSnapshot();

            // 1) Wi-Fi: nome real da rede (SSID) e sinal, via netsh.
            try
            {
                string outp = U.RunProcess("netsh", "wlan show interfaces", 6000);
                string ssid = null;
                int signal = -1;
                foreach (string raw in outp.Split('\n'))
                {
                    string line = raw.Trim();
                    int c = line.IndexOf(':');
                    if (c < 0) continue;
                    string key = line.Substring(0, c).Trim();
                    string val = line.Substring(c + 1).Trim();
                    if (ssid == null && key.Equals("SSID", StringComparison.OrdinalIgnoreCase) && val.Length > 0) ssid = val;
                    else if (ssid != null && signal < 0 && val.EndsWith("%"))
                    {
                        int s;
                        if (int.TryParse(val.TrimEnd('%').Trim(), out s)) signal = s;
                    }
                }
                if (ssid != null)
                {
                    snap.Name = ssid;
                    snap.Kind = "Wi-Fi";
                    snap.Signal = signal;
                    return snap;
                }
            }
            catch { }

            // 2) Cabo ou Wi-Fi sem permissão de localização: perfil de rede do Windows.
            try
            {
                string best = null, bestAlias = null;
                bool bestInternet = false;
                using (var s = new ManagementObjectSearcher(@"root\StandardCimv2",
                    "SELECT Name, InterfaceAlias, IPv4Connectivity, IPv6Connectivity FROM MSFT_NetConnectionProfile"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = Convert.ToString(mo["Name"]);
                        string alias = Convert.ToString(mo["InterfaceAlias"]);
                        bool internet = Convert.ToInt32(mo["IPv4Connectivity"]) == 4 || Convert.ToInt32(mo["IPv6Connectivity"]) == 4;
                        if (alias.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase)) continue;
                        if (best == null || (internet && !bestInternet))
                        {
                            best = name; bestAlias = alias; bestInternet = internet;
                        }
                    }
                }
                if (best != null)
                {
                    snap.Name = best;
                    string a = bestAlias.ToLowerInvariant();
                    snap.Kind = a.Contains("wi-fi") || a.Contains("wifi") || a.Contains("wireless") || a.Contains("wlan") ? "Wi-Fi" : "Cabo";
                }
            }
            catch { }
            return snap;
        }
    }

    // ------------------------------------------------------------------ monitor

    class LiveStats
    {
        public int Sent, Lost, Last = -1, Spikes;
        public double Avg = double.NaN, Jitter = double.NaN;
        public List<int> Recent = new List<int>();
    }

    class PingMonitor
    {
        public string Target;
        public DateTime? End;
        public string FilePath;
        public DateTime Started;
        public string LastError;
        public volatile bool Running;
        public event Action<bool> Finished;

        volatile bool stopReq;
        volatile bool netBusy;
        volatile NetSnapshot net;
        readonly ManualResetEvent wake = new ManualResetEvent(false);
        readonly object lk = new object();
        int sent, lost, last = -1, okN, prevRtt = -1, jitN, spikes;
        double sum, jitSum;
        readonly List<int> recent = new List<int>();
        Thread th;

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;

        public NetSnapshot Net { get { return net; } }

        public void Start(string dir, NetSnapshot initial)
        {
            Started = DateTime.Now;
            net = initial ?? NetworkInfo.Detect();
            FilePath = Path.Combine(dir, Started.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) + "_" + U.Safe(net.Name) + ".csv");
            Running = true;
            th = new Thread(Loop);
            th.IsBackground = true;
            th.Start();
        }

        public void Stop() { stopReq = true; wake.Set(); }
        public void Join(int ms) { if (th != null) th.Join(ms); }

        public LiveStats Snapshot()
        {
            var s = new LiveStats();
            lock (lk)
            {
                s.Sent = sent; s.Lost = lost; s.Last = last; s.Spikes = spikes;
                if (okN > 0) s.Avg = sum / okN;
                if (jitN > 0) s.Jitter = jitSum / jitN;
                s.Recent = new List<int>(recent);
            }
            return s;
        }

        void Loop()
        {
            bool reached = false;
            SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED); // impede suspensão por inatividade
            try
            {
                using (var fs = new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                using (var w = new StreamWriter(fs, new UTF8Encoding(true)))
                {
                    w.AutoFlush = true;
                    w.WriteLine("data_hora,status,ms,rede,tipo,sinal,destino,ip,gateway");
                    var ping = new Ping();
                    var sw = Stopwatch.StartNew();
                    long next = 0, lastNet = 0;
                    while (!stopReq)
                    {
                        if (End.HasValue && DateTime.Now >= End.Value) { reached = true; break; }
                        long now = sw.ElapsedMilliseconds;
                        if (now < next) { wake.WaitOne((int)Math.Min(next - now, 1000)); continue; }
                        next = Math.Max(next + 1000, now);

                        if (now - lastNet >= 30000 && !netBusy)
                        {
                            lastNet = now;
                            netBusy = true;
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try { net = NetworkInfo.Detect(); } catch { } finally { netBusy = false; }
                            });
                        }

                        DateTime t = DateTime.Now;
                        string status;
                        int rtt = -1;
                        try
                        {
                            PingReply r = ping.Send(Target, 2000);
                            status = r.Status.ToString();
                            if (r.Status == IPStatus.Success) rtt = (int)r.RoundtripTime;
                        }
                        catch { status = "Erro"; }

                        NetSnapshot n = net;
                        w.WriteLine(t.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "," + U.Q(status) + "," +
                            (rtt >= 0 ? rtt.ToString(CultureInfo.InvariantCulture) : "") + "," + U.Q(n.Name) + "," + U.Q(n.Kind) + "," +
                            (n.Signal >= 0 ? n.Signal.ToString(CultureInfo.InvariantCulture) : "") + "," + U.Q(Target) + "," +
                            U.Q(n.Ip) + "," + U.Q(n.Gateway));

                        lock (lk)
                        {
                            sent++;
                            if (rtt >= 0)
                            {
                                okN++; sum += rtt; last = rtt;
                                if (prevRtt >= 0) { jitSum += Math.Abs(rtt - prevRtt); jitN++; }
                                prevRtt = rtt;
                                if (rtt >= 50) spikes++;
                            }
                            else { lost++; last = -1; prevRtt = -1; }
                            recent.Add(rtt);
                            if (recent.Count > 300) recent.RemoveAt(0);
                        }
                    }
                }
            }
            catch (Exception ex) { LastError = ex.Message; }
            finally
            {
                SetThreadExecutionState(ES_CONTINUOUS);
                Running = false;
                var f = Finished;
                if (f != null) f(reached);
            }
        }
    }

    // ------------------------------------------------------------------ análise

    class Sample
    {
        public DateTime Time;
        public bool Ok;
        public int Rtt;
        public string Net, Kind, Target;
        public int Signal;
        public int Session;
        public bool NoNet; // computador sem rede naquele momento (ex.: Wi-Fi caiu)
        public string Ip = "", Gateway = "";
    }

    class IpRun { public string Ip, Gateway; public DateTime First, Last; public int Count; }

    class Stats
    {
        public int Sent, Lost, Spikes, SigN, JitN;
        public long SigSum;
        public double JitSum;
        public readonly List<int> R = new List<int>();
        bool sorted;
        public DateTime First = DateTime.MaxValue, Last = DateTime.MinValue;

        public void Add(Sample s, double diff, int thr)
        {
            Sent++;
            if (s.Time < First) First = s.Time;
            if (s.Time > Last) Last = s.Time;
            if (s.Ok) { R.Add(s.Rtt); sorted = false; if (s.Rtt >= thr) Spikes++; }
            else Lost++;
            if (diff >= 0) { JitSum += diff; JitN++; }
            if (s.Signal >= 0) { SigSum += s.Signal; SigN++; }
        }

        void Sort() { if (!sorted) { R.Sort(); sorted = true; } }
        public double LossPct { get { return Sent == 0 ? 0 : 100.0 * Lost / Sent; } }
        public double Avg { get { return R.Count == 0 ? double.NaN : R.Average(); } }
        public double Jitter { get { return JitN == 0 ? double.NaN : JitSum / JitN; } }
        public double Signal { get { return SigN == 0 ? double.NaN : (double)SigSum / SigN; } }
        public int Min { get { Sort(); return R.Count == 0 ? 0 : R[0]; } }
        public int Max { get { Sort(); return R.Count == 0 ? 0 : R[R.Count - 1]; } }
        public int P(double p) { Sort(); return R.Count == 0 ? 0 : R[Math.Min(R.Count - 1, (int)Math.Floor(p * R.Count))]; }
        public double Std
        {
            get
            {
                if (R.Count < 2) return double.NaN;
                double a = Avg, s = 0;
                foreach (int v in R) s += (v - a) * (v - a);
                return Math.Sqrt(s / R.Count);
            }
        }
    }

    class Ev { public DateTime Start, End; public int Count, Peak; }
    class MinB { public double Sum; public int N, Max, Lost; }

    class Analysis
    {
        public string Name, Kind;
        public List<Sample> S = new List<Sample>();
        public Stats All = new Stats();
        public Stats[] Hour = new Stats[24];
        public SortedDictionary<DateTime, Stats> Day = new SortedDictionary<DateTime, Stats>();
        public SortedDictionary<DateTime, Stats> DayHour = new SortedDictionary<DateTime, Stats>();
        public SortedDictionary<DateTime, MinB> Minutes = new SortedDictionary<DateTime, MinB>();
        public List<Ev> LossEv = new List<Ev>(), OscEv = new List<Ev>(), Gaps = new List<Ev>();
        public int Thr, Median, Sessions;
        public double MeasuredSecs, GapSecs;
        public List<string> Targets = new List<string>();
        public List<IpRun> Ips = new List<IpRun>();       // trechos seguidos com o mesmo IP
        public List<string> DistinctIps = new List<string>();

        void BuildIps()
        {
            IpRun cur = null;
            foreach (var x in S)
            {
                if (string.IsNullOrEmpty(x.Ip)) continue;
                if (cur != null && cur.Ip == x.Ip) { cur.Last = x.Time; cur.Count++; if (cur.Gateway.Length == 0) cur.Gateway = x.Gateway; continue; }
                cur = new IpRun { Ip = x.Ip, Gateway = x.Gateway ?? "", First = x.Time, Last = x.Time, Count = 1 };
                Ips.Add(cur);
            }
            DistinctIps = Ips.Select(r => r.Ip).Distinct().ToList();
        }

        public void Run()
        {
            BuildIps();
            for (int h = 0; h < 24; h++) Hour[h] = new Stats();
            var rt = S.Where(x => x.Ok).Select(x => x.Rtt).OrderBy(x => x).ToList();
            Median = rt.Count == 0 ? 0 : rt[rt.Count / 2];
            Thr = Math.Max(50, Median + 30);

            var kinds = S.Where(x => !string.IsNullOrEmpty(x.Kind)).GroupBy(x => x.Kind).OrderByDescending(g => g.Count()).FirstOrDefault();
            Kind = kinds == null ? "" : kinds.Key;
            Targets = S.Select(x => x.Target).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            Sessions = S.Select(x => x.Session).Distinct().Count();

            Sample prev = null;
            Ev loss = null, osc = null;
            DateTime sessStart = DateTime.MinValue;
            foreach (var x in S)
            {
                bool sameSession = prev != null && prev.Session == x.Session;
                bool cont = sameSession && (x.Time - prev.Time).TotalSeconds <= 5;
                if (sameSession && !cont)
                {
                    Gaps.Add(new Ev { Start = prev.Time, End = x.Time });
                    GapSecs += (x.Time - prev.Time).TotalSeconds;
                }
                if (!sameSession)
                {
                    if (prev != null) MeasuredSecs += (prev.Time - sessStart).TotalSeconds + 1;
                    sessStart = x.Time;
                }
                if (!cont)
                {
                    if (loss != null) { LossEv.Add(loss); loss = null; }
                    if (osc != null) { OscEv.Add(osc); osc = null; }
                }

                double diff = cont && prev.Ok && x.Ok ? Math.Abs(x.Rtt - prev.Rtt) : -1;
                All.Add(x, diff, Thr);
                Hour[x.Time.Hour].Add(x, diff, Thr);
                Get(Day, x.Time.Date).Add(x, diff, Thr);
                Get(DayHour, x.Time.Date.AddHours(x.Time.Hour)).Add(x, diff, Thr);

                var mk = new DateTime(x.Time.Year, x.Time.Month, x.Time.Day, x.Time.Hour, x.Time.Minute, 0);
                MinB mb;
                if (!Minutes.TryGetValue(mk, out mb)) { mb = new MinB(); Minutes[mk] = mb; }
                if (x.Ok) { mb.Sum += x.Rtt; mb.N++; if (x.Rtt > mb.Max) mb.Max = x.Rtt; }
                else mb.Lost++;

                if (!x.Ok)
                {
                    if (loss == null) loss = new Ev { Start = x.Time, End = x.Time, Count = 1 };
                    else { loss.End = x.Time; loss.Count++; }
                }
                else if (loss != null) { LossEv.Add(loss); loss = null; }

                if (x.Ok && x.Rtt >= Thr)
                {
                    if (osc == null) osc = new Ev { Start = x.Time, End = x.Time, Count = 1, Peak = x.Rtt };
                    else { osc.End = x.Time; osc.Count++; if (x.Rtt > osc.Peak) osc.Peak = x.Rtt; }
                }
                else if (osc != null) { OscEv.Add(osc); osc = null; }
                prev = x;
            }
            if (loss != null) LossEv.Add(loss);
            if (osc != null) OscEv.Add(osc);
            if (prev != null) MeasuredSecs += (prev.Time - sessStart).TotalSeconds + 1;
            MeasuredSecs -= GapSecs;
        }

        static Stats Get(SortedDictionary<DateTime, Stats> d, DateTime k)
        {
            Stats s;
            if (!d.TryGetValue(k, out s)) { s = new Stats(); d[k] = s; }
            return s;
        }
    }

    // ------------------------------------------------------------------ relatório

    class ReportResult { public string Html, Pdf; }

    static class ReportBuilder
    {
        public static ReportResult Build(IList<string> files, string outDir)
        {
            var samples = Load(files);
            if (samples.Count == 0) throw new Exception("Nenhuma medição encontrada nos arquivos selecionados.");

            var order = new List<string>();
            var map = new Dictionary<string, Analysis>();
            foreach (var s in samples)
            {
                Analysis a;
                if (!map.TryGetValue(s.Net, out a)) { a = new Analysis { Name = s.Net }; map[s.Net] = a; order.Add(s.Net); }
                a.S.Add(s);
            }
            var list = order.Select(k => map[k]).ToList();
            foreach (var a in list) a.Run();

            string html = Render(list, files.Count);
            string name = list.Count == 1 ? U.Safe(list[0].Name) : "varias-redes";
            string path = Path.Combine(outDir, "Relatorio_" + name + "_" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture) + ".html");
            File.WriteAllText(path, html, new UTF8Encoding(true));
            var res = new ReportResult { Html = path };
            res.Pdf = PdfPrinter.TryPrint(path);
            return res;
        }

        static List<Sample> Load(IList<string> files)
        {
            var perFile = new List<List<Sample>>();
            foreach (var f in files)
            {
                var l = LoadFile(f);
                if (l.Count > 0) { AttachOutages(l); perFile.Add(l); }
            }
            perFile.Sort((a, b) => a[0].Time.CompareTo(b[0].Time));
            var all = new List<Sample>();
            int session = 0;
            foreach (var l in perFile)
            {
                foreach (var s in l) s.Session = session;
                all.AddRange(l);
                session++;
            }
            return all;
        }

        // Momentos sem rede (Wi-Fi caiu) pertencem à rede que estava sendo testada:
        // a queda conta contra ela, em vez de virar uma "rede" separada.
        const string NoNetName = "Sem rede detectada";
        static void AttachOutages(List<Sample> l)
        {
            string net = null, kind = null;
            foreach (var s in l)
            {
                if (s.Net == NoNetName) { s.NoNet = true; if (net != null) { s.Net = net; s.Kind = kind; } }
                else { net = s.Net; kind = s.Kind; }
            }
            net = null;
            for (int i = l.Count - 1; i >= 0; i--) // início do arquivo sem rede: usa a primeira rede que aparecer
            {
                if (!l[i].NoNet) { net = l[i].Net; kind = l[i].Kind; }
                else if (l[i].Net == NoNetName && net != null) { l[i].Net = net; l[i].Kind = kind; }
            }
        }

        static int Idx(List<string> cols, params string[] names)
        {
            foreach (var n in names) { int i = cols.IndexOf(n); if (i >= 0) return i; }
            return -1;
        }

        static List<Sample> LoadFile(string path)
        {
            var list = new List<Sample>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8, true))
            {
                string header = r.ReadLine();
                if (header == null) return list;
                var cols = U.ParseCsv(header.Trim().TrimStart('﻿')).Select(c => c.Trim().ToLowerInvariant()).ToList();
                int iT = Idx(cols, "data_hora", "timestamp"), iS = Idx(cols, "status"), iM = Idx(cols, "ms", "rtt_ms");
                int iN = Idx(cols, "rede"), iK = Idx(cols, "tipo"), iG = Idx(cols, "sinal"), iD = Idx(cols, "destino");
                int iIp = Idx(cols, "ip"), iGw = Idx(cols, "gateway");
                if (iT < 0 || iS < 0 || iM < 0)
                    throw new Exception("O arquivo " + Path.GetFileName(path) + " não está no formato do Monitor de Conexão.");
                string[] fmts = { "yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd HH:mm:ss" };
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Trim().Length == 0) continue;
                    var f = U.ParseCsv(line);
                    if (f.Count < cols.Count) continue; // linha ainda sendo gravada
                    DateTime t;
                    if (!DateTime.TryParseExact(f[iT], fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    var s = new Sample();
                    s.Time = t;
                    int ms;
                    s.Ok = f[iS] == "Success" && int.TryParse(f[iM], out ms);
                    s.Rtt = s.Ok ? int.Parse(f[iM]) : -1;
                    s.Net = iN >= 0 && f[iN].Length > 0 ? f[iN] : "Rede não identificada";
                    s.Kind = iK >= 0 ? f[iK] : "";
                    int sg;
                    s.Signal = iG >= 0 && int.TryParse(f[iG], out sg) ? sg : -1;
                    s.Target = iD >= 0 ? f[iD] : "";
                    s.Ip = iIp >= 0 ? f[iIp] : "";
                    s.Gateway = iGw >= 0 ? f[iGw] : "";
                    list.Add(s);
                }
            }
            return list;
        }

        // ---------------- HTML

        const string Css = @"
@page { size: A4; margin: 12mm 13mm; }
:root { --ink:#0b0b0b; --ink2:#52514e; --ink3:#73726c; --rule:#e4e3de; --soft:#f6f6f3;
  --blue:#2a78d6; --blue-l:#b9d3f3; --orange:#eb6834; --red:#d03b3b;
  --good:#0a7a3e; --goodbg:#e9f6ee; --warn:#8a5a00; --warnbg:#fdf3dc; --bad:#a12121; --badbg:#fde8e8; }
* { box-sizing:border-box; -webkit-print-color-adjust:exact; print-color-adjust:exact; }
body { margin:0 auto; max-width:900px; padding:24px 16px; background:#fff; color:var(--ink); font:10.5pt/1.45 'Segoe UI',Arial,sans-serif; }
@media print { body { padding:0; max-width:none; } }
.eyebrow { font-size:8.5pt; letter-spacing:.08em; text-transform:uppercase; color:var(--ink3); font-weight:600; }
.brand { display:flex; align-items:center; gap:12px; padding:10px 16px; margin-bottom:14px; border-radius:10px;
  background:linear-gradient(90deg,#060d1f,#0c1a36 70%,#1a1450); border:1px solid #1d3869; }
.brand img { width:42px; height:42px; display:block; }
.bname { color:#22e3ff; font-weight:700; font-size:13pt; line-height:1.2; }
.btag { color:#9db3d3; font-size:8pt; letter-spacing:.1em; text-transform:uppercase; }
.brand .bright { margin-left:auto; text-align:right; color:#9db3d3; font-size:8.5pt; }
h1 { font-size:22pt; line-height:1.15; margin:2px 0 3px; }
h2 { font-size:12.5pt; margin:20px 0 2px; }
h3 { font-size:10.5pt; margin:12px 0 2px; color:var(--ink2); }
.meta, .sub { color:var(--ink2); font-size:9.5pt; }
.sub { margin:0 0 6px; }
.net { break-before:page; }
.net.first { break-before:auto; }
.netcard { margin-top:12px; padding:12px 15px; border:1px solid var(--rule); border-radius:8px; display:flex; justify-content:space-between; gap:16px; align-items:center; }
.netcard .name { font-size:18pt; font-weight:700; line-height:1.2; word-break:break-word; }
.netcard .kind { color:var(--ink2); font-size:9.5pt; }
.netcard .ipline { color:var(--ink2); font-size:9.5pt; margin-top:2px; }
.netcard .ipline b { color:var(--ink); }
.netcard .side { text-align:right; color:var(--ink2); font-size:9.5pt; }
.verdict { margin-top:10px; padding:12px 15px; border-radius:8px; display:flex; gap:11px; align-items:flex-start; }
.verdict b { display:block; font-size:12.5pt; }
.verdict .ic { flex:none; width:22px; height:22px; border-radius:50%; color:#fff; font-weight:700; text-align:center; line-height:22px; }
.v0 { background:var(--goodbg); } .v0 b { color:var(--good); } .v0 .ic { background:var(--good); }
.v1 { background:var(--warnbg); } .v1 b { color:var(--warn); } .v1 .ic { background:#c98500; }
.v2 { background:var(--badbg); } .v2 b { color:var(--bad); } .v2 .ic { background:var(--red); }
.kpis { display:grid; grid-template-columns:repeat(3,1fr); gap:8px; margin-top:10px; }
.kpi { background:var(--soft); border-radius:8px; padding:9px 11px; }
.kval { font-size:16pt; font-weight:700; line-height:1.15; }
.klabel { font-size:9.5pt; font-weight:600; margin-top:2px; }
.ksub { font-size:8pt; color:var(--ink3); }
section, .keep { break-inside:avoid; }
svg { width:100%; height:auto; display:block; }
.grid { stroke:var(--rule); stroke-width:1; }
.tick { font-size:10px; fill:var(--ink3); }
.lim { stroke:var(--orange); stroke-width:1.2; stroke-dasharray:5 4; }
.rng { stroke:var(--blue-l); }
.avg { fill:none; stroke:var(--blue); stroke-width:1.5; stroke-linejoin:round; }
.lossbg { fill:var(--soft); }
.lossm { fill:var(--red); }
.over { fill:var(--orange); }
.barb { fill:var(--blue); } .barr { fill:var(--red); }
.vl { font-size:10px; font-weight:600; fill:var(--ink); }
.legend { display:flex; flex-wrap:wrap; gap:6px 18px; font-size:8.5pt; color:var(--ink2); margin:4px 0 0 6%; }
.legend i { display:inline-block; vertical-align:middle; margin-right:6px; }
.l-avg { width:18px; height:2px; background:var(--blue); }
.l-rng { width:6px; height:14px; background:var(--blue-l); }
.l-lim { width:18px; border-top:1.5px dashed var(--orange); }
.l-loss { width:10px; height:8px; background:var(--red); }
.daycap { font-size:9.5pt; font-weight:600; margin:10px 0 2px; }
table { width:100%; border-collapse:collapse; font-size:9pt; margin-top:4px; }
th { text-align:left; font-size:8pt; color:var(--ink3); font-weight:600; border-bottom:1.5px solid var(--ink3); padding:4px 5px; }
td { border-bottom:1px solid var(--rule); padding:4px 5px; }
.num { text-align:right; font-variant-numeric:tabular-nums; white-space:nowrap; }
.tag { display:inline-block; font-size:7.5pt; padding:1px 6px; border-radius:9px; margin-left:3px; white-space:nowrap; }
.tv { background:#e3eefb; color:#1d5aa6; } .tl { background:var(--badbg); color:var(--bad); }
.drow { display:grid; grid-template-columns:110px 1fr 110px; gap:8px; align-items:center; padding:2px 0; font-size:9.5pt; }
.dname { color:var(--ink2); }
.dtrack { height:11px; background:var(--soft); border-radius:3px; }
.fill { height:11px; background:var(--blue); border-radius:0 4px 4px 0; }
.fill.warm { background:var(--orange); }
.dval { text-align:right; font-weight:600; } .dval span { font-weight:400; color:var(--ink3); }
.note { color:var(--ink3); font-size:8.5pt; margin-top:6px; }
.empty { color:var(--ink2); font-size:9.5pt; padding:6px 0; }
ul { margin:4px 0 0; padding-left:17px; } li { margin-bottom:3px; }
.two { display:grid; grid-template-columns:1fr 1fr; gap:16px; }
";

        static string Render(List<Analysis> list, int fileCount)
        {
            var sb = new StringBuilder();
            DateTime first = list.Min(a => a.All.First), last = list.Max(a => a.All.Last);
            string title = list.Count == 1 ? "Relatório de conexão – " + list[0].Name : "Relatório de conexão – comparativo de redes";
            sb.Append("<!doctype html><html lang='pt-BR'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>")
              .Append(U.H(title)).Append("</title><style>").Append(Css).Append("</style></head><body>");

            string logo64 = Assets.Base64("logo.png");
            sb.Append("<div class='brand'>");
            if (logo64 != null) sb.Append("<img alt='' src='data:image/png;base64,").Append(logo64).Append("'>");
            sb.Append("<div><div class='bname'>Monitor de Conexão</div><div class='btag'>Relatório de conexão</div></div>")
              .Append("<div class='bright'>Ping · estabilidade · perdas</div></div>");
            sb.Append("<h1>").Append(list.Count == 1 ? "Teste de ping na rede " + U.H(list[0].Name) : "Comparativo de " + list.Count + " redes").Append("</h1>");
            sb.Append("<div class='meta'>").Append(U.H(Period(first, last))).Append(" · gerado em ")
              .Append(U.D(DateTime.Now, "dd/MM/yyyy 'às' HH:mm")).Append(" · ").Append(fileCount).Append(fileCount == 1 ? " arquivo de medição" : " arquivos de medição").Append("</div>");

            if (list.Count > 1)
            {
                sb.Append("<h2>Resumo por rede</h2><p class='sub'>Cada rede tem sua seção completa nas páginas seguintes.</p><table><thead><tr><th>Rede</th><th>Período</th><th class='num'>Pings</th><th class='num'>Perda</th><th class='num'>Média</th><th class='num'>Jitter</th><th class='num'>Oscilações</th><th>IP da máquina</th><th>Hora mais instável</th></tr></thead><tbody>");
                foreach (var a in list)
                {
                    var worst = WorstHours(a, 1);
                    sb.Append("<tr><td><b>").Append(U.H(a.Name)).Append("</b>").Append(a.Kind.Length > 0 ? " <span class='meta'>(" + U.H(a.Kind) + ")</span>" : "").Append("</td><td>")
                      .Append(U.H(Period(a.All.First, a.All.Last))).Append("</td><td class='num'>").Append(U.F(a.All.Sent, 0))
                      .Append("</td><td class='num'>").Append(U.Pct(a.All.LossPct)).Append("</td><td class='num'>").Append(U.F(a.All.Avg, 1))
                      .Append(" ms</td><td class='num'>").Append(U.F(a.All.Jitter, 1)).Append(" ms</td><td class='num'>").Append(U.F(a.OscEv.Count, 0))
                      .Append("</td><td>").Append(a.DistinctIps.Count == 0 ? "–" : U.H(string.Join(", ", a.DistinctIps)))
                      .Append("</td><td>").Append(worst.Count > 0 ? U.H(HourLabel(worst[0].Key, true)) : "–").Append("</td></tr>");
                }
                sb.Append("</tbody></table>");
            }

            for (int i = 0; i < list.Count; i++) RenderNetwork(sb, list[i], i == 0 && list.Count == 1);

            sb.Append("<section><h2>Como ler este relatório</h2><ul>")
              .Append("<li><b>Latência (ms):</b> tempo que cada ping leva para ir e voltar. Quanto menor, melhor.</li>")
              .Append("<li><b>Jitter:</b> diferença média de latência entre pings seguidos. É a medida de variação usada para apontar as horas mais instáveis.</li>")
              .Append("<li><b>Oscilação:</b> ping acima do limite da rede, que é o maior valor entre 50 ms e a mediana da rede + 30 ms. Pings seguidos acima do limite contam como uma oscilação só.</li>")
              .Append("<li><b>Perda e quedas:</b> ping sem resposta em até 2 segundos. Perdas seguidas formam uma queda.</li>")
              .Append("<li><b>Sem medição:</b> intervalos com o computador suspenso ou o app fechado não contam como perda.</li>")
              .Append("<li><b>Classificação geral:</b> estável quando a perda fica abaixo de 0,5%, o jitter abaixo de 10 ms e a média abaixo de 80 ms; instável a partir de 2% de perda, 30 ms de jitter ou 150 ms de média. São referências práticas, não uma norma.</li>")
              .Append("</ul><p class='note'>Um ping por segundo, com tempo limite de 2 segundos. O ping mede resposta e estabilidade, não a velocidade de download ou upload. Gerado pelo Monitor de Conexão.</p></section>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        static void RenderNetwork(StringBuilder sb, Analysis a, bool firstOnly)
        {
            var A = a.All;
            sb.Append("<div class='net").Append(firstOnly ? " first" : "").Append("'>");

            // Cartão da rede
            sb.Append("<div class='netcard'><div><div class='eyebrow'>Rede testada</div><div class='name'>").Append(U.H(a.Name)).Append("</div><div class='kind'>")
              .Append(a.Kind.Length > 0 ? "Conexão " + U.H(a.Kind) + " · " : "")
              .Append("destino ").Append(a.Targets.Count > 0 ? U.H(string.Join(", ", a.Targets)) : "não registrado").Append("</div>")
              .Append("<div class='ipline'>").Append(IpSummary(a)).Append("</div></div><div class='side'>")
              .Append(U.H(Period(A.First, A.Last))).Append("<br>").Append(a.Day.Count).Append(a.Day.Count == 1 ? " dia" : " dias").Append(" · ")
              .Append(a.Sessions).Append(a.Sessions == 1 ? " sessão" : " sessões").Append(" · ").Append(U.Dur(a.MeasuredSecs)).Append(" medidos</div></div>");

            // Veredito
            int lvl = 0;
            if (A.LossPct >= 2 || A.Jitter >= 30 || A.Avg >= 150) lvl = 2;
            else if (A.LossPct >= 0.5 || A.Jitter >= 10 || A.Avg >= 80) lvl = 1;
            string head = lvl == 0 ? "Conexão estável" : lvl == 1 ? "Conexão com instabilidade moderada" : "Conexão instável";
            var longest = a.LossEv.OrderByDescending(e => e.Count).FirstOrDefault();
            string lossTxt = A.Lost == 0 ? "Nenhum pacote foi perdido."
                : U.F(A.Lost, 0) + (A.Lost == 1 ? " pacote perdido" : " pacotes perdidos") + " (" + U.Pct(A.LossPct) + ") em " + a.LossEv.Count + (a.LossEv.Count == 1 ? " queda" : " quedas") + "; a maior durou cerca de " + U.Dur(Secs(longest)) + ".";
            sb.Append("<div class='verdict v").Append(lvl).Append("'><div class='ic'>").Append(lvl == 0 ? "✓" : "!").Append("</div><div><b>").Append(head).Append("</b>")
              .Append(U.H(lossTxt)).Append(" Latência média de ").Append(U.F(A.Avg, 1)).Append(" ms, jitter médio de ").Append(U.F(A.Jitter, 1)).Append(" ms e ")
              .Append(U.F(a.OscEv.Count, 0)).Append(a.OscEv.Count == 1 ? " oscilação" : " oscilações").Append(" acima de ").Append(a.Thr).Append(" ms.</div></div>");

            // Indicadores
            sb.Append("<div class='kpis'>");
            Kpi(sb, U.F(A.Lost, 0), "pacotes perdidos", "de " + U.F(A.Sent, 0) + " enviados (" + U.Pct(A.LossPct) + ")");
            Kpi(sb, U.F(A.Avg, 1) + " ms", "latência média", "mediana de " + a.Median + " ms · 95% até " + A.P(0.95) + " ms");
            Kpi(sb, U.F(A.Jitter, 1) + " ms", "jitter médio", "desvio-padrão de " + U.F(A.Std, 1) + " ms");
            Kpi(sb, U.F(a.OscEv.Count, 0), "oscilações", U.F(A.Spikes, 0) + " pings de " + a.Thr + " ms ou mais");
            Kpi(sb, U.F(a.LossEv.Count, 0), "quedas", longest == null ? "nenhuma perda registrada" : "a maior: " + U.Dur(Secs(longest)) + " (" + longest.Count + " pings)");
            Kpi(sb, A.Max + " ms", "pico máximo", "mínima de " + A.Min + " ms");
            sb.Append("</div>");

            // IP mudou durante o teste: mostra cada trecho
            if (a.Ips.Count > 1)
            {
                sb.Append("<section><h2>Endereços IP da máquina</h2><p class='sub'>O IP recebido da rede mudou ").Append(a.Ips.Count - 1)
                  .Append(a.Ips.Count == 2 ? " vez" : " vezes").Append(" durante o período. Cada linha é um trecho com o mesmo IP.</p>")
                  .Append("<table><thead><tr><th>IP</th><th>Gateway</th><th>De</th><th>Até</th><th class='num'>Pings</th></tr></thead><tbody>");
                bool md = a.Day.Count > 1;
                foreach (var r in a.Ips)
                    sb.Append("<tr><td><b>").Append(U.H(r.Ip)).Append("</b></td><td>").Append(r.Gateway.Length > 0 ? U.H(r.Gateway) : "–").Append("</td><td>")
                      .Append(U.H(U.D(r.First, md ? "dd/MM HH:mm:ss" : "HH:mm:ss"))).Append("</td><td>").Append(U.H(U.D(r.Last, md ? "dd/MM HH:mm:ss" : "HH:mm:ss")))
                      .Append("</td><td class='num'>").Append(U.F(r.Count, 0)).Append("</td></tr>");
                sb.Append("</tbody></table></section>");
            }

            // Horas destaque
            bool multiDay = a.Day.Count > 1;
            sb.Append("<div class='two'><section><h2>Horas com mais variação</h2><p class='sub'>Ordenadas pelo jitter, considerando horas com ao menos 1 minuto de medição.</p>");
            var wv = WorstHours(a, 5);
            if (wv.Count == 0) sb.Append("<div class='empty'>Ainda não há medição suficiente.</div>");
            else
            {
                sb.Append("<table><thead><tr><th>Hora</th><th class='num'>Jitter</th><th class='num'>95% até</th><th class='num'>Pico</th><th class='num'>Oscil.</th></tr></thead><tbody>");
                foreach (var kv in wv)
                {
                    int osc = a.OscEv.Count(e => e.Start >= kv.Key && e.Start < kv.Key.AddHours(1));
                    sb.Append("<tr><td>").Append(U.H(HourLabel(kv.Key, multiDay))).Append("</td><td class='num'>").Append(U.F(kv.Value.Jitter, 1)).Append(" ms</td><td class='num'>")
                      .Append(kv.Value.P(0.95)).Append(" ms</td><td class='num'>").Append(kv.Value.Max).Append(" ms</td><td class='num'>").Append(osc).Append("</td></tr>");
                }
                sb.Append("</tbody></table>");
            }
            sb.Append("</section><section><h2>Horas com mais perdas</h2><p class='sub'>Ordenadas pela quantidade de pacotes perdidos.</p>");
            var wl = a.DayHour.Where(kv => kv.Value.Lost > 0).OrderByDescending(kv => kv.Value.Lost).ThenByDescending(kv => kv.Value.LossPct).Take(5).ToList();
            if (wl.Count == 0) sb.Append("<div class='empty'>Nenhum pacote perdido no período.</div>");
            else
            {
                sb.Append("<table><thead><tr><th>Hora</th><th class='num'>Perdidos</th><th class='num'>Perda</th><th class='num'>Quedas</th><th class='num'>Maior</th></tr></thead><tbody>");
                foreach (var kv in wl)
                {
                    var evs = a.LossEv.Where(e => e.Start >= kv.Key && e.Start < kv.Key.AddHours(1)).ToList();
                    var big = evs.OrderByDescending(e => e.Count).FirstOrDefault();
                    sb.Append("<tr><td>").Append(U.H(HourLabel(kv.Key, multiDay))).Append("</td><td class='num'>").Append(kv.Value.Lost).Append("</td><td class='num'>")
                      .Append(U.Pct(kv.Value.LossPct)).Append("</td><td class='num'>").Append(evs.Count).Append("</td><td class='num'>").Append(big == null ? "–" : U.Dur(Secs(big))).Append("</td></tr>");
                }
                sb.Append("</tbody></table>");
            }
            sb.Append("</section></div>");

            // Linha do tempo por dia
            sb.Append("<h2>Latência ao longo do tempo</h2><p class='sub'>Média de cada minuto (linha) e o pior ping daquele minuto (faixa clara). Minutos com perda aparecem em vermelho abaixo do gráfico.</p>");
            var maxes = a.Minutes.Values.Where(m => m.N > 0).Select(m => (double)m.Max).OrderBy(v => v).ToList();
            double p99 = maxes.Count == 0 ? 50 : maxes[Math.Min(maxes.Count - 1, (int)(maxes.Count * 0.99))];
            double ymax = U.NiceCeil(Math.Max(Math.Max(a.Thr * 1.5, p99 * 1.1), double.IsNaN(A.Avg) ? 0 : A.Avg * 2));
            foreach (var day in a.Day.Keys)
            {
                sb.Append("<div class='keep'>");
                if (multiDay) sb.Append("<div class='daycap'>").Append(U.H(U.D(day, "dddd, dd/MM/yyyy"))).Append("</div>");
                sb.Append(DayChart(a, day, ymax)).Append("</div>");
            }
            sb.Append("<div class='legend'><span><i class='l-avg'></i>Média do minuto</span><span><i class='l-rng'></i>Pior ping do minuto</span><span><i class='l-lim'></i>Limite de oscilação (")
              .Append(a.Thr).Append(" ms)</span><span><i class='l-loss'></i>Minuto com perda</span></div>");
            if (maxes.Count > 0 && maxes[maxes.Count - 1] > ymax)
                sb.Append("<p class='note'>Picos acima de ").Append(ymax).Append(" ms foram cortados no topo do gráfico (marcados com um ponto laranja) para não achatar o restante. O maior foi de ").Append(A.Max).Append(" ms.</p>");

            // Por hora do dia
            int hMin = 23, hMax = 0;
            for (int h = 0; h < 24; h++) if (a.Hour[h].Sent > 0) { hMin = Math.Min(hMin, h); hMax = Math.Max(hMax, h); }
            var jit = new double[24];
            var lossp = new double[24];
            for (int h = 0; h < 24; h++) { jit[h] = a.Hour[h].Sent > 0 ? a.Hour[h].Jitter : double.NaN; lossp[h] = a.Hour[h].Sent > 0 ? a.Hour[h].LossPct : double.NaN; }
            string across = multiDay ? " somando todos os dias" : "";
            sb.Append("<div class='two'><section><h2>Variação por hora</h2><p class='sub'>Jitter médio em cada hora").Append(across).Append(".</p>")
              .Append(HourBars(jit, hMin, hMax, "barb", v => U.F(v, 1))).Append("</section>");
            sb.Append("<section><h2>Perda por hora</h2><p class='sub'>Porcentagem de pacotes perdidos em cada hora").Append(across).Append(".</p>")
              .Append(A.Lost == 0 ? "<div class='empty'>Nenhum pacote perdido no período.</div>" : HourBars(lossp, hMin, hMax, "barr", v => U.Pct(v))).Append("</section></div>");

            // Tabela por hora do dia
            bool hasSig = A.SigN > 0;
            // Destaque só para horas claramente acima das demais (não apenas as 3 primeiras).
            var hj = Enumerable.Range(0, 24).Where(h => a.Hour[h].Sent >= 60 && !double.IsNaN(a.Hour[h].Jitter)).Select(h => a.Hour[h].Jitter).OrderBy(v => v).ToList();
            double medJ = hj.Count == 0 ? 0 : hj[hj.Count / 2];
            int maxLost = Enumerable.Range(0, 24).Max(h => a.Hour[h].Lost);
            var topV = Enumerable.Range(0, 24).Where(h => a.Hour[h].Sent >= 60 && !double.IsNaN(a.Hour[h].Jitter) && a.Hour[h].Jitter >= Math.Max(medJ * 1.5, medJ + 2))
                .OrderByDescending(h => a.Hour[h].Jitter).Take(3).ToList();
            var topL = Enumerable.Range(0, 24).Where(h => a.Hour[h].Lost > 0 && a.Hour[h].Lost >= maxLost * 0.25).OrderByDescending(h => a.Hour[h].Lost).Take(3).ToList();
            sb.Append("<section><h2>Resumo por hora do dia</h2><p class='sub'>").Append(multiDay ? "Cada linha soma a mesma hora em todos os dias medidos." : "Uma linha por hora medida.")
              .Append("</p><table><thead><tr><th>Hora</th><th class='num'>Pings</th><th class='num'>Média</th><th class='num'>95% até</th><th class='num'>Pico</th><th class='num'>Jitter</th><th class='num'>Oscil.</th><th class='num'>Perdidos</th><th class='num'>Perda</th>")
              .Append(hasSig ? "<th class='num'>Sinal</th>" : "").Append("<th>Destaque</th></tr></thead><tbody>");
            for (int h = 0; h < 24; h++)
            {
                var s = a.Hour[h];
                if (s.Sent == 0) continue;
                int osc = a.OscEv.Count(e => e.Start.Hour == h);
                sb.Append("<tr><td>").Append(h.ToString("00")).Append(":00–").Append(((h + 1) % 24).ToString("00")).Append(":00</td><td class='num'>").Append(U.F(s.Sent, 0))
                  .Append("</td><td class='num'>").Append(U.F(s.Avg, 1)).Append(" ms</td><td class='num'>").Append(s.P(0.95)).Append(" ms</td><td class='num'>").Append(s.Max)
                  .Append(" ms</td><td class='num'>").Append(U.F(s.Jitter, 1)).Append(" ms</td><td class='num'>").Append(osc).Append("</td><td class='num'>").Append(s.Lost)
                  .Append("</td><td class='num'>").Append(U.Pct(s.LossPct)).Append("</td>");
                if (hasSig) sb.Append("<td class='num'>").Append(double.IsNaN(s.Signal) ? "–" : U.F(s.Signal, 0) + "%").Append("</td>");
                sb.Append("<td>").Append(topV.Contains(h) ? "<span class='tag tv'>mais variação</span>" : "").Append(topL.Contains(h) ? "<span class='tag tl'>mais perdas</span>" : "").Append("</td></tr>");
            }
            sb.Append("</tbody></table></section>");

            // Por dia
            if (multiDay)
            {
                sb.Append("<section><h2>Resumo por dia</h2><table><thead><tr><th>Dia</th><th>Período</th><th class='num'>Pings</th><th class='num'>Média</th><th class='num'>Jitter</th><th class='num'>Oscil.</th><th class='num'>Perdidos</th><th class='num'>Perda</th><th>Hora mais instável</th></tr></thead><tbody>");
                foreach (var kv in a.Day)
                {
                    var s = kv.Value;
                    var wh = a.DayHour.Where(x => x.Key.Date == kv.Key && x.Value.Sent >= 60 && !double.IsNaN(x.Value.Jitter)).OrderByDescending(x => x.Value.Jitter).FirstOrDefault();
                    int osc = a.OscEv.Count(e => e.Start.Date == kv.Key);
                    sb.Append("<tr><td>").Append(U.H(U.D(kv.Key, "ddd dd/MM"))).Append("</td><td>").Append(U.D(s.First, "HH:mm")).Append("–").Append(U.D(s.Last, "HH:mm"))
                      .Append("</td><td class='num'>").Append(U.F(s.Sent, 0)).Append("</td><td class='num'>").Append(U.F(s.Avg, 1)).Append(" ms</td><td class='num'>")
                      .Append(U.F(s.Jitter, 1)).Append(" ms</td><td class='num'>").Append(osc).Append("</td><td class='num'>").Append(s.Lost).Append("</td><td class='num'>")
                      .Append(U.Pct(s.LossPct)).Append("</td><td>").Append(wh.Value == null ? "–" : U.H(HourLabel(wh.Key, false)) + " (" + U.F(wh.Value.Jitter, 1) + " ms)").Append("</td></tr>");
                }
                sb.Append("</tbody></table></section>");
            }

            // Eventos
            sb.Append("<div class='two'><section><h2>Maiores quedas</h2>");
            var tl = a.LossEv.OrderByDescending(e => e.Count).ThenBy(e => e.Start).Take(10).ToList();
            if (tl.Count == 0) sb.Append("<div class='empty'>Nenhuma queda registrada.</div>");
            else
            {
                sb.Append("<table><thead><tr><th>Início</th><th class='num'>Pings perdidos</th><th class='num'>Duração</th></tr></thead><tbody>");
                foreach (var e in tl)
                    sb.Append("<tr><td>").Append(U.H(U.D(e.Start, multiDay ? "dd/MM HH:mm:ss" : "HH:mm:ss"))).Append("</td><td class='num'>").Append(e.Count)
                      .Append("</td><td class='num'>").Append(U.Dur(Secs(e))).Append("</td></tr>");
                sb.Append("</tbody></table>");
                if (a.LossEv.Count > 10) sb.Append("<p class='note'>Mostrando 10 de ").Append(a.LossEv.Count).Append(" quedas.</p>");
            }
            sb.Append("</section><section><h2>Maiores oscilações</h2>");
            var to = a.OscEv.OrderByDescending(e => e.Peak).ThenBy(e => e.Start).Take(10).ToList();
            if (to.Count == 0) sb.Append("<div class='empty'>Nenhuma oscilação acima de ").Append(a.Thr).Append(" ms.</div>");
            else
            {
                sb.Append("<table><thead><tr><th>Horário</th><th class='num'>Pings</th><th class='num'>Pico</th></tr></thead><tbody>");
                foreach (var e in to)
                    sb.Append("<tr><td>").Append(U.H(U.D(e.Start, multiDay ? "dd/MM HH:mm:ss" : "HH:mm:ss"))).Append("</td><td class='num'>").Append(e.Count)
                      .Append("</td><td class='num'>").Append(e.Peak).Append(" ms</td></tr>");
                sb.Append("</tbody></table>");
                if (a.OscEv.Count > 10) sb.Append("<p class='note'>Mostrando as 10 maiores de ").Append(a.OscEv.Count).Append(" oscilações.</p>");
            }
            sb.Append("</section></div>");

            // Distribuição
            sb.Append("<section><h2>Distribuição da latência</h2><p class='sub'>95% dos pings responderam em até ").Append(A.P(0.95)).Append(" ms e 99% em até ").Append(A.P(0.99)).Append(" ms.</p>");
            int[,] bins = { { 0, 20 }, { 20, 50 }, { 50, 100 }, { 100, 200 }, { 200, 500 }, { 500, int.MaxValue } };
            string[] names = { "Até 19 ms", "20 a 49 ms", "50 a 99 ms", "100 a 199 ms", "200 a 499 ms", "500 ms ou mais" };
            for (int i = 0; i < names.Length; i++)
            {
                int lo = bins[i, 0], hi = bins[i, 1];
                int c = A.R.Count(v => v >= lo && v < hi);
                double p = A.R.Count == 0 ? 0 : 100.0 * c / A.R.Count;
                sb.Append("<div class='drow'><div class='dname'>").Append(names[i]).Append("</div><div class='dtrack'>");
                if (c > 0) sb.Append("<div class='fill").Append(lo >= 50 ? " warm" : "").Append("' style='width:").Append(Math.Max(p, 0.6).ToString("0.0", CultureInfo.InvariantCulture)).Append("%'></div>");
                sb.Append("</div><div class='dval'>").Append(U.F(c, 0)).Append(" <span>(").Append(U.Pct(p)).Append(")</span></div></div>");
            }
            sb.Append("</section>");

            // Tempo sem rede medido pelo relógio (durante a queda cada ping espera até 2 s).
            int noNet = 0, runs = 0;
            double noNetSecs = 0;
            Sample runStart = null, prevS = null;
            foreach (var x in a.S)
            {
                bool cont = prevS != null && prevS.Session == x.Session && prevS.NoNet && (x.Time - prevS.Time).TotalSeconds <= 5;
                if (x.NoNet)
                {
                    noNet++;
                    if (!cont) { runStart = x; runs++; }
                    noNetSecs += cont ? (x.Time - prevS.Time).TotalSeconds : 1;
                }
                prevS = x;
            }
            if (noNet > 0 && a.Name != NoNetName)
                sb.Append("<p class='note'>O computador ficou sem conexão com a rede (por exemplo, Wi-Fi desconectado) ").Append(runs == 1 ? "1 vez" : runs + " vezes")
                  .Append(", somando cerca de ").Append(U.Dur(noNetSecs)).Append(". Esses momentos contam como perda desta rede.</p>");
            if (a.Gaps.Count > 0)
                sb.Append("<p class='note'>Houve ").Append(a.Gaps.Count).Append(a.Gaps.Count == 1 ? " intervalo" : " intervalos").Append(" sem medição (computador suspenso ou app pausado), somando ")
                  .Append(U.Dur(a.GapSecs)).Append(". Esses períodos não contam como perda.</p>");
            sb.Append("</div>");
        }

        static string IpSummary(Analysis a)
        {
            if (a.Ips.Count == 0) return "IP da máquina: não registrado (arquivo de uma versão anterior do app)";
            if (a.DistinctIps.Count == 1)
            {
                var gw = a.Ips.Select(r => r.Gateway).FirstOrDefault(g => g.Length > 0);
                return "IP da máquina: <b>" + U.H(a.DistinctIps[0]) + "</b>" + (gw != null ? " · gateway " + U.H(gw) : "");
            }
            return "IPs da máquina: <b>" + U.H(string.Join(", ", a.DistinctIps)) + "</b> (mudou durante o teste)";
        }

        static void Kpi(StringBuilder sb, string val, string label, string sub)
        {
            sb.Append("<div class='kpi'><div class='kval'>").Append(U.H(val)).Append("</div><div class='klabel'>").Append(U.H(label)).Append("</div><div class='ksub'>").Append(U.H(sub)).Append("</div></div>");
        }

        static List<KeyValuePair<DateTime, Stats>> WorstHours(Analysis a, int n)
        {
            return a.DayHour.Where(kv => kv.Value.Sent >= 60 && !double.IsNaN(kv.Value.Jitter)).OrderByDescending(kv => kv.Value.Jitter).Take(n).ToList();
        }

        static double Secs(Ev e) { return e == null ? 0 : (e.End - e.Start).TotalSeconds + 1; }

        static string HourLabel(DateTime k, bool withDay)
        {
            string h = k.ToString("HH", CultureInfo.InvariantCulture) + ":00–" + k.AddHours(1).ToString("HH", CultureInfo.InvariantCulture) + ":00";
            return withDay ? U.D(k, "dd/MM") + " · " + h : h;
        }

        static string Period(DateTime a, DateTime b)
        {
            if (a.Date == b.Date) return U.D(a, "dd/MM/yyyy") + ", das " + U.D(a, "HH:mm") + " às " + U.D(b, "HH:mm");
            return U.D(a, "dd/MM/yyyy HH:mm") + " a " + U.D(b, "dd/MM/yyyy HH:mm");
        }

        static string N(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

        static string DayChart(Analysis a, DateTime day, double ymax)
        {
            var mins = a.Minutes.Where(kv => kv.Key.Date == day).ToList();
            DateTime first = mins[0].Key, last = mins[mins.Count - 1].Key.AddMinutes(1);
            double span = Math.Max(10, (last - first).TotalMinutes);
            const int W = 720, H = 196, L = 40, R = 10, T = 10;
            const int PB = H - 42;
            Func<DateTime, double> X = t => L + (t - first).TotalMinutes / span * (W - L - R);
            Func<double, double> Y = v => T + (1 - Math.Min(v, ymax) / ymax) * (PB - T);
            double bw = Math.Max(1, (W - L - R) / span * 0.8);
            var sb = new StringBuilder();
            sb.Append("<svg viewBox='0 0 ").Append(W).Append(" ").Append(H).Append("' role='img' aria-label='Latência por minuto'>");
            for (int i = 0; i <= 4; i++)
            {
                double v = ymax * i / 4;
                sb.Append("<line class='grid' x1='").Append(L).Append("' x2='").Append(W - R).Append("' y1='").Append(N(Y(v))).Append("' y2='").Append(N(Y(v))).Append("'/>");
                sb.Append("<text class='tick' text-anchor='end' x='").Append(L - 6).Append("' y='").Append(N(Y(v) + 3.5)).Append("'>").Append(N(v)).Append("</text>");
            }
            foreach (var kv in mins)
            {
                if (kv.Value.N == 0) continue;
                double x = X(kv.Key.AddSeconds(30)), avg = kv.Value.Sum / kv.Value.N;
                sb.Append("<line class='rng' stroke-width='").Append(N(bw)).Append("' x1='").Append(N(x)).Append("' x2='").Append(N(x)).Append("' y1='").Append(N(Y(avg)))
                  .Append("' y2='").Append(N(Math.Min(Y(kv.Value.Max), Y(avg) - 0.5))).Append("'/>");
            }
            if (a.Thr < ymax)
                sb.Append("<line class='lim' x1='").Append(L).Append("' x2='").Append(W - R).Append("' y1='").Append(N(Y(a.Thr))).Append("' y2='").Append(N(Y(a.Thr))).Append("'/>");
            // linha da média, quebrada onde não há dados
            var pts = new StringBuilder();
            DateTime prev = DateTime.MinValue;
            foreach (var kv in mins)
            {
                if (kv.Value.N == 0) { Flush(sb, pts); prev = DateTime.MinValue; continue; }
                if (prev != DateTime.MinValue && (kv.Key - prev).TotalMinutes > 1.5) Flush(sb, pts);
                pts.Append(N(X(kv.Key.AddSeconds(30)))).Append(",").Append(N(Y(kv.Value.Sum / kv.Value.N))).Append(" ");
                prev = kv.Key;
            }
            Flush(sb, pts);
            foreach (var kv in mins)
                if (kv.Value.N > 0 && kv.Value.Max > ymax)
                    sb.Append("<circle class='over' r='3' cx='").Append(N(X(kv.Key.AddSeconds(30)))).Append("' cy='").Append(T + 2).Append("'/>");
            // faixa de perdas
            sb.Append("<rect class='lossbg' x='").Append(L).Append("' y='").Append(PB + 5).Append("' width='").Append(W - L - R).Append("' height='8' rx='2'/>");
            foreach (var kv in mins)
            {
                if (kv.Value.Lost == 0) continue;
                double op = 0.35 + 0.65 * Math.Min(1.0, kv.Value.Lost / 10.0);
                sb.Append("<rect class='lossm' x='").Append(N(X(kv.Key))).Append("' y='").Append(PB + 5).Append("' width='").Append(N(Math.Max(2, bw))).Append("' height='8' opacity='")
                  .Append(op.ToString("0.00", CultureInfo.InvariantCulture)).Append("'/>");
            }
            // eixo x
            int stepMin = span <= 90 ? 15 : span <= 300 ? 30 : span <= 720 ? 60 : 120;
            DateTime tick = new DateTime(first.Year, first.Month, first.Day, first.Hour, 0, 0);
            while (tick < first) tick = tick.AddMinutes(stepMin);
            for (; tick <= last; tick = tick.AddMinutes(stepMin))
                sb.Append("<text class='tick' text-anchor='middle' x='").Append(N(X(tick))).Append("' y='").Append(H - 8).Append("'>").Append(tick.ToString("HH:mm", CultureInfo.InvariantCulture)).Append("</text>");
            sb.Append("</svg>");
            return sb.ToString();
        }

        static void Flush(StringBuilder sb, StringBuilder pts)
        {
            if (pts.Length == 0) return;
            sb.Append("<polyline class='avg' points='").Append(pts.ToString().Trim()).Append("'/>");
            pts.Length = 0;
        }

        static string HourBars(double[] v, int hMin, int hMax, string cls, Func<double, string> lab)
        {
            if (hMin > hMax) return "<div class='empty'>Sem dados.</div>";
            const int W = 360, H = 170, L = 8, R = 8, T = 18;
            const int PB = H - 22;
            int n = hMax - hMin + 1;
            double max = 0;
            for (int h = hMin; h <= hMax; h++) if (!double.IsNaN(v[h])) max = Math.Max(max, v[h]);
            double ymax = max <= 0 ? 1 : max * 1.15;
            double slot = (double)(W - L - R) / n, bw = Math.Min(28, slot * 0.66);
            var top = Enumerable.Range(hMin, n).Where(h => !double.IsNaN(v[h]) && v[h] > 0).OrderByDescending(h => v[h]).Take(3).ToList();
            var sb = new StringBuilder();
            sb.Append("<svg viewBox='0 0 ").Append(W).Append(" ").Append(H).Append("' role='img'>");
            sb.Append("<line class='grid' x1='").Append(L).Append("' x2='").Append(W - R).Append("' y1='").Append(PB).Append("' y2='").Append(PB).Append("'/>");
            int labelEvery = n > 16 ? 2 : 1;
            for (int h = hMin; h <= hMax; h++)
            {
                double cx = L + (h - hMin + 0.5) * slot;
                if (!double.IsNaN(v[h]) && v[h] > 0)
                {
                    double y = T + (1 - v[h] / ymax) * (PB - T);
                    sb.Append("<rect class='").Append(cls).Append("' x='").Append(N(cx - bw / 2)).Append("' y='").Append(N(y)).Append("' width='").Append(N(bw))
                      .Append("' height='").Append(N(Math.Max(1, PB - y))).Append("' rx='2'/>");
                    if (top.Contains(h))
                        sb.Append("<text class='vl' text-anchor='middle' x='").Append(N(cx)).Append("' y='").Append(N(y - 4)).Append("'>").Append(U.H(lab(v[h]))).Append("</text>");
                }
                if ((h - hMin) % labelEvery == 0)
                    sb.Append("<text class='tick' text-anchor='middle' x='").Append(N(cx)).Append("' y='").Append(H - 6).Append("'>").Append(h).Append("h</text>");
            }
            sb.Append("</svg>");
            return sb.ToString();
        }
    }

    static class PdfPrinter
    {
        public static string TryPrint(string htmlPath)
        {
            string pdf = Path.ChangeExtension(htmlPath, ".pdf");
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates =
            {
                Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(local, @"Google\Chrome\Application\chrome.exe"),
            };
            foreach (var exe in candidates)
            {
                if (!File.Exists(exe)) continue;
                try
                {
                    if (File.Exists(pdf)) File.Delete(pdf);
                    string prof = Path.Combine(Path.GetTempPath(), "MonitorConexao_pdf_" + Guid.NewGuid().ToString("N"));
                    string args = "--headless=new --disable-gpu --no-first-run --no-default-browser-check --disable-extensions --user-data-dir=\"" + prof +
                                  "\" --no-pdf-header-footer --print-to-pdf=\"" + pdf + "\" \"" + new Uri(htmlPath).AbsoluteUri + "\"";
                    var psi = new ProcessStartInfo(exe, args);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (var p = Process.Start(psi))
                    {
                        if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } }
                    }
                    for (int i = 0; i < 10 && !File.Exists(pdf); i++) Thread.Sleep(300);
                    try { Directory.Delete(prof, true); } catch { }
                    if (File.Exists(pdf) && new FileInfo(pdf).Length > 0) return pdf;
                }
                catch { }
            }
            return null;
        }
    }

    // ------------------------------------------------------------------ tema e recursos

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(6, 13, 31);
        public static readonly Color Card = Color.FromArgb(12, 26, 54);
        public static readonly Color CardDeep = Color.FromArgb(8, 19, 42);
        public static readonly Color CardHover = Color.FromArgb(19, 39, 78);
        public static readonly Color Border = Color.FromArgb(29, 56, 105);
        public static readonly Color Text = Color.FromArgb(232, 244, 255);
        public static readonly Color Text2 = Color.FromArgb(157, 179, 211);
        public static readonly Color Text3 = Color.FromArgb(108, 131, 166);
        public static readonly Color Cyan = Color.FromArgb(34, 227, 255);
        public static readonly Color Blue = Color.FromArgb(47, 123, 255);
        public static readonly Color Purple = Color.FromArgb(166, 91, 255);
        public static readonly Color Red = Color.FromArgb(255, 77, 109);
        public static readonly Color Amber = Color.FromArgb(255, 181, 71);

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(Math.Max(1f, rad * 2), Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Traço neon: brilho difuso + linha em degradê.
        public static void Neon(Graphics g, GraphicsPath p, RectangleF bounds, float w, Color a, Color b)
        {
            using (var glow1 = new Pen(Color.FromArgb(30, a), w * 3.4f))
            using (var glow2 = new Pen(Color.FromArgb(60, a), w * 2f))
            {
                glow1.LineJoin = glow2.LineJoin = LineJoin.Round;
                glow1.StartCap = glow1.EndCap = glow2.StartCap = glow2.EndCap = LineCap.Round;
                g.DrawPath(glow1, p);
                g.DrawPath(glow2, p);
            }
            var rb = RectangleF.Inflate(bounds, 1, 1);
            using (var br = new LinearGradientBrush(rb, a, b, 45f))
            using (var pen = new Pen(br, w))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawPath(pen, p);
            }
        }

        public static void DrawLossIcon(Graphics g, RectangleF r)
        {
            float w = r.Width * 0.075f;
            var ir = RectangleF.Inflate(r, -r.Width * 0.12f, -r.Height * 0.14f);
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[] { new PointF(ir.X + ir.Width / 2, ir.Y), new PointF(ir.Right, ir.Bottom), new PointF(ir.X, ir.Bottom) });
                p.StartFigure();
                p.AddLine(ir.X + ir.Width / 2, ir.Y + ir.Height * 0.36f, ir.X + ir.Width / 2, ir.Y + ir.Height * 0.62f);
                Neon(g, p, ir, w, Red, Purple);
            }
            using (var b = new SolidBrush(Red))
                g.FillEllipse(b, ir.X + ir.Width / 2 - w * 0.7f, ir.Y + ir.Height * 0.76f, w * 1.4f, w * 1.4f);
        }

        public static void DrawClockIcon(Graphics g, RectangleF r)
        {
            float w = r.Width * 0.075f;
            var ir = RectangleF.Inflate(r, -r.Width * 0.15f, -r.Height * 0.15f);
            float cx = ir.X + ir.Width / 2, cy = ir.Y + ir.Height / 2;
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(ir);
                p.StartFigure();
                p.AddLine(cx, cy - ir.Height * 0.28f, cx, cy);
                p.AddLine(cx, cy, cx + ir.Width * 0.22f, cy + ir.Height * 0.12f);
                Neon(g, p, ir, w, Cyan, Purple);
            }
        }
    }

    static class Assets
    {
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        public static Image Img(string name)
        {
            lock (cache)
            {
                Image img;
                if (cache.TryGetValue(name, out img)) return img;
                img = null;
                try
                {
                    using (var s = typeof(Assets).Assembly.GetManifestResourceStream(name))
                        if (s != null)
                            using (var tmp = Image.FromStream(s))
                                img = new Bitmap(tmp);
                }
                catch { }
                cache[name] = img;
                return img;
            }
        }

        public static string Base64(string name)
        {
            try
            {
                using (var s = typeof(Assets).Assembly.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (var ms = new MemoryStream()) { s.CopyTo(ms); return Convert.ToBase64String(ms.ToArray()); }
                }
            }
            catch { return null; }
        }
    }

    // ------------------------------------------------------------------ controles

    abstract class PaintedControl : Control
    {
        protected PaintedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }
        protected float K(Graphics g) { return g.DpiX / 96f; }
    }

    class NeonButton : Button
    {
        public bool Primary;
        bool hover, down;

        public NeonButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            float k = g.DpiX / 96f;
            var r = new RectangleF(2f * k, 2f * k, Width - 4f * k, Height - 4f * k);
            Color txt;
            using (var p = Theme.Round(r, Math.Min(9 * k, r.Height / 2)))
            {
                if (Primary)
                {
                    if (Enabled)
                    {
                        using (var glow = new Pen(Color.FromArgb(hover ? 110 : 60, Theme.Cyan), 3.5f * k)) g.DrawPath(glow, p);
                        Color a = down ? Theme.Blue : hover ? Color.FromArgb(110, 240, 255) : Theme.Cyan;
                        Color b = down ? Theme.Blue : hover ? Color.FromArgb(90, 150, 255) : Theme.Blue;
                        using (var br = new LinearGradientBrush(r, a, b, 0f)) g.FillPath(br, p);
                        txt = Color.FromArgb(3, 14, 34);
                    }
                    else
                    {
                        using (var br = new SolidBrush(Color.FromArgb(22, 38, 70))) g.FillPath(br, p);
                        txt = Theme.Text3;
                    }
                }
                else
                {
                    using (var br = new SolidBrush(hover && Enabled ? Theme.CardHover : Theme.Card)) g.FillPath(br, p);
                    if (Enabled)
                        using (var gb = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Theme.Cyan, Theme.Purple, 0f))
                        using (var pen = new Pen(gb, (hover ? 1.7f : 1.1f) * k))
                            g.DrawPath(pen, p);
                    else
                        using (var pen = new Pen(Theme.Border, 1f * k)) g.DrawPath(pen, p);
                    txt = Enabled ? Theme.Text : Theme.Text3;
                }
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), txt,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    class FieldBox : PaintedControl
    {
        readonly Control inner;
        readonly int pad;

        public FieldBox(Control inner, int pad)
        {
            this.inner = inner;
            this.pad = pad;
            inner.BackColor = Theme.Card;
            inner.ForeColor = Theme.Text;
            Controls.Add(inner);
            inner.GotFocus += delegate { Invalidate(); };
            inner.LostFocus += delegate { Invalidate(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            inner.Width = Width - pad * 2;
            inner.Location = new Point(pad, Math.Max(0, (Height - inner.Height) / 2));
        }

        protected override void OnMouseDown(MouseEventArgs e) { inner.Focus(); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            float k = K(g);
            var r = new RectangleF(1, 1, Width - 2.5f, Height - 2.5f);
            using (var p = Theme.Round(r, 8 * k))
            using (var br = new SolidBrush(Theme.Card))
            using (var pen = new Pen(inner.Focused ? Theme.Cyan : Theme.Border, 1.2f * k))
            {
                g.FillPath(br, p);
                g.DrawPath(pen, p);
            }
        }
    }

    class MetricCard : PaintedControl
    {
        public Image Icon;
        public Action<Graphics, RectangleF> IconDraw;
        public string Caption = "", Value = "–", Sub = "";
        public Color ValueColor = Theme.Text;
        static readonly Font fCap = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        static readonly Font fVal = new Font("Segoe UI Semibold", 15f);
        static readonly Font fSub = new Font("Segoe UI", 8.25f);

        public void Set(string value, string sub, Color color)
        {
            if (value == Value && sub == Sub && color == ValueColor) return;
            Value = value; Sub = sub; ValueColor = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Bg);
            float k = K(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, 10 * k))
            {
                using (var br = new LinearGradientBrush(r, Theme.Card, Theme.CardDeep, 90f)) g.FillPath(br, p);
                using (var pen = new Pen(Theme.Border, 1f)) g.DrawPath(pen, p);
            }
            float isz = Math.Min(Height - 24 * k, 46 * k);
            var ir = new RectangleF(12 * k, (Height - isz) / 2f, isz, isz);
            if (Icon != null) g.DrawImage(Icon, ir);
            else if (IconDraw != null) IconDraw(g, ir);
            int tx = (int)(ir.Right + 12 * k), tw = (int)(Width - tx - 8 * k);
            var f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, Caption.ToUpper(U.BR), fCap, new Rectangle(tx, (int)(8 * k), tw, (int)(16 * k)), Theme.Text3, f);
            TextRenderer.DrawText(g, Value, fVal, new Rectangle(tx, (int)(23 * k), tw, (int)(30 * k)), ValueColor, f);
            TextRenderer.DrawText(g, Sub, fSub, new Rectangle(tx, (int)(52 * k), tw, (int)(17 * k)), Theme.Text2, f);
        }
    }

    class NetCard : PaintedControl
    {
        public Image Shield;
        string ip = "";
        public void SetIp(string v) { v = v ?? ""; if (v == ip) return; ip = v; Invalidate(); }
        string name = "Identificando...", info = "", status = "Pronto para testar";
        Color statusColor = Theme.Text2;
        int signal = -1;
        static readonly Font fCap = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        static readonly Font fName = new Font("Segoe UI Semibold", 17f);
        static readonly Font fStatus = new Font("Segoe UI Semibold", 9f);
        static readonly Font fInfo = new Font("Segoe UI", 9f);

        public void SetNet(string n, string i, int s)
        {
            if (n == name && i == info && s == signal) return;
            name = n; info = i; signal = s;
            Invalidate();
        }

        public void SetStatus(string s, Color c)
        {
            if (s == status && c == statusColor) return;
            status = s; statusColor = c;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Theme.Bg);
            float k = K(g);
            var r = new RectangleF(1, 1, Width - 2.5f, Height - 2.5f);
            using (var p = Theme.Round(r, 12 * k))
            {
                using (var br = new LinearGradientBrush(r, Color.FromArgb(15, 32, 66), Theme.CardDeep, 0f)) g.FillPath(br, p);
                using (var gb = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Color.FromArgb(170, Theme.Cyan), Color.FromArgb(170, Theme.Purple), 0f))
                using (var pen = new Pen(gb, 1.3f * k))
                    g.DrawPath(pen, p);
            }
            float isz = Height - 16 * k;
            var ir = new RectangleF(10 * k, 8 * k, isz, isz);
            if (Shield != null) g.DrawImage(Shield, ir);
            int tx = (int)(ir.Right + 10 * k);
            int rightW = (int)(190 * k);
            var f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, "REDE CONECTADA AGORA", fCap, new Rectangle(tx, (int)(10 * k), (int)(300 * k), (int)(16 * k)), Theme.Text3, f);
            TextRenderer.DrawText(g, name, fName, new Rectangle(tx, (int)(25 * k), Width - tx - rightW - (int)(16 * k), (int)(34 * k)), Theme.Text, f);

            float sy = 63 * k;
            using (var b2 = new SolidBrush(Color.FromArgb(60, statusColor))) g.FillEllipse(b2, tx - 3 * k, sy - 1 * k, 14 * k, 14 * k);
            using (var b = new SolidBrush(statusColor)) g.FillEllipse(b, tx, sy + 2 * k, 8 * k, 8 * k);
            TextRenderer.DrawText(g, status, fStatus, new Rectangle(tx + (int)(16 * k), (int)(sy - 3 * k), Width - tx - rightW - (int)(40 * k), (int)(20 * k)), statusColor, f);

            var fr = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            int rx = Width - rightW - (int)(16 * k);
            TextRenderer.DrawText(g, info, fInfo, new Rectangle(rx, (int)(12 * k), rightW, (int)(20 * k)), Theme.Text2, fr);
            if (signal >= 0)
            {
                int filled = signal >= 75 ? 4 : signal >= 50 ? 3 : signal >= 25 ? 2 : signal > 0 ? 1 : 0;
                float bw = 5 * k, gap = 3 * k, bx = Width - 16 * k - (4 * bw + 3 * gap), by = 52 * k;
                for (int i = 0; i < 4; i++)
                {
                    float bh = (6 + i * 4) * k;
                    using (var p = Theme.Round(new RectangleF(bx + i * (bw + gap), by - bh, bw, bh), 1.5f * k))
                    using (var b = new SolidBrush(i < filled ? Theme.Cyan : Theme.Border))
                        g.FillPath(b, p);
                }
                TextRenderer.DrawText(g, "Sinal " + signal + "%", fInfo, new Rectangle(rx, (int)(36 * k), (int)(rightW - 40 * k), (int)(18 * k)), Theme.Text2, fr);
            }
            TextRenderer.DrawText(g, ip.Length > 0 ? "IP " + ip : "IP não identificado", fStatus,
                new Rectangle(rx, (int)(60 * k), rightW, (int)(20 * k)), ip.Length > 0 ? Theme.Cyan : Theme.Text3, fr);
        }
    }

    class LiveChart : PaintedControl
    {
        public List<int> Data = new List<int>();
        static readonly Font fCap = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        static readonly Font fSmall = new Font("Segoe UI", 8f);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            float k = K(g);
            int w = Width, h = Height;
            var r = new RectangleF(0.5f, 0.5f, w - 1.5f, h - 1.5f);
            using (var p = Theme.Round(r, 10 * k))
            {
                using (var br = new LinearGradientBrush(r, Theme.Card, Theme.CardDeep, 90f)) g.FillPath(br, p);
                using (var pen = new Pen(Theme.Border, 1f)) g.DrawPath(pen, p);
            }
            var fl = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, "LATÊNCIA · ÚLTIMOS 5 MINUTOS", fCap, new Point((int)(12 * k), (int)(9 * k)), Theme.Text3, fl);
            if (Data.Count < 2)
            {
                TextRenderer.DrawText(g, "O gráfico aparece quando o teste começar.", fSmall, new Rectangle(0, 0, w, h), Theme.Text3,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }
            int okMax = Data.Where(v => v >= 0).DefaultIfEmpty(0).Max();
            double ymax = U.NiceCeil(Math.Max(100, okMax * 1.1));
            TextRenderer.DrawText(g, "escala até " + ymax + " ms   ·   tracejado = 50 ms   ·   vermelho = perda", fSmall,
                new Rectangle(0, (int)(7 * k), w - (int)(12 * k), (int)(16 * k)), Theme.Text3, TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            float left = 12 * k, right = w - 12 * k, top = 30 * k, bottom = h - 10 * k;
            Func<double, float> Y = v => (float)(bottom - Math.Min(v, ymax) / ymax * (bottom - top));
            using (var gp = new Pen(Color.FromArgb(26, 48, 90), 1f))
                for (int i = 0; i <= 3; i++) { float yy = top + (bottom - top) * i / 4f; g.DrawLine(gp, left, yy, right, yy); }
            using (var lim = new Pen(Color.FromArgb(210, Theme.Purple), 1.2f * k))
            {
                lim.DashStyle = DashStyle.Dash;
                g.DrawLine(lim, left, Y(50), right, Y(50));
            }

            float step = (right - left) / 299f, x0 = right - (Data.Count - 1) * step;
            var segs = new List<List<PointF>>();
            var cur = new List<PointF>();
            using (var lossBr = new SolidBrush(Color.FromArgb(170, Theme.Red)))
                for (int i = 0; i < Data.Count; i++)
                {
                    float x = x0 + i * step;
                    if (Data[i] < 0)
                    {
                        float bw = Math.Max(2 * k, step);
                        g.FillRectangle(lossBr, x - bw / 2, top, bw, bottom - top);
                        if (cur.Count > 0) { segs.Add(cur); cur = new List<PointF>(); }
                    }
                    else cur.Add(new PointF(x, Y(Data[i])));
                }
            if (cur.Count > 0) segs.Add(cur);

            var area = new RectangleF(left, top - 1, right - left, bottom - top + 2);
            foreach (var s in segs)
            {
                if (s.Count < 2) continue;
                var poly = new List<PointF>(s);
                poly.Add(new PointF(s[s.Count - 1].X, bottom));
                poly.Add(new PointF(s[0].X, bottom));
                using (var fill = new LinearGradientBrush(area, Color.FromArgb(80, Theme.Cyan), Color.FromArgb(0, Theme.Cyan), 90f))
                    g.FillPolygon(fill, poly.ToArray());
                using (var glow = new Pen(Color.FromArgb(55, Theme.Cyan), 5f * k)) { glow.LineJoin = LineJoin.Round; g.DrawLines(glow, s.ToArray()); }
                using (var line = new Pen(Theme.Cyan, 1.6f * k)) { line.LineJoin = LineJoin.Round; g.DrawLines(line, s.ToArray()); }
            }
        }
    }

    class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Border; } }
        public override Color MenuItemSelected { get { return Theme.CardHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.CardHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.CardHover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.CardHover; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.CardHover; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Card; } }
    }

    // ------------------------------------------------------------------ janela principal

    class MainForm : Form
    {
        readonly float k;
        int S(double v) { return (int)Math.Round(v * k); }

        const string EndFmt = "dd/MM/yyyy HH:mm";
        NetCard netCard;
        Label lblStatus, lblFooter;
        TextBox txtTarget;
        MaskedTextBox txtEnd;
        CheckBox chkNoEnd;
        NeonButton btnStart, btnStop, btnReport, btnReportFiles, btnFolder;
        readonly List<NeonButton> chips = new List<NeonButton>();
        MetricCard cLat, cJit, cLoss, cSent, cRecv, cTime;
        LiveChart chart;
        System.Windows.Forms.Timer uiTimer, netTimer;
        PingMonitor mon;
        string lastFile;
        bool autoStart, reporting, netBusy, exiting, hintShown;
        NetSnapshot idleNet;
        NotifyIcon tray;
        ToolStripMenuItem miOpen, miReport, miStop, miExit;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public MainForm(bool autoStart, DateTime? autoEnd, EventWaitHandle showEvt)
        {
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            this.autoStart = autoStart;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Monitor de Conexão";
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(760), S(676));
            DoubleBuffered = true;
            try { Icon = AppIcon.Get(); } catch { }

            int x = S(24), W = S(712);

            // Cabeçalho
            var logo = Assets.Img("logo.png");
            int tx = x;
            if (logo != null)
            {
                Add(new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Bg, Location = new Point(x, S(10)), Size = new Size(S(46), S(46)) });
                tx = x + S(60);
            }
            Add(new Label { Text = "Monitor de Conexão", Font = new Font("Segoe UI Semibold", 17f), ForeColor = Theme.Text, BackColor = Color.Transparent, Location = new Point(tx - S(3), S(7)), AutoSize = true });
            Add(new Label { Text = "Ping contínuo, estabilidade e relatório detalhado por rede", ForeColor = Theme.Text2, BackColor = Color.Transparent, Location = new Point(tx, S(38)), AutoSize = true });

            // Rede + diagnóstico
            netCard = new NetCard { Shield = Assets.Img("escudo.png"), Location = new Point(x, S(66)), Size = new Size(W, S(84)) };
            Add(netCard);

            // Configuração
            Add(Section("CONFIGURAR TESTE", S(162)));
            Add(Caption("Destino do ping", x, S(182)));
            txtTarget = new TextBox { Text = "8.8.8.8", BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f) };
            Add(new FieldBox(txtTarget, S(10)) { Location = new Point(x, S(200)), Size = new Size(S(168), S(32)) });
            Add(Caption("Terminar em", x + S(182), S(182)));
            txtEnd = new MaskedTextBox { Mask = "00/00/0000 00:00", Culture = U.BR, PromptChar = ' ', BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f) };
            Add(new FieldBox(txtEnd, S(10)) { Location = new Point(x + S(182), S(200)), Size = new Size(S(168), S(32)) });
            DateTime now = DateTime.Now, five = now.Date.AddHours(17);
            SetEnd(autoEnd ?? (now < five.AddMinutes(-30) ? five : Minute(now).AddHours(1)));

            chkNoEnd = new CheckBox { Text = "Sem horário de término", FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text2, BackColor = Theme.Bg, Location = new Point(x, S(243)), AutoSize = true, Cursor = Cursors.Hand };
            chkNoEnd.FlatAppearance.BorderColor = Theme.Border;
            chkNoEnd.FlatAppearance.CheckedBackColor = Theme.Blue;
            chkNoEnd.CheckedChanged += delegate { UpdateInputs(); };
            Add(chkNoEnd);

            string[] chipText = { "Hoje 17:00", "+1 h", "+8 h", "+24 h" };
            int[] chipW = { 78, 44, 44, 50 };
            int cx = x + S(182);
            for (int i = 0; i < chipText.Length; i++)
            {
                int idx = i;
                var c = new NeonButton { Text = chipText[i], Font = new Font("Segoe UI", 8.25f), Location = new Point(cx, S(240)), Size = new Size(S(chipW[i]), S(26)) };
                c.Click += delegate { QuickEnd(idx); };
                Add(c);
                chips.Add(c);
                cx += S(chipW[i] + 4);
            }

            btnStart = new NeonButton { Primary = true, Text = "▶   Iniciar teste", Font = new Font("Segoe UI Semibold", 10.5f), Location = new Point(x + S(424), S(194)), Size = new Size(S(170), S(42)) };
            btnStart.Click += delegate { StartTest(); };
            Add(btnStart);
            btnStop = new NeonButton { Text = "■   Parar", Font = new Font("Segoe UI Semibold", 10f), Location = new Point(x + S(602), S(194)), Size = new Size(S(110), S(42)), Enabled = false };
            btnStop.Click += delegate { StopTest(); };
            Add(btnStop);
            Add(new Label
            {
                Text = "Durante o teste, fechar a janela não para o monitoramento: ele continua no ícone perto do relógio.",
                ForeColor = Theme.Text3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.25f),
                Location = new Point(x + S(426), S(240)), Size = new Size(S(286), S(46))
            });

            // Andamento
            Add(Section("ANDAMENTO", S(290)));
            lblStatus = new Label { Text = "Aguardando início", ForeColor = Theme.Text2, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight, Location = new Point(x + S(250), S(286)), Size = new Size(W - S(250), S(22)) };
            Add(lblStatus);
            int cw = (W - S(24)) / 3, ch = S(72);
            cLat = Card("Latência", Assets.Img("ico_latencia.png"), null, x, S(312), cw, ch);
            cJit = Card("Variação (jitter)", Assets.Img("ico_variacao.png"), null, x + cw + S(12), S(312), cw, ch);
            cLoss = Card("Pacotes perdidos", null, Theme.DrawLossIcon, x + 2 * (cw + S(12)), S(312), cw, ch);
            cSent = Card("Pings enviados", Assets.Img("ico_upload.png"), null, x, S(394), cw, ch);
            cRecv = Card("Respostas recebidas", Assets.Img("ico_download.png"), null, x + cw + S(12), S(394), cw, ch);
            cTime = Card("Tempo de teste", null, Theme.DrawClockIcon, x + 2 * (cw + S(12)), S(394), cw, ch);
            chart = new LiveChart { Location = new Point(x, S(476)), Size = new Size(W, S(96)) };
            Add(chart);

            // Relatórios
            Add(Section("RELATÓRIOS", S(584)));
            btnReport = new NeonButton { Text = "Relatório do teste atual", Location = new Point(x, S(604)), Size = new Size(S(250), S(40)), Enabled = false };
            btnReport.Click += delegate { if (lastFile != null) GenerateReport(new List<string> { lastFile }); };
            Add(btnReport);
            btnReportFiles = new NeonButton { Text = "Juntar arquivos salvos...", Location = new Point(x + S(262), S(604)), Size = new Size(S(250), S(40)) };
            btnReportFiles.Click += delegate { PickFiles(); };
            Add(btnReportFiles);
            btnFolder = new NeonButton { Text = "Abrir pasta de dados", Location = new Point(x + S(524), S(604)), Size = new Size(S(188), S(40)) };
            btnFolder.Click += delegate { Process.Start("explorer.exe", "\"" + AppPaths.Root + "\""); };
            Add(btnFolder);
            lblFooter = new Label { Text = "Dados e relatórios ficam em: " + AppPaths.Root, ForeColor = Theme.Text3, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8f), Location = new Point(x, S(652)), Size = new Size(W, S(18)), AutoEllipsis = true };
            Add(lblFooter);
            ResetCards();

            uiTimer = new System.Windows.Forms.Timer { Interval = 500 };
            uiTimer.Tick += delegate { RefreshLive(); };
            uiTimer.Start();
            netTimer = new System.Windows.Forms.Timer { Interval = 20000 };
            netTimer.Tick += delegate { RefreshIdleNet(); };
            netTimer.Start();

            // Ícone na área de notificação (perto do relógio)
            var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), ForeColor = Theme.Text, ShowImageMargin = true };
            miOpen = new ToolStripMenuItem("Abrir Monitor de Conexão") { ForeColor = Theme.Text, Image = logo };
            miOpen.Font = new Font(menu.Font, FontStyle.Bold);
            miOpen.Click += delegate { ShowFromTray(); };
            miReport = new ToolStripMenuItem("Gerar relatório do teste atual") { ForeColor = Theme.Text };
            miReport.Click += delegate { if (lastFile != null) GenerateReport(new List<string> { lastFile }); };
            miStop = new ToolStripMenuItem("Parar teste") { ForeColor = Theme.Text };
            miStop.Click += delegate { ShowFromTray(); StopTest(); };
            miExit = new ToolStripMenuItem("Sair") { ForeColor = Theme.Text };
            miExit.Click += delegate { ExitApp(); };
            menu.Items.AddRange(new ToolStripItem[] { miOpen, miReport, new ToolStripSeparator(), miStop, miExit });
            menu.Opening += delegate
            {
                miReport.Enabled = lastFile != null && !reporting;
                miStop.Enabled = mon != null && mon.Running;
            };
            tray = new NotifyIcon { Icon = AppIcon.Small(), Text = "Monitor de Conexão", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            tray.BalloonTipClicked += delegate { ShowFromTray(); };

            // Outra cópia do app foi aberta: mostra esta janela.
            var waiter = new Thread(delegate ()
            {
                while (true)
                {
                    showEvt.WaitOne();
                    try { BeginInvoke(new Action(ShowFromTray)); } catch { }
                }
            });
            waiter.IsBackground = true;
            waiter.Start();

            Shown += delegate
            {
                RefreshIdleNet();
                if (this.autoStart) StartTest();
            };
            FormClosing += OnClosingForm;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Telas baixas (ou com zoom alto): limita a altura à área útil e liga a rolagem.
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (Height > wa.Height)
            {
                var full = ClientSize;
                AutoScroll = true;
                AutoScrollMinSize = full;
                Width += SystemInformation.VerticalScrollBarWidth;
                Height = wa.Height;
                Location = new Point(Math.Max(wa.Left, wa.Left + (wa.Width - Width) / 2), wa.Top);
            }
            else
            {
                // Centraliza dentro da área útil (sem ficar atrás da barra de tarefas).
                Location = new Point(Math.Max(wa.Left, wa.Left + (wa.Width - Width) / 2), wa.Top + (wa.Height - Height) / 2);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int on = 1; // barra de título escura (Windows 10 2004+ usa 20; versões anteriores, 19)
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
            }
            catch { }
        }

        void Add(Control c) { Controls.Add(c); }

        Label Section(string text, int y)
        {
            return new Label { Text = text, Font = new Font("Segoe UI", 8.25f, FontStyle.Bold), ForeColor = Theme.Cyan, BackColor = Color.Transparent, Location = new Point(S(24), y), AutoSize = true };
        }

        Label Caption(string text, int x, int y)
        {
            return new Label { Text = text, ForeColor = Theme.Text2, BackColor = Color.Transparent, Font = new Font("Segoe UI", 9f), Location = new Point(x, y), AutoSize = true };
        }

        MetricCard Card(string caption, Image icon, Action<Graphics, RectangleF> draw, int x, int y, int w, int h)
        {
            var c = new MetricCard { Caption = caption, Icon = icon, IconDraw = draw, Location = new Point(x, y), Size = new Size(w, h) };
            Add(c);
            return c;
        }

        static DateTime Minute(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0); }
        void SetEnd(DateTime t) { txtEnd.Text = t.ToString(EndFmt, U.BR); }

        bool TryGetEnd(out DateTime t)
        {
            return DateTime.TryParseExact(txtEnd.Text, EndFmt, U.BR, DateTimeStyles.None, out t);
        }

        void QuickEnd(int i)
        {
            DateTime now = DateTime.Now;
            if (i == 0) { DateTime f = now.Date.AddHours(17); SetEnd(f > now.AddMinutes(1) ? f : f.AddDays(1)); }
            else SetEnd(Minute(now).AddHours(i == 1 ? 1 : i == 2 ? 8 : 24));
        }

        bool Running { get { return mon != null && mon.Running; } }

        void UpdateInputs()
        {
            bool run = Running;
            txtTarget.ReadOnly = run;
            txtTarget.ForeColor = run ? Theme.Text3 : Theme.Text;
            txtEnd.ReadOnly = run || chkNoEnd.Checked;
            txtEnd.ForeColor = txtEnd.ReadOnly ? Theme.Text3 : Theme.Text;
            chkNoEnd.AutoCheck = !run; // trava a opção sem escurecer o texto
            chkNoEnd.ForeColor = run ? Theme.Text3 : Theme.Text2;
            chkNoEnd.Cursor = run ? Cursors.Default : Cursors.Hand;
            foreach (var c in chips) c.Enabled = !run && !chkNoEnd.Checked;
            btnStart.Enabled = !run;
            btnStop.Enabled = run;
        }

        void ResetCards()
        {
            cLat.Set("–", "aguardando teste", Theme.Text);
            cJit.Set("–", "oscilações ≥ 50 ms", Theme.Text);
            cLoss.Set("–", "nenhum ping ainda", Theme.Text);
            cSent.Set("–", "1 ping por segundo", Theme.Text);
            cRecv.Set("–", "respostas do destino", Theme.Text);
            cTime.Set("–", "defina o término acima", Theme.Text);
        }

        void ShowNet(NetSnapshot n)
        {
            if (n == null) return;
            netCard.SetNet(n.Name, n.Kind.Length > 0 ? "Conexão " + n.Kind : "Tipo não identificado", n.Signal);
            netCard.SetIp(n.Ip);
        }

        void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        void HideToTray()
        {
            Hide();
            if (!hintShown)
            {
                hintShown = true;
                tray.ShowBalloonTip(6000, "O teste continua em segundo plano",
                    "Clique no ícone do Monitor de Conexão perto do relógio para abrir a janela, gerar o relatório ou parar o teste.", ToolTipIcon.Info);
            }
        }

        void ExitApp()
        {
            if (Running)
            {
                ShowFromTray();
                var r = MessageBox.Show(this, "Há um teste em andamento. Sair encerra o teste (os dados medidos até agora ficam salvos).\n\nEncerrar o teste e sair?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
                mon.Stop();
                mon.Join(3000);
            }
            exiting = true;
            Close();
        }

        void RefreshIdleNet()
        {
            if (Running || netBusy) return;
            netBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                NetSnapshot n = null;
                try { n = NetworkInfo.Detect(); } catch { }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        netBusy = false;
                        if (n != null) { idleNet = n; if (!Running) ShowNet(n); }
                    }));
                }
                catch { }
            });
        }

        void StartTest()
        {
            string target = txtTarget.Text.Trim();
            if (target.Length == 0) { MessageBox.Show(this, "Informe o destino do ping (por exemplo 8.8.8.8).", Text); return; }
            DateTime? end = null;
            if (!chkNoEnd.Checked)
            {
                DateTime t;
                if (!TryGetEnd(out t))
                {
                    MessageBox.Show(this, "Data de término inválida. Use o formato dd/mm/aaaa hh:mm.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (t <= DateTime.Now.AddMinutes(1))
                {
                    MessageBox.Show(this, "O horário de término precisa estar no futuro.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                end = t;
            }
            mon = new PingMonitor { Target = target, End = end };
            mon.Finished += reached => { try { BeginInvoke(new Action(delegate { OnFinished(reached); })); } catch { } };
            try { mon.Start(AppPaths.Data, idleNet); }
            catch (Exception ex) { MessageBox.Show(this, "Não foi possível iniciar: " + ex.Message, Text); return; }
            lastFile = mon.FilePath;
            btnReport.Enabled = true;
            UpdateInputs();
            lblStatus.ForeColor = Theme.Cyan;
            lblStatus.Text = "Testando · " + (end.HasValue ? "até " + U.D(end.Value, "dd/MM HH:mm") : "sem horário de término");
        }

        void StopTest()
        {
            if (!Running) return;
            if (MessageBox.Show(this, "Parar o teste agora? Você pode gerar o relatório com o que já foi medido.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            mon.Stop();
        }

        void OnFinished(bool reached)
        {
            UpdateInputs();
            lblStatus.ForeColor = Theme.Text2;
            if (mon.LastError != null) { lblStatus.ForeColor = Theme.Red; lblStatus.Text = "Erro: " + mon.LastError; return; }
            lblStatus.Text = reached ? "Teste concluído no horário programado" : "Teste interrompido";
            RefreshLive();
            netCard.SetStatus(reached ? "Teste concluído · gerando o relatório" : "Teste interrompido · gere o relatório quando quiser", Theme.Text2);
            if (reached && !Visible)
                tray.ShowBalloonTip(6000, "Teste concluído", "O relatório está sendo gerado e vai abrir automaticamente.", ToolTipIcon.Info);
            if (reached) GenerateReport(new List<string> { lastFile });
        }

        void RefreshLive()
        {
            if (mon == null) return;
            var s = mon.Snapshot();
            bool run = mon.Running;
            if (run) ShowNet(mon.Net);

            int recv = s.Sent - s.Lost;
            double lossPct = s.Sent == 0 ? 0 : 100.0 * s.Lost / s.Sent;
            cLat.Set(s.Sent == 0 ? "–" : s.Last < 0 ? "perdido" : s.Last + " ms",
                "média " + (double.IsNaN(s.Avg) ? "–" : U.F(s.Avg, 1) + " ms"), s.Sent > 0 && s.Last < 0 ? Theme.Red : Theme.Text);
            cJit.Set(double.IsNaN(s.Jitter) ? "–" : U.F(s.Jitter, 1) + " ms", U.F(s.Spikes, 0) + " pings ≥ 50 ms", Theme.Text);
            cLoss.Set(U.F(s.Lost, 0), s.Sent > 0 ? U.Pct(lossPct) + " dos pings" : "nenhum ping ainda", s.Lost > 0 ? Theme.Red : Theme.Text);
            cSent.Set(U.F(s.Sent, 0), "1 ping por segundo", Theme.Text);
            cRecv.Set(U.F(recv, 0), s.Sent > 0 ? U.Pct(100.0 * recv / s.Sent) + " responderam" : "respostas do destino", Theme.Text);
            if (run)
            {
                double el = (DateTime.Now - mon.Started).TotalSeconds;
                cTime.Set(U.Dur(el), mon.End.HasValue ? "faltam " + U.Dur(Math.Max(0, (mon.End.Value - DateTime.Now).TotalSeconds)) : "sem horário de término", Theme.Text);

                if (s.Sent < 30) netCard.SetStatus("Analisando a conexão...", Theme.Cyan);
                else
                {
                    double jit = double.IsNaN(s.Jitter) ? 0 : s.Jitter, avg = double.IsNaN(s.Avg) ? 0 : s.Avg;
                    string detail = " · jitter " + U.F(jit, 1) + " ms · " + U.Pct(lossPct) + " de perda";
                    if (lossPct >= 2 || jit >= 30 || avg >= 150) netCard.SetStatus("Conexão instável" + detail, Theme.Red);
                    else if (lossPct >= 0.5 || jit >= 10 || avg >= 80) netCard.SetStatus("Instabilidade moderada" + detail, Theme.Amber);
                    else netCard.SetStatus("Conexão estável" + detail, Theme.Cyan);
                }
            }
            else if (cTime.Sub.StartsWith("faltam") || cTime.Sub.StartsWith("sem horário")) cTime.Set(cTime.Value, "teste encerrado", Theme.Text);

            if (Visible)
            {
                chart.Data = s.Recent;
                chart.Invalidate();
            }
            string tip = run
                ? "Testando " + (mon.Net == null ? "" : mon.Net.Name) + "\n" + U.F(s.Sent, 0) + " pings · " + U.F(s.Lost, 0) + " perdidos"
                : "Monitor de Conexão";
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void PickFiles()
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = "Escolha os arquivos de medição (pode marcar vários, de vários dias)";
                d.Filter = "Medições do Monitor de Conexão (*.csv)|*.csv";
                d.Multiselect = true;
                d.InitialDirectory = AppPaths.Data;
                if (d.ShowDialog(this) == DialogResult.OK) GenerateReport(d.FileNames.ToList());
            }
        }

        void GenerateReport(List<string> files)
        {
            if (reporting) return;
            reporting = true;
            btnReport.Enabled = false;
            btnReportFiles.Enabled = false;
            string prevStatus = lblStatus.Text;
            Color prevColor = lblStatus.ForeColor;
            lblStatus.ForeColor = Theme.Cyan;
            lblStatus.Text = "Gerando relatório...";
            var t = new Thread(delegate ()
            {
                ReportResult r = null;
                string err = null;
                try { r = ReportBuilder.Build(files, AppPaths.Reports); }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        reporting = false;
                        btnReport.Enabled = lastFile != null;
                        btnReportFiles.Enabled = true;
                        lblStatus.Text = prevStatus;
                        lblStatus.ForeColor = prevColor;
                        if (err != null)
                        {
                            ShowFromTray();
                            MessageBox.Show(this, "Não foi possível gerar o relatório: " + err, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                            return;
                        }
                        string open = r.Pdf ?? r.Html;
                        try { Process.Start(open); } catch { }
                        lblFooter.Text = "Último relatório: " + open;
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnClosingForm(object sender, FormClosingEventArgs e)
        {
            bool running = Running;
            // Fechar a janela durante um teste só esconde o app; o teste segue no ícone perto do relógio.
            if (running && !exiting && (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None))
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (running) { mon.Stop(); mon.Join(3000); } // desligamento do Windows etc.
            tray.Visible = false;
            tray.Dispose();
        }
    }
}
