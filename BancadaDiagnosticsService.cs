using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace program1_0
{
    public sealed class BateriaInfo
    {
        public bool PossuiBateria { get; set; }
        public string Nome { get; set; } = "Alimentação AC (Desktop)";
        public string Fabricante { get; set; } = "--";
        public string Quimica { get; set; } = "--";
        public int CargaAtualPercent { get; set; }
        public bool NaTomada { get; set; }
        public bool Carregando { get; set; }
        public bool Descarregando { get; set; }
        public int CapacidadeProjetoMwh { get; set; }
        public int CapacidadeAtualMwh { get; set; }
        public int CapacidadeRestanteMwh { get; set; }
        public int Ciclos { get; set; } = -1;
        public int VoltagemMv { get; set; }
        public int TaxaMw { get; set; }
        public int TempoRestanteMin { get; set; } = -1;
        public double SaudePercent { get; set; }
        public double DesgastePercent { get; set; }
        public string Classificacao { get; set; } = "Sem Bateria";
        public string CorHex { get; set; } = "#38BDF8";
        public string Resumo { get; set; } = "Este equipamento opera em alimentação AC direta (Desktop ou sem bateria conectada).";
    }

    public sealed class StressSnapshot
    {
        public double CpuPercent { get; set; }
        public double RamPercent { get; set; }
        public double RamUsadaGb { get; set; }
        public double RamTotalGb { get; set; }
        public double? TemperaturaC { get; set; }
        public int ThreadsAtivas { get; set; }
        public int RamAlocadaMb { get; set; }
    }

    [SupportedOSPlatform("windows")]
    public static class BancadaDiagnosticsService
    {
        public static async Task<BateriaInfo> ConsultarSaudeBateriaAsync()
        {
            return await Task.Run(() =>
            {
                var info = new BateriaInfo();

                try
                {
                    var psStatus = System.Windows.Forms.SystemInformation.PowerStatus;
                    bool semBateriaWinForms = (psStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0;

                    string psScript = @"
$ErrorActionPreference = 'SilentlyContinue'
$b = Get-CimInstance -ClassName Win32_Battery | Select-Object -First 1
if (-not $b) {
    [PSCustomObject]@{ HasBattery = $false } | ConvertTo-Json -Compress
    exit 0
}
$static = Get-CimInstance -Namespace root\WMI -ClassName BatteryStaticData | Select-Object -First 1
$full   = Get-CimInstance -Namespace root\WMI -ClassName BatteryFullChargedCapacity | Select-Object -First 1
$stat   = Get-CimInstance -Namespace root\WMI -ClassName BatteryStatus | Select-Object -First 1
$cyc    = Get-CimInstance -Namespace root\WMI -ClassName BatteryCycleCount | Select-Object -First 1
[PSCustomObject]@{
    HasBattery       = $true
    Name             = [string]$b.Name
    Manufacturer     = [string]$static.ManufactureName
    Chemistry        = [int]$b.Chemistry
    ChargePct        = [int]$b.EstimatedChargeRemaining
    RunTimeMin       = [int]$b.EstimatedRunTime
    DesignCapacity   = [int]$static.DesignedCapacity
    FullCapacity     = [int]$full.FullChargedCapacity
    CycleCount       = if ($null -ne $cyc) { [int]$cyc.CycleCount } else { -1 }
    PowerOnline      = [bool]$stat.PowerOnline
    Charging         = [bool]$stat.Charging
    Discharging      = [bool]$stat.Discharging
    RemainingCap     = [int]$stat.RemainingCapacity
    VoltageMv        = if ($null -ne $stat -and $stat.Voltage -gt 0) { [int]$stat.Voltage } else { [int]$b.DesignVoltage }
    ChargeRate       = [int]$stat.ChargeRate
    DischargeRate    = [int]$stat.DischargeRate
} | ConvertTo-Json -Compress
";
                    string json = ExecutarPowerShell(psScript, 9000);
                    if (!string.IsNullOrWhiteSpace(json) && json.TrimStart().StartsWith("{"))
                    {
                        using var doc = JsonDocument.Parse(json);
                        var root = doc.RootElement;
                        bool hasBatt = root.TryGetProperty("HasBattery", out var hb) && hb.GetBoolean();
                        info.PossuiBateria = hasBatt;

                        if (hasBatt)
                        {
                            info.Nome = LerString(root, "Name", "Bateria Interna");
                            info.Fabricante = LerString(root, "Manufacturer", "--");
                            info.Quimica = TraduzirQuimica(LerInt(root, "Chemistry", 0));
                            info.CargaAtualPercent = Math.Clamp(LerInt(root, "ChargePct", (int)Math.Round(psStatus.BatteryLifePercent * 100)), 0, 100);
                            info.CapacidadeProjetoMwh = Math.Max(0, LerInt(root, "DesignCapacity", 0));
                            info.CapacidadeAtualMwh = Math.Max(0, LerInt(root, "FullCapacity", 0));
                            info.CapacidadeRestanteMwh = Math.Max(0, LerInt(root, "RemainingCap", 0));
                            info.Ciclos = LerInt(root, "CycleCount", -1);
                            info.NaTomada = LerBool(root, "PowerOnline", psStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
                            info.Carregando = LerBool(root, "Charging", (psStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.Charging) != 0);
                            info.Descarregando = LerBool(root, "Discharging", !info.NaTomada);
                            info.VoltagemMv = Math.Max(0, LerInt(root, "VoltageMv", 0));

                            int cRate = LerInt(root, "ChargeRate", 0);
                            int dRate = LerInt(root, "DischargeRate", 0);
                            info.TaxaMw = info.Carregando ? cRate : dRate;

                            int runMin = LerInt(root, "RunTimeMin", -1);
                            info.TempoRestanteMin = (runMin > 0 && runMin < 10000) ? runMin : -1;
                        }
                    }
                    else if (!semBateriaWinForms)
                    {
                        info.PossuiBateria = true;
                        info.Nome = "Bateria do Notebook";
                        info.CargaAtualPercent = Math.Clamp((int)Math.Round(psStatus.BatteryLifePercent * 100), 0, 100);
                        info.NaTomada = psStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
                        info.Carregando = (psStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.Charging) != 0;
                        info.Descarregando = !info.NaTomada;
                    }

                    // Fallback via powercfg /batteryreport /xml caso o controlador ACPI não exponha capacidades no WMI
                    if (info.PossuiBateria && (info.CapacidadeProjetoMwh <= 0 || info.CapacidadeAtualMwh <= 0))
                    {
                        PreencherFallbackPowerCfgXml(info);
                    }

                    FinalizarClassificacaoBateria(info);
                }
                catch (Exception ex)
                {
                    info.PossuiBateria = false;
                    info.Classificacao = "Indisponível";
                    info.CorHex = "#94A3B8";
                    info.Resumo = $"Não foi possível ler os sensores de bateria: {ex.Message}";
                }

                return info;
            });
        }

        public static async Task<string> ExportarRelatorioBateriaHtmlAsync()
        {
            return await Task.Run(() =>
            {
                string destino = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    $"Relatorio_Bateria_PRONTO_{DateTime.Now:yyyyMMdd_HHmm}.html");

                ExecutarProcessoSimples("powercfg.exe", $"/batteryreport /output \"{destino}\"", 15000);
                if (!File.Exists(destino))
                    throw new IOException("O Windows não gerou o relatório de bateria neste equipamento (possível Desktop sem bateria).");

                return destino;
            });
        }

        private static void PreencherFallbackPowerCfgXml(BateriaInfo info)
        {
            string xmlTemp = Path.Combine(Path.GetTempPath(), $"pronto_batt_{Guid.NewGuid():N}.xml");
            try
            {
                ExecutarProcessoSimples("powercfg.exe", $"/batteryreport /xml /output \"{xmlTemp}\"", 12000);
                if (!File.Exists(xmlTemp))
                    return;

                var doc = XDocument.Load(xmlTemp);
                XNamespace ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;
                var batt = doc.Descendants(ns + "Battery").FirstOrDefault();
                if (batt == null)
                    return;

                if (info.CapacidadeProjetoMwh <= 0 && int.TryParse(batt.Element(ns + "DesignCapacity")?.Value, out int des) && des > 0)
                    info.CapacidadeProjetoMwh = des;

                if (info.CapacidadeAtualMwh <= 0 && int.TryParse(batt.Element(ns + "FullChargeCapacity")?.Value, out int full) && full > 0)
                    info.CapacidadeAtualMwh = full;

                if (info.Ciclos <= 0 && int.TryParse(batt.Element(ns + "CycleCount")?.Value, out int cyc) && cyc > 0)
                    info.Ciclos = cyc;

                string? fab = batt.Element(ns + "Manufacturer")?.Value?.Trim();
                if ((string.IsNullOrWhiteSpace(info.Fabricante) || info.Fabricante == "--") && !string.IsNullOrWhiteSpace(fab))
                    info.Fabricante = fab;

                string? chem = batt.Element(ns + "Chemistry")?.Value?.Trim();
                if ((string.IsNullOrWhiteSpace(info.Quimica) || info.Quimica == "--") && !string.IsNullOrWhiteSpace(chem))
                    info.Quimica = chem;
            }
            catch
            {
            }
            finally
            {
                try { if (File.Exists(xmlTemp)) File.Delete(xmlTemp); } catch { }
            }
        }

        private static void FinalizarClassificacaoBateria(BateriaInfo info)
        {
            if (!info.PossuiBateria)
            {
                info.Classificacao = "Alimentação AC (Desktop)";
                info.CorHex = "#38BDF8";
                info.Resumo = "Nenhuma bateria detectada. Equipamento ligado diretamente na fonte AC.";
                return;
            }

            if (info.CapacidadeProjetoMwh > 0 && info.CapacidadeAtualMwh > 0)
            {
                info.SaudePercent = Math.Clamp(info.CapacidadeAtualMwh * 100.0 / info.CapacidadeProjetoMwh, 0.0, 100.0);
                info.DesgastePercent = Math.Max(0.0, 100.0 - info.SaudePercent);

                if (info.SaudePercent >= 85.0)
                {
                    info.Classificacao = "Excelente";
                    info.CorHex = "#22C55E";
                    info.Resumo = "Bateria saudável, mantendo ótima retenção de carga em relação ao padrão de fábrica.";
                }
                else if (info.SaudePercent >= 70.0)
                {
                    info.Classificacao = "Boa";
                    info.CorHex = "#38BDF8";
                    info.Resumo = "Desgaste natural leve. Autonomia adequada para uso diário.";
                }
                else if (info.SaudePercent >= 50.0)
                {
                    info.Classificacao = "Atenção";
                    info.CorHex = "#F59E0B";
                    info.Resumo = "Desgaste moderado detectado. A autonomia fora da tomada já está reduzida.";
                }
                else
                {
                    info.Classificacao = "Troca Recomendada";
                    info.CorHex = "#EF4444";
                    info.Resumo = "Desgaste severo acima de 50%. Recomende ao cliente a substituição da bateria.";
                }
            }
            else
            {
                info.SaudePercent = info.CargaAtualPercent;
                info.DesgastePercent = 0;
                info.Classificacao = "Detectada (Sem mWh)";
                info.CorHex = "#38BDF8";
                info.Resumo = "Controlador não informou mWh de fábrica via ACPI. Use 'Exportar Relatório' para histórico completo.";
            }
        }

        public static async Task<double?> LerTemperaturaCpuAcpiAsync()
        {
            return await Task.Run<double?>(() =>
            {
                try
                {
                    string ps = @"
$ErrorActionPreference = 'SilentlyContinue'
$t = Get-CimInstance -Namespace root\WMI -ClassName MSAcpi_ThermalZoneTemperature |
     Where-Object { $_.CurrentTemperature -gt 2732 -and $_.CurrentTemperature -lt 4000 } |
     Measure-Object -Property CurrentTemperature -Maximum
if ($t.Maximum) { [Math]::Round(($t.Maximum / 10.0) - 273.15, 1) }
";
                    string saida = ExecutarPowerShell(ps, 3500).Trim();
                    if (double.TryParse(saida, NumberStyles.Float, CultureInfo.InvariantCulture, out double tempC)
                        && tempC >= 15.0 && tempC <= 125.0)
                    {
                        return tempC;
                    }
                }
                catch
                {
                }
                return null;
            });
        }

        private static string TraduzirQuimica(int code) => code switch
        {
            3 => "Lead Acid",
            4 => "NiCd",
            5 => "NiMH",
            6 => "Íon de Lítio (Li-Ion)",
            7 => "Zinco-Ar",
            8 => "Polímero de Lítio (Li-Po)",
            _ => "Li-Ion / ACPI"
        };

        private static string LerString(JsonElement el, string prop, string fallback)
        {
            if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String)
            {
                string? s = v.GetString()?.Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return fallback;
        }

        private static int LerInt(JsonElement el, string prop, int fallback)
        {
            if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int val))
                return val;
            return fallback;
        }

        private static bool LerBool(JsonElement el, string prop, bool fallback)
        {
            if (el.TryGetProperty(prop, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False))
                return v.GetBoolean();
            return fallback;
        }

        private static string ExecutarPowerShell(string script, int timeoutMs)
        {
            string b64 = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            return ExecutarProcessoSimples("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {b64}", timeoutMs);
        }

        private static string ExecutarProcessoSimples(string exe, string args, int timeoutMs)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    WorkingDirectory = Path.GetTempPath(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                if (p == null) return string.Empty;
                string output = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                }
                return output;
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    [SupportedOSPlatform("windows")]
    public sealed class StressTestEngine : IDisposable
    {
        private CancellationTokenSource? _cts;
        private readonly List<Thread> _threads = new();
        private readonly List<byte[]> _ramBlocks = new();
        private readonly object _lock = new();

        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasPrevCpu;

        public bool EmExecucao { get; private set; }
        public int ThreadsAtivas { get; private set; }
        public int RamAlocadaMb { get; private set; }

        public void Iniciar(bool incluirRam)
        {
            Parar();

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            int nucleos = Math.Max(1, Environment.ProcessorCount);

            EmExecucao = true;
            ThreadsAtivas = nucleos;
            RamAlocadaMb = 0;

            for (int i = 0; i < nucleos; i++)
            {
                int seed = i + 1;
                var t = new Thread(() => LoopEstresseCpu(seed, token))
                {
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal,
                    Name = $"PRONTO_StressCPU_{i}"
                };
                _threads.Add(t);
                t.Start();
            }

            if (incluirRam)
            {
                var tRam = new Thread(() => LoopEstresseRam(token))
                {
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal,
                    Name = "PRONTO_StressRAM"
                };
                _threads.Add(tRam);
                tRam.Start();
            }
        }

        public void Parar()
        {
            EmExecucao = false;
            try { _cts?.Cancel(); } catch { }

            foreach (var t in _threads)
            {
                try { t.Join(250); } catch { }
            }
            _threads.Clear();

            lock (_lock)
            {
                if (_ramBlocks.Count > 0)
                {
                    _ramBlocks.Clear();
                    GC.Collect();
                }
            }

            try { _cts?.Dispose(); } catch { }
            _cts = null;
            ThreadsAtivas = 0;
            RamAlocadaMb = 0;
        }

        public StressSnapshot CapturarTelemetria(double? temperaturaAtualC)
        {
            double cpu = LerUsoCpuPercent();
            var (ramPct, usadaGb, totalGb) = LerUsoRam();

            return new StressSnapshot
            {
                CpuPercent = cpu,
                RamPercent = ramPct,
                RamUsadaGb = usadaGb,
                RamTotalGb = totalGb,
                TemperaturaC = temperaturaAtualC,
                ThreadsAtivas = ThreadsAtivas,
                RamAlocadaMb = RamAlocadaMb
            };
        }

        private static void LoopEstresseCpu(int seed, CancellationToken token)
        {
            double acc = seed * 1.337;
            ulong bits = (ulong)seed * 0x9E3779B97F4A7C15UL;

            while (!token.IsCancellationRequested)
            {
                for (int i = 0; i < 65000; i++)
                {
                    acc = Math.Sqrt(Math.Abs(acc) + 1.000123) * Math.Sin(acc + 0.314159) + Math.Cos(acc * 0.73);
                    bits ^= bits << 13;
                    bits ^= bits >> 7;
                    bits ^= bits << 17;
                }
                if (double.IsNaN(acc) || double.IsInfinity(acc))
                    acc = seed + (int)(bits & 0xFF);
            }
        }

        private void LoopEstresseRam(CancellationToken token)
        {
            try
            {
                var mem = LerMemoriaBruta();
                long availMb = (long)(mem.ullAvailPhys / (1024UL * 1024UL));
                int alvoMb = (int)Math.Clamp(availMb * 0.35, 256, 2048);
                const int blocoMb = 16;
                int blocos = alvoMb / blocoMb;

                for (int b = 0; b < blocos && !token.IsCancellationRequested; b++)
                {
                    byte[] chunk = new byte[blocoMb * 1024 * 1024];
                    byte padrao = (byte)((b * 37 + 19) & 0xFF);
                    for (int offset = 0; offset < chunk.Length; offset += 4096)
                        chunk[offset] = padrao;

                    lock (_lock)
                    {
                        if (token.IsCancellationRequested) break;
                        _ramBlocks.Add(chunk);
                        RamAlocadaMb = _ramBlocks.Count * blocoMb;
                    }
                }

                int ciclo = 0;
                while (!token.IsCancellationRequested)
                {
                    ciclo++;
                    byte marca = (byte)(ciclo & 0xFF);
                    List<byte[]> snapshot;
                    lock (_lock)
                        snapshot = new List<byte[]>(_ramBlocks);

                    foreach (var chunk in snapshot)
                    {
                        if (token.IsCancellationRequested) break;
                        for (int offset = 0; offset < chunk.Length; offset += 4096)
                            chunk[offset] = marca;
                    }

                    Thread.Sleep(60);
                }
            }
            catch
            {
            }
        }

        private double LerUsoCpuPercent()
        {
            if (!GetSystemTimes(out FILETIME idleFt, out FILETIME kernelFt, out FILETIME userFt))
                return 0.0;

            ulong idle = ((ulong)idleFt.dwHighDateTime << 32) | (uint)idleFt.dwLowDateTime;
            ulong kernel = ((ulong)kernelFt.dwHighDateTime << 32) | (uint)kernelFt.dwLowDateTime;
            ulong user = ((ulong)userFt.dwHighDateTime << 32) | (uint)userFt.dwLowDateTime;

            if (!_hasPrevCpu)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasPrevCpu = true;
                return 0.0;
            }

            ulong dIdle = idle - _prevIdle;
            ulong dKernel = kernel - _prevKernel;
            ulong dUser = user - _prevUser;

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            ulong total = dKernel + dUser;
            if (total == 0) return 0.0;

            double busy = (double)(total - dIdle) * 100.0 / total;
            return Math.Clamp(busy, 0.0, 100.0);
        }

        private static (double pct, double usadaGb, double totalGb) LerUsoRam()
        {
            var mem = LerMemoriaBruta();
            if (mem.ullTotalPhys == 0)
                return (0, 0, 0);

            double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            double livreGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
            double usadaGb = Math.Max(0.0, totalGb - livreGb);
            double pct = Math.Clamp(usadaGb * 100.0 / totalGb, 0.0, 100.0);
            return (pct, usadaGb, totalGb);
        }

        private static MEMORYSTATUSEX LerMemoriaBruta()
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            GlobalMemoryStatusEx(ref mem);
            return mem;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public void Dispose() => Parar();
    }
}
