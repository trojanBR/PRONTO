using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using PRONTO;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Point = System.Windows.Point;
using ProgressBar = System.Windows.Controls.ProgressBar;
using Size = System.Windows.Size;

namespace program1_0
{
    [SupportedOSPlatform("windows")]
    public partial class MainWindow : Window
    {
        private const string VersaoAtual = "2.0";
        private const string RepoGitHub = "trojanBR/PRONTO";
        private const string HashChaveMestra = "A19EC82603B051410C64E0B07A0CA87CBA5D8574B511834EA504D0B983D9FC78";

        private bool _isClosing = false;
        private bool _fechamentoConfirmado = false;
        private bool _naBandeja = false;
        private bool _avisoBandejaExibido = false;
        private string _moduloAtivo = "Performances";

        private string _urlDownloadUpdatePendente = "";
        private string _versaoRemotaPendente = "";
        private bool _baixandoUpdate = false;

        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private Window? _miniPainelBandeja;

        private PerformanceCounter? _cpuCounter;
        private PerformanceCounter? _ramCounter;
        private DispatcherTimer? _monitorTimer;
        private double _ramTotalMb = 8192.0;

        private const int TotalPontosOnda = 80;
        private readonly double[] _bufferAlturas = new double[TotalPontosOnda];
        private double _cpuAlvoSuave = 0.0;
        private double _cpuAtualInterpolado = 0.0;
        private double _tempoAnimacaoGlobal = 0.0;

        private System.Windows.Shapes.Path? _ondaPathElement;
        private readonly StreamGeometry _geometriaOnda = new StreamGeometry();

        private DispatcherTimer? _animacaoGaugeTimer;
        private double _gaugeValorAtual = 0.0;
        private double _gaugeValorAlvo = 0.0;
        private double _discoValorAtual = 0.0;
        private double _discoValorAlvo = 0.0;

        private bool _velocimetroEmExecucao = false;
        private CancellationTokenSource? _ctsSpeedTest;
        private double _velocimetroProgressoAtual = 0.0;
        private double _velocimetroProgressoAlvo = 0.0;
        private double _velocimetroMbpsAtual = 0.0;
        private double _velocimetroMbpsAlvo = 0.0;
        private double _ondaFaseTempo = 0.0;
        private double _ondaAmplitudeAtual = 0.0;
        private double _ondaAmplitudeAlvo = 0.0;
        private string _velocimetroFase = "IDLE";
        private readonly StreamGeometry _geometriaOndaVelocimetro = new StreamGeometry();

        private string _provedorDetectado = "Detectando...";
        private string _servidorEdgeDetectado = "Cloudflare";
        private string _servidorLocalTexto = "Provedor: Detectando...\nServidor: Automático";

        private static readonly EnumerationOptions OpcoesVarreduraSegura = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        private readonly ObservableCollection<DispositivoLanInfo> _dispositivosLan = new ObservableCollection<DispositivoLanInfo>();

        public class RegistoMedicaoRede
        {
            public DateTime DataHora { get; set; }
            public string DataFormatada { get; set; } = "";
            public string HoraFormatada { get; set; } = "";
            public string Provedor { get; set; } = "";
            public string Servidor { get; set; } = "";
            public double DownloadMbps { get; set; }
            public double UploadMbps { get; set; }
            public long PingMs { get; set; }
            public string DownloadTexto => $"{DownloadMbps:0.0} Mbps";
            public string UploadTexto => $"{UploadMbps:0.0} Mbps";
            public string PingTexto => $"{PingMs} ms";
        }

        private readonly ObservableCollection<RegistoMedicaoRede> _historicoRede = new ObservableCollection<RegistoMedicaoRede>();

        private class ServidorSpeedOption
        {
            public string Nome { get; set; } = "";
            public string HostPing { get; set; } = "1.1.1.1";
            public string UrlDown { get; set; } = "https://speed.cloudflare.com/__down?bytes=25000000";
            public string UrlUp { get; set; } = "https://speed.cloudflare.com/__up";
            public int Conexoes { get; set; } = 6;
            public int TamanhoUploadKb { get; set; } = 2048;
            public override string ToString() => Nome;
        }

        private readonly List<ServidorSpeedOption> _servidoresSpeed = new List<ServidorSpeedOption>
        {
            new ServidorSpeedOption { Nome = "Automático • Multi-Conexão (Recomendado)", HostPing = "1.1.1.1", Conexoes = 6, TamanhoUploadKb = 2048 },
            new ServidorSpeedOption { Nome = "Cloudflare Edge • Balanceado (3 Conexões)", HostPing = "speed.cloudflare.com", Conexoes = 3, TamanhoUploadKb = 1024 },
            new ServidorSpeedOption { Nome = "Cloudflare Edge • Conexão Única (Single)", HostPing = "1.0.0.1", Conexoes = 1, TamanhoUploadKb = 1024 }
        };

        public class UnidadeArmazenamentoInfo
        {
            public string LetraOuId { get; set; } = "";
            public string NomeExibicao { get; set; } = "";
            public string TipoConexao { get; set; } = "LOCAL";
            public bool ContemWindows { get; set; } = false;
            public long TamanhoTotalBytes { get; set; }
            public long EspacoLivreBytes { get; set; }
            public override string ToString() => NomeExibicao;
        }

        private int _slideAtual = 0;
        private const int TotalSlidesBoasVindas = 5;
        private bool _animacoesAmbienteBoasVindasAtivas = false;

        private sealed record SlideBoasVindasInfo(
            string Kicker, string Titulo, string Descricao,
            string Chip1, string Chip2, string Chip3, string Chip4,
            string CorDestaqueHex, string Rodape);

        private static readonly SlideBoasVindasInfo[] _slidesBoasVindas =
        {
            new("APRESENTAÇÃO • PRONTO v2.0", "Sua bancada inteira em um único .exe", "Ferramenta portátil para pendrive sem instalador, com visual limpo, idioma Português/Inglês, janelas arrastáveis, dicas ao passar o mouse e atualização automática.", "Executável Único", "Português / Inglês", "Janelas Arrastáveis", "Auto-Update GitHub", "#A855F7", "Desenvolvido por Saulo Matthus (trojanBR) • Use ← → ou Esc"),
            new("HARDWARE, BATERIA & ESTRESSE", "Diagnóstico completo e direto", "Acompanhe CPU, RAM, disco e placa de vídeo em tempo real, além de Saúde dos Discos, Saúde da Bateria de notebooks e Teste de Estresse de CPU e memória.", "Saúde dos Discos", "Saúde da Bateria", "Teste de Estresse", "Gráfico ao Vivo", "#C084FC", "Leitura direta para diagnóstico rápido de bancada"),
            new("REDE, RAIO-X, RADAR & VPN", "Internet e privacidade sob controle", "Teste de velocidade, Raio-X profundo da conexão, Radar LAN com fabricante e acesso rápido aos aparelhos, DNS em 1 clique e VPN Portátil com 17 países.", "Raio-X Profundo", "Radar LAN Pro", "VPN 17 Países", "DNS & Reparos", "#38BDF8", "Tudo para diagnosticar e corrigir redes em segundos"),
            new("BACKUP, CLONAGEM & SYNC", "Seus dados e Windows protegidos", "Salve o Windows inteiro, discos, arquivos, e-mails do Outlook e drivers, clone para outro HD/SSD sem formatar, sincronize pastas e crie pendrive de recuperação.", "Backup & Cofre", "Clonar HD / SSD", "Sincronizar Pastas", "Pendrive WinRE", "#34D399", "Proteção completa antes e depois de formatar"),
            new("INSTALAÇÃO, APPS & TURBO", "Do pendrive ao PC pronto em minutos", "Instale Windows ou Linux direto no HD/SSD, aplique Perfis em 1 Clique, instale Microsoft Office e programas essenciais silenciosamente e ative o Modo Turbo.", "Instalar SO", "Perfis 1 Clique", "Office & Apps", "Modo Turbo", "#FBBF24", "PRONTO v2.0 • Pronto para rodar na bancada • Clique em Começar")
        };

        private static readonly Color CorCiano = Color.FromRgb(56, 189, 248);
        private static readonly Color CorRoxo = Color.FromRgb(168, 85, 247);
        private static readonly Color CorVerde = Color.FromRgb(34, 197, 94);
        private static readonly Color CorAmarelo = Color.FromRgb(250, 204, 21);
        private static readonly Color CorAmbar = Color.FromRgb(245, 158, 11);
        private static readonly Color CorVermelho = Color.FromRgb(239, 68, 68);
        private static readonly Color CorCinzaNo = Color.FromRgb(71, 85, 105);

        private static readonly string[] NotasVersaoAtual =
        {
            "Novo Backup Completo: salve o Windows inteiro, discos, arquivos, e-mails, drivers ou clone para outro HD/SSD sem formatar.",
            "Sincronização e Ferramentas: mantenha pastas sempre iguais, crie pendrive de recuperação e limpe arquivos antigos do Windows.",
            "Raio-X e Radar de Rede mais completos: encontra todos os aparelhos da rede com fabricante e mostra onde a internet falha.",
            "VPN Portátil, Saúde da Bateria, Teste de Estresse e Perfis em 1 Clique para deixar o PC pronto mais rápido.",
            "Visual mais limpo, opção Português/Inglês, dicas ao passar o mouse e novo anel de progresso nos aplicativos."
        };

        public MainWindow()
        {
            InitializeComponent();
            ConfigurarArrastoModais();
            CarregarIdiomaSalvo();
            ListaDispositivosLan.ItemsSource = _dispositivosLan;
            ListaHistoricoSpeed.ItemsSource = _historicoRede;
            CmbServidorSpeedTest.ItemsSource = _servidoresSpeed;
            CmbServidorSpeedTest.SelectedIndex = 0;

            this.Closing += MainWindow_Closing;
            this.ContentRendered += (s, e) =>
                this.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            this.Loaded += async (s, e) =>
            {
                TxtVersaoUpdate.Text = $"v{VersaoAtual}";
                InicializarBandejaSistema();
                CarregarInformacoesSistema();
                InicializarAnimadorGauge();
                InicializarRenderizadorOndaOtimizado();
                InicializarVelocimetroVetorial();
                CarregarOrigensEDestinosBackup();
                IniciarMonitoramentoVramCondicional();
                SelecionarModulo("Performances");

                if (VerificarLicencaInicial())
                    VerificarNotasAtualizacaoInicial();

                await Task.Delay(350);
                InicializarMonitoramento();
                _ = DetetarServidorRealAsync();
                _ = VerificarAtualizacaoSilenciosaAsync();
            };
        }

