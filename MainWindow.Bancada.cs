using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Point = System.Windows.Point;

namespace program1_0
{
    public partial class MainWindow
    {
        // =========================================================================
        // 1. SAÚDE DA BATERIA (NOTEBOOKS)
        // =========================================================================
        private bool _lendoBateria;

        private void BtnAbrirModalBateria_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalFluido(ModalBateria, EscalaModalBateria);
            _ = AtualizarLeituraBateriaAsync();
        }

        private void FecharModalBateria_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalBateria, EscalaModalBateria);

        private void BtnAtualizarBateria_Click(object sender, RoutedEventArgs e)
            => _ = AtualizarLeituraBateriaAsync();

        private async Task AtualizarLeituraBateriaAsync()
        {
            if (_lendoBateria) return;
            _lendoBateria = true;

            try
            {
                BtnAtualizarBateria.IsEnabled = false;
                BtnExportarRelatorioBateria.IsEnabled = false;
                TxtBateriaSubtitulo.Text = "Lendo controlador ACPI / WMI...";
                TxtBateriaClassificacao.Text = "Analisando...";

                var info = await BancadaDiagnosticsService.ConsultarSaudeBateriaAsync();

                var cor = (Color)ColorConverter.ConvertFromString(info.CorHex);
                var brush = new SolidColorBrush(cor);
                var brushBg = new SolidColorBrush(Color.FromArgb(0x22, cor.R, cor.G, cor.B));
                var brushBorda = new SolidColorBrush(Color.FromArgb(0x70, cor.R, cor.G, cor.B));

                TxtIconeBateriaHero.Foreground = brush;
                GlowIconeBateria.Color = cor;
                TxtBateriaSaudePct.Foreground = brush;
                BarraSaudeBateria.Foreground = brush;
                BadgeBateriaStatus.Background = brushBg;
                BadgeBateriaStatus.BorderBrush = brushBorda;
                TxtBateriaClassificacao.Foreground = brush;
                TxtBateriaClassificacao.Text = info.Classificacao;
                TxtBateriaResumo.Text = info.Resumo;

                if (!info.PossuiBateria)
                {
                    TxtBateriaSubtitulo.Text = "Desktop ou bateria não instalada";
                    TxtBateriaSaudePct.Text = "AC";
                    BarraSaudeBateria.Value = 100;
                    TxtBateriaCapProjeto.Text = "N/D";
                    TxtBateriaCapAtual.Text = "N/D";
                    TxtBateriaDesgasteCiclos.Text = "Sem bateria";
                    TxtBateriaCargaEnergia.Text = "Fonte AC direta";
                    BtnExportarRelatorioBateria.IsEnabled = false;
                }
                else
                {
                    string sub = string.Join(" • ", new[] { info.Nome, info.Fabricante != "--" ? info.Fabricante : null, info.Quimica != "--" ? info.Quimica : null }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    TxtBateriaSubtitulo.Text = string.IsNullOrWhiteSpace(sub) ? "Bateria Interna" : sub;

                    bool temMwh = info.CapacidadeProjetoMwh > 0 && info.CapacidadeAtualMwh > 0;
                    TxtBateriaSaudePct.Text = temMwh ? $"{info.SaudePercent:0.0}%" : $"{info.CargaAtualPercent}%";
                    BarraSaudeBateria.Value = temMwh ? info.SaudePercent : info.CargaAtualPercent;

                    TxtBateriaCapProjeto.Text = info.CapacidadeProjetoMwh > 0 ? $"{info.CapacidadeProjetoMwh:N0} mWh" : "N/D";
                    TxtBateriaCapAtual.Text = info.CapacidadeAtualMwh > 0 ? $"{info.CapacidadeAtualMwh:N0} mWh" : "N/D";

                    string ciclosTxt = info.Ciclos >= 0 ? $"{info.Ciclos} ciclos" : "ciclos N/D";
                    string desgasteTxt = temMwh ? $"{info.DesgastePercent:0.0}%" : "--%";
                    TxtBateriaDesgasteCiclos.Text = $"{desgasteTxt} • {ciclosTxt}";

                    string estadoEnergia = info.Carregando ? "Carregando" : (info.NaTomada ? "Na tomada" : "Na bateria");
                    string volts = info.VoltagemMv > 0 ? $" • {info.VoltagemMv / 1000.0:0.00}V" : "";
                    TxtBateriaCargaEnergia.Text = $"{info.CargaAtualPercent}% • {estadoEnergia}{volts}";

                    BtnExportarRelatorioBateria.IsEnabled = true;
                }
            }
            catch (Exception ex)
            {
                TxtBateriaResumo.Text = $"Erro ao consultar bateria: {ex.Message}";
                MostrarToast("Erro na leitura da bateria", ex.Message, TipoToast.Erro);
            }
            finally
            {
                BtnAtualizarBateria.IsEnabled = true;
                _lendoBateria = false;
            }
        }

        private async void BtnExportarRelatorioBateria_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BtnExportarRelatorioBateria.IsEnabled = false;
                string caminho = await BancadaDiagnosticsService.ExportarRelatorioBateriaHtmlAsync();
                MostrarToast("Relatório de bateria gerado", $"Salvo na Área de Trabalho: {Path.GetFileName(caminho)}", TipoToast.Sucesso, 4500);
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = caminho, UseShellExecute = true });
                }
                catch { }
            }
            catch (Exception ex)
            {
                MostrarToast("Falha ao exportar relatório", ex.Message, TipoToast.Erro, 4500);
            }
            finally
            {
                BtnExportarRelatorioBateria.IsEnabled = true;
            }
        }

        // =========================================================================
        // 2. TESTE DE ESTRESSE RÁPIDO (CPU + RAM + TEMPERATURA + SPARKLINE)
        // =========================================================================
        private readonly StressTestEngine _stressEngine = new();
        private DispatcherTimer? _timerStress;
        private readonly Queue<double> _histStressCpu = new();
        private readonly Queue<double> _histStressRam = new();
        private DateTime _stressInicioUtc;
        private int _stressDuracaoSegundos;
        private double _stressPicoCpu;
        private double? _stressTempAtualC;
        private double? _stressPicoTempC;
        private int _stressTickCount;
        private bool _lendoTempStress;

        private void BtnAbrirModalStress_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalFluido(ModalStressTest, EscalaModalStress);
            IniciarMonitorPassivoStress();
        }

        private void FecharModalStress_Click(object sender, RoutedEventArgs e)
        {
            PararStressTest(exibirToast: false);
            _timerStress?.Stop();
            FecharModalFluido(ModalStressTest, EscalaModalStress);
        }

        private void IniciarMonitorPassivoStress()
        {
            if (_timerStress == null)
            {
                _timerStress = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _timerStress.Tick += TimerStress_Tick;
            }

            // Captura primeira amostra de baseline do GetSystemTimes
            _stressEngine.CapturarTelemetria(_stressTempAtualC);
            _timerStress.Start();
            _ = AtualizarTemperaturaStressAsync();
        }

        private void BtnToggleStress_Click(object sender, RoutedEventArgs e)
        {
            if (_stressEngine.EmExecucao)
            {
                PararStressTest(exibirToast: true, motivo: "Teste interrompido manualmente.");
                return;
            }

            _stressDuracaoSegundos = RbStress30s.IsChecked == true ? 30
                : RbStress60s.IsChecked == true ? 60
                : RbStress180s.IsChecked == true ? 180
                : 0; // Contínuo

            bool incluirRam = ChkStressIncluirRam.IsChecked == true;

            _stressPicoCpu = 0;
            _stressPicoTempC = _stressTempAtualC;
            _stressInicioUtc = DateTime.UtcNow;
            _stressTickCount = 0;

            RbStress30s.IsEnabled = false;
            RbStress60s.IsEnabled = false;
            RbStress180s.IsEnabled = false;
            RbStressContinuo.IsEnabled = false;
            ChkStressIncluirRam.IsEnabled = false;

            BtnToggleStress.Content = "Parar Estresse";
            BtnToggleStress.Background = new SolidColorBrush(Color.FromArgb(0x36, 0xEF, 0x44, 0x44));
            BtnToggleStress.BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xEF, 0x44, 0x44));
            DotStatusStress.Fill = new SolidColorBrush(Color.FromRgb(0xF4, 0x3F, 0x5E));

            _stressEngine.Iniciar(incluirRam);

            string modoTxt = incluirRam ? "CPU Multi-Thread + RAM" : "CPU Multi-Thread";
            TxtStressStatus.Text = $"Estressando {_stressEngine.ThreadsAtivas} threads ({modoTxt}) • Acompanhe a estabilidade térmica.";
            IniciarMonitorPassivoStress();
        }

        private void PararStressTest(bool exibirToast, string? motivo = null)
        {
            bool estavaAtivo = _stressEngine.EmExecucao;
            _stressEngine.Parar();

            RbStress30s.IsEnabled = true;
            RbStress60s.IsEnabled = true;
            RbStress180s.IsEnabled = true;
            RbStressContinuo.IsEnabled = true;
            ChkStressIncluirRam.IsEnabled = true;

            BtnToggleStress.Content = "Iniciar Estresse";
            BtnToggleStress.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF4, 0x3F, 0x5E));
            BtnToggleStress.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xF4, 0x3F, 0x5E));
            DotStatusStress.Fill = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));

            if (!estavaAtivo)
                return;

            string tempResumo = _stressPicoTempC.HasValue ? $" • Temp máx {_stressPicoTempC.Value:0.0} °C" : "";
            string msgFinal = motivo ?? $"Teste finalizado sem instabilidade! Pico CPU {_stressPicoCpu:0.0}%{tempResumo}.";
            TxtStressStatus.Text = msgFinal;
            BtnManutStress.Tag = "DONE";

            if (exibirToast)
                MostrarToast("Teste de Estresse finalizado", msgFinal, TipoToast.Sucesso, 4500);
        }

        private void TimerStress_Tick(object? sender, EventArgs e)
        {
            var snap = _stressEngine.CapturarTelemetria(_stressTempAtualC);

            if (_stressEngine.EmExecucao)
            {
                if (snap.CpuPercent > _stressPicoCpu) _stressPicoCpu = snap.CpuPercent;
                if (snap.TemperaturaC.HasValue && (!_stressPicoTempC.HasValue || snap.TemperaturaC.Value > _stressPicoTempC.Value))
                    _stressPicoTempC = snap.TemperaturaC.Value;
            }

            TxtStressCpu.Text = $"{snap.CpuPercent:0.0}%";
            TxtStressCpuPico.Text = _stressPicoCpu > 0 ? $"Pico: {_stressPicoCpu:0.0}%" : $"{Environment.ProcessorCount} threads";

            TxtStressRam.Text = $"{snap.RamPercent:0.0}%";
            TxtStressRamDetalhe.Text = snap.RamAlocadaMb > 0
                ? $"{snap.RamUsadaGb:0.0}/{snap.RamTotalGb:0.0} GB (+{snap.RamAlocadaMb} MB)"
                : $"{snap.RamUsadaGb:0.0} / {snap.RamTotalGb:0.0} GB";

            if (snap.TemperaturaC.HasValue)
            {
                double t = snap.TemperaturaC.Value;
                TxtStressTemp.Text = $"{t:0.0} °C";
                TxtStressTemp.Foreground = t >= 85.0
                    ? new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44))
                    : (t >= 72.0 ? new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)) : new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)));
                TxtStressTempPico.Text = _stressPicoTempC.HasValue ? $"Pico: {_stressPicoTempC.Value:0.0} °C" : "Sensor ACPI";
            }
            else
            {
                TxtStressTemp.Text = "N/D";
                TxtStressTemp.Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
                TxtStressTempPico.Text = "Sem sensor ACPI";
            }

            AtualizarSparklineStress(snap.CpuPercent, snap.RamPercent);

            _stressTickCount++;
            if (_stressTickCount % 4 == 0)
                _ = AtualizarTemperaturaStressAsync();

            if (_stressEngine.EmExecucao)
            {
                var decorrido = DateTime.UtcNow - _stressInicioUtc;
                if (_stressDuracaoSegundos > 0)
                {
                    int restante = Math.Max(0, _stressDuracaoSegundos - (int)decorrido.TotalSeconds);
                    TxtStressTempo.Text = $"Em execução • Restante {TimeSpan.FromSeconds(restante):mm\\:ss}";
                    if (decorrido.TotalSeconds >= _stressDuracaoSegundos)
                    {
                        TxtStressTempo.Text = $"Concluído • {TimeSpan.FromSeconds(_stressDuracaoSegundos):mm\\:ss}";
                        PararStressTest(exibirToast: true);
                    }
                }
                else
                {
                    TxtStressTempo.Text = $"Contínuo • Decorrido {decorrido:mm\\:ss}";
                }
            }
        }

        private async Task AtualizarTemperaturaStressAsync()
        {
            if (_lendoTempStress) return;
            _lendoTempStress = true;
            try
            {
                _stressTempAtualC = await BancadaDiagnosticsService.LerTemperaturaCpuAcpiAsync();
            }
            finally
            {
                _lendoTempStress = false;
            }
        }

        private void AtualizarSparklineStress(double cpuPct, double ramPct)
        {
            const int maxPontos = 56;
            _histStressCpu.Enqueue(Math.Clamp(cpuPct, 0, 100));
            _histStressRam.Enqueue(Math.Clamp(ramPct, 0, 100));
            while (_histStressCpu.Count > maxPontos) _histStressCpu.Dequeue();
            while (_histStressRam.Count > maxPontos) _histStressRam.Dequeue();

            double w = CanvasGraficoStress.Width > 0 ? CanvasGraficoStress.Width : 432;
            double h = CanvasGraficoStress.Height > 0 ? CanvasGraficoStress.Height : 96;

            var cpuPts = ConstruirPontosSparkline(_histStressCpu, maxPontos, w, h);
            LinhaGraficoStressCpu.Points = cpuPts;
            LinhaGraficoStressRam.Points = ConstruirPontosSparkline(_histStressRam, maxPontos, w, h);

            var areaPts = new PointCollection();
            if (cpuPts.Count >= 2)
            {
                areaPts.Add(new Point(cpuPts[0].X, h - 2.0));
                foreach (var p in cpuPts)
                    areaPts.Add(p);
                areaPts.Add(new Point(cpuPts[cpuPts.Count - 1].X, h - 2.0));
            }
            AreaGraficoStressCpu.Points = areaPts;
        }

        private static PointCollection ConstruirPontosSparkline(Queue<double> valores, int maxPontos, double w, double h)
        {
            var pts = new PointCollection();
            int count = valores.Count;
            if (count == 0) return pts;

            double stepX = w / (maxPontos - 1);
            int offset = maxPontos - count;
            int idx = 0;

            foreach (double val in valores)
            {
                double x = (offset + idx) * stepX;
                double y = h - 4.0 - (val / 100.0) * (h - 8.0);
                pts.Add(new Point(x, y));
                idx++;
            }

            return pts;
        }

        // =========================================================================
        // 3. PERFIS 1 CLIQUE PÓS-FORMATAÇÃO (ESCRITÓRIO / CASA / GAMER)
        // =========================================================================
        private CancellationTokenSource? _ctsPerfilPosFormat;
        private bool _executandoPerfilPosFormat;

        private sealed record AppPerfilItem(string Nome, string WingetId);

        private void BtnAbrirModalPerfis_Click(object sender, RoutedEventArgs e)
        {
            AtualizarPreviewPerfilPosFormat();
            AbrirModalFluido(ModalPerfisPosFormat, EscalaModalPerfis);
        }

        private void FecharModalPerfis_Click(object sender, RoutedEventArgs e)
        {
            if (_executandoPerfilPosFormat)
            {
                MostrarToast("Perfil em andamento", "Clique em Cancelar antes de fechar o modal.", TipoToast.Aviso);
                return;
            }
            FecharModalFluido(ModalPerfisPosFormat, EscalaModalPerfis);
        }

        private void PerfilPosFormat_Click(object sender, RoutedEventArgs e)
            => AtualizarPreviewPerfilPosFormat();

        private (string Nome, bool TurboExtremo, List<AppPerfilItem> Apps) ObterPerfilSelecionado()
        {
            if (RbPerfilGamer.IsChecked == true)
            {
                return ("Gamer", true, new List<AppPerfilItem>
                {
                    new("Google Chrome", "Google.Chrome"),
                    new("7-Zip", "7zip.7zip"),
                    new("VLC Player", "VideoLAN.VLC"),
                    new("Steam", "Valve.Steam"),
                    new("Discord", "Discord.Discord"),
                    new("Visual C++ Redist x64", "Microsoft.VCRedist.2015+.x64")
                });
            }

            if (RbPerfilCasa.IsChecked == true)
            {
                return ("Casa / Uso Geral", false, new List<AppPerfilItem>
                {
                    new("Google Chrome", "Google.Chrome"),
                    new("WinRAR", "RARLab.WinRAR"),
                    new("Adobe Reader", "Adobe.Acrobat.Reader.64-bit"),
                    new("VLC Player", "VideoLAN.VLC"),
                    new("LibreOffice", "TheDocumentFoundation.LibreOffice")
                });
            }

            return ("Escritório", false, new List<AppPerfilItem>
            {
                new("Google Chrome", "Google.Chrome"),
                new("Adobe Reader", "Adobe.Acrobat.Reader.64-bit"),
                new("WinRAR", "RARLab.WinRAR"),
                new("AnyDesk", "AnyDeskSoftwareGmbH.AnyDesk"),
                new("7-Zip", "7zip.7zip")
            });
        }

        private void AtualizarPreviewPerfilPosFormat()
        {
            var perfil = ObterPerfilSelecionado();
            ChkPerfilTurbo.Content = perfil.TurboExtremo ? "Modo Turbo (Extremo)" : "Modo Turbo (Seguro)";
            TxtPerfilAppsLista.Text = string.Join(" • ", perfil.Apps.Select(a => a.Nome));
        }

        private void DefinirControlesPerfilHabilitados(bool habilitado)
        {
            RbPerfilEscritorio.IsEnabled = habilitado;
            RbPerfilCasa.IsEnabled = habilitado;
            RbPerfilGamer.IsEnabled = habilitado;
            ChkPerfilDebloat.IsEnabled = habilitado;
            ChkPerfilTemp.IsEnabled = habilitado;
            ChkPerfilTurbo.IsEnabled = habilitado;
            ChkPerfilDns.IsEnabled = habilitado;
            ChkPerfilApps.IsEnabled = habilitado;
        }

        private async void BtnExecutarPerfil_Click(object sender, RoutedEventArgs e)
        {
            if (_executandoPerfilPosFormat)
            {
                _ctsPerfilPosFormat?.Cancel();
                TxtStatusPerfil.Text = "Cancelando fila após a etapa atual...";
                return;
            }

            var perfil = ObterPerfilSelecionado();
            bool fazerDebloat = ChkPerfilDebloat.IsChecked == true;
            bool fazerTemp = ChkPerfilTemp.IsChecked == true;
            bool fazerTurbo = ChkPerfilTurbo.IsChecked == true;
            bool fazerDns = ChkPerfilDns.IsChecked == true;
            bool fazerApps = ChkPerfilApps.IsChecked == true;

            int totalEtapas = (fazerDebloat ? 1 : 0)
                + (fazerTemp ? 1 : 0)
                + (fazerTurbo ? 1 : 0)
                + (fazerDns ? 1 : 0)
                + (fazerApps ? perfil.Apps.Count : 0);

            if (totalEtapas == 0)
            {
                TxtStatusPerfil.Text = "Marque pelo menos uma etapa acima antes de iniciar.";
                return;
            }

            bool confirmarFila = await ConfirmarRotinaDemoradaAsync(
                "Rotina Demorada • Perfil 1 Clique",
                "Long Operation • 1-Click Profile",
                $"O perfil '{perfil.Nome}' vai executar {totalEtapas} etapa(s) em sequência (otimização, DNS e instalação de apps).\n\n" +
                "Dependendo da internet e se o PC usa SSD ou HD mecânico, esta fila costuma levar de 5 a 20 minutos. Deseja iniciar?",
                $"The '{perfil.Nome}' profile will run {totalEtapas} step(s) in sequence (optimization, DNS and app installations).\n\n" +
                "Depending on your internet speed and SSD/HDD, this queue usually takes 5–20 minutes. Start now?");
            if (!confirmarFila)
                return;

            _executandoPerfilPosFormat = true;
            _ctsPerfilPosFormat = new CancellationTokenSource();
            var token = _ctsPerfilPosFormat.Token;

            DefinirControlesPerfilHabilitados(false);
            BarraProgressoPerfil.Visibility = Visibility.Visible;
            BarraProgressoPerfil.Value = 4;

            BtnExecutarPerfil.Content = "Cancelar Fila";
            BtnExecutarPerfil.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
            BtnExecutarPerfil.BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xEF, 0x44, 0x44));
            BtnExecutarPerfil.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));

            int concluido = 0;
            int falhasApps = 0;

            void Avancar(string msg)
            {
                concluido++;
                BarraProgressoPerfil.Value = Math.Clamp(concluido * 100.0 / totalEtapas, 5.0, 100.0);
                TxtStatusPerfil.Text = msg;
            }

            try
            {
                if (fazerDebloat)
                {
                    token.ThrowIfCancellationRequested();
                    TxtStatusPerfil.Text = $"[{perfil.Nome}] Removendo bloatwares pré-instalados...";
                    string[] pacotes =
                    {
                        "*BingNews*", "*BingWeather*", "*Clipchamp*", "*GetHelp*", "*Getstarted*",
                        "*MicrosoftSolitaireCollection*", "*People*", "*PowerAutomateDesktop*",
                        "*Todos*", "*WindowsFeedbackHub*", "*YourPhone*", "*ZuneMusic*", "*ZuneVideo*"
                    };
                    string cmd = "$apps = @(" + string.Join(",", pacotes.Select(p => "'" + p + "'")) + "); foreach ($a in $apps) { Get-AppxPackage -Name $a -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue }";
                    await ExecutarProcessoAsync("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + cmd + "\"", 180000);
                    BtnManutDebloat.Tag = "DONE";
                    Avancar($"[{perfil.Nome}] Bloatwares removidos.");
                }

                if (fazerTemp)
                {
                    token.ThrowIfCancellationRequested();
                    TxtStatusPerfil.Text = $"[{perfil.Nome}] Limpando arquivos temporários...";
                    await Task.Run(() =>
                    {
                        foreach (string dir in new[] { Path.GetTempPath(), @"C:\Windows\Temp" })
                        {
                            if (!Directory.Exists(dir)) continue;
                            foreach (string f in Directory.EnumerateFiles(dir, "*", OpcoesVarreduraSegura))
                            {
                                try { File.Delete(f); } catch { }
                            }
                        }
                    }, token);
                    BtnManutTemp.Tag = "DONE";
                    Avancar($"[{perfil.Nome}] Temporários limpos.");
                }

                if (fazerTurbo)
                {
                    token.ThrowIfCancellationRequested();
                    TxtStatusPerfil.Text = $"[{perfil.Nome}] Aplicando Modo Turbo ({(perfil.TurboExtremo ? "Extremo" : "Seguro")})...";
                    await Task.Run(() =>
                    {
                        bool ehNotebook = SistemaPossuiBateria();
                        AplicarPlanoEnergiaTurbo(ehNotebook);
                        AplicarInterfaceInstantanea(perfil.TurboExtremo);
                        AplicarCorteSegundoPlano();
                        if (DiscoPrincipalEhHdMecanico())
                        {
                            ExecutarComandoOculto("sc.exe", "stop SysMain", 6000);
                            ExecutarComandoOculto("sc.exe", "config SysMain start= disabled", 6000);
                        }
                        using var key = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl");
                        key?.SetValue("Win32PrioritySeparation", perfil.TurboExtremo ? 40 : 38, RegistryValueKind.DWord);
                        NotificarAlteracaoVisualWindows();
                    }, token);
                    BtnManutTurbo.Tag = "DONE";
                    Avancar($"[{perfil.Nome}] Modo Turbo aplicado.");
                }

                if (fazerDns)
                {
                    token.ThrowIfCancellationRequested();
                    TxtStatusPerfil.Text = $"[{perfil.Nome}] Aplicando DNS Cloudflare (1.1.1.1 / 1.0.0.1)...";
                    await AplicarDnsPorPresetAsync("CLOUDFLARE");
                    Avancar($"[{perfil.Nome}] DNS rápido configurado.");
                }

                if (fazerApps)
                {
                    token.ThrowIfCancellationRequested();
                    var chkWinget = await ExecutarProcessoAsync("winget", "--version", 8000);
                    if (chkWinget.ExitCode != 0)
                    {
                        falhasApps = perfil.Apps.Count;
                        TxtStatusPerfil.Text = $"[{perfil.Nome}] Winget indisponível — pulando instalação de aplicativos.";
                    }
                    else
                    {
                        for (int i = 0; i < perfil.Apps.Count; i++)
                        {
                            token.ThrowIfCancellationRequested();
                            var app = perfil.Apps[i];
                            TxtStatusPerfil.Text = $"[{perfil.Nome}] Instalando {app.Nome} ({i + 1}/{perfil.Apps.Count})...";

                            int code = await Task.Run(() =>
                            {
                                try
                                {
                                    using var p = Process.Start(new ProcessStartInfo
                                    {
                                        FileName = "winget",
                                        Arguments = $"install --id {app.WingetId} -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
                                        UseShellExecute = false,
                                        CreateNoWindow = true
                                    });
                                    if (p == null) return -1;
                                    while (!p.WaitForExit(400))
                                    {
                                        if (token.IsCancellationRequested)
                                        {
                                            try { p.Kill(entireProcessTree: true); } catch { }
                                            return -2;
                                        }
                                    }
                                    return p.ExitCode;
                                }
                                catch { return -1; }
                            });

                            if (code != 0 && code != -1978335189)
                                falhasApps++;

                            Avancar($"[{perfil.Nome}] {app.Nome} processado ({i + 1}/{perfil.Apps.Count}).");
                        }
                    }
                }

                BarraProgressoPerfil.Value = 100;
                string resumo = falhasApps == 0
                    ? $"Perfil {perfil.Nome} concluído com 100% de sucesso!"
                    : $"Perfil {perfil.Nome} finalizado ({falhasApps} app(s) não puderam ser instalados pelo Winget).";

                TxtStatusPerfil.Text = resumo;
                MostrarToast(
                    $"Perfil {perfil.Nome} pronto!",
                    resumo,
                    falhasApps == 0 ? TipoToast.Sucesso : TipoToast.Aviso,
                    5000);
            }
            catch (OperationCanceledException)
            {
                TxtStatusPerfil.Text = "Execução do perfil cancelada pelo técnico.";
                MostrarToast("Perfil cancelado", "A fila pós-formatação foi interrompida.", TipoToast.Aviso);
            }
            catch (Exception ex)
            {
                TxtStatusPerfil.Text = $"Erro na fila: {ex.Message}";
                MostrarToast("Erro no Perfil 1 Clique", ex.Message, TipoToast.Erro, 4500);
            }
            finally
            {
                _executandoPerfilPosFormat = false;
                try { _ctsPerfilPosFormat?.Dispose(); } catch { }
                _ctsPerfilPosFormat = null;

                DefinirControlesPerfilHabilitados(true);
                BtnExecutarPerfil.Content = "Iniciar Perfil";
                BtnExecutarPerfil.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xA8, 0x55, 0xF7));
                BtnExecutarPerfil.BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xA8, 0x55, 0xF7));
                BtnExecutarPerfil.Foreground = new SolidColorBrush(Color.FromRgb(0xF3, 0xE8, 0xFF));
            }
        }
    }
}
