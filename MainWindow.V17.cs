using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using IoPath = System.IO.Path;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace program1_0
{
    public partial class MainWindow
    {
        // =========================================================================
        // 1. HELPER DE MODAL FLUIDO COM BLUR (AUTOSSUFICIENTE PARA A V1.7/V1.8)
        // =========================================================================
        private void AbrirModalV17(Grid modal, ScaleTransform escala)
        {
            modal.Visibility = Visibility.Visible;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(220);

            modal.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, dur) { EasingFunction = ease });
            BlurFundoPrincipal.BeginAnimation(System.Windows.Media.Effects.BlurEffect.RadiusProperty, new DoubleAnimation(8, dur) { EasingFunction = ease });
        }

        private void FecharModalV17(Grid modal, ScaleTransform escala)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var dur = TimeSpan.FromMilliseconds(180);

            var animOp = new DoubleAnimation(0, dur) { EasingFunction = ease };
            animOp.Completed += (s, e) => modal.Visibility = Visibility.Collapsed;

            modal.BeginAnimation(OpacityProperty, animOp);
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, dur) { EasingFunction = ease });
            BlurFundoPrincipal.BeginAnimation(System.Windows.Media.Effects.BlurEffect.RadiusProperty, new DoubleAnimation(0, dur) { EasingFunction = ease });
        }

        // =========================================================================
        // 2. TELEMETRIA CONDICIONAL DE VRAM (DXGI NATIVO • SEM LIMITE DE 4 GB)
        // =========================================================================
        private IDXGIAdapter3? _gpuDedicadaDxgi;
        private ulong _vramTotalBytes;
        private string _nomeGpuDedicada = string.Empty;
        private DispatcherTimer? _timerVram;

        public void IniciarMonitoramentoVramCondicional()
        {
            try
            {
                if (!DetectarGpuDedicadaDxgi())
                {
                    PainelRingVram.Visibility = Visibility.Collapsed;
                    return;
                }

                PainelRingVram.Visibility = Visibility.Visible;
                PainelRingVram.ToolTip = $"VRAM Dedicada • {_nomeGpuDedicada}";
                AtualizarLeituraVram();

                _timerVram?.Stop();
                _timerVram = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                _timerVram.Tick += (s, e) =>
                {
                    if (PainelPerformances.Visibility == Visibility.Visible)
                        AtualizarLeituraVram();
                };
                _timerVram.Start();
            }
            catch
            {
                PainelRingVram.Visibility = Visibility.Collapsed;
            }
        }

        public void EncerrarMonitoramentoVram()
        {
            _timerVram?.Stop();
            if (_gpuDedicadaDxgi != null)
            {
                try { Marshal.ReleaseComObject(_gpuDedicadaDxgi); } catch { }
                _gpuDedicadaDxgi = null;
            }
        }

        private bool DetectarGpuDedicadaDxgi()
        {
            Guid factoryGuid = typeof(IDXGIFactory1).GUID;
            if (CreateDXGIFactory1(ref factoryGuid, out IntPtr factoryPtr) != 0 || factoryPtr == IntPtr.Zero)
                return false;

            IDXGIFactory1? factory = null;
            try
            {
                factory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(factoryPtr);
                Marshal.Release(factoryPtr);

                IDXGIAdapter3? melhorAdapter = null;
                ulong maiorVram = 0;
                string melhorNome = string.Empty;

                for (uint i = 0; factory.EnumAdapters1(i, out IDXGIAdapter1 adapter) == 0; i++)
                {
                    try
                    {
                        adapter.GetDesc1(out DXGI_ADAPTER_DESC1 desc);

                        // Ignora adaptadores de software (Microsoft Basic Render / VM)
                        bool isSoftware = (desc.Flags & 2) != 0;
                        ulong vramBytes = desc.DedicatedVideoMemory.ToUInt64();
                        string nome = (desc.Description ?? string.Empty).Trim();

                        if (!isSoftware && EhGpuOffboard(desc.VendorId, nome, vramBytes) && vramBytes > maiorVram)
                        {
                            if (adapter is IDXGIAdapter3 adapter3)
                            {
                                if (melhorAdapter != null)
                                    Marshal.ReleaseComObject(melhorAdapter);

                                melhorAdapter = adapter3;
                                maiorVram = vramBytes;
                                melhorNome = nome;
                                adapter = null!; // preserva referência
                            }
                        }
                    }
                    finally
                    {
                        if (adapter != null)
                            Marshal.ReleaseComObject(adapter);
                    }
                }

                if (melhorAdapter != null && maiorVram > 0)
                {
                    _gpuDedicadaDxgi = melhorAdapter;
                    _vramTotalBytes = maiorVram;
                    _nomeGpuDedicada = melhorNome;
                    return true;
                }
            }
            catch { }
            finally
            {
                if (factory != null)
                    Marshal.ReleaseComObject(factory);
            }

            return false;
        }

        private static bool EhGpuOffboard(uint vendorId, string nome, ulong vramBytes)
        {
            const ulong UmaGiga = 1024UL * 1024UL * 1024UL;
            const ulong MeiaGiga = 512UL * 1024UL * 1024UL;

            // NVIDIA (0x10DE): sempre dedicada
            if (vendorId == 0x10DE)
                return vramBytes >= MeiaGiga;

            // Intel (0x8086): apenas placas dedicadas Arc (ignora UHD / Iris integradas)
            if (vendorId == 0x8086)
                return nome.Contains("Arc", StringComparison.OrdinalIgnoreCase) && vramBytes >= 2 * UmaGiga;

            // AMD (0x1002): diferencia Radeon dedicada de APU (Vega / "Radeon(TM) Graphics")
            if (vendorId == 0x1002)
            {
                bool pareceApu = nome.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase)
                                 || nome.Contains("Vega", StringComparison.OrdinalIgnoreCase)
                                 || nome.Contains("780M", StringComparison.OrdinalIgnoreCase)
                                 || nome.Contains("680M", StringComparison.OrdinalIgnoreCase);

                if (pareceApu && vramBytes <= 2 * UmaGiga + MeiaGiga)
                    return false;

                return vramBytes >= UmaGiga;
            }

            return false;
        }

        private void AtualizarLeituraVram()
        {
            if (_gpuDedicadaDxgi == null || _vramTotalBytes == 0)
                return;

            try
            {
                int hr = _gpuDedicadaDxgi.QueryVideoMemoryInfo(0, 0, out DXGI_QUERY_VIDEO_MEMORY_INFO info);
                if (hr != 0)
                    return;

                ulong usada = Math.Min(info.CurrentUsage, _vramTotalBytes);
                double perc = (double)usada / _vramTotalBytes * 100.0;
                double usadaGb = usada / (1024.0 * 1024.0 * 1024.0);
                double totalGb = _vramTotalBytes / (1024.0 * 1024.0 * 1024.0);

                TxtVramPerc.Text = $"{Math.Round(perc):0}%";
                TxtVramMetrica.Text = $"{usadaGb.ToString("0.0", CultureInfo.InvariantCulture)}/{Math.Round(totalGb):0} GB";
                DesenharArcoVram(perc);
            }
            catch { }
        }

        private void DesenharArcoVram(double percentual)
        {
            double clamped = Math.Max(0, Math.Min(99.9, percentual));
            if (clamped < 0.5)
            {
                PathVramArco.Data = null;
                return;
            }

            const double cx = 44.0, cy = 44.0, r = 42.5;
            double angRad = (clamped / 100.0) * 2.0 * Math.PI - (Math.PI / 2.0);
            double x = cx + r * Math.Cos(angRad);
            double y = cy + r * Math.Sin(angRad);

            var fig = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false };
            fig.Segments.Add(new ArcSegment
            {
                Point = new Point(x, y),
                Size = new Size(r, r),
                IsLargeArc = clamped > 50.0,
                SweepDirection = SweepDirection.Clockwise
            });

            PathVramArco.Data = new PathGeometry(new[] { fig });
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_QUERY_VIDEO_MEMORY_INFO
        {
            public ulong Budget;
            public ulong CurrentUsage;
            public ulong AvailableForReservation;
            public ulong CurrentReservation;
        }

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1
        {
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            int GetParent(ref Guid riid, out IntPtr parent);
            int EnumAdapters(uint adapter, out IntPtr ppAdapter);
            int MakeWindowAssociation(IntPtr windowHandle, uint flags);
            int GetWindowAssociation(out IntPtr windowHandle);
            int CreateSwapChain(IntPtr device, IntPtr desc, out IntPtr swapChain);
            int CreateSoftwareAdapter(IntPtr module, out IntPtr adapter);
            [PreserveSig]
            int EnumAdapters1(uint adapter, out IDXGIAdapter1 ppAdapter);
            [PreserveSig]
            bool IsCurrent();
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1
        {
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            int GetParent(ref Guid riid, out IntPtr parent);
            int EnumOutputs(uint output, out IntPtr ppOutput);
            int GetDesc(IntPtr desc);
            int CheckInterfaceSupport(ref Guid interfaceName, out long umdVersion);
            [PreserveSig]
            int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
        }

        [ComImport, Guid("645967A4-1392-4310-A798-8053CE3E93FD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter3
        {
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            int GetParent(ref Guid riid, out IntPtr parent);
            int EnumOutputs(uint output, out IntPtr ppOutput);
            int GetDesc(IntPtr desc);
            int CheckInterfaceSupport(ref Guid interfaceName, out long umdVersion);
            int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
            int GetDesc2(IntPtr desc);
            int RegisterHardwareContentProtectionTeardownStatusEvent(IntPtr hEvent, out uint cookie);
            void UnregisterHardwareContentProtectionTeardownStatus(uint cookie);
            [PreserveSig]
            int QueryVideoMemoryInfo(uint nodeIndex, int memorySegmentGroup, out DXGI_QUERY_VIDEO_MEMORY_INFO videoMemoryInfo);
        }

        // =========================================================================
        // 3. MODO TURBO REAL (ENERGIA, INTERFACE, DISCO 100%, CPU E REVERSAO)
        // =========================================================================
        private bool _turboExecutando;

        private void BtnAbrirModalTurbo_Click(object sender, RoutedEventArgs e)
        {
            TxtStatusModalTurbo.Text = "Pronto para otimizar.";
            TxtStatusModalTurbo.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8"));
            BarraProgressoTurbo.Visibility = Visibility.Collapsed;
            BarraProgressoTurbo.Value = 0;
            AbrirModalV17(ModalTurbo, EscalaModalTurbo);
        }

        private void FecharModalTurbo_Click(object sender, RoutedEventArgs e)
        {
            if (_turboExecutando) return;
            FecharModalV17(ModalTurbo, EscalaModalTurbo);
        }

        private void PerfilTurbo_Click(object sender, RoutedEventArgs e)
        {
            if (RbTurboExtremo.IsChecked == true)
            {
                TxtResumoModoTurbo.Text = "Voltado para máquinas antigas ou fracas: remove todos os efeitos visuais pesados (mantendo apenas ClearType nas fontes), prioriza ao máximo a CPU em primeiro plano e corta tarefas de fundo.";
            }
            else
            {
                TxtResumoModoTurbo.Text = "Ideal para entrega ao cliente: mantém fontes nítidas (ClearType) e miniaturas de fotos, desbloqueia o plano Desempenho Máximo, zera o atraso de menus, corta telemetria/apps fantasmas e cria ponto de restauração.";
            }
        }

        private async void BtnAplicarTurbo_Click(object sender, RoutedEventArgs e)
        {
            if (_turboExecutando) return;
            _turboExecutando = true;
            bool extremo = RbTurboExtremo.IsChecked == true;

            BtnAplicarTurbo.IsEnabled = false;
            BtnRestaurarPadraoTurbo.IsEnabled = false;
            BtnManutTurbo.Tag = "INSTALLING";
            BarraProgressoTurbo.Visibility = Visibility.Visible;
            BarraProgressoTurbo.Value = 5;

            try
            {
                await ExecutarEtapaTurboAsync("1/6 • Criando ponto de restauração de segurança...", 15, () =>
                {
                    ExecutarComandoOculto("powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -Command \"Try { Checkpoint-Computer -Description 'PRONTO Modo Turbo' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction SilentlyContinue } Catch {}\"",
                        15000);
                });

                bool ehNotebook = SistemaPossuiBateria();
                await ExecutarEtapaTurboAsync(
                    ehNotebook ? "2/6 • Notebook detectado: ajustando plano de energia inteligente..." : "2/6 • Desbloqueando plano Desempenho Máximo (Ultimate Performance)...",
                    35,
                    () => AplicarPlanoEnergiaTurbo(ehNotebook));

                await ExecutarEtapaTurboAsync("3/6 • Ajustando interface para resposta instantânea...", 55, () =>
                {
                    AplicarInterfaceInstantanea(extremo);
                });

                await ExecutarEtapaTurboAsync("4/6 • Desativando telemetria pesada, Xbox DVR e apps em segundo plano...", 75, () =>
                {
                    AplicarCorteSegundoPlano();
                });

                bool discoHdd = false;
                await ExecutarEtapaTurboAsync("5/6 • Verificando tipo de disco (SSD/HD) e otimizando SysMain...", 90, () =>
                {
                    discoHdd = DiscoPrincipalEhHdMecanico();
                    if (discoHdd)
                    {
                        ExecutarComandoOculto("sc.exe", "stop SysMain", 6000);
                        ExecutarComandoOculto("sc.exe", "config SysMain start= disabled", 6000);
                    }
                });

                await ExecutarEtapaTurboAsync("6/6 • Priorizando agendador de CPU para primeiro plano...", 100, () =>
                {
                    using var key = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl");
                    key?.SetValue("Win32PrioritySeparation", extremo ? 40 : 38, RegistryValueKind.DWord);
                    NotificarAlteracaoVisualWindows();
                });

                string detalheDisco = discoHdd ? "HD mecânico (SysMain desligado)" : "SSD/NVMe preservado";
                string detalheEnergia = ehNotebook ? "Notebook" : "Desktop";
                TxtStatusModalTurbo.Text = $"Modo Turbo {(extremo ? "Extremo" : "Seguro")} ativado ({detalheEnergia} • {detalheDisco}).";
                TxtStatusModalTurbo.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
                TxtStatusManutencao.Text = "Modo Turbo aplicado com sucesso.";
                BtnManutTurbo.Tag = "DONE";
                MostrarToast("Modo Turbo ativado", $"Perfil {(extremo ? "Extremo" : "Seguro")} aplicado ({detalheEnergia}).", TipoToast.Sucesso);
            }
            catch (Exception ex)
            {
                TxtStatusModalTurbo.Text = $"Falha ao aplicar Modo Turbo: {ex.Message}";
                TxtStatusModalTurbo.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
                BtnManutTurbo.Tag = null;
            }
            finally
            {
                BtnAplicarTurbo.IsEnabled = true;
                BtnRestaurarPadraoTurbo.IsEnabled = true;
                _turboExecutando = false;
            }
        }

        private async void BtnRestaurarPadraoTurbo_Click(object sender, RoutedEventArgs e)
        {
            if (_turboExecutando) return;
            _turboExecutando = true;

            BtnAplicarTurbo.IsEnabled = false;
            BtnRestaurarPadraoTurbo.IsEnabled = false;
            BarraProgressoTurbo.Visibility = Visibility.Visible;
            BarraProgressoTurbo.Value = 20;

            try
            {
                await ExecutarEtapaTurboAsync("Restaurando plano de energia Equilibrado...", 40, () =>
                {
                    ExecutarComandoOculto("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", 6000);
                });

                await ExecutarEtapaTurboAsync("Restaurando efeitos visuais, transparência e prioridade padrão...", 75, () =>
                {
                    using (var desk = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
                    {
                        desk?.SetValue("MenuShowDelay", "400", RegistryValueKind.String);
                        desk?.SetValue("AutoEndTasks", "0", RegistryValueKind.String);
                    }
                    using (var met = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop\WindowMetrics"))
                        met?.SetValue("MinAnimate", "1", RegistryValueKind.String);

                    using (var pers = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                        pers?.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);

                    using (var fx = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects"))
                        fx?.SetValue("VisualFXSetting", 0, RegistryValueKind.DWord);

                    using (var bg = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications"))
                        bg?.SetValue("GlobalUserDisabled", 0, RegistryValueKind.DWord);

                    using (var prio = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\PriorityControl"))
                        prio?.SetValue("Win32PrioritySeparation", 2, RegistryValueKind.DWord);
                });

                await ExecutarEtapaTurboAsync("Reativando serviços padrão do Windows...", 100, () =>
                {
                    ExecutarComandoOculto("sc.exe", "config SysMain start= auto", 6000);
                    ExecutarComandoOculto("sc.exe", "start SysMain", 6000);
                    ExecutarComandoOculto("sc.exe", "config DiagTrack start= auto", 6000);
                    NotificarAlteracaoVisualWindows();
                });

                TxtStatusModalTurbo.Text = "Configurações originais do Windows restauradas.";
                TxtStatusModalTurbo.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#22C55E"));
                TxtStatusManutencao.Text = "Padrão do Windows restaurado.";
                BtnManutTurbo.Tag = null;
            }
            catch (Exception ex)
            {
                TxtStatusModalTurbo.Text = $"Erro ao restaurar padrão: {ex.Message}";
                TxtStatusModalTurbo.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
            }
            finally
            {
                BtnAplicarTurbo.IsEnabled = true;
                BtnRestaurarPadraoTurbo.IsEnabled = true;
                _turboExecutando = false;
            }
        }

        private async Task ExecutarEtapaTurboAsync(string mensagem, double progresso, Action acao)
        {
            TxtStatusModalTurbo.Text = mensagem;
            BarraProgressoTurbo.Value = progresso;
            await Task.Run(acao);
            await Task.Delay(180);
        }

        private static void AplicarPlanoEnergiaTurbo(bool ehNotebook)
        {
            if (ehNotebook)
            {
                ExecutarComandoOculto("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 6000);
                ExecutarComandoOculto("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 100", 5000);
                ExecutarComandoOculto("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMIN 5", 5000);
                ExecutarComandoOculto("powercfg.exe", "/setactive SCHEME_CURRENT", 5000);
                return;
            }

            string saida = ExecutarComandoOculto("powercfg.exe", "-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", 6000);
            var match = Regex.Match(saida, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            if (match.Success)
                ExecutarComandoOculto("powercfg.exe", $"/setactive {match.Groups[1].Value}", 6000);
            else
                ExecutarComandoOculto("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 6000);
        }

        private static void AplicarInterfaceInstantanea(bool extremo)
        {
            using (var desk = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
            {
                desk?.SetValue("MenuShowDelay", "0", RegistryValueKind.String);
                desk?.SetValue("AutoEndTasks", "1", RegistryValueKind.String);
                desk?.SetValue("WaitToKillAppTimeout", "2000", RegistryValueKind.String);
                desk?.SetValue("HungAppTimeout", "1000", RegistryValueKind.String);
                desk?.SetValue("FontSmoothing", "2", RegistryValueKind.String);
            }

            using (var met = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop\WindowMetrics"))
                met?.SetValue("MinAnimate", "0", RegistryValueKind.String);

            using (var pers = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                pers?.SetValue("EnableTransparency", 0, RegistryValueKind.DWord);

            using (var fx = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects"))
                fx?.SetValue("VisualFXSetting", extremo ? 2 : 3, RegistryValueKind.DWord);

            using (var adv = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            {
                adv?.SetValue("TaskbarAnimations", 0, RegistryValueKind.DWord);
                adv?.SetValue("IconsOnly", extremo ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        private static void AplicarCorteSegundoPlano()
        {
            ExecutarComandoOculto("sc.exe", "stop DiagTrack", 5000);
            ExecutarComandoOculto("sc.exe", "config DiagTrack start= disabled", 5000);

            using (var bg = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications"))
                bg?.SetValue("GlobalUserDisabled", 1, RegistryValueKind.DWord);

            using (var gcs = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore"))
                gcs?.SetValue("GameDVR_Enabled", 0, RegistryValueKind.DWord);

            using (var gdvr = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR"))
                gdvr?.SetValue("AppCaptureEnabled", 0, RegistryValueKind.DWord);

            using (var cdm = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"))
            {
                cdm?.SetValue("SubscribedContent-338389Enabled", 0, RegistryValueKind.DWord);
                cdm?.SetValue("SilentInstalledAppsEnabled", 0, RegistryValueKind.DWord);
                cdm?.SetValue("SystemPaneSuggestionsEnabled", 0, RegistryValueKind.DWord);
            }

            try
            {
                using var edge = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\Edge");
                edge?.SetValue("StartupBoostEnabled", 0, RegistryValueKind.DWord);
                edge?.SetValue("BackgroundModeEnabled", 0, RegistryValueKind.DWord);
            }
            catch { }
        }

        private static bool DiscoPrincipalEhHdMecanico()
        {
            string saida = ExecutarComandoOculto("powershell.exe",
                "-NoProfile -Command \"Try { $n = (Get-Partition -DriveLetter C).DiskNumber; (Get-PhysicalDisk | Where-Object DeviceId -eq $n).MediaType } Catch { '' }\"",
                6000);
            return saida.Contains("HDD", StringComparison.OrdinalIgnoreCase);
        }

        private static string ExecutarComandoOculto(string arquivo, string argumentos, int timeoutMs)
        {
            try
            {
                using var p = new Process();
                p.StartInfo = new ProcessStartInfo
                {
                    FileName = arquivo,
                    Arguments = argumentos,
                    WorkingDirectory = System.IO.Path.GetTempPath(),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                p.Start();
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit(timeoutMs);
                return stdout;
            }
            catch
            {
                return string.Empty;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);

        private static bool SistemaPossuiBateria()
        {
            if (!GetSystemPowerStatus(out SYSTEM_POWER_STATUS status))
                return false;
            return status.BatteryFlag != 128 && status.BatteryFlag != 255;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        private static void NotificarAlteracaoVisualWindows()
        {
            try
            {
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, UIntPtr.Zero, "ImmersiveColorSet", 2, 1000, out _);
            }
            catch { }
        }

        // =========================================================================
        // 4. BACKUP v1.7/v1.8: TELEMETRIA DE ESPACO + MODAL DE SENHA + AES-256
        // =========================================================================
        private TaskCompletionSource<string?>? _tcsSenhaBackup;
        private bool _modoCriacaoSenhaBackup;

        private void CmbDestinoBackup_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            AtualizarEspacoLivreDestinoBackup();
        }

        private void ChkCompactarZip_Click(object sender, RoutedEventArgs e)
        {
            if (ChkCompactarZip.IsChecked == true)
                ChkProtegerSenhaBackup.IsChecked = false;
        }

        private void ChkProtegerSenhaBackup_Click(object sender, RoutedEventArgs e)
        {
            if (ChkProtegerSenhaBackup.IsChecked == true)
                ChkCompactarZip.IsChecked = false;
        }

        public void AtualizarEspacoLivreDestinoBackup(long bytesEstimados = -1)
        {
            try
            {
                string? selecionado = CmbDestinoBackup.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(selecionado))
                {
                    TxtEspacoLivreDestino.Text = "Livre: --";
                    BarraEspacoBackup.Value = 0;
                    return;
                }

                var matchDrive = Regex.Match(selecionado, @"([A-Za-z]:\\?)");
                if (!matchDrive.Success)
                {
                    TxtEspacoLivreDestino.Text = "Livre: --";
                    return;
                }

                string raiz = matchDrive.Groups[1].Value.Substring(0, 2) + "\\";
                var drive = new DriveInfo(raiz);
                if (!drive.IsReady) return;

                double livreGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                double totalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                double usadoPerc = totalGb > 0 ? ((totalGb - livreGb) / totalGb) * 100.0 : 0;

                TxtEspacoLivreDestino.Text = $"Livre: {livreGb.ToString("0.0", CultureInfo.InvariantCulture)} GB";
                BarraEspacoBackup.Value = Math.Min(100, Math.Max(0, usadoPerc));

                if (bytesEstimados > 0 && bytesEstimados > drive.AvailableFreeSpace)
                {
                    TxtEspacoLivreDestino.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
                    BarraEspacoBackup.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
                }
                else
                {
                    TxtEspacoLivreDestino.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8"));
                    BarraEspacoBackup.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8"));
                }
            }
            catch
            {
                TxtEspacoLivreDestino.Text = "Livre: --";
            }
        }

        public Task<string?> SolicitarSenhaBackupAsync(bool modoCriacao)
        {
            _modoCriacaoSenhaBackup = modoCriacao;
            _tcsSenhaBackup = new TaskCompletionSource<string?>();

            PwdBackupSenha1.Password = string.Empty;
            PwdBackupSenha2.Password = string.Empty;
            TxtErroSenhaBackup.Visibility = Visibility.Collapsed;
            TxtErroSenhaBackup.Text = string.Empty;

            if (modoCriacao)
            {
                TxtTituloModalSenhaBackup.Text = "Proteger Backup com Senha";
                TxtSubtituloModalSenhaBackup.Text = "Criptografia AES-256 nativa (.pronto). Guarde esta senha.";
                PainelConfirmarSenhaBackup.Visibility = Visibility.Visible;
                BtnConfirmarSenhaBackup.Content = "Criptografar";
            }
            else
            {
                TxtTituloModalSenhaBackup.Text = "Backup Protegido (.pronto)";
                TxtSubtituloModalSenhaBackup.Text = "Digite a senha definida na criação deste backup.";
                PainelConfirmarSenhaBackup.Visibility = Visibility.Collapsed;
                BtnConfirmarSenhaBackup.Content = "Desbloquear";
            }

            AbrirModalV17(ModalSenhaBackup, EscalaModalSenhaBackup);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => PwdBackupSenha1.Focus()));

            return _tcsSenhaBackup.Task;
        }

        private void PwdBackupSenha_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                BtnConfirmarSenhaBackup_Click(sender, e);
            else if (e.Key == Key.Escape)
                FecharModalSenhaBackup_Click(sender, e);
        }

        private void BtnConfirmarSenhaBackup_Click(object sender, RoutedEventArgs e)
        {
            string s1 = PwdBackupSenha1.Password;
            string s2 = PwdBackupSenha2.Password;

            if (string.IsNullOrEmpty(s1))
            {
                TxtErroSenhaBackup.Text = "Informe uma senha para continuar.";
                TxtErroSenhaBackup.Visibility = Visibility.Visible;
                return;
            }

            if (_modoCriacaoSenhaBackup)
            {
                if (s1.Length < 4)
                {
                    TxtErroSenhaBackup.Text = "Use uma senha com pelo menos 4 caracteres.";
                    TxtErroSenhaBackup.Visibility = Visibility.Visible;
                    return;
                }
                if (s1 != s2)
                {
                    TxtErroSenhaBackup.Text = "As senhas digitadas não conferem.";
                    TxtErroSenhaBackup.Visibility = Visibility.Visible;
                    return;
                }
            }

            FecharModalV17(ModalSenhaBackup, EscalaModalSenhaBackup);
            _tcsSenhaBackup?.TrySetResult(s1);
        }

        private void FecharModalSenhaBackup_Click(object sender, RoutedEventArgs e)
        {
            FecharModalV17(ModalSenhaBackup, EscalaModalSenhaBackup);
            _tcsSenhaBackup?.TrySetResult(null);
        }

        // MOTOR CRIPTOGRAFICO NATIVO AES-256-CBC + HMAC-SHA256 (FORMATO .PRONTO)
        private static readonly byte[] MagicPronto = Encoding.ASCII.GetBytes("PRNT1");

        private static (byte[] ChaveAes, byte[] ChaveHmac) DerivarChavesPronto(string senha, byte[] salt)
        {
            byte[] material = Rfc2898DeriveBytes.Pbkdf2(senha, salt, 100_000, HashAlgorithmName.SHA256, 64);
            byte[] chaveAes = material[..32];
            byte[] chaveHmac = material[32..64];
            return (chaveAes, chaveHmac);
        }

        public static Task CriptografarZipParaProntoAsync(string caminhoZipOrigem, string caminhoProntoDestino, string senha, IProgress<int>? progresso = null)
        {
            return Task.Run(() =>
            {
                byte[] salt = RandomNumberGenerator.GetBytes(16);
                byte[] iv = RandomNumberGenerator.GetBytes(16);

                var (chaveAes, chaveHmac) = DerivarChavesPronto(senha, salt);

                string tempCifrado = caminhoProntoDestino + ".tmp";
                try
                {
                    using (var aes = Aes.Create())
                    {
                        aes.KeySize = 256;
                        aes.Mode = CipherMode.CBC;
                        aes.Padding = PaddingMode.PKCS7;
                        aes.Key = chaveAes;
                        aes.IV = iv;

                        using var fsIn = new FileStream(caminhoZipOrigem, FileMode.Open, FileAccess.Read, FileShare.Read);
                        using var fsOut = new FileStream(tempCifrado, FileMode.Create, FileAccess.Write, FileShare.None);

                        // Cabeçalho: PRNT1 (5) + Salt (16) + IV (16)
                        fsOut.Write(MagicPronto, 0, MagicPronto.Length);
                        fsOut.Write(salt, 0, salt.Length);
                        fsOut.Write(iv, 0, iv.Length);

                        using (var cs = new CryptoStream(fsOut, aes.CreateEncryptor(), CryptoStreamMode.Write, leaveOpen: true))
                        {
                            byte[] buffer = new byte[1024 * 256];
                            long total = Math.Max(1, fsIn.Length);
                            long lidoTotal = 0;
                            int lido;
                            while ((lido = fsIn.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                cs.Write(buffer, 0, lido);
                                lidoTotal += lido;
                                progresso?.Report((int)(lidoTotal * 90 / total));
                            }
                            cs.FlushFinalBlock();
                        }
                    }

                    byte[] tag;
                    using (var fsCheck = new FileStream(tempCifrado, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var hmac = new HMACSHA256(chaveHmac))
                        tag = hmac.ComputeHash(fsCheck);

                    using (var fsAppend = new FileStream(tempCifrado, FileMode.Append, FileAccess.Write, FileShare.None))
                        fsAppend.Write(tag, 0, tag.Length);

                    if (File.Exists(caminhoProntoDestino))
                        File.Delete(caminhoProntoDestino);
                    File.Move(tempCifrado, caminhoProntoDestino);
                    progresso?.Report(100);
                }
                catch
                {
                    try { if (File.Exists(tempCifrado)) File.Delete(tempCifrado); } catch { }
                    throw;
                }
            });
        }

        public static Task DescriptografarProntoParaZipAsync(string caminhoProntoOrigem, string caminhoZipDestino, string senha, IProgress<int>? progresso = null)
        {
            return Task.Run(() =>
            {
                const int HeaderLen = 5 + 16 + 16;
                const int HmacLen = 32;

                var info = new FileInfo(caminhoProntoOrigem);
                if (!info.Exists || info.Length <= HeaderLen + HmacLen)
                    throw new InvalidDataException("Arquivo .pronto inválido ou corrompido.");

                long tamanhoDados = info.Length - HmacLen;
                byte[] magic = new byte[5];
                byte[] salt = new byte[16];
                byte[] iv = new byte[16];
                byte[] tagArmazenada = new byte[HmacLen];

                using (var fs = new FileStream(caminhoProntoOrigem, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    fs.ReadExactly(magic, 0, 5);
                    if (!magic.SequenceEqual(MagicPronto))
                        throw new InvalidDataException("Formato de arquivo .pronto não reconhecido.");

                    fs.ReadExactly(salt, 0, 16);
                    fs.ReadExactly(iv, 0, 16);

                    fs.Seek(tamanhoDados, SeekOrigin.Begin);
                    fs.ReadExactly(tagArmazenada, 0, HmacLen);
                }

                var (chaveAes, chaveHmac) = DerivarChavesPronto(senha, salt);

                byte[] tagCalculada;
                using (var fs = new FileStream(caminhoProntoOrigem, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var hmac = new HMACSHA256(chaveHmac))
                {
                    byte[] buffer = new byte[1024 * 256];
                    long restante = tamanhoDados;
                    while (restante > 0)
                    {
                        int ler = (int)Math.Min(buffer.Length, restante);
                        int lido = fs.Read(buffer, 0, ler);
                        if (lido <= 0) break;
                        hmac.TransformBlock(buffer, 0, lido, null, 0);
                        restante -= lido;
                    }
                    hmac.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    tagCalculada = hmac.Hash!;
                }

                if (!CryptographicOperations.FixedTimeEquals(tagArmazenada, tagCalculada))
                    throw new CryptographicException("Senha incorreta ou arquivo corrompido.");

                using var aes = Aes.Create();
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = chaveAes;
                aes.IV = iv;

                long tamanhoCifrado = tamanhoDados - HeaderLen;
                using var fsIn = new FileStream(caminhoProntoOrigem, FileMode.Open, FileAccess.Read, FileShare.Read);
                fsIn.Seek(HeaderLen, SeekOrigin.Begin);

                using var fsOut = new FileStream(caminhoZipDestino, FileMode.Create, FileAccess.Write, FileShare.None);
                using var cs = new CryptoStream(fsOut, aes.CreateDecryptor(), CryptoStreamMode.Write);

                byte[] buf = new byte[1024 * 256];
                long falta = tamanhoCifrado;
                long feito = 0;
                while (falta > 0)
                {
                    int ler = (int)Math.Min(buf.Length, falta);
                    int lido = fsIn.Read(buf, 0, ler);
                    if (lido <= 0) break;
                    cs.Write(buf, 0, lido);
                    falta -= lido;
                    feito += lido;
                    progresso?.Report((int)(feito * 100 / Math.Max(1, tamanhoCifrado)));
                }
                cs.FlushFinalBlock();
            });
        }
    }
}