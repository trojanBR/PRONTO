<div align="center">

<img src="https://raw.githubusercontent.com/trojanBR/PRONTO/main/assets/pronto-logo-red.png" alt="PRONTO" width="240" />

### `v1.8`
**Suíte portátil de bancada para diagnóstico, manutenção, rede, backup e pós-formatação no Windows x64.**

[![Download](https://img.shields.io/badge/Download-PRONTO.exe-38BDF8?style=for-the-badge&logo=windows)](https://github.com/trojanBR/PRONTO/releases/download/v1.8/PRONTO.exe)
[![.NET 8](https://img.shields.io/badge/.NET-8.0%20Win--x64-A855F7?style=for-the-badge)](https://dotnet.microsoft.com/)
[![Portable](https://img.shields.io/badge/Modo-Single--File%20Portátil-22C55E?style=for-the-badge)](#como-usar)

[Novidades](#novidades) • [Recursos](#recursos) • [Telas](#telas) • [Como usar](#como-usar) • [Apoiar](#apoiar)

</div>

---

## Novidades

* **Novo Guia Interativo de Boas-Vindas (5 slides):** apresentação redesenhada com anéis orbitais animados, efeitos de profundidade e navegação rápida pelos módulos do PRONTO.















* **Telemetria Condicional de VRAM (DXGI Nativo):** monitoramento automático de memória dedicada em GPUs offboard (NVIDIA, AMD e Intel Arc) sem o limite de 4 GB do WMI.
* **Modo Turbo Real (Seguro & Extremo):** otimização de resposta do Windows com desbloqueio do plano *Desempenho Máximo* (com detecção de bateria em notebooks), corte de telemetria, ajuste inteligente de `SysMain` apenas em HDs mecânicos e reversão completa.
* **Backup Criptografado `.pronto` (AES-256 + HMAC-SHA256):** derivação de chaves atualizada para `PBKDF2` nativo do .NET 8 com validação de integridade antes da restauração.
* **Ajustes de Interface e Estabilidade:** refinamento de modais com blur, correções de layout XAML e auto-update integrado via GitHub Releases.

---

## Recursos

### Dashboard & Telemetria
*










 Gráfico em tempo real de **CPU** e **RAM**, além de medidores circulares para **VRAM**, **Disco (C:)** e carga geral do sistema.
* Identificação automática de hardware e especificações da estação de trabalho.

### Conexão & Rede
* **Velocímetro Calibrado:** medição de Download, Upload e Ping com detecção de provedor e histórico da sessão.
* **Raio-X de Conexão:** diagnóstico animado em 4 camadas (`Placa -> Gateway -> Internet -> DNS`).
* **Radar LAN Inteligente:** mapeamento de dispositivos, pastas compartilhadas SMB (`\\IP`) e interfaces web na rede local.
*






 **Aplicador de DNS & Reparos:** troca rápida (DHCP, Cloudflare, Google, AdGuard) com teste de latência e rotinas de reparo (Pastas Compartilhadas, Reiniciar Placa, Flush/Renew e Reset Nuclear).

### Instalação & Manutenção
* **Deploy Direto em HD/SSD USB:** implantação de Windows via DISM (UEFI/GPT, escolha de edição, usuário e senha) ou gravação de ISO Linux.
* **Rotinas de Bancada em 1 Clique:** Reparar SO (`DISM` + `SFC`), Remoção de Bloatware, Limpeza de Temporários, Ativador, **Leitor S.M.A.R.T.** (interno e USB SAT) e **Modo Turbo**.






### Backup Inteligente
* Cópia e restauração de perfis de usuário (Desktop, Documentos, Imagens, Downloads, Vídeos, Favoritos, Chave do Windows e Senhas Wi-Fi).
* Exportação em pasta aberta, `.ZIP` ou contêiner criptografado `.pronto` com estimativa de espaço livre no destino.

#




## Aplicativos & Pós-Formatação
* **Microsoft Office Personalizado (PT-BR):** instalação ou cache offline do Office 2021 LTSC, 2019 LTSC e Microsoft 365 (x64/x86) escolhendo apenas os aplicativos desejados.
* **Instalador Silencioso:** Google Chrome, AnyDesk, WinRAR, Adobe Reader, 7-Zip, VLC, Firefox e LibreOffice.

-



--

## Telas

>



 *(Arraste ou cole aqui os prints do Dashboard, Conexão, Instalação & Manutenção e Backup ao editar a release no GitHub.)*

---

#



# Como usar

1. Baixe o executável **`PRONTO.exe`** nos arquivos desta release.
2. Copie para o seu pendrive de bancada ou pasta local — **não requer instalação**.




3. Execute como **Administrador** para liberar todas as rotinas de diagnóstico, rede, DISM e manutenção.

---




## Apoiar

Se o **PR


ONTO** economiza horas da sua bancada, considere apoiar o desenvolvimento contínuo do projeto:

<div align="center">




> *(Insira aqui a imagem do seu QR Code Pix ou sua chave Pix)*

`


Feito por um ser noturno movido a café forte e madrugadas de bancada` 😈

**Desenvolvido por [Saulo Matthus](https://github.com/trojanBR)**




</div>