        private void ChkEclipseItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox chk && chk.Tag as string == "DONE")
                chk.Tag = null;
        }

        private void BtnAbrirHistoricoSpeed_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                AtualizarVisibilidadeHistoricoSpeed();
                ModalHistoricoSpeed.Visibility = Visibility.Visible;
                ModalHistoricoSpeed.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)));
                BlurFundoPrincipal?.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 7.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            catch (Exception ex) { TxtStatusSpeedTest.Text = $"Erro ao abrir histórico: {ex.Message}"; }
        }

        private void FecharModalHistoricoSpeed_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BlurFundoPrincipal?.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(200)));
                var fadeOut = new DoubleAnimation(ModalHistoricoSpeed.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
                fadeOut.Completed += (s, ev) => ModalHistoricoSpeed.Visibility = Visibility.Collapsed;
                ModalHistoricoSpeed.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            }
            catch { ModalHistoricoSpeed.Visibility = Visibility.Collapsed; }
        }

        private static Color InterpolarCor(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0.0, 1.0);
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        private void AtualizarAnelProgressoApp(CheckBox chk, double progresso)
        {
            chk.ApplyTemplate();
            if (chk.Template == null) return;

            var arcoGlow = chk.Template.FindName("PART_ArcoGlow", chk) as System.Windows.Shapes.Path;
            var arco = chk.Template.FindName("PART_ArcoProgresso", chk) as System.Windows.Shapes.Path;
            var ponto = chk.Template.FindName("PART_PontoBrilhante", chk) as System.Windows.Shapes.Ellipse;
            var halo = chk.Template.FindName("PART_HaloPonto", chk) as System.Windows.Shapes.Ellipse;
            var glowPonto = chk.Template.FindName("PART_GlowPonto", chk) as DropShadowEffect;
            if (arco == null || ponto == null) return;

            double p = Math.Clamp(progresso, 0.008, 1.0);
            Color cInicio = Color.FromRgb(0x38, 0xBD, 0xF8);   // Ciano elétrico
            Color cMeio   = Color.FromRgb(0x2D, 0xD4, 0xBF);   // Turquesa transição
            Color cFim    = Color.FromRgb(0x22, 0xC5, 0x5E);   // Verde esmeralda

            Color corAtual = p < 0.45
                ? InterpolarCor(cInicio, cMeio, p / 0.45)
                : InterpolarCor(cMeio, cFim, (p - 0.45) / 0.55);

            var brush = new SolidColorBrush(corAtual);

            const double cx = 43.0;
            const double cy = 43.0;
            const double r = 33.0;

            double anguloGraus = Math.Min(p * 359.6, 359.6);
            double rad = (anguloGraus - 90.0) * Math.PI / 180.0;
            double endX = cx + r * Math.Cos(rad);
            double endY = cy + r * Math.Sin(rad);

            var figure = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false };
            figure.Segments.Add(new ArcSegment
            {
                Point = new Point(endX, endY),
                Size = new Size(r, r),
                IsLargeArc = anguloGraus > 180.0,
                SweepDirection = SweepDirection.Clockwise
            });
            var geo = new PathGeometry();
            geo.Figures.Add(figure);

            arco.Data = geo;
            arco.Stroke = brush;

            if (arcoGlow != null)
            {
                arcoGlow.Data = geo;
                arcoGlow.Stroke = brush;
            }

            Canvas.SetLeft(ponto, endX - ponto.Width / 2.0);
            Canvas.SetTop(ponto, endY - ponto.Height / 2.0);

            if (halo != null)
            {
                Canvas.SetLeft(halo, endX - halo.Width / 2.0);
                Canvas.SetTop(halo, endY - halo.Height / 2.0);
                halo.Fill = brush;
            }

            if (glowPonto != null)
                glowPonto.Color = corAtual;
        }

        private async void BtnInstalarSelecionados_Click(object sender, RoutedEventArgs e)
        {
            if (_instalandoAppsWinget) return;
            var fila = ObterMapaAppsWinget().Where(x => x.Chk.IsChecked == true).ToList();
            if (fila.Count == 0)
            {
                TxtStatusInstalador.Text = _idiomaIngles
                    ? "Select at least 1 app to install."
                    : "Selecione pelo menos 1 aplicativo para instalar.";
                return;
            }

            _instalandoAppsWinget = true;
            BtnInstalarSelecionados.IsEnabled = false;
            int concluidos = 0, falhas = 0;

            try
            {
                var checkWinget = await ExecutarProcessoAsync("winget", "--version", 8000);
                if (checkWinget.ExitCode != 0)
                {
                    TxtStatusInstalador.Text = _idiomaIngles
                        ? "Winget did not respond in this environment. Check App Installer / Microsoft Store or PATH."
                        : "Winget não respondeu neste ambiente. Abra o App Installer / Microsoft Store ou verifique o PATH.";
                    return;
                }

                for (int i = 0; i < fila.Count; i++)
                {
                    var app = fila[i];
                    app.Chk.Tag = "INSTALLING";
                    double progressoAtual = 0.02;
                    AtualizarAnelProgressoApp(app.Chk, progressoAtual);

                    TxtStatusInstalador.Text = _idiomaIngles
                        ? $"Installing {app.Nome} ({i + 1}/{fila.Count}) via Winget..."
                        : $"Instalando {app.Nome} ({i + 1}/{fila.Count}) via Winget...";

                    var sw = Stopwatch.StartNew();
                    var timerAnel = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
                    timerAnel.Tick += (ts, te) =>
                    {
                        double seg = sw.Elapsed.TotalSeconds;
                        // Curva suave assintótica até 93% enquanto o Winget executa
                        double alvo = 0.02 + 0.91 * (1.0 - Math.Exp(-seg / 14.0));
                        progressoAtual = Math.Max(progressoAtual, Math.Min(0.93, alvo));
                        AtualizarAnelProgressoApp(app.Chk, progressoAtual);
                    };
                    timerAnel.Start();

                    int exitCode = await Task.Run(() =>
                    {
                        try
                        {
                            using var p = Process.Start(new ProcessStartInfo
                            {
                                FileName = "winget",
                                Arguments = $"install --id {app.WingetId} -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
                                UseShellExecute = false,
                                CreateNoWindow = true,
                                WorkingDirectory = System.IO.Path.GetTempPath()
                            });
                            if (p == null) return -1;
                            p.WaitForExit();
                            return p.ExitCode;
                        }
                        catch { return -1; }
                    });

                    timerAnel.Stop();

                    if (exitCode == 0 || exitCode == -1978335189)
                    {
                        // Completa suavemente o anel até 100% verde esmeralda com o ponto brilhante no topo
                        double inicioFinal = progressoAtual;
                        const int passos = 12;
                        for (int step = 1; step <= passos; step++)
                        {
                            double t = step / (double)passos;
                            double eased = 1.0 - Math.Pow(1.0 - t, 3.0);
                            AtualizarAnelProgressoApp(app.Chk, inicioFinal + (1.0 - inicioFinal) * eased);
                            await Task.Delay(26);
                        }
                        await Task.Delay(120);
                        app.Chk.Tag = "DONE";
                        app.Chk.IsChecked = false;
                        concluidos++;
                    }
                    else
                    {
                        app.Chk.Tag = null;
                        falhas++;
                    }
                }

                TxtStatusInstalador.Text = falhas == 0
                    ? (_idiomaIngles ? $"Done: {concluidos} app(s) installed successfully!" : $"Concluído: {concluidos} aplicativo(s) instalado(s) com sucesso!")
                    : (_idiomaIngles ? $"Finished: {concluidos} installed and {falhas} failed." : $"Finalizado: {concluidos} instalado(s) e {falhas} com falha.");
                MostrarToast(
                    falhas == 0
                        ? (_idiomaIngles ? "Apps installed" : "Aplicativos instalados")
                        : (_idiomaIngles ? "Installation finished with warnings" : "Instalação finalizada com alertas"),
                    TxtStatusInstalador.Text,
                    falhas == 0 ? TipoToast.Sucesso : TipoToast.Aviso);
            }
            finally { _instalandoAppsWinget = false; BtnInstalarSelecionados.IsEnabled = true; }
        }

        private void BtnAbrirBoasVindas_Click(object sender, RoutedEventArgs e)
        {
            _slideAtual = 0;
            AplicarDadosSlideAtual(animarTransicao: false);
            IniciarAnimacoesAmbienteBoasVindas();
            ModalBoasVindas.Visibility = Visibility.Visible;
            ModalBoasVindas.Focus();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ModalBoasVindas.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            EscalaModalBoasVindas.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            EscalaModalBoasVindas.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            PosModalBoasVindas.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            BlurFundoPrincipal?.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 9.0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
        }

        private void IniciarAnimacoesAmbienteBoasVindas()
        {
            if (_animacoesAmbienteBoasVindasAtivas) return;
            _animacoesAmbienteBoasVindasAtivas = true;
            RotAnelExterno.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(28)) { RepeatBehavior = RepeatBehavior.Forever });
            RotAnelInterno.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(360, 0, TimeSpan.FromSeconds(20)) { RepeatBehavior = RepeatBehavior.Forever });
            var pulso = new DoubleAnimation(0.92, 1.18, TimeSpan.FromSeconds(2.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            PulsoHaloCentral.BeginAnimation(ScaleTransform.ScaleXProperty, pulso);
            PulsoHaloCentral.BeginAnimation(ScaleTransform.ScaleYProperty, pulso);
            DriftGlow1.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 48, TimeSpan.FromSeconds(7)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            DriftGlow2.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -38, TimeSpan.FromSeconds(8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }

        private void AplicarDadosSlideAtual(bool animarTransicao = true)
        {
            var slide = _slidesBoasVindas[_slideAtual];
            var corDestaque = (Color)System.Windows.Media.ColorConverter.ConvertFromString(slide.CorDestaqueHex);
            TxtSlideKicker.Text = slide.Kicker;
            TxtSlideTitulo.Text = slide.Titulo;
            TxtSlideDescricao.Text = slide.Descricao;
            TxtChip1.Text = slide.Chip1; TxtChip2.Text = slide.Chip2; TxtChip3.Text = slide.Chip3; TxtChip4.Text = slide.Chip4;
            TxtSlideRodape.Text = slide.Rodape;
            TxtContadorSlide.Text = $"{_slideAtual + 1} / {TotalSlidesBoasVindas}";
            CorHaloCentral.Color = corDestaque;
            var brushDestaque = new SolidColorBrush(corDestaque);
            BarraProgressoBoasVindas.Background = brushDestaque;
            if (FindName("GlowBarraBoasVindas") is DropShadowEffect glowBarra)
                glowBarra.Color = corDestaque;
            if (FindName("BadgeSlideKicker") is Border badgeKicker)
            {
                badgeKicker.Background = new SolidColorBrush(Color.FromArgb(0x22, corDestaque.R, corDestaque.G, corDestaque.B));
                badgeKicker.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, corDestaque.R, corDestaque.G, corDestaque.B));
            }
            TxtSlideKicker.Foreground = brushDestaque;
            BtnSlideProximo.Background = brushDestaque;

            double larguraTrilha = (TrackProgressoBoasVindas?.ActualWidth ?? 0) > 100 ? TrackProgressoBoasVindas!.ActualWidth : 656.0;
            BarraProgressoBoasVindas.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation((larguraTrilha / TotalSlidesBoasVindas) * (_slideAtual + 1), TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

            UIElement[] cenas = { IconeSlide0, IconeSlide1, IconeSlide2, IconeSlide3, IconeSlide4 };
            for (int i = 0; i < cenas.Length; i++)
            {
                cenas[i].Visibility = i == _slideAtual ? Visibility.Visible : Visibility.Collapsed;
                if (i == _slideAtual && animarTransicao) cenas[i].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260)));
            }

            Ellipse[] dots = { DotSlide0, DotSlide1, DotSlide2, DotSlide3, DotSlide4 };
            for (int i = 0; i < dots.Length; i++)
            {
                bool ativo = i == _slideAtual;
                dots[i].Fill = ativo ? new SolidColorBrush(corDestaque) : new SolidColorBrush(Color.FromRgb(71, 85, 105));
                dots[i].BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(ativo ? 22 : 6, TimeSpan.FromMilliseconds(220)));
            }

            BtnSlideAnterior.Visibility = _slideAtual > 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnSlideProximo.Content = _slideAtual == TotalSlidesBoasVindas - 1 ? "Começar  ✓" : "Próximo →";

            if (animarTransicao)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                PosSlideTitulo.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
                PosSlideDesc.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
                PosSlideChips.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(44, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
            }
        }

        private void BtnSlideProximo_Click(object sender, RoutedEventArgs e)
        {
            if (_slideAtual < TotalSlidesBoasVindas - 1) { _slideAtual++; AplicarDadosSlideAtual(animarTransicao: true); }
            else FecharBoasVindas_Click(sender, e);
        }

        private void BtnSlideAnterior_Click(object sender, RoutedEventArgs e)
        {
            if (_slideAtual > 0) { _slideAtual--; AplicarDadosSlideAtual(animarTransicao: true); }
        }

        private void DotSlide_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement el && int.TryParse(el.Tag?.ToString(), out int idx) && idx != _slideAtual)
            {
                _slideAtual = Math.Clamp(idx, 0, TotalSlidesBoasVindas - 1);
                AplicarDadosSlideAtual(animarTransicao: true);
            }
        }

        private void ModalBoasVindas_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Right) BtnSlideProximo_Click(sender, e);
            else if (e.Key == System.Windows.Input.Key.Left) BtnSlideAnterior_Click(sender, e);
            else if (e.Key == System.Windows.Input.Key.Escape) FecharBoasVindas_Click(sender, e);
        }

        private void FecharBoasVindas_Click(object sender, RoutedEventArgs e)
        {
            BlurFundoPrincipal?.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(220)));
            var fadeOut = new DoubleAnimation(ModalBoasVindas.Opacity, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            fadeOut.Completed += (s, ev) => ModalBoasVindas.Visibility = Visibility.Collapsed;
            ModalBoasVindas.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        #region NOTAS DE ATUALIZACAO (EXIBICAO AUTOMATICA APOS UPDATE)

        private static string PastaDadosPronto
        {
            get
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PRONTO");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string CaminhoArquivoVersaoVista =>
            System.IO.Path.Combine(PastaDadosPronto, "pronto.ver");

        private static void MigrarArquivosLegadosDaPastaExe()
        {
            try
            {
                // Migra apenas pronto.ver; nunca copia pronto.lic antigo do pendrive para não burlar o bloqueio por máquina
                string antigo = System.IO.Path.Combine(AppContext.BaseDirectory, "pronto.ver");
                string novo = System.IO.Path.Combine(PastaDadosPronto, "pronto.ver");
                if (File.Exists(antigo))
                {
                    if (!File.Exists(novo))
                        File.Copy(antigo, novo, overwrite: false);
                    File.Delete(antigo);
                }
            }
            catch
            {
            }
        }

        private void VerificarNotasAtualizacaoInicial()
        {
            try
            {
                string ultimaVista = File.Exists(CaminhoArquivoVersaoVista)
                    ? File.ReadAllText(CaminhoArquivoVersaoVista).Trim()
                    : "";

                if (!string.Equals(ultimaVista, VersaoAtual, StringComparison.OrdinalIgnoreCase))
                    AbrirModalNotasAtualizacao();
            }
            catch { }
        }

        private void AbrirModalNotasAtualizacao()
        {
            TxtTituloNotasAtualizacao.Text = $"Novidades • v{VersaoAtual}";
            TxtSubtituloNotasAtualizacao.Text = "Confira o que foi adicionado e aprimorado nesta atualização.";
            ListaNotasAtualizacao.ItemsSource = NotasVersaoAtual;

            ModalNotasAtualizacao.Visibility = Visibility.Visible;
            ModalNotasAtualizacao.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)));
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 7.0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private void BtnAbrirNotasVersao_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_versaoRemotaPendente))
            {
                BtnVerificarUpdate_Click(sender, e);
                return;
            }

            AbrirModalNotasAtualizacao();
        }

        private void FecharModalNotasAtualizacao_Click(object sender, RoutedEventArgs e)
        {
            try { File.WriteAllText(CaminhoArquivoVersaoVista, VersaoAtual, Encoding.UTF8); } catch { }

            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(200)));
            var fadeOut = new DoubleAnimation(ModalNotasAtualizacao.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (s, ev) => ModalNotasAtualizacao.Visibility = Visibility.Collapsed;
            ModalNotasAtualizacao.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        #endregion

        #region BANDEJA DO SISTEMA + MINI-PAINEL FLUTUANTE + FADE-OUT SUAVE

        private void InicializarBandejaSistema()
        {
            try
            {
                _notifyIcon = new System.Windows.Forms.NotifyIcon
                {
                    Text = $"PRONTO v{VersaoAtual} • Bancada Técnica",
                    Visible = true
                };

                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                    _notifyIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                else
                    _notifyIcon.Icon = System.Drawing.SystemIcons.Application;

                _notifyIcon.MouseClick += (s, ev) =>
                {
                    if (ev.Button == System.Windows.Forms.MouseButtons.Right)
                        Dispatcher.Invoke(AbrirMiniPainelBandeja);
                };

                _notifyIcon.MouseDoubleClick += (s, ev) =>
                {
                    if (ev.Button == System.Windows.Forms.MouseButtons.Left)
                        Dispatcher.Invoke(RestaurarDaBandeja);
                };
            }
            catch { }
        }

        private void MinimizarParaBandeja()
        {
            _naBandeja = true;
            DoubleAnimation fadeOut = new DoubleAnimation(this.Opacity, 0.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (s, e) =>
            {
                this.Hide();
                this.ShowInTaskbar = false;

                if (!_avisoBandejaExibido && _notifyIcon != null)
                {
                    _avisoBandejaExibido = true;
                    _notifyIcon.ShowBalloonTip(
                        3500,
                        "PRONTO em segundo plano",
                        "O PRONTO continua rodando na bandeja do sistema. Clique com o botão direito para ações rápidas ou dê 2 cliques para abrir.",
                        System.Windows.Forms.ToolTipIcon.Info);
                }
            };
            this.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void RestaurarDaBandeja()
        {
            _miniPainelBandeja?.Hide();
            _naBandeja = false;
            this.ShowInTaskbar = true;
            this.Show();
            this.WindowState = WindowState.Normal;
            this.Activate();
            this.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private void AbrirMiniPainelBandeja()
        {
            if (_miniPainelBandeja != null && _miniPainelBandeja.IsVisible)
            {
                _miniPainelBandeja.Hide();
                return;
            }

            if (_miniPainelBandeja == null)
                _miniPainelBandeja = CriarMiniPainelBandeja();

            var workArea = SystemParameters.WorkArea;
            _miniPainelBandeja.Left = workArea.Right - _miniPainelBandeja.Width - 12;
            _miniPainelBandeja.Top = workArea.Bottom - _miniPainelBandeja.Height - 12;
            _miniPainelBandeja.Opacity = 0;
            _miniPainelBandeja.Show();
            _miniPainelBandeja.Activate();
            _miniPainelBandeja.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
        }

        private Window CriarMiniPainelBandeja()
        {
            Window win = new Window
            {
                Width = 248,
                Height = 310,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize
            };

            win.Deactivated += (s, e) => win.Hide();

            Border container = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(34, 38, 48)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.55 }
            };

            StackPanel stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = $"PRONTO v{VersaoAtual} • AÇÕES RÁPIDAS",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(4, 2, 4, 10)
            });

            Button CriarBotaoAcao(string texto, Action acao, bool destaque = false)
            {
                Button b = new Button
                {
                    Content = texto,
                    Style = (Style)this.FindResource(destaque ? "BtnPrimarioNti" : "BtnVidroSecundario"),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                    Padding = new Thickness(12, 7, 12, 7),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                b.Click += (s, e) => { win.Hide(); acao(); };
                return b;
            }

            stack.Children.Add(CriarBotaoAcao("Teste de Velocidade", () =>
            {
                RestaurarDaBandeja();
                SelecionarModulo("Velocimetro");
                if (!_velocimetroEmExecucao)
                    BtnIniciarSpeedTest_Click(this, new RoutedEventArgs());
            }));

            stack.Children.Add(CriarBotaoAcao("Trocar DNS → Cloudflare (1.1.1.1)", () =>
            {
                _ = AplicarDnsPorPresetAsync("CLOUDFLARE");
            }));

            stack.Children.Add(CriarBotaoAcao("Reiniciar Adaptador de Rede", () =>
            {
                _ = ExecutarReiniciarAdaptadorAsync();
            }));

            stack.Children.Add(CriarBotaoAcao("Corrigir Pastas Comp. (SMB)", () =>
            {
                _ = ExecutarCorrigirPastasCompAsync();
            }));

            stack.Children.Add(CriarBotaoAcao("Abrir Backup Inteligente", () =>
            {
                RestaurarDaBandeja();
                SelecionarModulo("Backup");
            }));

            stack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), Margin = new Thickness(0, 4, 0, 8) });

            stack.Children.Add(CriarBotaoAcao("Abrir Painel Completo", RestaurarDaBandeja, destaque: true));
            stack.Children.Add(CriarBotaoAcao("Encerrar PRONTO", () => this.Close()));

            container.Child = stack;
            win.Content = container;
            return win;
        }

        private void BtnMinimizar_Click(object sender, RoutedEventArgs e) => MinimizarParaBandeja();

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_fechamentoConfirmado) return;

            e.Cancel = true;
            _isClosing = true;
            _timerHeartbeatLicenca?.Stop();
            if (!string.IsNullOrEmpty(_chaveAtivaHash))
                _ = LicenseTelemetryService.NotificarSaidaAsync(_chaveAtivaHash, VersaoAtual);

            _ctsSpeedTest?.Cancel();
            _ctsOffice?.Cancel();
            _ctsPerfilPosFormat?.Cancel();
            _ctsBackupExec?.Cancel();
            _ctsRaioX?.Cancel();
            _ctsRadarLan?.Cancel();
            _syncTempoReal.Parar();
            _stressEngine.Parar();
            _ = BackupEngineService.DesmontarImagemAtualAsync();
            EncerrarMonitoramentoVram();
            VpnService.DesconectarELimparSincrono();

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            _miniPainelBandeja?.Close();

            DoubleAnimation fadeOut = new DoubleAnimation(this.Opacity, 0.0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (s, ev) =>
            {
                _fechamentoConfirmado = true;
                Application.Current.Shutdown();
            };
            this.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        #endregion

        #region MAPA E BOTOES DE APLICATIVOS (WINGET)

        private bool _instalandoAppsWinget = false;

        private (System.Windows.Controls.CheckBox Chk, string Nome, string WingetId)[] ObterMapaAppsWinget() => new[]
        {
            (ChkChrome,      "Google Chrome", "Google.Chrome"),
            (ChkAnyDesk,     "AnyDesk",       "AnyDeskSoftwareGmbH.AnyDesk"),
            (ChkWinRar,      "WinRAR",        "RARLab.WinRAR"),
            (ChkAdobeReader, "Adobe Reader",  "Adobe.Acrobat.Reader.64-bit"),
            (Chk7Zip,        "7-Zip",         "7zip.7zip"),
            (ChkVlc,         "VLC Player",    "VideoLAN.VLC"),
            (ChkFirefox,     "Firefox",       "Mozilla.Firefox"),
            (ChkLibreOffice, "LibreOffice",   "TheDocumentFoundation.LibreOffice")
        };

        private void BtnMarcarTodosApps_Click(object sender, RoutedEventArgs e)
        {
            if (_instalandoAppsWinget) return;
            foreach (var item in ObterMapaAppsWinget())
            {
                item.Chk.IsChecked = true;
                item.Chk.Tag = null;
            }
            TxtStatusInstalador.Text = _idiomaIngles
                ? "All apps have been selected."
                : "Todos os aplicativos foram selecionados.";
        }

        private void BtnLimparSelecaoApps_Click(object sender, RoutedEventArgs e)
        {
            if (_instalandoAppsWinget) return;
            foreach (var item in ObterMapaAppsWinget())
            {
                item.Chk.IsChecked = false;
                item.Chk.Tag = null;
            }
            TxtStatusInstalador.Text = _idiomaIngles
                ? "Selection cleared. Check the apps you want to install."
                : "Seleção limpa. Marque os aplicativos desejados.";
        }

        #endregion

        #region AUTO-UPDATE COM MODAL PROPRIO

        private void AbrirModalUpdate(string titulo, string mensagem, bool mostrarInstalar)
        {
            TxtModalUpdateTitulo.Text = titulo;
            TxtModalUpdateMensagem.Text = mensagem;
            BarraProgressoUpdate.Visibility = Visibility.Collapsed;
            TxtStatusDownloadUpdate.Visibility = Visibility.Collapsed;
            PainelBotoesUpdate.Visibility = Visibility.Visible;
            BtnFecharModalUpdateX.Visibility = Visibility.Visible;
            BtnConfirmarUpdate.Visibility = mostrarInstalar ? Visibility.Visible : Visibility.Collapsed;
            BtnAdiarUpdate.Content = mostrarInstalar ? "Mais tarde" : "Fechar";

            ModalUpdate.Visibility = Visibility.Visible;
            ModalUpdate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)));
        }

        private void FecharModalUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_baixandoUpdate) return;
            DoubleAnimation fadeOut = new DoubleAnimation(ModalUpdate.Opacity, 0.0, TimeSpan.FromMilliseconds(160));
            fadeOut.Completed += (s, ev) => ModalUpdate.Visibility = Visibility.Collapsed;
            ModalUpdate.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private async Task VerificarAtualizacaoSilenciosaAsync()
        {
            try
            {
                var (novaVersao, urlDownload) = await ConsultarUltimaReleaseAsync();
                if (!string.IsNullOrEmpty(novaVersao) && VersaoEhMaisNova(novaVersao, VersaoAtual))
                {
                    _versaoRemotaPendente = novaVersao;
                    _urlDownloadUpdatePendente = urlDownload;
                    TxtVersaoUpdate.Text = $"v{VersaoAtual} • update v{novaVersao}";
                    TxtVersaoUpdate.Foreground = new SolidColorBrush(CorVerde);
                }
            }
            catch { }
        }

        private async void BtnVerificarUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_baixandoUpdate) return;
            TxtVersaoUpdate.Text = "verificando...";
            try
            {
                var (novaVersao, urlDownload) = await ConsultarUltimaReleaseAsync();
                if (string.IsNullOrEmpty(novaVersao))
                {
                    TxtVersaoUpdate.Text = $"v{VersaoAtual}";
                    AbrirModalUpdate("Verificação de Atualização", "Não foi possível verificar atualizações no momento. Verifique sua conexão com a internet.", false);
                    return;
                }

                if (!VersaoEhMaisNova(novaVersao, VersaoAtual))
                {
                    TxtVersaoUpdate.Text = $"v{VersaoAtual}";
                    AbrirModalUpdate("PRONTO Atualizado", $"Você já está utilizando a versão mais recente do PRONTO (v{VersaoAtual}).", false);
                    return;
                }

                _versaoRemotaPendente = novaVersao;
                _urlDownloadUpdatePendente = urlDownload;
                TxtVersaoUpdate.Text = $"v{VersaoAtual} • update v{novaVersao}";
                TxtVersaoUpdate.Foreground = new SolidColorBrush(CorVerde);

                AbrirModalUpdate(
                    "Atualização Disponível",
                    $"Uma nova versão do PRONTO (v{novaVersao}) está disponível.\n\nDeseja instalar a nova versão agora?",
                    !string.IsNullOrEmpty(urlDownload));
            }
            catch
            {
                TxtVersaoUpdate.Text = $"v{VersaoAtual}";
                AbrirModalUpdate("Verificação de Atualização", "Não foi possível consultar o servidor de atualizações no momento.", false);
            }
        }

        private async void BtnConfirmarUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_baixandoUpdate || string.IsNullOrEmpty(_urlDownloadUpdatePendente)) return;
            _baixandoUpdate = true;

            PainelBotoesUpdate.Visibility = Visibility.Collapsed;
            BtnFecharModalUpdateX.Visibility = Visibility.Collapsed;
            BarraProgressoUpdate.Visibility = Visibility.Visible;
            TxtStatusDownloadUpdate.Visibility = Visibility.Visible;
            TxtModalUpdateMensagem.Text = $"Baixando a versão v{_versaoRemotaPendente} do PRONTO. O aplicativo será reiniciado automaticamente ao concluir.";
            TxtStatusDownloadUpdate.Text = "Iniciando download...";
            AnimarBarraFluida(BarraProgressoUpdate, 12, 200);

            try
            {
                await BaixarEAplicarUpdateAsync(_urlDownloadUpdatePendente);
            }
            catch
            {
                _baixandoUpdate = false;
                AbrirModalUpdate("Erro na Atualização", "Não foi possível concluir o download da atualização. Tente novamente em instantes.", false);
            }
        }

        private async Task<(string Versao, string UrlExe)> ConsultarUltimaReleaseAsync()
        {
            using HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"PRONTO-Updater/{VersaoAtual}");

            string json = await client.GetStringAsync($"https://api.github.com/repos/{RepoGitHub}/releases/latest");
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tag = (root.TryGetProperty("tag_name", out var t) ? t.GetString() : "") ?? "";
            string versaoLimpa = tag.TrimStart('v', 'V').Trim();
            string urlExe = "";

            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string nome = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    if (nome.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        urlExe = asset.TryGetProperty("browser_download_url", out var u) ? (u.GetString() ?? "") : "";
                        break;
                    }
                }
            }
            return (versaoLimpa, urlExe);
        }

        private bool VersaoEhMaisNova(string remota, string local)
        {
            if (Version.TryParse(remota, out var vRemota) && Version.TryParse(local, out var vLocal))
                return vRemota > vLocal;
            return !string.Equals(remota, local, StringComparison.OrdinalIgnoreCase);
        }

        private async Task BaixarEAplicarUpdateAsync(string urlExe)
        {
            string? exeAtual = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exeAtual)) return;

            string exeNovo = exeAtual + ".new";
            string batScript = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pronto_update.bat");

            using (HttpClient client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd($"PRONTO-Updater/{VersaoAtual}");
                using var response = await client.GetAsync(urlExe, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength;
                using var streamOrigem = await response.Content.ReadAsStreamAsync();
                using var streamDestino = new FileStream(exeNovo, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                byte[] buffer = new byte[81920];
                long lidosTotal = 0;
                int lidos;
                while ((lidos = await streamOrigem.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await streamDestino.WriteAsync(buffer, 0, lidos);
                    lidosTotal += lidos;
                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        double perc = (lidosTotal / (double)totalBytes.Value) * 100.0;
                        AnimarBarraFluida(BarraProgressoUpdate, perc, 120);
                        TxtStatusDownloadUpdate.Text = $"Baixando... {lidosTotal / 1024.0 / 1024.0:0.0} MB / {totalBytes.Value / 1024.0 / 1024.0:0.0} MB";
                    }
                }
            }

            AnimarBarraFluida(BarraProgressoUpdate, 100, 150);
            TxtStatusDownloadUpdate.Text = "Aplicando atualização e reiniciando...";

            var sbBat = new StringBuilder();
            sbBat.AppendLine("@echo off");
            sbBat.AppendLine("timeout /t 2 /nobreak >nul");
            sbBat.AppendLine($"move /y \"{exeNovo}\" \"{exeAtual}\"");
            sbBat.AppendLine($"start \"\" \"{exeAtual}\"");
            sbBat.AppendLine("del \"%~f0\"");
            File.WriteAllText(batScript, sbBat.ToString(), Encoding.ASCII);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{batScript}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });

            this.Close();
        }

        #endregion

        private void AnimarBarraFluida(ProgressBar barra, double valorAlvo, int duracaoMs = 380)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                double alvoLimpo = Math.Max(0.0, Math.Min(100.0, valorAlvo));
                DoubleAnimation anim = new DoubleAnimation
                {
                    To = alvoLimpo,
                    Duration = TimeSpan.FromMilliseconds(duracaoMs),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                barra.BeginAnimation(RangeBase.ValueProperty, anim);
            }));
        }

        private async Task<(int ExitCode, string Output)> ExecutarProcessoAsync(string arquivo, string argumentos, int timeoutMs = 600000)
        {
            return await Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = arquivo,
                        Arguments = argumentos,
                        WorkingDirectory = System.IO.Path.GetTempPath(),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using (Process? p = Process.Start(psi))
                    {
                        if (p == null) return (-1, "Não foi possível iniciar o processo.");
                        string stdout = p.StandardOutput.ReadToEnd();
                        string stderr = p.StandardError.ReadToEnd();
                        p.WaitForExit(timeoutMs);
                        return (p.ExitCode, string.IsNullOrWhiteSpace(stdout) ? stderr : stdout);
                    }
                }
                catch (Exception ex)
                {
                    return (-1, ex.Message);
                }
            });
        }

        #region REDE & NETDOCTOR (MODAIS FLUIDOS + DOCK FLUTUANTE)

        private string _acaoCorretivaRaioX = "";

        private void AbrirModalFluido(Grid modal, ScaleTransform escala)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            modal.Visibility = Visibility.Visible;
            modal.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 7.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
        }

        private void FecharModalFluido(Grid modal, ScaleTransform escala)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(200)));
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            var fadeOut = new DoubleAnimation(modal.Opacity, 0.0, TimeSpan.FromMilliseconds(170));
            fadeOut.Completed += (s, ev) => modal.Visibility = Visibility.Collapsed;
            modal.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private NetworkInterface? ObterAdaptadorAtivo()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                         && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                         && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any())
                .FirstOrDefault();
        }

        private async Task AtualizarTelemetriaConexaoAsync()
        {
            var info = await Task.Run(() =>
            {
                var nic = ObterAdaptadorAtivo();
                if (nic == null) return (Ativo: false, Texto: "Sem interface de rede ativa");

                var props = nic.GetIPProperties();
                string ip = props.UnicastAddresses
                    .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "--";
                string dns = props.DnsAddresses
                    .FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "DHCP";
                string tipo = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : nic.Name;

                return (Ativo: true, Texto: $"{tipo}  •  {ip}  •  DNS {dns}");
            });

            DotTelemetriaRede.Fill = new SolidColorBrush(info.Ativo ? CorVerde : CorVermelho);
            TxtTelemetriaRedeTopo.Text = info.Texto;
        }

        private void BtnAbrirModalRaioX_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalFluido(ModalRaioXRede, EscalaModalRaioX);
            _ = ExecutarRaioXAnimadoAsync();
        }

        private void FecharModalRaioX_Click(object sender, RoutedEventArgs e)
        {
            _ctsRaioX?.Cancel();
            FecharModalFluido(ModalRaioXRede, EscalaModalRaioX);
        }

        private void BtnExecutarRaioXRede_Click(object sender, RoutedEventArgs e)
            => _ = ExecutarRaioXAnimadoAsync();

        private void DefinirScanNo(Grid anelScan, RotateTransform rotacao, bool ativo)
        {
            if (ativo)
            {
                anelScan.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                rotacao.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(950))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
            }
            else
            {
                anelScan.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)));
                rotacao.BeginAnimation(RotateTransform.AngleProperty, null);
            }
        }

        private async Task AnimarFeixeConectorAsync(Border feixe, ScaleTransform escala, Color cor)
        {
            feixe.Background = new SolidColorBrush(cor);
            var anim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            await Task.Delay(340);
        }

        private void PintarNoRede(Border no, Ellipse glow, TextBlock icone, Color cor, bool ativo)
        {
            SolidColorBrush brush = new SolidColorBrush(cor);
            no.BorderBrush = brush;
            icone.Foreground = brush;
            glow.Fill = brush;
            glow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(ativo ? 0.45 : 0.12, TimeSpan.FromMilliseconds(280)));
        }

        private void AtualizarVereditoRaioX(string mensagem, Color cor, string? acaoTag = null, string? textoBotao = null)
        {
            TxtVereditoRaioX.Text = mensagem;
            IndicadorVereditoRaioX.Fill = new SolidColorBrush(cor);

            _acaoCorretivaRaioX = acaoTag ?? "";
            if (!string.IsNullOrEmpty(acaoTag) && !string.IsNullOrEmpty(textoBotao))
            {
                BtnAcaoRapidaRaioX.Content = textoBotao;
                BtnAcaoRapidaRaioX.Visibility = Visibility.Visible;
            }
            else
            {
                BtnAcaoRapidaRaioX.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnAbrirModalDns_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalFluido(ModalDnsRapido, EscalaModalDns);
            _ = CarregarEstadoELatenciaDnsAsync();
        }

        private void FecharModalDns_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalDnsRapido, EscalaModalDns);

        private void MarcarDotDnsAtivo(string preset)
        {
            var cinza = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            var verde = new SolidColorBrush(CorVerde);
            DotDnsDhcp.Fill = preset == "DHCP" ? verde : cinza;
            DotDnsCloudflare.Fill = preset == "CLOUDFLARE" ? verde : cinza;
            DotDnsGoogle.Fill = preset == "GOOGLE" ? verde : cinza;
            DotDnsAdguard.Fill = preset == "ADGUARD" ? verde : cinza;
        }

        private async Task CarregarEstadoELatenciaDnsAsync()
        {
            TxtPingDnsCloudflare.Text = "...";
            TxtPingDnsGoogle.Text = "...";
            TxtPingDnsAdguard.Text = "...";
            BadgeFastCloudflare.Visibility = Visibility.Collapsed;
            BadgeFastGoogle.Visibility = Visibility.Collapsed;
            BadgeFastAdguard.Visibility = Visibility.Collapsed;
            TxtStatusModalDns.Text = "Medindo latência real dos servidores DNS...";

            var nic = ObterAdaptadorAtivo();
            if (nic != null)
            {
                TxtSubtituloModalDns.Text = $"Adaptador ativo: {nic.Name}";
                var dnsAtual = nic.GetIPProperties().DnsAddresses
                    .FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "";

                string presetAtual = dnsAtual switch
                {
                    "1.1.1.1" or "1.0.0.1" => "CLOUDFLARE",
                    "8.8.8.8" or "8.8.4.4" => "GOOGLE",
                    "94.140.14.14" or "94.140.15.15" => "ADGUARD",
                    _ => "DHCP"
                };
                MarcarDotDnsAtivo(presetAtual);
            }
            else
            {
                TxtSubtituloModalDns.Text = "Nenhum adaptador de rede ativo detectado.";
                MarcarDotDnsAtivo("");
            }

            async Task<long> PingDnsAsync(string ip)
            {
                try
                {
                    using Ping p = new Ping();
                    var rep = await p.SendPingAsync(ip, 1200);
                    return rep.Status == IPStatus.Success ? rep.RoundtripTime : -1;
                }
                catch { return -1; }
            }

            var tCf = PingDnsAsync("1.1.1.1");
            var tGg = PingDnsAsync("8.8.8.8");
            var tAg = PingDnsAsync("94.140.14.14");
            await Task.WhenAll(tCf, tGg, tAg);

            long msCf = tCf.Result, msGg = tGg.Result, msAg = tAg.Result;
            TxtPingDnsCloudflare.Text = msCf >= 0 ? $"{msCf} ms" : "Offline";
            TxtPingDnsGoogle.Text = msGg >= 0 ? $"{msGg} ms" : "Offline";
            TxtPingDnsAdguard.Text = msAg >= 0 ? $"{msAg} ms" : "Offline";

            var validos = new List<(string Tag, long Ms)>();
            if (msCf >= 0) validos.Add(("CLOUDFLARE", msCf));
            if (msGg >= 0) validos.Add(("GOOGLE", msGg));
            if (msAg >= 0) validos.Add(("ADGUARD", msAg));

            if (validos.Count > 0)
            {
                var melhor = validos.OrderBy(x => x.Ms).First();
                BadgeFastCloudflare.Visibility = melhor.Tag == "CLOUDFLARE" ? Visibility.Visible : Visibility.Collapsed;
                BadgeFastGoogle.Visibility = melhor.Tag == "GOOGLE" ? Visibility.Visible : Visibility.Collapsed;
                BadgeFastAdguard.Visibility = melhor.Tag == "ADGUARD" ? Visibility.Visible : Visibility.Collapsed;
                TxtStatusModalDns.Text = $"Clique no perfil desejado para aplicar • Menor latência: {melhor.Ms} ms";
            }
            else
            {
                TxtStatusModalDns.Text = "Sem resposta de ping externo. Ainda é possível alterar o DNS.";
            }
        }

        private async void BtnSelecionarDns_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string preset) return;
            await AplicarDnsPorPresetAsync(preset);
        }

        private async Task AplicarDnsPorPresetAsync(string preset)
        {
            var nic = ObterAdaptadorAtivo();
            if (nic == null)
            {
                TxtStatusModalDns.Text = "Nenhum adaptador de rede ativo encontrado.";
                return;
            }

            TxtStatusModalDns.Text = $"Aplicando DNS em '{nic.Name}' e atualizando cache...";

            string psCmd = preset switch
            {
                "CLOUDFLARE" => $"Set-DnsClientServerAddress -InterfaceAlias '{nic.Name}' -ServerAddresses ('1.1.1.1','1.0.0.1')",
                "GOOGLE" => $"Set-DnsClientServerAddress -InterfaceAlias '{nic.Name}' -ServerAddresses ('8.8.8.8','8.8.4.4')",
                "ADGUARD" => $"Set-DnsClientServerAddress -InterfaceAlias '{nic.Name}' -ServerAddresses ('94.140.14.14','94.140.15.15')",
                _ => $"Set-DnsClientServerAddress -InterfaceAlias '{nic.Name}' -ResetServerAddresses"
            };

            await ExecutarProcessoAsync("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{psCmd}\"", 20000);
            await ExecutarProcessoAsync("ipconfig.exe", "/flushdns", 10000);

            MarcarDotDnsAtivo(preset);
            TxtStatusModalDns.Text = $"DNS aplicado com sucesso em '{nic.Name}'!";
            await AtualizarTelemetriaConexaoAsync();
        }

        private void BtnAbrirModalReparos_Click(object sender, RoutedEventArgs e)
            => AbrirModalFluido(ModalReparosRede, EscalaModalReparos);

        private void FecharModalReparos_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalReparosRede, EscalaModalReparos);

        private async Task ExecutarCorrigirPastasCompAsync()
        {
            string psScript =
                "Set-SmbClientConfiguration -EnableInsecureGuestLogons $true -RequireSecuritySignature $false -Force -ErrorAction SilentlyContinue; " +
                "Set-SmbServerConfiguration -RequireSecuritySignature $false -Force -ErrorAction SilentlyContinue; " +
                "New-Item -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\LanmanWorkstation\\Parameters' -Force | Out-Null; " +
                "Set-ItemProperty -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\LanmanWorkstation\\Parameters' -Name 'AllowInsecureGuestAuth' -Value 1 -Type DWord -Force; " +
                "Get-NetConnectionProfile | Set-NetConnectionProfile -NetworkCategory Private -ErrorAction SilentlyContinue; " +
                "Set-Service -Name 'FDResPub' -StartupType Automatic -ErrorAction SilentlyContinue; " +
                "Start-Service -Name 'FDResPub' -ErrorAction SilentlyContinue; " +
                "Set-Service -Name 'fdPHost' -StartupType Automatic -ErrorAction SilentlyContinue; " +
                "Start-Service -Name 'fdPHost' -ErrorAction SilentlyContinue;";

            await ExecutarProcessoAsync("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + psScript + "\"", 60000);
        }

        private async Task ExecutarReiniciarAdaptadorAsync()
        {
            var nic = ObterAdaptadorAtivo();
            string cmd = nic != null
                ? $"Restart-NetAdapter -Name '{nic.Name}' -Confirm:$false"
                : "Get-NetAdapter | Where-Object {$_.Status -eq 'Up'} | Restart-NetAdapter -Confirm:$false";
            await ExecutarProcessoAsync("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"", 30000);
        }

        private async void BtnRedePastas_Click(object sender, RoutedEventArgs e)
        {
            if (BtnRedePastas.Tag as string == "INSTALLING") return;
            BtnRedePastas.Tag = "INSTALLING";
            TxtStatusRedeAcao.Text = "Aplicando correção de Pastas Compartilhadas (SMB Convidado + Rede Privada)...";
            await ExecutarCorrigirPastasCompAsync();
            BtnRedePastas.Tag = "DONE";
            TxtStatusRedeAcao.Text = "Pastas Compartilhadas corrigidas com sucesso!";
        }

        private async void BtnRedeAdaptador_Click(object sender, RoutedEventArgs e)
        {
            if (BtnRedeAdaptador.Tag as string == "INSTALLING") return;
            BtnRedeAdaptador.Tag = "INSTALLING";
            TxtStatusRedeAcao.Text = "Reiniciando adaptador de rede ativo...";
            await ExecutarReiniciarAdaptadorAsync();
            BtnRedeAdaptador.Tag = "DONE";
            TxtStatusRedeAcao.Text = "Adaptador de rede reiniciado com sucesso!";
            _ = AtualizarTelemetriaConexaoAsync();
        }

        private async void BtnRedeCirurgico_Click(object sender, RoutedEventArgs e)
        {
            if (BtnRedeCirurgico.Tag as string == "INSTALLING") return;
            BtnRedeCirurgico.Tag = "INSTALLING";
            TxtStatusRedeAcao.Text = "Executando Flush DNS, limpeza ARP e renovação de IP (DHCP)...";
            await ExecutarProcessoAsync("ipconfig.exe", "/flushdns", 15000);
            await ExecutarProcessoAsync("arp.exe", "-d *", 15000);
            await ExecutarProcessoAsync("ipconfig.exe", "/release", 20000);
            await ExecutarProcessoAsync("ipconfig.exe", "/renew", 25000);
            BtnRedeCirurgico.Tag = "DONE";
            TxtStatusRedeAcao.Text = "Flush / Renew concluído! Cache DNS, ARP e IP renovados.";
            _ = AtualizarTelemetriaConexaoAsync();
        }

        private async void BtnRedeResetNuclear_Click(object sender, RoutedEventArgs e)
        {
            if (BtnRedeResetNuclear.Tag as string == "INSTALLING") return;
            BtnRedeResetNuclear.Tag = "INSTALLING";
            TxtStatusRedeAcao.Text = "Resetando Winsock, TCP/IP e removendo proxies travados...";
            await ExecutarProcessoAsync("netsh.exe", "winsock reset", 20000);
            await ExecutarProcessoAsync("netsh.exe", "int ip reset", 20000);
            try
            {
                using RegistryKey? rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                rk?.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                rk?.DeleteValue("ProxyServer", false);
            }
            catch { }
            BtnRedeResetNuclear.Tag = "DONE";
            TxtStatusRedeAcao.Text = "Reset Nuclear concluído! Pilha TCP/IP restaurada e proxy limpo.";
        }

        private void AbrirModalRadarLan()
        {
            ModalRadarLan.Visibility = Visibility.Visible;
            ModalRadarLan.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)));
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0.0, 7.0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private void FecharModalRadarLan_Click(object sender, RoutedEventArgs e)
        {
            _ctsRadarLan?.Cancel();
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(200)));
            DoubleAnimation fadeOut = new DoubleAnimation(ModalRadarLan.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (s, ev) => ModalRadarLan.Visibility = Visibility.Collapsed;
            ModalRadarLan.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        #endregion

        #region VPN PORTATIL

        private static Brush CriarBrushCongelado(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static readonly Brush VpnCorConectado = CriarBrushCongelado("#22C55E");
        private static readonly Brush VpnCorErro = CriarBrushCongelado("#EF4444");
        private static readonly Brush VpnCorInativo = CriarBrushCongelado("#475569");

        private void AtualizarVisibilidadePaineisVpn()
        {
            PainelPaisVpn.Visibility = RbVpnPais.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
            PainelArquivoConfVpn.Visibility = RbVpnConf.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void GarantirListaPaisesVpn()
        {
            if (CmbPaisVpn.ItemsSource == null)
            {
                var paises = VpnService.ObterPaisesDisponiveis();
                CmbPaisVpn.ItemsSource = paises;
                if (paises.Count > 0)
                    CmbPaisVpn.SelectedIndex = 0;
            }
        }

        private void ModoVpn_Click(object sender, RoutedEventArgs e)
        {
            AtualizarVisibilidadePaineisVpn();
            if (RbVpnPais.IsChecked == true)
                GarantirListaPaisesVpn();
        }

        private async void BtnAbrirModalVpn_Click(object sender, RoutedEventArgs e)
        {
            GarantirListaPaisesVpn();
            AtualizarVisibilidadePaineisVpn();
            AtualizarBotaoToggleVpn();
            AbrirModalFluido(ModalVpn, EscalaModalVpn);

            if (!VpnService.Conectado)
                await VpnService.LimparResiduosLegadosSeNecessarioAsync();

            await AtualizarTelemetriaVpnAsync();
            AtualizarBotaoToggleVpn();
        }

        private void FecharModalVpn_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalVpn, EscalaModalVpn);

        private void AtualizarBotaoToggleVpn(bool emAndamento = false)
        {
            bool conectado = VpnService.Conectado;
            BtnConectarVpn.IsEnabled = !emAndamento;
            CmbPaisVpn.IsEnabled = !emAndamento && !conectado;
            RbVpnPais.IsEnabled = !emAndamento && !conectado;
            RbVpnWarp.IsEnabled = !emAndamento && !conectado;
            RbVpnConf.IsEnabled = !emAndamento && !conectado;

            if (emAndamento)
            {
                BtnConectarVpn.Content = conectado ? "Desconectando..." : "Conectando...";
                return;
            }

            if (conectado)
            {
                BtnConectarVpn.Content = "Desconectar";
                BtnConectarVpn.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
                BtnConectarVpn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xEF, 0x44, 0x44));
                BtnConectarVpn.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
            }
            else
            {
                BtnConectarVpn.Content = "Conectar";
                BtnConectarVpn.Background = new SolidColorBrush(Color.FromArgb(0x24, 0x38, 0xBD, 0xF8));
                BtnConectarVpn.BorderBrush = new SolidColorBrush(Color.FromArgb(0x75, 0x38, 0xBD, 0xF8));
                BtnConectarVpn.Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE));
            }
        }

        private async void BtnConectarVpn_Click(object sender, RoutedEventArgs e)
        {
            bool desconectando = VpnService.Conectado;
            try
            {
                AtualizarBotaoToggleVpn(emAndamento: true);

                Action<string> reportar = msg =>
                    Dispatcher.Invoke(() => TxtStatusVpn.Text = msg);

                if (desconectando)
                {
                    await VpnService.DesconectarAsync(reportar);

                    TxtVpnResumoConf.Text = "Endpoint: --";
                    await AtualizarTelemetriaVpnAsync();
                    DefinirIndicadorVpn(VpnCorInativo);
                    TxtStatusVpn.Text = "Túnel encerrado e rede restaurada.";
                    MostrarToast("VPN desconectada", "Túnel encerrado e rede restaurada.", TipoToast.Info);
                    _ = DetetarServidorRealAsync();
                    return;
                }

                if (RbVpnPais.IsChecked == true)
                {
                    GarantirListaPaisesVpn();
                    if (CmbPaisVpn.SelectedItem is not VpnPaisOption pais)
                        throw new Exception("Selecione um país antes de conectar.");

                    await VpnService.ConectarPorPaisTorAsync(pais.CodigoPais, reportar);
                }
                else if (RbVpnConf.IsChecked == true)
                {
                    string caminho = TxtCaminhoConfVpn.Text?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(caminho) || !File.Exists(caminho))
                        throw new FileNotFoundException("Selecione um arquivo .conf válido antes de conectar.");

                    await VpnService.ConectarArquivoConfAsync(caminho, reportar);
                }
                else
                {
                    await VpnService.ConectarWarpAsync(reportar);
                }

                TxtVpnResumoConf.Text = $"Endpoint: {VpnService.EndpointAtivo}";
                await AtualizarTelemetriaVpnAsync();
                DefinirIndicadorVpn(VpnCorConectado);
                TxtStatusVpn.Text = $"Túnel ativo e validado ({VpnService.EndpointAtivo}).";
                MostrarToast("VPN conectada", $"Saída ativa: {TxtVpnIpAtual.Text} ({TxtVpnColo.Text})", TipoToast.Sucesso);
                _ = DetetarServidorRealAsync();
            }
            catch (Exception ex)
            {
                TxtStatusVpn.Text = ex.Message;
                DefinirIndicadorVpn(VpnCorErro);
                MostrarToast("Falha na VPN", ex.Message, TipoToast.Erro, 4500);
            }
            finally
            {
                AtualizarBotaoToggleVpn(emAndamento: false);
            }
        }

        private void BtnEscolherConfVpn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "WireGuard Config (*.conf)|*.conf|Todos os arquivos (*.*)|*.*"
            };

            if (dlg.ShowDialog() != true)
                return;

            RbVpnConf.IsChecked = true;
            AtualizarVisibilidadePaineisVpn();
            TxtCaminhoConfVpn.Text = dlg.FileName;
            var resumo = VpnService.LerResumoConf(dlg.FileName);
            TxtVpnResumoConf.Text = resumo.Valido
                ? $"Endpoint: {resumo.Endpoint}"
                : "Perfil .conf inválido";
        }

        private async Task AtualizarTelemetriaVpnAsync()
        {
            var info = await VpnService.ConsultarTraceConexaoAsync();
            TxtVpnIpAtual.Text = info.Ip;
            TxtVpnColo.Text = info.WarpAtivo ? $"{info.Colo} (WARP)" : info.Colo;
            TxtVpnLocalizacao.Text = string.Join(
                " • ",
                new[] { info.Cidade, info.Pais, info.Provedor }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        private void DefinirIndicadorVpn(Brush cor)
        {
            if (FindName("DotStatusVpnDock") is Shape dot)
                dot.Fill = cor;

            Color corGlow = Color.FromRgb(0x38, 0xBD, 0xF8);
            Color corMid = Color.FromArgb(0xF2, 0xBA, 0xE6, 0xFD);
            Color corTail = Color.FromArgb(0xCC, 0x38, 0xBD, 0xF8);
            Color corSombra = Color.FromArgb(0x80, 0x38, 0xBD, 0xF8);

            if (ReferenceEquals(cor, VpnCorConectado))
            {
                corGlow = Color.FromRgb(0x22, 0xC5, 0x5E);
                corMid = Color.FromArgb(0xF2, 0xBB, 0xF7, 0xD0);
                corTail = Color.FromArgb(0xCC, 0x22, 0xC5, 0x5E);
                corSombra = Color.FromArgb(0x80, 0x22, 0xC5, 0x5E);
            }
            else if (ReferenceEquals(cor, VpnCorErro))
            {
                corGlow = Color.FromRgb(0xEF, 0x44, 0x44);
                corMid = Color.FromArgb(0xF2, 0xFE, 0xCA, 0xCA);
                corTail = Color.FromArgb(0xCC, 0xEF, 0x44, 0x44);
                corSombra = Color.FromArgb(0x80, 0xEF, 0x44, 0x44);
            }

            if (FindName("GlowFantasmaVpn") is DropShadowEffect glow)
                glow.Color = corGlow;
            if (FindName("FantasmaMidStop") is GradientStop midStop)
                midStop.Color = corMid;
            if (FindName("FantasmaTailStop") is GradientStop tailStop)
                tailStop.Color = corTail;
            if (FindName("FantasmaSombraStop") is GradientStop sombraStop)
                sombraStop.Color = corSombra;
            if (FindName("PathFantasmaDock") is Shape fantasmaDock)
                fantasmaDock.Fill = new SolidColorBrush(corGlow);
        }

        private enum TipoToast
        {
            Sucesso,
            Info,
            Aviso,
            Erro
        }

        private DispatcherTimer? _timerToast;

        private void MostrarToast(string titulo, string mensagem, TipoToast tipo = TipoToast.Info, int duracaoMs = 3600)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => MostrarToast(titulo, mensagem, tipo, duracaoMs));
                return;
            }

            if (ToastNotificacao == null)
                return;

            (Color cor, string icone) = tipo switch
            {
                TipoToast.Sucesso => (Color.FromRgb(0x22, 0xC5, 0x5E), "\uE73E"),
                TipoToast.Aviso => (Color.FromRgb(0xF5, 0x9E, 0x0B), "\uE7BA"),
                TipoToast.Erro => (Color.FromRgb(0xEF, 0x44, 0x44), "\uEA39"),
                _ => (Color.FromRgb(0x38, 0xBD, 0xF8), "\uE946")
            };

            var brush = new SolidColorBrush(cor);
            ToastFaixaCor.Background = brush;
            ToastIcone.Foreground = brush;
            ToastIcone.Text = icone;
            ToastTitulo.Text = titulo;
            ToastMensagem.Text = mensagem;
            ToastMensagem.Visibility = string.IsNullOrWhiteSpace(mensagem) ? Visibility.Collapsed : Visibility.Visible;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ToastNotificacao.Visibility = Visibility.Visible;
            ToastNotificacao.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            ToastOffsetY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });

            _timerToast?.Stop();
            _timerToast = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1500, duracaoMs)) };
            _timerToast.Tick += (_, _) =>
            {
                _timerToast?.Stop();
                OcultarToast();
            };
            _timerToast.Start();
        }

        private void OcultarToast()
        {
            if (ToastNotificacao == null || ToastNotificacao.Visibility != Visibility.Visible)
                return;

            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(ToastNotificacao.Opacity, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                if (ToastNotificacao.Opacity <= 0.01)
                    ToastNotificacao.Visibility = Visibility.Collapsed;
            };
            ToastNotificacao.BeginAnimation(UIElement.OpacityProperty, fade);
            ToastOffsetY.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, 14.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }

        private void ToastNotificacao_Click(object sender, MouseButtonEventArgs e)
        {
            _timerToast?.Stop();
            OcultarToast();
            e.Handled = true;
        }

        private static void AnimarEntradaAba(FrameworkElement painel)
        {
            if (painel.RenderTransform is not TranslateTransform translate)
            {
                translate = new TranslateTransform();
                painel.RenderTransform = translate;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            painel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(175)) { EasingFunction = ease });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
        }

        private void ConfigurarArrastoModais()
        {
            if (Content is not Grid rootGrid)
                return;

            foreach (var modal in rootGrid.Children.OfType<Grid>())
            {
                if (string.IsNullOrEmpty(modal.Name) || !modal.Name.StartsWith("Modal", StringComparison.Ordinal))
                    continue;

                var card = modal.Children.OfType<Border>().FirstOrDefault();
                if (card == null)
                    continue;

                HabilitarArrastoEmModal(modal, card);
            }
        }

        private static void HabilitarArrastoEmModal(Grid modal, Border card)
        {
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(card, true);

            var dragTransform = new TranslateTransform();
            if (card.RenderTransform is TransformGroup grupoExistente && !grupoExistente.IsFrozen)
            {
                grupoExistente.Children.Add(dragTransform);
            }
            else if (card.RenderTransform != null && card.RenderTransform != Transform.Identity)
            {
                var novoGrupo = new TransformGroup();
                novoGrupo.Children.Add(card.RenderTransform);
                novoGrupo.Children.Add(dragTransform);
                card.RenderTransform = novoGrupo;
            }
            else
            {
                card.RenderTransform = dragTransform;
            }

            bool arrastando = false;
            Point pontoInicial = default;
            Point offsetInicial = default;

            modal.IsVisibleChanged += (_, _) =>
            {
                if (modal.Visibility == Visibility.Visible)
                {
                    arrastando = false;
                    dragTransform.BeginAnimation(TranslateTransform.XProperty, null);
                    dragTransform.BeginAnimation(TranslateTransform.YProperty, null);
                    dragTransform.X = 0;
                    dragTransform.Y = 0;
                    card.Cursor = null;
                }
            };

            card.MouseLeftButtonDown += (_, e) =>
            {
                if (ElementoBloqueiaArrastoModal(e.OriginalSource as DependencyObject, card))
                    return;

                if (e.ClickCount == 2)
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    dragTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                    dragTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                    e.Handled = true;
                    return;
                }

                double xAtual = dragTransform.X;
                double yAtual = dragTransform.Y;
                dragTransform.BeginAnimation(TranslateTransform.XProperty, null);
                dragTransform.BeginAnimation(TranslateTransform.YProperty, null);
                dragTransform.X = xAtual;
                dragTransform.Y = yAtual;

                arrastando = true;
                pontoInicial = e.GetPosition(modal);
                offsetInicial = new Point(xAtual, yAtual);
                card.Cursor = System.Windows.Input.Cursors.SizeAll;
                card.CaptureMouse();
                e.Handled = true;
            };

            card.MouseMove += (_, e) =>
            {
                if (!arrastando)
                    return;

                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    arrastando = false;
                    card.Cursor = null;
                    if (card.IsMouseCaptured)
                        card.ReleaseMouseCapture();
                    return;
                }

                Point atual = e.GetPosition(modal);
                double nx = offsetInicial.X + (atual.X - pontoInicial.X);
                double ny = offsetInicial.Y + (atual.Y - pontoInicial.Y);

                double maxX = Math.Max(40.0, (modal.ActualWidth - card.ActualWidth) / 2.0 - 10.0);
                double maxY = Math.Max(30.0, (modal.ActualHeight - card.ActualHeight) / 2.0 - 10.0);

                dragTransform.X = Math.Clamp(nx, -maxX, maxX);
                dragTransform.Y = Math.Clamp(ny, -maxY, maxY);
            };

            void EncerrarArrasto()
            {
                if (!arrastando)
                    return;

                arrastando = false;
                card.Cursor = null;
                if (card.IsMouseCaptured)
                    card.ReleaseMouseCapture();
            }

            card.MouseLeftButtonUp += (_, _) => EncerrarArrasto();
            card.LostMouseCapture += (_, _) => EncerrarArrasto();
        }

        private static bool ElementoBloqueiaArrastoModal(DependencyObject? origem, DependencyObject limite)
        {
            DependencyObject? atual = origem;
            while (atual != null && !ReferenceEquals(atual, limite))
            {
                if (atual is System.Windows.Controls.Primitives.ButtonBase
                    || atual is System.Windows.Controls.Primitives.TextBoxBase
                    || atual is PasswordBox
                    || atual is Selector
                    || atual is ListBoxItem
                    || atual is ComboBoxItem
                    || atual is RangeBase
                    || atual is Thumb
                    || atual is System.Windows.Documents.Hyperlink)
                {
                    return true;
                }

                if (atual is FrameworkElement fe && fe.Cursor == System.Windows.Input.Cursors.Hand)
                    return true;

                if (atual is Visual || atual is System.Windows.Media.Media3D.Visual3D)
                    atual = VisualTreeHelper.GetParent(atual);
                else
                    atual = LogicalTreeHelper.GetParent(atual);
            }

            return false;
        }

        #endregion


        #region NAVEGACAO, DASHBOARD, BACKUP, VELOCIMETRO, OFFICE, DEPLOY E LICENCA (RECUPERADO)

        private class PerfilBackupInfo
        {
            public string CaminhoBase { get; set; } = "";

            public string Descricao { get; set; } = "";

            public override string ToString()
            {
                return Descricao;
            }
        }

        private string _officeEdicaoSelecionada = "2021";

        private bool _officeEmExecucao = false;

        private CancellationTokenSource? _ctsOffice;

        private Process? _processoOfficeAtual;

        private readonly WindowsDeployer _deployer = new WindowsDeployer();

        private string? _isoSelecionada;

        private string? _caminhoWimMontado;

        private TaskCompletionSource<bool>? _tcsModalDeploy;

        private DispatcherTimer? _timerLiquido;

        private double _faseLiquida = 0.0;

        private double _progressoLiquidoAtual = 0.0;

        private double _progressoLiquidoAlvo = 18.0;

        private readonly StreamGeometry _geoLiquido1 = new StreamGeometry();

        private readonly StreamGeometry _geoLiquido2 = new StreamGeometry();

        private static string CaminhoArquivoLicenca => System.IO.Path.Combine(PastaDadosPronto, "pronto.lic");

        private void AtualizarDestaqueMenu(string ativo)
        {
            _moduloAtivo = ativo;
            FundoNavDashboard.Background = System.Windows.Media.Brushes.Transparent;
            FundoNavVelocimetro.Background = System.Windows.Media.Brushes.Transparent;
            FundoNavDiagnostico.Background = System.Windows.Media.Brushes.Transparent;
            FundoNavBackup.Background = System.Windows.Media.Brushes.Transparent;
            FundoNavPosFormatacao.Background = System.Windows.Media.Brushes.Transparent;
            SetaNavDashboard.Visibility = Visibility.Collapsed;
            SetaNavVelocimetro.Visibility = Visibility.Collapsed;
            SetaNavDiagnostico.Visibility = Visibility.Collapsed;
            SetaNavBackup.Visibility = Visibility.Collapsed;
            SetaNavPosFormatacao.Visibility = Visibility.Collapsed;
            SolidColorBrush foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
            TxtNavDashboard.Foreground = foreground;
            TxtNavVelocimetro.Foreground = foreground;
            TxtNavDiagnostico.Foreground = foreground;
            TxtNavBackup.Foreground = foreground;
            TxtNavPosFormatacao.Foreground = foreground;
            TxtNavDashboard.FontWeight = FontWeights.Normal;
            TxtNavVelocimetro.FontWeight = FontWeights.Normal;
            TxtNavDiagnostico.FontWeight = FontWeights.Normal;
            TxtNavBackup.FontWeight = FontWeights.Normal;
            TxtNavPosFormatacao.FontWeight = FontWeights.Normal;
            SolidColorBrush background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 38, 48));
            switch (ativo)
            {
            case "Performances":
                FundoNavDashboard.Background = background;
                TxtNavDashboard.Foreground = System.Windows.Media.Brushes.White;
                TxtNavDashboard.FontWeight = FontWeights.SemiBold;
                SetaNavDashboard.Visibility = Visibility.Visible;
                break;
            case "Velocimetro":
                FundoNavVelocimetro.Background = background;
                TxtNavVelocimetro.Foreground = System.Windows.Media.Brushes.White;
                TxtNavVelocimetro.FontWeight = FontWeights.SemiBold;
                SetaNavVelocimetro.Visibility = Visibility.Visible;
                break;
            case "Diagnostico":
                FundoNavDiagnostico.Background = background;
                TxtNavDiagnostico.Foreground = System.Windows.Media.Brushes.White;
                TxtNavDiagnostico.FontWeight = FontWeights.SemiBold;
                SetaNavDiagnostico.Visibility = Visibility.Visible;
                break;
            case "Backup":
                FundoNavBackup.Background = background;
                TxtNavBackup.Foreground = System.Windows.Media.Brushes.White;
                TxtNavBackup.FontWeight = FontWeights.SemiBold;
                SetaNavBackup.Visibility = Visibility.Visible;
                break;
            case "PosFormatacao":
                FundoNavPosFormatacao.Background = background;
                TxtNavPosFormatacao.Foreground = System.Windows.Media.Brushes.White;
                TxtNavPosFormatacao.FontWeight = FontWeights.SemiBold;
                SetaNavPosFormatacao.Visibility = Visibility.Visible;
                break;
            }
        }

        private void SelecionarModulo(string modulo)
        {
            FrameworkElement? painelAlvo = modulo switch
            {
                "Performances" => PainelPerformances,
                "Velocimetro" => PainelVelocimetro,
                "Diagnostico" => PainelDiagnostico,
                "Backup" => PainelBackup,
                "PosFormatacao" => PainelPosFormatacao,
                _ => null
            };

            bool mudouAba = !string.Equals(_moduloAtivo, modulo, StringComparison.Ordinal) || painelAlvo?.Visibility != Visibility.Visible;
            _moduloAtivo = modulo;

            PainelPerformances.Visibility = ((!(modulo == "Performances")) ? Visibility.Collapsed : Visibility.Visible);
            PainelVelocimetro.Visibility = ((!(modulo == "Velocimetro")) ? Visibility.Collapsed : Visibility.Visible);
            PainelDiagnostico.Visibility = ((!(modulo == "Diagnostico")) ? Visibility.Collapsed : Visibility.Visible);
            PainelBackup.Visibility = ((!(modulo == "Backup")) ? Visibility.Collapsed : Visibility.Visible);
            PainelPosFormatacao.Visibility = ((!(modulo == "PosFormatacao")) ? Visibility.Collapsed : Visibility.Visible);
            AtualizarDestaqueMenu(modulo);
            HeaderTituloPagina.Visibility = Visibility.Collapsed;

            if (mudouAba && painelAlvo != null)
            {
                AnimarEntradaAba(painelAlvo);
            }
            TextBlock txtTituloPrincipal = TxtTituloPrincipal;
            if (1 == 0)
            {
            }
            string text = modulo switch
            {
                "Performances" => "Desempenho Geral", 
                "Velocimetro" => "Conexão", 
                "Diagnostico" => "Instalação & Manutenção", 
                "Backup" => "Backup Inteligente & Restauração", 
                "PosFormatacao" => "Aplicativos", 
                _ => "PRONTO", 
            };
            if (1 == 0)
            {
            }
            txtTituloPrincipal.Text = text;
            switch (modulo)
            {
            case "Diagnostico":
                BtnAtualizarUsb_Click(null, null);
                break;
            case "Backup":
                AtualizarEspacoLivreDestinoBackup(-1L);
                if (!_tarefaBackupCustomEmExecucao && BtnIniciarBackup.IsEnabled && BtnRestaurarBackup.IsEnabled)
                    ExibirEstagioBackup(BackupTelaHome);
                break;
            case "Velocimetro":
                AtualizarTelemetriaConexaoAsync();
                if (!_velocimetroEmExecucao)
                {
                    DetetarServidorRealAsync();
                }
                break;
            }
        }

        private void NavBtnPerformances_Click(object sender, RoutedEventArgs e)
        {
            SelecionarModulo("Performances");
        }

        private void NavBtnVelocimetro_Click(object sender, RoutedEventArgs e)
        {
            SelecionarModulo("Velocimetro");
        }

        private void NavBtnDiagnostico_Click(object sender, RoutedEventArgs e)
        {
            SelecionarModulo("Diagnostico");
        }

        private void NavBtnBackup_Click(object sender, RoutedEventArgs e)
        {
            SelecionarModulo("Backup");
        }

        private void NavBtnPosFormatacao_Click(object sender, RoutedEventArgs e)
        {
            SelecionarModulo("PosFormatacao");
        }

        private void BtnFechar_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void InicializarRenderizadorOndaOtimizado()
        {
            for (int i = 0; i < 80; i++)
            {
                _bufferAlturas[i] = 12.0;
            }
            _ondaPathElement = new System.Windows.Shapes.Path
            {
                Fill = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(18, 56, 189, 248), System.Windows.Media.Color.FromArgb(0, 56, 189, 248), 90.0),
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(95, 148, 163, 184)),
                StrokeThickness = 1.2,
                Data = _geometriaOnda
            };
            CanvasCpuGrafico.Children.Add(_ondaPathElement);
            CompositionTarget.Rendering += RenderizadorGlobal_Rendering;
        }

        private void RenderizadorGlobal_Rendering(object? sender, EventArgs e)
        {
            if (_isClosing || _naBandeja)
            {
                return;
            }
            if (_moduloAtivo == "Performances")
            {
                double actualWidth = CanvasCpuGrafico.ActualWidth;
                double actualHeight = CanvasCpuGrafico.ActualHeight;
                if (actualWidth > 10.0 && actualHeight > 10.0)
                {
                    _tempoAnimacaoGlobal += 0.04;
                    _cpuAtualInterpolado += (_cpuAlvoSuave - _cpuAtualInterpolado) * 0.08;
                    for (int i = 0; i < 79; i++)
                    {
                        _bufferAlturas[i] = _bufferAlturas[i + 1];
                    }
                    _bufferAlturas[79] = Math.Max(4.0, Math.Min(98.0, _cpuAtualInterpolado + Math.Sin(_tempoAnimacaoGlobal * 1.5) * 2.5));
                    using StreamGeometryContext streamGeometryContext = _geometriaOnda.Open();
                    streamGeometryContext.BeginFigure(new System.Windows.Point(0.0, actualHeight), isFilled: true, isClosed: true);
                    double num = actualWidth / 79.0;
                    for (int j = 0; j < 80; j++)
                    {
                        streamGeometryContext.LineTo(new System.Windows.Point((double)j * num, actualHeight - Math.Min(1.0, _bufferAlturas[j] / 100.0) * (actualHeight - 18.0)), isStroked: true, isSmoothJoin: true);
                    }
                    streamGeometryContext.LineTo(new System.Windows.Point(actualWidth, actualHeight), isStroked: false, isSmoothJoin: false);
                }
            }
            if (_moduloAtivo == "Velocimetro")
            {
                AtualizarFrameVelocimetro60FPS();
            }
        }

        private async void InicializarMonitoramento()
        {
            try
            {
                long totalBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
                if (totalBytes > 0)
                {
                    _ramTotalMb = (double)totalBytes / 1048576.0;
                }
                await Task.Run(() =>
                {
                    PerformanceCounter performanceCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                    performanceCounter.NextValue();
                    PerformanceCounter performanceCounter2 = new PerformanceCounter("Memory", "Available MBytes");
                    performanceCounter2.NextValue();
                    _cpuCounter = performanceCounter;
                    _ramCounter = performanceCounter2;
                });
                if (_isClosing)
                {
                    return;
                }
                _monitorTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(1L)
                };
                _monitorTimer.Tick += (object? s, EventArgs e) =>
                {
                    if (_isClosing || _naBandeja)
                    {
                        return;
                    }
                    try
                    {
                        if (_cpuCounter != null)
                        {
                            float num = _cpuCounter.NextValue();
                            TxtCpuValorGrande.Text = $"{Math.Round(num)}%";
                            _cpuAlvoSuave = num;
                        }
                        if (_ramCounter != null)
                        {
                            double num2 = _ramCounter.NextValue();
                            double a = Math.Max(1.0, Math.Min(100.0, (_ramTotalMb - num2) / _ramTotalMb * 100.0));
                            TxtRamValorGrande.Text = $"{Math.Round(a)}%";
                        }
                        DriveInfo driveInfo = new DriveInfo("C");
                        if (driveInfo.IsReady)
                        {
                            double num3 = (double)driveInfo.TotalSize / 1024.0 / 1024.0 / 1024.0;
                            double num4 = num3 - (double)driveInfo.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0;
                            _discoValorAlvo = num4 / num3 * 100.0;
                            TxtMetrica1.Text = $"{Math.Round(num4, 0)}/{Math.Round(num3, 0)} GB";
                        }
                        _gaugeValorAlvo = (_cpuAlvoSuave + _discoValorAlvo) / 2.0;
                    }
                    catch
                    {
                    }
                };
                _monitorTimer.Start();
            }
            catch
            {
            }
        }

        private string _specCpu = string.Empty;
        private double _specRamGb = 0;
        private string _specWin = string.Empty;
        private string _specGpu = string.Empty;

        private async void CarregarInformacoesSistema()
        {
            try
            {
                TxtNomeOperador.Text = Environment.UserName + " (" + (Environment.Is64BitOperatingSystem ? "64 bits" : "32 bits") + ")";
                var dados = await Task.Run(() =>
                {
                    string cpu = "Intel / AMD Processor";
                    using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0"))
                    {
                        if (registryKey != null)
                            cpu = registryKey.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? cpu;
                    }
                    double ramGb = Math.Round((double)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0, 1);
                    string win = ObterVersaoWindowsCompleta();
                    string gpu = ObterInformacoesGpu();
                    return (cpu, ramGb, win, gpu);
                });
                _specCpu = dados.cpu;
                _specRamGb = dados.ramGb;
                _specWin = dados.win;
                _specGpu = dados.gpu;
                AtualizarDescricaoSistemaIdioma();
            }
            catch
            {
            }
        }

        private void AtualizarDescricaoSistemaIdioma()
        {
            if (string.IsNullOrWhiteSpace(_specCpu))
            {
                TxtDescricaoSistema.Text = _idiomaIngles
                    ? "Loading workstation specifications..."
                    : "Carregando dados da estação de trabalho...";
                return;
            }

            if (_idiomaIngles)
            {
                string winEn = _specWin.Replace(" Compilação ", " Build ");
                string gpuEn = _specGpu
                    .Replace("[Dedicada]", "[Dedicated]")
                    .Replace("[Integrada]", "[Integrated]");
                TxtDescricaoSistema.Text =
                    $"{_specCpu} running with {Environment.ProcessorCount} logical cores • {_specRamGb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} GB RAM.\n" +
                    $"{winEn} • Graphics: {gpuEn}.\n" +
                    "System healthy and telemetry active.";
            }
            else
            {
                TxtDescricaoSistema.Text =
                    $"{_specCpu} em operação com {Environment.ProcessorCount} núcleos lógicos • {_specRamGb} GB de RAM.\n" +
                    $"{_specWin} • Vídeo: {_specGpu}.\n" +
                    "Sistema íntegro e telemetria ativa.";
            }
        }

        private string ObterVersaoWindowsCompleta()
        {
            try
            {
                using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
                if (registryKey != null)
                {
                    string text = registryKey.GetValue("ProductName")?.ToString() ?? "Windows";
                    string text2 = registryKey.GetValue("DisplayVersion")?.ToString() ?? "";
                    string text3 = registryKey.GetValue("CurrentBuildNumber")?.ToString() ?? registryKey.GetValue("CurrentBuild")?.ToString() ?? "";
                    if (int.TryParse(text3, out var result) && result >= 22000 && text.Contains("Windows 10"))
                    {
                        text = text.Replace("Windows 10", "Windows 11");
                    }
                    string text4 = (string.IsNullOrWhiteSpace(text2) ? "" : (" " + text2));
                    string text5 = (string.IsNullOrWhiteSpace(text3) ? "" : (" Compilação " + text3));
                    return (text + text4 + text5).Trim();
                }
            }
            catch
            {
            }
            return Environment.OSVersion.VersionString;
        }

        private string ObterInformacoesGpu()
        {
            try
            {
                List<string> list = new List<string>();
                using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
                if (registryKey != null)
                {
                    string[] subKeyNames = registryKey.GetSubKeyNames();
                    foreach (string text in subKeyNames)
                    {
                        if (!int.TryParse(text, out var _))
                        {
                            continue;
                        }
                        using RegistryKey registryKey2 = registryKey.OpenSubKey(text);
                        if (registryKey2 == null)
                        {
                            continue;
                        }
                        string text2 = registryKey2.GetValue("DriverDesc")?.ToString() ?? registryKey2.GetValue("HardwareInformation.AdapterString")?.ToString();
                        if (string.IsNullOrWhiteSpace(text2) || text2.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || text2.Contains("Remote", StringComparison.OrdinalIgnoreCase) || text2.Contains("Mirror", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        long num = 0L;
                        object value = registryKey2.GetValue("HardwareInformation.qwMemorySize");
                        if (value is long num2 && num2 > 0)
                        {
                            num = num2;
                        }
                        else if (value is byte[] array && array.Length >= 8)
                        {
                            num = BitConverter.ToInt64(array, 0);
                        }
                        else
                        {
                            object value2 = registryKey2.GetValue("HardwareInformation.MemorySize");
                            if (value2 is int num3 && num3 > 0)
                            {
                                num = (uint)num3;
                            }
                            else if (value2 is long num4 && num4 > 0)
                            {
                                num = num4;
                            }
                            else if (value2 is byte[] array2 && array2.Length >= 4)
                            {
                                num = BitConverter.ToUInt32(array2, 0);
                            }
                        }
                        string value3 = "";
                        if (num > 0)
                        {
                            double num5 = (double)num / 1073741824.0;
                            value3 = ((num5 >= 1.0) ? $" ({num5:0.#} GB)" : $" ({(double)num / 1048576.0:0} MB / {num5:0.00} GB)");
                        }
                        string value4 = ((text2.Contains("Intel", StringComparison.OrdinalIgnoreCase) || text2.Contains("UHD", StringComparison.OrdinalIgnoreCase) || text2.Contains("Iris", StringComparison.OrdinalIgnoreCase) || text2.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase) || text2.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) || text2.Contains("Vega", StringComparison.OrdinalIgnoreCase)) ? "Integrada" : "Dedicada");
                        string item = $"{text2.Trim()} [{value4}]{value3}";
                        if (!list.Contains(item))
                        {
                            list.Add(item);
                        }
                    }
                }
                if (list.Count > 0)
                {
                    return string.Join(" + ", list);
                }
            }
            catch
            {
            }
            return "Adaptador de vídeo padrão";
        }

        private void InicializarAnimadorGauge()
        {
            _animacaoGaugeTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16L)
            };
            _animacaoGaugeTimer.Tick += (object? s, EventArgs e) =>
            {
                if (!(_moduloAtivo != "Performances") && !_isClosing && !_naBandeja)
                {
                    _gaugeValorAtual += (_gaugeValorAlvo - _gaugeValorAtual) * 0.08;
                    TxtGaugeValor.Text = $"{Math.Round(_gaugeValorAtual)}%";
                    DesenharArcoCircular(PathGaugeArco, 44.0, 44.0, 42.5, _gaugeValorAtual);
                    _discoValorAtual += (_discoValorAlvo - _discoValorAtual) * 0.08;
                    TxtMiniPerc1.Text = $"{Math.Round(_discoValorAtual)}%";
                    DesenharArcoCircular(PathMiniArco1, 44.0, 44.0, 42.5, _discoValorAtual);
                }
            };
            _animacaoGaugeTimer.Start();
        }

        private void DesenharArcoCircular(System.Windows.Shapes.Path pathElement, double cx, double cy, double raio, double porcentagem)
        {
            if (porcentagem <= 0.5)
            {
                pathElement.Data = Geometry.Empty;
                return;
            }
            double num = -90.0;
            double num2 = porcentagem / 100.0 * 359.9;
            double num3 = num + num2;
            double num4 = Math.PI / 180.0 * num;
            double num5 = Math.PI / 180.0 * num3;
            System.Windows.Point startPoint = new System.Windows.Point(cx + raio * Math.Cos(num4), cy + raio * Math.Sin(num4));
            System.Windows.Point point = new System.Windows.Point(cx + raio * Math.Cos(num5), cy + raio * Math.Sin(num5));
            PathGeometry pathGeometry = new PathGeometry();
            PathFigure pathFigure = new PathFigure
            {
                StartPoint = startPoint,
                IsClosed = false,
                IsFilled = false
            };
            pathFigure.Segments.Add(new ArcSegment
            {
                Point = point,
                Size = new System.Windows.Size(raio, raio),
                SweepDirection = SweepDirection.Clockwise,
                IsLargeArc = (num2 > 180.0)
            });
            pathGeometry.Figures.Add(pathFigure);
            pathElement.Data = pathGeometry;
        }

        private async void CarregarOrigensEDestinosBackup()
        {
            try
            {
                string perfilAtual = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string usuarioAtual = Environment.UserName;
                (List<PerfilBackupInfo> origens, List<UnidadeArmazenamentoInfo> destinos) dados = await Task.Run(() =>
                {
                    List<PerfilBackupInfo> list = new List<PerfilBackupInfo>
                    {
                        new PerfilBackupInfo
                        {
                            CaminhoBase = perfilAtual,
                            Descricao = "Usuário Local (" + usuarioAtual + ")"
                        }
                    };
                    List<UnidadeArmazenamentoInfo> list2 = new List<UnidadeArmazenamentoInfo>();
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    foreach (DriveInfo driveInfo in drives)
                    {
                        try
                        {
                            if (driveInfo.IsReady)
                            {
                                string fullName = driveInfo.RootDirectory.FullName;
                                string path = System.IO.Path.Combine(fullName, "Users");
                                if (!fullName.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path))
                                {
                                    string[] directories = Directory.GetDirectories(path);
                                    foreach (string text in directories)
                                    {
                                        string fileName = System.IO.Path.GetFileName(text);
                                        if (!fileName.Equals("Public", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("Default", StringComparison.OrdinalIgnoreCase))
                                        {
                                            list.Add(new PerfilBackupInfo
                                            {
                                                CaminhoBase = text,
                                                Descricao = "Externo (" + driveInfo.Name + ") • Usuário: " + fileName
                                            });
                                        }
                                    }
                                }
                                list2.Add(new UnidadeArmazenamentoInfo
                                {
                                    LetraOuId = fullName,
                                    NomeExibicao = $"{driveInfo.Name} [{driveInfo.VolumeLabel}] • Livre: {(double)driveInfo.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0:0.0} GB"
                                });
                            }
                        }
                        catch
                        {
                        }
                    }
                    return (origens: list, destinos: list2);
                });
                CmbOrigemBackup.Items.Clear();
                foreach (PerfilBackupInfo o in dados.origens)
                {
                    CmbOrigemBackup.Items.Add(o);
                }
                CmbDestinoBackup.Items.Clear();
                foreach (UnidadeArmazenamentoInfo d in dados.destinos)
                {
                    CmbDestinoBackup.Items.Add(d);
                }
                if (CmbOrigemBackup.Items.Count > 0)
                {
                    CmbOrigemBackup.SelectedIndex = 0;
                }
                if (CmbDestinoBackup.Items.Count > 0)
                {
                    CmbDestinoBackup.SelectedIndex = CmbDestinoBackup.Items.Count - 1;
                }
                AtualizarEspacoLivreDestinoBackup(-1L);
            }
            catch
            {
            }
        }

        private void BtnAtualizarDestinosBackup_Click(object sender, RoutedEventArgs e)
        {
            CarregarOrigensEDestinosBackup();
        }

        private void BtnEscolherPastaDestino_Click(object sender, RoutedEventArgs e)
        {
            OpenFolderDialog openFolderDialog = new OpenFolderDialog
            {
                Title = "Selecione a pasta onde deseja salvar o backup"
            };
            if (openFolderDialog.ShowDialog() == true)
            {
                UnidadeArmazenamentoInfo unidadeArmazenamentoInfo = new UnidadeArmazenamentoInfo
                {
                    LetraOuId = openFolderDialog.FolderName,
                    NomeExibicao = "Pasta: " + openFolderDialog.FolderName
                };
                CmbDestinoBackup.Items.Add(unidadeArmazenamentoInfo);
                CmbDestinoBackup.SelectedItem = unidadeArmazenamentoInfo;
                AtualizarEspacoLivreDestinoBackup(-1L);
            }
        }

        private string GerarNomeBackupUnico(string pastaRaizDestino, string nomeDigitado, bool compactarZip, bool protegerSenha = false)
        {
            string text = nomeDigitado.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                text = $"BKP{DateTime.Now:HHmm}_{DateTime.Now:ddMMyyyy}";
            }
            else
            {
                char[] invalidFileNameChars = System.IO.Path.GetInvalidFileNameChars();
                foreach (char oldChar in invalidFileNameChars)
                {
                    text = text.Replace(oldChar, '_');
                }
                text = text.Trim(new char[2] { '.', ' ' });
                if (string.IsNullOrWhiteSpace(text))
                {
                    text = $"BKP{DateTime.Now:HHmm}_{DateTime.Now:ddMMyyyy}";
                }
            }
            string text2 = text;
            int num = 2;
            while (Directory.Exists(System.IO.Path.Combine(pastaRaizDestino, text2)) || (compactarZip && File.Exists(System.IO.Path.Combine(pastaRaizDestino, text2 + ".zip"))) || (protegerSenha && File.Exists(System.IO.Path.Combine(pastaRaizDestino, text2 + ".pronto"))))
            {
                text2 = $"{text}_{num}";
                num++;
            }
            return text2;
        }

        private List<string> ObterPastasSelecionadasBackup(string baseDir)
        {
            List<string> list = new List<string>();
            if (ChkBkpDesktop.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "Desktop"));
            }
            if (ChkBkpDocumentos.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "Documents"));
            }
            if (ChkBkpImagens.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "Pictures"));
            }
            if (ChkBkpDownloads.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "Downloads"));
            }
            if (ChkBkpVideos.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "Videos"));
            }
            if (ChkBkpNavegadores.IsChecked == true)
            {
                list.Add(System.IO.Path.Combine(baseDir, "AppData\\Local\\Google\\Chrome\\User Data\\Default"));
                list.Add(System.IO.Path.Combine(baseDir, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default"));
            }
            return list.Where(Directory.Exists).ToList();
        }

        private string ObterChaveWindows()
        {
            try
            {
                using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SoftwareProtectionPlatform");
                string text = registryKey?.GetValue("BackupProductKeyDefault")?.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
            catch
            {
            }
            return "Licença Digital Vinculada (sem chave OEM legível no registro)";
        }

        private void ExportarPerfisWifi(string pastaDestinoBackup)
        {
            try
            {
                string text = System.IO.Path.Combine(pastaDestinoBackup, "Perfis_WiFi");
                Directory.CreateDirectory(text);
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = "wlan export profile key=clear folder=\"" + text + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                }))
                {
                    process?.WaitForExit(10000);
                }
                StringBuilder stringBuilder = new StringBuilder();
                stringBuilder.AppendLine("=== SENHAS DE WI-FI SALVAS PELO PRONTO ===");
                StringBuilder stringBuilder2 = stringBuilder;
                StringBuilder stringBuilder3 = stringBuilder2;
                StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
                handler.AppendLiteral("Data: ");
                handler.AppendFormatted(DateTime.Now, "dd/MM/yyyy HH:mm");
                handler.AppendLiteral("\r\n");
                stringBuilder3.AppendLine(ref handler);
                string[] files = Directory.GetFiles(text, "*.xml");
                foreach (string path in files)
                {
                    try
                    {
                        string xml = File.ReadAllText(path);
                        string value = ExtrairTagXml(xml, "name");
                        string text2 = ExtrairTagXml(xml, "keyMaterial");
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            stringBuilder2 = stringBuilder;
                            StringBuilder stringBuilder4 = stringBuilder2;
                            handler = new StringBuilder.AppendInterpolatedStringHandler(18, 2, stringBuilder2);
                            handler.AppendLiteral("Rede: ");
                            handler.AppendFormatted(value);
                            handler.AppendLiteral("  |  Senha: ");
                            handler.AppendFormatted(string.IsNullOrWhiteSpace(text2) ? "(Aberta / Sem senha)" : text2);
                            stringBuilder4.AppendLine(ref handler);
                        }
                    }
                    catch
                    {
                    }
                }
                File.WriteAllText(System.IO.Path.Combine(pastaDestinoBackup, "Senhas_WiFi.txt"), stringBuilder.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private string ExtrairTagXml(string xml, string tag)
        {
            string text = "<" + tag + ">";
            string value = "</" + tag + ">";
            int num = xml.IndexOf(text, StringComparison.OrdinalIgnoreCase);
            if (num < 0)
            {
                return "";
            }
            num += text.Length;
            int num2 = xml.IndexOf(value, num, StringComparison.OrdinalIgnoreCase);
            return (num2 < 0) ? "" : xml.Substring(num, num2 - num).Trim();
        }

        private int ImportarPerfisWifi(string pastaBackupRaiz)
        {
            int num = 0;
            try
            {
                string path = System.IO.Path.Combine(pastaBackupRaiz, "Perfis_WiFi");
                if (!Directory.Exists(path))
                {
                    return 0;
                }
                string[] files = Directory.GetFiles(path, "*.xml");
                foreach (string text in files)
                {
                    try
                    {
                        using (Process process = Process.Start(new ProcessStartInfo
                        {
                            FileName = "netsh.exe",
                            Arguments = "wlan add profile filename=\"" + text + "\"",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        }))
                        {
                            process?.WaitForExit(5000);
                        }
                        num++;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return num;
        }

        private void CopiarDiretorioSeguro(string pastaOrigem, string subDestino, string rotulo)
        {
            if (!Directory.Exists(pastaOrigem))
            {
                return;
            }
            Directory.CreateDirectory(subDestino);
            foreach (string arquivo in Directory.EnumerateFiles(pastaOrigem, "*", OpcoesVarreduraSegura))
            {
                try
                {
                    string relativePath = System.IO.Path.GetRelativePath(pastaOrigem, arquivo);
                    string text = System.IO.Path.Combine(subDestino, relativePath);
                    string directoryName = System.IO.Path.GetDirectoryName(text);
                    if (!string.IsNullOrEmpty(directoryName))
                    {
                        Directory.CreateDirectory(directoryName);
                    }
                    File.Copy(arquivo, text, overwrite: true);
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        TxtArquivoAtualBackup.Text = "Copiando (" + rotulo + "): " + System.IO.Path.GetFileName(arquivo);
                    }));
                }
                catch
                {
                }
            }
        }

        private async void BtnCalcularTamanhoBackup_Click(object sender, RoutedEventArgs e)
        {
            object selectedItem = CmbOrigemBackup.SelectedItem;
            if (!(selectedItem is PerfilBackupInfo origem))
            {
                return;
            }
            BtnCalcularTamanhoBackup.IsEnabled = false;
            TxtTamanhoEstimadoBackup.Text = "Calculando...";
            List<string> pastas = ObterPastasSelecionadasBackup(origem.CaminhoBase);
            long totalBytes = await Task.Run(() =>
            {
                long num = 0L;
                foreach (string item in pastas)
                {
                    try
                    {
                        foreach (string item2 in Directory.EnumerateFiles(item, "*", OpcoesVarreduraSegura))
                        {
                            try
                            {
                                num += new FileInfo(item2).Length;
                            }
                            catch
                            {
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                return num;
            });
            double gb = (double)totalBytes / 1024.0 / 1024.0 / 1024.0;
            TxtTamanhoEstimadoBackup.Text = ((gb >= 1.0) ? $"Tamanho: {gb:0.00} GB" : $"Tamanho: {(double)totalBytes / 1024.0 / 1024.0:0.0} MB");
            AtualizarEspacoLivreDestinoBackup(totalBytes);
            BtnCalcularTamanhoBackup.IsEnabled = true;
        }

        private async void BtnIniciarBackup_Click(object sender, RoutedEventArgs e)
        {
            object selectedItem = CmbOrigemBackup.SelectedItem;
            PerfilBackupInfo origem = selectedItem as PerfilBackupInfo;
            UnidadeArmazenamentoInfo destino = default;
            int num;
            if (origem != null)
            {
                selectedItem = CmbDestinoBackup.SelectedItem;
                destino = selectedItem as UnidadeArmazenamentoInfo;
                num = ((destino == null) ? 1 : 0);
            }
            else
            {
                num = 1;
            }
            if (num != 0)
            {
                return;
            }
            List<(System.Windows.Controls.CheckBox Chk, string Tipo, string NomePasta)> etapas = new List<(System.Windows.Controls.CheckBox, string, string)>();
            if (ChkBkpDesktop.IsChecked == true)
            {
                etapas.Add((ChkBkpDesktop, "PASTA", "Desktop"));
            }
            if (ChkBkpDocumentos.IsChecked == true)
            {
                etapas.Add((ChkBkpDocumentos, "PASTA", "Documents"));
            }
            if (ChkBkpImagens.IsChecked == true)
            {
                etapas.Add((ChkBkpImagens, "PASTA", "Pictures"));
            }
            if (ChkBkpDownloads.IsChecked == true)
            {
                etapas.Add((ChkBkpDownloads, "PASTA", "Downloads"));
            }
            if (ChkBkpVideos.IsChecked == true)
            {
                etapas.Add((ChkBkpVideos, "PASTA", "Videos"));
            }
            if (ChkBkpNavegadores.IsChecked == true)
            {
                etapas.Add((ChkBkpNavegadores, "NAVEGADORES", "Favoritos"));
            }
            if (ChkBkpChaveWindows.IsChecked == true)
            {
                etapas.Add((ChkBkpChaveWindows, "CHAVE", "Chave Windows"));
            }
            if (ChkBkpWifi.IsChecked == true)
            {
                etapas.Add((ChkBkpWifi, "WIFI", "Senhas Wi-Fi"));
            }
            if (etapas.Count == 0)
            {
                TxtStatusBackupPrincipal.Text = "Selecione ao menos um item acima para iniciar o backup.";
                return;
            }
            bool protegerSenha = ChkProtegerSenhaBackup.IsChecked == true;
            bool compactar = ChkCompactarZip.IsChecked == true;
            string senhaPronto = null;
            if (protegerSenha)
            {
                senhaPronto = await SolicitarSenhaBackupAsync(modoCriacao: true);
                if (string.IsNullOrEmpty(senhaPronto))
                {
                    return;
                }
            }
            BtnIniciarBackup.IsEnabled = false;
            BtnRestaurarBackup.IsEnabled = false;
            DefinirAnimacaoExecBackup(true);
            bool sucessoBackupPerfil = false;
            try
            {
                string nomePastaBkp = GerarNomeBackupUnico(nomeDigitado: TxtNomeBackup.Text, pastaRaizDestino: destino.LetraOuId, compactarZip: compactar | protegerSenha, protegerSenha: protegerSenha);
                string caminhoDestinoFinal = System.IO.Path.Combine(destino.LetraOuId, nomePastaBkp);
                Directory.CreateDirectory(caminhoDestinoFinal);
                TxtStatusBackupPrincipal.Text = "Iniciando backup: " + nomePastaBkp + "...";
                int etapaIdx = 0;
                foreach (var etapa in etapas)
                {
                    etapaIdx++;
                    etapa.Chk.Tag = "INSTALLING";
                    BarraProgressoBackup.Value = Math.Clamp((etapaIdx - 1) * 85.0 / Math.Max(1, etapas.Count), 8.0, 85.0);
                    TxtStatusBackupPrincipal.Text = "Processando: " + etapa.NomePasta + "...";
                    await Task.Run(() =>
                    {
                        if (etapa.Tipo == "PASTA")
                        {
                            string pastaOrigem = System.IO.Path.Combine(origem.CaminhoBase, etapa.NomePasta);
                            string subDestino = System.IO.Path.Combine(caminhoDestinoFinal, etapa.NomePasta);
                            CopiarDiretorioSeguro(pastaOrigem, subDestino, etapa.NomePasta);
                        }
                        else if (etapa.Tipo == "NAVEGADORES")
                        {
                            CopiarDiretorioSeguro(System.IO.Path.Combine(origem.CaminhoBase, "AppData\\Local\\Google\\Chrome\\User Data\\Default"), System.IO.Path.Combine(caminhoDestinoFinal, "Favoritos_Chrome"), "Chrome");
                            CopiarDiretorioSeguro(System.IO.Path.Combine(origem.CaminhoBase, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default"), System.IO.Path.Combine(caminhoDestinoFinal, "Favoritos_Edge"), "Edge");
                        }
                        else if (etapa.Tipo == "CHAVE")
                        {
                            Dispatcher.BeginInvoke((Action)(() =>
                            {
                                TxtArquivoAtualBackup.Text = "Salvando chave do Windows...";
                            }));
                            File.WriteAllText(System.IO.Path.Combine(caminhoDestinoFinal, "Chave_Windows.txt"), $"=== CHAVE DO WINDOWS SALVA PELO PRONTO ===\r\nData: {DateTime.Now:dd/MM/yyyy HH:mm}\r\nMáquina: {Environment.MachineName}\r\nChave: {ObterChaveWindows()}\r\n", Encoding.UTF8);
                        }
                        else if (etapa.Tipo == "WIFI")
                        {
                            Dispatcher.BeginInvoke((Action)(() =>
                            {
                                TxtArquivoAtualBackup.Text = "Exportando perfis e senhas de Wi-Fi...";
                            }));
                            ExportarPerfisWifi(caminhoDestinoFinal);
                        }
                    });
                    etapa.Chk.IsChecked = false;
                    etapa.Chk.Tag = "DONE";
                }
                if (compactar | protegerSenha)
                {
                    string zipPath = caminhoDestinoFinal + ".zip";
                    TxtStatusBackupPrincipal.Text = (protegerSenha ? "Empacotando arquivos para criptografia..." : "Compactando pacote em arquivo único (.ZIP)...");
                    TxtArquivoAtualBackup.Text = "Aguarde a conclusão do empacotamento...";
                    await Task.Run(() =>
                    {
                        if (File.Exists(zipPath))
                        {
                            File.Delete(zipPath);
                        }
                        ZipFile.CreateFromDirectory(caminhoDestinoFinal, zipPath, CompressionLevel.Fastest, includeBaseDirectory: false);
                        Directory.Delete(caminhoDestinoFinal, recursive: true);
                    });
                    if (protegerSenha && !string.IsNullOrEmpty(senhaPronto))
                    {
                        string prontoPath = caminhoDestinoFinal + ".pronto";
                        TxtStatusBackupPrincipal.Text = "Criptografando backup (AES-256 + HMAC)...";
                        TxtArquivoAtualBackup.Text = "Gerando " + System.IO.Path.GetFileName(prontoPath) + "...";
                        BarraProgressoBackup.Visibility = Visibility.Visible;
                        BarraProgressoBackup.Value = 0.0;
                        await CriptografarZipParaProntoAsync(progresso: new Progress<int>((int p) =>
                        {
                            BarraProgressoBackup.Value = p;
                        }), caminhoZipOrigem: zipPath, caminhoProntoDestino: prontoPath, senha: senhaPronto);
                        File.Delete(zipPath);
                        BarraProgressoBackup.Value = 100.0;
                        TxtStatusBackupPrincipal.Text = "Backup protegido salvo em " + nomePastaBkp + ".pronto!";
                        TxtArquivoAtualBackup.Text = "Arquivo criptografado em AES-256 com integridade verificada.";
                        MostrarToast("Backup criptografado concluído", nomePastaBkp + ".pronto salvo com AES-256.", TipoToast.Sucesso);
                    }
                    else
                    {
                        BarraProgressoBackup.Value = 100.0;
                        TxtStatusBackupPrincipal.Text = "Backup compactado salvo em " + nomePastaBkp + ".zip!";
                        TxtArquivoAtualBackup.Text = "Processo finalizado com integridade verificada.";
                        MostrarToast("Backup .ZIP concluído", nomePastaBkp + ".zip gerado com sucesso.", TipoToast.Sucesso);
                    }
                }
                else
                {
                    BarraProgressoBackup.Value = 100.0;
                    TxtStatusBackupPrincipal.Text = "Backup espelhado com sucesso em " + caminhoDestinoFinal + "!";
                    TxtArquivoAtualBackup.Text = "Processo finalizado com integridade verificada.";
                    MostrarToast("Backup concluído", "Arquivos salvos em " + caminhoDestinoFinal, TipoToast.Sucesso);
                }
                sucessoBackupPerfil = true;
            }
            catch (Exception ex)
            {
                Exception ex2 = ex;
                BarraProgressoBackup.Visibility = Visibility.Collapsed;
                TxtStatusBackupPrincipal.Text = "Erro ao iniciar o backup.";
                TxtArquivoAtualBackup.Text = "Detalhe: " + ex2.Message;
                MostrarToast("Erro no backup", ex2.Message, TipoToast.Erro, 4500);
            }
            finally
            {
                DefinirAnimacaoExecBackup(false, sucessoBackupPerfil);
                BtnIniciarBackup.IsEnabled = true;
                BtnRestaurarBackup.IsEnabled = true;
                AtualizarEspacoLivreDestinoBackup(-1L);
            }
        }

        private void BtnRestaurarBackup_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);
        }

        private async Task ExecutarRestauracaoModoAsync(bool isArquivo)
        {
            object selectedItem = CmbOrigemBackup.SelectedItem;
            PerfilBackupInfo perfilDestino = selectedItem as PerfilBackupInfo;
            if (perfilDestino == null)
            {
                TxtStatusBackupPrincipal.Text = "Nenhum perfil de usuário selecionado para restauração.";
                return;
            }
            string caminhoSelecionado;
            if (isArquivo)
            {
                Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Selecione o arquivo .PRONTO ou .ZIP do backup",
                    Filter = "Backups PRONTO (*.pronto;*.zip)|*.pronto;*.zip|Backup Protegido (*.pronto)|*.pronto|Arquivo ZIP (*.zip)|*.zip"
                };
                if (ofd.ShowDialog() != true)
                {
                    return;
                }
                caminhoSelecionado = ofd.FileName;
            }
            else
            {
                OpenFolderDialog folderDialog = new OpenFolderDialog
                {
                    Title = "Selecione a pasta de backup PRONTO"
                };
                if (folderDialog.ShowDialog() != true)
                {
                    return;
                }
                caminhoSelecionado = folderDialog.FolderName;
            }
            bool isPronto = isArquivo && caminhoSelecionado.EndsWith(".pronto", StringComparison.OrdinalIgnoreCase);
            string senhaPronto = null;
            if (isPronto)
            {
                senhaPronto = await SolicitarSenhaBackupAsync(modoCriacao: false);
                if (string.IsNullOrEmpty(senhaPronto))
                {
                    return;
                }
            }
            BtnIniciarBackup.IsEnabled = false;
            BtnRestaurarBackup.IsEnabled = false;
            TxtStatusBackupPrincipal.Text = "Preparando restauração do backup...";
            string pastaTempZip = null;
            string zipTempDescriptografado = null;
            try
            {
                string pastaTrabalho = caminhoSelecionado;
                string arquivoZipParaExtrair = caminhoSelecionado;
                if (isPronto && !string.IsNullOrEmpty(senhaPronto))
                {
                    TxtStatusBackupPrincipal.Text = "Descriptografando backup protegido (.pronto)...";
                    TxtArquivoAtualBackup.Text = "Validando senha e integridade AES-256...";
                    BarraProgressoBackup.Visibility = Visibility.Visible;
                    BarraProgressoBackup.Value = 0.0;
                    zipTempDescriptografado = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"PRONTO_DEC_{Guid.NewGuid():N}.zip");
                    Progress<int> prog = new Progress<int>((int p) =>
                    {
                        BarraProgressoBackup.Value = p;
                    });
                    await DescriptografarProntoParaZipAsync(caminhoSelecionado, zipTempDescriptografado, senhaPronto, prog);
                    BarraProgressoBackup.Visibility = Visibility.Collapsed;
                    arquivoZipParaExtrair = zipTempDescriptografado;
                }
                if (isArquivo)
                {
                    TxtStatusBackupPrincipal.Text = "Extraindo pacote do backup...";
                    TxtArquivoAtualBackup.Text = "Descompactando arquivos...";
                    pastaTempZip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PRONTO_RESTORE_" + Guid.NewGuid().ToString("N"));
                    await Task.Run(() =>
                    {
                        Directory.CreateDirectory(pastaTempZip);
                        ZipFile.ExtractToDirectory(arquivoZipParaExtrair, pastaTempZip, overwriteFiles: true);
                    });
                    pastaTrabalho = pastaTempZip;
                }
                Dictionary<string, (System.Windows.Controls.CheckBox Chk, string Destino)> mapaPastas = new Dictionary<string, (System.Windows.Controls.CheckBox, string)>(StringComparer.OrdinalIgnoreCase)
                {
                    {
                        "Desktop",
                        (ChkBkpDesktop, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Desktop"))
                    },
                    {
                        "Documents",
                        (ChkBkpDocumentos, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Documents"))
                    },
                    {
                        "Pictures",
                        (ChkBkpImagens, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Pictures"))
                    },
                    {
                        "Downloads",
                        (ChkBkpDownloads, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Downloads"))
                    },
                    {
                        "Videos",
                        (ChkBkpVideos, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Videos"))
                    },
                    {
                        "Favoritos_Chrome",
                        (ChkBkpNavegadores, System.IO.Path.Combine(perfilDestino.CaminhoBase, "AppData\\Local\\Google\\Chrome\\User Data\\Default"))
                    },
                    {
                        "Favoritos_Edge",
                        (ChkBkpNavegadores, System.IO.Path.Combine(perfilDestino.CaminhoBase, "AppData\\Local\\Microsoft\\Edge\\User Data\\Default"))
                    }
                };
                string[] directories = Directory.GetDirectories(pastaTrabalho);
                foreach (string subOrigem in directories)
                {
                    string nome = new DirectoryInfo(subOrigem).Name;
                    if (mapaPastas.TryGetValue(nome, out var alvo))
                    {
                        alvo.Chk.Tag = "INSTALLING";
                        TxtStatusBackupPrincipal.Text = "Restaurando " + nome + "...";
                        await Task.Run(() =>
                        {
                            CopiarDiretorioSeguro(subOrigem, alvo.Destino, nome);
                        });
                        alvo.Chk.IsChecked = false;
                        alvo.Chk.Tag = "DONE";
                    }
                }
                int perfisWifiRestaurados = 0;
                if (Directory.Exists(System.IO.Path.Combine(pastaTrabalho, "Perfis_WiFi")))
                {
                    ChkBkpWifi.Tag = "INSTALLING";
                    TxtArquivoAtualBackup.Text = "Importando perfis e senhas de Wi-Fi no Windows...";
                    perfisWifiRestaurados = await Task.Run(() => ImportarPerfisWifi(pastaTrabalho));
                    ChkBkpWifi.IsChecked = false;
                    ChkBkpWifi.Tag = "DONE";
                }
                bool chaveEncontrada = false;
                string arqChave = System.IO.Path.Combine(pastaTrabalho, "Chave_Windows.txt");
                if (File.Exists(arqChave))
                {
                    ChkBkpChaveWindows.Tag = "INSTALLING";
                    chaveEncontrada = true;
                    await Task.Run(() =>
                    {
                        try
                        {
                            File.Copy(arqChave, System.IO.Path.Combine(perfilDestino.CaminhoBase, "Desktop", "Chave_Windows.txt"), overwrite: true);
                        }
                        catch
                        {
                        }
                    });
                    ChkBkpChaveWindows.IsChecked = false;
                    ChkBkpChaveWindows.Tag = "DONE";
                }
                string resumoExtra = ((perfisWifiRestaurados > 0) ? $" • {perfisWifiRestaurados} rede(s) Wi-Fi restaurada(s)" : "");
                if (chaveEncontrada)
                {
                    resumoExtra += " • Chave_Windows.txt copiada para o Desktop";
                }
                TxtStatusBackupPrincipal.Text = "Restauração concluída com sucesso!";
                TxtArquivoAtualBackup.Text = "Arquivos devolvidos ao perfil" + resumoExtra + ".";
                MostrarToast("Restauração concluída", "Arquivos devolvidos ao perfil" + resumoExtra + ".", TipoToast.Sucesso);
            }
            catch (CryptographicException)
            {
                BarraProgressoBackup.Visibility = Visibility.Collapsed;
                TxtStatusBackupPrincipal.Text = "Senha incorreta ou arquivo .pronto corrompido.";
                TxtArquivoAtualBackup.Text = "Tente novamente informando a senha exata usada na criação do backup.";
                MostrarToast("Senha incorreta", "Não foi possível abrir o arquivo .pronto.", TipoToast.Erro, 4500);
            }
            catch (Exception ex2)
            {
                Exception ex3 = ex2;
                BarraProgressoBackup.Visibility = Visibility.Collapsed;
                TxtStatusBackupPrincipal.Text = "Erro durante a restauração.";
                TxtArquivoAtualBackup.Text = "Detalhe: " + ex3.Message;
                MostrarToast("Erro na restauração", ex3.Message, TipoToast.Erro, 4500);
            }
            finally
            {
                if (!string.IsNullOrEmpty(zipTempDescriptografado) && File.Exists(zipTempDescriptografado))
                {
                    try
                    {
                        File.Delete(zipTempDescriptografado);
                    }
                    catch
                    {
                    }
                }
                if (!string.IsNullOrEmpty(pastaTempZip) && Directory.Exists(pastaTempZip))
                {
                    try
                    {
                        Directory.Delete(pastaTempZip, recursive: true);
                    }
                    catch
                    {
                    }
                }
                BtnIniciarBackup.IsEnabled = true;
                BtnRestaurarBackup.IsEnabled = true;
            }
        }

        private NetworkInterface? ObterAdaptadorFisicoPrincipal()
        {
            List<NetworkInterface> source = (from n in NetworkInterface.GetAllNetworkInterfaces()
                where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel && n.Speed > 0 && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("TAP-", StringComparison.OrdinalIgnoreCase) && !n.Name.Contains("vEthernet", StringComparison.OrdinalIgnoreCase)
                select n).ToList();
            NetworkInterface networkInterface = source.FirstOrDefault((NetworkInterface n) => n.GetIPProperties().GatewayAddresses.Any((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)));
            return networkInterface ?? source.FirstOrDefault();
        }

        private static string TraduzirServidorCloudflare(string colo)
        {
            string text = colo.ToUpperInvariant();
            if (1 == 0)
            {
            }
            string result = text switch
            {
                "SSA" => "Salvador, BA (SSA)", 
                "FOR" => "Fortaleza, CE (FOR)", 
                "GRU" => "São Paulo, SP (GRU)", 
                "GIG" => "Rio de Janeiro, RJ (GIG)", 
                "CNF" => "Belo Horizonte, MG (CNF)", 
                "BSB" => "Brasília, DF (BSB)", 
                "REC" => "Recife, PE (REC)", 
                "CWB" => "Curitiba, PR (CWB)", 
                "POA" => "Porto Alegre, RS (POA)", 
                "VIX" => "Vitória, ES (VIX)", 
                "BEL" => "Belém, PA (BEL)", 
                "MAO" => "Manaus, AM (MAO)", 
                "GYN" => "Goiânia, GO (GYN)", 
                "FLN" => "Florianópolis, SC (FLN)", 
                "VCP" => "Campinas, SP (VCP)", 
                "MIA" => "Miami, EUA (MIA)",
                "IAD" => "Ashburn, EUA (IAD)",
                "EWR" => "Newark, EUA (EWR)",
                "JFK" => "Nova York, EUA (JFK)",
                "LAX" => "Los Angeles, EUA (LAX)",
                "SJC" => "San Jose, EUA (SJC)",
                "ORD" => "Chicago, EUA (ORD)",
                "DFW" => "Dallas, EUA (DFW)",
                "ATL" => "Atlanta, EUA (ATL)",
                "SEA" => "Seattle, EUA (SEA)",
                "YYZ" => "Toronto, CA (YYZ)",
                "LHR" => "Londres, GB (LHR)",
                "FRA" => "Frankfurt, DE (FRA)",
                "AMS" => "Amsterdã, NL (AMS)",
                "CDG" => "Paris, FR (CDG)",
                "ZRH" => "Zurique, CH (ZRH)",
                "ARN" => "Estocolmo, SE (ARN)",
                "HEL" => "Helsinque, FI (HEL)",
                "MAD" => "Madri, ES (MAD)",
                "MXP" => "Milão, IT (MXP)",
                "WAW" => "Varsóvia, PL (WAW)",
                "OTP" => "Bucareste, RO (OTP)",
                "VIE" => "Viena, AT (VIE)",
                "KIX" => "Osaka, JP (KIX)",
                "NRT" => "Tóquio, JP (NRT)",
                "SIN" => "Singapura, SG (SIN)",
                "SYD" => "Sydney, AU (SYD)",
                _ => "Cloudflare (" + colo.ToUpperInvariant() + ")", 
            };
            if (1 == 0)
            {
            }
            return result;
        }

        private void InicializarVelocimetroVetorial()
        {
            PathOndaVector.Data = _geometriaOndaVelocimetro;
            DesenharOndaVelocimetro(0.0, 0.0);
            DesenharArcoCircular(PathAnelProgresso, 106.0, 106.0, 97.0, 0.0);
        }

        private void AnimarRotacaoSeta(double anguloAlvo)
        {
            RotacaoSeta.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
            {
                To = anguloAlvo,
                Duration = TimeSpan.FromMilliseconds(550L),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            });
        }

        private void DefinirCorVelocimetro(System.Windows.Media.Color cor)
        {
            PathAnelProgresso.Stroke = new SolidColorBrush(cor);
            EfeitoBrilhoAnel.Color = cor;
        }

        private void DesenharOndaVelocimetro(double fase, double amplitude)
        {
            using StreamGeometryContext streamGeometryContext = _geometriaOndaVelocimetro.Open();
            for (int i = 0; i <= 40; i++)
            {
                double num = (double)i / 40.0;
                double x = 8.0 + num * 94.0;
                double y = 13.0 + Math.Sin(num * Math.PI * 2.2 - fase) * amplitude * Math.Sin(num * Math.PI);
                if (i == 0)
                {
                    streamGeometryContext.BeginFigure(new System.Windows.Point(x, y), isFilled: false, isClosed: false);
                }
                else
                {
                    streamGeometryContext.LineTo(new System.Windows.Point(x, y), isStroked: true, isSmoothJoin: true);
                }
            }
        }

        private void AtualizarFrameVelocimetro60FPS()
        {
            _velocimetroProgressoAtual += (_velocimetroProgressoAlvo - _velocimetroProgressoAtual) * 0.12;
            if (Math.Abs(_velocimetroProgressoAlvo - _velocimetroProgressoAtual) < 0.05)
            {
                _velocimetroProgressoAtual = _velocimetroProgressoAlvo;
            }
            _velocimetroMbpsAtual += (_velocimetroMbpsAlvo - _velocimetroMbpsAtual) * 0.14;
            _ondaAmplitudeAtual += (_ondaAmplitudeAlvo - _ondaAmplitudeAtual) * 0.08;
            if (_velocimetroEmExecucao || _ondaAmplitudeAtual > 0.15)
            {
                _ondaFaseTempo += ((_velocimetroFase == "UPLOAD") ? (-0.14) : 0.14);
                DesenharOndaVelocimetro(_ondaFaseTempo, _ondaAmplitudeAtual);
            }
            if (_velocimetroEmExecucao && (_velocimetroFase == "DOWNLOAD" || _velocimetroFase == "UPLOAD"))
            {
                DeslocamentoSeta.Y = Math.Sin(_ondaFaseTempo * 1.1) * 3.5 * ((_velocimetroFase == "DOWNLOAD") ? 1.0 : (-1.0));
            }
            else
            {
                DeslocamentoSeta.Y *= 0.85;
            }
            DesenharArcoCircular(PathAnelProgresso, 106.0, 106.0, 97.0, _velocimetroProgressoAtual);
            if (_velocimetroFase == "DOWNLOAD" || _velocimetroFase == "UPLOAD")
            {
                TxtCentroCirculo.Text = $"{Math.Round(_velocimetroProgressoAtual)}%";
                TxtFaseAbaixo.Text = _velocimetroFase;
                TxtVelocidadeAbaixo.Text = $"{_velocimetroMbpsAtual:0.0} Mbps";
            }
        }

        private void AtualizarTextoServidorSpeed()
        {
            string modo = (CmbServidorSpeedTest.SelectedItem as ServidorSpeedOption)?.Nome ?? (_idiomaIngles ? "Auto" : "Automático");
            string modoCurto = modo.Split('•')[0].Trim();
            _servidorLocalTexto = _idiomaIngles
                ? $"ISP: {_provedorDetectado}\nServer: {_servidorEdgeDetectado} • {modoCurto}"
                : $"Provedor: {_provedorDetectado}\nServidor: {_servidorEdgeDetectado} • {modoCurto}";
            TxtNomeServidorSpeed.Text = _servidorLocalTexto;
        }

        private void CmbServidorSpeedTest_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
            {
                AtualizarTextoServidorSpeed();
            }
        }

        private void BtnRecarregarServidor_Click(object sender, RoutedEventArgs e)
        {
            if (!_velocimetroEmExecucao)
            {
                TxtNomeServidorSpeed.Text = "Redetectando provedor e melhor rota...";
                DetetarServidorRealAsync();
            }
        }

        private async Task DetetarServidorRealAsync()
        {
            string provedorTexto = "Provedor não identificado";
            string servidorTexto = "Cloudflare";
            using SocketsHttpHandler handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.Zero,
                ConnectTimeout = TimeSpan.FromSeconds(8L)
            };
            using HttpClient client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = TimeSpan.FromSeconds(9L)
            };
            client.DefaultRequestHeaders.ConnectionClose = true;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
            try
            {
                using JsonDocument doc = JsonDocument.Parse(await client.GetStringAsync("http://ip-api.com/json/?fields=status,isp,org,city,region,country,countryCode,query"));
                JsonElement root = doc.RootElement;
                if (root.TryGetProperty("status", out var st) && st.GetString() == "success")
                {
                    string isp = (root.TryGetProperty("isp", out var i) ? (i.GetString() ?? "") : "");
                    string cidade = (root.TryGetProperty("city", out var c) ? (c.GetString() ?? "") : "");
                    string regiao = (root.TryGetProperty("region", out var r) ? (r.GetString() ?? "") : "");
                    string pais = (root.TryGetProperty("country", out var p) ? (p.GetString() ?? "") : "");
                    string codigoPais = (root.TryGetProperty("countryCode", out var cc) ? (cc.GetString() ?? "") : "");
                    string ip = (root.TryGetProperty("query", out var q) ? (q.GetString() ?? "") : "");
                    string local = string.Equals(codigoPais, "BR", StringComparison.OrdinalIgnoreCase)
                        ? ((!string.IsNullOrWhiteSpace(cidade) && !string.IsNullOrWhiteSpace(regiao)) ? (cidade + ", " + regiao) : cidade)
                        : ((!string.IsNullOrWhiteSpace(cidade) && !string.IsNullOrWhiteSpace(pais)) ? (cidade + ", " + pais) : (!string.IsNullOrWhiteSpace(pais) ? pais : cidade));
                    List<string> partes = new List<string>();
                    if (!string.IsNullOrWhiteSpace(isp))
                    {
                        partes.Add(isp);
                    }
                    if (!string.IsNullOrWhiteSpace(local))
                    {
                        partes.Add(local);
                    }
                    if (!string.IsNullOrWhiteSpace(ip))
                    {
                        partes.Add(ip);
                    }
                    if (partes.Count > 0)
                    {
                        provedorTexto = string.Join(" • ", partes);
                    }
                }
            }
            catch
            {
            }
            try
            {
                string trace = await client.GetStringAsync("https://1.1.1.1/cdn-cgi/trace");
                string ipTrace = "";
                string colo = "";
                string[] array = trace.Split('\n');
                foreach (string linha in array)
                {
                    if (linha.StartsWith("ip="))
                    {
                        ipTrace = linha.Substring(3).Trim();
                    }
                    else if (linha.StartsWith("colo="))
                    {
                        colo = linha.Substring(5).Trim();
                    }
                }
                if (provedorTexto == "Provedor não identificado" && !string.IsNullOrWhiteSpace(ipTrace))
                {
                    provedorTexto = ipTrace;
                }
                if (!string.IsNullOrWhiteSpace(colo))
                {
                    servidorTexto = TraduzirServidorCloudflare(colo);
                }
            }
            catch
            {
            }
            _provedorDetectado = provedorTexto;
            _servidorEdgeDetectado = servidorTexto;
            Dispatcher.Invoke(AtualizarTextoServidorSpeed);
        }

        private void AtualizarVisibilidadeHistoricoSpeed()
        {
            TxtHistoricoSpeedVazio.Visibility = ((_historicoRede.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
            TxtContagemHistoricoSpeed.Text = $"{_historicoRede.Count} medição(ões) registrada(s)";
        }

        private void BtnLimparHistoricoSpeed_Click(object sender, RoutedEventArgs e)
        {
            _historicoRede.Clear();
            AtualizarVisibilidadeHistoricoSpeed();
        }

        private async void BtnIniciarSpeedTest_Click(object sender, RoutedEventArgs e)
        {
            if (_velocimetroEmExecucao)
            {
                _timerHeartbeatLicenca?.Stop();
            if (!string.IsNullOrEmpty(_chaveAtivaHash))
                _ = LicenseTelemetryService.NotificarSaidaAsync(_chaveAtivaHash, VersaoAtual);

            _ctsSpeedTest?.Cancel();
                TxtStatusSpeedTest.Text = "Cancelando teste...";
                return;
            }
            _velocimetroEmExecucao = true;
            _ctsSpeedTest = new CancellationTokenSource();
            CancellationToken tokenUsuario = _ctsSpeedTest.Token;
            BtnIniciarSpeedTest.Content = "CANCELAR";
            BtnIniciarSpeedTest.Tag = "RUNNING";
            CmbServidorSpeedTest.IsEnabled = false;
            BtnRecarregarServidor.IsEnabled = false;
            TxtStatusSpeedTest.Text = "Verificando latência e rota...";
            ServidorSpeedOption servidor = (CmbServidorSpeedTest.SelectedItem as ServidorSpeedOption) ?? _servidoresSpeed[0];
            NetworkInterface nic = ObterAdaptadorFisicoPrincipal();
            double linkFisicoMbps = ((nic != null && nic.Speed > 0) ? ((double)nic.Speed / 1000000.0) : 0.0);
            double tetoFisicoMbps = ((linkFisicoMbps > 0.0) ? (linkFisicoMbps * 0.949) : double.MaxValue);
            double downMbpsFinal = 0.0;
            double upMbpsFinal = 0.0;
            long pingMs = 0L;
            bool semInternet = false;
            bool cancelado = false;
            _velocimetroFase = "DOWNLOAD";
            _velocimetroProgressoAtual = 0.0;
            _velocimetroProgressoAlvo = 0.0;
            _velocimetroMbpsAtual = 0.0;
            _velocimetroMbpsAlvo = 0.0;
            _ondaAmplitudeAlvo = 6.5;
            DefinirCorVelocimetro(CorCiano);
            AnimarRotacaoSeta(0.0);
            TxtCentroCirculo.Text = "0%";
            TxtFaseAbaixo.Text = "DOWNLOAD";
            TxtVelocidadeAbaixo.Text = "0.0 Mbps";
            try
            {
                if (_provedorDetectado.StartsWith("Detectando", StringComparison.OrdinalIgnoreCase))
                {
                    await DetetarServidorRealAsync();
                }
                tokenUsuario.ThrowIfCancellationRequested();

                bool vpnAtiva = VpnService.Conectado;
                bool pingOk = false;

                // Sem VPN tenta ICMP primeiro; com VPN (especialmente Tor/TCP-only) mede latência real via HTTP
                if (!vpnAtiva)
                {
                    try
                    {
                        using Ping pinger = new Ping();
                        PingReply reply = await pinger.SendPingAsync(servidor.HostPing, 1500);
                        if (reply.Status == IPStatus.Success && reply.RoundtripTime > 0)
                        {
                            pingMs = reply.RoundtripTime;
                            pingOk = true;
                        }
                    }
                    catch { }
                }

                if (!pingOk)
                {
                    try
                    {
                        using SocketsHttpHandler pingHandler = new SocketsHttpHandler
                        {
                            PooledConnectionLifetime = TimeSpan.Zero,
                            ConnectTimeout = TimeSpan.FromSeconds(7L)
                        };
                        using HttpClient pingClient = new HttpClient(pingHandler, disposeHandler: true)
                        {
                            Timeout = TimeSpan.FromSeconds(8L)
                        };
                        pingClient.DefaultRequestHeaders.ConnectionClose = true;
                        pingClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");

                        string[] probes =
                        {
                            "https://1.1.1.1/cdn-cgi/trace",
                            "https://api.ipify.org",
                            "http://ip-api.com/json/?fields=query"
                        };

                        foreach (string probeUrl in probes)
                        {
                            try
                            {
                                Stopwatch swPing = Stopwatch.StartNew();
                                using HttpResponseMessage r = await pingClient.GetAsync(probeUrl, HttpCompletionOption.ResponseHeadersRead, tokenUsuario);
                                swPing.Stop();
                                if ((int)r.StatusCode < 500)
                                {
                                    pingMs = Math.Max(1L, swPing.ElapsedMilliseconds);
                                    pingOk = true;
                                    break;
                                }
                            }
                            catch (OperationCanceledException) { throw; }
                            catch { }
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }

                if (!pingOk)
                {
                    semInternet = true;
                }

                tokenUsuario.ThrowIfCancellationRequested();
                if (!semInternet)
                {
                    int conexoesEfetivas = vpnAtiva ? Math.Min(servidor.Conexoes, 3) : servidor.Conexoes;
                    TxtStatusSpeedTest.Text = $"Ping: {pingMs} ms • Estabilizando conexão...";
                    try
                    {
                        await Task.Run(async () =>
                        {
                            using SocketsHttpHandler handler = new SocketsHttpHandler
                            {
                                PooledConnectionLifetime = TimeSpan.Zero,
                                ConnectTimeout = TimeSpan.FromSeconds(10L),
                                MaxConnectionsPerServer = Math.Max(6, conexoesEfetivas + 2)
                            };
                            HttpClient client = new HttpClient(handler, disposeHandler: true)
                            {
                                Timeout = TimeSpan.FromSeconds(vpnAtiva ? 25L : 18L)
                            };
                            try
                            {
                                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
                                client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                                {
                                    NoCache = true,
                                    NoStore = true
                                };

                                // Escolhe a URL de download acessível na rota atual (fallback caso exit node Tor leve 403 da Cloudflare)
                                string[] candidatosDown = new[]
                                {
                                    servidor.UrlDown,
                                    "https://speed.cloudflare.com/__down?bytes=25000000",
                                    "https://proof.ovh.net/files/10Mb.dat",
                                    "https://ash-speed.hetzner.com/100MB.bin"
                                }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

                                string urlDownAtiva = "";
                                foreach (string candidato in candidatosDown)
                                {
                                    try
                                    {
                                        using HttpResponseMessage probeResp = await client.GetAsync(candidato, HttpCompletionOption.ResponseHeadersRead, tokenUsuario);
                                        if (probeResp.IsSuccessStatusCode)
                                        {
                                            urlDownAtiva = candidato;
                                            break;
                                        }
                                    }
                                    catch (OperationCanceledException) { throw; }
                                    catch { }
                                }

                                if (string.IsNullOrEmpty(urlDownAtiva))
                                    throw new Exception("Nenhum servidor de download respondeu nesta rota.");

                                if (!vpnAtiva)
                                {
                                    try
                                    {
                                        using HttpResponseMessage warmResp = await client.GetAsync("https://speed.cloudflare.com/__down?bytes=500000", HttpCompletionOption.ResponseHeadersRead, tokenUsuario);
                                        if (warmResp.IsSuccessStatusCode)
                                            await warmResp.Content.ReadAsByteArrayAsync(tokenUsuario);
                                    }
                                    catch (OperationCanceledException) { throw; }
                                    catch { }
                                }

                                Dispatcher.BeginInvoke((Action)(() =>
                                {
                                    TxtStatusSpeedTest.Text = $"Ping: {pingMs} ms • Medindo Download ({conexoesEfetivas}x)...";
                                }));
                                long rxInicial = ((nic != null) ? nic.GetIPStatistics().BytesReceived : 0);
                                long bytesAppDown = 0L;
                                object syncDown = new object();
                                double duracaoDownSeg = vpnAtiva ? 8.0 : 6.0;
                                using CancellationTokenSource ctsTempo = new CancellationTokenSource(TimeSpan.FromSeconds(duracaoDownSeg + 1.5));
                                CancellationTokenSource ctsLinked = CancellationTokenSource.CreateLinkedTokenSource(tokenUsuario, ctsTempo.Token);
                                try
                                {
                                    Stopwatch swDown = Stopwatch.StartNew();
                                    Task[] workersDown = (from _ in Enumerable.Range(0, conexoesEfetivas)
                                        select Task.Run(async () =>
                                        {
                                            byte[] buffer = new byte[32768];
                                            while (swDown.Elapsed.TotalSeconds < duracaoDownSeg && !ctsLinked.IsCancellationRequested)
                                            {
                                                using HttpResponseMessage resp = await client.GetAsync(urlDownAtiva, HttpCompletionOption.ResponseHeadersRead, ctsLinked.Token);
                                                if (!resp.IsSuccessStatusCode)
                                                {
                                                    break;
                                                }
                                                using Stream stream = await resp.Content.ReadAsStreamAsync(ctsLinked.Token);
                                                double decorrido;
                                                do
                                                {
                                                    int num;
                                                    int lidos = (num = await stream.ReadAsync(buffer, 0, buffer.Length, ctsLinked.Token));
                                                    if (num <= 0)
                                                    {
                                                        break;
                                                    }
                                                    decorrido = swDown.Elapsed.TotalSeconds;
                                                    lock (syncDown)
                                                    {
                                                        bytesAppDown += lidos;
                                                        _velocimetroProgressoAlvo = Math.Min(100.0, decorrido / duracaoDownSeg * 100.0);
                                                        if (decorrido >= 0.4)
                                                        {
                                                            double mbpsApp = (double)bytesAppDown * 8.0 / 1000000.0 / decorrido;
                                                            double mbpsReal = mbpsApp;
                                                            if (nic != null && !vpnAtiva)
                                                            {
                                                                long rxPlaca = Math.Max(0L, nic.GetIPStatistics().BytesReceived - rxInicial);
                                                                if (rxPlaca > 0)
                                                                {
                                                                    double mbpsPlaca = (double)rxPlaca * 8.0 / 1000000.0 / decorrido;
                                                                    mbpsReal = Math.Min(mbpsPlaca, mbpsApp);
                                                                }
                                                            }
                                                            mbpsReal = Math.Min(tetoFisicoMbps, mbpsReal);
                                                            downMbpsFinal = mbpsReal;
                                                            _velocimetroMbpsAlvo = mbpsReal;
                                                        }
                                                    }
                                                }
                                                while (!(decorrido >= duracaoDownSeg));
                                            }
                                        })).ToArray();
                                    try
                                    {
                                        await Task.WhenAll(workersDown);
                                    }
                                    catch (OperationCanceledException)
                                    {
                                    }
                                    catch
                                    {
                                    }

                                    // Garante leitura mesmo se o nó VPN for lento (< 0.4s ou poucos pacotes)
                                    if (downMbpsFinal <= 0.0 && bytesAppDown > 0 && swDown.Elapsed.TotalSeconds > 0.1)
                                    {
                                        downMbpsFinal = Math.Min(tetoFisicoMbps, (double)bytesAppDown * 8.0 / 1000000.0 / swDown.Elapsed.TotalSeconds);
                                        _velocimetroMbpsAlvo = downMbpsFinal;
                                    }
                                }
                                finally
                                {
                                    if (ctsLinked != null)
                                    {
                                        ((IDisposable)ctsLinked).Dispose();
                                    }
                                }
                            }
                            finally
                            {
                                if (client != null)
                                {
                                    ((IDisposable)client).Dispose();
                                }
                            }
                        }, tokenUsuario);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        semInternet = true;
                    }
                }
                tokenUsuario.ThrowIfCancellationRequested();
                if (semInternet || downMbpsFinal <= 0.0)
                {
                    _velocimetroFase = "IDLE";
                    _velocimetroProgressoAlvo = 0.0;
                    _ondaAmplitudeAlvo = 0.0;
                    TxtCentroCirculo.Text = "";
                    TxtFaseAbaixo.Text = "SEM CONEXÃO";
                    TxtVelocidadeAbaixo.Text = "0.0 Mbps";
                    TxtStatusSpeedTest.Text = "Falha ao conectar ao servidor.";
                    return;
                }
                _velocimetroFase = "DOWNLOAD_FINAL";
                _velocimetroProgressoAlvo = 100.0;
                _ondaAmplitudeAlvo = 2.5;
                TxtCentroCirculo.Text = $"{downMbpsFinal:0.0}";
                TxtFaseAbaixo.Text = $"FINAL: {downMbpsFinal:0.0} Mbps";
                TxtVelocidadeAbaixo.Text = "DOWNLOAD";
                TxtStatusSpeedTest.Text = $"Download concluído ({downMbpsFinal:0.0} Mbps). Iniciando Upload...";
                await Task.Delay(1000, tokenUsuario);
                _velocimetroFase = "UPLOAD";
                _velocimetroProgressoAtual = 0.0;
                _velocimetroProgressoAlvo = 0.0;
                _velocimetroMbpsAtual = 0.0;
                _velocimetroMbpsAlvo = 0.0;
                _ondaAmplitudeAlvo = 6.5;
                DefinirCorVelocimetro(CorRoxo);
                AnimarRotacaoSeta(180.0);
                int conexoesUp = vpnAtiva ? Math.Min(servidor.Conexoes, 2) : servidor.Conexoes;
                TxtStatusSpeedTest.Text = $"Medindo Upload ({conexoesUp}x)...";
                try
                {
                    await Task.Run(async () =>
                    {
                        using SocketsHttpHandler handler = new SocketsHttpHandler
                        {
                            PooledConnectionLifetime = TimeSpan.Zero,
                            ConnectTimeout = TimeSpan.FromSeconds(10L),
                            MaxConnectionsPerServer = Math.Max(6, conexoesUp + 2)
                        };
                        HttpClient client = new HttpClient(handler, disposeHandler: true)
                        {
                            Timeout = TimeSpan.FromSeconds(vpnAtiva ? 22L : 18L)
                        };
                        try
                        {
                            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
                            client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
                            {
                                NoCache = true,
                                NoStore = true
                            };
                            string urlUpAtiva = servidor.UrlUp;
                            byte[] blocoWarmup = new byte[vpnAtiva ? 32768 : 262144];
                            new Random().NextBytes(blocoWarmup);
                            bool upOk = false;
                            foreach (string candUp in new[] { servidor.UrlUp, "https://speed.cloudflare.com/__up", "https://postman-echo.com/post" }.Distinct(StringComparer.OrdinalIgnoreCase))
                            {
                                try
                                {
                                    using ByteArrayContent warmContent = new ByteArrayContent(blocoWarmup);
                                    using HttpResponseMessage warmResp = await client.PostAsync(candUp, warmContent, tokenUsuario);
                                    if (warmResp.IsSuccessStatusCode)
                                    {
                                        urlUpAtiva = candUp;
                                        upOk = true;
                                        break;
                                    }
                                }
                                catch (OperationCanceledException) { throw; }
                                catch { }
                            }
                            if (!upOk) return;

                            int tamanhoUploadBytes = vpnAtiva ? Math.Min(servidor.TamanhoUploadKb, 128) * 1024 : servidor.TamanhoUploadKb * 1024;
                            byte[] blocoUpload = new byte[tamanhoUploadBytes];
                            new Random().NextBytes(blocoUpload);
                            long txInicial = ((nic != null) ? nic.GetIPStatistics().BytesSent : 0);
                            long bytesAppUp = 0L;
                            object syncUp = new object();
                            double duracaoUpSeg = vpnAtiva ? 7.5 : 6.0;
                            using CancellationTokenSource ctsTempoUp = new CancellationTokenSource(TimeSpan.FromSeconds(duracaoUpSeg + 1.5));
                            CancellationTokenSource ctsLinkedUp = CancellationTokenSource.CreateLinkedTokenSource(tokenUsuario, ctsTempoUp.Token);
                            try
                            {
                                Stopwatch swUp = Stopwatch.StartNew();
                                Task[] workersUp = (from _ in Enumerable.Range(0, conexoesUp)
                                    select Task.Run(async () =>
                                    {
                                        while (swUp.Elapsed.TotalSeconds < duracaoUpSeg && !ctsLinkedUp.IsCancellationRequested)
                                        {
                                            using ByteArrayContent content = new ByteArrayContent(blocoUpload);
                                            using HttpResponseMessage resp = await client.PostAsync(urlUpAtiva, content, ctsLinkedUp.Token);
                                            if (!resp.IsSuccessStatusCode)
                                            {
                                                break;
                                            }
                                            double decorrido = swUp.Elapsed.TotalSeconds;
                                            lock (syncUp)
                                            {
                                                bytesAppUp += blocoUpload.Length;
                                                _velocimetroProgressoAlvo = Math.Min(100.0, decorrido / duracaoUpSeg * 100.0);
                                                if (decorrido >= 0.4)
                                                {
                                                    double mbpsAppUp = (double)bytesAppUp * 8.0 / 1000000.0 / decorrido;
                                                    double mbpsRealUp = mbpsAppUp;
                                                    if (nic != null && !vpnAtiva)
                                                    {
                                                        long txPlaca = Math.Max(0L, nic.GetIPStatistics().BytesSent - txInicial);
                                                        if (txPlaca > 0)
                                                        {
                                                            double mbpsPlacaUp = (double)txPlaca * 8.0 / 1000000.0 / decorrido;
                                                            mbpsRealUp = Math.Min(mbpsPlacaUp, mbpsAppUp);
                                                        }
                                                    }
                                                    mbpsRealUp = Math.Min(tetoFisicoMbps, mbpsRealUp);
                                                    upMbpsFinal = mbpsRealUp;
                                                    _velocimetroMbpsAlvo = mbpsRealUp;
                                                }
                                            }
                                        }
                                    })).ToArray();
                                try
                                {
                                    await Task.WhenAll(workersUp);
                                }
                                catch (OperationCanceledException)
                                {
                                }
                                catch
                                {
                                }
                                if (upMbpsFinal <= 0.0 && bytesAppUp > 0 && swUp.Elapsed.TotalSeconds > 0.1)
                                {
                                    upMbpsFinal = Math.Min(tetoFisicoMbps, (double)bytesAppUp * 8.0 / 1000000.0 / swUp.Elapsed.TotalSeconds);
                                    _velocimetroMbpsAlvo = upMbpsFinal;
                                }
                            }
                            finally
                            {
                                if (ctsLinkedUp != null)
                                {
                                    ((IDisposable)ctsLinkedUp).Dispose();
                                }
                            }
                        }
                        finally
                        {
                            if (client != null)
                            {
                                ((IDisposable)client).Dispose();
                            }
                        }
                    }, tokenUsuario);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                }
                tokenUsuario.ThrowIfCancellationRequested();
                _velocimetroFase = "UPLOAD_FINAL";
                _velocimetroProgressoAlvo = 100.0;
                _ondaAmplitudeAlvo = 2.0;
                TxtCentroCirculo.Text = $"{upMbpsFinal:0.0}";
                TxtFaseAbaixo.Text = $"UPLOAD: {upMbpsFinal:0.0} Mbps";
                TxtVelocidadeAbaixo.Text = $"DOWN: {downMbpsFinal:0.0} Mbps  •  PING: {pingMs} ms";
                DateTime agora = DateTime.Now;
                _historicoRede.Insert(0, new RegistoMedicaoRede
                {
                    DataHora = agora,
                    DataFormatada = agora.ToString("dd/MM/yyyy"),
                    HoraFormatada = agora.ToString("HH:mm:ss"),
                    Provedor = _provedorDetectado,
                    Servidor = _servidorEdgeDetectado,
                    DownloadMbps = downMbpsFinal,
                    UploadMbps = upMbpsFinal,
                    PingMs = pingMs
                });
                TxtStatusSpeedTest.Text = $"Concluído às {agora:HH:mm} • Clique no relógio acima para ver o histórico";
                MostrarToast("Teste de conexão concluído", $"Down {downMbpsFinal:0.0} Mbps • Up {upMbpsFinal:0.0} Mbps • Ping {pingMs} ms", TipoToast.Sucesso);
            }
            catch (OperationCanceledException)
            {
                cancelado = true;
            }
            finally
            {
                _velocimetroEmExecucao = false;
                BtnIniciarSpeedTest.Content = "GO";
                BtnIniciarSpeedTest.Tag = null;
                CmbServidorSpeedTest.IsEnabled = true;
                BtnRecarregarServidor.IsEnabled = true;
                _ctsSpeedTest?.Dispose();
                _ctsSpeedTest = null;
                if (cancelado)
                {
                    _velocimetroFase = "IDLE";
                    _velocimetroProgressoAlvo = 0.0;
                    _ondaAmplitudeAlvo = 0.0;
                    DefinirCorVelocimetro(CorCiano);
                    AnimarRotacaoSeta(0.0);
                    TxtCentroCirculo.Text = "";
                    TxtFaseAbaixo.Text = "CANCELADO";
                    TxtVelocidadeAbaixo.Text = "0.0 Mbps";
                    TxtStatusSpeedTest.Text = "Teste cancelado pelo usuário.";
                }
            }
        }

        private void AbrirModalOffice2021_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalOfficeConfig("2021");
        }

        private void AbrirModalOffice2019_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalOfficeConfig("2019");
        }

        private void AbrirModalOffice365_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalOfficeConfig("365");
        }

        private void AbrirModalOfficeConfig(string edicao)
        {
            if (_officeEmExecucao)
            {
                TxtOfficeProgressoStatus.Text = "Já existe uma operação do Office em andamento. Aguarde ou clique em Cancelar.";
                return;
            }
            _officeEdicaoSelecionada = edicao;
            TxtAvisoModalOffice.Text = "";
            TextBlock txtModalOfficeTitulo = TxtModalOfficeTitulo;
            if (1 == 0)
            {
            }
            string text;
            if (edicao == "2019")
            {
                text = "Microsoft Office 2019 LTSC";
            }
            else
            {
                text = ((!(edicao == "365")) ? "Microsoft Office 2021 LTSC" : "Microsoft 365 Apps");
            }
            if (1 == 0)
            {
            }
            txtModalOfficeTitulo.Text = text;
            bool flag = edicao != "365";
            ChkOffPublisher.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
            if (!flag)
            {
                ChkOffPublisher.IsChecked = false;
            }
            AtualizarAvisoCacheOfflineOffice();
            AbrirModalFluido(ModalOffice, EscalaModalOffice);
        }

        private void FecharModalOffice_Click(object sender, RoutedEventArgs e)
        {
            FecharModalFluido(ModalOffice, EscalaModalOffice);
        }

        private void ArqOffice_Click(object sender, RoutedEventArgs e)
        {
            AtualizarAvisoCacheOfflineOffice();
        }

        private void BtnOfficeEssenciais_Click(object sender, RoutedEventArgs e)
        {
            ChkOffWord.IsChecked = true;
            ChkOffExcel.IsChecked = true;
            ChkOffPowerPoint.IsChecked = true;
            ChkOffOutlook.IsChecked = false;
            ChkOffAccess.IsChecked = false;
            ChkOffOneNote.IsChecked = false;
            ChkOffPublisher.IsChecked = false;
            TxtAvisoModalOffice.Text = "";
        }

        private void BtnOfficeTodos_Click(object sender, RoutedEventArgs e)
        {
            ChkOffWord.IsChecked = true;
            ChkOffExcel.IsChecked = true;
            ChkOffPowerPoint.IsChecked = true;
            ChkOffOutlook.IsChecked = true;
            ChkOffAccess.IsChecked = true;
            ChkOffOneNote.IsChecked = true;
            ChkOffPublisher.IsChecked = ChkOffPublisher.Visibility == Visibility.Visible;
            TxtAvisoModalOffice.Text = "";
        }

        private void AtualizarAvisoCacheOfflineOffice()
        {
            string text = ((RbOfficeX86.IsChecked == true) ? "32" : "64");
            string value = LocalizarCacheOfflineOffice(_officeEdicaoSelecionada, text);
            if (!string.IsNullOrEmpty(value))
            {
                TxtModalOfficeInfoCache.Text = "Pacote offline (" + text + " bits) detectado no pendrive — instalação direta sem baixar da internet.";
                TxtModalOfficeInfoCache.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128));
            }
            else
            {
                TxtModalOfficeInfoCache.Text = "Teams, OneDrive e Skype são omitidos automaticamente para manter o Windows limpo.";
                TxtModalOfficeInfoCache.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
            }
        }

        private List<string> ObterAppsOfficeSelecionados()
        {
            List<string> list = new List<string>();
            if (ChkOffWord.IsChecked == true)
            {
                list.Add("Word");
            }
            if (ChkOffExcel.IsChecked == true)
            {
                list.Add("Excel");
            }
            if (ChkOffPowerPoint.IsChecked == true)
            {
                list.Add("PowerPoint");
            }
            if (ChkOffOutlook.IsChecked == true)
            {
                list.Add("Outlook");
            }
            if (ChkOffAccess.IsChecked == true)
            {
                list.Add("Access");
            }
            if (ChkOffOneNote.IsChecked == true)
            {
                list.Add("OneNote");
            }
            if (ChkOffPublisher.Visibility == Visibility.Visible && ChkOffPublisher.IsChecked == true)
            {
                list.Add("Publisher");
            }
            return list;
        }

        private void BtnApenasBaixarOffice_Click(object sender, RoutedEventArgs e)
        {
            ExecutarOperacaoOfficeAsync(apenasBaixar: true);
        }

        private void BtnConfirmarInstalacaoOffice_Click(object sender, RoutedEventArgs e)
        {
            ExecutarOperacaoOfficeAsync(apenasBaixar: false);
        }

        private void BtnCancelarOffice_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _ctsOffice?.Cancel();
                if (_processoOfficeAtual != null && !_processoOfficeAtual.HasExited)
                {
                    _processoOfficeAtual.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }
            TxtOfficeProgressoStatus.Text = "Cancelando operação do Office...";
            BtnCancelarOffice.IsEnabled = false;
        }

        private async Task ExecutarOperacaoOfficeAsync(bool apenasBaixar)
        {
            List<string> apps = ObterAppsOfficeSelecionados();
            if (apps.Count == 0)
            {
                TxtAvisoModalOffice.Text = "Selecione pelo menos 1 aplicativo.";
                return;
            }
            string edicao = _officeEdicaoSelecionada;
            string arch = ((RbOfficeX86.IsChecked == true) ? "32" : "64");
            if (1 == 0)
            {
            }
            string text = edicao;
            string text2;
            if (text == "2019")
            {
                text2 = "Office 2019 LTSC";
            }
            else
            {
                text2 = ((!(text == "365")) ? "Office 2021 LTSC" : "Microsoft 365");
            }
            if (1 == 0)
            {
            }
            string tituloEdicao = text2;
            FecharModalFluido(ModalOffice, EscalaModalOffice);
            _officeEmExecucao = true;
            _ctsOffice?.Dispose();
            _ctsOffice = new CancellationTokenSource();
            CancellationToken ct = _ctsOffice.Token;
            DefinirBotoesOfficeHabilitados(habilitado: false);
            PainelProgressoOffice.Visibility = Visibility.Visible;
            BtnCancelarOffice.IsEnabled = true;
            BarraProgressoOffice.Value = 2.0;
            TxtOfficeProgressoTitulo.Text = $"{tituloEdicao} ({arch} bits)  •  {string.Join(", ", apps)}";
            TxtOfficeProgressoDetalhes.Text = (apenasBaixar ? "Modo Download Offline" : "Modo Instalação Personalizada");
            TxtOfficeProgressoStatus.Text = "Preparando motor Office Deployment Tool (ODT)...";
            string pastaTemp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PRONTO_OfficeC2R");
            bool usarPastaTempParaDownload = false;
            try
            {
                Directory.CreateDirectory(pastaTemp);
                string setupExe = await GarantirOdtSetupExeAsync(pastaTemp, ct);
                bool jaTemCacheOffline = false;
                string pastaFonte;
                if (apenasBaixar)
                {
                    pastaFonte = ObterPastaDestinoOfflineOffice(edicao, arch);
                    Directory.CreateDirectory(pastaFonte);
                }
                else
                {
                    string cacheLocal = LocalizarCacheOfflineOffice(edicao, arch);
                    if (!string.IsNullOrEmpty(cacheLocal))
                    {
                        pastaFonte = cacheLocal;
                        jaTemCacheOffline = true;
                    }
                    else
                    {
                        pastaFonte = pastaTemp;
                        usarPastaTempParaDownload = true;
                    }
                }
                string xmlPath = System.IO.Path.Combine(pastaTemp, "configuration.xml");
                string xmlConteudo = GerarXmlOfficeC2R(edicao, arch, apps, pastaFonte);
                await File.WriteAllTextAsync(xmlPath, xmlConteudo, Encoding.UTF8, ct);
                if (!jaTemCacheOffline)
                {
                    double pesoDownload = (apenasBaixar ? 98.0 : 68.0);
                    double inicioPct = 4.0;
                    long estimativaBytes = ((arch == "64") ? 2883584000u : 2464153600u);
                    string pastaMonitorDownload = System.IO.Path.Combine(pastaFonte, "Office", "Data");
                    TxtOfficeProgressoStatus.Text = "Baixando pacote oficial da Microsoft (sem janela de console)...";
                    int exitDl = await ExecutarOdtMonitoradoAsync(setupExe, "/download \"" + xmlPath + "\"", pastaMonitorDownload, estimativaBytes, inicioPct, pesoDownload, faseInstalacao: false, ct);
                    if (exitDl != 0)
                    {
                        throw new Exception($"O download do Office encerrou com código {exitDl}. Verifique a internet ou conflito de versão.");
                    }
                }
                else
                {
                    BarraProgressoOffice.Value = 68.0;
                    TxtOfficeProgressoDetalhes.Text = "Cache offline detectado — download ignorado";
                }
                if (apenasBaixar)
                {
                    BarraProgressoOffice.Value = 100.0;
                    TxtOfficeProgressoDetalhes.Text = "Pacote offline salvo com sucesso";
                    TxtOfficeProgressoStatus.Text = "Salvo em: " + pastaFonte;
                    return;
                }
                BarraProgressoOffice.Value = Math.Max(BarraProgressoOffice.Value, 70.0);
                TxtOfficeProgressoDetalhes.Text = "Instalando aplicativos selecionados...";
                TxtOfficeProgressoStatus.Text = $"Instalando {string.Join(", ", apps)} ({arch} bits PT-BR)...";
                string pastaDestinoOffice = ((arch == "32") ? "C:\\Program Files (x86)\\Microsoft Office" : "C:\\Program Files\\Microsoft Office");
                long estimativaInstallBytes = 2516582400L;
                int exitInst = await ExecutarOdtMonitoradoAsync(setupExe, "/configure \"" + xmlPath + "\"", pastaDestinoOffice, estimativaInstallBytes, 70.0, 98.0, faseInstalacao: true, ct);
                if (exitInst != 0)
                {
                    throw new Exception($"A instalação encerrou com código {exitInst}. Verifique se já existe outro Office em arquitetura diferente (32/64 bits).");
                }
                BarraProgressoOffice.Value = 100.0;
                TxtOfficeProgressoDetalhes.Text = "Concluído • 100%";
                TxtOfficeProgressoStatus.Text = tituloEdicao + " (" + arch + " bits) instalado com sucesso!";
            }
            catch (OperationCanceledException)
            {
                TxtOfficeProgressoDetalhes.Text = "Operação cancelada";
                TxtOfficeProgressoStatus.Text = "Processo encerrado pelo usuário e temporários limpos.";
                BarraProgressoOffice.Value = 0.0;
            }
            catch (Exception ex2)
            {
                Exception ex3 = ex2;
                TxtOfficeProgressoDetalhes.Text = "Falha na operação";
                TxtOfficeProgressoStatus.Text = ex3.Message;
            }
            finally
            {
                _processoOfficeAtual = null;
                _officeEmExecucao = false;
                BtnCancelarOffice.IsEnabled = false;
                DefinirBotoesOfficeHabilitados(habilitado: true);
                if (usarPastaTempParaDownload || ct.IsCancellationRequested)
                {
                    try
                    {
                        if (Directory.Exists(pastaTemp))
                        {
                            Directory.Delete(pastaTemp, recursive: true);
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void DefinirBotoesOfficeHabilitados(bool habilitado)
        {
            BtnOffice2021.IsEnabled = habilitado;
            BtnOffice2019.IsEnabled = habilitado;
            BtnOffice365.IsEnabled = habilitado;
        }

        private static string ObterPastaDestinoOfflineOffice(string edicao, string arch)
        {
            string path = "Office_" + edicao + "_x" + arch;
            string text = System.IO.Path.Combine(AppContext.BaseDirectory, "Office_Offline", path);
            try
            {
                Directory.CreateDirectory(text);
                return text;
            }
            catch
            {
                string text2 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PRONTO_Office_Offline", path);
                Directory.CreateDirectory(text2);
                return text2;
            }
        }

        private static string? LocalizarCacheOfflineOffice(string edicao, string arch)
        {
            string[] array = new string[3]
            {
                System.IO.Path.Combine(AppContext.BaseDirectory, "Office_Offline", "Office_" + edicao + "_x" + arch),
                System.IO.Path.Combine(AppContext.BaseDirectory, "Office_Offline"),
                AppContext.BaseDirectory
            };
            string[] array2 = array;
            foreach (string text in array2)
            {
                string text2 = System.IO.Path.Combine(text, "Office", "Data");
                if (Directory.Exists(text2))
                {
                    long num = CalcularTamanhoPastaBytes(text2);
                    if (num > 524288000)
                    {
                        return text;
                    }
                }
            }
            return null;
        }

        private static string GerarXmlOfficeC2R(string edicao, string arch, List<string> appsSelecionados, string sourcePath)
        {
            if (1 == 0)
            {
            }
            (string, string) tuple;
            if (edicao == "2019")
            {
                tuple = ("ProPlus2019Volume", "PerpetualVL2019");
            }
            else
            {
                tuple = ((!(edicao == "365")) ? ("ProPlus2021Volume", "PerpetualVL2021") : ("O365ProPlusRetail", "Current"));
            }
            if (1 == 0)
            {
            }
            (string, string) tuple2 = tuple;
            string item = tuple2.Item1;
            string item2 = tuple2.Item2;
            string[] array = new string[7] { "Word", "Excel", "PowerPoint", "Outlook", "Access", "OneNote", "Publisher" };
            string[] array2 = new string[5] { "Groove", "Lync", "OneDrive", "Teams", "Bing" };
            StringBuilder stringBuilder = new StringBuilder();
            stringBuilder.AppendLine("<Configuration>");
            StringBuilder stringBuilder2 = stringBuilder;
            StringBuilder stringBuilder3 = stringBuilder2;
            StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(55, 3, stringBuilder2);
            handler.AppendLiteral("  <Add SourcePath=\"");
            handler.AppendFormatted(SecurityElement.Escape(sourcePath));
            handler.AppendLiteral("\" OfficeClientEdition=\"");
            handler.AppendFormatted(arch);
            handler.AppendLiteral("\" Channel=\"");
            handler.AppendFormatted(item2);
            handler.AppendLiteral("\">");
            stringBuilder3.AppendLine(ref handler);
            stringBuilder2 = stringBuilder;
            StringBuilder stringBuilder4 = stringBuilder2;
            handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
            handler.AppendLiteral("    <Product ID=\"");
            handler.AppendFormatted(item);
            handler.AppendLiteral("\">");
            stringBuilder4.AppendLine(ref handler);
            stringBuilder.AppendLine("      <Language ID=\"pt-br\" />");
            string[] array3 = array;
            foreach (string value in array3)
            {
                if (!appsSelecionados.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    stringBuilder2 = stringBuilder;
                    StringBuilder stringBuilder5 = stringBuilder2;
                    handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder2);
                    handler.AppendLiteral("      <ExcludeApp ID=\"");
                    handler.AppendFormatted(value);
                    handler.AppendLiteral("\" />");
                    stringBuilder5.AppendLine(ref handler);
                }
            }
            string[] array4 = array2;
            foreach (string value2 in array4)
            {
                stringBuilder2 = stringBuilder;
                StringBuilder stringBuilder6 = stringBuilder2;
                handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder2);
                handler.AppendLiteral("      <ExcludeApp ID=\"");
                handler.AppendFormatted(value2);
                handler.AppendLiteral("\" />");
                stringBuilder6.AppendLine(ref handler);
            }
            stringBuilder.AppendLine("    </Product>");
            stringBuilder.AppendLine("  </Add>");
            stringBuilder.AppendLine("  <Updates Enabled=\"TRUE\" />");
            stringBuilder.AppendLine("  <Display Level=\"None\" AcceptEULA=\"TRUE\" />");
            stringBuilder.AppendLine("  <Property Name=\"FORCEAPPSHUTDOWN\" Value=\"TRUE\" />");
            stringBuilder.AppendLine("</Configuration>");
            return stringBuilder.ToString();
        }

        private async Task<string> GarantirOdtSetupExeAsync(string pastaTemp, CancellationToken ct)
        {
            string[] locais = new string[3]
            {
                System.IO.Path.Combine(AppContext.BaseDirectory, "setup.exe"),
                System.IO.Path.Combine(AppContext.BaseDirectory, "bin", "setup.exe"),
                System.IO.Path.Combine(pastaTemp, "setup.exe")
            };
            string[] array = locais;
            foreach (string c in array)
            {
                if (File.Exists(c) && new FileInfo(c).Length > 102400)
                {
                    return c;
                }
            }
            using HttpClient client = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(2L)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            string urlOdt = null;
            try
            {
                Match m = Regex.Match(await client.GetStringAsync("https://www.microsoft.com/en-us/download/details.aspx?id=49117", ct), "https://download\\.microsoft\\.com/download/[^\"'\\s\\\\]+officedeploymenttool_[^\"'\\s\\\\]+\\.exe", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    urlOdt = m.Value;
                }
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(urlOdt))
            {
                throw new Exception("Não foi possível obter o link do Office Deployment Tool (ODT). Coloque setup.exe na pasta bin\\ do PRONTO.");
            }
            string odtExe = System.IO.Path.Combine(pastaTemp, "odt.exe");
            await File.WriteAllBytesAsync(odtExe, await client.GetByteArrayAsync(urlOdt, ct), ct);
            using Process pExtract = Process.Start(new ProcessStartInfo
            {
                FileName = odtExe,
                Arguments = "/quiet /extract:\"" + pastaTemp + "\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (pExtract != null)
            {
                await pExtract.WaitForExitAsync(ct);
            }
            try
            {
                File.Delete(odtExe);
            }
            catch
            {
            }
            string extraido = System.IO.Path.Combine(pastaTemp, "setup.exe");
            if (!File.Exists(extraido))
            {
                throw new Exception("Falha ao extrair setup.exe do pacote ODT.");
            }
            return extraido;
        }

        private async Task<int> ExecutarOdtMonitoradoAsync(string setupExe, string argumentos, string pastaMonitorada, long estimativaBytes, double pctInicio, double pctFim, bool faseInstalacao, CancellationToken ct)
        {
            long bytesIniciais = (faseInstalacao ? CalcularTamanhoPastaBytes(pastaMonitorada) : 0);
            using Process proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = setupExe,
                    Arguments = argumentos,
                    WorkingDirectory = (System.IO.Path.GetDirectoryName(setupExe) ?? ""),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                }
            };
            proc.Start();
            _processoOfficeAtual = proc;
            Stopwatch sw = Stopwatch.StartNew();
            long ultimoBytes = 0L;
            DateTime ultimoTempo = DateTime.UtcNow;
            double velocidadeSuave = 0.0;
            while (!proc.HasExited)
            {
                if (ct.IsCancellationRequested)
                {
                    try
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                    }
                    ct.ThrowIfCancellationRequested();
                }
                await Task.Delay(500, ct);
                long deltaTotal = Math.Max(0L, await Task.Run(() => CalcularTamanhoPastaBytes(pastaMonitorada), ct) - bytesIniciais);
                double dtSeg = Math.Max(0.2, (DateTime.UtcNow - ultimoTempo).TotalSeconds);
                double velAtual = Math.Max(0.0, (double)(deltaTotal - ultimoBytes) / dtSeg);
                velocidadeSuave = ((velocidadeSuave == 0.0) ? velAtual : (velocidadeSuave * 0.65 + velAtual * 0.35));
                ultimoBytes = deltaTotal;
                ultimoTempo = DateTime.UtcNow;
                double fracao = Math.Min(0.98, (double)deltaTotal / (double)Math.Max(1L, estimativaBytes));
                if (faseInstalacao && fracao < 0.05)
                {
                    fracao = Math.Min(0.25, sw.Elapsed.TotalSeconds / 60.0);
                }
                double pctAtual = pctInicio + (pctFim - pctInicio) * fracao;
                BarraProgressoOffice.Value = Math.Clamp(pctAtual, pctInicio, pctFim);
                if (!faseInstalacao)
                {
                    double mbBaixados = (double)deltaTotal / 1048576.0;
                    double mbPorSeg = velocidadeSuave / 1048576.0;
                    TxtOfficeProgressoDetalhes.Text = $"{mbBaixados:0.0} MB baixados  •  {mbPorSeg:0.1} MB/s";
                    TxtOfficeProgressoStatus.Text = ((deltaTotal < 1048576 && sw.Elapsed.TotalSeconds > 20.0) ? "Conectando aos servidores da Microsoft e lendo manifesto..." : "Transferindo arquivos oficiais do Office em segundo plano...");
                }
                else
                {
                    double mbInstalados = (double)deltaTotal / 1048576.0;
                    TxtOfficeProgressoDetalhes.Text = $"Instalando... ({mbInstalados:0} MB gravados • {sw.Elapsed:mm\\:ss})";
                }
            }
            return proc.ExitCode;
        }

        private static long CalcularTamanhoPastaBytes(string caminho)
        {
            if (!Directory.Exists(caminho))
            {
                return 0L;
            }
            long num = 0L;
            try
            {
                foreach (string item in Directory.EnumerateFiles(caminho, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        num += new FileInfo(item).Length;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return num;
        }

        private void BtnAbrirModalDeploy_Click(object sender, RoutedEventArgs e)
        {
            if (!(BtnAbrirModalDeploy.Tag as string == "INSTALLING"))
            {
                TxtAvisoModalDeploy.Visibility = Visibility.Collapsed;
                TxtAvisoModalDeploy.Text = "";
                AbrirModalFluido(ModalConfigDeploy, EscalaModalConfigDeploy);
                if (CmbDiscoUsb.Items.Count == 0)
                {
                    BtnAtualizarUsb_Click(null, null);
                }
            }
        }

        private void FecharModalConfigDeploy_Click(object sender, RoutedEventArgs e)
        {
            FecharModalFluido(ModalConfigDeploy, EscalaModalConfigDeploy);
        }

        private enum EstadoOrbDeploy
        {
            Pronto,
            Instalando,
            Concluido,
            Erro
        }

        private EstadoOrbDeploy _estadoOrbDeploy = EstadoOrbDeploy.Pronto;
        private PlasmaOrbRenderer? _plasmaOrb;
        private readonly Stopwatch _swOrbFrame = Stopwatch.StartNew();
        private double _ultimoTempoOrbSeg = 0.0;

        private void BtnAbrirModalDeploy_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
            => _plasmaOrb?.DefinirHover(true);

        private void BtnAbrirModalDeploy_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
            => _plasmaOrb?.DefinirHover(false);

        private void DefinirEstadoPalcoDeploy(EstadoOrbDeploy estado, string? legendaPersonalizada = null)
        {
            _estadoOrbDeploy = estado;
            IniciarAnimacaoLiquida();

            bool mostrarOnda = estado == EstadoOrbDeploy.Instalando;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(260);

            if (mostrarOnda)
            {
                PainelLiquidoDeploy.Visibility = Visibility.Visible;
                PainelLiquidoDeploy.BeginAnimation(OpacityProperty, new DoubleAnimation(PainelLiquidoDeploy.Opacity, 1.0, dur) { EasingFunction = ease });

                var fadeOrb = new DoubleAnimation(PainelOrbDeploy.Opacity, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                fadeOrb.Completed += (_, _) =>
                {
                    if (_estadoOrbDeploy == EstadoOrbDeploy.Instalando)
                        PainelOrbDeploy.Visibility = Visibility.Collapsed;
                };
                PainelOrbDeploy.BeginAnimation(OpacityProperty, fadeOrb);
                return;
            }

            if (_plasmaOrb != null)
            {
                _plasmaOrb.DefinirModo(estado switch
                {
                    EstadoOrbDeploy.Concluido => ModoPlasmaOrb.VerdeSucesso,
                    EstadoOrbDeploy.Erro => ModoPlasmaOrb.VermelhoErro,
                    _ => ModoPlasmaOrb.Iridescente
                });
            }

            PainelOrbDeploy.Visibility = Visibility.Visible;
            PainelOrbDeploy.BeginAnimation(OpacityProperty, new DoubleAnimation(PainelOrbDeploy.Opacity, 1.0, dur) { EasingFunction = ease });

            if (PainelLiquidoDeploy.Visibility == Visibility.Visible)
            {
                var fadeOnda = new DoubleAnimation(PainelLiquidoDeploy.Opacity, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
                fadeOnda.Completed += (_, _) =>
                {
                    if (_estadoOrbDeploy != EstadoOrbDeploy.Instalando)
                        PainelLiquidoDeploy.Visibility = Visibility.Collapsed;
                };
                PainelLiquidoDeploy.BeginAnimation(OpacityProperty, fadeOnda);
            }
        }

        private void IniciarAnimacaoLiquida()
        {
            if (_plasmaOrb == null)
            {
                _plasmaOrb = new PlasmaOrbRenderer(260);
                ImgOrbPlasma.Source = _plasmaOrb.Bitmap;
            }

            if (_timerLiquido != null)
            {
                return;
            }
            PathOndaLiquida1.Data = _geoLiquido1;
            PathOndaLiquida2.Data = _geoLiquido2;
            _ultimoTempoOrbSeg = _swOrbFrame.Elapsed.TotalSeconds;
            _timerLiquido = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16L)
            };
            _timerLiquido.Tick += (object? s, EventArgs e) =>
            {
                if (!(_moduloAtivo != "Diagnostico") && !_isClosing && !_naBandeja)
                {
                    if (_estadoOrbDeploy == EstadoOrbDeploy.Instalando)
                    {
                        _faseLiquida += 0.055;
                        _progressoLiquidoAtual += (_progressoLiquidoAlvo - _progressoLiquidoAtual) * 0.08;
                        double w = ((CanvasLiquidoDeploy.ActualWidth > 10.0) ? CanvasLiquidoDeploy.ActualWidth : 760.0);
                        double num = ((CanvasLiquidoDeploy.ActualHeight > 10.0) ? CanvasLiquidoDeploy.ActualHeight : 190.0);
                        double num2 = num - 18.0 - _progressoLiquidoAtual / 100.0 * (num - 38.0);
                        DesenharOndaLiquida(_geoLiquido1, w, num, num2, _faseLiquida, 9.0, 2.3);
                        DesenharOndaLiquida(_geoLiquido2, w, num, num2 + 6.0, (0.0 - _faseLiquida) * 0.8 + 1.4, 11.0, 1.8);
                    }
                    else if (_plasmaOrb != null)
                    {
                        double agora = _swOrbFrame.Elapsed.TotalSeconds;
                        float dt = (float)Math.Clamp(agora - _ultimoTempoOrbSeg, 0.004, 0.05);
                        _ultimoTempoOrbSeg = agora;
                        _plasmaOrb.RenderizarFrame(dt);
                    }
                }
            };
            _timerLiquido.Start();
        }

        private static void DesenharOndaLiquida(StreamGeometry geo, double w, double h, double baseY, double fase, double amp, double freq)
        {
            using StreamGeometryContext streamGeometryContext = geo.Open();
            streamGeometryContext.BeginFigure(new System.Windows.Point(0.0, h), isFilled: true, isClosed: true);
            for (int i = 0; i <= 64; i++)
            {
                double num = (double)i / 64.0;
                double x = num * w;
                double y = baseY + Math.Sin(num * Math.PI * 2.0 * freq + fase) * amp + Math.Cos(num * Math.PI * 1.5 - fase * 0.6) * (amp * 0.45);
                streamGeometryContext.LineTo(new System.Windows.Point(x, y), isStroked: false, isSmoothJoin: true);
            }
            streamGeometryContext.LineTo(new System.Windows.Point(w, h), isStroked: false, isSmoothJoin: false);
        }

        private void AplicarTemaLiquido(System.Windows.Media.Color c1, System.Windows.Media.Color c2, System.Windows.Media.Color c3)
        {
            BrushLiquidoPrincipal.GradientStops[0].Color = c1;
            BrushLiquidoPrincipal.GradientStops[1].Color = c2;
            BrushLiquidoPrincipal.GradientStops[2].Color = c3;
            GlowLiquido.Color = c1;
        }

        private Task<bool> MostrarModalDeployAsync(string titulo, string mensagem, bool confirmacao, System.Windows.Media.Color corIcone, string iconeGlyph = "\ue7ba")
        {
            _tcsModalDeploy = new TaskCompletionSource<bool>();
            TxtTituloModalDeploy.Text = titulo;
            TxtMensagemModalDeploy.Text = mensagem;
            TxtIconeModalDeploy.Text = iconeGlyph;
            TxtIconeModalDeploy.Foreground = new SolidColorBrush(corIcone);
            if (GlowIconeModalDeploy != null)
                GlowIconeModalDeploy.Color = corIcone;
            BtnCancelarModalDeploy.Content = _idiomaIngles ? "Cancel" : "Cancelar";
            BtnCancelarModalDeploy.Visibility = ((!confirmacao) ? Visibility.Collapsed : Visibility.Visible);
            BtnConfirmarModalDeploy.Content = confirmacao
                ? (_idiomaIngles ? "Confirm" : "Confirmar")
                : (_idiomaIngles ? "Got it" : "Entendi");
            ModalDeployAlerta.Visibility = Visibility.Visible;
            ModalDeployAlerta.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180L)));
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0.0, 6.0, TimeSpan.FromMilliseconds(200L)));
            return _tcsModalDeploy.Task;
        }

        private void FecharModalDeploy(bool resultado)
        {
            double toValue = ((ModalConfigDeploy.Visibility == Visibility.Visible) ? 7.0 : 0.0);
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, toValue, TimeSpan.FromMilliseconds(160L)));
            DoubleAnimation doubleAnimation = new DoubleAnimation(ModalDeployAlerta.Opacity, 0.0, TimeSpan.FromMilliseconds(150L));
            doubleAnimation.Completed += (object? s, EventArgs e) =>
            {
                ModalDeployAlerta.Visibility = Visibility.Collapsed;
                _tcsModalDeploy?.TrySetResult(resultado);
            };
            ModalDeployAlerta.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
        }

        private void BtnConfirmarModalDeploy_Click(object sender, RoutedEventArgs e)
        {
            FecharModalDeploy(resultado: true);
        }

        private void BtnCancelarModalDeploy_Click(object sender, RoutedEventArgs e)
        {
            FecharModalDeploy(resultado: false);
        }

        private async void SistemaAlvo_Click(object sender, RoutedEventArgs e)
        {
            bool isWin = RbSistemaWindows.IsChecked == true;
            if (!string.IsNullOrEmpty(_isoSelecionada))
            {
                try
                {
                    await _deployer.DesmontarIsoAsync(_isoSelecionada);
                }
                catch
                {
                }
            }
            _isoSelecionada = null;
            _caminhoWimMontado = null;
            TxtCaminhoIso.Text = "Nenhuma ISO selecionada...";
            CmbEdicaoIso.ItemsSource = null;
            PainelOpcoesWindows.Visibility = ((!isWin) ? Visibility.Collapsed : Visibility.Visible);
            TxtSubtituloDeploy.Text = (isWin ? "Modo Windows: formata apenas a partição escolhida com usuário, senha e boot automático." : "Modo Linux: grava a ISO em modo RAW/DD diretamente no disco físico inteiro (bootável/Live).");
            BtnIniciarDeploy.Content = (isWin ? "INSTALAR WINDOWS NA PARTIÇÃO" : "GRAVAR ISO LINUX NO DISCO");
            TxtTituloCardLiquido.Text = (isWin ? "Instalação Windows" : "Gravação Linux");
            TxtBadgeCardLiquido.Text = (isWin ? "DISM" : "RAW/DD");
            TxtPercentDeploy.Text = "0%";
            _progressoLiquidoAlvo = 18.0;
            if (isWin)
            {
                AplicarTemaLiquido(CorCiano, System.Windows.Media.Color.FromRgb(37, 99, 235), System.Windows.Media.Color.FromRgb(124, 58, 237));
            }
            else
            {
                AplicarTemaLiquido(CorAmbar, System.Windows.Media.Color.FromRgb(234, 88, 12), System.Windows.Media.Color.FromRgb(180, 83, 9));
            }
            BtnAtualizarUsb_Click(null, null);
        }

        private void CmbEdicaoIso_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbEdicaoIso.SelectedItem is EdicaoIsoInfo edicaoIsoInfo)
            {
                ChkUefi.IsChecked = !edicaoIsoInfo.EhWindows7;
            }
        }

        private async void BtnAtualizarUsb_Click(object? sender, RoutedEventArgs? e)
        {
            IniciarAnimacaoLiquida();
            bool isWin = RbSistemaWindows.IsChecked == true;
            try
            {
                if (isWin)
                {
                    TxtStatusDeploy.Text = "Listando partições disponíveis (C:\\ protegido)...";
                    List<ParticaoAlvoInfo> particoes = await Task.Run(() => WindowsDeployer.ListarParticoesDisponiveis());
                    CmbDiscoUsb.ItemsSource = particoes;
                    if (particoes.Count > 0)
                    {
                        CmbDiscoUsb.SelectedIndex = 0;
                        TxtStatusDeploy.Text = $"{particoes.Count} partição(ões) pronta(s). Selecione a ISO do Windows.";
                    }
                    else
                    {
                        TxtStatusDeploy.Text = "Nenhuma partição externa encontrada (C:\\ fica protegido).";
                    }
                }
                else
                {
                    TxtStatusDeploy.Text = "Detectando discos físicos externos...";
                    List<DiscoAlvoInfo> discos = await Task.Run(() => WindowsDeployer.ListarDiscosDisponiveis());
                    CmbDiscoUsb.ItemsSource = discos;
                    if (discos.Count > 0)
                    {
                        CmbDiscoUsb.SelectedIndex = 0;
                        TxtStatusDeploy.Text = $"{discos.Count} disco(s) físico(s) detectado(s) para Linux.";
                    }
                    else
                    {
                        TxtStatusDeploy.Text = "Nenhum HD/SSD externo encontrado.";
                    }
                }
            }
            catch (Exception ex)
            {
                Exception ex2 = ex;
                TxtStatusDeploy.Text = "Erro ao listar unidades: " + ex2.Message;
            }
        }

        private async void BtnEscolherIso_Click(object sender, RoutedEventArgs e)
        {
            bool isWin = RbSistemaWindows.IsChecked == true;
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Imagens ISO (*.iso)|*.iso",
                Title = (isWin ? "Selecione a ISO do Windows" : "Selecione a ISO do Linux")
            };
            if (dlg.ShowDialog() != true)
            {
                return;
            }
            try
            {
                if (!string.IsNullOrEmpty(_isoSelecionada))
                {
                    try
                    {
                        await _deployer.DesmontarIsoAsync(_isoSelecionada);
                    }
                    catch
                    {
                    }
                }
                _isoSelecionada = dlg.FileName;
                TxtCaminhoIso.Text = System.IO.Path.GetFileName(_isoSelecionada);
                if (isWin)
                {
                    TxtStatusDeploy.Text = "Montando ISO do Windows e lendo edições...";
                    (string CaminhoImagem, List<EdicaoIsoInfo> Edicoes) resultado = await _deployer.MontarIsoWindowsEListarEdicoesAsync(_isoSelecionada);
                    (_caminhoWimMontado, _) = resultado;
                    CmbEdicaoIso.ItemsSource = resultado.Edicoes;
                    if (resultado.Edicoes.Count > 0)
                    {
                        CmbEdicaoIso.SelectedIndex = 0;
                    }
                    TxtStatusDeploy.Text = "ISO carregada! Escolha a edição e clique em Instalar.";
                }
                else
                {
                    _caminhoWimMontado = null;
                    TxtStatusDeploy.Text = "ISO Linux pronta! Selecione o disco e clique em Gravar.";
                }
                if (CmbDiscoUsb.Items.Count == 0)
                {
                    BtnAtualizarUsb_Click(null, null);
                }
            }
            catch (Exception ex)
            {
                TxtStatusDeploy.Text = ex.Message;
            }
        }

        private async void BtnIniciarDeploy_Click(object sender, RoutedEventArgs e)
        {
            bool isWin = RbSistemaWindows.IsChecked == true;
            TxtAvisoModalDeploy.Visibility = Visibility.Collapsed;
            TxtAvisoModalDeploy.Text = "";
            if (string.IsNullOrEmpty(_isoSelecionada))
            {
                MostrarAvisoNoModal("Selecione uma imagem ISO antes de continuar.");
                return;
            }
            object selectedItem;
            if (isWin)
            {
                selectedItem = CmbDiscoUsb.SelectedItem;
                if (!(selectedItem is ParticaoAlvoInfo particao))
                {
                    MostrarAvisoNoModal("Selecione a partição de destino antes de continuar.");
                    return;
                }
                selectedItem = CmbEdicaoIso.SelectedItem;
                EdicaoIsoInfo edicaoWin = selectedItem as EdicaoIsoInfo;
                if (edicaoWin == null || string.IsNullOrEmpty(_caminhoWimMontado))
                {
                    MostrarAvisoNoModal("Nenhuma edição carregada. Selecione a ISO novamente (como Admin).");
                }
                else
                {
                    if (!(await MostrarModalDeployAsync("Confirmação de Segurança", $"Apenas a partição {particao} será FORMATADA.\nAs outras partições do HD serão preservadas.\n\nDeseja instalar '{edicaoWin.Nome}' nela?", confirmacao: true, CorAmbar)))
                    {
                        return;
                    }
                    FecharModalFluido(ModalConfigDeploy, EscalaModalConfigDeploy);
                    BtnAbrirModalDeploy.Tag = "INSTALLING";
                    BtnIniciarDeploy.IsEnabled = false;
                    AplicarTemaLiquido(CorCiano, System.Windows.Media.Color.FromRgb(37, 99, 235), System.Windows.Media.Color.FromRgb(124, 58, 237));
                    TxtBadgeCardLiquido.Text = ((ChkUefi.IsChecked == true) ? "UEFI" : "LEGACY");
                    TxtPercentDeploy.Text = "0%";
                    _progressoLiquidoAtual = 0.0;
                    _progressoLiquidoAlvo = 5.0;
                    DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Instalando);
                    Progress<int> progresso = new Progress<int>((int pct) =>
                    {
                        TxtPercentDeploy.Text = $"{pct}%";
                        _progressoLiquidoAlvo = Math.Max(5.0, pct);
                        if (pct >= 100)
                        {
                            AplicarTemaLiquido(CorVerde, System.Windows.Media.Color.FromRgb(22, 163, 74), System.Windows.Media.Color.FromRgb(16, 185, 129));
                        }
                    });
                    bool deployConcluido = false;
                    try
                    {
                        await _deployer.InstalarWindowsNaParticaoAsync(particao.Letra, _caminhoWimMontado, edicaoWin, ChkUefi.IsChecked == true, TxtUsuarioWin.Text.Trim(), PwdSenhaWin.Password, progresso, (string msg) =>
                        {
                            Dispatcher.Invoke(() => TxtStatusDeploy.Text = msg);
                        });
                        deployConcluido = true;
                        DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Concluido, $"Windows ({edicaoWin.Nome}) instalado em {particao.Letra}:\\ • Clique para nova instalação");
                        MostrarToast("Windows instalado", $"{edicaoWin.Nome} pronto na partição {particao.Letra}:\\", TipoToast.Sucesso, 4500);
                        await MostrarModalDeployAsync("Instalação Concluída", $"O {edicaoWin.Nome} foi instalado com sucesso na partição {particao.Letra}:\\ preservando os demais dados do HD.", confirmacao: false, CorVerde, "\ue73e");
                    }
                    catch (Exception ex)
                    {
                        DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Erro, "Falha na instalação do Windows • Clique para tentar novamente");
                        MostrarToast("Falha na instalação", ex.Message, TipoToast.Erro, 4500);
                        await MostrarModalDeployAsync("Falha na Instalação", ex.Message, confirmacao: false, CorVermelho, "\uea39");
                    }
                    finally
                    {
                        try
                        {
                            await _deployer.DesmontarIsoAsync(_isoSelecionada);
                        }
                        catch
                        {
                        }
                        BtnIniciarDeploy.IsEnabled = true;
                        BtnAbrirModalDeploy.Tag = (deployConcluido ? "DONE" : null);
                    }
                }
                return;
            }
            selectedItem = CmbDiscoUsb.SelectedItem;
            if (!(selectedItem is DiscoAlvoInfo disco))
            {
                MostrarAvisoNoModal("Selecione o disco físico externo antes de continuar.");
                return;
            }
            string nomeIso = System.IO.Path.GetFileName(_isoSelecionada);
            if (!(await MostrarModalDeployAsync("Confirmação de Segurança", $"No modo Linux (RAW/DD), TODOS os dados e partições do {disco} serão APAGADOS!\n\nDeseja gravar '{nomeIso}' nele?", confirmacao: true, CorAmbar)))
            {
                return;
            }
            FecharModalFluido(ModalConfigDeploy, EscalaModalConfigDeploy);
            BtnAbrirModalDeploy.Tag = "INSTALLING";
            BtnIniciarDeploy.IsEnabled = false;
            AplicarTemaLiquido(CorAmbar, System.Windows.Media.Color.FromRgb(234, 88, 12), System.Windows.Media.Color.FromRgb(180, 83, 9));
            TxtPercentDeploy.Text = "0%";
            _progressoLiquidoAtual = 0.0;
            _progressoLiquidoAlvo = 5.0;
            DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Instalando);
            Progress<int> progresso2 = new Progress<int>((int pct) =>
            {
                TxtPercentDeploy.Text = $"{pct}%";
                _progressoLiquidoAlvo = Math.Max(5.0, pct);
                if (pct >= 100)
                {
                    AplicarTemaLiquido(CorVerde, System.Windows.Media.Color.FromRgb(22, 163, 74), System.Windows.Media.Color.FromRgb(16, 185, 129));
                }
            });
            bool gravacaoConcluida = false;
            try
            {
                await _deployer.GravarLinuxNoUsbAsync(disco.Numero, _isoSelecionada, progresso2, (string msg) =>
                {
                    Dispatcher.Invoke(() => TxtStatusDeploy.Text = msg);
                });
                gravacaoConcluida = true;
                DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Concluido, $"ISO Linux gravada com sucesso no {disco} • Clique para nova gravação");
                await MostrarModalDeployAsync("Gravação Concluída", "ISO Linux gravada com sucesso! O disco já está pronto para dar boot.", confirmacao: false, CorVerde, "\ue73e");
            }
            catch (Exception ex2)
            {
                DefinirEstadoPalcoDeploy(EstadoOrbDeploy.Erro, "Falha na gravação Linux • Clique para tentar novamente");
                await MostrarModalDeployAsync("Falha na Gravação", ex2.Message, confirmacao: false, CorVermelho, "\uea39");
            }
            finally
            {
                BtnIniciarDeploy.IsEnabled = true;
                BtnAbrirModalDeploy.Tag = (gravacaoConcluida ? "DONE" : null);
            }
            void MostrarAvisoNoModal(string msg)
            {
                TxtStatusDeploy.Text = msg;
                TxtAvisoModalDeploy.Text = msg;
                TxtAvisoModalDeploy.Visibility = Visibility.Visible;
            }
        }

        private Task<bool> ConfirmarRotinaDemoradaAsync(string tituloPt, string tituloEn, string msgPt, string msgEn)
        {
            return MostrarModalDeployAsync(
                _idiomaIngles ? tituloEn : tituloPt,
                _idiomaIngles ? msgEn : msgPt,
                confirmacao: true,
                CorAmbar);
        }

        private async void BtnManutReparo_Click(object sender, RoutedEventArgs e)
        {
            if (BtnManutReparo.Tag as string == "INSTALLING") return;

            bool confirmar = await ConfirmarRotinaDemoradaAsync(
                "Rotina Demorada • Reparar SO",
                "Long Operation • Repair OS",
                "Esta rotina executa DISM /RestoreHealth e SFC /scannow para reparar o repositório WinSxS e arquivos do Windows.\n\n" +
                "• Em SSD costuma levar de 5 a 15 minutos.\n" +
                "• Em HD mecânico (especialmente 500 GB / 1 TB) pode levar de 20 a 45 minutos.\n\n" +
                "Deseja iniciar agora?",
                "This routine runs DISM /RestoreHealth and SFC /scannow to repair the Windows WinSxS store and system files.\n\n" +
                "• On an SSD it usually takes 5–15 minutes.\n" +
                "• On a mechanical HDD (especially 500 GB / 1 TB) it can take 20–45 minutes.\n\n" +
                "Start now?");
            if (!confirmar) return;

            BtnManutReparo.Tag = "INSTALLING";
            string etapaAtual = _idiomaIngles
                ? "Step 1/2: Restoring Windows component store (DISM)..."
                : "Etapa 1/2: Restaurando repositório WinSxS (DISM)...";
            var sw = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (ts, te) =>
            {
                TxtStatusManutencao.Text = _idiomaIngles
                    ? $"{etapaAtual}  •  {sw.Elapsed:mm\\:ss} elapsed (active — please wait)"
                    : $"{etapaAtual}  •  {sw.Elapsed:mm\\:ss} decorrido (ativo — aguarde)";
            };
            TxtStatusManutencao.Text = etapaAtual;
            timer.Start();

            try
            {
                await ExecutarProcessoAsync("dism.exe", "/Online /Cleanup-Image /RestoreHealth", 3600000);
                etapaAtual = _idiomaIngles
                    ? "Step 2/2: Verifying system files (SFC /scannow)..."
                    : "Etapa 2/2: Verificando arquivos do sistema (SFC /scannow)...";
                TxtStatusManutencao.Text = _idiomaIngles
                    ? $"{etapaAtual}  •  {sw.Elapsed:mm\\:ss} elapsed"
                    : $"{etapaAtual}  •  {sw.Elapsed:mm\\:ss} decorrido";
                (int ExitCode, string Output) resSfc = await ExecutarProcessoAsync("sfc.exe", "/scannow", 3600000);
                timer.Stop();
                BtnManutReparo.Tag = "DONE";
                TxtStatusManutencao.Text = resSfc.ExitCode == 0
                    ? (_idiomaIngles ? $"System repair completed successfully ({sw.Elapsed:mm\\:ss})!" : $"Reparação da imagem do sistema concluída com sucesso ({sw.Elapsed:mm\\:ss})!")
                    : (_idiomaIngles ? "Repair finished (run as Administrator if needed)." : "Reparação finalizada (execute como Administrador se necessário).");
                MostrarToast(
                    _idiomaIngles ? "Repair complete" : "Reparação concluída",
                    TxtStatusManutencao.Text,
                    resSfc.ExitCode == 0 ? TipoToast.Sucesso : TipoToast.Aviso);
            }
            finally
            {
                timer.Stop();
            }
        }

        private async void BtnManutDebloat_Click(object sender, RoutedEventArgs e)
        {
            if (BtnManutDebloat.Tag as string == "INSTALLING") return;

            BtnManutDebloat.Tag = "INSTALLING";
            var sw = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            string msgBase = _idiomaIngles
                ? "Removing unnecessary pre-installed apps (bloatware)..."
                : "Removendo aplicativos pré-instalados desnecessários (bloatwares)...";
            timer.Tick += (ts, te) => TxtStatusManutencao.Text = $"{msgBase}  •  {sw.Elapsed:mm\\:ss}";
            TxtStatusManutencao.Text = msgBase;
            timer.Start();

            try
            {
                string[] pacotes = new string[13]
                {
                    "*BingNews*", "*BingWeather*", "*Clipchamp*", "*GetHelp*", "*Getstarted*", "*MicrosoftSolitaireCollection*", "*People*", "*PowerAutomateDesktop*", "*Todos*", "*WindowsFeedbackHub*",
                    "*YourPhone*", "*ZuneMusic*", "*ZuneVideo*"
                };
                string comandoPs = "$apps = @(" + string.Join(",", pacotes.Select((string p) => "'" + p + "'")) + "); foreach ($a in $apps) { Get-AppxPackage -Name $a -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue }";
                await ExecutarProcessoAsync("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + comandoPs + "\"", 180000);
                timer.Stop();
                BtnManutDebloat.Tag = "DONE";
                TxtStatusManutencao.Text = _idiomaIngles
                    ? $"Bloatware removed successfully ({sw.Elapsed:mm\\:ss})!"
                    : $"Bloatwares removidos com sucesso ({sw.Elapsed:mm\\:ss})!";
                MostrarToast(
                    _idiomaIngles ? "Bloatware cleaned" : "Bloatware limpo",
                    TxtStatusManutencao.Text,
                    TipoToast.Sucesso);
            }
            finally
            {
                timer.Stop();
            }
        }

        private async void BtnManutTemp_Click(object sender, RoutedEventArgs e)
        {
            if (BtnManutTemp.Tag as string == "INSTALLING")
            {
                return;
            }
            BtnManutTemp.Tag = "INSTALLING";
            TxtStatusManutencao.Text = "Limpando pastas temporárias (%TEMP% e Windows\\Temp)...";
            long bytesLiberados = 0L;
            int arquivosRemovidos = 0;
            await Task.Run(() =>
            {
                string[] array = new string[2]
                {
                    System.IO.Path.GetTempPath(),
                    "C:\\Windows\\Temp"
                };
                foreach (string path in array)
                {
                    if (Directory.Exists(path))
                    {
                        foreach (string item in Directory.EnumerateFiles(path, "*", OpcoesVarreduraSegura))
                        {
                            try
                            {
                                long length = new FileInfo(item).Length;
                                File.Delete(item);
                                bytesLiberados += length;
                                arquivosRemovidos++;
                            }
                            catch
                            {
                            }
                        }
                        foreach (string item2 in Directory.EnumerateDirectories(path))
                        {
                            try
                            {
                                Directory.Delete(item2, recursive: true);
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            });
            BtnManutTemp.Tag = "DONE";
            TxtStatusManutencao.Text = $"Limpeza concluída! {arquivosRemovidos} arquivo(s) removido(s) ({(double)bytesLiberados / 1048576.0:0.0} MB liberados).";
            MostrarToast("Arquivos temporários limpos", $"{arquivosRemovidos} arquivo(s) removido(s) ({(double)bytesLiberados / 1048576.0:0.0} MB liberados).", TipoToast.Sucesso);
        }

        private void BtnManutAtivador_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BtnManutAtivador.Tag = "INSTALLING";
                TxtStatusManutencao.Text = "Iniciando script via PowerShell...";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoExit -ExecutionPolicy Bypass -Command \"irm https://get.activated.win | iex\"",
                    UseShellExecute = true
                });
                BtnManutAtivador.Tag = "DONE";
                TxtStatusManutencao.Text = "PowerShell iniciado.";
            }
            catch (Exception ex)
            {
                BtnManutAtivador.Tag = null;
                TxtStatusManutencao.Text = "Erro ao iniciar PowerShell: " + ex.Message;
            }
        }

        private void BtnManutSmart_Click(object sender, RoutedEventArgs e)
        {
            ModalSmartDisk.Visibility = Visibility.Visible;
            ModalSmartDisk.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220L)));
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 7.0, TimeSpan.FromMilliseconds(240L))
            {
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            });
            CarregarDiscosSmartAsync();
        }

        private void FecharModalSmart_Click(object sender, RoutedEventArgs e)
        {
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(200L)));
            DoubleAnimation doubleAnimation = new DoubleAnimation(ModalSmartDisk.Opacity, 0.0, TimeSpan.FromMilliseconds(180L));
            doubleAnimation.Completed += (object? s, EventArgs ev) =>
            {
                ModalSmartDisk.Visibility = Visibility.Collapsed;
            };
            ModalSmartDisk.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
        }

        private void BtnAtualizarSmart_Click(object sender, RoutedEventArgs e)
        {
            CarregarDiscosSmartAsync();
        }

        private async Task CarregarDiscosSmartAsync()
        {
            BtnAtualizarSmart.IsEnabled = false;
            TxtSmartSubtitulo.Text = "Lendo discos físicos via IOCTL nativo e SAT pass-through...";
            TxtSmartAvisoErro.Visibility = Visibility.Collapsed;
            ListaAtributosSmart.ItemsSource = null;
            try
            {
                List<DiscoInfo> discos = await Task.Run(() => SmartService.LerTodos());
                CmbDiscoSmart.ItemsSource = discos;
                if (discos.Count == 0)
                {
                    TxtSmartSubtitulo.Text = "Nenhum disco físico encontrado.";
                    LimparCamposSmart("Nenhum disco encontrado. Execute o PRONTO como Administrador para acessar \\\\.\\PhysicalDrive.");
                    return;
                }
                TxtSmartSubtitulo.Text = $"{discos.Count} disco(s) físico(s) detectado(s).";
                CmbDiscoSmart.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                Exception ex2 = ex;
                LimparCamposSmart("Erro ao consultar S.M.A.R.T.: " + ex2.Message);
            }
            finally
            {
                BtnAtualizarSmart.IsEnabled = true;
            }
        }

        private void CmbDiscoSmart_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(CmbDiscoSmart.SelectedItem is DiscoInfo discoInfo))
            {
                return;
            }
            if (discoInfo.Erro != null && discoInfo.Atributos.Count == 0 && string.IsNullOrEmpty(discoInfo.Modelo))
            {
                LimparCamposSmart(discoInfo.Erro);
                TxtSmartSubtitulo.Text = $"PhysicalDrive{discoInfo.Numero} — sem resposta ATA/SAT";
                return;
            }
            TxtSmartSubtitulo.Text = $"PhysicalDrive{discoInfo.Numero} • {discoInfo.Modelo}";
            TxtSmartCapacidade.Text = $"{discoInfo.CapacidadeGB:F1} GB ({discoInfo.TipoMidia})";
            TxtSmartTemp.Text = (discoInfo.Temperatura.HasValue ? $"{discoInfo.Temperatura.Value} °C" : "-- °C");
            int? temperatura = discoInfo.Temperatura;
            if (1 == 0)
            {
            }
            if (!temperatura.HasValue)
            {
                goto IL_01e1;
            }
            int valueOrDefault = temperatura.GetValueOrDefault();
            System.Windows.Media.Color color;
            if (valueOrDefault < 55)
            {
                if (valueOrDefault < 45)
                {
                    goto IL_01e1;
                }
                color = CorAmbar;
            }
            else
            {
                color = CorVermelho;
            }
            goto IL_01ea;
            IL_01e1:
            color = CorCiano;
            goto IL_01ea;
            IL_01ea:
            if (1 == 0)
            {
            }
            System.Windows.Media.Color color2 = color;
            TxtSmartTemp.Foreground = new SolidColorBrush(color2);
            TxtSmartHoras.Text = (discoInfo.HorasLigado.HasValue ? $"{discoInfo.HorasLigado.Value:N0} h" : "----");
            TxtSmartCiclos.Text = (discoInfo.CiclosLigado.HasValue ? $"{discoInfo.CiclosLigado.Value:N0}x" : "----");
            TxtSmartFirmware.Text = "Firmware: " + discoInfo.Firmware;
            TxtSmartSerial.Text = "Serial: " + discoInfo.Serial;
            TxtSmartInterface.Text = "Interface: " + discoInfo.Interface;
            TxtSmartVia.Text = "Lido via: " + discoInfo.Via;
            TxtSmartModo.Text = "Transferência: " + discoInfo.ModoTransferencia;
            TxtSmartPadrao.Text = $"Padrão: {discoInfo.Padrao}  •  Buffer: {discoInfo.BufferKB} KB";
            TxtSmartRecursos.Text = "Recursos: " + (string.IsNullOrWhiteSpace(discoInfo.Recursos) ? "----" : discoInfo.Recursos);
            if (discoInfo.Erro != null)
            {
                TxtSmartSaude.Text = "Desconhecida";
                TxtSmartSaude.Foreground = new SolidColorBrush(CorAmbar);
                DotSmartSaude.Fill = new SolidColorBrush(CorAmbar);
                TxtSmartAvisoErro.Text = discoInfo.Erro;
                TxtSmartAvisoErro.Visibility = Visibility.Visible;
            }
            else
            {
                Saude saude = discoInfo.Saude;
                if (1 == 0)
                {
                }
                (string, System.Windows.Media.Color) tuple = saude switch
                {
                    Saude.Ruim => ("Crítico", CorVermelho), 
                    Saude.Atencao => ("Atenção", CorAmbar), 
                    _ => ("Saudável", CorVerde), 
                };
                if (1 == 0)
                {
                }
                var (text, color3) = tuple;
                TxtSmartSaude.Text = text;
                TxtSmartSaude.Foreground = new SolidColorBrush(color3);
                DotSmartSaude.Fill = new SolidColorBrush(color3);
                TxtSmartAvisoErro.Visibility = Visibility.Collapsed;
            }
            ListaAtributosSmart.ItemsSource = discoInfo.Atributos;
            TxtSmartContagem.Text = $"{discoInfo.Atributos.Count} atributo(s) S.M.A.R.T. lido(s)";
        }

        private void LimparCamposSmart(string aviso)
        {
            TxtSmartSaude.Text = "Indisponível";
            TxtSmartSaude.Foreground = new SolidColorBrush(CorAmbar);
            DotSmartSaude.Fill = new SolidColorBrush(CorAmbar);
            TxtSmartTemp.Text = "-- °C";
            TxtSmartTemp.Foreground = new SolidColorBrush(CorCinzaNo);
            TxtSmartHoras.Text = "----";
            TxtSmartCiclos.Text = "----";
            TxtSmartCapacidade.Text = "--";
            TxtSmartFirmware.Text = "Firmware: --";
            TxtSmartSerial.Text = "Serial: --";
            TxtSmartInterface.Text = "Interface: --";
            TxtSmartVia.Text = "Lido via: --";
            TxtSmartModo.Text = "Transferência: --";
            TxtSmartPadrao.Text = "Padrão: --";
            TxtSmartRecursos.Text = "Recursos: --";
            TxtSmartAvisoErro.Text = aviso;
            TxtSmartAvisoErro.Visibility = Visibility.Visible;
            ListaAtributosSmart.ItemsSource = null;
            TxtSmartContagem.Text = "0 atributo(s)";
        }

        private static string GerarHashSha256(string texto)
        {
            byte[] inArray = SHA256.HashData(Encoding.UTF8.GetBytes(texto.Trim()));
            return Convert.ToHexString(inArray);
        }

        private string _chaveAtivaHash = string.Empty;
        private DispatcherTimer? _timerHeartbeatLicenca;
        private bool _ativandoLicencaOnline = false;

        private bool VerificarLicencaInicial()
        {
            MigrarArquivosLegadosDaPastaExe();
            var estado = LicenseTelemetryService.VerificarLicencaLocal();
            if (estado.Permitido)
            {
                _chaveAtivaHash = estado.KeyHash;
                IniciarMonitoramentoTelemetriaLicenca();
                return true;
            }

            ModalBloqueio.Visibility = Visibility.Visible;
            ModalBloqueio.Opacity = 1.0;
            BlurFundoPrincipal.Radius = 10.0;
            if (estado.RevogadoRemoto && !string.IsNullOrWhiteSpace(estado.MotivoBloqueio))
            {
                TxtErroChave.Text = estado.MotivoBloqueio;
                TxtErroChave.Visibility = Visibility.Visible;
            }
            TxtChaveAcesso.Focus();
            return false;
        }

        private void IniciarMonitoramentoTelemetriaLicenca()
        {
            _timerHeartbeatLicenca?.Stop();
            _timerHeartbeatLicenca = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _timerHeartbeatLicenca.Tick += async (s, e) => await ExecutarCicloHeartbeatLicencaAsync();
            _timerHeartbeatLicenca.Start();
            _ = ExecutarCicloHeartbeatLicencaAsync();
        }

        private async Task ExecutarCicloHeartbeatLicencaAsync()
        {
            if (string.IsNullOrEmpty(_chaveAtivaHash) || _isClosing) return;
            var resp = await LicenseTelemetryService.EnviarHeartbeatAsync(_chaveAtivaHash, VersaoAtual);
            if (!resp.Conectado) return; // Offline: continua liberado sem interromper a bancada!

            if (resp.Bloqueado)
            {
                BloquearSessaoRemotamente(string.IsNullOrWhiteSpace(resp.Motivo)
                    ? "Acesso suspenso pelo administrador."
                    : resp.Motivo);
            }
        }

        private void BloquearSessaoRemotamente(string motivo)
        {
            _timerHeartbeatLicenca?.Stop();
            _chaveAtivaHash = string.Empty;

            TxtErroChave.Text = motivo;
            TxtErroChave.Visibility = Visibility.Visible;
            TxtChaveAcesso.Clear();
            ModalBloqueio.Visibility = Visibility.Visible;
            ModalBloqueio.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)));
            BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 10.0, TimeSpan.FromMilliseconds(240)));
            TxtChaveAcesso.Focus();
        }

        private void TxtChaveAcesso_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Return)
            {
                BtnDesbloquear_Click(sender, new RoutedEventArgs());
            }
        }

        private async void BtnDesbloquear_Click(object sender, RoutedEventArgs e)
        {
            if (_ativandoLicencaOnline) return;
            string text = TxtChaveAcesso.Password.Trim();
            if (string.IsNullOrEmpty(text))
            {
                TxtErroChave.Text = _idiomaIngles ? "Enter your access key." : "Informe a chave de acesso.";
                TxtErroChave.Visibility = Visibility.Visible;
                return;
            }

            _ativandoLicencaOnline = true;
            TxtErroChave.Text = _idiomaIngles ? "Validating key..." : "Validando chave de acesso...";
            TxtErroChave.Visibility = Visibility.Visible;

            try
            {
                var resp = await LicenseTelemetryService.AtivarOnlineAsync(text, VersaoAtual);
                if (!resp.Conectado)
                {
                    TxtErroChave.Text = _idiomaIngles
                        ? "No internet connection. Connect once to activate this PC."
                        : "Sem conexão com o servidor. Conecte-se à internet para ativar este PC pela primeira vez.";
                    TxtErroChave.Visibility = Visibility.Visible;
                    return;
                }

                if (resp.Bloqueado)
                {
                    TxtErroChave.Text = string.IsNullOrWhiteSpace(resp.Motivo)
                        ? (_idiomaIngles ? "Access suspended by administrator." : "Acesso suspenso pelo administrador.")
                        : resp.Motivo;
                    TxtErroChave.Visibility = Visibility.Visible;
                    TxtChaveAcesso.Clear();
                    TxtChaveAcesso.Focus();
                    return;
                }

                if (!resp.Permitido)
                {
                    TxtErroChave.Text = string.IsNullOrWhiteSpace(resp.Motivo)
                        ? (_idiomaIngles ? "Invalid access key." : "Chave de acesso inválida.")
                        : resp.Motivo;
                    TxtErroChave.Visibility = Visibility.Visible;
                    TxtChaveAcesso.Clear();
                    TxtChaveAcesso.Focus();
                    return;
                }

                _chaveAtivaHash = LicenseTelemetryService.GerarHashSha256(text);
                IniciarMonitoramentoTelemetriaLicenca();

                TxtErroChave.Visibility = Visibility.Collapsed;
                BlurFundoPrincipal.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurFundoPrincipal.Radius, 0.0, TimeSpan.FromMilliseconds(240L)));
                DoubleAnimation doubleAnimation = new DoubleAnimation(ModalBloqueio.Opacity, 0.0, TimeSpan.FromMilliseconds(220L));
                doubleAnimation.Completed += (object? s, EventArgs ev) =>
                {
                    ModalBloqueio.Visibility = Visibility.Collapsed;
                    VerificarNotasAtualizacaoInicial();
                };
                ModalBloqueio.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
            }
            finally
            {
                _ativandoLicencaOnline = false;
            }
        }

        #endregion
    }
}
