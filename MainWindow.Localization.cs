using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace program1_0
{
    public partial class MainWindow
    {
        private bool _idiomaIngles = false;

        private static string CaminhoArquivoIdioma =>
            Path.Combine(PastaDadosPronto, "lang.cfg");

        private void CarregarIdiomaSalvo()
        {
            try
            {
                if (File.Exists(CaminhoArquivoIdioma))
                {
                    string salvo = File.ReadAllText(CaminhoArquivoIdioma, Encoding.UTF8).Trim();
                    _idiomaIngles = string.Equals(salvo, "EN", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }

            AplicarIdiomaInterface(_idiomaIngles);
        }

        private void BtnLangPt_Click(object sender, RoutedEventArgs e)
            => DefinirIdiomaInterface(ingles: false);

        private void BtnLangEn_Click(object sender, RoutedEventArgs e)
            => DefinirIdiomaInterface(ingles: true);

        private void DefinirIdiomaInterface(bool ingles)
        {
            _idiomaIngles = ingles;
            try
            {
                File.WriteAllText(CaminhoArquivoIdioma, ingles ? "EN" : "PT-BR", Encoding.UTF8);
            }
            catch { }

            AplicarIdiomaInterface(ingles);
        }

        private void AplicarIdiomaInterface(bool en)
        {
            var corAtivo = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC));
            var corInativo = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B));

            BtnLangPt.Foreground = en ? corInativo : corAtivo;
            BtnLangPt.FontWeight = en ? FontWeights.Normal : FontWeights.SemiBold;
            BtnLangEn.Foreground = en ? corAtivo : corInativo;
            BtnLangEn.FontWeight = en ? FontWeights.SemiBold : FontWeights.Normal;

            // =====================================================================
            // 1. NAVEGAÇÃO LATERAL E BARRA SUPERIOR
            // =====================================================================
            TxtNavDashboard.Text = "DASHBOARD";
            TxtNavVelocimetro.Text = en ? "NETWORK" : "CONEXÃO";
            TxtNavDiagnostico.Text = en ? "DEPLOY & MAINT." : "INSTALAÇÃO & MANUT.";
            TxtNavBackup.Text = "BACKUP";
            TxtNavPosFormatacao.Text = en ? "APPS" : "APLICATIVOS";
            if (FindName("TxtNavEncerrar") is System.Windows.Controls.TextBlock txtSair)
                txtSair.Text = en ? "exit" : "encerrar";

            BtnMinimizarJanela.ToolTip = en
                ? "Minimize PRONTO to the system tray near the clock."
                : "Minimizar o PRONTO para a bandeja perto do relógio.";

            // =====================================================================
            // 2. DASHBOARD
            // =====================================================================
            TxtLabelUsoCpu.Text = en ? "cpu usage" : "uso de cpu";
            TxtLabelCargaRam.Text = en ? "ram load" : "carga de ram";
            TxtLabelSpecsSistema.Text = en ? "SYSTEM SPECIFICATIONS" : "ESPECIFICAÇÕES DO SISTEMA";
            TxtLabelDiscoC.Text = en ? "DISK (C:)" : "DISCO (C:)";
            TxtLabelGeralRing.Text = en ? "OVERALL" : "GERAL";
            TxtLabelSistemaRing.Text = en ? "System" : "Sistema";
            PainelRingVram.ToolTip = en
                ? "Dedicated graphics card memory usage (VRAM)."
                : "Uso de memória dedicada da placa de vídeo (VRAM).";
            AtualizarDescricaoSistemaIdioma();

            // =====================================================================
            // 3. CONEXÃO / NETWORK
            // =====================================================================
            if (_servidoresSpeed.Count >= 3)
            {
                _servidoresSpeed[0].Nome = en ? "Auto • Multi-Connection (Recommended)" : "Automático • Multi-Conexão (Recomendado)";
                _servidoresSpeed[1].Nome = en ? "Cloudflare Edge • Balanced (3 Connections)" : "Cloudflare Edge • Balanceado (3 Conexões)";
                _servidoresSpeed[2].Nome = en ? "Cloudflare Edge • Single Connection" : "Cloudflare Edge • Conexão Única (Single)";
                CmbServidorSpeedTest.Items.Refresh();
            }
            AtualizarTextoServidorSpeed();

            if (!_velocimetroEmExecucao)
                TxtStatusSpeedTest.Text = en ? "Ready to start" : "Pronto para iniciar";

            TxtDockRaioX.Text = en ? "X-Ray" : "Raio-X";
            TxtDockRadarLan.Text = en ? "LAN Radar" : "Radar LAN";
            TxtDockReparos.Text = en ? "Repairs" : "Reparos";

            BtnAbrirHistoricoSpeed.ToolTip = en
                ? "History of speed tests run during this session."
                : "Histórico de medições realizadas nesta sessão.";
            BtnRecarregarServidor.ToolTip = en
                ? "Redetect ISP and lowest-ping server."
                : "Redetectar provedor e menor ping.";
            BtnDockRaioX.ToolTip = en
                ? "Animated 4-layer diagnosis (Adapter → Gateway → Internet → DNS)."
                : "Diagnóstico animado em 4 camadas (Placa → Gateway → Internet → DNS).";
            BtnEscanearLan.ToolTip = en
                ? "Scans devices, SMB shared folders, printers and routers on your local network."
                : "Mapear dispositivos, pastas SMB, impressoras e roteadores na rede local.";
            BtnDockDns.ToolTip = en
                ? "Compares real-time DNS latency and applies the fastest DNS in 1 click."
                : "Comparar latência em tempo real e aplicar DNS com 1 clique.";
            BtnDockReparos.ToolTip = en
                ? "Fixes shared folders (SMB), restarts adapter, runs Flush/Renew and Nuclear Network Reset."
                : "Corrigir pastas compartilhadas, reiniciar adaptador, Flush/Renew e Reset Nuclear.";
            BtnDockVpn.ToolTip = en
                ? "Portable VPN (Tor exit country, Cloudflare WARP or custom WireGuard .conf)."
                : "VPN Portátil (Rede Tor por país, Cloudflare WARP ou perfil .conf).";

            // =====================================================================
            // 4. INSTALAÇÃO & MANUTENÇÃO / DEPLOY & MAINT.
            // =====================================================================
            TxtTituloDeploy.Text = en ? "DIRECT INSTALLATION TO USB HDD / SSD" : "INSTALAÇÃO DIRETA EM HD / SSD USB";
            TxtSubtituloDeploy.Text = en
                ? "Click the core below to choose Windows or Linux, select an ISO and start deployment."
                : "Clique no núcleo abaixo para escolher Windows ou Linux, selecionar a ISO e iniciar a implantação.";
            BtnAbrirModalDeploy.ToolTip = en
                ? "Click to install Windows directly (DISM) or write a Linux ISO (RAW/DD) to a USB drive."
                : "Clique para instalar Windows (DISM) ou gravar ISO Linux (RAW/DD).";
            TxtTituloManutencao.Text = en
                ? "SYSTEM MAINTENANCE & OPTIMIZATION (CLICK TO RUN)"
                : "MANUTENÇÃO E OTIMIZAÇÃO DO SISTEMA (CLIQUE PARA EXECUTAR)";
            TxtStatusManutencao.Text = en
                ? "Click any routine above to run it directly."
                : "Clique diretamente em qualquer rotina acima para executar.";

            BtnManutReparo.Uid = en ? "Repair OS" : "Reparar SO";
            BtnManutDebloat.Uid = "Bloatware";
            BtnManutTemp.Uid = en ? "Clean Temp" : "Limpar Temp";
            BtnManutAtivador.Uid = en ? "Activator" : "Ativador";
            BtnManutSmart.Uid = en ? "Disk Health" : "Saúde Discos";
            BtnManutBateria.Uid = en ? "Battery" : "Bateria";
            BtnManutStress.Uid = en ? "Stress Test" : "Estresse";
            BtnManutTurbo.Uid = en ? "Turbo Mode" : "Modo Turbo";

            BtnManutReparo.ToolTip = en
                ? "Runs DISM /RestoreHealth and SFC /scannow to repair corrupted Windows system files."
                : "Executa DISM /RestoreHealth e SFC /scannow para restaurar arquivos corrompidos do Windows.";
            BtnManutDebloat.ToolTip = en
                ? "Removes unnecessary pre-installed Windows apps to free up memory and speed up the PC."
                : "Desinstala aplicativos pré-instalados desnecessários do Windows.";
            BtnManutTemp.ToolTip = en
                ? "Clears user %TEMP% cache and C:\\Windows\\Temp temporary files."
                : "Limpa o cache %TEMP% do usuário e a pasta C:\\Windows\\Temp.";
            BtnManutAtivador.ToolTip = en
                ? "Launches the Windows / Office activation script via PowerShell."
                : "Inicia o script de ativação via PowerShell.";
            BtnManutSmart.ToolTip = en
                ? "Opens the full S.M.A.R.T. health reader for internal and USB HDDs / SSDs."
                : "Abre o leitor S.M.A.R.T. completo para HDs e SSDs (interno e USB SAT).";
            BtnManutBateria.ToolTip = en
                ? "Checks real laptop battery health (wear %, factory vs. current mWh and cycle count)."
                : "Analisa saúde real da bateria de notebook (desgaste %, mWh de fábrica vs atual e ciclos).";
            BtnManutStress.ToolTip = en
                ? "Quick CPU & RAM stress test with live thermal monitoring and neon graph."
                : "Teste de estresse rápido de CPU e RAM com monitoramento térmico e gráfico ao vivo.";
            BtnManutTurbo.ToolTip = en
                ? "Real performance tuning: Ultimate Performance power plan, instant menus, 100% disk fix and CPU priority."
                : "Otimização real de desempenho: plano Desempenho Máximo, interface instantânea, fim do disco 100% e prioridade de CPU.";

            // =====================================================================
            // 5. APLICATIVOS / APPS
            // =====================================================================
            TxtOfficeSubtitulo.Text = "(32/64 bits)";
            BtnOffice2021.ToolTip = en
                ? "Installs Microsoft Office 2021 LTSC letting you choose exactly which apps (Word, Excel, PowerPoint...) to install."
                : "Instala o Microsoft Office 2021 LTSC em português escolhendo exatamente quais aplicativos (Word, Excel, PowerPoint...) instalar.";
            BtnOffice2019.ToolTip = en
                ? "Installs Microsoft Office 2019 LTSC (ideal for lighter PCs or organizations using 2019)."
                : "Instala o Microsoft Office 2019 LTSC em português (ideal para máquinas mais leves ou empresas que usam 2019).";
            BtnOffice365.ToolTip = en
                ? "Installs the full, up-to-date Microsoft 365 suite with individual app selection."
                : "Instala o Microsoft 365 completo e atualizado em português com escolha individual dos aplicativos.";

            TxtAppsHeaderTitulo.Text = en ? "ESSENTIAL APPS" : "APLICATIVOS ESSENCIAIS";
            TxtAppsHeaderSub.Text = en ? "  •  SILENT WINGET INSTALL" : "  •  INSTALAÇÃO SILENCIOSA WINGET";
            BtnMarcarTodosApps.Content = en ? "Select All" : "Marcar Todos";
            BtnLimparSelecaoApps.Content = en ? "Clear" : "Limpar";

            ChkChrome.ToolTip = en
                ? "Google Chrome — fast, popular web browser synced with your Google account."
                : "Google Chrome — navegador mais popular e rápido para internet, sincronizado com conta Google.";
            ChkAnyDesk.ToolTip = en
                ? "AnyDesk — lightweight remote desktop app to give instant remote support."
                : "AnyDesk — acesso remoto leve para dar suporte à distância ao cliente em segundos.";
            ChkWinRar.ToolTip = en
                ? "WinRAR — opens and creates compressed .RAR and .ZIP archives easily."
                : "WinRAR — abre e cria arquivos compactados .RAR e .ZIP com facilidade.";
            ChkAdobeReader.ToolTip = en
                ? "Adobe Acrobat Reader — official free viewer to open, print and sign PDF files."
                : "Adobe Acrobat Reader — leitor oficial gratuito para abrir, imprimir e assinar documentos PDF.";
            Chk7Zip.ToolTip = en
                ? "7-Zip — 100% free, ultra-fast archiver for .7z, .ZIP, .RAR and .ISO files."
                : "7-Zip — compactador 100% gratuito e muito rápido para arquivos .7z, .ZIP, .RAR e .ISO.";
            ChkVlc.ToolTip = en
                ? "VLC Media Player — plays almost any video or audio format without extra codecs."
                : "VLC Media Player — toca praticamente qualquer formato de vídeo e áudio sem precisar instalar codecs extras.";
            ChkFirefox.ToolTip = en
                ? "Mozilla Firefox — lightweight, secure and privacy-focused web browser."
                : "Mozilla Firefox — navegador leve, seguro e focado em privacidade.";
            ChkLibreOffice.ToolTip = en
                ? "LibreOffice — free office suite for documents, spreadsheets and presentations compatible with Office."
                : "LibreOffice — suíte gratuita de textos, planilhas e apresentações compatível com Word, Excel e PowerPoint.";

            if (!_instalandoAppsWinget)
                TxtStatusInstalador.Text = en
                    ? "Select the apps above or choose a 1-Click Profile."
                    : "Selecione os aplicativos acima ou escolha um Perfil 1 Clique.";

            TxtDockPerfis.Text = en ? "1-CLICK PROFILES" : "PERFIS 1 CLIQUE";
            TxtDockInstalar.Text = en ? "INSTALL SELECTED" : "INSTALAR SELECIONADOS";
            BtnAbrirPerfisPosFormat.ToolTip = en
                ? "Runs full post-format automation in 1 click (Debloat, Turbo, DNS and app bundle by profile)."
                : "Executa pós-formatação completa com 1 clique (Debloat, Turbo, DNS e pacote de aplicativos por perfil).";
            BtnInstalarSelecionados.ToolTip = en
                ? "Silently installs all checked apps above using Winget."
                : "Instala silenciosamente todos os aplicativos marcados acima via Winget.";

            // =====================================================================
            // 6. BACKUP (HOME + SUBTELAS + BOTÕES VOLTAR + TOOLTIPS + MODAL RESTAURAR)
            // =====================================================================
            TxtBtnFerramentasBackup.Text = en ? "Tools" : "Ferramentas";
            string tipVoltarBkp = en ? "Back to Backup home" : "Voltar ao início do Backup";
            BtnVoltarBackupTipos.ToolTip = tipVoltarBkp;
            BtnVoltarBackupClonar.ToolTip = tipVoltarBkp;
            BtnVoltarBackupSync.ToolTip = tipVoltarBkp;
            BtnVoltarBackupTools.ToolTip = tipVoltarBkp;
            BtnVoltarBackupExec.Content = en ? "← Back to Start" : "← Voltar ao Início";
            BtnCancelarBackupExec.Content = en ? "Cancel" : "Cancelar";

            BtnBkpHomeBackup.Uid = "Backup";
            BtnBkpHomeSync.Uid = en ? "Sync" : "Sincronizar";
            BtnBkpHomeRestaurar.Uid = en ? "Restore" : "Restaurar";
            BtnBkpHomeClonar.Uid = en ? "Clone" : "Clonar";

            BtnBkpTipoSistema.Uid = en ? "System Backup" : "Backup do Sistema";
            BtnBkpTipoParticao.Uid = en ? "Disk / Partition" : "Disco / Partição";
            BtnBkpTipoArquivos.Uid = en ? "Files & Folders" : "Arquivos & Pastas";
            BtnBkpTipoOutlook.Uid = en ? "Outlook & E-mail" : "Outlook & E-mails";
            BtnBkpTipoDrivers.Uid = en ? "Drivers Backup" : "Backup de Drivers";
            BtnBkpTipoChaves.Uid = en ? "Keys, Wi-Fi & Bookmarks" : "Chaves, Wi-Fi & Favoritos";

            BtnClonarSistema.Uid = en ? "System Clone" : "Clonagem de Sistema";
            BtnClonarDisco.Uid = en ? "Disk Clone" : "Clonagem de Disco";
            BtnClonarParticao.Uid = en ? "Partition Clone" : "Clonagem de Partição";

            BtnSyncEspelho.Uid = en ? "Mirror Sync" : "Sincronização Espelhada";
            BtnSyncBidirecional.Uid = en ? "Two-Way Sync" : "Sincronização Bidirecional";
            BtnSyncTempoReal.Uid = en ? "Real-Time (Tray)" : "Tempo Real (Bandeja)";

            BtnToolExplorarImg.Uid = en ? "Image Explorer" : "Explorador de Imagens";
            BtnToolMidiaWinRe.Uid = en ? "Bootable WinRE USB" : "Mídia Bootável WinRE";
            BtnToolWinRe.Uid = en ? "Recovery Env (WinRE)" : "Ambiente de Recuperação";
            BtnToolLimpeza.Uid = en ? "Disk Cleanup & Storage" : "Limpeza & Armazenamento";
            BtnToolLogs.Uid = en ? "Logs Viewer" : "Visualizador de Logs";
            BtnToolDesmontar.Uid = en ? "Dismount Image" : "Desmontar Imagem";

            // Tooltips da Home Backup
            BtnBkpHomeBackup.ToolTip = en
                ? "Creates a safety copy of your Windows OS, a disk, your files, Outlook e-mails, drivers or Wi-Fi passwords."
                : "Cria uma cópia de segurança do Windows inteiro, de um disco, dos seus arquivos, e-mails do Outlook, drivers ou senhas.";
            BtnBkpHomeSync.ToolTip = en
                ? "Keeps two folders always up to date: one-way mirror, two-way sync or automatic real-time sync."
                : "Mantém duas pastas sempre iguais: espelhamento rápido, troca nos dois sentidos (bidirecional) ou automático em tempo real.";
            BtnBkpHomeRestaurar.ToolTip = en
                ? "Brings back your files, folders, Wi-Fi passwords or a Windows system image you saved earlier."
                : "Devolve seus arquivos, pastas, senhas Wi-Fi ou uma imagem do Windows que você salvou antes.";
            BtnBkpHomeClonar.ToolTip = en
                ? "Copies your entire Windows or HDD/SSD onto a new drive, ready to boot without formatting."
                : "Passa o Windows inteiro ou todo um HD/SSD para outro disco novo, pronto para ligar sem precisar formatar.";
            BtnBackupAbrirFerramentas.ToolTip = en
                ? "Extra tools: explore files inside .VHDX/.WIM images, create a WinRE recovery USB, clean disk and view logs."
                : "Ferramentas extras: abrir arquivos dentro de imagens .VHDX/.WIM, criar pendrive de recuperação, limpar o disco e ver logs.";

            // Tooltips dos 6 tipos de Backup
            BtnBkpTipoSistema.ToolTip = en
                ? "Takes a full snapshot of Windows (programs, drivers and settings) onto an external NTFS drive so you can restore everything if the PC fails."
                : "Tira uma 'foto completa' do Windows (programas, drivers e configurações) em um HD externo NTFS para restaurar tudo se o PC falhar.";
            BtnBkpTipoParticao.ToolTip = en
                ? "Saves an entire drive (like D: or C:) into a .WIM image file that you can browse or restore later."
                : "Salva uma unidade inteira (como D: ou C:) em um arquivo de imagem .WIM que pode ser aberto ou restaurado depois.";
            BtnBkpTipoArquivos.ToolTip = en
                ? "Copies the full user profile (Desktop, Documents, Pictures, Downloads, Bookmarks & Wi-Fi) or a custom folder — as Folder, .ZIP or password vault."
                : "Copia todo o perfil do usuário (Desktop, Documentos, Fotos, Downloads, Favoritos e Wi-Fi) ou uma pasta específica — em pasta, .ZIP ou cofre com senha.";
            BtnBkpTipoOutlook.ToolTip = en
                ? "Automatically finds and saves Microsoft Outlook e-mails (.PST / .OST), signatures and Thunderbird profiles."
                : "Encontra e salva automaticamente seus e-mails do Microsoft Outlook (.PST / .OST), assinaturas e contas do Thunderbird.";
            BtnBkpTipoDrivers.ToolTip = en
                ? "Saves all audio, video, Wi-Fi and network drivers before formatting so reinstalling them afterward is effortless."
                : "Guarda todos os drivers de som, vídeo, Wi-Fi e rede do PC antes de formatar, facilitando muito a reinstalação depois.";
            BtnBkpTipoChaves.ToolTip = en
                ? "Ultra-fast extraction of browser bookmarks (Chrome/Edge), saved Wi-Fi passwords and your original Windows key."
                : "Extração super rápida apenas dos sites favoritos (Chrome/Edge), senhas de redes Wi-Fi salvas e a chave original do Windows.";

            // Tooltips dos 3 modos de Clonagem
            BtnClonarSistema.ToolTip = en
                ? "Migrates your live Windows (with programs and files) onto a new SSD or HDD without formatting — ready to boot."
                : "Migra o Windows atual (com programas e arquivos) para um SSD ou HD novo sem precisar formatar — já deixa pronto para dar boot.";
            BtnClonarDisco.ToolTip = en
                ? "Makes an exact copy of an entire HDD/SSD onto another equal or larger drive, including all partitions."
                : "Faz uma cópia idêntica de um HD/SSD inteiro para outro disco igual ou maior, incluindo todas as partições.";
            BtnClonarParticao.ToolTip = en
                ? "Copies a single chosen partition (e.g., D:) onto another partition keeping folders and permissions intact."
                : "Copia apenas uma partição escolhida (ex.: D:) para outra partição, mantendo pastas e permissões intactas.";

            // Tooltips dos 3 modos de Sincronização
            BtnSyncEspelho.ToolTip = en
                ? "Makes the destination folder an exact mirror of the source: copies new files and removes files deleted from the source."
                : "Deixa a pasta de destino exatamente igual à de origem: copia o que é novo e remove no destino o que você apagou na origem.";
            BtnSyncBidirecional.ToolTip = en
                ? "Syncs in both directions (two-way): compares dates and always keeps the newest version in both folders without deleting anything."
                : "Sincroniza nos dois sentidos (ida e volta): compara as datas e mantém sempre a versão mais recente nas duas pastas sem apagar nada.";
            BtnSyncTempoReal.ToolTip = en
                ? "Watches the chosen folder while PRONTO is open or in the tray and automatically copies any new or edited file."
                : "Fica vigiando a pasta escolhida enquanto o PRONTO estiver aberto ou minimizado e copia automaticamente qualquer arquivo novo ou editado.";

            // Tooltips das 6 Ferramentas Extras
            BtnToolExplorarImg.ToolTip = en
                ? "Mounts a .VHDX or .WIM image like a normal Windows folder so you can rescue individual files."
                : "Abre um arquivo de imagem (.VHDX ou .WIM) como se fosse uma pasta normal no Windows para você resgatar arquivos individuais.";
            BtnToolMidiaWinRe.ToolTip = en
                ? "Turns a regular USB stick into bootable Windows recovery media so the PC starts even if Windows fails — with PRONTO.exe included."
                : "Transforma um pendrive comum em mídia de recuperação que liga o PC mesmo se o Windows não iniciar, já levando o PRONTO.exe junto.";
            BtnToolWinRe.ToolTip = en
                ? "Checks if Windows emergency recovery (WinRE) is enabled, lets you turn it on or reboot straight into repair mode."
                : "Mostra se a recuperação de emergência do Windows (WinRE) está ativa, permite reativá-la ou reiniciar direto na tela de reparo.";
            BtnToolLimpeza.ToolTip = en
                ? "Frees up disk space by cleaning old update leftovers (WinSxS and Windows Update) and shows free space per drive."
                : "Libera espaço apagando sobras de atualizações antigas (WinSxS e Windows Update) e mostra o resumo livre de cada disco.";
            BtnToolLogs.ToolTip = en
                ? "Displays the timestamped history of every backup, clone and sync task performed on this PC."
                : "Exibe o histórico com data e hora de todos os backups, clonagens e sincronizações já feitos neste computador.";
            BtnToolDesmontar.ToolTip = en
                ? "Safely closes and disconnects any .VHDX or .WIM image currently opened in Image Explorer."
                : "Fecha e desconecta com segurança a imagem .VHDX ou .WIM que você abriu no Explorador de Imagens.";

            // Modal Restaurar Backup
            TxtTituloModalRestaurar.Text = en ? "Restore Backup" : "Restaurar Backup";
            TxtSubtituloModalRestaurar.Text = en ? "Choose the source to recover files or system image." : "Escolha a origem da recuperação de dados ou imagem.";
            BtnRestaurarArq.Uid = ".pronto / .ZIP";
            BtnRestaurarArq.ToolTip = en
                ? "Opens a compressed (.ZIP) or password-protected (.pronto) backup file and restores everything to the user profile."
                : "Abre um arquivo de backup compactado (.ZIP) ou protegido com senha (.pronto) e devolve tudo para o perfil do usuário.";
            BtnRestaurarPasta.Uid = en ? "Backup Folder" : "Pasta de Backup";
            BtnRestaurarPasta.ToolTip = en
                ? "Restores files, bookmarks and Wi-Fi passwords from a standard backup folder saved earlier."
                : "Restaura os arquivos, favoritos e senhas Wi-Fi a partir de uma pasta comum de backup salva antes.";
            BtnRestaurarImg.Uid = en ? ".WIM / .VHDX Image" : "Imagem .WIM / .VHDX";
            BtnRestaurarImg.ToolTip = en
                ? "Applies a .WIM image to a partition or mounts a .VHDX file in Windows to recover files and system."
                : "Aplica uma imagem .WIM em uma partição ou monta um arquivo .VHDX no Windows para recuperar arquivos e sistema.";

            // Atualiza legendas atuais da aba Backup
            _ilustracaoBackupAtiva = string.Empty;
            AtualizarIlustracaoHomeBackup("DEFAULT");
            BtnBackupTipo_MouseLeave(this, null!);

            // =====================================================================
            // 7. MODAIS RAIO-X PROFUNDO & RADAR LAN INTELIGENTE
            // =====================================================================
            TxtTituloRaioX.Text = en ? "Network X-Ray" : "Raio-X de Conexão";
            TxtSubtituloRaioX.Text = en
                ? "Deep diagnosis: physical link, loss/jitter, HTTPS/proxy, DNS and route hops."
                : "Diagnóstico profundo: link físico, perda/jitter, HTTPS/proxy, DNS e saltos de rota.";
            BtnCopiarResumoRaioX.Content = en ? "Copy Summary" : "Copiar Resumo";
            BtnSalvarRelatorioRaioX.Content = en ? "Save .TXT" : "Salvar .TXT";
            BtnExecutarRaioXRede.Content = en ? "Re-run X-Ray" : "Refazer Raio-X";
            TxtNoPlacaTitulo.Text = en ? "ADAPTER / LINK" : "PLACA / LINK";
            TxtNoDnsTitulo.Text = "DNS / HTTPS";
            TxtRaioXColLinkTitulo.Text = en ? "PHYSICAL LAYER / LINK" : "CAMADA FÍSICA / LINK";
            TxtRaioXColEstabTitulo.Text = en ? "STABILITY (LOSS / JITTER)" : "ESTABILIDADE (PERDA / JITTER)";
            TxtRaioXColSegTitulo.Text = "HTTPS • PROXY • IPV6 / CGNAT";
            TxtRaioXRotaTitulo.Text = en ? "ROUTE TRACE (FIRST 5 HOPS → 1.1.1.1)" : "RASTREIO DE ROTA (PRIMEIROS 5 SALTOS → 1.1.1.1)";
            BtnFecharRaioX.Content = en ? "Close" : "Fechar";

            TxtTituloRadarLan.Text = en ? "Smart LAN Radar" : "Radar LAN Inteligente";
            BtnExportarRadarCsv.Content = en ? "Export CSV" : "Exportar CSV";
            BtnReescanearRadar.Content = en ? "Rescan" : "Reescanear";
            TxtPlaceholderBuscaRadar.Text = en
                ? "Filter by IP, hostname, MAC or vendor..."
                : "Filtrar por IP, nome, MAC ou fabricante...";
            RbRadarTodos.Content = en ? "All" : "Todos";
            RbRadarPcs.Content = "PCs";
            RbRadarImp.Content = en ? "Printers" : "Impressoras";
            RbRadarWebCam.Content = en ? "Web / Cams" : "Web / Câmeras";
            BtnFecharRadarLan.Content = en ? "Close" : "Fechar";
        }
    }
}
