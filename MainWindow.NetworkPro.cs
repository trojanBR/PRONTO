using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using Color = System.Windows.Media.Color;

namespace program1_0
{
    public partial class MainWindow
    {
        private RelatorioRaioXCompleto? _ultimoRelatorioRaioX;
        private List<DispositivoLanInfo> _todosDispositivosLan = new();
        private CancellationTokenSource? _ctsRaioX;
        private CancellationTokenSource? _ctsRadarLan;

        // =========================================================================
        // 1. RAIO-X DE CONEXÃO PROFUNDO (LINK/WI-FI + PERDA/JITTER + HTTPS/PROXY + ROTA)
        // =========================================================================
        private async Task ExecutarRaioXAnimadoAsync()
        {
            if (!BtnExecutarRaioXRede.IsEnabled) return;
            _ctsRaioX?.Cancel();
            _ctsRaioX = new CancellationTokenSource();
            var ct = _ctsRaioX.Token;

            bool en = _idiomaIngles;
            BtnExecutarRaioXRede.IsEnabled = false;
            BtnCopiarResumoRaioX.Visibility = Visibility.Collapsed;
            BtnSalvarRelatorioRaioX.Visibility = Visibility.Collapsed;
            _ultimoRelatorioRaioX = null;

            AtualizarVereditoRaioX(en ? "Inspecting physical network adapter..." : "Analisando placa de rede e link físico...", CorCiano);

            PintarNoRede(NoPlaca, GlowPlaca, IconeNoPlaca, CorCinzaNo, false);
            PintarNoRede(NoGateway, GlowGateway, IconeNoGateway, CorCinzaNo, false);
            PintarNoRede(NoInternet, GlowInternet, IconeNoInternet, CorCinzaNo, false);
            PintarNoRede(NoDns, GlowDns, IconeNoDns, CorCinzaNo, false);
            DefinirScanNo(AnelScanPlaca, RotScanPlaca, false);
            DefinirScanNo(AnelScanGateway, RotScanGateway, false);
            DefinirScanNo(AnelScanInternet, RotScanInternet, false);
            DefinirScanNo(AnelScanDns, RotScanDns, false);

            EscalaLinha1.BeginAnimation(ScaleTransform.ScaleXProperty, null); EscalaLinha1.ScaleX = 0;
            EscalaLinha2.BeginAnimation(ScaleTransform.ScaleXProperty, null); EscalaLinha2.ScaleX = 0;
            EscalaLinha3.BeginAnimation(ScaleTransform.ScaleXProperty, null); EscalaLinha3.ScaleX = 0;

            TxtNoPlacaDetalhe.Text = en ? "Testing..." : "Testando...";
            TxtNoGatewayDetalhe.Text = "--";
            TxtNoInternetDetalhe.Text = "--";
            TxtNoDnsDetalhe.Text = "--";

            TxtRaioXLinkValor.Text = "--";
            TxtRaioXLinkSub.Text = en ? "Inspecting..." : "Analisando...";
            TxtRaioXEstabValor.Text = "--";
            TxtRaioXEstabSub.Text = "--";
            TxtRaioXSegValor.Text = "--";
            TxtRaioXSegSub.Text = "--";
            TxtRaioXRotaSaltos.Text = en ? "Waiting for route trace..." : "Aguardando rastreamento...";

            var relatorio = new RelatorioRaioXCompleto { DataHora = DateTime.Now };

            try
            {
                // ---- ETAPA 1: CAMADA FÍSICA (PLACA / CABO 100M / WI-FI SINAL) ----
                DefinirScanNo(AnelScanPlaca, RotScanPlaca, true);
                var nic = ObterAdaptadorAtivo();
                CamadaFisicaInfo? fisica = nic != null
                    ? await Task.Run(() => NetworkDiagnosticsService.InspecionarCamadaFisica(nic), ct)
                    : null;

                await Task.Delay(220, ct);
                DefinirScanNo(AnelScanPlaca, RotScanPlaca, false);

                if (fisica == null)
                {
                    PintarNoRede(NoPlaca, GlowPlaca, IconeNoPlaca, CorVermelho, true);
                    TxtNoPlacaDetalhe.Text = en ? "No signal" : "Sem sinal";
                    TxtRaioXLinkValor.Text = en ? "Disconnected" : "Desconectado";
                    TxtRaioXLinkSub.Text = en ? "No active Ethernet or Wi-Fi link" : "Nenhuma interface Ethernet/Wi-Fi ativa";
                    relatorio.Veredito = en
                        ? "Adapter failure: cable unplugged, Wi-Fi turned off or adapter stuck."
                        : "Falha na Placa: cabo desconectado, Wi-Fi desligado ou adaptador travado.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorVermelho, "ADAPTADOR", en ? "Restart Adapter" : "Reiniciar Placa");
                    FinalizarRelatorioRaioX(relatorio);
                    return;
                }

                relatorio.Fisica = fisica;
                bool alertaFisico = fisica.GargaloCabo100Mbps || (fisica.EhWifi && fisica.WifiSinalPct >= 0 && fisica.WifiSinalPct < 45);
                PintarNoRede(NoPlaca, GlowPlaca, IconeNoPlaca, alertaFisico ? CorAmbar : CorVerde, true);
                TxtNoPlacaDetalhe.Text = string.IsNullOrEmpty(fisica.IpLocal) ? fisica.NomeAdaptador : fisica.IpLocal;

                if (fisica.EhWifi)
                {
                    string bandaTxt = string.IsNullOrEmpty(fisica.WifiBanda) ? "Wi-Fi" : $"Wi-Fi {fisica.WifiBanda}";
                    string sinalTxt = fisica.WifiSinalPct >= 0 ? $" • {fisica.WifiSinalPct}%" : "";
                    TxtRaioXLinkValor.Text = $"{bandaTxt}{sinalTxt}";
                    TxtRaioXLinkValor.Foreground = new SolidColorBrush(alertaFisico ? CorAmbar : Color.FromRgb(0xF8, 0xFA, 0xFC));
                    TxtRaioXLinkSub.Text = $"{(string.IsNullOrEmpty(fisica.WifiSsid) ? fisica.NomeAdaptador : fisica.WifiSsid)} • {fisica.VelocidadeMbps:0} Mbps";
                }
                else
                {
                    string velTxt = fisica.VelocidadeMbps >= 1000
                        ? $"{fisica.VelocidadeMbps / 1000.0:0.#} Gbps"
                        : $"{fisica.VelocidadeMbps:0} Mbps";
                    TxtRaioXLinkValor.Text = fisica.GargaloCabo100Mbps
                        ? (en ? $"Ethernet {velTxt} (Capped!)" : $"Ethernet {velTxt} (Limitado!)")
                        : $"Ethernet {velTxt}";
                    TxtRaioXLinkValor.Foreground = new SolidColorBrush(fisica.GargaloCabo100Mbps ? CorAmbar : Color.FromRgb(0xF8, 0xFA, 0xFC));
                    TxtRaioXLinkSub.Text = fisica.GargaloCabo100Mbps
                        ? (en ? "Check RJ45 cable/crimp (100M link)" : "Verifique cabo/crimpagem RJ45 (link 100M)")
                        : $"{fisica.NomeAdaptador} • {(fisica.DhcpAtivo ? "DHCP" : (en ? "Static IP" : "IP Fixo"))}";
                }

                // ---- ETAPA 2: GATEWAY + RAJADA DE ESTABILIDADE ----
                AtualizarVereditoRaioX(en ? "Measuring router stability (8-packet burst)..." : "Medindo estabilidade até o roteador (rajada de 8 pacotes)...", CorCiano);
                await AnimarFeixeConectorAsync(FeixeLinha1, EscalaLinha1, alertaFisico ? CorAmbar : CorVerde);
                DefinirScanNo(AnelScanGateway, RotScanGateway, true);
                TxtNoGatewayDetalhe.Text = en ? "Burst test..." : "Rajada...";

                EstabilidadeRedeInfo? gwEstab = !string.IsNullOrEmpty(fisica.Gateway)
                    ? await NetworkDiagnosticsService.MedirEstabilidadeAsync(fisica.Gateway, 8, 900, ct)
                    : null;
                relatorio.GatewayEstab = gwEstab;

                DefinirScanNo(AnelScanGateway, RotScanGateway, false);
                bool gwOk = gwEstab != null && gwEstab.Sucesso;
                bool gwInstavel = gwOk && (gwEstab!.PerdaPct > 0 || gwEstab.JitterMs > 15);

                PintarNoRede(NoGateway, GlowGateway, IconeNoGateway, !gwOk ? CorVermelho : (gwInstavel ? CorAmbar : CorVerde), true);
                TxtNoGatewayDetalhe.Text = !gwOk
                    ? (string.IsNullOrEmpty(fisica.Gateway) ? (en ? "No Gateway" : "Sem Gateway") : (en ? "No response" : "Sem resposta"))
                    : $"{fisica.Gateway} ({gwEstab!.LatenciaMediaMs:0}ms)";

                if (gwEstab != null)
                {
                    TxtRaioXEstabValor.Text = en
                        ? $"GW Loss {gwEstab.PerdaPct:0.#}% • Jitter {gwEstab.JitterMs:0.#}ms"
                        : $"GW Perda {gwEstab.PerdaPct:0.#}% • Jitter {gwEstab.JitterMs:0.#}ms";
                }

                if (!gwOk)
                {
                    FeixeLinha1.Background = new SolidColorBrush(CorVermelho);
                    relatorio.Veredito = en
                        ? "Gateway failure: PC cannot reach the local router."
                        : "Falha no Gateway: o computador não alcança o roteador local.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorVermelho, "FLUSH", en ? "Run Flush / Renew" : "Executar Flush / Renew");
                    FinalizarRelatorioRaioX(relatorio);
                    return;
                }

                // ---- ETAPA 3: INTERNET + RAJADA + MINI-TRACEROUTE (5 SALTOS) ----
                AtualizarVereditoRaioX(en ? "Measuring external stability & tracing first 5 hops..." : "Medindo estabilidade externa e rastreando primeiros 5 saltos...", CorCiano);
                await AnimarFeixeConectorAsync(FeixeLinha2, EscalaLinha2, gwInstavel ? CorAmbar : CorVerde);
                DefinirScanNo(AnelScanInternet, RotScanInternet, true);
                TxtNoInternetDetalhe.Text = en ? "Burst test..." : "Rajada...";
                TxtRaioXRotaSaltos.Text = en ? "Tracing route hops..." : "Rastreando saltos da rota...";

                var tNet = NetworkDiagnosticsService.MedirEstabilidadeAsync("1.1.1.1", 8, 1100, ct);
                var tTrace = NetworkDiagnosticsService.ExecutarMiniTracerouteAsync("1.1.1.1", 5, ct);
                await Task.WhenAll(tNet, tTrace);

                var netEstab = tNet.Result;
                var saltos = tTrace.Result;
                relatorio.InternetEstab = netEstab;
                relatorio.Saltos = saltos;

                DefinirScanNo(AnelScanInternet, RotScanInternet, false);
                bool netOk = netEstab.Sucesso;
                bool netInstavel = netOk && (netEstab.PerdaPct > 0 || netEstab.JitterMs > 25);

                PintarNoRede(NoInternet, GlowInternet, IconeNoInternet, !netOk ? CorVermelho : (netInstavel ? CorAmbar : CorVerde), true);
                TxtNoInternetDetalhe.Text = netOk
                    ? $"{netEstab.LatenciaMediaMs:0}ms • {netEstab.PerdaPct:0.#}% loss"
                    : "Offline";

                TxtRaioXEstabValor.Text = en
                    ? $"Loss {netEstab.PerdaPct:0.#}% • Jitter {netEstab.JitterMs:0.#}ms"
                    : $"Perda {netEstab.PerdaPct:0.#}% • Jitter {netEstab.JitterMs:0.#}ms";
                TxtRaioXEstabValor.Foreground = new SolidColorBrush((netEstab.PerdaPct > 0 || gwEstab!.PerdaPct > 0 || netEstab.JitterMs > 25) ? CorAmbar : Color.FromRgb(0xF8, 0xFA, 0xFC));
                TxtRaioXEstabSub.Text = $"GW {gwEstab!.LatenciaMediaMs:0}ms (J:{gwEstab.JitterMs:0.#}) • Net {netEstab.LatenciaMediaMs:0}ms ({netEstab.LatenciaMinMs}-{netEstab.LatenciaMaxMs})";

                // Exibe saltos do Mini-Traceroute
                bool achouCgnat = saltos.Any(s => s.EhCgnat);
                TxtRaioXRotaSaltos.Text = saltos.Count > 0
                    ? string.Join("  →  ", saltos.Select(s =>
                        s.Respondeu
                            ? $"#{s.Numero} {s.Ip} ({s.LatenciaMs}ms){(s.EhCgnat ? " [CGNAT]" : "")}"
                            : $"#{s.Numero} *"))
                    : (en ? "No hops responded." : "Nenhum salto respondeu.");

                if (!netOk)
                {
                    FeixeLinha2.Background = new SolidColorBrush(CorAmbar);
                    var ultimoSaltoOk = saltos.LastOrDefault(s => s.Respondeu);
                    string detalheSalto = ultimoSaltoOk != null
                        ? (en ? $" Route stopped after hop #{ultimoSaltoOk.Numero} ({ultimoSaltoOk.Ip})." : $" Rota parou após salto #{ultimoSaltoOk.Numero} ({ultimoSaltoOk.Ip}).")
                        : "";
                    relatorio.Veredito = (en
                        ? "No internet access: local network OK, failure in modem or ISP."
                        : "Sem saída para a internet: rede interna OK, falha no modem ou operadora.") + detalheSalto;
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar);
                    FinalizarRelatorioRaioX(relatorio);
                    return;
                }

                // ---- ETAPA 4: DNS + HTTPS 443 + PROXY FANTASMA + IPV6 ----
                AtualizarVereditoRaioX(en ? "Testing DNS, HTTPS (443), Windows Proxy and IPv6..." : "Testando DNS, HTTPS (443), Proxy do Windows e IPv6...", CorCiano);
                await AnimarFeixeConectorAsync(FeixeLinha3, EscalaLinha3, netInstavel ? CorAmbar : CorVerde);
                DefinirScanNo(AnelScanDns, RotScanDns, true);
                TxtNoDnsDetalhe.Text = en ? "Checking..." : "Testando...";

                var avancado = await NetworkDiagnosticsService.VerificarCamadasSuperioresAsync(ct);
                avancado.ProvavelCgnat = achouCgnat;
                relatorio.Avancado = avancado;

                DefinirScanNo(AnelScanDns, RotScanDns, false);
                bool dnsOk = avancado.DnsGoogleOk || avancado.DnsCloudflareOk;
                bool camadaSupOk = dnsOk && avancado.Https443Ok && !avancado.ProxyAtivo;

                PintarNoRede(NoDns, GlowDns, IconeNoDns, camadaSupOk ? CorVerde : CorAmbar, true);
                TxtNoDnsDetalhe.Text = dnsOk
                    ? $"DNS {avancado.DnsTempoMs}ms"
                    : (en ? "DNS Fail" : "Falha DNS");

                string proxyTxt = avancado.ProxyAtivo
                    ? (en ? "Proxy ON!" : "Proxy ATIVO!")
                    : (en ? "Proxy Off" : "Sem Proxy");
                string httpsTxt = avancado.Https443Ok ? $"HTTPS OK ({avancado.HttpsTempoMs}ms)" : (en ? "HTTPS Fail" : "Falha HTTPS");
                TxtRaioXSegValor.Text = $"{httpsTxt} • {proxyTxt}";
                TxtRaioXSegValor.Foreground = new SolidColorBrush((avancado.ProxyAtivo || !avancado.Https443Ok) ? CorAmbar : Color.FromRgb(0xF8, 0xFA, 0xFC));

                string ipv6Txt = avancado.Ipv6ExternoOk ? "IPv6 OK" : (en ? "IPv6 Off" : "Sem IPv6");
                string pubTxt = string.IsNullOrEmpty(avancado.IpPublico) ? "--" : avancado.IpPublico;
                string cgnatTxt = avancado.ProvavelCgnat ? " • CGNAT" : "";
                TxtRaioXSegSub.Text = $"{ipv6Txt} • {pubTxt}{cgnatTxt}";

                // ---- VEREDITO INTELIGENTE PRIORIZADO ----
                if (avancado.ProxyAtivo)
                {
                    relatorio.Veredito = en
                        ? $"Ghost Windows Proxy detected ({avancado.ProxyServidor}) — may block browsers and apps."
                        : $"Proxy fantasma ativo no Windows ({avancado.ProxyServidor}) — pode bloquear navegadores e aplicativos.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar, "LIMPAR_PROXY", en ? "Clear Proxy" : "Remover Proxy");
                }
                else if (!dnsOk)
                {
                    FeixeLinha3.Background = new SolidColorBrush(CorAmbar);
                    relatorio.Veredito = en
                        ? "DNS failure: internet is reachable, but website names fail to resolve."
                        : "Falha de DNS: há sinal de internet, mas os nomes de sites não resolvem.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar, "DNS_CF", en ? "Apply Cloudflare DNS" : "Aplicar DNS Cloudflare");
                }
                else if (netEstab.PerdaPct >= 10 || gwEstab.PerdaPct >= 10)
                {
                    relatorio.Veredito = en
                        ? $"Packet loss detected ({Math.Max(netEstab.PerdaPct, gwEstab.PerdaPct):0.#}%): check cable, RJ45 connector or router interference."
                        : $"Perda de pacotes detectada ({Math.Max(netEstab.PerdaPct, gwEstab.PerdaPct):0.#}%): verifique cabo, conector RJ45 ou roteador.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar, "FLUSH", en ? "Flush / Renew" : "Flush / Renew");
                }
                else if (fisica.GargaloCabo100Mbps)
                {
                    relatorio.Veredito = en
                        ? "Connection active, but Ethernet link is capped at 100 Mbps (check Cat5e/Cat6 cable or RJ45 crimp)."
                        : "Conexão ativa, mas o cabo Ethernet está limitado a 100 Mbps (verifique cabo Cat5e/Cat6 ou crimpagem RJ45).";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar);
                }
                else if (fisica.EhWifi && fisica.WifiSinalPct >= 0 && fisica.WifiSinalPct < 45)
                {
                    relatorio.Veredito = en
                        ? $"Connection active, but weak Wi-Fi signal ({fisica.WifiSinalPct}%): move closer or switch to 5 GHz."
                        : $"Conexão ativa, mas sinal Wi-Fi fraco ({fisica.WifiSinalPct}%): aproxime do roteador ou verifique interferência.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar);
                }
                else if (!avancado.Https443Ok)
                {
                    relatorio.Veredito = en
                        ? "DNS OK, but HTTPS (port 443) failed — check firewall, antivirus or captive portal."
                        : "DNS OK, mas o teste HTTPS (porta 443) falhou — verifique firewall, antivírus ou portal cativo.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorAmbar);
                }
                else
                {
                    relatorio.Veredito = en
                        ? $"Healthy connection: {TxtRaioXLinkValor.Text}, 0% loss, jitter {netEstab.JitterMs:0.#}ms, HTTPS & DNS OK."
                        : $"Conexão 100% saudável: {TxtRaioXLinkValor.Text}, 0% perda, jitter {netEstab.JitterMs:0.#}ms, HTTPS e DNS operando normalmente.";
                    AtualizarVereditoRaioX(relatorio.Veredito, CorVerde);
                }

