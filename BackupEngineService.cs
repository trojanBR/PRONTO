using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace program1_0
{
    public sealed class DiscoFisicoInfo
    {
        public int Numero { get; set; }
        public string Modelo { get; set; } = string.Empty;
        public double TamanhoGb { get; set; }
        public string Barramento { get; set; } = string.Empty;
        public bool EhSistema { get; set; }

        public override string ToString()
            => $"Disco {Numero} • {Modelo} ({TamanhoGb:0.0} GB • {Barramento}){(EhSistema ? " [SISTEMA]" : "")}";
    }

    public sealed class VolumeParticaoInfo
    {
        public string Letra { get; set; } = string.Empty;
        public string Rotulo { get; set; } = string.Empty;
        public string SistemaArquivos { get; set; } = string.Empty;
        public double TotalGb { get; set; }
        public double LivreGb { get; set; }
        public bool EhSistema { get; set; }
        public bool ContemWindows { get; set; }

        public override string ToString()
        {
            string tag = EhSistema ? " [Windows Atual]" : (ContemWindows ? " [Windows Offline]" : "");
            return $"{Letra}:\\ ({(string.IsNullOrWhiteSpace(Rotulo) ? "Sem rótulo" : Rotulo)}) • {TotalGb:0.0} GB • Livre {LivreGb:0.0} GB • {SistemaArquivos}{tag}";
        }
    }

    public sealed class MontagemImagemAtiva
    {
        public string CaminhoImagem { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty; // "VHDX" ou "WIM"
        public string PontoMontagem { get; set; } = string.Empty;
    }

    [SupportedOSPlatform("windows")]
    public static class BackupEngineService
    {
        private static readonly object _logLock = new();
        private static MontagemImagemAtiva? _montagemAtual;

        public static MontagemImagemAtiva? MontagemAtual => _montagemAtual;

        public static string PastaDadosPronto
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

        public static string PastaLogs
        {
            get
            {
                string dir = Path.Combine(PastaDadosPronto, "logs");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string CaminhoLogPrincipal => Path.Combine(PastaLogs, "pronto_backup.log");

        public static void RegistrarLog(string categoria, string mensagem)
        {
            try
            {
                lock (_logLock)
                {
                    string linha = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] [{categoria}] {mensagem}{Environment.NewLine}";
                    File.AppendAllText(CaminhoLogPrincipal, linha, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static string LerLogsRecentes(int maxLinhas = 200)
        {
            try
            {
                if (!File.Exists(CaminhoLogPrincipal))
                    return "Nenhum registro de tarefa encontrado ainda.";

                var linhas = File.ReadAllLines(CaminhoLogPrincipal, Encoding.UTF8);
                if (linhas.Length == 0)
                    return "Nenhum registro de tarefa encontrado ainda.";

                return string.Join(Environment.NewLine, linhas.TakeLast(maxLinhas).Reverse());
            }
            catch (Exception ex)
            {
                return $"Erro ao ler logs: {ex.Message}";
            }
        }

        public static void LimparLogs()
        {
            try
            {
                lock (_logLock)
                {
                    if (File.Exists(CaminhoLogPrincipal))
                        File.WriteAllText(CaminhoLogPrincipal, string.Empty, Encoding.UTF8);
                }
            }
            catch { }
        }

        // =========================================================================
        // 1. LISTAGEM DE DISCOS E PARTIÇÕES
        // =========================================================================
        public static async Task<List<DiscoFisicoInfo>> ListarDiscosFisicosAsync()
        {
            return await Task.Run(() =>
            {
                var lista = new List<DiscoFisicoInfo>();
                try
                {
                    string ps = @"
$ErrorActionPreference = 'SilentlyContinue'
$sys = (Get-Partition -DriveLetter C).DiskNumber
$disks = Get-Disk | Sort-Object Number | ForEach-Object {
    [PSCustomObject]@{
        Number = [int]$_.Number
        Model  = [string]$_.FriendlyName
        SizeGb = [Math]::Round($_.Size / 1GB, 1)
        Bus    = [string]$_.BusType
        IsSys  = ($_.Number -eq $sys)
    }
}
$disks | ConvertTo-Json -Compress
";
                    string json = ExecutarPowerShell(ps, 10000).Trim();
                    if (string.IsNullOrWhiteSpace(json)) return lista;

                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in doc.RootElement.EnumerateArray())
                            lista.Add(ParseDisco(el));
                    }
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        lista.Add(ParseDisco(doc.RootElement));
                    }
                }
                catch { }
                return lista;
            });
        }

        public static List<VolumeParticaoInfo> ListarVolumesParticoes()
        {
            var lista = new List<VolumeParticaoInfo>();
            string sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\', ':');

            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;

                    string letra = d.Name.TrimEnd('\\', ':');
                    bool ehSis = string.Equals(letra, sysDrive, StringComparison.OrdinalIgnoreCase);
                    bool temWin = ehSis;
                    if (!temWin)
                    {
                        try { temWin = Directory.Exists(Path.Combine(d.Name, "Windows")); } catch { }
                    }
                    lista.Add(new VolumeParticaoInfo
                    {
                        Letra = letra,
                        Rotulo = d.VolumeLabel ?? string.Empty,
                        SistemaArquivos = d.DriveFormat ?? "NTFS",
                        TotalGb = d.TotalSize / (1024.0 * 1024.0 * 1024.0),
                        LivreGb = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0),
                        EhSistema = ehSis,
                        ContemWindows = temWin
                    });
                }
                catch { }
            }
            return lista;
        }

        private static DiscoFisicoInfo ParseDisco(JsonElement el) => new()
        {
            Numero = el.TryGetProperty("Number", out var n) ? n.GetInt32() : 0,
            Modelo = el.TryGetProperty("Model", out var m) ? (m.GetString() ?? "Disco") : "Disco",
            TamanhoGb = el.TryGetProperty("SizeGb", out var s) ? s.GetDouble() : 0,
            Barramento = el.TryGetProperty("Bus", out var b) ? (b.GetString() ?? "") : "",
            EhSistema = el.TryGetProperty("IsSys", out var sys) && sys.GetBoolean()
        };

        // =========================================================================
        // 2. BACKUP DO SISTEMA (WBADMIN VHDX NO SO ATUAL OU WIM EM HD DE CLIENTE)
        // =========================================================================
        public static async Task<string> ExecutarBackupSistemaAsync(string letraOrigem, string destinoCaminho, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            string sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").Substring(0, 2);
            string origDrive = string.IsNullOrWhiteSpace(letraOrigem)
                ? sysDrive
                : letraOrigem.Trim().TrimEnd('\\', ':') + ":";

            string raizDest = destinoCaminho.Trim().TrimEnd('\\');
            if (raizDest.Length == 1) raizDest += ":";
            string driveDest = raizDest.Length >= 2 ? raizDest.Substring(0, 2) : raizDest;

            if (string.Equals(driveDest, origDrive, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"O destino ({driveDest}) não pode ser o mesmo disco de origem ({origDrive}). Escolha outro HD ou partição.");

            bool ehSistemaEmUso = string.Equals(origDrive, sysDrive, StringComparison.OrdinalIgnoreCase);

            if (!ehSistemaEmUso)
            {
                // HD / SSD de cliente conectado na bancada (Windows Offline): captura imagem completa .WIM via DISM
                string pastaDestino = destinoCaminho.Trim();
                if (pastaDestino.Length == 2 && pastaDestino[1] == ':') pastaDestino += "\\";
                string nomeImg = $"Backup_Sistema_{origDrive[0]}_{DateTime.Now:yyyyMMdd_HHmm}";
                return await ExecutarBackupParticaoWimAsync(origDrive[0].ToString(), pastaDestino, nomeImg, status, progresso, ct);
            }

            var driveInfo = new DriveInfo(driveDest + "\\");
            if (!string.Equals(driveInfo.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"A unidade de destino ({driveDest}) está em {driveInfo.DriveFormat}. O backup de imagem completa do sistema (wbadmin) exige partição NTFS.");

            RegistrarLog("BACKUP_SISTEMA", $"Iniciando imagem completa do Windows ({sysDrive}) para {driveDest}");
            status($"Criando snapshot VSS e imagem completa do sistema ({sysDrive} → {driveDest})...");
            progresso(8);

            string args = $"start backup -backupTarget:{driveDest} -include:{sysDrive} -allCritical -quiet";
            int code = await ExecutarProcessoComSaidaAsync("wbadmin.exe", args, linha =>
            {
                if (string.IsNullOrWhiteSpace(linha)) return;
                status(linha.Trim());
                int pct = ExtrairPorcentagem(linha);
                if (pct >= 0) progresso(Math.Clamp(pct, 5, 99));
            }, ct);

            if (code != 0)
            {
                RegistrarLog("BACKUP_SISTEMA", $"Falhou com código {code}");
                throw new Exception($"wbadmin retornou código {code}. Verifique se o serviço de Backup do Windows / VSS está ativo e se há espaço livre suficiente em {driveDest}.");
            }

            progresso(100);
            string caminhoFinal = $"{driveDest}\\WindowsImageBackup";
            RegistrarLog("BACKUP_SISTEMA", $"Imagem completa do Windows salva em {caminhoFinal}");
            return caminhoFinal;
        }

        public static async Task<string> ExecutarBackupParticaoWimAsync(string letraOrigem, string pastaDestino, string nomeImagem, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            string volOrigem = letraOrigem.Trim().TrimEnd('\\', ':') + ":\\";
            string arquivoWim = Path.Combine(pastaDestino, $"{SanitizarNome(nomeImagem)}.wim");
            Directory.CreateDirectory(pastaDestino);

            string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            bool ehVolumeSistema = string.Equals(volOrigem, sysDrive, StringComparison.OrdinalIgnoreCase);

            string? shadowId = null;
            string? linkTemp = null;
            string dirCaptura = volOrigem;

            try
            {
                if (ehVolumeSistema)
                {
                    status("Criando snapshot VSS do volume em uso...");
                    progresso(5);
                    (shadowId, linkTemp) = await CriarSnapshotVssComLinkAsync(volOrigem);
                    dirCaptura = linkTemp;
                }

                RegistrarLog("BACKUP_PARTICAO", $"Capturando {volOrigem} para {arquivoWim}");
                status($"Capturando imagem .WIM de {volOrigem}...");

                string args = $"/Capture-Image /ImageFile:\"{arquivoWim}\" /CaptureDir:\"{dirCaptura.TrimEnd('\\')}\" /Name:\"{SanitizarNome(nomeImagem)}\" /Compress:fast /Verify";
                int code = await ExecutarProcessoComSaidaAsync("dism.exe", args, linha =>
                {
                    if (string.IsNullOrWhiteSpace(linha)) return;
                    int pct = ExtrairPorcentagem(linha);
                    if (pct >= 0)
                    {
                        progresso(Math.Clamp(pct, 5, 99));
                        status($"Capturando imagem .WIM ({pct}%)...");
                    }
                }, ct);

                if (code != 0 || !File.Exists(arquivoWim))
                    throw new Exception($"DISM encerrou com código {code} ao capturar a partição.");

                progresso(100);
                RegistrarLog("BACKUP_PARTICAO", $"Imagem .WIM criada com sucesso: {arquivoWim}");
                return arquivoWim;
            }
            finally
            {
                RemoverSnapshotVssELink(shadowId, linkTemp);
            }
        }

        // =========================================================================
        // 3. BACKUP DE OUTLOOK & E-MAILS (PST / OST / ASSINATURAS / THUNDERBIRD)
        // =========================================================================
        public static async Task<(string PastaFinal, int Arquivos)> ExecutarBackupOutlookAsync(string caminhoPerfilOrigem, string pastaRaizDestino, string? nomeOpcional, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                string nome = string.IsNullOrWhiteSpace(nomeOpcional)
                    ? $"Emails_Outlook_{DateTime.Now:yyyyMMdd_HHmm}"
                    : SanitizarNome(nomeOpcional);

                string destino = Path.Combine(pastaRaizDestino, nome);
                Directory.CreateDirectory(destino);

                var fontes = new List<(string Rotulo, string Origem, string SubDestino)>
                {
                    ("Outlook PST (Documentos)", Path.Combine(caminhoPerfilOrigem, "Documents", "Arquivos do Outlook"), Path.Combine(destino, "Outlook_Documentos")),
                    ("Outlook Files (EN)", Path.Combine(caminhoPerfilOrigem, "Documents", "Outlook Files"), Path.Combine(destino, "Outlook_Files")),
                    ("Outlook Dados Locais (OST/PST)", Path.Combine(caminhoPerfilOrigem, @"AppData\Local\Microsoft\Outlook"), Path.Combine(destino, "Outlook_AppData_Local")),
                    ("Assinaturas Outlook", Path.Combine(caminhoPerfilOrigem, @"AppData\Roaming\Microsoft\Signatures"), Path.Combine(destino, "Assinaturas_Outlook")),
                    ("Perfis Thunderbird", Path.Combine(caminhoPerfilOrigem, @"AppData\Roaming\Thunderbird\Profiles"), Path.Combine(destino, "Thunderbird_Profiles"))
                };

                int totalCopiados = 0;
                int etapa = 0;

                foreach (var (rotulo, orig, dest) in fontes)
                {
                    ct.ThrowIfCancellationRequested();
                    etapa++;
                    progresso(Math.Clamp(etapa * 95 / fontes.Count, 10, 95));

                    if (!Directory.Exists(orig)) continue;
                    status($"Verificando e copiando: {rotulo}...");
                    totalCopiados += CopiarDiretorioRecursivo(orig, dest, ct);
                }

                if (totalCopiados == 0)
                {
                    try { Directory.Delete(destino, true); } catch { }
                    throw new FileNotFoundException("Nenhum arquivo de e-mail (.pst, .ost, assinaturas ou perfil Thunderbird) foi encontrado neste perfil.");
                }

                progresso(100);
                RegistrarLog("BACKUP_OUTLOOK", $"Salvos {totalCopiados} arquivo(s) de e-mail em {destino}");
                return (destino, totalCopiados);
            }, ct);
        }

        // =========================================================================
        // 4. CLONAGEM REAL (SISTEMA VIA VSS+BCDBOOT, DISCO E PARTIÇÃO)
        // =========================================================================
        public static async Task ClonarSistemaParaDiscoAsync(int numeroDiscoDestino, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            var discos = await ListarDiscosFisicosAsync();
            var alvo = discos.FirstOrDefault(d => d.Numero == numeroDiscoDestino)
                ?? throw new Exception($"Disco {numeroDiscoDestino} não encontrado.");

            if (alvo.EhSistema)
                throw new InvalidOperationException("Não é possível clonar o sistema sobre o próprio disco do Windows em execução.");

            string? shadowId = null;
            string? linkVss = null;
            string letraEfi = EscolherLetraLivre('S');
            string letraWin = EscolherLetraLivre('W', letraEfi);

            RegistrarLog("CLONAGEM_SISTEMA", $"Iniciando migração do Windows (C:) para Disco {alvo.Numero} ({alvo.Modelo})");

            try
            {
                status("1/5 • Criando snapshot VSS do Windows em execução...");
                progresso(8);
                (shadowId, linkVss) = await CriarSnapshotVssComLinkAsync("C:\\");

                ct.ThrowIfCancellationRequested();
                status($"2/5 • Preparando partições GPT/UEFI no Disco {alvo.Numero}...");
                progresso(18);

                string dpScript = $@"
select disk {alvo.Numero}
clean
convert gpt
create partition efi size=100
format quick fs=fat32 label=""SYSTEM""
assign letter={letraEfi}
create partition msr size=16
create partition primary
format quick fs=ntfs label=""Windows""
assign letter={letraWin}
exit
";
                await ExecutarDiskpartAsync(dpScript);

                ct.ThrowIfCancellationRequested();
                status($"3/5 • Transferindo arquivos do Windows para {letraWin}:\\ (preservando permissões)...");
                progresso(30);

                string roboArgs = $"\"{linkVss.TrimEnd('\\')}\" \"{letraWin}:\\\" /E /COPYALL /B /XJ /SL /R:1 /W:1 /MT:8 /NFL /NDL /NP /XF pagefile.sys hiberfil.sys swapfile.sys /XD \"System Volume Information\" \"$Recycle.Bin\"";
                int rc = await ExecutarProcessoComSaidaAsync("robocopy.exe", roboArgs, linha =>
                {
                    if (!string.IsNullOrWhiteSpace(linha) && linha.Length < 120)
                        status($"3/5 • Transferindo sistema: {linha.Trim()}");
                }, ct);

                if (rc >= 8)
                    throw new Exception($"Robocopy encerrou com código de erro {rc} durante a clonagem do sistema.");

                ct.ThrowIfCancellationRequested();
                status($"4/5 • Reconstruindo inicialização UEFI (bcdboot) em {letraEfi}:\\...");
                progresso(88);

                int bcdCode = await ExecutarProcessoComSaidaAsync("bcdboot.exe", $"{letraWin}:\\Windows /s {letraEfi}: /f UEFI", _ => { }, ct);
                if (bcdCode != 0)
                    throw new Exception($"bcdboot falhou (código {bcdCode}). Verifique se o sistema atual é UEFI.");

                status("5/5 • Limpando letra EFI temporária e encerrando snapshot...");
                progresso(96);
                await ExecutarDiskpartAsync($"select volume {letraEfi}\nremove letter={letraEfi}\nexit\n");

                progresso(100);
                RegistrarLog("CLONAGEM_SISTEMA", $"Windows clonado com sucesso para Disco {alvo.Numero} ({alvo.Modelo}) em {letraWin}:\\");
            }
            finally
            {
                RemoverSnapshotVssELink(shadowId, linkVss);
            }
        }

        public static async Task ClonarDiscoAsync(int discoOrigem, int discoDestino, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            if (discoOrigem == discoDestino)
                throw new InvalidOperationException("O disco de origem e o disco de destino não podem ser o mesmo.");

            var discos = await ListarDiscosFisicosAsync();
            var orig = discos.FirstOrDefault(d => d.Numero == discoOrigem) ?? throw new Exception("Disco de origem não encontrado.");
            var dest = discos.FirstOrDefault(d => d.Numero == discoDestino) ?? throw new Exception("Disco de destino não encontrado.");

            if (dest.EhSistema)
                throw new InvalidOperationException("O disco de destino não pode ser o disco do Windows em uso.");

            // Se a origem for o disco do sistema em uso, utiliza o fluxo seguro VSS + GPT + bcdboot
            if (orig.EhSistema)
            {
                await ClonarSistemaParaDiscoAsync(discoDestino, status, progresso, ct);
                return;
            }

            if (dest.TamanhoGb < orig.TamanhoGb)
                throw new InvalidOperationException($"O disco de destino ({dest.TamanhoGb:0.0} GB) é menor que a origem ({orig.TamanhoGb:0.0} GB).");

            RegistrarLog("CLONAGEM_DISCO", $"Clonando setores de Disco {discoOrigem} para Disco {discoDestino}");
            status($"Limpando destino e iniciando cópia setor-a-setor (Disco {discoOrigem} → Disco {discoDestino})...");
            await ExecutarDiskpartAsync($"select disk {discoDestino}\nclean\nattributes disk clear readonly\nexit\n");

            await Task.Run(() =>
            {
                string srcPath = $@"\\.\PhysicalDrive{discoOrigem}";
                string dstPath = $@"\\.\PhysicalDrive{discoDestino}";
                long totalBytes = (long)(orig.TamanhoGb * 1024 * 1024 * 1024);

                using var fsSrc = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4 * 1024 * 1024);
                using var fsDst = new FileStream(dstPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 4 * 1024 * 1024);

                byte[] buffer = new byte[4 * 1024 * 1024];
                long copiados = 0;
                int ultimoPct = -1;
                int lidos;

                while ((lidos = fsSrc.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int gravar = (lidos % 512 == 0) ? lidos : ((lidos / 512) + 1) * 512;
                    if (gravar > lidos) Array.Clear(buffer, lidos, gravar - lidos);

                    fsDst.Write(buffer, 0, gravar);
                    copiados += lidos;

                    int pct = totalBytes > 0 ? (int)Math.Clamp(copiados * 100 / totalBytes, 1, 99) : 50;
                    if (pct != ultimoPct)
                    {
                        ultimoPct = pct;
                        progresso(pct);
                        status($"Clonando disco ({pct}% • {copiados / (1024.0 * 1024.0 * 1024.0):0.00} GB)...");
                    }
                }
                fsDst.Flush();
            }, ct);

            progresso(100);
            RegistrarLog("CLONAGEM_DISCO", $"Clonagem de disco concluída: Disco {discoOrigem} → Disco {discoDestino}");
        }

        public static async Task ClonarParticaoAsync(string letraOrigem, string letraDestino, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            string orig = letraOrigem.Trim().TrimEnd('\\', ':');
            string dest = letraDestino.Trim().TrimEnd('\\', ':');

            if (string.Equals(orig, dest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A partição de origem e destino não podem ser iguais.");

            string sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\', ':');
            if (string.Equals(dest, sysDrive, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Não é permitido sobrescrever a partição do Windows em execução.");

            string? shadowId = null;
            string? linkVss = null;
            string caminhoOrigem = orig + ":\\";

            try
            {
                if (string.Equals(orig, sysDrive, StringComparison.OrdinalIgnoreCase))
                {
                    status("Criando snapshot VSS da partição do sistema...");
                    progresso(10);
                    (shadowId, linkVss) = await CriarSnapshotVssComLinkAsync(caminhoOrigem);
                    caminhoOrigem = linkVss;
                }

                RegistrarLog("CLONAGEM_PARTICAO", $"Clonando {orig}:\\ para {dest}:\\");
                status($"Clonando partição {orig}:\\ → {dest}:\\ (espelho com permissões NTFS)...");
                progresso(25);

                string args = $"\"{caminhoOrigem.TrimEnd('\\')}\" \"{dest}:\\\" /MIR /COPYALL /B /XJ /R:1 /W:1 /MT:8 /NFL /NDL /NP /XF pagefile.sys hiberfil.sys swapfile.sys /XD \"System Volume Information\" \"$Recycle.Bin\"";
                int rc = await ExecutarProcessoComSaidaAsync("robocopy.exe", args, _ => { }, ct);

                if (rc >= 8)
                    throw new Exception($"Robocopy retornou erro {rc} ao clonar a partição.");

                progresso(100);
                RegistrarLog("CLONAGEM_PARTICAO", $"Partição {orig}:\\ clonada com sucesso para {dest}:\\");
            }
            finally
            {
                RemoverSnapshotVssELink(shadowId, linkVss);
            }
        }

        // =========================================================================
        // 5. SINCRONIZAÇÃO (ESPELHADA / BIDIRECIONAL / TEMPO REAL)
        // =========================================================================
        public static async Task SincronizarEspelhadoAsync(string origem, string destino, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            Directory.CreateDirectory(destino);
            RegistrarLog("SYNC_ESPELHO", $"Iniciando espelho {origem} → {destino}");
            status($"Espelhando '{Path.GetFileName(origem)}' → '{destino}'...");
            progresso(25);

            string args = $"\"{origem.TrimEnd('\\')}\" \"{destino.TrimEnd('\\')}\" /MIR /R:1 /W:1 /MT:4 /NFL /NDL /NP";
            int rc = await ExecutarProcessoComSaidaAsync("robocopy.exe", args, _ => { }, ct);

            if (rc >= 8)
                throw new Exception($"Sincronização espelhada falhou com código {rc}.");

            progresso(100);
            RegistrarLog("SYNC_ESPELHO", $"Espelhamento concluído: {origem} → {destino}");
        }

        public static async Task<(int Enviados, int Recebidos)> SincronizarBidirecionalAsync(string pastaA, string pastaB, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                Directory.CreateDirectory(pastaA);
                Directory.CreateDirectory(pastaB);

                RegistrarLog("SYNC_BIDIRECIONAL", $"Iniciando bidirecional {pastaA} ↔ {pastaB}");
                status("Mapeando arquivos nos dois diretórios...");
                progresso(15);

                var opcoes = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                var mapaA = Directory.EnumerateFiles(pastaA, "*", opcoes)
                    .ToDictionary(f => Path.GetRelativePath(pastaA, f), f => f, StringComparer.OrdinalIgnoreCase);
                var mapaB = Directory.EnumerateFiles(pastaB, "*", opcoes)
                    .ToDictionary(f => Path.GetRelativePath(pastaB, f), f => f, StringComparer.OrdinalIgnoreCase);

                var todasChaves = new HashSet<string>(mapaA.Keys, StringComparer.OrdinalIgnoreCase);
                todasChaves.UnionWith(mapaB.Keys);

                int total = Math.Max(1, todasChaves.Count);
                int processados = 0;
                int enviados = 0;
                int recebidos = 0;

                foreach (string rel in todasChaves)
                {
                    ct.ThrowIfCancellationRequested();
                    processados++;

                    bool emA = mapaA.TryGetValue(rel, out string? arqA);
                    bool emB = mapaB.TryGetValue(rel, out string? arqB);

                    try
                    {
                        if (emA && !emB && arqA != null)
                        {
                            string alvo = Path.Combine(pastaB, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                            File.Copy(arqA, alvo, overwrite: true);
                            enviados++;
                        }
                        else if (!emA && emB && arqB != null)
                        {
                            string alvo = Path.Combine(pastaA, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                            File.Copy(arqB, alvo, overwrite: true);
                            recebidos++;
                        }
                        else if (emA && emB && arqA != null && arqB != null)
                        {
                            DateTime tA = File.GetLastWriteTimeUtc(arqA);
                            DateTime tB = File.GetLastWriteTimeUtc(arqB);
                            if ((tA - tB).TotalSeconds > 2.0)
                            {
                                File.Copy(arqA, arqB, overwrite: true);
                                enviados++;
                            }
                            else if ((tB - tA).TotalSeconds > 2.0)
                            {
                                File.Copy(arqB, arqA, overwrite: true);
                                recebidos++;
                            }
                        }
                    }
                    catch { }

                    if (processados % 15 == 0 || processados == total)
                    {
                        progresso(Math.Clamp(15 + (processados * 85 / total), 15, 99));
                        status($"Sincronizando bidirecional ({processados}/{total}) • Enviados: {enviados} | Recebidos: {recebidos}");
                    }
                }

                progresso(100);
                RegistrarLog("SYNC_BIDIRECIONAL", $"Concluído: {enviados} enviado(s), {recebidos} recebido(s).");
                return (enviados, recebidos);
            }, ct);
        }

        // =========================================================================
        // 6. RESTAURAÇÃO DE IMAGEM (.WIM / .VHDX) & EXPLORADOR DE IMAGENS
        // =========================================================================
        public static async Task RestaurarImagemWimAsync(string caminhoWim, string letraDestino, bool recriarBootUefi, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            string dest = letraDestino.Trim().TrimEnd('\\', ':') + ":\\";
            string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            if (string.Equals(dest, sysDrive, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Não é possível restaurar uma imagem .WIM sobre a partição do Windows atualmente em execução.");

            RegistrarLog("RESTAURAR_WIM", $"Aplicando {caminhoWim} em {dest}");
            status($"Restaurando imagem {Path.GetFileName(caminhoWim)} em {dest}...");

            string args = $"/Apply-Image /ImageFile:\"{caminhoWim}\" /Index:1 /ApplyDir:\"{dest}\"";
            int code = await ExecutarProcessoComSaidaAsync("dism.exe", args, linha =>
            {
                int pct = ExtrairPorcentagem(linha);
                if (pct >= 0)
                {
                    progresso(Math.Clamp(pct, 5, 95));
                    status($"Restaurando imagem .WIM ({pct}%)...");
                }
            }, ct);

            if (code != 0)
                throw new Exception($"DISM falhou com código {code} ao aplicar a imagem.");

            if (recriarBootUefi && Directory.Exists(Path.Combine(dest, "Windows")))
            {
                status("Atualizando registro de inicialização (bcdboot)...");
                await ExecutarProcessoComSaidaAsync("bcdboot.exe", $"{dest}Windows", _ => { }, ct);
            }

            progresso(100);
            RegistrarLog("RESTAURAR_WIM", $"Imagem restaurada com sucesso em {dest}");
        }

        public static async Task<MontagemImagemAtiva> MontarImagemParaExploracaoAsync(string caminhoArquivo, Action<string> status)
        {
            if (_montagemAtual != null)
                await DesmontarImagemAtualAsync();

            string ext = Path.GetExtension(caminhoArquivo).ToLowerInvariant();

            if (ext is ".vhdx" or ".vhd")
            {
                status("Montando disco virtual (.VHDX/.VHD) em modo somente leitura...");
                string ps = $@"
$ErrorActionPreference = 'Stop'
$img = Mount-DiskImage -ImagePath '{caminhoArquivo.Replace("'", "''")}' -Access ReadOnly -PassThru
Start-Sleep -Milliseconds 700
$vols = ($img | Get-Disk | Get-Partition | Get-Volume | Where-Object {{ $_.DriveLetter }})
if ($vols) {{ $vols[0].DriveLetter + ':\' }}
";
                string letra = ExecutarPowerShell(ps, 18000).Trim();
                if (string.IsNullOrWhiteSpace(letra))
                    throw new Exception("Imagem VHDX montada, porém nenhuma letra de unidade foi atribuída pelo Windows.");

                _montagemAtual = new MontagemImagemAtiva
                {
                    CaminhoImagem = caminhoArquivo,
                    Tipo = "VHDX",
                    PontoMontagem = letra
                };
                RegistrarLog("EXPLORADOR_IMG", $"Montada imagem VHDX em {letra}");
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{letra}\"", UseShellExecute = true });
                return _montagemAtual;
            }

            if (ext is ".wim" or ".esd")
            {
                string ponto = Path.Combine(Path.GetTempPath(), "PRONTO_Mount_" + DateTime.Now.ToString("HHmmss"));
                Directory.CreateDirectory(ponto);
                status("Montando imagem .WIM em pasta temporária (somente leitura)...");

                int code = await ExecutarProcessoComSaidaAsync("dism.exe", $"/Mount-Image /ImageFile:\"{caminhoArquivo}\" /Index:1 /MountDir:\"{ponto}\" /ReadOnly", _ => { }, CancellationToken.None);
                if (code != 0)
                    throw new Exception($"Não foi possível montar a imagem .WIM (código DISM {code}).");

                _montagemAtual = new MontagemImagemAtiva
                {
                    CaminhoImagem = caminhoArquivo,
                    Tipo = "WIM",
                    PontoMontagem = ponto
                };
                RegistrarLog("EXPLORADOR_IMG", $"Montada imagem WIM em {ponto}");
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{ponto}\"", UseShellExecute = true });
                return _montagemAtual;
            }

            throw new NotSupportedException("Formato não suportado. Escolha um arquivo .VHDX, .VHD ou .WIM.");
        }

        public static async Task DesmontarImagemAtualAsync()
        {
            if (_montagemAtual == null) return;
            var m = _montagemAtual;
            _montagemAtual = null;

            await Task.Run(async () =>
            {
                try
                {
                    if (m.Tipo == "VHDX")
                    {
                        ExecutarPowerShell($"Dismount-DiskImage -ImagePath '{m.CaminhoImagem.Replace("'", "''")}' -ErrorAction SilentlyContinue", 12000);
                    }
                    else if (m.Tipo == "WIM")
                    {
                        await ExecutarProcessoComSaidaAsync("dism.exe", $"/Unmount-Image /MountDir:\"{m.PontoMontagem}\" /Discard", _ => { }, CancellationToken.None);
                        try { if (Directory.Exists(m.PontoMontagem)) Directory.Delete(m.PontoMontagem, true); } catch { }
                    }
                    RegistrarLog("EXPLORADOR_IMG", $"Imagem desmontada com sucesso: {m.PontoMontagem}");
                }
                catch { }
            });
        }

        // =========================================================================
        // 7. FERRAMENTAS EXTRAS: MÍDIA BOOTÁVEL WINRE, WINRE & LIMPEZA PROFUNDA
        // =========================================================================
        public static async Task CriarMidiaBootavelWinReAsync(int numeroDiscoUsb, Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            var discos = await ListarDiscosFisicosAsync();
            var usb = discos.FirstOrDefault(d => d.Numero == numeroDiscoUsb)
                ?? throw new Exception("Disco USB não encontrado.");

            if (usb.EhSistema)
                throw new InvalidOperationException("O disco selecionado é o disco do sistema. Escolha um pendrive USB.");

            string winreOrigem = @"C:\Windows\System32\Recovery\Winre.wim";
            if (!File.Exists(winreOrigem))
                throw new FileNotFoundException("O arquivo Winre.wim não foi localizado em C:\\Windows\\System32\\Recovery\\. Habilite o WinRE antes ou verifique o sistema.");

            string letraUsb = EscolherLetraLivre('U');
            RegistrarLog("MIDIA_WINRE", $"Preparando mídia bootável WinRE no Disco {usb.Numero} ({usb.Modelo})");

            status($"1/4 • Formatando pendrive (Disco {usb.Numero}) como FAT32 bootável...");
            progresso(15);

            string dp = $@"
select disk {usb.Numero}
clean
convert mbr
create partition primary
format quick fs=fat32 label=""PRONTO_RE""
active
assign letter={letraUsb}
exit
";
            await ExecutarDiskpartAsync(dp);

            ct.ThrowIfCancellationRequested();
            status($"2/4 • Copiando ambiente de recuperação WinRE e arquivos de boot para {letraUsb}:\\...");
            progresso(45);

            string dirSources = $"{letraUsb}:\\sources";
            string dirBoot = $"{letraUsb}:\\boot";
            string dirEfiBoot = $"{letraUsb}:\\EFI\\Boot";
            string dirEfiMs = $"{letraUsb}:\\EFI\\Microsoft\\Boot";

            Directory.CreateDirectory(dirSources);
            Directory.CreateDirectory(dirBoot);
            Directory.CreateDirectory(dirEfiBoot);
            Directory.CreateDirectory(dirEfiMs);

            await Task.Run(() =>
            {
                File.Copy(winreOrigem, Path.Combine(dirSources, "boot.wim"), overwrite: true);

                string bootEfi = @"C:\Windows\Boot\EFI\bootmgfw.efi";
                if (File.Exists(bootEfi))
                    File.Copy(bootEfi, Path.Combine(dirEfiBoot, "bootx64.efi"), overwrite: true);

                string bootSdi = @"C:\Windows\Boot\DVD\EFI\boot.sdi";
                if (!File.Exists(bootSdi)) bootSdi = @"C:\Windows\System32\boot.sdi";
                if (File.Exists(bootSdi))
                    File.Copy(bootSdi, Path.Combine(dirBoot, "boot.sdi"), overwrite: true);
            }, ct);

            status("3/4 • Gerando configuração BCD para boot UEFI...");
            progresso(75);

            string bcdPath = Path.Combine(dirEfiMs, "BCD");
            await ExecutarProcessoComSaidaAsync("bcdedit.exe", $"/createstore \"{bcdPath}\"", _ => { }, ct);
            await ExecutarProcessoComSaidaAsync("bcdedit.exe", $"/store \"{bcdPath}\" /create {{bootmgr}} /d \"PRONTO Recovery\"", _ => { }, ct);
            await ExecutarProcessoComSaidaAsync("bcdedit.exe", $"/store \"{bcdPath}\" /create {{ramdiskoptions}} /d \"Ramdisk\"", _ => { }, ct);
            await ExecutarProcessoComSaidaAsync("bcdedit.exe", $"/store \"{bcdPath}\" /set {{ramdiskoptions}} ramdisksdidevice boot", _ => { }, ct);
            await ExecutarProcessoComSaidaAsync("bcdedit.exe", $"/store \"{bcdPath}\" /set {{ramdiskoptions}} ramdisksdipath \\boot\\boot.sdi", _ => { }, ct);

            string psBcd = $@"
$out = bcdedit /store '{bcdPath}' /create /d 'PRONTO WinRE' /application osloader
if ($out -match '\{{[0-9a-fA-F-]+\}}') {{
    $id = $matches[0]
    bcdedit /store '{bcdPath}' /set $id device 'ramdisk=[boot]\sources\boot.wim,{{ramdiskoptions}}'
    bcdedit /store '{bcdPath}' /set $id osdevice 'ramdisk=[boot]\sources\boot.wim,{{ramdiskoptions}}'
    bcdedit /store '{bcdPath}' /set $id path \Windows\System32\Boot\winload.efi
    bcdedit /store '{bcdPath}' /set $id systemroot \Windows
    bcdedit /store '{bcdPath}' /set $id winpe yes
    bcdedit /store '{bcdPath}' /set $id detecthal yes
    bcdedit /store '{bcdPath}' /displayorder $id /addlast
    bcdedit /store '{bcdPath}' /timeout 5
}}
";
            ExecutarPowerShell(psBcd, 15000);

            status("4/4 • Copiando PRONTO.exe portátil para a raiz do pendrive...");
            progresso(90);

            try
            {
                string? exeAtual = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exeAtual) && File.Exists(exeAtual))
                    File.Copy(exeAtual, Path.Combine($"{letraUsb}:\\", "PRONTO.exe"), overwrite: true);
            }
            catch { }

            progresso(100);
            RegistrarLog("MIDIA_WINRE", $"Pendrive de recuperação PRONTO_RE criado com sucesso em {letraUsb}:\\");
        }

        public static async Task<string> ConsultarStatusWinReAsync()
        {
            return await Task.Run(() =>
            {
                string saida = ExecutarProcessoSimples("reagentc.exe", "/info", 8000);
                return string.IsNullOrWhiteSpace(saida) ? "Não foi possível consultar o WinRE." : saida.Trim();
            });
        }

        public static async Task<string> HabilitarWinReAsync()
        {
            return await Task.Run(() =>
            {
                string saida = ExecutarProcessoSimples("reagentc.exe", "/enable", 12000);
                RegistrarLog("WINRE", "Solicitada ativação do Ambiente de Recuperação.");
                return string.IsNullOrWhiteSpace(saida) ? "Comando executado." : saida.Trim();
            });
        }

        public static void ReiniciarNoWinRe()
        {
            RegistrarLog("WINRE", "Reinicialização para o Ambiente de Recuperação (WinRE) iniciada.");
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/r /o /f /t 0",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }

        public static async Task<string> ExecutarLimpezaProfundaArmazenamentoAsync(Action<string> status, Action<int> progresso, CancellationToken ct)
        {
            long bytesLiberados = 0;
            RegistrarLog("LIMPEZA_DISCO", "Iniciando limpeza profunda de disco e componentes WinSxS.");

            status("1/3 • Limpando arquivos temporários e cache do Windows Update...");
            progresso(20);

            await Task.Run(() =>
            {
                string[] pastas = { Path.GetTempPath(), @"C:\Windows\Temp", @"C:\Windows\SoftwareDistribution\Download" };
                foreach (string pasta in pastas)
                {
                    if (!Directory.Exists(pasta)) continue;
                    foreach (string arq in Directory.EnumerateFiles(pasta, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                    {
                        if (ct.IsCancellationRequested) break;
                        try
                        {
                            long len = new FileInfo(arq).Length;
                            File.Delete(arq);
                            bytesLiberados += len;
                        }
                        catch { }
                    }
                }
            }, ct);

            status("2/3 • Otimizando repositório de componentes WinSxS (DISM)...");
            progresso(55);
            await ExecutarProcessoComSaidaAsync("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", _ => { }, ct);

            status("3/3 • Gerando resumo de armazenamento dos volumes...");
            progresso(90);

            var sb = new StringBuilder();
            sb.AppendLine($"Espaço liberado em caches temporários: {bytesLiberados / (1024.0 * 1024.0):0.0} MB");
            sb.AppendLine("Limpeza WinSxS (DISM /StartComponentCleanup): Concluída");
            sb.AppendLine();
            sb.AppendLine("=== VOLUMES DETECTADOS ===");
            foreach (var v in ListarVolumesParticoes())
                sb.AppendLine($"• {v}");

            progresso(100);
            RegistrarLog("LIMPEZA_DISCO", $"Concluída ({bytesLiberados / (1024.0 * 1024.0):0.0} MB liberados em cache + WinSxS).");
            return sb.ToString();
        }

        // =========================================================================
        // 8. HELPERS DE SNAPSHOT VSS, DISKPART E PROCESSOS
        // =========================================================================
        private static async Task<(string ShadowId, string LinkPath)> CriarSnapshotVssComLinkAsync(string volumeRoot)
        {
            return await Task.Run(() =>
            {
                string vol = volumeRoot.EndsWith("\\") ? volumeRoot : volumeRoot + "\\";
                string link = Path.Combine(Path.GetTempPath(), $"PRONTO_VSS_{Guid.NewGuid():N}");

                string ps = $@"
$ErrorActionPreference = 'Stop'
$r = (Get-WmiObject -List Win32_ShadowCopy).Create('{vol}', 'ClientAccessible')
if ($r.ReturnValue -ne 0) {{ throw ('VSS falhou: ' + $r.ReturnValue) }}
$sc = Get-WmiObject Win32_ShadowCopy | Where-Object {{ $_.ID -eq $r.ShadowID }}
$dev = $sc.DeviceObject + '\'
cmd /c mklink /d '{link}' ""$dev"" | Out-Null
[PSCustomObject]@{{ Id = $r.ShadowID; Link = '{link}' }} | ConvertTo-Json -Compress
";
                string json = ExecutarPowerShell(ps, 25000).Trim();
                if (string.IsNullOrWhiteSpace(json) || !json.StartsWith("{"))
                    throw new Exception("Não foi possível criar snapshot VSS. Verifique se o serviço 'Cópias de Sombra de Volume' (VSS) está ativo.");

                using var doc = JsonDocument.Parse(json);
                string id = doc.RootElement.GetProperty("Id").GetString() ?? "";
                string lnk = doc.RootElement.GetProperty("Link").GetString() ?? link;
                return (id, lnk);
            });
        }

        private static void RemoverSnapshotVssELink(string? shadowId, string? linkPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(linkPath) && Directory.Exists(linkPath))
                    ExecutarProcessoSimples("cmd.exe", $"/c rmdir \"{linkPath}\"", 5000);
            }
            catch { }

            try
            {
                if (!string.IsNullOrWhiteSpace(shadowId))
                    ExecutarPowerShell($"Get-WmiObject Win32_ShadowCopy | Where-Object {{ $_.ID -eq '{shadowId}' }} | ForEach-Object {{ $_.Delete() }}", 10000);
            }
            catch { }
        }

        private static async Task ExecutarDiskpartAsync(string script)
        {
            string arq = Path.Combine(Path.GetTempPath(), $"pronto_dp_{Guid.NewGuid():N}.txt");
            try
            {
                await File.WriteAllTextAsync(arq, script, Encoding.ASCII);
                int code = await ExecutarProcessoComSaidaAsync("diskpart.exe", $"/s \"{arq}\"", _ => { }, CancellationToken.None);
                if (code != 0)
                    throw new Exception($"diskpart encerrou com código {code}.");
            }
            finally
            {
                try { if (File.Exists(arq)) File.Delete(arq); } catch { }
            }
        }

        private static string EscolherLetraLivre(char preferida, string? evitar = null)
        {
            var usadas = new HashSet<string>(DriveInfo.GetDrives().Select(d => d.Name.Substring(0, 1)), StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(evitar)) usadas.Add(evitar);

            if (!usadas.Contains(preferida.ToString()))
                return preferida.ToString();

            for (char c = 'Z'; c >= 'G'; c--)
            {
                if (!usadas.Contains(c.ToString()))
                    return c.ToString();
            }
            return "X";
        }

        private static int CopiarDiretorioRecursivo(string origem, string destino, CancellationToken ct)
        {
            int copiados = 0;
            Directory.CreateDirectory(destino);
            var opcoes = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };

            foreach (string arq in Directory.EnumerateFiles(origem, "*", opcoes))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    string rel = Path.GetRelativePath(origem, arq);
                    string alvo = Path.Combine(destino, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                    File.Copy(arq, alvo, overwrite: true);
                    copiados++;
                }
                catch { }
            }
            return copiados;
        }

        private static int ExtrairPorcentagem(string texto)
        {
            int idx = texto.IndexOf('%');
            if (idx <= 0) return -1;

            int inicio = idx - 1;
            while (inicio >= 0 && (char.IsDigit(texto[inicio]) || texto[inicio] == '.' || texto[inicio] == ','))
                inicio--;

            string numStr = texto.Substring(inicio + 1, idx - inicio - 1).Replace(',', '.');
            return double.TryParse(numStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
                ? (int)Math.Round(v)
                : -1;
        }

        private static string SanitizarNome(string nome)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                nome = nome.Replace(c, '_');
            return string.IsNullOrWhiteSpace(nome) ? "Backup_PRONTO" : nome.Trim();
        }

        private static async Task<int> ExecutarProcessoComSaidaAsync(string exe, string args, Action<string> onLine, CancellationToken ct)
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    WorkingDirectory = Path.GetTempPath(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };

            p.OutputDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };

            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            using var reg = ct.Register(() =>
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
            });

            await p.WaitForExitAsync(ct);
            return p.ExitCode;
        }

        private static string ExecutarPowerShell(string script, int timeoutMs)
        {
            string b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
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
                string saida = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                }
                return saida;
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    /// <summary>
    /// Monitor de sincronização em tempo real baseado em FileSystemWatcher nativo.
    /// </summary>
    public sealed class RealtimeSyncWatcher : IDisposable
    {
        private FileSystemWatcher? _watcher;
        private string _origem = string.Empty;
        private string _destino = string.Empty;
        private Action<string>? _onEvento;

        public bool Ativo => _watcher != null && _watcher.EnableRaisingEvents;
        public string Resumo => Ativo ? $"{Path.GetFileName(_origem)} → {_destino}" : string.Empty;

        public void Iniciar(string origem, string destino, Action<string> onEvento)
        {
            Parar();
            Directory.CreateDirectory(destino);
            _origem = origem;
            _destino = destino;
            _onEvento = onEvento;

            _watcher = new FileSystemWatcher(origem)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true
            };

            _watcher.Created += (_, e) => CopiarItemAsync(e.FullPath, "Criado");
            _watcher.Changed += (_, e) => CopiarItemAsync(e.FullPath, "Atualizado");
            _watcher.Renamed += (_, e) => CopiarItemAsync(e.FullPath, "Renomeado");
            _watcher.Deleted += (_, e) => RemoverItemAsync(e.FullPath);

            BackupEngineService.RegistrarLog("SYNC_TEMPO_REAL", $"Monitor iniciado: {origem} → {destino}");
        }

        public void Parar()
        {
            if (_watcher != null)
            {
                try
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.Dispose();
                }
                catch { }
                _watcher = null;
                BackupEngineService.RegistrarLog("SYNC_TEMPO_REAL", "Monitor em tempo real encerrado.");
            }
        }

        private void CopiarItemAsync(string caminhoOrigem, string acao)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250);
                    string rel = Path.GetRelativePath(_origem, caminhoOrigem);
                    string alvo = Path.Combine(_destino, rel);

                    if (Directory.Exists(caminhoOrigem))
                    {
                        Directory.CreateDirectory(alvo);
                    }
                    else if (File.Exists(caminhoOrigem))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                        File.Copy(caminhoOrigem, alvo, overwrite: true);
                        _onEvento?.Invoke($"[{DateTime.Now:HH:mm:ss}] {acao}: {rel}");
                    }
                }
                catch { }
            });
        }

        private void RemoverItemAsync(string caminhoOrigem)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    string rel = Path.GetRelativePath(_origem, caminhoOrigem);
                    string alvo = Path.Combine(_destino, rel);
                    if (File.Exists(alvo))
                    {
                        File.Delete(alvo);
                        _onEvento?.Invoke($"[{DateTime.Now:HH:mm:ss}] Removido: {rel}");
                    }
                    else if (Directory.Exists(alvo))
                    {
                        Directory.Delete(alvo, true);
                    }
                }
                catch { }
            });
        }

        public void Dispose() => Parar();
    }
}
