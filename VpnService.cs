using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PRONTO
{
    public sealed class VpnStatusInfo
    {
        public string Ip { get; set; } = "--";
        public string Colo { get; set; } = "--";
        public bool WarpAtivo { get; set; }
        public string Cidade { get; set; } = "";
        public string Regiao { get; set; } = "";
        public string Pais { get; set; } = "";
        public string Provedor { get; set; } = "";
    }

    public sealed class VpnPaisOption
    {
        public string CodigoPais { get; set; } = "";
        public string NomePais { get; set; } = "";
        public string Regiao { get; set; } = "";

        public string TextoExibicao => string.IsNullOrWhiteSpace(Regiao)
            ? $"{NomePais} ({CodigoPais})"
            : $"{NomePais} ({CodigoPais})  •  {Regiao}";

        public override string ToString() => TextoExibicao;
    }

    public static class VpnService
    {
        private const string NomeTunel = "ProntoVPN";
        private const string NomeAdaptadorOpenVpnLegado = "ProntoOpenVPN";
        private const string SingBoxVersao = "1.12.12";
        private const int PortaSocksTor = 19050;

        private static readonly string PastaProgramDataLegada = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "PRONTO_VPN");
        private static readonly string PastaTrabalhoVpn = ObterPastaTrabalho();
        private static readonly string PastaEngineSingBox = Path.Combine(PastaTrabalhoVpn, "singbox");
        private static readonly string PastaEngineTor = Path.Combine(PastaTrabalhoVpn, "tor");
        private static readonly string PastaTorData = Path.Combine(PastaTrabalhoVpn, "tor_data");
        private static readonly string PastaEngineOpenVpnLegado = Path.Combine(PastaProgramDataLegada, "openvpn");

        private static readonly string CaminhoConfigJson = Path.Combine(PastaTrabalhoVpn, $"{NomeTunel}.singbox.json");
        private static readonly string CaminhoLogSingBox = Path.Combine(PastaTrabalhoVpn, $"{NomeTunel}.singbox.log");
        private static readonly string CaminhoTorRc = Path.Combine(PastaTrabalhoVpn, "torrc");
        private static readonly string CaminhoBackupIpv6 = Path.Combine(PastaTrabalhoVpn, "ipv6_restore.txt");

        private static Process? _singBoxProcess;
        private static Process? _torProcess;
        private static readonly object _lockProcesso = new();
        private static WarpPerfil? _perfilWarpCache;
        private static bool _limpezaInicialExecutada = false;

        public static bool Conectado { get; private set; }
        public static string EndpointAtivo { get; private set; } = "--";

        public static IReadOnlyList<VpnPaisOption> ObterPaisesDisponiveis() => new List<VpnPaisOption>
        {
            new() { CodigoPais = "US", NomePais = "Estados Unidos", Regiao = "América do Norte" },
            new() { CodigoPais = "DE", NomePais = "Alemanha", Regiao = "Europa" },
            new() { CodigoPais = "GB", NomePais = "Reino Unido", Regiao = "Europa" },
            new() { CodigoPais = "NL", NomePais = "Holanda", Regiao = "Europa" },
            new() { CodigoPais = "FR", NomePais = "França", Regiao = "Europa" },
            new() { CodigoPais = "CA", NomePais = "Canadá", Regiao = "América do Norte" },
            new() { CodigoPais = "CH", NomePais = "Suíça", Regiao = "Europa" },
            new() { CodigoPais = "SE", NomePais = "Suécia", Regiao = "Europa" },
            new() { CodigoPais = "FI", NomePais = "Finlândia", Regiao = "Europa" },
            new() { CodigoPais = "JP", NomePais = "Japão", Regiao = "Ásia" },
            new() { CodigoPais = "SG", NomePais = "Singapura", Regiao = "Ásia" },
            new() { CodigoPais = "ES", NomePais = "Espanha", Regiao = "Europa" },
            new() { CodigoPais = "IT", NomePais = "Itália", Regiao = "Europa" },
            new() { CodigoPais = "PL", NomePais = "Polônia", Regiao = "Europa" },
            new() { CodigoPais = "RO", NomePais = "Romênia", Regiao = "Europa" },
            new() { CodigoPais = "AT", NomePais = "Áustria", Regiao = "Europa" },
            new() { CodigoPais = "AU", NomePais = "Austrália", Regiao = "Oceania" }
        };

        private sealed class WarpPerfil
        {
            public string PrivateKey { get; set; } = "";
            public string PeerPublicKey { get; set; } = "";
            public string AddressV4 { get; set; } = "172.16.0.2";
            public string AddressV6 { get; set; } = "";
            public string EndpointIp { get; set; } = "162.159.192.1";
            public int[] Reserved { get; set; } = { 0, 0, 0 };
        }

        private sealed class WireGuardPerfil
        {
            public string PrivateKey { get; set; } = "";
            public List<string> Addresses { get; set; } = new();
            public List<string> DnsServers { get; set; } = new();
            public int Mtu { get; set; } = 1280;
            public string PeerPublicKey { get; set; } = "";
            public string? PresharedKey { get; set; }
            public string EndpointHost { get; set; } = "";
            public int EndpointPort { get; set; } = 51820;
            public List<string> AllowedIps { get; set; } = new() { "0.0.0.0/0", "::/0" };
            public int Keepalive { get; set; } = 25;
            public int[]? Reserved { get; set; }
        }

        private static string ObterPastaTrabalho()
        {
            string dir = Path.Combine(Path.GetTempPath(), "PRONTO_VPN");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static bool EstaComoAdministrador()
        {
            try
            {
                using var id = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        // ============================================================
        // 0. REPARO AUTOMATICO DE RESIDUOS LEGADOS (OPENVPN / ROTAS / IPV6)
        // ============================================================
        public static async Task LimparResiduosLegadosSeNecessarioAsync()
        {
            if (Conectado || _limpezaInicialExecutada) return;
            _limpezaInicialExecutada = true;

            try
            {
                MatarOrfaosNaPastaTrabalho("openvpn");
                await RemoverAdaptadorOpenVpnLegadoAsync();
                await RemoverServicoWireGuardLegadoAsync();
                await LimparRotasOrfasOpenVpnAsync();
                await RestaurarIpv6SeEstiverDesativadoAsync();
            }
            catch { }
        }

        private static async Task RemoverAdaptadorOpenVpnLegadoAsync()
        {
            string? tapctl = LocalizarTapCtlLegado();
            if (!string.IsNullOrEmpty(tapctl))
            {
                var (_, listOut) = await ExecutarCmdAsync(tapctl, "list", 6000);
                if (listOut.Contains(NomeAdaptadorOpenVpnLegado, StringComparison.OrdinalIgnoreCase))
                    await ExecutarCmdAsync(tapctl, $"delete \"{NomeAdaptadorOpenVpnLegado}\"", 10000);
            }
        }

        private static string? LocalizarTapCtlLegado()
        {
            if (Directory.Exists(PastaEngineOpenVpnLegado))
            {
                string? achado = Directory.GetFiles(PastaEngineOpenVpnLegado, "tapctl.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrEmpty(achado)) return achado;
            }
            string progFiles = @"C:\Program Files\OpenVPN\bin\tapctl.exe";
            return File.Exists(progFiles) ? progFiles : null;
        }

        private static async Task LimparRotasOrfasOpenVpnAsync()
        {
            await ExecutarCmdAsync("route.exe", "delete 0.0.0.0 mask 128.0.0.0", 4000);
            await ExecutarCmdAsync("route.exe", "delete 128.0.0.0 mask 128.0.0.0", 4000);
        }

        private static async Task RestaurarIpv6SeEstiverDesativadoAsync()
        {
            try
            {
                string[] backups =
                {
                    CaminhoBackupIpv6,
                    Path.Combine(PastaProgramDataLegada, "ipv6_restore.txt")
                };

                bool restaurou = false;
                foreach (string arq in backups)
                {
                    if (!File.Exists(arq)) continue;
                    foreach (string linha in File.ReadAllLines(arq))
                    {
                        string nome = linha.Trim();
                        if (string.IsNullOrWhiteSpace(nome)) continue;
                        string escaped = nome.Replace("'", "''");
                        await ExecutarCmdAsync(
                            "powershell.exe",
                            $"-NoProfile -NonInteractive -Command \"Enable-NetAdapterBinding -Name '{escaped}' -ComponentID ms_tcpip6 -Confirm:$false -ErrorAction SilentlyContinue\"",
                            8000);
                        restaurou = true;
                    }
                    try { File.Delete(arq); } catch { }
                }

                if (restaurou)
                    await ExecutarCmdAsync("ipconfig.exe", "/flushdns", 5000);

                // Remove pasta openvpn legada para não deixar lixo no PC
                try
                {
                    if (Directory.Exists(PastaEngineOpenVpnLegado))
                        Directory.Delete(PastaEngineOpenVpnLegado, true);
                }
                catch { }
            }
            catch { }
        }

        // ============================================================
        // 1. GERADOR DE CHAVES WIREGUARD (CURVE25519 / X25519 PURO)
        // ============================================================
        private static readonly BigInteger P25519 = (BigInteger.One << 255) - 19;
        private static readonly BigInteger A24 = 121665;

        private static BigInteger ModP(BigInteger x)
        {
            BigInteger r = x % P25519;
            return r.Sign < 0 ? r + P25519 : r;
        }

        private static (string PrivadaBase64, string PublicaBase64) GerarParChavesWireGuard()
        {
            byte[] priv = RandomNumberGenerator.GetBytes(32);
            priv[0] &= 248;
            priv[31] &= 127;
            priv[31] |= 64;

            BigInteger x1 = 9;
            BigInteger x2 = 1;
            BigInteger z2 = 0;
            BigInteger x3 = x1;
            BigInteger z3 = 1;
            int swap = 0;

            for (int t = 254; t >= 0; t--)
            {
                int kt = (priv[t >> 3] >> (t & 7)) & 1;
                swap ^= kt;
                if (swap != 0)
                {
                    (x2, x3) = (x3, x2);
                    (z2, z3) = (z3, z2);
                }
                swap = kt;

                BigInteger a = ModP(x2 + z2);
                BigInteger aa = ModP(a * a);
                BigInteger b = ModP(x2 - z2);
                BigInteger bb = ModP(b * b);
                BigInteger e = ModP(aa - bb);
                BigInteger c = ModP(x3 + z3);
                BigInteger d = ModP(x3 - z3);
                BigInteger da = ModP(d * a);
                BigInteger cb = ModP(c * b);

                BigInteger daPlusCb = ModP(da + cb);
                BigInteger daMinusCb = ModP(da - cb);

                x3 = ModP(daPlusCb * daPlusCb);
                z3 = ModP(x1 * ModP(daMinusCb * daMinusCb));
                x2 = ModP(aa * bb);
                z2 = ModP(e * ModP(aa + ModP(A24 * e)));
            }

            if (swap != 0)
            {
                (x2, x3) = (x3, x2);
                (z2, z3) = (z3, z2);
            }

            BigInteger pubInt = ModP(x2 * BigInteger.ModPow(z2, P25519 - 2, P25519));
            byte[] pubRaw = pubInt.ToByteArray(isUnsigned: true, isBigEndian: false);
            byte[] pub = new byte[32];
            Array.Copy(pubRaw, 0, pub, 0, Math.Min(32, pubRaw.Length));

            return (Convert.ToBase64String(priv), Convert.ToBase64String(pub));
        }

        // ============================================================
        // 2. CONEXAO POR PAIS (TOR EXPERT BUNDLE + SING-BOX TUN)
        // ============================================================
        public static async Task ConectarPorPaisTorAsync(string codigoPais, Action<string> reportarStatus)
        {
            if (!EstaComoAdministrador())
                throw new Exception("Execute o PRONTO como Administrador para criar o túnel VPN (Wintun).");

            string codigo = (codigoPais ?? "").Trim().ToLowerInvariant();
            if (codigo.Length != 2)
                throw new Exception("Selecione um país válido antes de conectar.");

            await DesconectarAsync(null);
            await LimparResiduosLegadosSeNecessarioAsync();

            reportarStatus("Lendo IP atual antes de iniciar o túnel...");
            var antes = await ConsultarTraceConexaoAsync();
            string ipAntes = antes.Ip;

            string singBoxExe = await GarantirMotorSingBoxAsync(reportarStatus);
            var (torExe, geoIp, geoIp6) = await GarantirMotorTorAsync(reportarStatus);

            // 1. Inicia Tor com ExitNodes fixado no pais escolhido
            reportarStatus($"Iniciando rede Tor com saída em {codigo.ToUpperInvariant()}...");
            await IniciarTorEBootstrapAsync(torExe, geoIp, geoIp6, codigo, reportarStatus);

            // 2. Sobe sing-box TUN capturando 100% IPv4 + IPv6 + DNS via Tor (0% vazamento)
            reportarStatus($"Ativando túnel do sistema para {codigo.ToUpperInvariant()}...");
            string configTorJson = ConstruirSingBoxTorConfigJson();

            var (ok, detalhe) = await IniciarSingBoxComConfigEValidarAsync(
                singBoxExe, configTorJson, isWarp: false, isTor: true, ipAntes, tentativas: 5, reportarStatus);

            if (!ok)
            {
                await DesconectarAsync(null);
                throw new Exception(
                    $"Não foi possível validar a saída pelo país {codigo.ToUpperInvariant()}. " +
                    (string.IsNullOrWhiteSpace(detalhe) ? "Tente outro país ou tente novamente." : $"Detalhe: {detalhe}"));
            }

            Conectado = true;
            EndpointAtivo = $"Tor Exit ({codigo.ToUpperInvariant()})";
        }

        private static async Task<(string TorExe, string GeoIp, string GeoIp6)> GarantirMotorTorAsync(Action<string> reportarStatus)
        {
            Directory.CreateDirectory(PastaEngineTor);
            Directory.CreateDirectory(PastaTorData);

            // Reaproveita instalacao anterior em ProgramData se existir (evita re-download)
            string? torExe = LocalizarArquivoEmPasta(PastaEngineTor, "tor.exe")
                             ?? LocalizarArquivoEmPasta(Path.Combine(PastaProgramDataLegada, "tor"), "tor.exe");
            string? geoIp = LocalizarArquivoEmPasta(PastaEngineTor, "geoip")
                            ?? LocalizarArquivoEmPasta(Path.Combine(PastaProgramDataLegada, "tor"), "geoip");
            string? geoIp6 = LocalizarArquivoEmPasta(PastaEngineTor, "geoip6")
                             ?? LocalizarArquivoEmPasta(Path.Combine(PastaProgramDataLegada, "tor"), "geoip6");

            if (string.IsNullOrEmpty(torExe) || string.IsNullOrEmpty(geoIp) || string.IsNullOrEmpty(geoIp6))
            {
                string tarUrl = await DescobrirUrlTorExpertBundleAsync();
                string tarPath = Path.Combine(PastaTrabalhoVpn, "tor-expert-bundle.tar.gz");

                reportarStatus("Baixando Tor Expert Bundle oficial (primeira execução)...");
                using (var client = CriarHttpClientLimpo(180))
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) PRONTO-VPN/1.9");
                    byte[] dados = await client.GetByteArrayAsync(tarUrl);
                    await File.WriteAllBytesAsync(tarPath, dados);
                }

                reportarStatus("Extraindo motor Tor portátil...");
                var (tarCode, tarOut) = await ExecutarCmdAsync("tar.exe", $"-xzf \"{tarPath}\" -C \"{PastaEngineTor}\"", 60000);
                try { File.Delete(tarPath); } catch { }

                if (tarCode != 0)
                    throw new Exception($"Falha ao extrair Tor Expert Bundle: {tarOut.Trim()}");

                torExe = LocalizarArquivoEmPasta(PastaEngineTor, "tor.exe");
                geoIp = LocalizarArquivoEmPasta(PastaEngineTor, "geoip");
                geoIp6 = LocalizarArquivoEmPasta(PastaEngineTor, "geoip6");

                if (string.IsNullOrEmpty(torExe) || string.IsNullOrEmpty(geoIp) || string.IsNullOrEmpty(geoIp6))
                    throw new Exception("Arquivos do Tor Expert Bundle (tor.exe / geoip) não foram encontrados após extração.");
            }

            return (torExe, geoIp, geoIp6);
        }

        private static async Task<string> DescobrirUrlTorExpertBundleAsync()
        {
            string arch = Environment.Is64BitOperatingSystem ? "x86_64" : "i686";

            // 1. Pagina oficial de download do Tor Expert Bundle
            try
            {
                using var client = CriarHttpClientLimpo(20);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                string html = await client.GetStringAsync("https://www.torproject.org/download/tor/");

                var matchAbs = Regex.Match(
                    html,
                    $@"https://[^""'\s]+tor-expert-bundle-windows-{arch}-[^""'\s]+\.tar\.gz(?!"")",
                    RegexOptions.IgnoreCase);
                if (matchAbs.Success && !matchAbs.Value.EndsWith(".asc", StringComparison.OrdinalIgnoreCase))
                    return matchAbs.Value;

                var matchRel = Regex.Match(
                    html,
                    $@"/dist/torbrowser/[^""'\s]+tor-expert-bundle-windows-{arch}-[^""'\s]+\.tar\.gz",
                    RegexOptions.IgnoreCase);
                if (matchRel.Success && !matchRel.Value.EndsWith(".asc", StringComparison.OrdinalIgnoreCase))
                    return "https://www.torproject.org" + matchRel.Value;
            }
            catch { }

            // 2. Fallback: lista de versoes em archive.torproject.org
            try
            {
                using var client = CriarHttpClientLimpo(20);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                string html = await client.GetStringAsync("https://archive.torproject.org/tor-package-archive/torbrowser/");

                var versoes = Regex.Matches(html, @"href=""(\d+\.\d+(?:\.\d+)?)/""")
                    .Select(m => m.Groups[1].Value)
                    .Where(v => Version.TryParse(v, out _))
                    .OrderByDescending(v => Version.Parse(v))
                    .Take(5)
                    .ToList();

                foreach (string ver in versoes)
                {
                    string candidato = $"https://archive.torproject.org/tor-package-archive/torbrowser/{ver}/tor-expert-bundle-windows-{arch}-{ver}.tar.gz";
                    using var head = new HttpRequestMessage(HttpMethod.Head, candidato);
                    using var resp = await client.SendAsync(head);
                    if (resp.IsSuccessStatusCode)
                        return candidato;
                }
            }
            catch { }

            return $"https://archive.torproject.org/tor-package-archive/torbrowser/14.5.1/tor-expert-bundle-windows-{arch}-14.5.1.tar.gz";
        }

        private static string? LocalizarArquivoEmPasta(string pasta, string nomeExato)
        {
            if (!Directory.Exists(pasta)) return null;
            return Directory.GetFiles(pasta, nomeExato, SearchOption.AllDirectories)
                .FirstOrDefault(f => Path.GetFileName(f).Equals(nomeExato, StringComparison.OrdinalIgnoreCase));
        }

        private static async Task IniciarTorEBootstrapAsync(
            string torExe,
            string geoIp,
            string geoIp6,
            string codigoPaisLower,
            Action<string> reportarStatus)
        {
            Directory.CreateDirectory(PastaTorData);

            var sbRc = new StringBuilder();
            sbRc.AppendLine($"SocksPort 127.0.0.1:{PortaSocksTor}");
            sbRc.AppendLine($"DataDirectory \"{PastaTorData.Replace('\\', '/')}\"");
            sbRc.AppendLine($"GeoIPFile \"{geoIp.Replace('\\', '/')}\"");
            sbRc.AppendLine($"GeoIPv6File \"{geoIp6.Replace('\\', '/')}\"");
            sbRc.AppendLine($"ExitNodes {{{codigoPaisLower}}}");
            sbRc.AppendLine("StrictNodes 1");
            sbRc.AppendLine("AvoidDiskWrites 1");

            await File.WriteAllTextAsync(CaminhoTorRc, sbRc.ToString(), new UTF8Encoding(false));

            var psi = new ProcessStartInfo
            {
                FileName = torExe,
                Arguments = $"-f \"{CaminhoTorRc}\"",
                WorkingDirectory = Path.GetDirectoryName(torExe) ?? PastaEngineTor,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            var tcsPronto = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string ultimoAvisoTor = "";
            string ultimoErroTor = "";

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };

            void TratarLinhaTor(string? data)
            {
                if (string.IsNullOrWhiteSpace(data)) return;
                string linha = data.Trim();

                var mBoot = Regex.Match(linha, @"Bootstrapped\s+(\d+)%\s*\(([^)]+)\)", RegexOptions.IgnoreCase);
                if (mBoot.Success)
                {
                    string pct = mBoot.Groups[1].Value;
                    reportarStatus($"Conectando rede Tor ({codigoPaisLower.ToUpperInvariant()}) — {pct}%...");
                    if (pct == "100")
                        tcsPronto.TrySetResult(true);
                }
                else if (linha.Contains("[warn]", StringComparison.OrdinalIgnoreCase))
                {
                    ultimoAvisoTor = linha;
                }
                else if (linha.Contains("[err]", StringComparison.OrdinalIgnoreCase))
                {
                    ultimoErroTor = linha;
                }
            }

            proc.OutputDataReceived += (_, e) => TratarLinhaTor(e.Data);
            proc.ErrorDataReceived += (_, e) => TratarLinhaTor(e.Data);
            proc.Exited += (_, _) => tcsPronto.TrySetResult(false);

            if (!proc.Start())
                throw new Exception("Não foi possível iniciar o tor.exe.");

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            lock (_lockProcesso)
            {
                _torProcess = proc;
            }

            var timeout = Task.Delay(45000);
            var completed = await Task.WhenAny(tcsPronto.Task, timeout);

            if (completed != tcsPronto.Task || !tcsPronto.Task.Result)
            {
                EncerrarProcessosVpn();
                string detalhe = !string.IsNullOrWhiteSpace(ultimoAvisoTor)
                    ? ultimoAvisoTor
                    : ultimoErroTor;
                throw new Exception(
                    string.IsNullOrWhiteSpace(detalhe)
                        ? "Tempo esgotado ao conectar à rede Tor. Verifique sua conexão e tente novamente."
                        : $"Erro ao iniciar rede Tor: {detalhe}");
            }
        }

        private static string ConstruirSingBoxTorConfigJson()
        {
            var configObj = new Dictionary<string, object>
            {
                ["log"] = new Dictionary<string, object>
                {
                    ["level"] = "warn",
                    ["timestamp"] = true,
                    ["output"] = CaminhoLogSingBox
                },
                ["dns"] = new Dictionary<string, object>
                {
                    ["servers"] = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            ["tag"] = "tor-dns",
                            ["type"] = "https",
                            ["server"] = "1.1.1.1",
                            ["server_port"] = 443,
                            ["path"] = "/dns-query",
                            ["detour"] = "tor-out"
                        },
                        new Dictionary<string, object>
                        {
                            ["tag"] = "local-dns",
                            ["type"] = "udp",
                            ["server"] = "1.1.1.1"
                        }
                    },
                    ["final"] = "tor-dns",
                    ["strategy"] = "ipv4_only"
                },
                ["inbounds"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "tun",
                        ["tag"] = "tun-in",
                        ["interface_name"] = NomeTunel,
                        ["address"] = new[] { "172.19.0.1/30", "fdfe:dcba:9876::1/126" },
                        ["mtu"] = 1400,
                        ["auto_route"] = true,
                        ["strict_route"] = true,
                        ["stack"] = "gvisor"
                    }
                },
                ["outbounds"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "socks",
                        ["tag"] = "tor-out",
                        ["server"] = "127.0.0.1",
                        ["server_port"] = PortaSocksTor,
                        ["version"] = "5",
                        ["network"] = "tcp"
                    },
                    new Dictionary<string, object>
                    {
                        ["type"] = "direct",
                        ["tag"] = "direct"
                    }
                },
                ["route"] = new Dictionary<string, object>
                {
                    ["auto_detect_interface"] = true,
                    ["default_domain_resolver"] = "local-dns",
                    ["rules"] = new object[]
                    {
                        new Dictionary<string, object> { ["process_name"] = new[] { "tor.exe" }, ["outbound"] = "direct" },
                        new Dictionary<string, object> { ["action"] = "sniff" },
                        new Dictionary<string, object> { ["protocol"] = "dns", ["action"] = "hijack-dns" },
                        new Dictionary<string, object> { ["ip_is_private"] = true, ["outbound"] = "direct" },
                        new Dictionary<string, object> { ["network"] = "udp", ["action"] = "reject" }
                    },
                    ["final"] = "tor-out"
                }
            };

            return JsonSerializer.Serialize(configObj, new JsonSerializerOptions { WriteIndented = true });
        }

        // ============================================================
        // 3. REGISTRO CLOUDFLARE WARP COM CLIENT_ID (RESERVED BYTES)
        // ============================================================
        private static async Task<WarpPerfil> GerarPerfilWarpAsync(Action<string> reportarStatus, bool forcarNovoRegistro = false)
        {
            if (!forcarNovoRegistro && _perfilWarpCache != null)
                return _perfilWarpCache;

            reportarStatus("Gerando chaves Curve25519 e registrando dispositivo Cloudflare WARP...");

            var (privKey, pubKey) = GerarParChavesWireGuard();

            using var client = CriarHttpClientLimpo(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("okhttp/3.12.1");
            client.DefaultRequestHeaders.TryAddWithoutValidation("CF-Client-Version", "a-6.10-2158");

            var payload = new
            {
                key = pubKey,
                install_id = "",
                fcm_token = "",
                tos = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                model = "PC",
                serial_number = "",
                locale = "pt_BR",
                warp_enabled = true
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync("https://api.cloudflareclient.com/v0a2158/reg", content);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Cloudflare WARP recusou o registro (HTTP {(int)resp.StatusCode}).");

            using JsonDocument doc = JsonDocument.Parse(respText);
            JsonElement root = doc.RootElement;

            string deviceId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
            string token = root.TryGetProperty("token", out var tokEl) ? tokEl.GetString() ?? "" : "";
            bool warpEnabled = root.TryGetProperty("warp_enabled", out var weEl) && weEl.ValueKind == JsonValueKind.True;

            if (!warpEnabled && !string.IsNullOrWhiteSpace(deviceId) && !string.IsNullOrWhiteSpace(token))
            {
                try
                {
                    using var patchReq = new HttpRequestMessage(HttpMethod.Patch, $"https://api.cloudflareclient.com/v0a2158/reg/{deviceId}");
                    patchReq.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
                    patchReq.Content = new StringContent("{\"warp_enabled\":true}", Encoding.UTF8, "application/json");
                    using var _ = await client.SendAsync(patchReq);
                }
                catch { }
            }

            JsonElement config = root.GetProperty("config");
            JsonElement addresses = config.GetProperty("interface").GetProperty("addresses");

            string addrV4 = addresses.TryGetProperty("v4", out var v4Addr) && !string.IsNullOrWhiteSpace(v4Addr.GetString())
                ? v4Addr.GetString()!
                : "172.16.0.2";

            string addrV6 = addresses.TryGetProperty("v6", out var v6Addr)
                ? v6Addr.GetString() ?? ""
                : "";

            int[] reserved = { 0, 0, 0 };
            if (config.TryGetProperty("client_id", out var cidEl))
            {
                string? cidB64 = cidEl.GetString();
                if (!string.IsNullOrWhiteSpace(cidB64))
                {
                    try
                    {
                        byte[] raw = Convert.FromBase64String(cidB64);
                        if (raw.Length >= 3)
                            reserved = new[] { (int)raw[0], (int)raw[1], (int)raw[2] };
                    }
                    catch { }
                }
            }

            JsonElement peer = config.GetProperty("peers")[0];
            string peerPubKey = peer.GetProperty("public_key").GetString() ?? "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=";

            string endpointIp = "162.159.192.1";
            if (peer.TryGetProperty("endpoint", out JsonElement ep) && ep.TryGetProperty("v4", out JsonElement v4El))
            {
                string rawV4 = (v4El.GetString() ?? "").Trim();
                int idxColon = rawV4.LastIndexOf(':');
                string onlyIp = idxColon > 0 ? rawV4[..idxColon] : rawV4;
                if (IPAddress.TryParse(onlyIp, out _))
                    endpointIp = onlyIp;
            }

            _perfilWarpCache = new WarpPerfil
            {
                PrivateKey = privKey,
                PeerPublicKey = peerPubKey,
                AddressV4 = addrV4,
                AddressV6 = addrV6,
                EndpointIp = endpointIp,
                Reserved = reserved
            };

            return _perfilWarpCache;
        }

        // ============================================================
        // 4. MOTOR PORTATIL SING-BOX + WINTUN (UNIFICADO)
        // ============================================================
        private static async Task<string> GarantirMotorSingBoxAsync(Action<string> reportarStatus)
        {
            Directory.CreateDirectory(PastaEngineSingBox);

            string? singBoxExe = LocalizarSingBoxExe();
            if (string.IsNullOrEmpty(singBoxExe))
            {
                string arch = Environment.Is64BitOperatingSystem ? "amd64" : "386";
                string zipUrl = $"https://github.com/SagerNet/sing-box/releases/download/v{SingBoxVersao}/sing-box-{SingBoxVersao}-windows-{arch}.zip";
                string zipPath = Path.Combine(PastaTrabalhoVpn, $"sing-box-{SingBoxVersao}-{arch}.zip");

                reportarStatus($"Baixando motor VPN portátil sing-box v{SingBoxVersao} (primeira execução)...");
                using (var client = CriarHttpClientLimpo(120))
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("PRONTO-VPN/1.9");
                    byte[] dados = await client.GetByteArrayAsync(zipUrl);
                    await File.WriteAllBytesAsync(zipPath, dados);
                }

                reportarStatus("Extraindo motor sing-box...");
                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        e.Name.Equals("sing-box.exe", StringComparison.OrdinalIgnoreCase));
                    if (entry == null)
                        throw new Exception("sing-box.exe não encontrado dentro do pacote baixado.");

                    string destino = Path.Combine(PastaEngineSingBox, "sing-box.exe");
                    entry.ExtractToFile(destino, overwrite: true);
                    singBoxExe = destino;
                }

                try { File.Delete(zipPath); } catch { }
            }

            string pastaExe = Path.GetDirectoryName(singBoxExe) ?? PastaEngineSingBox;
            await GarantirWintunNaPastaAsync(pastaExe, reportarStatus);

            return singBoxExe;
        }

        private static async Task GarantirWintunNaPastaAsync(string pastaDestino, Action<string> reportarStatus)
        {
            string wintunPath = Path.Combine(pastaDestino, "wintun.dll");
            if (File.Exists(wintunPath)) return;

            string? wintunExistente = LocalizarWintunExistente();
            if (!string.IsNullOrEmpty(wintunExistente) && File.Exists(wintunExistente))
            {
                File.Copy(wintunExistente, wintunPath, overwrite: true);
                return;
            }

            string wintunArch = Environment.Is64BitOperatingSystem ? "amd64" : "x86";
            string wintunZipUrl = "https://www.wintun.net/builds/wintun-0.14.1.zip";
            string wintunZipPath = Path.Combine(PastaTrabalhoVpn, "wintun-0.14.1.zip");

            reportarStatus("Baixando driver de túnel Wintun oficial...");
            using (var client = CriarHttpClientLimpo(60))
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("PRONTO-VPN/1.9");
                byte[] dados = await client.GetByteArrayAsync(wintunZipUrl);
                await File.WriteAllBytesAsync(wintunZipPath, dados);
            }

            using (var archive = ZipFile.OpenRead(wintunZipPath))
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.FullName.EndsWith($"/{wintunArch}/wintun.dll", StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                    throw new Exception("wintun.dll não encontrado no pacote oficial.");

                entry.ExtractToFile(wintunPath, overwrite: true);
            }

            try { File.Delete(wintunZipPath); } catch { }
        }

        private static string? LocalizarSingBoxExe()
        {
            string[] candidatos =
            {
                Path.Combine(AppContext.BaseDirectory, "sing-box.exe"),
                Path.Combine(AppContext.BaseDirectory, "bin", "sing-box.exe"),
                Path.Combine(PastaEngineSingBox, "sing-box.exe"),
                Path.Combine(PastaProgramDataLegada, "singbox", "sing-box.exe")
            };

            return candidatos.FirstOrDefault(File.Exists);
        }

        private static string? LocalizarWintunExistente()
        {
            string[] candidatos =
            {
                Path.Combine(AppContext.BaseDirectory, "wintun.dll"),
                Path.Combine(AppContext.BaseDirectory, "bin", "wintun.dll"),
                Path.Combine(PastaEngineSingBox, "wintun.dll"),
                Path.Combine(PastaProgramDataLegada, "singbox", "wintun.dll")
            };

            return candidatos.FirstOrDefault(File.Exists);
        }

        // ============================================================
        // 5. CONSTRUCAO DO CONFIG.JSON WIREGUARD (WARP / .CONF)
        // ============================================================
        private static string ConstruirSingBoxWireGuardConfigJson(WireGuardPerfil perfil, string endpointIpResolvido)
        {
            var tunAddresses = new List<string> { "172.19.0.1/30", "fdfe:dcba:9876::1/126" };
            bool temIpv6 = perfil.Addresses.Any(a => a.Contains(':'));

            string dnsRemoto = perfil.DnsServers.FirstOrDefault(d => IPAddress.TryParse(d, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                               ?? "1.1.1.1";

            string cidrEndpoint = endpointIpResolvido.Contains(':')
                ? $"{endpointIpResolvido}/128"
                : $"{endpointIpResolvido}/32";

            var peerObj = new Dictionary<string, object>
            {
                ["address"] = endpointIpResolvido,
                ["port"] = perfil.EndpointPort,
                ["public_key"] = perfil.PeerPublicKey,
                ["allowed_ips"] = perfil.AllowedIps.Count > 0 ? perfil.AllowedIps : new List<string> { "0.0.0.0/0", "::/0" },
                ["persistent_keepalive_interval"] = perfil.Keepalive > 0 ? perfil.Keepalive : 25
            };

            if (!string.IsNullOrWhiteSpace(perfil.PresharedKey))
                peerObj["pre_shared_key"] = perfil.PresharedKey;

            if (perfil.Reserved != null && perfil.Reserved.Length == 3)
                peerObj["reserved"] = perfil.Reserved;

            var dnsObj = new Dictionary<string, object>
            {
                ["servers"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["tag"] = "vpn-dns",
                        ["type"] = "udp",
                        ["server"] = dnsRemoto,
                        ["detour"] = "wg-ep"
                    },
                    new Dictionary<string, object>
                    {
                        ["tag"] = "local-dns",
                        ["type"] = "udp",
                        ["server"] = "1.1.1.1"
                    }
                },
                ["final"] = "vpn-dns"
            };

            // Se o perfil .conf for somente IPv4, evita vazamento/timeout de IPv6
            if (!temIpv6)
                dnsObj["strategy"] = "ipv4_only";

            var configObj = new Dictionary<string, object>
            {
                ["log"] = new Dictionary<string, object>
                {
                    ["level"] = "warn",
                    ["timestamp"] = true,
                    ["output"] = CaminhoLogSingBox
                },
                ["dns"] = dnsObj,
                ["inbounds"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "tun",
                        ["tag"] = "tun-in",
                        ["interface_name"] = NomeTunel,
                        ["address"] = tunAddresses,
                        ["mtu"] = perfil.Mtu > 0 ? perfil.Mtu : 1280,
                        ["auto_route"] = true,
                        ["strict_route"] = true,
                        ["stack"] = "gvisor"
                    }
                },
                ["endpoints"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "wireguard",
                        ["tag"] = "wg-ep",
                        ["system"] = false,
                        ["mtu"] = perfil.Mtu > 0 ? perfil.Mtu : 1280,
                        ["address"] = perfil.Addresses,
                        ["private_key"] = perfil.PrivateKey,
                        ["peers"] = new object[] { peerObj }
                    }
                },
                ["outbounds"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["type"] = "direct",
                        ["tag"] = "direct"
                    }
                },
                ["route"] = new Dictionary<string, object>
                {
                    ["auto_detect_interface"] = true,
                    ["default_domain_resolver"] = "local-dns",
                    ["rules"] = new object[]
                    {
                        new Dictionary<string, object> { ["action"] = "sniff" },
                        new Dictionary<string, object> { ["protocol"] = "dns", ["action"] = "hijack-dns" },
                        new Dictionary<string, object> { ["ip_cidr"] = new[] { cidrEndpoint }, ["outbound"] = "direct" },
                        new Dictionary<string, object> { ["ip_is_private"] = true, ["outbound"] = "direct" }
                    },
                    ["final"] = "wg-ep"
                }
            };

            return JsonSerializer.Serialize(configObj, new JsonSerializerOptions { WriteIndented = true });
        }

        // ============================================================
        // 6. PARSER DE ARQUIVO WIREGUARD (.CONF)
        // ============================================================
        private static WireGuardPerfil ParsearArquivoConf(string conteudo)
        {
            var perfil = new WireGuardPerfil();
            string secao = "";

            foreach (string linhaRaw in conteudo.Split('\n'))
            {
                string linha = linhaRaw.Trim();
                if (string.IsNullOrEmpty(linha))
                    continue;

                if (linha.StartsWith("#") || linha.StartsWith(";"))
                {
                    string semHash = linha.TrimStart('#', ';', ' ');
                    if (semHash.StartsWith("Reserved", StringComparison.OrdinalIgnoreCase) && semHash.Contains('='))
                        perfil.Reserved = ParsearReserved(semHash.Split('=', 2)[1].Trim());
                    continue;
                }

                if (linha.StartsWith("[") && linha.EndsWith("]"))
                {
                    secao = linha.ToUpperInvariant();
                    continue;
                }

                int idxEq = linha.IndexOf('=');
                if (idxEq <= 0) continue;

                string chave = linha[..idxEq].Trim();
                string valor = linha[(idxEq + 1)..].Trim();

                if (secao == "[INTERFACE]")
                {
                    if (chave.Equals("PrivateKey", StringComparison.OrdinalIgnoreCase))
                        perfil.PrivateKey = valor;
                    else if (chave.Equals("Address", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (string item in valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                            perfil.Addresses.Add(item.Contains('/') ? item : (item.Contains(':') ? $"{item}/128" : $"{item}/32"));
                    }
                    else if (chave.Equals("DNS", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (string item in valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                            perfil.DnsServers.Add(item);
                    }
                    else if (chave.Equals("MTU", StringComparison.OrdinalIgnoreCase) && int.TryParse(valor, out int mtu) && mtu >= 1200 && mtu <= 1500)
                        perfil.Mtu = mtu;
                    else if (chave.Equals("Reserved", StringComparison.OrdinalIgnoreCase))
                        perfil.Reserved = ParsearReserved(valor);
                }
                else if (secao == "[PEER]")
                {
                    if (chave.Equals("PublicKey", StringComparison.OrdinalIgnoreCase))
                        perfil.PeerPublicKey = valor;
                    else if (chave.Equals("PresharedKey", StringComparison.OrdinalIgnoreCase))
                        perfil.PresharedKey = valor;
                    else if (chave.Equals("AllowedIPs", StringComparison.OrdinalIgnoreCase))
                    {
                        var ips = valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                        if (ips.Count > 0) perfil.AllowedIps = ips;
                    }
                    else if (chave.Equals("PersistentKeepalive", StringComparison.OrdinalIgnoreCase) && int.TryParse(valor, out int ka))
                        perfil.Keepalive = ka;
                    else if (chave.Equals("Reserved", StringComparison.OrdinalIgnoreCase))
                        perfil.Reserved = ParsearReserved(valor);
                    else if (chave.Equals("Endpoint", StringComparison.OrdinalIgnoreCase))
                    {
                        if (valor.StartsWith("["))
                        {
                            int close = valor.IndexOf(']');
                            if (close > 1)
                            {
                                perfil.EndpointHost = valor[1..close];
                                if (close + 2 < valor.Length && valor[close + 1] == ':' && int.TryParse(valor[(close + 2)..], out int p6))
                                    perfil.EndpointPort = p6;
                            }
                        }
                        else
                        {
                            int lastColon = valor.LastIndexOf(':');
                            if (lastColon > 0)
                            {
                                perfil.EndpointHost = valor[..lastColon].Trim();
                                if (int.TryParse(valor[(lastColon + 1)..].Trim(), out int p4))
                                    perfil.EndpointPort = p4;
                            }
                            else
                            {
                                perfil.EndpointHost = valor;
                            }
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(perfil.PrivateKey) ||
                string.IsNullOrWhiteSpace(perfil.PeerPublicKey) ||
                string.IsNullOrWhiteSpace(perfil.EndpointHost) ||
                perfil.Addresses.Count == 0)
            {
                throw new Exception("O arquivo .conf está incompleto (verifique PrivateKey, Address, PublicKey e Endpoint).");
            }

            return perfil;
        }

        private static int[]? ParsearReserved(string valor)
        {
            string limpo = valor.Trim().Trim('[', ']');
            if (string.IsNullOrWhiteSpace(limpo)) return null;

            string[] partes = limpo.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (partes.Length == 3 &&
                int.TryParse(partes[0], out int b0) &&
                int.TryParse(partes[1], out int b1) &&
                int.TryParse(partes[2], out int b2))
            {
                return new[] { b0 & 0xFF, b1 & 0xFF, b2 & 0xFF };
            }

            try
            {
                byte[] raw = Convert.FromBase64String(limpo);
                if (raw.Length >= 3)
                    return new[] { (int)raw[0], (int)raw[1], (int)raw[2] };
            }
            catch { }

            return null;
        }

        public static (bool Valido, string Endpoint, string Endereco) LerResumoConf(string caminhoArquivo)
        {
            try
            {
                string[] linhas = File.ReadAllLines(caminhoArquivo);
                bool temInterface = false, temPeer = false;
                string endpoint = "--", endereco = "--";

                foreach (string linhaRaw in linhas)
                {
                    string l = linhaRaw.Trim();
                    if (l.Equals("[Interface]", StringComparison.OrdinalIgnoreCase)) temInterface = true;
                    else if (l.Equals("[Peer]", StringComparison.OrdinalIgnoreCase)) temPeer = true;
                    else if (l.StartsWith("Endpoint", StringComparison.OrdinalIgnoreCase) && l.Contains('='))
                        endpoint = l.Split('=', 2)[1].Trim();
                    else if (l.StartsWith("Address", StringComparison.OrdinalIgnoreCase) && l.Contains('='))
                        endereco = l.Split('=', 2)[1].Trim();
                }

                return (temInterface && temPeer, endpoint, endereco);
            }
            catch
            {
                return (false, "--", "--");
            }
        }

        // ============================================================
        // 7. CONECTAR CLOUDFLARE WARP E ARQUIVO .CONF (SING-BOX)
        // ============================================================
        public static async Task ConectarWarpAsync(Action<string> reportarStatus)
        {
            if (!EstaComoAdministrador())
                throw new Exception("Execute o PRONTO como Administrador para criar o túnel VPN (Wintun).");

            await DesconectarAsync(null);
            await LimparResiduosLegadosSeNecessarioAsync();

            reportarStatus("Lendo IP atual antes de iniciar o túnel...");
            var antes = await ConsultarTraceConexaoAsync();
            string ipAntes = antes.Ip;

            string singBoxExe = await GarantirMotorSingBoxAsync(reportarStatus);
            WarpPerfil warp = await GerarPerfilWarpAsync(reportarStatus);

            var candidatos = new List<(string Ip, int Porta)>
            {
                (warp.EndpointIp, 2408),
                (warp.EndpointIp, 500),
                ("162.159.193.1", 2408),
                ("162.159.193.1", 1701),
                ("162.159.192.1", 4500),
                ("162.159.195.1", 2408)
            }
            .Distinct()
            .ToList();

            string ultimoErro = "";
            foreach (var (ip, porta) in candidatos)
            {
                string endpointTexto = $"{ip}:{porta}";
                reportarStatus($"Conectando Cloudflare WARP via {endpointTexto}...");

                var wg = new WireGuardPerfil
                {
                    PrivateKey = warp.PrivateKey,
                    PeerPublicKey = warp.PeerPublicKey,
                    Addresses = string.IsNullOrWhiteSpace(warp.AddressV6)
                        ? new List<string> { $"{warp.AddressV4}/32" }
                        : new List<string> { $"{warp.AddressV4}/32", $"{warp.AddressV6}/128" },
                    DnsServers = new List<string> { "1.1.1.1" },
                    Mtu = 1280,
                    EndpointHost = ip,
                    EndpointPort = porta,
                    AllowedIps = new List<string> { "0.0.0.0/0", "::/0" },
                    Keepalive = 25,
                    Reserved = warp.Reserved
                };

                string json = ConstruirSingBoxWireGuardConfigJson(wg, ip);
                var (ok, detalhe) = await IniciarSingBoxComConfigEValidarAsync(
                    singBoxExe, json, isWarp: true, isTor: false, ipAntes, tentativas: 3, reportarStatus);

                if (ok)
                {
                    Conectado = true;
                    EndpointAtivo = endpointTexto;
                    return;
                }

                ultimoErro = detalhe;
                await DesconectarAsync(null);
            }

            _perfilWarpCache = null;

            throw new Exception(
                $"Não foi possível fechar túnel Cloudflare WARP em nenhuma porta (2408/500/1701/4500). " +
                (string.IsNullOrWhiteSpace(ultimoErro) ? "" : $"Detalhe: {ultimoErro}"));
        }

        public static async Task ConectarArquivoConfAsync(string caminhoArquivo, Action<string> reportarStatus)
        {
            if (!EstaComoAdministrador())
                throw new Exception("Execute o PRONTO como Administrador para criar o túnel VPN (Wintun).");

            if (!File.Exists(caminhoArquivo))
                throw new FileNotFoundException("Arquivo .conf não encontrado.");

            string conteudo = await File.ReadAllTextAsync(caminhoArquivo, Encoding.UTF8);
            if (!conteudo.Contains("[Interface]", StringComparison.OrdinalIgnoreCase) ||
                !conteudo.Contains("[Peer]", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("O arquivo selecionado não é um perfil WireGuard (.conf) válido.");
            }

            WireGuardPerfil perfil = ParsearArquivoConf(conteudo);

            await DesconectarAsync(null);
            await LimparResiduosLegadosSeNecessarioAsync();

            reportarStatus("Lendo IP atual antes de iniciar o túnel...");
            var antes = await ConsultarTraceConexaoAsync();
            string ipAntes = antes.Ip;

            string singBoxExe = await GarantirMotorSingBoxAsync(reportarStatus);

            string endpointIp = await ResolverEndpointIpAsync(perfil.EndpointHost);
            string endpointTexto = $"{perfil.EndpointHost}:{perfil.EndpointPort}";

            reportarStatus($"Subindo túnel WireGuard para {endpointTexto}...");
            string json = ConstruirSingBoxWireGuardConfigJson(perfil, endpointIp);
            var (ok, detalhe) = await IniciarSingBoxComConfigEValidarAsync(
                singBoxExe, json, isWarp: false, isTor: false, ipAntes, tentativas: 5, reportarStatus);

            if (!ok)
            {
                await DesconectarAsync(null);
                throw new Exception(
                    $"O túnel não concluiu o handshake para {endpointTexto}. " +
                    (string.IsNullOrWhiteSpace(detalhe)
                        ? "Verifique se o perfil .conf está ativo e se a porta UDP não está bloqueada."
                        : $"Detalhe: {detalhe}"));
            }

            Conectado = true;
            EndpointAtivo = endpointTexto;
        }

        private static async Task<string> ResolverEndpointIpAsync(string host)
        {
            if (IPAddress.TryParse(host, out _))
                return host;

            var enderecos = await Dns.GetHostAddressesAsync(host);
            var ipv4 = enderecos.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ipv4 != null) return ipv4.ToString();

            var qualquer = enderecos.FirstOrDefault();
            if (qualquer != null) return qualquer.ToString();

            throw new Exception($"Não foi possível resolver o endereço do servidor VPN ({host}).");
        }

        private static async Task<(bool Sucesso, string Detalhe)> IniciarSingBoxComConfigEValidarAsync(
            string singBoxExe,
            string jsonConfig,
            bool isWarp,
            bool isTor,
            string ipAntes,
            int tentativas,
            Action<string> reportarStatus)
        {
            Directory.CreateDirectory(PastaTrabalhoVpn);
            try { if (File.Exists(CaminhoLogSingBox)) File.Delete(CaminhoLogSingBox); } catch { }

            await File.WriteAllTextAsync(CaminhoConfigJson, jsonConfig, new UTF8Encoding(false));

            var (checkCode, checkOut) = await ExecutarCmdAsync(singBoxExe, $"check -c \"{CaminhoConfigJson}\"", 10000);
            if (checkCode != 0)
                return (false, $"Configuração rejeitada pelo sing-box: {checkOut.Trim()}");

            var psi = new ProcessStartInfo
            {
                FileName = singBoxExe,
                Arguments = $"run -c \"{CaminhoConfigJson}\"",
                WorkingDirectory = Path.GetDirectoryName(singBoxExe) ?? PastaEngineSingBox,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            var sbErro = new StringBuilder();
            var proc = new Process { StartInfo = psi };
            proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) sbErro.AppendLine(e.Data); };
            proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) sbErro.AppendLine(e.Data); };

            if (!proc.Start())
                return (false, "Não foi possível iniciar o processo sing-box.exe.");

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            lock (_lockProcesso)
            {
                _singBoxProcess = proc;
            }

            await ExecutarCmdAsync("ipconfig.exe", "/flushdns", 4000);

            for (int i = 1; i <= tentativas; i++)
            {
                await Task.Delay(i == 1 ? 2000 : (isTor ? 2200 : 1600));

                if (proc.HasExited)
                {
                    string log = LerUltimoLogSingBox(sbErro.ToString());
                    return (false, string.IsNullOrWhiteSpace(log) ? $"sing-box encerrou (código {proc.ExitCode})." : log);
                }

                reportarStatus($"Validando novo IP de saída ({i}/{tentativas})...");

                if (isTor)
                {
                    var geo = await ConsultarGeoIpRapidoAsync(timeoutSegundos: 7);
                    bool mudou = !string.IsNullOrWhiteSpace(geo.Ip) &&
                                 geo.Ip != "--" &&
                                 !string.Equals(geo.Ip, ipAntes, StringComparison.OrdinalIgnoreCase);
                    if (mudou) return (true, "");
                }

                var trace = await ConsultarTraceRapidoAsync(timeoutSegundos: isTor ? 6 : 3);
                bool ipMudou = !string.IsNullOrWhiteSpace(trace.Ip) &&
                               trace.Ip != "--" &&
                               !string.Equals(trace.Ip, ipAntes, StringComparison.OrdinalIgnoreCase);

                if (isWarp ? (trace.WarpAtivo || ipMudou) : ipMudou)
                    return (true, "");
            }

            string logFinal = LerUltimoLogSingBox(sbErro.ToString());
            return (false, string.IsNullOrWhiteSpace(logFinal) ? "túnel não confirmou troca de IP de saída" : logFinal);
        }

        private static string LerUltimoLogSingBox(string stderrCapturado)
        {
            try
            {
                if (File.Exists(CaminhoLogSingBox))
                {
                    string[] linhas = File.ReadAllLines(CaminhoLogSingBox);
                    string? ultima = linhas.LastOrDefault(l => !string.IsNullOrWhiteSpace(l));
                    if (!string.IsNullOrWhiteSpace(ultima))
                        return ultima.Trim();
                }
            }
            catch { }

            string limpo = stderrCapturado.Trim();
            if (limpo.Length > 220)
                limpo = limpo[^220..];
            return limpo;
        }

        // ============================================================
        // 8. DESCONEXAO LIMPA (SEM ADAPTADORES NEM ROTAS ORFAS)
        // ============================================================
        public static async Task DesconectarAsync(Action<string>? reportarStatus = null)
        {
            reportarStatus?.Invoke("Encerrando túnel VPN e restaurando rede...");

            EncerrarProcessosVpn();
            await RemoverAdaptadorOpenVpnLegadoAsync();
            await RemoverServicoWireGuardLegadoAsync();
            await LimparRotasOrfasOpenVpnAsync();
            await RestaurarIpv6SeEstiverDesativadoAsync();
            await ExecutarCmdAsync("ipconfig.exe", "/flushdns", 4000);
            await Task.Delay(350);

            LimparArquivosTemporarios();
            Conectado = false;
            EndpointAtivo = "--";
        }

        public static void DesconectarELimparSincrono()
        {
            EncerrarProcessosVpn();
            RemoverServicoWireGuardLegadoSincrono();

            Conectado = false;
            EndpointAtivo = "--";
            LimparArquivosTemporarios();
        }

        private static void LimparArquivosTemporarios()
        {
            foreach (string arq in new[] { CaminhoConfigJson, CaminhoTorRc })
            {
                try { if (File.Exists(arq)) File.Delete(arq); } catch { }
            }
        }

        private static void EncerrarProcessosVpn()
        {
            Process? sbProc;
            Process? torProc;
            lock (_lockProcesso)
            {
                sbProc = _singBoxProcess;
                _singBoxProcess = null;
                torProc = _torProcess;
                _torProcess = null;
            }

            MatarProcessoSeguro(sbProc);
            MatarProcessoSeguro(torProc);

            MatarOrfaosNaPastaTrabalho("sing-box");
            MatarOrfaosNaPastaTrabalho("tor");
            MatarOrfaosNaPastaTrabalho("openvpn");
        }

        private static void MatarProcessoSeguro(Process? proc)
        {
            if (proc == null) return;
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(3000);
                }
            }
            catch { }
            finally
            {
                try { proc.Dispose(); } catch { }
            }
        }

        private static void MatarOrfaosNaPastaTrabalho(string nomeProcesso)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(nomeProcesso))
                {
                    try
                    {
                        string? path = p.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path) &&
                            (path.StartsWith(PastaTrabalhoVpn, StringComparison.OrdinalIgnoreCase) ||
                             path.StartsWith(PastaProgramDataLegada, StringComparison.OrdinalIgnoreCase)))
                        {
                            p.Kill(entireProcessTree: true);
                            p.WaitForExit(2000);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }

        private static bool ServicoWireGuardLegadoExiste()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    $@"SYSTEM\CurrentControlSet\Services\WireGuardTunnel${NomeTunel}");
                return key != null && key.GetValue("DeleteFlag") == null;
            }
            catch
            {
                return false;
            }
        }

        private static async Task RemoverServicoWireGuardLegadoAsync()
        {
            if (!ServicoWireGuardLegadoExiste()) return;

            string? wgExe = LocalizarWireGuardLegado();
            if (!string.IsNullOrEmpty(wgExe))
                await ExecutarCmdAsync(wgExe, $"/uninstalltunnelservice {NomeTunel}", 10000);
            else
                await ExecutarCmdAsync("sc.exe", $"delete WireGuardTunnel${NomeTunel}", 5000);
        }

        private static void RemoverServicoWireGuardLegadoSincrono()
        {
            if (!ServicoWireGuardLegadoExiste()) return;

            try
            {
                string? wgExe = LocalizarWireGuardLegado();
                string exe = !string.IsNullOrEmpty(wgExe) ? wgExe : "sc.exe";
                string args = !string.IsNullOrEmpty(wgExe)
                    ? $"/uninstalltunnelservice {NomeTunel}"
                    : $"delete WireGuardTunnel${NomeTunel}";

                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                p?.WaitForExit(5000);
            }
            catch { }
        }

        private static string? LocalizarWireGuardLegado()
        {
            string pastaEngine = Path.Combine(PastaTrabalhoVpn, "engine");
            if (Directory.Exists(pastaEngine))
            {
                string? achado = Directory.GetFiles(pastaEngine, "wireguard.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (!string.IsNullOrEmpty(achado)) return achado;
            }
            return null;
        }

        // ============================================================
        // 9. TELEMETRIA DE IP / CLOUDFLARE TRACE + GEOLOCALIZACAO
        // ============================================================
        private static async Task<VpnStatusInfo> ConsultarTraceRapidoAsync(int timeoutSegundos = 4)
        {
            var info = new VpnStatusInfo();
            try
            {
                using var client = CriarHttpClientLimpo(timeoutSegundos);
                string trace = await client.GetStringAsync("https://1.1.1.1/cdn-cgi/trace");
                foreach (string linha in trace.Split('\n'))
                {
                    if (linha.StartsWith("ip=")) info.Ip = linha[3..].Trim();
                    else if (linha.StartsWith("colo=")) info.Colo = linha[5..].Trim();
                    else if (linha.StartsWith("warp="))
                    {
                        string val = linha[5..].Trim();
                        info.WarpAtivo = val.Equals("on", StringComparison.OrdinalIgnoreCase) ||
                                         val.Equals("plus", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { }
            return info;
        }

        private static async Task<VpnStatusInfo> ConsultarGeoIpRapidoAsync(int timeoutSegundos = 5)
        {
            var info = new VpnStatusInfo();
            try
            {
                using var client = CriarHttpClientLimpo(timeoutSegundos);
                string json = await client.GetStringAsync("http://ip-api.com/json/?fields=status,country,regionName,city,isp,query");
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("status", out var st) && st.GetString() == "success")
                {
                    info.Ip = root.TryGetProperty("query", out var q) ? q.GetString() ?? "--" : "--";
                    info.Cidade = root.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
                    info.Regiao = root.TryGetProperty("regionName", out var r) ? r.GetString() ?? "" : "";
                    info.Pais = root.TryGetProperty("country", out var p) ? p.GetString() ?? "" : "";
                    info.Provedor = root.TryGetProperty("isp", out var isp) ? isp.GetString() ?? "" : "";
                }
            }
            catch { }
            return info;
        }

        public static async Task<VpnStatusInfo> ConsultarTraceConexaoAsync()
        {
            int timeout = Conectado ? 7 : 4;
            var traceTask = ConsultarTraceRapidoAsync(timeout);
            var geoTask = ConsultarGeoIpRapidoAsync(timeout);
            await Task.WhenAll(traceTask, geoTask);

            var info = traceTask.Result;
            var geo = geoTask.Result;

            if (string.IsNullOrEmpty(info.Ip) || info.Ip == "--")
                info.Ip = geo.Ip;

            info.Cidade = geo.Cidade;
            info.Regiao = geo.Regiao;
            info.Pais = geo.Pais;
            info.Provedor = geo.Provedor;

            return info;
        }

        private static HttpClient CriarHttpClientLimpo(int timeoutSegundos)
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.Zero,
                ConnectTimeout = TimeSpan.FromSeconds(timeoutSegundos)
            };
            var client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = TimeSpan.FromSeconds(timeoutSegundos)
            };
            client.DefaultRequestHeaders.ConnectionClose = true;
            return client;
        }

        private static Task<(int ExitCode, string Output)> ExecutarCmdAsync(string arquivo, string argumentos, int timeoutMs)
        {
            return Task.Run(() =>
            {
                try
                {
                    using var p = Process.Start(new ProcessStartInfo
                    {
                        FileName = arquivo,
                        Arguments = argumentos,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    });
                    if (p == null) return (-1, "Não foi possível iniciar o processo.");
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    return (p.ExitCode, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
                }
                catch (Exception ex)
                {
                    return (-1, ex.Message);
                }
            });
        }
    }
}
