using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace program1_0
{
    public partial class MainWindow
    {
        private string _modoBackupSelecionado = "ARQUIVOS";
        private string _pastaOrigemCustomBackup = string.Empty;
        private string _arquivoImagemRestaurar = string.Empty;
        private string _ilustracaoBackupAtiva = "DEFAULT";
        private string _modoModalInfoFerr = "LOGS";
        private bool _tarefaBackupCustomEmExecucao = false;
        private CancellationTokenSource? _ctsBackupExec;
        private readonly RealtimeSyncWatcher _syncTempoReal = new();

        // =========================================================================
        // 1. ILUSTRAÇÕES DINÂMICAS NO HOVER (ESTÁGIO 1 — ESTILO VÍDEO)
        // =========================================================================
        private void BtnBackupHome_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is FrameworkElement el && el.Tag is string tag)
                AtualizarIlustracaoHomeBackup(tag);
        }

        private void BtnBackupHome_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
            => AtualizarIlustracaoHomeBackup("DEFAULT");

        private void AtualizarIlustracaoHomeBackup(string chave)
        {
            if (string.Equals(_ilustracaoBackupAtiva, chave, StringComparison.Ordinal))
                return;

            _ilustracaoBackupAtiva = chave;

            IlustBkpPadrao.Visibility = chave == "DEFAULT" ? Visibility.Visible : Visibility.Collapsed;
            IlustBkpBackup.Visibility = chave == "BACKUP" ? Visibility.Visible : Visibility.Collapsed;
            IlustBkpSincronizar.Visibility = chave == "SYNC" ? Visibility.Visible : Visibility.Collapsed;
            IlustBkpRestaurar.Visibility = chave == "RESTORE" ? Visibility.Visible : Visibility.Collapsed;
            IlustBkpClonar.Visibility = chave == "CLONAR" ? Visibility.Visible : Visibility.Collapsed;

            bool en = _idiomaIngles;
            TxtBackupHeroLegenda.Text = chave switch
            {
                "BACKUP" => en ? "Back up your OS, disks, partitions, Outlook e-mails, drivers or files." : "Faz backup do sistema, discos, partições, Outlook, drivers ou arquivos.",
                "SYNC" => en ? "Sync files in real time, mirrored or two-way between folders." : "Sincroniza arquivos em tempo real, espelhado ou bidirecional.",
                "RESTORE" => en ? "Recover files or system from .WIM, .VHDX, .ZIP, .pronto or folders." : "Restaura dados ou sistema a partir de imagens, .pronto, .ZIP ou pastas.",
                "CLONAR" => en ? "Clone your Windows OS, full disk or partition without formatting." : "Clona seu sistema Windows, disco inteiro ou partição sem formatar.",
                _ => en ? "Create your first backup, clone or sync task." : "Crie sua primeira tarefa de backup ou sincronização."
            };

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            PalcoIlustracaoBackup.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            OffsetIlustracaoBackup.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, 0.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
            TxtBackupHeroLegenda.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }

        // =========================================================================
        // 2. NAVEGAÇÃO ENTRE ESTÁGIOS (HOME / BACKUP / CLONAR / SYNC / FERRAMENTAS / EXEC)
        // =========================================================================
        private void ExibirEstagioBackup(Grid alvo)
        {
            Grid[] estagios = { BackupTelaHome, BackupTelaTipos, BackupTelaClonar, BackupTelaSync, BackupTelaFerramentas, BackupTelaExecucao };
            foreach (var g in estagios)
                g.Visibility = ReferenceEquals(g, alvo) ? Visibility.Visible : Visibility.Collapsed;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            alvo.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });

            if (ReferenceEquals(alvo, BackupTelaHome))
                AtualizarIlustracaoHomeBackup("DEFAULT");
        }

        private void BtnBackupIrTipos_Click(object sender, RoutedEventArgs e)
            => ExibirEstagioBackup(BackupTelaTipos);

        private void BtnBackupIrClonar_Click(object sender, RoutedEventArgs e)
            => ExibirEstagioBackup(BackupTelaClonar);

        private void BtnBackupIrSync_Click(object sender, RoutedEventArgs e)
            => ExibirEstagioBackup(BackupTelaSync);

        private void BtnBackupIrFerramentas_Click(object sender, RoutedEventArgs e)
            => ExibirEstagioBackup(BackupTelaFerramentas);

        private void BtnBackupVoltarHome_Click(object sender, RoutedEventArgs e)
        {
            if (_tarefaBackupCustomEmExecucao)
                return;
            ExibirEstagioBackup(BackupTelaHome);
        }

        private void BtnBackupTipo_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string tag)
                return;

            bool en = _idiomaIngles;
            string texto = tag switch
            {
                "SISTEMA" => en ? "Creates a complete Windows OS image (VHDX via wbadmin/VSS) on an NTFS drive." : "Cria uma imagem completa do Windows (VHDX via wbadmin/VSS) em partição NTFS.",
                "PARTICAO" => en ? "Captures any disk partition into a mountable, restorable .WIM image." : "Captura qualquer partição em imagem .WIM montável e restaurável.",
                "ARQUIVOS" => en ? "Backs up full user profile or custom folder (Folder, .ZIP or AES-256 .pronto)." : "Salva perfil completo ou pasta personalizada (Pasta, .ZIP ou Cofre AES-256).",
                "OUTLOOK" => en ? "Finds and saves Outlook .PST/.OST files, signatures and Thunderbird profiles." : "Localiza e salva arquivos .PST/.OST do Outlook, assinaturas e perfis Thunderbird.",
                "DRIVERS" => en ? "Exports all installed Windows drivers via pnputil for instant post-format restore." : "Exporta todos os drivers instalados do Windows via pnputil para pós-formatação.",
                "CHAVES" => en ? "Saves Chrome/Edge bookmarks, Wi-Fi passwords and Windows Product Key." : "Extrai Favoritos (Chrome/Edge), Senhas Wi-Fi e Chave do Windows.",
                "CLONAR_SISTEMA" => en ? "Migrates live Windows (VSS + GPT/UEFI + bcdboot) to a new SSD/HDD without formatting." : "Migra o Windows em uso (VSS + GPT/UEFI + bcdboot) para outro SSD/HD sem formatar.",
                "CLONAR_DISCO" => en ? "Clones an entire HDD/SSD (sector-by-sector for secondary drives or VSS for OS)." : "Copia o HD/SSD inteiro (setor-a-setor em discos secundários ou VSS no disco do SO).",
                "CLONAR_PARTICAO" => en ? "Clones a specific partition preserving NTFS permissions (VSS supported)." : "Clona uma partição específica preservando permissões NTFS (com suporte a VSS).",
                "SYNC_ESPELHO" => en ? "One-way mirror sync (robocopy /MIR): keeps destination identical to source." : "Sincronização espelhada (robocopy /MIR): mantém o destino idêntico à origem.",
                "SYNC_BIDIRECIONAL" => en ? "Two-way sync: compares timestamps and keeps the newest files on both sides." : "Sincronização bidirecional (ida e volta): mantém sempre a versão mais recente nos dois lados.",
                "SYNC_TEMPOREAL" => en ? "Real-time FileSystemWatcher: mirrors edits automatically while PRONTO runs in tray." : "Monitor em tempo real: replica alterações automaticamente enquanto o PRONTO estiver aberto/bandeja.",
                "TOOL_EXPLORAR" => en ? "Mounts .VHDX/.VHD or .WIM images read-only and opens Explorer to rescue files." : "Monta imagens .VHDX/.VHD ou .WIM em modo leitura e abre no Explorer para resgatar arquivos.",
                "TOOL_MIDIA_WINRE" => en ? "Creates a bootable WinRE recovery USB drive and copies PRONTO.exe onto it." : "Cria um pendrive bootável de recuperação WinRE e inclui o PRONTO.exe nele.",
                "TOOL_WINRE" => en ? "Inspects Windows Recovery Environment status, enables WinRE or reboots into it." : "Verifica status do Ambiente de Recuperação (WinRE), ativa ou reinicia direto nele.",
                "TOOL_LIMPEZA" => en ? "Cleans WinSxS components (DISM), Windows Update cache and shows storage summary." : "Limpeza profunda de WinSxS (DISM), cache do Windows Update e resumo de discos.",
                "TOOL_LOGS" => en ? "Shows timestamped history of backup, clone and sync tasks (%LOCALAPPDATA%\\PRONTO\\logs)." : "Exibe o histórico detalhado das tarefas salvo em %LOCALAPPDATA%\\PRONTO\\logs.",
                "TOOL_DESMONTAR" => en ? "Safely dismounts any .VHDX or .WIM image currently mounted by PRONTO." : "Desmonta com segurança a imagem .VHDX ou .WIM montada pelo Explorador.",
                _ => string.Empty
            };

            if (tag.StartsWith("CLONAR_")) TxtBackupClonarLegenda.Text = texto;
            else if (tag.StartsWith("SYNC_")) TxtBackupSyncLegenda.Text = texto;
            else if (tag.StartsWith("TOOL_")) TxtBackupToolsLegenda.Text = texto;
            else TxtBackupTiposLegenda.Text = texto;
        }

        private void BtnBackupTipo_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            bool en = _idiomaIngles;
            TxtBackupTiposLegenda.Text = en ? "Start your safe data journey." : "Comece sua jornada de dados seguros.";
            TxtBackupClonarLegenda.Text = en ? "Choose a cloning mode to migrate your OS or data." : "Escolha o tipo de clonagem para migrar seus dados ou sistema.";
            TxtBackupSyncLegenda.Text = en ? "Choose a folder synchronization mode." : "Escolha o modo de sincronização entre pastas.";
            TxtBackupToolsLegenda.Text = en ? "Image explorer, bootable WinRE USB, recovery, cleanup and logs." : "Ferramentas avançadas de imagem, mídia bootável, recuperação e logs.";
        }

        // =========================================================================
        // 3. MODAL ESCURO DE RESTAURAÇÃO (ZERO MESSAGEBOX BRANCA!)
        // =========================================================================
        private void BtnBackupAbrirModalRestaurar_Click(object sender, RoutedEventArgs e)
            => AbrirModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);

        private void FecharModalRestaurarBackup_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);

        private async void BtnRestaurarArquivoCompactado_Click(object sender, RoutedEventArgs e)
        {
            FecharModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);
            PrepararTelaExecucaoRestauracao("Restaurar Arquivo (.pronto / .ZIP)");
            await ExecutarRestauracaoModoAsync(isArquivo: true);
        }

        private async void BtnRestaurarPastaAberta_Click(object sender, RoutedEventArgs e)
        {
            FecharModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);
            PrepararTelaExecucaoRestauracao("Restaurar Pasta de Backup");
            await ExecutarRestauracaoModoAsync(isArquivo: false);
        }

        private async void BtnRestaurarImagemSistema_Click(object sender, RoutedEventArgs e)
        {
            FecharModalFluido(ModalRestaurarBackup, EscalaModalRestaurarBackup);

            var ofd = new OpenFileDialog
            {
                Title = "Selecione a imagem de backup (.WIM ou .VHDX)",
                Filter = "Imagens de Backup (*.wim;*.vhdx;*.vhd)|*.wim;*.vhdx;*.vhd"
            };
            if (ofd.ShowDialog() != true)
                return;

            string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
            if (ext is ".vhdx" or ".vhd")
            {
                try
                {
                    var m = await BackupEngineService.MontarImagemParaExploracaoAsync(ofd.FileName, _ => { });
                    MostrarToast("Imagem VHDX montada", $"Unidade {m.PontoMontagem} aberta no Explorer para recuperação.", TipoToast.Sucesso, 5000);
                }
                catch (Exception ex)
                {
                    MostrarToast("Falha ao abrir VHDX", ex.Message, TipoToast.Erro, 4500);
                }
                return;
            }

            _arquivoImagemRestaurar = ofd.FileName;
            await AbrirConfiguracaoBackupModoAsync("RESTAURAR_WIM");
        }

        private void PrepararTelaExecucaoRestauracao(string titulo)
        {
            TxtBackupExecIcone.Text = "\uE777";
            TxtBackupExecTitulo.Text = titulo;
            BarraProgressoBackup.IsIndeterminate = false;
            BarraProgressoBackup.Value = 0;
            BarraProgressoBackup.Visibility = Visibility.Collapsed;
            BtnCancelarBackupExec.Visibility = Visibility.Collapsed;
            BtnVoltarBackupExec.Visibility = Visibility.Visible;
            ExibirEstagioBackup(BackupTelaExecucao);
        }

        // =========================================================================
        // 4. MODAL COMPACTO DE CONFIGURAÇÃO (ADAPTADO A CADA MODO)
        // =========================================================================
        private async void BtnBackupEscolherTipo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement el && el.Tag is string modo)
                await AbrirConfiguracaoBackupModoAsync(modo);
        }

        private async Task AbrirConfiguracaoBackupModoAsync(string modo)
        {
            _modoBackupSelecionado = modo;

            PainelModalBkpOrigem.Visibility = Visibility.Collapsed;
            PainelModalBkpPastaOrigem.Visibility = Visibility.Collapsed;
            PainelModalBkpDiscoOrigem.Visibility = Visibility.Collapsed;
            PainelModalBkpDiscoDestino.Visibility = Visibility.Collapsed;
            PainelModalBkpDestinoPadrao.Visibility = Visibility.Collapsed;
            PainelModalBkpFormato.Visibility = Visibility.Collapsed;
            PainelModalBkpNome.Visibility = Visibility.Collapsed;
            TxtAvisoDestrutivoBkp.Visibility = Visibility.Collapsed;

            RbBkpFmtPasta.IsChecked = true;
            TxtAvisoDestrutivoBkp.Text = string.Empty;

            switch (modo)
            {
                case "SISTEMA":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "System Image Backup" : "Backup do Sistema";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles
                        ? "Choose the source Windows drive (live OS or client USB drive) and the destination drive."
                        : "Escolha o HD/partição com o Windows (sistema atual ou HD de cliente) e onde salvar a imagem.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Create System Image" : "Criar Imagem do Sistema";
                    TxtLabelDiscoOrigem.Text = _idiomaIngles ? "HD / SOURCE SYSTEM (TO BACK UP)" : "HD / SISTEMA DE ORIGEM (O QUE SERÁ SALVO)";
                    var volsSis = BackupEngineService.ListarVolumesParticoes()
                        .OrderByDescending(v => v.EhSistema)
                        .ThenByDescending(v => v.ContemWindows)
                        .ToList();
                    CmbDiscoOrigemBkp.ItemsSource = volsSis;
                    if (volsSis.Count > 0) CmbDiscoOrigemBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;

                    // Pré-seleciona automaticamente um destino diferente da origem (evita apontar C: → C:)
                    if (volsSis.Count > 0 && CmbDestinoBackup.Items.Count > 0)
                    {
                        string letraOrig = volsSis[0].Letra + ":";
                        for (int idx = 0; idx < CmbDestinoBackup.Items.Count; idx++)
                        {
                            if (CmbDestinoBackup.Items[idx] is UnidadeArmazenamentoInfo u
                                && !u.LetraOuId.StartsWith(letraOrig, StringComparison.OrdinalIgnoreCase))
                            {
                                CmbDestinoBackup.SelectedIndex = idx;
                                break;
                            }
                        }
                    }
                    break;

                case "PARTICAO":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Disk / Partition Backup (.WIM)" : "Backup de Disco / Partição (.WIM)";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Captures the selected volume into a restorable .WIM image." : "Captura o volume escolhido em uma imagem .WIM restaurável.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Capture Partition" : "Capturar Partição";
                    TxtLabelDiscoOrigem.Text = "PARTIÇÃO DE ORIGEM";
                    CmbDiscoOrigemBkp.ItemsSource = BackupEngineService.ListarVolumesParticoes();
                    if (CmbDiscoOrigemBkp.Items.Count > 0) CmbDiscoOrigemBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    PainelModalBkpNome.Visibility = Visibility.Visible;
                    break;

                case "ARQUIVOS":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Files & Profile Backup" : "Backup de Arquivos & Perfil";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Choose profile (or custom folder) and output format (Folder, .ZIP or AES-256)." : "Escolha o perfil (ou pasta avulsa) e o formato: Pasta, .ZIP ou Cofre AES-256.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Start Backup" : "Iniciar Backup";
                    TxtLabelPastaOrigemCustom.Text = "PASTA AVULSA (OPCIONAL — VAZIO USA O PERFIL ACIMA)";
                    _pastaOrigemCustomBackup = string.Empty;
                    TxtPastaOrigemCustom.Text = "Usar perfil selecionado acima...";
                    PainelModalBkpOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpPastaOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    PainelModalBkpFormato.Visibility = Visibility.Visible;
                    PainelModalBkpNome.Visibility = Visibility.Visible;
                    break;

                case "OUTLOOK":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Outlook & E-mail Backup" : "Backup do Outlook & E-mails";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Saves .PST, .OST, Outlook signatures and Thunderbird profiles." : "Salva arquivos .PST, .OST, assinaturas do Outlook e perfis Thunderbird.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Backup E-mails" : "Salvar E-mails";
                    PainelModalBkpOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    PainelModalBkpNome.Visibility = Visibility.Visible;
                    break;

                case "DRIVERS":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Windows Drivers Backup" : "Backup de Drivers";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Exports all installed third-party drivers via pnputil." : "Exporta todos os drivers instalados via pnputil para pós-formatação.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Export Drivers" : "Exportar Drivers";
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    PainelModalBkpNome.Visibility = Visibility.Visible;
                    break;

                case "CHAVES":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Keys, Wi-Fi & Bookmarks" : "Chaves, Wi-Fi & Favoritos";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Saves Chrome/Edge bookmarks, Wi-Fi keys and Windows license key." : "Salva favoritos Chrome/Edge, senhas Wi-Fi e chave do Windows.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Extract Now" : "Extrair Agora";
                    PainelModalBkpOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    PainelModalBkpFormato.Visibility = Visibility.Visible;
                    PainelModalBkpNome.Visibility = Visibility.Visible;
                    break;

                case "CLONAR_SISTEMA":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "OS Migration Clone" : "Clonagem de Sistema";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Clones live Windows (C:) via VSS + GPT/UEFI + bcdboot onto the target SSD/HDD." : "Clona o Windows atual (C:) via VSS + GPT/UEFI + bcdboot no SSD/HD escolhido.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Clone Windows" : "Clonar Sistema";
                    TxtLabelDiscoDestino.Text = "SSD / HD DE DESTINO (TODOS OS DADOS SERÃO APAGADOS)";
                    var discosSis = (await BackupEngineService.ListarDiscosFisicosAsync()).Where(d => !d.EhSistema).ToList();
                    CmbDiscoDestinoBkp.ItemsSource = discosSis;
                    if (discosSis.Count > 0) CmbDiscoDestinoBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoDestino.Visibility = Visibility.Visible;
                    TxtAvisoDestrutivoBkp.Text = "Atenção: o disco de destino será limpo e particionado em GPT/UEFI antes da clonagem do Windows.";
                    TxtAvisoDestrutivoBkp.Visibility = Visibility.Visible;
                    break;

                case "CLONAR_DISCO":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Full Disk Clone" : "Clonagem de Disco";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Copies the entire source HDD/SSD to the target disk." : "Copia o disco de origem inteiro para o disco de destino.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Clone Disk" : "Clonar Disco";
                    TxtLabelDiscoOrigem.Text = "DISCO DE ORIGEM";
                    TxtLabelDiscoDestino.Text = "DISCO DE DESTINO (SERÁ APAGADO)";
                    var todosDiscos = await BackupEngineService.ListarDiscosFisicosAsync();
                    CmbDiscoOrigemBkp.ItemsSource = todosDiscos;
                    CmbDiscoDestinoBkp.ItemsSource = todosDiscos.Where(d => !d.EhSistema).ToList();
                    if (CmbDiscoOrigemBkp.Items.Count > 0) CmbDiscoOrigemBkp.SelectedIndex = 0;
                    if (CmbDiscoDestinoBkp.Items.Count > 0) CmbDiscoDestinoBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDiscoDestino.Visibility = Visibility.Visible;
                    TxtAvisoDestrutivoBkp.Text = "Atenção: todos os dados existentes no disco de destino serão apagados definitivamente.";
                    TxtAvisoDestrutivoBkp.Visibility = Visibility.Visible;
                    break;

                case "CLONAR_PARTICAO":
                    TxtTituloModalConfigBkp.Text = _idiomaIngles ? "Partition Clone" : "Clonagem de Partição";
                    TxtSubtituloModalConfigBkp.Text = _idiomaIngles ? "Clones the source partition onto the target partition preserving NTFS permissions." : "Clona a partição de origem sobre a partição de destino preservando permissões NTFS.";
                    BtnConfirmarConfigBackup.Content = _idiomaIngles ? "Clone Partition" : "Clonar Partição";
                    TxtLabelDiscoOrigem.Text = "PARTIÇÃO DE ORIGEM";
                    TxtLabelDiscoDestino.Text = "PARTIÇÃO DE DESTINO";
                    var vols = BackupEngineService.ListarVolumesParticoes();
                    CmbDiscoOrigemBkp.ItemsSource = vols;
                    CmbDiscoDestinoBkp.ItemsSource = vols.Where(v => !v.EhSistema).ToList();
                    if (CmbDiscoOrigemBkp.Items.Count > 0) CmbDiscoOrigemBkp.SelectedIndex = 0;
                    if (CmbDiscoDestinoBkp.Items.Count > 0) CmbDiscoDestinoBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDiscoDestino.Visibility = Visibility.Visible;
                    TxtAvisoDestrutivoBkp.Text = "Atenção: a partição de destino será espelhada exatamente igual à origem.";
                    TxtAvisoDestrutivoBkp.Visibility = Visibility.Visible;
                    break;

                case "SYNC_ESPELHO":
                case "SYNC_BIDIRECIONAL":
                case "SYNC_TEMPOREAL":
                    TxtTituloModalConfigBkp.Text = modo == "SYNC_BIDIRECIONAL"
                        ? (_idiomaIngles ? "Two-Way Sync" : "Sincronização Bidirecional")
                        : (modo == "SYNC_TEMPOREAL"
                            ? (_idiomaIngles ? "Real-Time Sync" : "Sincronização em Tempo Real")
                            : (_idiomaIngles ? "Mirror Sync" : "Sincronização Espelhada"));
                    TxtSubtituloModalConfigBkp.Text = modo == "SYNC_TEMPOREAL"
                        ? "Monitora a pasta de origem continuamente enquanto o PRONTO estiver aberto."
                        : "Selecione a pasta de origem e o destino para sincronizar.";
                    BtnConfirmarConfigBackup.Content = modo == "SYNC_TEMPOREAL" ? "Ativar Tempo Real" : "Sincronizar Agora";
                    TxtLabelPastaOrigemCustom.Text = "PASTA DE ORIGEM";
                    if (string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup))
                        TxtPastaOrigemCustom.Text = "Nenhuma pasta selecionada...";
                    PainelModalBkpPastaOrigem.Visibility = Visibility.Visible;
                    PainelModalBkpDestinoPadrao.Visibility = Visibility.Visible;
                    break;

                case "RESTAURAR_WIM":
                    TxtTituloModalConfigBkp.Text = "Restaurar Imagem .WIM";
                    TxtSubtituloModalConfigBkp.Text = $"Arquivo: {Path.GetFileName(_arquivoImagemRestaurar)}";
                    BtnConfirmarConfigBackup.Content = "Aplicar Imagem";
                    TxtLabelDiscoDestino.Text = "PARTIÇÃO DE DESTINO (FORA DO WINDOWS EM USO)";
                    var volsDest = BackupEngineService.ListarVolumesParticoes().Where(v => !v.EhSistema).ToList();
                    CmbDiscoDestinoBkp.ItemsSource = volsDest;
                    if (volsDest.Count > 0) CmbDiscoDestinoBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoDestino.Visibility = Visibility.Visible;
                    break;

                case "TOOL_MIDIA_WINRE":
                    TxtTituloModalConfigBkp.Text = "Mídia Bootável WinRE";
                    TxtSubtituloModalConfigBkp.Text = "Cria pendrive de recuperação oficial do Windows + PRONTO.exe.";
                    BtnConfirmarConfigBackup.Content = "Criar Pendrive Bootável";
                    TxtLabelDiscoDestino.Text = "PENDRIVE USB DE DESTINO (SERÁ FORMATADO)";
                    var usbs = (await BackupEngineService.ListarDiscosFisicosAsync()).Where(d => !d.EhSistema).ToList();
                    CmbDiscoDestinoBkp.ItemsSource = usbs;
                    if (usbs.Count > 0) CmbDiscoDestinoBkp.SelectedIndex = 0;
                    PainelModalBkpDiscoDestino.Visibility = Visibility.Visible;
                    TxtAvisoDestrutivoBkp.Text = "Atenção: o pendrive selecionado será formatado em FAT32 bootável (PRONTO_RE).";
                    TxtAvisoDestrutivoBkp.Visibility = Visibility.Visible;
                    break;
            }

            AtualizarEspacoLivreDestinoBackup();
            AbrirModalFluido(ModalConfigBackup, EscalaModalConfigBackup);
        }

        private void FecharModalConfigBackup_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalConfigBackup, EscalaModalConfigBackup);

        private void BtnEscolherPastaOrigemCustom_Click(object sender, RoutedEventArgs e)
        {
            using var dlg = new Forms.FolderBrowserDialog
            {
                Description = "Selecione a pasta de origem",
                UseDescriptionForTitle = true
            };
            if (dlg.ShowDialog() == Forms.DialogResult.OK && Directory.Exists(dlg.SelectedPath))
            {
                _pastaOrigemCustomBackup = dlg.SelectedPath;
                TxtPastaOrigemCustom.Text = dlg.SelectedPath;
            }
        }

        // =========================================================================
        // 5. EXECUÇÃO UNIFICADA DE TODAS AS TAREFAS
        // =========================================================================
        private async void BtnConfirmarConfigBackup_Click(object sender, RoutedEventArgs e)
        {
            // Confirmação extra em modal escuro do PRONTO para tarefas destrutivas ou demoradas
            if (_modoBackupSelecionado is "CLONAR_SISTEMA" or "CLONAR_DISCO" or "CLONAR_PARTICAO" or "TOOL_MIDIA_WINRE")
            {
                string alvoDesc = CmbDiscoDestinoBkp.SelectedItem?.ToString() ?? "destino";
                FecharModalFluido(ModalConfigBackup, EscalaModalConfigBackup);
                bool confirmar = await ConfirmarRotinaDemoradaAsync(
                    "Confirmação de Segurança • Rotina Demorada",
                    "Safety Confirmation • Long Operation",
                    $"Esta operação vai sobrescrever os dados de:\n{alvoDesc}\n\n" +
                    "Atenção: clonagens e criação de mídia costumam demorar (especialmente em HD mecânico ou USB 2.0). Deseja continuar?",
                    $"This operation will overwrite all data on:\n{alvoDesc}\n\n" +
                    "Note: cloning and bootable media creation can take a while (especially on mechanical HDDs or USB 2.0). Continue?");
                if (!confirmar)
                    return;
            }
            else if (_modoBackupSelecionado is "SISTEMA" or "PARTICAO")
            {
                FecharModalFluido(ModalConfigBackup, EscalaModalConfigBackup);
                bool confirmar = await ConfirmarRotinaDemoradaAsync(
                    "Rotina Demorada • Imagem do Sistema / Partição",
                    "Long Operation • System / Partition Image",
                    "A criação de imagem completa (.VHDX ou .WIM) costuma demorar bastante dependendo do tamanho ocupado.\n\n" +
                    "• Em SSD costuma levar de 10 a 20 minutos.\n" +
                    "• Em HD mecânico (ex.: 1 TB) pode levar de 25 a 60 minutos.\n\n" +
                    "Deseja iniciar agora?",
                    "Creating a full image (.VHDX or .WIM) can take a while depending on used space.\n\n" +
                    "• On an SSD it usually takes 10–20 minutes.\n" +
                    "• On a mechanical HDD (e.g. 1 TB) it can take 25–60 minutes.\n\n" +
                    "Start now?");
                if (!confirmar)
                    return;
            }
            else
            {
                FecharModalFluido(ModalConfigBackup, EscalaModalConfigBackup);
            }

            // Modos que utilizam o motor nativo de perfil + ZIP/AES-256 (.pronto)
            if ((_modoBackupSelecionado == "ARQUIVOS" && string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup))
                || _modoBackupSelecionado == "CHAVES")
            {
                bool incluirPastas = _modoBackupSelecionado == "ARQUIVOS";
                ChkBkpDesktop.IsChecked = incluirPastas;
                ChkBkpDocumentos.IsChecked = incluirPastas;
                ChkBkpImagens.IsChecked = incluirPastas;
                ChkBkpDownloads.IsChecked = incluirPastas;
                ChkBkpVideos.IsChecked = false;
                ChkBkpNavegadores.IsChecked = true;
                ChkBkpChaveWindows.IsChecked = true;
                ChkBkpWifi.IsChecked = true;

                ChkCompactarZip.IsChecked = RbBkpFmtZip.IsChecked == true;
                ChkProtegerSenhaBackup.IsChecked = RbBkpFmtPronto.IsChecked == true;

                TxtBackupExecIcone.Text = RbBkpFmtPronto.IsChecked == true ? "\uE72E" : "\uE896";
                TxtBackupExecTitulo.Text = TxtTituloModalConfigBkp.Text;
                BarraProgressoBackup.IsIndeterminate = false;
                BarraProgressoBackup.Visibility = Visibility.Visible;
                BarraProgressoBackup.Value = 10;
                BtnCancelarBackupExec.Visibility = Visibility.Collapsed;
                BtnVoltarBackupExec.Visibility = Visibility.Visible;
                ExibirEstagioBackup(BackupTelaExecucao);

                BackupEngineService.RegistrarLog("BACKUP_" + _modoBackupSelecionado, "Iniciada tarefa de backup do perfil.");
                BtnIniciarBackup_Click(sender, e);
                return;
            }

            // Sincronização em Tempo Real (ativa monitor contínuo sem bloquear tela)
            if (_modoBackupSelecionado == "SYNC_TEMPOREAL")
            {
                if (string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup) || !Directory.Exists(_pastaOrigemCustomBackup))
                {
                    MostrarToast("Origem obrigatória", "Selecione a pasta de origem para monitorar.", TipoToast.Aviso);
                    return;
                }
                if (CmbDestinoBackup.SelectedItem is not UnidadeArmazenamentoInfo destRt)
                {
                    MostrarToast("Destino obrigatório", "Escolha a unidade ou pasta de destino.", TipoToast.Aviso);
                    return;
                }

                string pastaDestRt = Path.Combine(destRt.LetraOuId, "SyncLive_" + new DirectoryInfo(_pastaOrigemCustomBackup).Name);
                _syncTempoReal.Iniciar(_pastaOrigemCustomBackup, pastaDestRt, msg =>
                {
                    Dispatcher.BeginInvoke(() => TxtSyncTempoRealStatus.Text = msg);
                });

                TxtSyncTempoRealStatus.Text = $"Tempo real: {_syncTempoReal.Resumo}";
                BannerSyncTempoReal.Visibility = Visibility.Visible;
                ExibirEstagioBackup(BackupTelaHome);
                MostrarToast("Sincronização em Tempo Real ativa", $"Monitorando {_syncTempoReal.Resumo}", TipoToast.Sucesso, 4500);
                return;
            }

            await ExecutarTarefaAvancadaAsync(_modoBackupSelecionado);
        }

        private void BtnPararSyncTempoReal_Click(object sender, RoutedEventArgs e)
        {
            _syncTempoReal.Parar();
            BannerSyncTempoReal.Visibility = Visibility.Collapsed;
            MostrarToast("Sincronização parada", "O monitor em tempo real foi encerrado.", TipoToast.Info);
        }

        private void BtnCancelarBackupExec_Click(object sender, RoutedEventArgs e)
        {
            _ctsBackupExec?.Cancel();
            TxtStatusBackupPrincipal.Text = "Cancelando operação...";
        }

        private void DefinirAnimacaoExecBackup(bool ativa, bool sucesso = true)
        {
            if (ativa)
            {
                var corAtivo = CorCiano;
                TxtBackupExecIcone.Foreground = new SolidColorBrush(corAtivo);
                GlowIconeExecBackup.Color = corAtivo;

                AnelExecBackup.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)));
                RotExecBackup.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1100))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });

                var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
                EscalaIconeExecBackup.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.12, TimeSpan.FromMilliseconds(950))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = ease
                });
                EscalaIconeExecBackup.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.12, TimeSpan.FromMilliseconds(950))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = ease
                });
                FloatIconeExecBackup.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.5, 2.5, TimeSpan.FromMilliseconds(950))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = ease
                });
            }
            else
            {
                AnelExecBackup.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(200)));
                RotExecBackup.BeginAnimation(RotateTransform.AngleProperty, null);
                EscalaIconeExecBackup.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                EscalaIconeExecBackup.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                FloatIconeExecBackup.BeginAnimation(TranslateTransform.YProperty, null);
                EscalaIconeExecBackup.ScaleX = 1.0;
                EscalaIconeExecBackup.ScaleY = 1.0;
                FloatIconeExecBackup.Y = 0.0;

                var corFinal = sucesso ? CorVerde : CorVermelho;
                TxtBackupExecIcone.Foreground = new SolidColorBrush(corFinal);
                GlowIconeExecBackup.Color = corFinal;
            }
        }

        private async Task ExecutarTarefaAvancadaAsync(string modo)
        {
            if (_tarefaBackupCustomEmExecucao) return;
            _tarefaBackupCustomEmExecucao = true;
            _ctsBackupExec = new CancellationTokenSource();
            var ct = _ctsBackupExec.Token;

            BtnVoltarBackupExec.Visibility = Visibility.Collapsed;
            BtnCancelarBackupExec.Visibility = Visibility.Visible;
            BarraProgressoBackup.Visibility = Visibility.Visible;
            BarraProgressoBackup.IsIndeterminate = false;
            BarraProgressoBackup.Value = 5;

            TxtBackupExecIcone.Text = modo.StartsWith("CLONAR") ? "\uEDA2"
                : (modo.StartsWith("SYNC") ? "\uE895"
                : (modo == "TOOL_MIDIA_WINRE" ? "\uE88E"
                : (modo == "TOOL_LIMPEZA" ? "\uEA99" : "\uE896")));
            TxtBackupExecTitulo.Text = modo == "TOOL_LIMPEZA"
                ? (_idiomaIngles ? "Disk Cleanup & WinSxS" : "Limpeza Profunda & WinSxS")
                : TxtTituloModalConfigBkp.Text;
            ExibirEstagioBackup(BackupTelaExecucao);
            DefinirAnimacaoExecBackup(true);

            var swExec = Stopwatch.StartNew();
            var timerExec = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timerExec.Tick += (ts, te) =>
            {
                TxtArquivoAtualBackup.Text = _idiomaIngles
                    ? $"Elapsed: {swExec.Elapsed:mm\\:ss}  •  Working (process active)"
                    : $"Tempo decorrido: {swExec.Elapsed:mm\\:ss}  •  Trabalhando (processo ativo)";
            };
            TxtArquivoAtualBackup.Text = _idiomaIngles
                ? "Elapsed: 00:00  •  Working (process active)"
                : "Tempo decorrido: 00:00  •  Trabalhando (processo ativo)";
            timerExec.Start();

            bool concluiuComSucesso = false;

            Action<string> reportarStatus = s => Dispatcher.Invoke(() =>
            {
                TxtStatusBackupPrincipal.Text = s;
            });
            Action<int> reportarPct = p => Dispatcher.Invoke(() =>
            {
                BarraProgressoBackup.IsIndeterminate = false;
                BarraProgressoBackup.Value = Math.Clamp(p, 0, 100);
            });

            try
            {
                string? destRaiz = (CmbDestinoBackup.SelectedItem as UnidadeArmazenamentoInfo)?.LetraOuId;

                switch (modo)
                {
                    case "SISTEMA":
                        if (CmbDiscoOrigemBkp.SelectedItem is not VolumeParticaoInfo volSisOrig)
                            throw new Exception(_idiomaIngles ? "Select the source drive to back up." : "Selecione o HD/partição de origem para o backup.");
                        if (string.IsNullOrWhiteSpace(destRaiz))
                            throw new Exception(_idiomaIngles ? "Select the destination drive." : "Selecione a unidade de destino.");
                        string caminhoSalvo = await BackupEngineService.ExecutarBackupSistemaAsync(volSisOrig.Letra, destRaiz, reportarStatus, reportarPct, ct);
                        reportarStatus(_idiomaIngles
                            ? $"System image completed successfully at {caminhoSalvo}!"
                            : $"Imagem completa do sistema concluída em {caminhoSalvo}!");
                        MostrarToast(
                            _idiomaIngles ? "System Backup complete" : "Backup do Sistema concluído",
                            caminhoSalvo, TipoToast.Sucesso, 5000);
                        break;

                    case "PARTICAO":
                        if (CmbDiscoOrigemBkp.SelectedItem is not VolumeParticaoInfo volOrig) throw new Exception("Selecione a partição de origem.");
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        string nomeWim = string.IsNullOrWhiteSpace(TxtNomeBackup.Text)
                            ? $"Imagem_Particao_{volOrig.Letra}_{DateTime.Now:yyyyMMdd_HHmm}"
                            : TxtNomeBackup.Text.Trim();
                        string arqWim = await BackupEngineService.ExecutarBackupParticaoWimAsync(volOrig.Letra, destRaiz, nomeWim, reportarStatus, reportarPct, ct);
                        reportarStatus($"Imagem .WIM salva em {arqWim}!");
                        MostrarToast("Partição capturada", Path.GetFileName(arqWim), TipoToast.Sucesso, 4500);
                        break;

                    case "ARQUIVOS":
                        if (string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup) || !Directory.Exists(_pastaOrigemCustomBackup))
                            throw new Exception("Selecione a pasta de origem.");
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        string nomePasta = string.IsNullOrWhiteSpace(TxtNomeBackup.Text)
                            ? $"Backup_{new DirectoryInfo(_pastaOrigemCustomBackup).Name}_{DateTime.Now:yyyyMMdd_HHmm}"
                            : TxtNomeBackup.Text.Trim();
                        string destinoPasta = Path.Combine(destRaiz, nomePasta);
                        Directory.CreateDirectory(destinoPasta);
                        BarraProgressoBackup.IsIndeterminate = true;
                        reportarStatus($"Copiando pasta '{new DirectoryInfo(_pastaOrigemCustomBackup).Name}'...");
                        await Task.Run(() => CopiarDiretorioSeguro(_pastaOrigemCustomBackup, destinoPasta, nomePasta), ct);
                        reportarPct(100);
                        BackupEngineService.RegistrarLog("BACKUP_PASTA", $"Pasta copiada para {destinoPasta}");
                        reportarStatus($"Pasta salva com sucesso em {destinoPasta}!");
                        MostrarToast("Backup de pasta concluído", destinoPasta, TipoToast.Sucesso, 4500);
                        break;

                    case "OUTLOOK":
                        if (CmbOrigemBackup.SelectedItem is not PerfilBackupInfo perfilOut) throw new Exception("Selecione o perfil de usuário.");
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        var resOut = await BackupEngineService.ExecutarBackupOutlookAsync(perfilOut.CaminhoBase, destRaiz, TxtNomeBackup.Text, reportarStatus, reportarPct, ct);
                        reportarStatus($"Outlook & E-mails salvos ({resOut.Arquivos} arquivo(s)) em {resOut.PastaFinal}!");
                        MostrarToast("Backup de E-mails concluído", $"{resOut.Arquivos} arquivo(s) salvos.", TipoToast.Sucesso, 4500);
                        break;

                    case "DRIVERS":
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        string nomeDrv = string.IsNullOrWhiteSpace(TxtNomeBackup.Text)
                            ? $"Drivers_PRONTO_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}"
                            : TxtNomeBackup.Text.Trim();
                        string dirDrv = Path.Combine(destRaiz, nomeDrv);
                        Directory.CreateDirectory(dirDrv);
                        BarraProgressoBackup.IsIndeterminate = true;
                        reportarStatus("Exportando drivers do sistema via pnputil...");
                        var resDrv = await ExecutarProcessoAsync("pnputil.exe", $"/export-driver * \"{dirDrv}\"", 300000);
                        int qtdDrv = Directory.Exists(dirDrv) ? Directory.GetDirectories(dirDrv).Length : 0;
                        if (resDrv.ExitCode != 0 && qtdDrv == 0)
                            throw new Exception("pnputil falhou ao exportar drivers.");
                        reportarPct(100);
                        BackupEngineService.RegistrarLog("BACKUP_DRIVERS", $"{qtdDrv} pacote(s) em {dirDrv}");
                        reportarStatus($"Backup de Drivers concluído ({qtdDrv} pacote(s))!");
                        MostrarToast("Drivers exportados", $"{qtdDrv} pacote(s) salvos em {nomeDrv}.", TipoToast.Sucesso, 4500);
                        break;

                    case "CLONAR_SISTEMA":
                        if (CmbDiscoDestinoBkp.SelectedItem is not DiscoFisicoInfo dSis) throw new Exception("Selecione o SSD/HD de destino.");
                        await BackupEngineService.ClonarSistemaParaDiscoAsync(dSis.Numero, reportarStatus, reportarPct, ct);
                        reportarStatus($"Windows clonado com sucesso para o Disco {dSis.Numero} ({dSis.Modelo})!");
                        MostrarToast("Clonagem de Sistema concluída", $"Disco {dSis.Numero} pronto para boot UEFI.", TipoToast.Sucesso, 5500);
                        break;

                    case "CLONAR_DISCO":
                        if (CmbDiscoOrigemBkp.SelectedItem is not DiscoFisicoInfo dOrig) throw new Exception("Selecione o disco de origem.");
                        if (CmbDiscoDestinoBkp.SelectedItem is not DiscoFisicoInfo dDest) throw new Exception("Selecione o disco de destino.");
                        await BackupEngineService.ClonarDiscoAsync(dOrig.Numero, dDest.Numero, reportarStatus, reportarPct, ct);
                        reportarStatus($"Clonagem do Disco {dOrig.Numero} para Disco {dDest.Numero} concluída!");
                        MostrarToast("Clonagem de Disco concluída", $"Disco {dDest.Numero} pronto.", TipoToast.Sucesso, 5500);
                        break;

                    case "CLONAR_PARTICAO":
                        if (CmbDiscoOrigemBkp.SelectedItem is not VolumeParticaoInfo pOrig) throw new Exception("Selecione a partição de origem.");
                        if (CmbDiscoDestinoBkp.SelectedItem is not VolumeParticaoInfo pDest) throw new Exception("Selecione a partição de destino.");
                        await BackupEngineService.ClonarParticaoAsync(pOrig.Letra, pDest.Letra, reportarStatus, reportarPct, ct);
                        reportarStatus($"Partição {pOrig.Letra}:\\ clonada para {pDest.Letra}:\\!");
                        MostrarToast("Partição clonada", $"{pOrig.Letra}:\\ → {pDest.Letra}:\\", TipoToast.Sucesso, 4500);
                        break;

                    case "SYNC_ESPELHO":
                        if (string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup) || !Directory.Exists(_pastaOrigemCustomBackup))
                            throw new Exception("Selecione a pasta de origem.");
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        string dMir = Path.Combine(destRaiz, "Mirror_" + new DirectoryInfo(_pastaOrigemCustomBackup).Name);
                        await BackupEngineService.SincronizarEspelhadoAsync(_pastaOrigemCustomBackup, dMir, reportarStatus, reportarPct, ct);
                        reportarStatus($"Espelhamento concluído em {dMir}!");
                        MostrarToast("Sincronização espelhada concluída", dMir, TipoToast.Sucesso, 4500);
                        break;

                    case "SYNC_BIDIRECIONAL":
                        if (string.IsNullOrWhiteSpace(_pastaOrigemCustomBackup) || !Directory.Exists(_pastaOrigemCustomBackup))
                            throw new Exception("Selecione a pasta de origem.");
                        if (string.IsNullOrWhiteSpace(destRaiz)) throw new Exception("Selecione o destino.");
                        string dBi = Path.Combine(destRaiz, "SyncBi_" + new DirectoryInfo(_pastaOrigemCustomBackup).Name);
                        var resBi = await BackupEngineService.SincronizarBidirecionalAsync(_pastaOrigemCustomBackup, dBi, reportarStatus, reportarPct, ct);
                        reportarStatus($"Bidirecional concluída! Enviados: {resBi.Enviados} • Recebidos: {resBi.Recebidos}");
                        MostrarToast("Sincronização bidirecional", $"Enviados: {resBi.Enviados} | Recebidos: {resBi.Recebidos}", TipoToast.Sucesso, 4500);
                        break;

                    case "RESTAURAR_WIM":
                        if (CmbDiscoDestinoBkp.SelectedItem is not VolumeParticaoInfo vRest) throw new Exception("Selecione a partição de destino.");
                        await BackupEngineService.RestaurarImagemWimAsync(_arquivoImagemRestaurar, vRest.Letra, recriarBootUefi: true, reportarStatus, reportarPct, ct);
                        reportarStatus($"Imagem .WIM restaurada com sucesso em {vRest.Letra}:\\!");
                        MostrarToast("Imagem restaurada", $"Aplicada em {vRest.Letra}:\\", TipoToast.Sucesso, 5000);
                        break;

                    case "TOOL_MIDIA_WINRE":
                        if (CmbDiscoDestinoBkp.SelectedItem is not DiscoFisicoInfo usbRe) throw new Exception("Selecione o pendrive USB.");
                        await BackupEngineService.CriarMidiaBootavelWinReAsync(usbRe.Numero, reportarStatus, reportarPct, ct);
                        reportarStatus($"Pendrive de recuperação PRONTO_RE criado no Disco {usbRe.Numero}!");
                        MostrarToast("Mídia Bootável WinRE pronta", $"Pendrive pronto com WinRE + PRONTO.exe.", TipoToast.Sucesso, 5000);
                        break;

                    case "TOOL_LIMPEZA":
                        string relLimpeza = await BackupEngineService.ExecutarLimpezaProfundaArmazenamentoAsync(reportarStatus, reportarPct, ct);
                        reportarStatus("Limpeza profunda e análise de armazenamento concluídas!");
                        MostrarToast("Limpeza profunda concluída", "WinSxS e caches do Windows limpos.", TipoToast.Sucesso, 4500);
                        AbrirModalInfoFerramenta("Limpeza & Armazenamento", "Resultado da otimização de disco e volumes", relLimpeza, "LIMPEZA", null, "Fechar");
                        break;
                }
                concluiuComSucesso = true;
            }
            catch (OperationCanceledException)
            {
                BarraProgressoBackup.IsIndeterminate = false;
                TxtStatusBackupPrincipal.Text = _idiomaIngles ? "Operation cancelled by user." : "Operação cancelada pelo usuário.";
                MostrarToast(_idiomaIngles ? "Task cancelled" : "Tarefa cancelada", _idiomaIngles ? "Execution stopped." : "A execução foi interrompida.", TipoToast.Aviso);
            }
            catch (Exception ex)
            {
                BarraProgressoBackup.IsIndeterminate = false;
                BarraProgressoBackup.Value = 0;
                TxtStatusBackupPrincipal.Text = _idiomaIngles ? "Operation failed." : "Falha durante a operação.";
                TxtArquivoAtualBackup.Text = ex.Message;
                BackupEngineService.RegistrarLog("ERRO_" + modo, ex.Message);
                MostrarToast(_idiomaIngles ? "Task error" : "Erro na tarefa", ex.Message, TipoToast.Erro, 5000);
            }
            finally
            {
                timerExec.Stop();
                DefinirAnimacaoExecBackup(false, concluiuComSucesso);
                if (concluiuComSucesso)
                    TxtArquivoAtualBackup.Text = _idiomaIngles
                        ? $"Finished in {swExec.Elapsed:mm\\:ss}"
                        : $"Concluído em {swExec.Elapsed:mm\\:ss}";
                _tarefaBackupCustomEmExecucao = false;
                try { _ctsBackupExec?.Dispose(); } catch { }
                _ctsBackupExec = null;
                BtnCancelarBackupExec.Visibility = Visibility.Collapsed;
                BtnVoltarBackupExec.Visibility = Visibility.Visible;
            }
        }

        // =========================================================================
        // 6. FERRAMENTAS EXTRAS (EXPLORADOR, WINRE, LIMPEZA, LOGS)
        // =========================================================================
        private async void BtnBackupFerramenta_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement el || el.Tag is not string tool)
                return;

            switch (tool)
            {
                case "TOOL_EXPLORAR":
                    var ofd = new OpenFileDialog
                    {
                        Title = "Selecione uma imagem .VHDX, .VHD ou .WIM para explorar",
                        Filter = "Imagens (*.vhdx;*.vhd;*.wim;*.esd)|*.vhdx;*.vhd;*.wim;*.esd"
                    };
                    if (ofd.ShowDialog() != true) return;
                    try
                    {
                        var montada = await BackupEngineService.MontarImagemParaExploracaoAsync(ofd.FileName, msg => MostrarToast("Explorador de Imagens", msg, TipoToast.Info));
                        MostrarToast("Imagem montada", $"Aberta em {montada.PontoMontagem}. Use 'Desmontar Imagem' ao terminar.", TipoToast.Sucesso, 5000);
                    }
                    catch (Exception ex)
                    {
                        MostrarToast("Falha ao montar imagem", ex.Message, TipoToast.Erro, 5000);
                    }
                    break;

                case "TOOL_DESMONTAR":
                    if (BackupEngineService.MontagemAtual == null)
                    {
                        MostrarToast("Nenhuma imagem montada", "Não há imagem .VHDX ou .WIM ativa no momento.", TipoToast.Info);
                        return;
                    }
                    await BackupEngineService.DesmontarImagemAtualAsync();
                    MostrarToast("Imagem desmontada", "O ponto de montagem foi liberado com segurança.", TipoToast.Sucesso);
                    break;

                case "TOOL_MIDIA_WINRE":
                    await AbrirConfiguracaoBackupModoAsync("TOOL_MIDIA_WINRE");
                    break;

                case "TOOL_WINRE":
                    string statusRe = await BackupEngineService.ConsultarStatusWinReAsync();
                    AbrirModalInfoFerramenta(
                        "Ambiente de Recuperação (WinRE)",
                        "Status atual via reagentc /info",
                        statusRe,
                        "WINRE",
                        "Habilitar WinRE",
                        "Reiniciar no WinRE");
                    break;

                case "TOOL_LIMPEZA":
                    bool confirmarLimpeza = await ConfirmarRotinaDemoradaAsync(
                        "Rotina Demorada • Limpeza WinSxS",
                        "Long Operation • WinSxS Cleanup",
                        "A limpeza profunda do repositório WinSxS (DISM) e cache do Windows Update costuma demorar bastante.\n\n" +
                        "• Em SSD costuma levar de 3 a 10 minutos.\n" +
                        "• Em HD mecânico (especialmente 500 GB / 1 TB) pode levar de 15 a 35 minutos.\n\n" +
                        "Deseja iniciar agora?",
                        "Deep cleanup of the Windows WinSxS store (DISM) and Windows Update cache can take a while.\n\n" +
                        "• On an SSD it usually takes 3–10 minutes.\n" +
                        "• On a mechanical HDD (especially 500 GB / 1 TB) it can take 15–35 minutes.\n\n" +
                        "Start now?");
                    if (!confirmarLimpeza) return;
                    await ExecutarTarefaAvancadaAsync("TOOL_LIMPEZA");
                    break;

                case "TOOL_LOGS":
                    AbrirModalInfoFerramenta(
                        "Visualizador de Logs",
                        BackupEngineService.CaminhoLogPrincipal,
                        BackupEngineService.LerLogsRecentes(),
                        "LOGS",
                        "Limpar Logs",
                        "Fechar");
                    break;
            }
        }

        private void AbrirModalInfoFerramenta(string titulo, string subtitulo, string conteudo, string modo, string? textoBtnSec, string textoBtnPrim)
        {
            _modoModalInfoFerr = modo;
            TxtTituloModalInfoFerr.Text = titulo;
            TxtSubtituloModalInfoFerr.Text = subtitulo;
            TxtConteudoModalInfoFerr.Text = conteudo;

            if (!string.IsNullOrWhiteSpace(textoBtnSec))
            {
                BtnAcaoSecundariaInfoFerr.Content = textoBtnSec;
                BtnAcaoSecundariaInfoFerr.Visibility = Visibility.Visible;
            }
            else
            {
                BtnAcaoSecundariaInfoFerr.Visibility = Visibility.Collapsed;
            }

            BtnAcaoPrimariaInfoFerr.Content = textoBtnPrim;
            AbrirModalFluido(ModalInfoFerramenta, EscalaModalInfoFerramenta);
        }

        private void FecharModalInfoFerramenta_Click(object sender, RoutedEventArgs e)
            => FecharModalFluido(ModalInfoFerramenta, EscalaModalInfoFerramenta);

        private async void BtnAcaoSecundariaInfoFerr_Click(object sender, RoutedEventArgs e)
        {
            if (_modoModalInfoFerr == "LOGS")
            {
                BackupEngineService.LimparLogs();
                TxtConteudoModalInfoFerr.Text = BackupEngineService.LerLogsRecentes();
                MostrarToast("Logs limpos", "Histórico de tarefas zerado.", TipoToast.Info);
            }
            else if (_modoModalInfoFerr == "WINRE")
            {
                string res = await BackupEngineService.HabilitarWinReAsync();
                string info = await BackupEngineService.ConsultarStatusWinReAsync();
                TxtConteudoModalInfoFerr.Text = res + Environment.NewLine + Environment.NewLine + info;
                MostrarToast("WinRE atualizado", "Comando reagentc /enable executado.", TipoToast.Sucesso);
            }
        }

        private async void BtnAcaoPrimariaInfoFerr_Click(object sender, RoutedEventArgs e)
        {
            if (_modoModalInfoFerr == "WINRE")
            {
                FecharModalFluido(ModalInfoFerramenta, EscalaModalInfoFerramenta);
                bool ok = await MostrarModalDeployAsync(
                    "Reiniciar no WinRE",
                    "O computador será reiniciado imediatamente no Ambiente de Recuperação do Windows.\n\nDeseja continuar?",
                    confirmacao: true,
                    CorAmbar);
                if (ok)
                    BackupEngineService.ReiniciarNoWinRe();
                return;
            }

            FecharModalFluido(ModalInfoFerramenta, EscalaModalInfoFerramenta);
        }
    }
}