                FinalizarRelatorioRaioX(relatorio);
            }
            catch (OperationCanceledException)
            {
                BtnExecutarRaioXRede.IsEnabled = true;
            }
            catch (Exception ex)
            {
                AtualizarVereditoRaioX($"Erro no Raio-X: {ex.Message}", CorVermelho);
                BtnExecutarRaioXRede.IsEnabled = true;
            }
        }

        private void FinalizarRelatorioRaioX(RelatorioRaioXCompleto relatorio)
        {
            _ultimoRelatorioRaioX = relatorio;
            BtnCopiarResumoRaioX.Visibility = Visibility.Visible;
            BtnSalvarRelatorioRaioX.Visibility = Visibility.Visible;
            BtnExecutarRaioXRede.IsEnabled = true;
        }

        private void BtnCopiarResumoRaioX_Click(object sender, RoutedEventArgs e)
        {
            if (_ultimoRelatorioRaioX == null) return;
            try
            {
                string resumo = NetworkDiagnosticsService.GerarResumoTecnicoRaioX(_ultimoRelatorioRaioX, _idiomaIngles);
                Clipboard.SetText(resumo);
                MostrarToast(
                    _idiomaIngles ? "Summary copied" : "Resumo copiado",
                    _idiomaIngles ? "Technical X-Ray report copied to clipboard." : "Resumo técnico do Raio-X copiado para a área de transferência.",
                    TipoToast.Sucesso, 3000);
            }
            catch { }
        }

        private void BtnSalvarRelatorioRaioX_Click(object sender, RoutedEventArgs e)
        {
            if (_ultimoRelatorioRaioX == null) return;
            try
            {
                var sfd = new SaveFileDialog
                {
                    Title = _idiomaIngles ? "Save Network X-Ray Report" : "Salvar Relatório de Raio-X de Rede",
                    Filter = _idiomaIngles ? "Text File (*.txt)|*.txt" : "Arquivo de Texto (*.txt)|*.txt",
                    FileName = $"PRONTO_RaioX_{DateTime.Now:yyyyMMdd_HHmm}.txt"
                };
                if (sfd.ShowDialog() != true) return;

                string resumo = NetworkDiagnosticsService.GerarResumoTecnicoRaioX(_ultimoRelatorioRaioX, _idiomaIngles);
                File.WriteAllText(sfd.FileName, resumo, Encoding.UTF8);
                MostrarToast(
                    _idiomaIngles ? "Report saved" : "Relatório salvo",
                    Path.GetFileName(sfd.FileName),
                    TipoToast.Sucesso, 3500);
            }
            catch (Exception ex)
            {
                MostrarToast(_idiomaIngles ? "Save failed" : "Falha ao salvar", ex.Message, TipoToast.Erro, 4000);
            }
        }

        private async void BtnAcaoRapidaRaioX_Click(object sender, RoutedEventArgs e)
        {
            BtnAcaoRapidaRaioX.IsEnabled = false;
            bool en = _idiomaIngles;

            if (_acaoCorretivaRaioX == "ADAPTADOR")
            {
                AtualizarVereditoRaioX(en ? "Restarting network adapter..." : "Reiniciando adaptador de rede...", CorCiano);
                await ExecutarReiniciarAdaptadorAsync();
                await Task.Delay(2500);
            }
            else if (_acaoCorretivaRaioX == "FLUSH")
            {
                AtualizarVereditoRaioX(en ? "Running Flush DNS and IP renew..." : "Executando Flush DNS e renovação de IP...", CorCiano);
                await ExecutarProcessoAsync("ipconfig.exe", "/flushdns", 15000);
                await ExecutarProcessoAsync("ipconfig.exe", "/release", 15000);
                await ExecutarProcessoAsync("ipconfig.exe", "/renew", 20000);
            }
            else if (_acaoCorretivaRaioX == "DNS_CF")
            {
                AtualizarVereditoRaioX(en ? "Applying Cloudflare DNS (1.1.1.1)..." : "Aplicando DNS Cloudflare (1.1.1.1)...", CorCiano);
                await AplicarDnsPorPresetAsync("CLOUDFLARE");
            }
            else if (_acaoCorretivaRaioX == "LIMPAR_PROXY")
            {
                AtualizarVereditoRaioX(en ? "Clearing Windows proxy settings..." : "Removendo proxy travado do Windows...", CorCiano);
                try
                {
                    using RegistryKey? rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                    rk?.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                    rk?.DeleteValue("ProxyServer", false);
                }
                catch { }
                await Task.Delay(400);
            }

            BtnAcaoRapidaRaioX.IsEnabled = true;
            await ExecutarRaioXAnimadoAsync();
        }

        // =========================================================================
        // 2. RADAR LAN INTELIGENTE (ARP + PING + OUI + PORTAS + WOL + FILTROS)
        // =========================================================================
        private async void BtnEscanearLan_Click(object sender, RoutedEventArgs e)
        {
            AbrirModalRadarLan();
            _ctsRadarLan?.Cancel();
            _ctsRadarLan = new CancellationTokenSource();
            var ct = _ctsRadarLan.Token;

            bool en = _idiomaIngles;
            var nic = ObterAdaptadorAtivo();
            var fisica = nic != null ? NetworkDiagnosticsService.InspecionarCamadaFisica(nic) : null;

            if (fisica == null || string.IsNullOrEmpty(fisica.IpLocal))
            {
                TxtStatusRadarLan.Text = en
                    ? "Could not detect local subnet (no active IPv4)."
                    : "Não foi possível detectar a sub-rede local (sem IPv4 ativo).";
                TxtContagemRadarLan.Text = en ? "0 device(s) found" : "0 dispositivo(s) localizado(s)";
                return;
            }

            string[] octetos = fisica.IpLocal.Split('.');
            if (octetos.Length != 4) return;
            string prefixo = $"{octetos[0]}.{octetos[1]}.{octetos[2]}.";

            BtnEscanearLan.IsEnabled = false;
            BtnReescanearRadar.IsEnabled = false;
            BtnExportarRadarCsv.IsEnabled = false;
            _todosDispositivosLan.Clear();
            _dispositivosLan.Clear();

            TxtStatusRadarLan.Text = en
                ? $"Hybrid scan (ARP + Ping + Ports) on {prefixo}0/24..."
                : $"Varredura híbrida (ARP + Ping + Portas) em {prefixo}0/24...";
            TxtContagemRadarLan.Text = en ? "Scanning..." : "Escaneando...";
            AnimarBarraFluida(BarraProgressoRadar, 8, 180);

            try
            {
                var lista = await NetworkDiagnosticsService.EscanearRedeLanAsync(
                    prefixo,
                    fisica.IpLocal,
                    fisica.Gateway,
                    fisica.MacLocal,
                    en,
                    pct => AnimarBarraFluida(BarraProgressoRadar, Math.Max(10, pct), 150),
                    ct);

                _todosDispositivosLan = lista;
                AplicarFiltroRadarLan();

                AnimarBarraFluida(BarraProgressoRadar, 100, 220);
                TxtStatusRadarLan.Text = en
                    ? $"Hybrid scan finished on {prefixo}0/24 (ARP catches firewalled devices)."
                    : $"Varredura híbrida concluída em {prefixo}0/24 (ARP detecta aparelhos com firewall).";
            }
            catch (OperationCanceledException) { }
            finally
            {
                BtnEscanearLan.IsEnabled = true;
                BtnReescanearRadar.IsEnabled = true;
                BtnExportarRadarCsv.IsEnabled = _todosDispositivosLan.Count > 0;
            }
        }

        private void TxtBuscaRadarLan_TextChanged(object sender, TextChangedEventArgs e)
            => AplicarFiltroRadarLan();

        private void FiltroRadarLan_Click(object sender, RoutedEventArgs e)
            => AplicarFiltroRadarLan();

        private void AplicarFiltroRadarLan()
        {
            string busca = (TxtBuscaRadarLan?.Text ?? "").Trim();
            bool somentePc = RbRadarPcs?.IsChecked == true;
            bool somenteImp = RbRadarImp?.IsChecked == true;
            bool somenteWebCam = RbRadarWebCam?.IsChecked == true;

            IEnumerable<DispositivoLanInfo> query = _todosDispositivosLan;

            if (somentePc)
                query = query.Where(d => d.Categoria == "PC" || d.TemSmb || d.TemRdp || d.EhEstePc);
            else if (somenteImp)
                query = query.Where(d => d.Categoria == "IMPRESSORA" || d.TemImpressora);
            else if (somenteWebCam)
                query = query.Where(d => d.Categoria == "CAMERA" || d.TemCamera || d.TemWeb || d.TemHttps || d.EhGateway);

            if (!string.IsNullOrEmpty(busca))
            {
                query = query.Where(d =>
                    d.Ip.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                    d.Hostname.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                    d.Mac.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                    d.Fabricante.Contains(busca, StringComparison.OrdinalIgnoreCase) ||
                    d.Servicos.Contains(busca, StringComparison.OrdinalIgnoreCase));
            }

            var filtrados = query.ToList();
            _dispositivosLan.Clear();
            foreach (var d in filtrados)
                _dispositivosLan.Add(d);

            int total = _todosDispositivosLan.Count;
            int pcs = _todosDispositivosLan.Count(d => d.Categoria == "PC" || d.TemSmb || d.TemRdp || d.EhEstePc);
            int imps = _todosDispositivosLan.Count(d => d.TemImpressora);
            int cams = _todosDispositivosLan.Count(d => d.TemCamera);

            bool en = _idiomaIngles;
            string extras = "";
            if (pcs > 0) extras += $" • {pcs} PC(s)";
            if (imps > 0) extras += en ? $" • {imps} Printer(s)" : $" • {imps} Imp.";
            if (cams > 0) extras += en ? $" • {cams} Cam(s)" : $" • {cams} Câm.";

            TxtContagemRadarLan.Text = filtrados.Count == total
                ? (en ? $"{total} device(s) found{extras}" : $"{total} dispositivo(s) localizado(s){extras}")
                : (en ? $"Showing {filtrados.Count} of {total} device(s)" : $"Exibindo {filtrados.Count} de {total} dispositivo(s)");
        }

        private void BtnAbrirCompartilhamentoLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string ip)
            {
                try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\\\\{ip}", UseShellExecute = true }); } catch { }
            }
        }

        private void BtnAbrirWebLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn)
            {
                string url = btn.Tag is DispositivoLanInfo dev ? dev.UrlWeb : (btn.Tag is string ip ? $"http://{ip}" : "");
                if (!string.IsNullOrEmpty(url))
                {
                    try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
                }
            }
        }

        private void BtnAbrirRdpLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string ip)
            {
                try { Process.Start(new ProcessStartInfo { FileName = "mstsc.exe", Arguments = $"/v:{ip}", UseShellExecute = true }); } catch { }
            }
        }

        private void BtnEnviarWolLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DispositivoLanInfo dev)
            {
                bool ok = NetworkDiagnosticsService.EnviarWakeOnLan(dev.Mac);
                MostrarToast(
                    ok ? "Wake-on-LAN" : (_idiomaIngles ? "WoL Failed" : "Falha no Wake-on-LAN"),
                    ok
                        ? (_idiomaIngles ? $"Magic Packet sent to {dev.Hostname} ({dev.Mac})." : $"Magic Packet enviado para {dev.Hostname} ({dev.Mac}).")
                        : (_idiomaIngles ? "Invalid MAC address for Wake-on-LAN." : "Endereço MAC inválido para Wake-on-LAN."),
                    ok ? TipoToast.Sucesso : TipoToast.Aviso, 3500);
            }
        }

        private async void BtnPingRapidoLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string ip) return;
            btn.IsEnabled = false;
            try
            {
                var estab = await NetworkDiagnosticsService.MedirEstabilidadeAsync(ip, 4, 900);
                string titulo = $"Ping • {ip}";
                string msg = estab.Sucesso
                    ? (_idiomaIngles
                        ? $"Avg {estab.LatenciaMediaMs:0.#}ms | Min {estab.LatenciaMinMs}ms | Max {estab.LatenciaMaxMs}ms | Jitter {estab.JitterMs:0.#}ms | Loss {estab.PerdaPct:0.#}%"
                        : $"Média {estab.LatenciaMediaMs:0.#}ms | Mín {estab.LatenciaMinMs}ms | Máx {estab.LatenciaMaxMs}ms | Jitter {estab.JitterMs:0.#}ms | Perda {estab.PerdaPct:0.#}%")
                    : (_idiomaIngles ? "No ICMP response (firewall may block ping)." : "Sem resposta ICMP (firewall pode estar bloqueando ping).");

                MostrarToast(titulo, msg, estab.Sucesso ? (estab.PerdaPct > 0 ? TipoToast.Aviso : TipoToast.Sucesso) : TipoToast.Aviso, 4500);
            }
            finally { btn.IsEnabled = true; }
        }

        private void BtnCopiarInfoLan_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DispositivoLanInfo dev)
            {
                try
                {
                    string txt = $"{dev.Ip} | {dev.Hostname} | MAC: {dev.Mac}{(string.IsNullOrEmpty(dev.Fabricante) ? "" : $" ({dev.Fabricante})")} | {dev.Servicos}";
                    Clipboard.SetText(txt);
                    MostrarToast(
                        _idiomaIngles ? "Device copied" : "Dispositivo copiado",
                        $"{dev.Ip} • {dev.Mac}",
                        TipoToast.Sucesso, 2500);
                }
                catch { }
            }
        }

        private void BtnExportarRadarCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_todosDispositivosLan.Count == 0) return;
            try
            {
                var sfd = new SaveFileDialog
                {
                    Title = _idiomaIngles ? "Export LAN Inventory (CSV)" : "Exportar Inventário LAN (CSV)",
                    Filter = "CSV (*.csv)|*.csv|Texto (*.txt)|*.txt",
                    FileName = $"PRONTO_RadarLAN_{DateTime.Now:yyyyMMdd_HHmm}.csv"
                };
                if (sfd.ShowDialog() != true) return;

                string csv = NetworkDiagnosticsService.GerarCsvRadarLan(_todosDispositivosLan, _idiomaIngles);
                File.WriteAllText(sfd.FileName, csv, new UTF8Encoding(true));
                MostrarToast(
                    _idiomaIngles ? "Inventory exported" : "Inventário exportado",
                    Path.GetFileName(sfd.FileName),
                    TipoToast.Sucesso, 3500);
            }
            catch (Exception ex)
            {
                MostrarToast(_idiomaIngles ? "Export failed" : "Falha ao exportar", ex.Message, TipoToast.Erro, 4000);
            }
        }
    }
}
