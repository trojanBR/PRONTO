using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace program1_0
{
    public sealed record EstadoLicencaLocal(
        bool Permitido,
        bool RevogadoRemoto,
        string MotivoBloqueio,
        string KeyHash,
        string Dono);

    public sealed record RespostaTelemetria(
        bool Conectado,
        bool Permitido,
        bool Bloqueado,
        string Motivo,
        string Dono);

    public static class LicenseTelemetryService
    {
        private const string EndpointTelemetria = "https://yxamtchjpaserypucjhx.supabase.co/functions/v1/pronto-telemetry";
        private const string SupabasePublishableKey = "sb_publishable_q4ImlBAKxVYQ7xQlT6DXuw_gu7oIHOY";
        private const string SegredoAssinaturaLocal = "PRONTO-V2-HWID-BOUND-HMAC-2026-TROJANBR";

        private static readonly HttpClient _http = new(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(5)
        })
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        private static string? _machineIdCache;

        private static string PastaDadosPronto
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PRONTO");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string CaminhoLicencaLocal => Path.Combine(PastaDadosPronto, "pronto.lic");

        public static string GerarHashSha256(string texto)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto.Trim()));
            return Convert.ToHexString(bytes);
        }

        /// <summary>
        /// Gera um ID único e estável vinculado ao hardware + instalação do Windows.
        /// Clonar o HD ou copiar pronto.lic para outra máquina gera outro ID e exige nova ativação.
        /// </summary>
        public static string ObterMachineId()
        {
            if (!string.IsNullOrEmpty(_machineIdCache))
                return _machineIdCache;

            var sb = new StringBuilder();
            try
            {
                using var rkCrypto = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", false);
                sb.Append(rkCrypto?.GetValue("MachineGuid")?.ToString()?.Trim() ?? "");
            }
            catch { }

            sb.Append('|');

            try
            {
                using var rkBios = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    .OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS", false);
                sb.Append(rkBios?.GetValue("BaseBoardManufacturer")?.ToString()?.Trim() ?? "");
                sb.Append('|');
                sb.Append(rkBios?.GetValue("BaseBoardProduct")?.ToString()?.Trim() ?? "");
                sb.Append('|');
                sb.Append(rkBios?.GetValue("SystemProductName")?.ToString()?.Trim() ?? "");
            }
            catch { }

            sb.Append('|');
            sb.Append(Environment.MachineName);

            _machineIdCache = GerarHashSha256(sb.ToString());
            return _machineIdCache;
        }

        private static string AssinarPayloadLocal(string payload)
        {
            string hwid = ObterMachineId();
            byte[] key = Encoding.UTF8.GetBytes($"{SegredoAssinaturaLocal}:{hwid}");
            using var hmac = new HMACSHA256(key);
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }

        public static void SalvarLicencaAtivaLocal(string keyHash, string dono)
        {
            try
            {
                string donoLimpo = (dono ?? "Técnico").Replace("|", " ").Trim();
                string payload = $"V2|ACTIVE|{keyHash.ToUpperInvariant()}|{donoLimpo}|";
                string sig = AssinarPayloadLocal(payload);
                File.WriteAllText(CaminhoLicencaLocal, $"{payload}|{sig}", Encoding.UTF8);
            }
            catch { }
        }

        public static void GravarRevogacaoLocal(string keyHash, string motivo)
        {
            try
            {
                string motLimpo = string.IsNullOrWhiteSpace(motivo)
                    ? "Acesso bloqueado pelo administrador."
                    : motivo.Replace("|", " ").Replace("\r", " ").Replace("\n", " ").Trim();
                string payload = $"V2|REVOKED|{keyHash.ToUpperInvariant()}||{motLimpo}";
                string sig = AssinarPayloadLocal(payload);
                File.WriteAllText(CaminhoLicencaLocal, $"{payload}|{sig}", Encoding.UTF8);
            }
            catch { }
        }

        public static EstadoLicencaLocal VerificarLicencaLocal()
        {
            try
            {
                if (!File.Exists(CaminhoLicencaLocal))
                    return new EstadoLicencaLocal(false, false, "", "", "");

                string conteudo = File.ReadAllText(CaminhoLicencaLocal, Encoding.UTF8).Trim();
                string[] partes = conteudo.Split('|');
                if (partes.Length != 6 || partes[0] != "V2")
                    return new EstadoLicencaLocal(false, false, "", "", "");

                string payload = string.Join('|', partes[0], partes[1], partes[2], partes[3], partes[4]);
                string assinaturaEsperada = AssinarPayloadLocal(payload);
                if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(assinaturaEsperada),
                    Encoding.UTF8.GetBytes(partes[5])))
                {
                    // Arquivo copiado de outro PC ou adulterado
                    return new EstadoLicencaLocal(false, false, "", "", "");
                }

                string status = partes[1];
                string keyHash = partes[2];
                string dono = partes[3];
                string motivo = partes[4];

                if (status == "REVOKED")
                    return new EstadoLicencaLocal(false, true, string.IsNullOrWhiteSpace(motivo) ? "Acesso suspenso pelo administrador." : motivo, keyHash, dono);

                if (status == "ACTIVE" && !string.IsNullOrWhiteSpace(keyHash))
                    return new EstadoLicencaLocal(true, false, "", keyHash, dono);
            }
            catch { }

            return new EstadoLicencaLocal(false, false, "", "", "");
        }

        public static async Task<RespostaTelemetria> AtivarOnlineAsync(string senhaDigitada, string appVersion, CancellationToken ct = default)
        {
            string keyHash = GerarHashSha256(senhaDigitada);
            var resp = await EnviarComandoAsync("activate", keyHash, appVersion, ct);

            if (resp.Conectado && resp.Permitido && !resp.Bloqueado)
                SalvarLicencaAtivaLocal(keyHash, resp.Dono);
            else if (resp.Conectado && resp.Bloqueado)
                GravarRevogacaoLocal(keyHash, resp.Motivo);

            return resp;
        }

        public static async Task<RespostaTelemetria> EnviarHeartbeatAsync(string keyHash, string appVersion, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(keyHash))
                return new RespostaTelemetria(false, false, false, "", "");

            var resp = await EnviarComandoAsync("heartbeat", keyHash, appVersion, ct);

            if (resp.Conectado && resp.Bloqueado)
                GravarRevogacaoLocal(keyHash, resp.Motivo);
            else if (resp.Conectado && resp.Permitido)
                SalvarLicencaAtivaLocal(keyHash, resp.Dono);

            return resp;
        }

        public static async Task NotificarSaidaAsync(string keyHash, string appVersion)
        {
            if (string.IsNullOrWhiteSpace(keyHash)) return;
            try
            {
                using var cts = new CancellationTokenSource(1500);
                await EnviarComandoAsync("offline", keyHash, appVersion, cts.Token);
            }
            catch { }
        }

        private static async Task<RespostaTelemetria> EnviarComandoAsync(string action, string keyHash, string appVersion, CancellationToken ct)
        {
            try
            {
                var payloadObj = new
                {
                    action,
                    key_hash = keyHash.ToUpperInvariant(),
                    machine_id = ObterMachineId(),
                    machine_name = Environment.MachineName,
                    user_name = Environment.UserName,
                    app_version = appVersion
                };

                string json = JsonSerializer.Serialize(payloadObj);
                using var req = new HttpRequestMessage(HttpMethod.Post, EndpointTelemetria)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
                req.Headers.Add("apikey", SupabasePublishableKey);

                using var res = await _http.SendAsync(req, ct);
                string body = await res.Content.ReadAsStringAsync(ct);

                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                bool allowed = root.TryGetProperty("allowed", out var pA) && pA.GetBoolean();
                bool blocked = root.TryGetProperty("blocked", out var pB) && pB.GetBoolean();
                string reason = root.TryGetProperty("reason", out var pR) ? (pR.GetString() ?? "") : "";
                string owner = root.TryGetProperty("owner", out var pO) ? (pO.GetString() ?? "") : "";

                return new RespostaTelemetria(true, allowed, blocked, reason, owner);
            }
            catch
            {
                return new RespostaTelemetria(false, false, false, "", "");
            }
        }
    }
}
