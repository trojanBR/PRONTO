using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PRONTO
{
    public enum SistemaAlvo { Windows, Linux }

    public class DiscoAlvoInfo
    {
        public int Numero { get; set; }
        public string Modelo { get; set; } = string.Empty;
        public string Barramento { get; set; } = string.Empty;
        public long TamanhoGB { get; set; }
        public override string ToString() => $"Disco {Numero} - {Modelo} ({TamanhoGB} GB) [{Barramento}]";
    }

    public class ParticaoAlvoInfo
    {
        public char Letra { get; set; }
        public string Rotulo { get; set; } = string.Empty;
        public double TamanhoGB { get; set; }
        public string Tipo { get; set; } = string.Empty;

        public override string ToString()
        {
            string nome = string.IsNullOrWhiteSpace(Rotulo) ? "Sem Rótulo" : Rotulo;
            return $"{Letra}:\\ [{nome}] - {TamanhoGB:0.0} GB ({Tipo})";
        }
    }

    public class EdicaoIsoInfo
    {
        public int Indice { get; set; }
        public string Nome { get; set; } = string.Empty;
        public bool EhWindows11 => Nome.Contains("Windows 11", StringComparison.OrdinalIgnoreCase);
        public bool EhWindows7 => Nome.Contains("Windows 7", StringComparison.OrdinalIgnoreCase);
        public override string ToString() => $"{Indice} - {Nome}";
    }

    public class WindowsDeployer
    {
        public static List<ParticaoAlvoInfo> ListarParticoesDisponiveis()
        {
            var lista = new List<ParticaoAlvoInfo>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;

                    char letra = char.ToUpperInvariant(drive.Name[0]);
                    if (letra == 'C') continue;

                    lista.Add(new ParticaoAlvoInfo
                    {
                        Letra = letra,
                        Rotulo = drive.VolumeLabel,
                        TamanhoGB = drive.TotalSize / (1024.0 * 1024.0 * 1024.0),
                        Tipo = drive.DriveType == DriveType.Removable ? "USB" : "EXTERNO / PARTIÇÃO"
                    });
                }
                catch { }
            }
            return lista;
        }

        public static List<DiscoAlvoInfo> ListarDiscosDisponiveis()
        {
            var lista = new List<DiscoAlvoInfo>();
            string psCmd =
                "$sys = (Get-Partition -DriveLetter C -ErrorAction SilentlyContinue).DiskNumber; " +
                "if ($null -eq $sys) { $sys = 0 }; " +
                "Get-CimInstance Win32_DiskDrive | Where-Object { $_.Index -ne $sys -and $_.Size -gt 0 } | " +
                "ForEach-Object { '{0}|{1}|{2}|{3}' -f $_.Index, $_.Model, $_.InterfaceType, $_.Size }";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return lista;

            string saida = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();

            foreach (string linha in saida.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] partes = linha.Split('|');
                if (partes.Length == 4 &&
                    int.TryParse(partes[0].Trim(), out int numero) &&
                    long.TryParse(partes[3].Trim(), out long bytes))
                {
                    lista.Add(new DiscoAlvoInfo
                    {
                        Numero = numero,
                        Modelo = string.IsNullOrWhiteSpace(partes[1]) ? "Disco Externo" : partes[1].Trim(),
                        Barramento = string.IsNullOrWhiteSpace(partes[2]) ? "EXTERNO" : partes[2].Trim().ToUpperInvariant(),
                        TamanhoGB = bytes / (1024 * 1024 * 1024)
                    });
                }
            }
            return lista;
        }

        private static char ObterUmaLetraLivre()
        {
            var usadas = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
            for (char c = 'Z'; c >= 'E'; c--)
            {
                if (!usadas.Contains(c)) return c;
            }
            throw new Exception("Não há letra de unidade livre disponível para montar a partição EFI.");
        }

        public async Task<(string CaminhoImagem, List<EdicaoIsoInfo> Edicoes)> MontarIsoWindowsEListarEdicoesAsync(string caminhoIso)
        {
            string isoEscapada = caminhoIso.Replace("'", "''");
            string psCmd = "(Mount-DiskImage -ImagePath '" + isoEscapada + "' -PassThru | Get-Volume).DriveLetter";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new Exception("Falha ao iniciar o PowerShell.");
            string letra = (await proc.StandardOutput.ReadToEndAsync()).Trim();
            await proc.WaitForExitAsync();

            if (string.IsNullOrEmpty(letra))
                throw new Exception("Não foi possível montar a ISO selecionada.");

            string wim = letra + ":\\sources\\install.wim";
            string esd = letra + ":\\sources\\install.esd";
            string? imagemFinal = File.Exists(wim) ? wim : (File.Exists(esd) ? esd : null);

            if (imagemFinal == null)
                throw new Exception("Arquivo install.wim ou install.esd não encontrado na ISO.");

            var edicoes = new List<EdicaoIsoInfo>();
            var dismPsi = new ProcessStartInfo
            {
                FileName = "dism.exe",
                Arguments = "/Get-WimInfo /WimFile:\"" + imagemFinal + "\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var dismProc = Process.Start(dismPsi) ?? throw new Exception("Falha ao iniciar o DISM.");
            string saida = await dismProc.StandardOutput.ReadToEndAsync();
            await dismProc.WaitForExitAsync();

            if (dismProc.ExitCode == 740)
                throw new Exception("Execute o PRONTO (ou o Visual Studio) como Administrador para ler as edições da ISO.");

            var matches = Regex.Matches(saida, @"(?:Index|\S*ndice)\s*:\s*(\d+)\s*[\r\n]+\s*(?:Name|Nome)\s*:\s*(.+)");
            foreach (Match m in matches)
            {
                edicoes.Add(new EdicaoIsoInfo
                {
                    Indice = int.Parse(m.Groups[1].Value),
                    Nome = m.Groups[2].Value.Trim()
                });
            }

            if (edicoes.Count == 0)
                throw new Exception("Nenhuma edição encontrada na ISO. Verifique se está rodando como Administrador.");

            return (imagemFinal, edicoes);
        }

        public async Task DesmontarIsoAsync(string? caminhoIso)
        {
            if (string.IsNullOrWhiteSpace(caminhoIso)) return;
            string isoEscapada = caminhoIso.Replace("'", "''");
            await RodarComandoAsync("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Dismount-DiskImage -ImagePath '" + isoEscapada + "'\"");
        }

        public async Task InstalarWindowsNaParticaoAsync(
            char letraParticao,
            string caminhoImagemWimOuEsd,
            EdicaoIsoInfo edicao,
            bool usarUefi,
            string usuario,
            string senha,
            IProgress<int>? progresso,
            Action<string>? statusLog)
        {
            letraParticao = char.ToUpperInvariant(letraParticao);
            if (letraParticao == 'C')
                throw new Exception("Operação bloqueada: não é permitido formatar a partição C:\\.");

            string winDrive = letraParticao + ":\\";

            statusLog?.Invoke($"Formatando apenas a partição {letraParticao}:\\ em NTFS...");
            await FormatarApenasParticaoAsync(letraParticao, !usarUefi);
            progresso?.Report(10);

            statusLog?.Invoke($"Aplicando {edicao.Nome} em {winDrive}...");
            await AplicarImagemDismAsync(caminhoImagemWimOuEsd, edicao.Indice, winDrive, p =>
            {
                progresso?.Report(10 + (int)(p * 0.80));
            });

            if (!string.IsNullOrWhiteSpace(usuario) || edicao.EhWindows11)
            {
                statusLog?.Invoke(edicao.EhWindows11
                    ? "Configurando usuário/senha e aplicando bypass TPM 2.0 / Secure Boot..."
                    : "Configurando usuário e senha automáticos (unattend.xml)...");
                InjetarUnattendXml(winDrive, usuario, senha ?? string.Empty, edicao.EhWindows11);
            }
            progresso?.Report(95);

            if (usarUefi)
            {
                statusLog?.Invoke("Localizando partição EFI do disco para gravar boot UEFI...");
                await GravarBootUefiNaParticaoEfiExistenteAsync(letraParticao);
            }
            else
            {
                statusLog?.Invoke($"Gravando setor de boot Legacy (MBR) em {letraParticao}:\\...");
                await RodarComandoAsync("bcdboot.exe", $"{letraParticao}:\\Windows /s {letraParticao}: /f BIOS");
            }

            progresso?.Report(100);
            statusLog?.Invoke($"Windows instalado em {letraParticao}:\\ preservando as demais partições!");
        }

        public async Task GravarLinuxNoUsbAsync(
            int numeroDisco,
            string caminhoIsoLinux,
            IProgress<int>? progresso,
            Action<string>? statusLog)
        {
            statusLog?.Invoke($"Limpando Disco {numeroDisco} para gravação RAW...");
            await LimparDiscoParaRawAsync(numeroDisco);
            progresso?.Report(5);

            statusLog?.Invoke("Gravando imagem ISO Linux no disco USB (modo DD)...");
            string dispositivoFisico = @"\\.\PhysicalDrive" + numeroDisco;

            await Task.Run(() =>
            {
                using var origem = new FileStream(caminhoIsoLinux, FileMode.Open, FileAccess.Read, FileShare.Read, 4 * 1024 * 1024);
                using var destino = new FileStream(dispositivoFisico, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 4 * 1024 * 1024, FileOptions.WriteThrough);

                long totalBytes = origem.Length;
                long gravados = 0;
                byte[] buffer = new byte[4 * 1024 * 1024];
                int ultimoPct = 5;

                int lidos;
                while ((lidos = origem.Read(buffer, 0, buffer.Length)) > 0)
                {
                    int paraGravar = lidos;
                    int resto = lidos % 512;
                    if (resto != 0)
                    {
                        paraGravar = lidos + (512 - resto);
                        Array.Clear(buffer, lidos, 512 - resto);
                    }

                    destino.Write(buffer, 0, paraGravar);
                    gravados += lidos;

                    int pct = 5 + (int)((gravados / (double)totalBytes) * 95.0);
                    if (pct > ultimoPct && pct <= 99)
                    {
                        ultimoPct = pct;
                        progresso?.Report(pct);
                    }
                }
                destino.Flush();
            });

            progresso?.Report(100);
            statusLog?.Invoke("ISO Linux gravada com sucesso! Disco pronto para dar boot.");
        }

        private static async Task FormatarApenasParticaoAsync(char letra, bool marcarAtiva)
        {
            string scriptPath = Path.Combine(Path.GetTempPath(), $"pronto_fmt_{Guid.NewGuid():N}.txt");
            var sb = new StringBuilder();
            sb.AppendLine($"select volume {letra}");
            sb.AppendLine("format quick fs=ntfs label=Windows");
            if (marcarAtiva) sb.AppendLine("active");

            try
            {
                await File.WriteAllTextAsync(scriptPath, sb.ToString());
                await RodarComandoAsync("diskpart.exe", "/s \"" + scriptPath + "\"");
            }
            finally
            {
                if (File.Exists(scriptPath)) File.Delete(scriptPath);
            }
        }

        private static async Task GravarBootUefiNaParticaoEfiExistenteAsync(char letraWindows)
        {
            string psCmd =
                "$d = (Get-Partition -DriveLetter " + letraWindows + ").DiskNumber; " +
                "$e = Get-Partition -DiskNumber $d | Where-Object { $_.GptType -eq '{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}' } | Select-Object -First 1; " +
                "if ($null -ne $e) { '{0}|{1}' -f $d, $e.PartitionNumber }";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + psCmd + "\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new Exception("Falha ao localizar a partição EFI.");
            string saida = (await proc.StandardOutput.ReadToEndAsync()).Trim();
            await proc.WaitForExitAsync();

            string[] partes = saida.Split('|');
            if (partes.Length != 2 || !int.TryParse(partes[0], out int diskNum) || !int.TryParse(partes[1], out int efiPartNum))
                throw new Exception("Nenhuma partição EFI (GPT) encontrada neste HD. Desmarque 'Modo UEFI (GPT)' para Legacy (MBR).");

            char letraEfiTemp = ObterUmaLetraLivre();
            string scriptAssign = Path.Combine(Path.GetTempPath(), $"pronto_efi_in_{Guid.NewGuid():N}.txt");
            string scriptRemove = Path.Combine(Path.GetTempPath(), $"pronto_efi_out_{Guid.NewGuid():N}.txt");

            try
            {
                var sbIn = new StringBuilder();
                sbIn.AppendLine($"select disk {diskNum}");
                sbIn.AppendLine($"select partition {efiPartNum}");
                sbIn.AppendLine($"assign letter={letraEfiTemp}");
                await File.WriteAllTextAsync(scriptAssign, sbIn.ToString());
                await RodarComandoAsync("diskpart.exe", "/s \"" + scriptAssign + "\"");

                await RodarComandoAsync("bcdboot.exe", $"{letraWindows}:\\Windows /s {letraEfiTemp}: /f UEFI");
            }
            finally
            {
                try
                {
                    var sbOut = new StringBuilder();
                    sbOut.AppendLine($"select disk {diskNum}");
                    sbOut.AppendLine($"select partition {efiPartNum}");
                    sbOut.AppendLine($"remove letter={letraEfiTemp}");
                    await File.WriteAllTextAsync(scriptRemove, sbOut.ToString());
                    await RodarComandoAsync("diskpart.exe", "/s \"" + scriptRemove + "\"");
                }
                catch { }

                if (File.Exists(scriptAssign)) File.Delete(scriptAssign);
                if (File.Exists(scriptRemove)) File.Delete(scriptRemove);
            }
        }

        private static async Task LimparDiscoParaRawAsync(int disco)
        {
            string scriptPath = Path.Combine(Path.GetTempPath(), $"pronto_raw_{Guid.NewGuid():N}.txt");
            var sb = new StringBuilder();
            sb.AppendLine($"select disk {disco}");
            sb.AppendLine("clean");
            sb.AppendLine("online disk noerr");
            sb.AppendLine("attributes disk clear readonly noerr");

            try
            {
                await File.WriteAllTextAsync(scriptPath, sb.ToString());
                await RodarComandoAsync("diskpart.exe", "/s \"" + scriptPath + "\"");
            }
            finally
            {
                if (File.Exists(scriptPath)) File.Delete(scriptPath);
            }
        }

        private static async Task AplicarImagemDismAsync(string imagem, int index, string destino, Action<int> onPercent)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "dism.exe",
                Arguments = "/Apply-Image /ImageFile:\"" + imagem + "\" /Index:" + index + " /ApplyDir:" + destino.TrimEnd('\\') + "\\",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new Exception("Falha ao iniciar o DISM.");
            var regex = new Regex(@"(\d{1,3})\.\d%");

            string? linha;
            while ((linha = await proc.StandardOutput.ReadLineAsync()) != null)
            {
                if (string.IsNullOrEmpty(linha)) continue;
                var match = regex.Match(linha);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int pct))
                    onPercent?.Invoke(pct);
            }

            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0)
                throw new Exception($"Erro no DISM (Código {proc.ExitCode}). Verifique se a ISO é válida.");
        }

        private static void InjetarUnattendXml(string driveDestino, string usuario, string senha, bool bypassWin11)
        {
            string pantherDir = Path.Combine(driveDestino, "Windows", "Panther");
            Directory.CreateDirectory(pantherDir);

            var sb = new StringBuilder();
            sb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
            sb.AppendLine("<unattend xmlns='urn:schemas-microsoft-com:unattend' xmlns:wcm='http://schemas.microsoft.com/WMIConfig/2002/State'>");
            sb.AppendLine("  <settings pass='specialize'>");
            sb.AppendLine("    <component name='Microsoft-Windows-Deployment' processorArchitecture='amd64' publicKeyToken='31bf3856ad364e35' language='neutral' versionScope='nonSxS'>");

            if (bypassWin11)
            {
                sb.AppendLine("      <RunSynchronous>");
                sb.AppendLine("        <RunSynchronousCommand wcm:action='add'>");
                sb.AppendLine("          <Order>1</Order>");
                sb.AppendLine("          <Path>reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassTPMCheck /t REG_DWORD /d 1 /f</Path>");
                sb.AppendLine("        </RunSynchronousCommand>");
                sb.AppendLine("        <RunSynchronousCommand wcm:action='add'>");
                sb.AppendLine("          <Order>2</Order>");
                sb.AppendLine("          <Path>reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassSecureBootCheck /t REG_DWORD /d 1 /f</Path>");
                sb.AppendLine("        </RunSynchronousCommand>");
                sb.AppendLine("      </RunSynchronous>");
            }

            sb.AppendLine("    </component>");
            sb.AppendLine("  </settings>");
            sb.AppendLine("  <settings pass='oobeSystem'>");
            sb.AppendLine("    <component name='Microsoft-Windows-International-Core' processorArchitecture='amd64' publicKeyToken='31bf3856ad364e35' language='neutral' versionScope='nonSxS'>");
            sb.AppendLine("      <InputLocale>0416:00010416</InputLocale>");
            sb.AppendLine("      <SystemLocale>pt-BR</SystemLocale>");
            sb.AppendLine("      <UILanguage>pt-BR</UILanguage>");
            sb.AppendLine("      <UserLocale>pt-BR</UserLocale>");
            sb.AppendLine("    </component>");
            sb.AppendLine("    <component name='Microsoft-Windows-Shell-Setup' processorArchitecture='amd64' publicKeyToken='31bf3856ad364e35' language='neutral' versionScope='nonSxS'>");
            sb.AppendLine("      <OOBE>");
            sb.AppendLine("        <HideEULAPage>true</HideEULAPage>");
            sb.AppendLine("        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>");
            sb.AppendLine("        <HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE>");
            sb.AppendLine("        <ProtectYourPC>3</ProtectYourPC>");
            sb.AppendLine("      </OOBE>");

            if (!string.IsNullOrWhiteSpace(usuario))
            {
                string userXml = System.Security.SecurityElement.Escape(usuario) ?? usuario;
                string passXml = System.Security.SecurityElement.Escape(senha) ?? senha;

                sb.AppendLine("      <UserAccounts>");
                sb.AppendLine("        <LocalAccounts>");
                sb.AppendLine("          <LocalAccount wcm:action='add'>");
                sb.AppendLine($"            <Name>{userXml}</Name>");
                sb.AppendLine($"            <DisplayName>{userXml}</DisplayName>");
                sb.AppendLine("            <Group>Administrators</Group>");
                sb.AppendLine("            <Password>");
                sb.AppendLine($"              <Value>{passXml}</Value>");
                sb.AppendLine("              <PlainText>true</PlainText>");
                sb.AppendLine("            </Password>");
                sb.AppendLine("          </LocalAccount>");
                sb.AppendLine("        </LocalAccounts>");
                sb.AppendLine("      </UserAccounts>");
            }

            sb.AppendLine("    </component>");
            sb.AppendLine("  </settings>");
            sb.AppendLine("</unattend>");

            File.WriteAllText(Path.Combine(pantherDir, "unattend.xml"), sb.ToString(), Encoding.UTF8);
        }

        private static async Task RodarComandoAsync(string exe, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var p = Process.Start(psi) ?? throw new Exception($"Falha ao iniciar {exe}.");
            await p.WaitForExitAsync();
            if (p.ExitCode != 0)
                throw new Exception($"Falha ao executar {exe} (Código {p.ExitCode}).");
        }
    }
}