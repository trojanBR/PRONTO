using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace program1_0
{
    public sealed class DispositivoLanInfo
    {
        public string Ip { get; set; } = "";
        public string Hostname { get; set; } = "";
        public string Mac { get; set; } = "--";
        public string Fabricante { get; set; } = "";
        public string Servicos { get; set; } = "";
        public string Latencia { get; set; } = "";
        public string Categoria { get; set; } = "OUTRO"; // PC, IMPRESSORA, CAMERA, REDE, OUTRO
        public string IconeGlyph { get; set; } = "\uE839";
        public string BadgeEspecial { get; set; } = "";
        public bool TemSmb { get; set; }
        public bool TemWeb { get; set; }
        public bool TemHttps { get; set; }
        public bool TemRdp { get; set; }
        public bool TemSsh { get; set; }
        public bool TemImpressora { get; set; }
        public bool TemCamera { get; set; }
        public bool EhGateway { get; set; }
        public bool EhEstePc { get; set; }

        public string MacEFabricante =>
            string.IsNullOrWhiteSpace(Fabricante)
                ? Mac
                : $"{Mac}  •  {Fabricante}";

        public string UrlWeb => TemHttps && !TemWeb ? $"https://{Ip}" : $"http://{Ip}";

        public Visibility VisBadgeEspecial => string.IsNullOrWhiteSpace(BadgeEspecial) ? Visibility.Collapsed : Visibility.Visible;
        public Visibility VisBtnRdp => TemRdp ? Visibility.Visible : Visibility.Collapsed;
        public Visibility VisBtnWol => (!EhEstePc && Mac.Length == 17 && Mac != "--") ? Visibility.Visible : Visibility.Collapsed;
    }

    public sealed class CamadaFisicaInfo
    {
        public string NomeAdaptador { get; set; } = "";
        public string Descricao { get; set; } = "";
        public bool EhWifi { get; set; }
        public double VelocidadeMbps { get; set; }
        public bool GargaloCabo100Mbps { get; set; }
        public string IpLocal { get; set; } = "";
        public string Mascara { get; set; } = "";
        public string Gateway { get; set; } = "";
        public string DnsPrimario { get; set; } = "";
        public string MacLocal { get; set; } = "";
        public bool DhcpAtivo { get; set; }
        public bool TemIpv6Local { get; set; }
        public string WifiSsid { get; set; } = "";
        public int WifiSinalPct { get; set; } = -1;
        public string WifiBanda { get; set; } = "";
        public string WifiCanal { get; set; } = "";
    }

    public sealed class EstabilidadeRedeInfo
    {
        public string Alvo { get; set; } = "";
        public int Enviados { get; set; }
        public int Recebidos { get; set; }
        public double PerdaPct => Enviados == 0 ? 100.0 : Math.Round(((Enviados - Recebidos) * 100.0) / Enviados, 1);
        public double LatenciaMediaMs { get; set; }
        public long LatenciaMinMs { get; set; }
        public long LatenciaMaxMs { get; set; }
        public double JitterMs { get; set; }
        public bool Sucesso => Recebidos > 0;
    }

    public sealed class SaltoRotaInfo
    {
        public int Numero { get; set; }
        public string Ip { get; set; } = "*";
        public long LatenciaMs { get; set; } = -1;
        public bool Respondeu => Ip != "*";
        public bool EhCgnat { get; set; }
    }

    public sealed class VerificacaoAvancadaRedeInfo
    {
        public bool ProxyAtivo { get; set; }
        public string ProxyServidor { get; set; } = "";
        public bool Https443Ok { get; set; }
        public long HttpsTempoMs { get; set; }
        public bool Ipv6ExternoOk { get; set; }
        public bool DnsGoogleOk { get; set; }
        public bool DnsCloudflareOk { get; set; }
        public long DnsTempoMs { get; set; }
        public string IpPublico { get; set; } = "";
        public bool ProvavelCgnat { get; set; }
    }

    public sealed class RelatorioRaioXCompleto
    {
        public DateTime DataHora { get; set; } = DateTime.Now;
        public CamadaFisicaInfo? Fisica { get; set; }
        public EstabilidadeRedeInfo? GatewayEstab { get; set; }
        public EstabilidadeRedeInfo? InternetEstab { get; set; }
        public VerificacaoAvancadaRedeInfo? Avancado { get; set; }
        public List<SaltoRotaInfo> Saltos { get; set; } = new();
        public string Veredito { get; set; } = "";
    }

    public static class NetworkDiagnosticsService
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref uint physicalAddrLen);

        // Tabela OUI compacta com os fabricantes mais comuns em bancada e redes corporativas/residenciais
        private static readonly Dictionary<string, string> TabelaOui = new(StringComparer.OrdinalIgnoreCase)
        {
            // Roteadores, Switches, Câmeras & Rede (Brasil / Global)
            ["00:1A:3F"] = "Intelbras", ["10:7B:EF"] = "Intelbras", ["20:32:33"] = "Intelbras", ["38:D5:47"] = "Intelbras",
            ["4C:11:BF"] = "Intelbras", ["5C:5B:35"] = "Intelbras", ["78:44:76"] = "Intelbras", ["90:02:A9"] = "Intelbras",
            ["9C:14:63"] = "Intelbras", ["A0:BD:1D"] = "Intelbras", ["B4:A3:82"] = "Intelbras", ["C0:39:5A"] = "Intelbras",
            ["D4:43:0E"] = "Intelbras", ["E0:50:8B"] = "Intelbras", ["F8:C3:9E"] = "Intelbras",

            ["14:CC:20"] = "TP-Link", ["18:A6:F7"] = "TP-Link", ["30:B5:C2"] = "TP-Link", ["50:C7:BF"] = "TP-Link",
            ["54:AF:97"] = "TP-Link", ["60:E3:27"] = "TP-Link", ["64:70:02"] = "TP-Link", ["74:DA:88"] = "TP-Link",
            ["84:16:F9"] = "TP-Link", ["98:DA:C4"] = "TP-Link", ["A4:2B:B0"] = "TP-Link", ["B0:4E:26"] = "TP-Link",
            ["B0:95:75"] = "TP-Link", ["C0:25:E9"] = "TP-Link", ["D8:0D:17"] = "TP-Link", ["E8:94:F6"] = "TP-Link",
            ["EC:08:6B"] = "TP-Link", ["F4:F2:6D"] = "TP-Link", ["3C:84:6A"] = "TP-Link", ["90:F6:52"] = "TP-Link",

            ["00:0C:42"] = "MikroTik", ["08:55:31"] = "MikroTik", ["18:FD:74"] = "MikroTik", ["2C:C8:1B"] = "MikroTik",
            ["48:8F:5A"] = "MikroTik", ["4C:5E:0C"] = "MikroTik", ["64:D1:54"] = "MikroTik", ["6C:3B:6B"] = "MikroTik",
            ["74:4D:28"] = "MikroTik", ["B8:69:F4"] = "MikroTik", ["CC:2D:E0"] = "MikroTik", ["D4:01:C3"] = "MikroTik",
            ["DC:2C:6E"] = "MikroTik", ["E4:8D:8C"] = "MikroTik",

            ["00:15:6D"] = "Ubiquiti", ["04:18:D6"] = "Ubiquiti", ["18:E8:29"] = "Ubiquiti", ["24:A4:3C"] = "Ubiquiti",
            ["44:D9:E7"] = "Ubiquiti", ["68:72:51"] = "Ubiquiti", ["74:83:C2"] = "Ubiquiti", ["78:8A:20"] = "Ubiquiti",
            ["80:2A:A8"] = "Ubiquiti", ["B4:FB:E4"] = "Ubiquiti", ["DC:9F:DB"] = "Ubiquiti", ["F0:9F:C2"] = "Ubiquiti",
            ["FC:EC:DA"] = "Ubiquiti",

            ["18:68:CB"] = "Hikvision", ["28:57:BE"] = "Hikvision", ["44:19:B6"] = "Hikvision", ["54:C4:15"] = "Hikvision",
            ["80:7C:62"] = "Hikvision", ["A4:14:37"] = "Hikvision", ["BC:AD:28"] = "Hikvision", ["C0:56:E3"] = "Hikvision",
            ["C4:2F:90"] = "Hikvision", ["E0:BA:AD"] = "Hikvision",

            ["00:12:12"] = "Dahua", ["3C:EF:8C"] = "Dahua", ["4C:11:BF"] = "Dahua / Intelbras", ["90:02:A9"] = "Dahua / Intelbras",
            ["A0:BD:1D"] = "Dahua / Intelbras", ["E0:50:8B"] = "Dahua / Intelbras",

            ["00:1B:11"] = "D-Link", ["14:D6:4D"] = "D-Link", ["1C:7E:E5"] = "D-Link", ["28:10:7B"] = "D-Link",
            ["B8:A3:86"] = "D-Link", ["C8:BE:19"] = "D-Link", ["F0:7D:68"] = "D-Link",

            ["00:0C:6E"] = "ASUS", ["04:92:26"] = "ASUS", ["10:BF:48"] = "ASUS", ["1C:87:2C"] = "ASUS",
            ["2C:FD:A1"] = "ASUS", ["38:D5:47"] = "ASUS", ["50:46:5D"] = "ASUS", ["70:8B:CD"] = "ASUS",
            ["AC:9E:17"] = "ASUS", ["B0:6E:BF"] = "ASUS", ["F4:6D:04"] = "ASUS",

            ["00:E0:FC"] = "Huawei", ["24:DF:6A"] = "Huawei", ["48:46:FB"] = "Huawei", ["70:72:3C"] = "Huawei",
            ["80:B6:86"] = "Huawei", ["AC:E2:15"] = "Huawei", ["C8:D1:5E"] = "Huawei", ["E0:24:7F"] = "Huawei",
            ["F4:E3:FB"] = "Huawei", ["04:F9:38"] = "Huawei",

            ["C8:3A:35"] = "Tenda", ["D8:32:14"] = "Tenda", ["50:2B:73"] = "Tenda",
            ["00:1C:B3"] = "Cisco", ["00:1E:13"] = "Cisco", ["00:26:CB"] = "Cisco", ["58:AC:78"] = "Cisco",
            ["E4:C7:22"] = "Cisco", ["20:3A:07"] = "Cisco",

            // Impressoras
            ["00:17:A4"] = "HP", ["00:21:5A"] = "HP", ["10:1F:74"] = "HP", ["2C:44:FD"] = "HP",
            ["3C:D9:2B"] = "HP", ["5C:B9:01"] = "HP", ["6C:3B:E5"] = "HP", ["80:CE:62"] = "HP",
            ["9C:8E:99"] = "HP", ["B4:B5:2F"] = "HP", ["D8:9D:67"] = "HP", ["EC:B1:D7"] = "HP",
            ["F4:CE:46"] = "HP",

            ["00:00:48"] = "Epson", ["00:26:AB"] = "Epson", ["38:1A:52"] = "Epson", ["44:D2:44"] = "Epson",
            ["64:EB:8C"] = "Epson", ["A4:D1:D2"] = "Epson", ["AC:18:26"] = "Epson", ["DC:CD:2F"] = "Epson",
            ["F8:D0:27"] = "Epson",

            ["00:1B:A9"] = "Brother", ["00:80:77"] = "Brother", ["30:05:5C"] = "Brother", ["3C:2A:F4"] = "Brother",
            ["54:13:79"] = "Brother", ["B4:22:00"] = "Brother", ["D0:BF:9C"] = "Brother",

            ["00:1E:8F"] = "Canon", ["18:0C:AC"] = "Canon", ["88:87:17"] = "Canon", ["9C:32:CE"] = "Canon",
            ["F4:81:39"] = "Canon", ["00:00:85"] = "Canon",

            // PCs, Placas-mãe e Adaptadores de Rede
            ["00:14:22"] = "Dell", ["00:1D:09"] = "Dell", ["14:FE:B5"] = "Dell", ["18:03:73"] = "Dell",
            ["24:B6:FD"] = "Dell", ["34:17:EB"] = "Dell", ["54:9F:35"] = "Dell", ["74:86:7A"] = "Dell",
            ["B0:83:FE"] = "Dell", ["D4:BE:D9"] = "Dell", ["F0:1F:AF"] = "Dell", ["F8:BC:12"] = "Dell",

            ["00:21:CC"] = "Lenovo", ["28:D2:44"] = "Lenovo", ["50:7B:9D"] = "Lenovo", ["54:EE:75"] = "Lenovo",
            ["70:5A:0F"] = "Lenovo", ["8C:16:45"] = "Lenovo", ["98:FA:9B"] = "Lenovo", ["C8:5B:76"] = "Lenovo",

            ["00:E0:4C"] = "Realtek", ["1C:1B:0D"] = "Gigabyte", ["40:8D:5C"] = "Gigabyte", ["74:D4:35"] = "Gigabyte",
            ["90:2B:34"] = "Gigabyte", ["D8:5E:D3"] = "Gigabyte", ["00:24:8C"] = "ASUS", ["4C:CC:6A"] = "MSI",
            ["D8:CB:8A"] = "MSI", ["00:D8:61"] = "MSI", ["70:85:C2"] = "ASRock", ["BC:5F:F4"] = "ASRock",

            ["00:1B:21"] = "Intel", ["00:1F:3B"] = "Intel", ["34:02:86"] = "Intel", ["3C:A9:F4"] = "Intel",
            ["48:51:B7"] = "Intel", ["5C:51:4F"] = "Intel", ["68:05:CA"] = "Intel", ["7C:B2:7D"] = "Intel",
            ["80:86:F2"] = "Intel", ["8C:EC:4B"] = "Intel", ["A0:36:9F"] = "Intel", ["B4:6B:FC"] = "Intel",
            ["D8:F2:CA"] = "Intel", ["E4:A4:71"] = "Intel", ["F8:63:3F"] = "Intel",

            // Celulares, TVs, Consoles & IoT
            ["00:03:93"] = "Apple", ["04:0C:CE"] = "Apple", ["18:E7:F4"] = "Apple", ["28:CF:E9"] = "Apple",
            ["3C:15:C2"] = "Apple", ["40:B3:95"] = "Apple", ["54:26:96"] = "Apple", ["60:F8:1D"] = "Apple",
            ["70:56:81"] = "Apple", ["84:38:35"] = "Apple", ["98:01:A7"] = "Apple", ["A4:83:E7"] = "Apple",
            ["BC:52:B7"] = "Apple", ["C8:2A:14"] = "Apple", ["D0:E1:40"] = "Apple", ["F0:18:98"] = "Apple",

            ["00:12:47"] = "Samsung", ["00:26:37"] = "Samsung", ["10:1D:C0"] = "Samsung", ["24:4B:81"] = "Samsung",
            ["38:AA:3C"] = "Samsung", ["50:01:BB"] = "Samsung", ["64:B8:53"] = "Samsung", ["78:47:1D"] = "Samsung",
            ["8C:77:12"] = "Samsung", ["A0:82:1F"] = "Samsung", ["BC:14:85"] = "Samsung", ["CC:07:AB"] = "Samsung",
            ["E4:92:FB"] = "Samsung", ["F4:09:D8"] = "Samsung", ["FC:A1:3E"] = "Samsung",

            ["0C:1D:AF"] = "Xiaomi", ["14:F6:5A"] = "Xiaomi", ["28:6C:07"] = "Xiaomi", ["34:CE:00"] = "Xiaomi",
            ["50:8F:4C"] = "Xiaomi", ["64:09:80"] = "Xiaomi", ["78:11:DC"] = "Xiaomi", ["8C:BE:BE"] = "Xiaomi",
            ["B0:E2:35"] = "Xiaomi", ["D4:97:0B"] = "Xiaomi", ["F8:A4:5F"] = "Xiaomi",

            ["00:1E:75"] = "LG", ["10:68:3F"] = "LG", ["20:3D:BD"] = "LG", ["3C:BD:D8"] = "LG",
            ["58:A2:B5"] = "LG", ["78:5D:C8"] = "LG", ["A8:23:FE"] = "LG", ["C4:36:6C"] = "LG",

            ["00:04:BD"] = "Motorola", ["14:30:C6"] = "Motorola", ["40:78:6A"] = "Motorola", ["84:10:0D"] = "Motorola",
            ["CC:C3:EA"] = "Motorola", ["F8:CF:C5"] = "Motorola",

            ["00:1D:BA"] = "Sony", ["28:0D:FC"] = "Sony", ["70:9E:29"] = "Sony", ["A8:E3:EE"] = "Sony",
            ["FC:0F:E6"] = "Sony",

            ["B8:27:EB"] = "Raspberry Pi", ["DC:A6:32"] = "Raspberry Pi", ["E4:5F:01"] = "Raspberry Pi",
            ["24:0A:C4"] = "Espressif IoT", ["30:AE:A4"] = "Espressif IoT", ["A4:CF:12"] = "Espressif IoT",
            ["00:0C:29"] = "VMware", ["00:50:56"] = "VMware", ["08:00:27"] = "VirtualBox",
            ["00:15:5D"] = "Hyper-V / Microsoft", ["28:18:78"] = "Microsoft", ["60:45:BD"] = "Microsoft",
            ["44:65:0D"] = "Amazon", ["F0:F0:A4"] = "Amazon", ["3C:5A:B4"] = "Google", ["F4:F5:D8"] = "Google"
        };

        public static string ResolverFabricanteMac(string? mac)
        {
            if (string.IsNullOrWhiteSpace(mac) || mac.Length < 8)
                return string.Empty;

            string prefixo = mac.Replace('-', ':').Trim().ToUpperInvariant().Substring(0, 8);
            if (TabelaOui.TryGetValue(prefixo, out string? fab))
                return fab;

            // Bit localmente administrado (segundo caractere 2, 6, A ou E) → MAC aleatório de smartphone moderno
            char second = prefixo[1];
            if (second is '2' or '6' or 'A' or 'E')
                return "Privado / Smartphone";

            return string.Empty;
        }

        public static string? ResolverMacViaArp(string ipStr)
        {
            try
            {
                if (!IPAddress.TryParse(ipStr, out IPAddress? ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                    return null;

                byte[] bytes = ip.GetAddressBytes();
                uint destIp = BitConverter.ToUInt32(bytes, 0);
                byte[] macAddr = new byte[6];
                uint len = (uint)macAddr.Length;

                int res = SendARP(destIp, 0, macAddr, ref len);
                if (res != 0 || len != 6)
                    return null;

                if (macAddr.All(b => b == 0))
                    return null;

                return string.Join(":", macAddr.Select(b => b.ToString("X2")));
            }
            catch
            {
                return null;
            }
        }

        public static bool EhIpCgnat(string? ipStr)
        {
            if (string.IsNullOrWhiteSpace(ipStr) || !IPAddress.TryParse(ipStr, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                return false;
            byte[] b = ip.GetAddressBytes();
            // 100.64.0.0/10 (RFC 6598 - Carrier-Grade NAT)
            return b[0] == 100 && b[1] >= 64 && b[1] <= 127;
        }

        // =========================================================================
        // 1. INSPEÇÃO DA CAMADA FÍSICA (LINK SPEED, CABO 100M, WI-FI SINAL/BANDA)
        // =========================================================================
        public static CamadaFisicaInfo InspecionarCamadaFisica(NetworkInterface nic)
        {
            var props = nic.GetIPProperties();
            var ipv4 = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
            var ipv6 = props.UnicastAddresses.FirstOrDefault(u =>
                u.Address.AddressFamily == AddressFamily.InterNetworkV6 && !u.Address.IsIPv6LinkLocal);

            double mbps = nic.Speed > 0 ? Math.Round(nic.Speed / 1_000_000.0, 0) : 0;
            bool ehWifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            bool dhcp = false;
            try { dhcp = props.GetIPv4Properties()?.IsDhcpEnabled ?? false; } catch { }

            string macLocal = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));

            var info = new CamadaFisicaInfo
            {
                NomeAdaptador = nic.Name,
                Descricao = nic.Description,
                EhWifi = ehWifi,
                VelocidadeMbps = mbps,
                GargaloCabo100Mbps = !ehWifi && mbps > 0 && mbps <= 100,
                IpLocal = ipv4?.Address.ToString() ?? "",
                Mascara = ipv4?.IPv4Mask?.ToString() ?? "",
                Gateway = props.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "",
                DnsPrimario = props.DnsAddresses.FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "",
                MacLocal = macLocal,
                DhcpAtivo = dhcp,
                TemIpv6Local = ipv6 != null
            };

            if (ehWifi)
                PreencherDetalhesWifi(info);

            return info;
        }

        private static void PreencherDetalhesWifi(CamadaFisicaInfo info)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = "wlan show interfaces",
                    WorkingDirectory = Path.GetTempPath(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8
                });
                if (p == null) return;
                string txt = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);

                var mSsid = Regex.Match(txt, @"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (mSsid.Success) info.WifiSsid = mSsid.Groups[1].Value.Trim();

                var mSig = Regex.Match(txt, @"(?:Sinal|Signal)\s*:\s*(\d+)\s*%", RegexOptions.IgnoreCase);
                if (mSig.Success && int.TryParse(mSig.Groups[1].Value, out int sig))
                    info.WifiSinalPct = sig;

                var mCanal = Regex.Match(txt, @"(?:Canal|Channel)\s*:\s*(\d+)", RegexOptions.IgnoreCase);
                if (mCanal.Success)
                {
                    info.WifiCanal = mCanal.Groups[1].Value.Trim();
                    if (int.TryParse(info.WifiCanal, out int ch))
                        info.WifiBanda = ch <= 14 ? "2.4 GHz" : (ch <= 177 ? "5 GHz" : "6 GHz");
                }
            }
            catch { }
        }

        // =========================================================================
        // 2. RAJADA DE ESTABILIDADE (PERDA DE PACOTES % + LATÊNCIA + JITTER)
        // =========================================================================
        public static async Task<EstabilidadeRedeInfo> MedirEstabilidadeAsync(string host, int pacotes = 8, int timeoutMs = 1100, CancellationToken ct = default)
        {
            var info = new EstabilidadeRedeInfo { Alvo = host, Enviados = pacotes };
            var tempos = new List<long>(pacotes);

            using var ping = new Ping();
            for (int i = 0; i < pacotes; i++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var rep = await ping.SendPingAsync(host, timeoutMs);
                    if (rep.Status == IPStatus.Success)
                        tempos.Add(rep.RoundtripTime);
                }
                catch { }

                if (i + 1 < pacotes)
                    await Task.Delay(55, ct);
            }

            info.Recebidos = tempos.Count;
            if (tempos.Count > 0)
            {
                info.LatenciaMinMs = tempos.Min();
                info.LatenciaMaxMs = tempos.Max();
                info.LatenciaMediaMs = Math.Round(tempos.Average(), 1);

                if (tempos.Count > 1)
                {
                    double somaDiff = 0;
                    for (int i = 1; i < tempos.Count; i++)
                        somaDiff += Math.Abs(tempos[i] - tempos[i - 1]);
                    info.JitterMs = Math.Round(somaDiff / (tempos.Count - 1), 1);
                }
            }

            return info;
        }

        // =========================================================================
        // 3. PROXY FANTASMA + HTTPS 443 + IPv6 EXTERNO + DNS DUPLO + IP PÚBLICO
        // =========================================================================
        public static async Task<VerificacaoAvancadaRedeInfo> VerificarCamadasSuperioresAsync(CancellationToken ct = default)
        {
            var res = new VerificacaoAvancadaRedeInfo();

            // 1) Proxy travado no Registro do Windows
            try
            {
                using var rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false);
                if (rk != null)
                {
                    int enabled = Convert.ToInt32(rk.GetValue("ProxyEnable", 0));
                    string srv = rk.GetValue("ProxyServer")?.ToString() ?? "";
                    res.ProxyAtivo = enabled == 1 && !string.IsNullOrWhiteSpace(srv);
                    res.ProxyServidor = srv;
                }
            }
            catch { }

            // 2) DNS (google.com + cloudflare.com) + medição de tempo
            var swDns = Stopwatch.StartNew();
            var tDns1 = Task.Run(async () =>
            {
                try { return (await Dns.GetHostEntryAsync("google.com")).AddressList.Length > 0; }
                catch { return false; }
            }, ct);
            var tDns2 = Task.Run(async () =>
            {
                try { return (await Dns.GetHostEntryAsync("cloudflare.com")).AddressList.Length > 0; }
                catch { return false; }
            }, ct);

            // 3) HTTPS 443 real + IP Público (via Cloudflare trace sem depender de API de terceiros)
            var tHttps = Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    using var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4), UseProxy = false };
                    using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
                    string trace = await http.GetStringAsync("https://1.1.1.1/cdn-cgi/trace", ct);
                    sw.Stop();
                    string ipPub = "";
                    var m = Regex.Match(trace, @"^ip=(.+)$", RegexOptions.Multiline);
                    if (m.Success) ipPub = m.Groups[1].Value.Trim();
                    return (Ok: true, Ms: sw.ElapsedMilliseconds, Ip: ipPub);
                }
                catch
                {
                    return (Ok: false, Ms: 0L, Ip: "");
                }
            }, ct);

            // 4) IPv6 externo rápido
            var tIpv6 = Task.Run(async () =>
            {
                try
                {
                    using var p = new Ping();
                    var rep = await p.SendPingAsync("2606:4700:4700::1111", 1200);
                    return rep.Status == IPStatus.Success;
                }
                catch { return false; }
            }, ct);

            await Task.WhenAll(tDns1, tDns2, tHttps, tIpv6);
            swDns.Stop();

            res.DnsGoogleOk = tDns1.Result;
            res.DnsCloudflareOk = tDns2.Result;
            res.DnsTempoMs = swDns.ElapsedMilliseconds;
            res.Https443Ok = tHttps.Result.Ok;
            res.HttpsTempoMs = tHttps.Result.Ms;
            res.IpPublico = tHttps.Result.Ip;
            res.Ipv6ExternoOk = tIpv6.Result;

            return res;
        }

        // =========================================================================
        // 4. MINI-TRACEROUTE RÁPIDO (ATÉ 5 SALTOS — IDENTIFICA ONDE A ROTA MORRE)
        // =========================================================================
        public static async Task<List<SaltoRotaInfo>> ExecutarMiniTracerouteAsync(string destino = "1.1.1.1", int maxSaltos = 5, CancellationToken ct = default)
        {
            var saltos = new List<SaltoRotaInfo>();
            byte[] buffer = Encoding.ASCII.GetBytes("PRONTO-TRACE");

            using var ping = new Ping();
            for (int ttl = 1; ttl <= maxSaltos; ttl++)
            {
                ct.ThrowIfCancellationRequested();
                var sw = Stopwatch.StartNew();
                try
                {
                    var opt = new PingOptions(ttl, true);
                    var rep = await ping.SendPingAsync(destino, 900, buffer, opt);
                    sw.Stop();

                    if (rep.Status == IPStatus.TtlExpired || rep.Status == IPStatus.Success)
                    {
                        string ip = rep.Address?.ToString() ?? "*";
                        long ms = rep.Status == IPStatus.Success ? rep.RoundtripTime : sw.ElapsedMilliseconds;
                        saltos.Add(new SaltoRotaInfo
                        {
                            Numero = ttl,
                            Ip = ip,
                            LatenciaMs = ms,
                            EhCgnat = EhIpCgnat(ip)
                        });
                        if (rep.Status == IPStatus.Success)
                            break;
                    }
                    else
                    {
                        saltos.Add(new SaltoRotaInfo { Numero = ttl, Ip = "*", LatenciaMs = -1 });
                    }
                }
                catch
                {
                    saltos.Add(new SaltoRotaInfo { Numero = ttl, Ip = "*", LatenciaMs = -1 });
                }
            }

            return saltos;
        }

        // =========================================================================
        // 5. SCANNER HÍBRIDO DA LAN (ARP NATIVO + PING + PORTAS + FABRICANTE OUI)
        // =========================================================================
        public static async Task<List<DispositivoLanInfo>> EscanearRedeLanAsync(
            string prefixoSubRede,
            string ipLocal,
            string? gatewayIp,
            string macLocal,
            bool en,
            Action<int>? onProgresso = null,
            CancellationToken ct = default)
        {
            var encontrados = new List<DispositivoLanInfo>();
            using var semaforo = new SemaphoreSlim(48);
            int concluidos = 0;
            var tarefas = new List<Task>(254);

            for (int i = 1; i <= 254; i++)
            {
                string ipAlvo = prefixoSubRede + i;
                tarefas.Add(Task.Run(async () =>
                {
                    await semaforo.WaitAsync(ct);
                    try
                    {
                        bool ehLocal = string.Equals(ipAlvo, ipLocal, StringComparison.OrdinalIgnoreCase);
                        bool ehGw = !string.IsNullOrEmpty(gatewayIp) && string.Equals(ipAlvo, gatewayIp, StringComparison.OrdinalIgnoreCase);

                        // 1) Descoberta híbrida: SendARP nativo (pega celulares, TVs e Windows com firewall) + Ping
                        string? mac = ehLocal ? macLocal : ResolverMacViaArp(ipAlvo);
                        long pingMs = -1;

                        try
                        {
                            using var p = new Ping();
                            var rep = await p.SendPingAsync(ipAlvo, 320);
                            if (rep.Status == IPStatus.Success)
                                pingMs = rep.RoundtripTime;
                        }
                        catch { }

                        // Se não respondeu ARP nem Ping, tenta porta rápida se for gateway, senão pula
                        if (string.IsNullOrEmpty(mac) && pingMs < 0 && !ehLocal && !ehGw)
                            return;

                        // Segunda chance de pegar MAC via ARP após o ping (aquece cache ARP)
                        if (string.IsNullOrEmpty(mac) && !ehLocal)
                            mac = ResolverMacViaArp(ipAlvo);

                        // 2) Hostname (reverso DNS curto)
                        string host = ehLocal
                            ? Environment.MachineName
                            : (en ? "Network Device" : "Dispositivo na Rede");
                        if (!ehLocal)
                        {
                            try
                            {
                                var dnsTask = Dns.GetHostEntryAsync(ipAlvo);
                                if (await Task.WhenAny(dnsTask, Task.Delay(280, ct)) == dnsTask && dnsTask.IsCompletedSuccessfully)
                                {
                                    string h = dnsTask.Result.HostName;
                                    if (!string.IsNullOrWhiteSpace(h) && h != ipAlvo)
                                        host = h.Split('.')[0];
                                }
                            }
                            catch { }
                        }

                        // 3) Sondagem paralela de portas técnicas de bancada
                        var t445 = PortaAbertaAsync(ipAlvo, 445, 220);   // SMB Pastas
                        var t3389 = PortaAbertaAsync(ipAlvo, 3389, 220); // RDP
                        var t9100 = PortaAbertaAsync(ipAlvo, 9100, 220); // Impressora RAW
                        var t631 = PortaAbertaAsync(ipAlvo, 631, 220);   // Impressora IPP
                        var t80 = PortaAbertaAsync(ipAlvo, 80, 220);     // Web HTTP
                        var t443 = PortaAbertaAsync(ipAlvo, 443, 220);   // Web HTTPS
                        var t554 = PortaAbertaAsync(ipAlvo, 554, 220);   // Câmera IP RTSP
                        var t22 = PortaAbertaAsync(ipAlvo, 22, 220);     // SSH / Linux / MikroTik
                        await Task.WhenAll(t445, t3389, t9100, t631, t80, t443, t554, t22);

                        bool temSmb = t445.Result;
                        bool temRdp = t3389.Result;
                        bool temImp = t9100.Result || t631.Result;
                        bool temWeb = t80.Result;
                        bool temHttps = t443.Result;
                        bool temCam = t554.Result;
                        bool temSsh = t22.Result;

                        string macFinal = string.IsNullOrWhiteSpace(mac) ? "--" : mac;
                        string fab = ResolverFabricanteMac(macFinal);

                        // Ajusta nome amigável se DNS não retornou hostname
                        if (!ehLocal && (host == "Dispositivo na Rede" || host == "Network Device"))
                        {
                            if (ehGw) host = en ? "Router / Gateway" : "Roteador / Gateway";
                            else if (temImp) host = string.IsNullOrEmpty(fab) ? (en ? "Network Printer" : "Impressora de Rede") : $"{fab} Printer";
                            else if (temCam) host = string.IsNullOrEmpty(fab) ? (en ? "IP Camera / DVR" : "Câmera IP / DVR") : $"{fab} Camera";
                            else if (!string.IsNullOrEmpty(fab)) host = fab;
                        }

                        var tags = new List<string>();
                        if (temSmb) tags.Add(en ? "SMB Shares" : "Pastas (SMB)");
                        if (temImp) tags.Add(en ? "Printer" : "Impressora");
                        if (temCam) tags.Add(en ? "IP Cam (RTSP)" : "Câmera IP");
                        if (temRdp) tags.Add("RDP");
                        if (temSsh) tags.Add("SSH");
                        if (temWeb || temHttps) tags.Add(temHttps && !temWeb ? "HTTPS" : "Web");

                        // Categoria & Ícone
                        string categoria = "OUTRO";
                        string icone = "\uE839";
                        if (temImp) { categoria = "IMPRESSORA"; icone = "\uE749"; }
                        else if (temCam) { categoria = "CAMERA"; icone = "\uE714"; }
                        else if (ehGw) { categoria = "REDE"; icone = "\uE968"; }
                        else if (ehLocal || temSmb || temRdp) { categoria = "PC"; icone = "\uE7F4"; }
                        else if (temWeb || temHttps || temSsh) { categoria = "REDE"; icone = "\uE968"; }
                        else if (fab.Contains("Apple") || fab.Contains("Samsung") || fab.Contains("Xiaomi") || fab.Contains("Motorola") || fab.Contains("Smartphone"))
                        { categoria = "OUTRO"; icone = "\uE8EA"; }

                        string badge = ehGw ? "GATEWAY" : (ehLocal ? (en ? "THIS PC" : "ESTE PC") : "");
                        string latenciaTxt = pingMs >= 0
                            ? $"{pingMs} ms"
                            : (ehLocal ? "<1 ms" : "ARP");

                        var dev = new DispositivoLanInfo
                        {
                            Ip = ipAlvo,
                            Hostname = host,
                            Mac = macFinal,
                            Fabricante = fab,
                            Servicos = tags.Count > 0 ? string.Join("  •  ", tags) : (pingMs < 0 ? (en ? "ARP active (Firewall)" : "Ativo via ARP (Firewall)") : (en ? "Online" : "Ativo na rede")),
                            Latencia = latenciaTxt,
                            Categoria = categoria,
                            IconeGlyph = icone,
                            BadgeEspecial = badge,
                            TemSmb = temSmb,
                            TemWeb = temWeb,
                            TemHttps = temHttps,
                            TemRdp = temRdp,
                            TemSsh = temSsh,
                            TemImpressora = temImp,
                            TemCamera = temCam,
                            EhGateway = ehGw,
                            EhEstePc = ehLocal
                        };

                        lock (encontrados)
                            encontrados.Add(dev);
                    }
                    catch { }
                    finally
                    {
                        int c = Interlocked.Increment(ref concluidos);
                        if (c % 12 == 0 || c == 254)
                            onProgresso?.Invoke((int)Math.Round((c / 254.0) * 100.0));
                        semaforo.Release();
                    }
                }, ct));
            }

            await Task.WhenAll(tarefas);

            return encontrados
                .OrderByDescending(d => d.EhGateway)
                .ThenByDescending(d => d.EhEstePc)
                .ThenBy(d => int.TryParse(d.Ip.Split('.').LastOrDefault(), out int oct) ? oct : 999)
                .ToList();
        }

        public static async Task<bool> PortaAbertaAsync(string ip, int porta, int timeoutMs)
        {
            try
            {
                using var tcp = new TcpClient();
                var connectTask = tcp.ConnectAsync(ip, porta);
                return await Task.WhenAny(connectTask, Task.Delay(timeoutMs)) == connectTask && tcp.Connected;
            }
            catch { return false; }
        }

        // =========================================================================
        // 6. WAKE-ON-LAN (MAGIC PACKET UDP PORTA 9 — ACORDA PCS NA REDE)
        // =========================================================================
        public static bool EnviarWakeOnLan(string mac)
        {
            try
            {
                string limpo = mac.Replace(":", "").Replace("-", "").Trim();
                if (limpo.Length != 12) return false;

                byte[] macBytes = new byte[6];
                for (int i = 0; i < 6; i++)
                    macBytes[i] = Convert.ToByte(limpo.Substring(i * 2, 2), 16);

                byte[] pacote = new byte[6 + 16 * 6];
                for (int i = 0; i < 6; i++) pacote[i] = 0xFF;
                for (int i = 0; i < 16; i++)
                    Buffer.BlockCopy(macBytes, 0, pacote, 6 + i * 6, 6);

                using var udp = new UdpClient { EnableBroadcast = true };
                udp.Send(pacote, pacote.Length, new IPEndPoint(IPAddress.Broadcast, 9));
                return true;
            }
            catch { return false; }
        }

        // =========================================================================
        // 7. GERADORES OPCIONAIS DE RESUMO / CSV (NUNCA GRAVA SEM AÇÃO DO USUÁRIO)
        // =========================================================================
        public static string GerarResumoTecnicoRaioX(RelatorioRaioXCompleto r, bool en)
        {
            var sb = new StringBuilder();
            sb.AppendLine(en ? "=== PRONTO • NETWORK X-RAY REPORT ===" : "=== PRONTO • RELATÓRIO DE RAIO-X DE REDE ===");
            sb.AppendLine($"{(en ? "Date" : "Data")}: {r.DataHora:dd/MM/yyyy HH:mm:ss} | Host: {Environment.MachineName}");
            sb.AppendLine();

            if (r.Fisica != null)
            {
                var f = r.Fisica;
                sb.AppendLine(en ? "[1] PHYSICAL LAYER" : "[1] CAMADA FÍSICA");
                sb.AppendLine($"- {(en ? "Adapter" : "Adaptador")}: {f.NomeAdaptador} ({f.Descricao})");
                string link = f.EhWifi
                    ? $"Wi-Fi {f.WifiSsid} ({f.WifiBanda}, {(en ? "Signal" : "Sinal")} {f.WifiSinalPct}%, {f.VelocidadeMbps:0} Mbps)"
                    : $"Ethernet {f.VelocidadeMbps:0} Mbps{(f.GargaloCabo100Mbps ? (en ? " [WARNING: Capped at 100 Mbps]" : " [ALERTA: Cabo limitado a 100 Mbps]") : "")}";
                sb.AppendLine($"- Link: {link}");
                sb.AppendLine($"- IPv4: {f.IpLocal} | Gateway: {f.Gateway} | DNS: {f.DnsPrimario} | DHCP: {(f.DhcpAtivo ? "Sim" : "Não")}");
                sb.AppendLine();
            }

            if (r.GatewayEstab != null)
            {
                var g = r.GatewayEstab;
                sb.AppendLine(en ? "[2] ROUTER / GATEWAY STABILITY" : "[2] ESTABILIDADE ROTEADOR / GATEWAY");
                sb.AppendLine($"- {g.Alvo}: {(en ? "Avg" : "Média")} {g.LatenciaMediaMs}ms | Jitter {g.JitterMs}ms | {(en ? "Loss" : "Perda")} {g.PerdaPct}% ({g.Recebidos}/{g.Enviados})");
                sb.AppendLine();
            }

            if (r.InternetEstab != null)
            {
                var i = r.InternetEstab;
                sb.AppendLine(en ? "[3] INTERNET STABILITY (1.1.1.1)" : "[3] ESTABILIDADE INTERNET (1.1.1.1)");
                sb.AppendLine($"- {i.Alvo}: {(en ? "Avg" : "Média")} {i.LatenciaMediaMs}ms | Jitter {i.JitterMs}ms | {(en ? "Loss" : "Perda")} {i.PerdaPct}% ({i.Recebidos}/{i.Enviados})");
                sb.AppendLine();
            }

            if (r.Avancado != null)
            {
                var a = r.Avancado;
                sb.AppendLine(en ? "[4] HTTPS, DNS, PROXY & IPV6" : "[4] HTTPS, DNS, PROXY & IPV6");
                sb.AppendLine($"- DNS: {(a.DnsGoogleOk || a.DnsCloudflareOk ? $"OK ({a.DnsTempoMs}ms)" : (en ? "FAIL" : "FALHA"))}");
                sb.AppendLine($"- HTTPS (443): {(a.Https443Ok ? $"OK ({a.HttpsTempoMs}ms)" : (en ? "BLOCKED/FAIL" : "BLOQUEADO/FALHA"))}");
                sb.AppendLine($"- Proxy Windows: {(a.ProxyAtivo ? $"{(en ? "ACTIVE" : "ATIVO")} ({a.ProxyServidor})" : (en ? "None" : "Desativado"))}");
                sb.AppendLine($"- IPv6: {(a.Ipv6ExternoOk ? "OK" : (en ? "Inactive" : "Inativo"))} | {(en ? "Public IP" : "IP Público")}: {(string.IsNullOrEmpty(a.IpPublico) ? "--" : a.IpPublico)}{(a.ProvavelCgnat ? " (CGNAT)" : "")}");
                sb.AppendLine();
            }

            if (r.Saltos.Count > 0)
            {
                sb.AppendLine(en ? "[5] ROUTE TRACE (FIRST HOPS)" : "[5] RASTREIO DE ROTA (PRIMEIROS SALTOS)");
                foreach (var s in r.Saltos)
                    sb.AppendLine($"  #{s.Numero}: {s.Ip} {(s.Respondeu ? $"({s.LatenciaMs} ms)" : "(timeout)")}{(s.EhCgnat ? " [CGNAT]" : "")}");
                sb.AppendLine();
            }

            sb.AppendLine($"{(en ? "VERDICT" : "VEREDITO")}: {r.Veredito}");
            return sb.ToString();
        }

        public static string GerarCsvRadarLan(IEnumerable<DispositivoLanInfo> dispositivos, bool en)
        {
            var sb = new StringBuilder();
            sb.AppendLine(en
                ? "IP;Hostname;MAC;Vendor;Category;Latency;Services"
                : "IP;Nome;MAC;Fabricante;Categoria;Latencia;Servicos");

            static string Esc(string v) => (v ?? "").Replace(";", ",").Replace("\r", "").Replace("\n", " ");
            foreach (var d in dispositivos)
                sb.AppendLine($"{Esc(d.Ip)};{Esc(d.Hostname)};{Esc(d.Mac)};{Esc(d.Fabricante)};{Esc(d.Categoria)};{Esc(d.Latencia)};{Esc(d.Servicos)}");

            return sb.ToString();
        }
    }
}
