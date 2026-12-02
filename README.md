<div align="center">

<img src="resources/logo/manageria-texto.png" width="320" alt="Manager IA">

### Ferramenta de suporte técnico para Windows

Verifica, limpa, otimiza e configura computadores Windows em um só programa, com relatório de tudo o que foi feito na sessão.

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![C#](https://img.shields.io/badge/C%23-.NET%20Framework%204.x-512BD4?logo=dotnet&logoColor=white)
![WinForms](https://img.shields.io/badge/UI-WinForms-5C2D91)
![Versão](https://img.shields.io/badge/versão-1.9-1f6feb)
![Idiomas](https://img.shields.io/badge/idiomas-PT%20%7C%20EN-2ea44f)

<img src="docs/prints/01-tela-inicial.png" alt="Tela inicial do Manager IA" width="820">

</div>

---

## Sumário

- [O que é](#o-que-é)
- [Telas](#telas)
- [Funcionalidades](#funcionalidades)
- [Segurança](#segurança)
- [Como compilar](#como-compilar)
- [Como usar](#como-usar)
- [Estrutura do repositório](#estrutura-do-repositório)
- [Arquivos de terceiros](#arquivos-de-terceiros)
- [Roadmap](#roadmap)

---

## O que é

O **Manager IA** é o programa para técnicos de suporte atenderem computadores de clientes. Ele roda **como administrador** e junta, numa tela só, as tarefas que antes exigiam várias ferramentas: diagnóstico, limpeza, otimização, atualizações, segurança, rede, instalação de programas e criação de usuário administrador.

O programa tem dois modos de trabalho, escolhidos na tela inicial:

| Modo | Para quê | Abas |
|---|---|---|
| **Verificação** | Máquina que já está em uso: verificar, limpar, otimizar e manter | Informações · Análise de disco · Limpeza · Otimização · Instalar e desinstalar programas · Atualizações · Travamentos · Rede · Segurança · Dispositivos · Sensores · Criar usuário admin |
| **Implantação** | Máquina nova: usuário admin, nome, Entra ID e programas | Criar usuário admin · Informações · Instalar programas · Atualizações · Segurança · Desinstalar programas |

Tem interface em **português e inglês** e tema **claro e escuro**. Ao encerrar a sessão, gera um **relatório** com o que foi identificado e com todas as alterações feitas.

---

## Telas

> Os dados pessoais da máquina de desenvolvimento (usuário, e-mails, computador, IPs, rede Wi-Fi e MAC) foram cobertos nos prints.

<table>
<tr>
<td width="50%"><img src="docs/prints/02-informacoes.png" alt="Informações"><br><sub><b>Informações</b>: usuário e contas, nota da máquina de 0 a 100 e recomendações</sub></td>
<td width="50%"><img src="docs/prints/03-limpeza.png" alt="Limpeza"><br><sub><b>Limpeza</b>: temporários, lixeira, caches e exclusão de usuários antigos</sub></td>
</tr>
<tr>
<td><img src="docs/prints/04-seguranca.png" alt="Segurança"><br><sub><b>Segurança</b>: antivírus, firewall, BitLocker, UAC, Secure Boot, TPM e varreduras</sub></td>
<td><img src="docs/prints/05-atualizacoes.png" alt="Atualizações"><br><sub><b>Atualizações</b>: Windows Update, drivers e edição do Windows</sub></td>
</tr>
<tr>
<td><img src="docs/prints/06-rede-tema-escuro.png" alt="Rede"><br><sub><b>Rede</b> (tema escuro): Wi-Fi, internet, testes de conexão e varredura da rede</sub></td>
<td><img src="docs/prints/07-criar-usuario-admin.png" alt="Criar usuário admin"><br><sub><b>Criar usuário admin</b> (modo Implantação), com perfis criptografados</sub></td>
</tr>
</table>

---

## Funcionalidades

| Aba | O que faz |
|---|---|
| **Informações** | Usuário do Windows, conta Microsoft e contas do Microsoft 365, tipo de conta (local, Microsoft ou Entra ID), organização, computador e versão do Windows. Dá uma **nota de 0 a 100** (processador 20, memória 20, disco 25, Windows 15, segurança 20; bateria gasta desconta) e faz **recomendações**, com sugestões de peças compatíveis (memória e SSD) por links de afiliado do Mercado Livre. |
| **Análise de disco** | Mapeia o que ocupa espaço no disco lendo a MFT do NTFS diretamente, o que é rápido, e mostra a saúde do disco (SMART). |
| **Limpeza** | Temporários dos usuários e do Windows, lixeira, cache do Windows Update, Prefetch, cache dos navegadores (sem apagar senhas nem favoritos), limpeza do Windows (cleanmgr), arquivos do OneDrive só na nuvem, otimização do disco (desfragmentar ou TRIM) e **exclusão de perfis de outros usuários**. Protege o usuário logado, as contas internas do Windows e o admin de suporte. |
| **Otimização** | Plano de energia de alto desempenho, serviços, programas que abrem com o Windows, hibernação e efeitos visuais. Cria **ponto de restauração** antes e tem o botão **Desfazer otimização**, que volta cada item ao valor original. |
| **Instalar programas** | Microsoft 365 (Office), WinRAR, 7-Zip, Google Chrome e Adobe Acrobat Reader (os quatro últimos pelo winget). Detecta o que já está instalado. Em **Gerenciar programas** o técnico exclui os que não usa e adiciona outros do repositório oficial do winget; a lista fica em `ManagerIA-programas.txt`, ao lado do programa, e aceita só nomes e IDs do winget. |
| **Desinstalar programas** | Lista os programas instalados (máquina e usuário logado), protege antivírus e o agente de suporte, avisa sobre itens sensíveis (drivers, runtimes) e desinstala em modo silencioso quando possível. |
| **Atualizações** | Windows Update, drivers com problema e **edição do Windows** (passa Home para Pro com a chave genérica pública da Microsoft; a ativação continua exigindo licença válida). |
| **Travamentos** | Diagnóstico dos últimos 30 dias: índice de estabilidade do Windows, programas e serviços que travam, telas azuis, desligamentos inesperados e avisos de disco, numa linha do tempo. |
| **Rede** | Wi-Fi (sinal, faixa, canal), IP, gateway, DNS, IP público e provedor, testes de conexão, teste de velocidade, teste de porta e **varredura dos equipamentos da rede**. |
| **Segurança** | Antivírus ativo, Defender, firewall nos 3 perfis, BitLocker, UAC, Secure Boot, TPM e integridade de memória, com nota. Faz varreduras do Defender (rápida, completa ou de pasta) e mostra o histórico de ameaças. |
| **Dispositivos** | USB, Bluetooth, monitores, câmeras, áudio e impressoras (com IP e forma de conexão). Permite adicionar impressora por IP. |
| **Sensores** | Temperatura e clock da CPU (Intel e AMD) usando o driver **PawnIO**, assinado e aceito pelo Microsoft Defender, no lugar do antigo WinRing0, que o Defender bloqueia. |
| **Criar usuário admin** | Cria o usuário administrador de suporte no grupo Administradores, com opção de senha que nunca expira. Os **perfis** (usuário e senha por cliente) ficam num arquivo **criptografado com senha-mestre**, que fica com o técnico e nunca no computador do cliente. |
| **Relatório da sessão** | Ao encerrar, gera um relatório HTML com o que foi identificado (hardware, usuários, drivers, travamentos), todas as alterações feitas e os links de compra (afiliado) das peças que resolvem os problemas encontrados. |

---

## Segurança

O Manager IA roda como administrador nas máquinas dos clientes, por isso foi escrito para não abrir brechas:

- **Nenhuma senha no código nem no `.exe`.** Os perfis de admin ficam em `ManagerIA-perfis.dat`, ao lado do programa (pendrive ou pasta do técnico). O arquivo é cifrado com **AES-256 e HMAC-SHA256** (encrypt-then-MAC), com chave derivada da senha-mestre por **PBKDF2-SHA256 com 120 mil iterações**. A comparação do MAC é feita em tempo constante.
- **Arquivos de terceiros conferidos.** Cada arquivo embutido tem o **SHA-256 fixado** em [`resources/hashes.txt`](resources/hashes.txt). O build e o programa recusam arquivo com hash diferente ou `.exe` sem **assinatura Authenticode válida**.
- **Pasta própria protegida.** `%ProgramData%\ManagerIA` aceita escrita só de Administradores e Sistema. O programa recusa pastas trocadas por junção (reparse point) e extrai instaladores numa pasta temporária de nome aleatório que só administradores acessam.
- **Processos filhos seguros.** Ferramentas do Windows são chamadas pelo caminho completo de `System32`, com `NoDefaultCurrentDirectoryInExePath`, sem passar pelo shell.
- **Desinstalação.** Só executa um `.exe` real com caminho completo. Se a entrada vier do registro do usuário logado, que ele mesmo pode editar (inclusive os argumentos), o desinstalador precisa:
  - estar em Arquivos de Programas, e não na pasta do Windows;
  - não ser interpretador ou ferramenta que executa comandos (`cmd`, `powershell`, `pwsh`, `mshta`, `rundll32`, `msiexec`, `bash`, `python`…);
  - ter o `.exe` e a pasta graváveis só por Administradores, Sistema ou TrustedInstaller.

  Teste em [`prototipo/testes/teste-desinstalacao.ps1`](prototipo/testes/teste-desinstalacao.ps1).
- **Desfazer otimização.** O arquivo de restauração só é confiável se ele e a pasta forem de Administradores ou Sistema, e cada campo é validado antes de virar comando.
- **Links externos.** Os links de afiliado só abrem se forem `https://meli.la/...` e abrem no navegador do usuário, sem privilégio de administrador.

**Serviços externos usados:** `ipinfo.io`, para mostrar IP público e provedor na aba Rede; `speed.cloudflare.com`, no teste de velocidade; winget, nas instalações. Nenhum dado da máquina é enviado ao autor do programa.

**Pontos de atenção conhecidos:**

- **`.exe` sem assinatura de código:** o SmartScreen mostra "editor desconhecido" e antivírus podem bloquear. Veja [`PLANO-SITE-TESTADORES.md`](PLANO-SITE-TESTADORES.md).

---

## Como compilar

Não precisa de Visual Studio: o build usa o compilador C# do .NET Framework 4.x que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
# gera bin\ManagerIA.exe
```

Antes do primeiro build, coloque os arquivos de terceiros nas pastas `resources\instaladores\` e `resources\pawnio\` (veja [Arquivos de terceiros](#arquivos-de-terceiros)). O build:

1. confere o **SHA-256** de cada arquivo listado em `resources/hashes.txt` e a **assinatura** de cada `.exe`, e para se algo não bater;
2. recusa qualquer arquivo nessas pastas que não esteja listado;
3. gera `src/BuildHashes.g.cs` com os hashes esperados, que o programa confere de novo antes de executar;
4. embute logos, ícone, catálogo de afiliados e instaladores, e compila com `/codepage:65001` (UTF-8).

## Como usar

1. Copie o `ManagerIA.exe` (e, se usar perfis de admin, o `ManagerIA-perfis.dat`) para um pendrive ou pasta do técnico.
2. Execute como administrador: o próprio programa pede elevação.
3. Escolha **Verificação** ou **Implantação**, o idioma e o tema.
4. Ao terminar, clique em **Encerrar sessão** para salvar o relatório.

Requisitos: Windows 10 ou 11 e .NET Framework 4.x, que já vem no Windows.

---

## Estrutura do repositório

```
├── src/                      # código C# (WinForms)
│   ├── MainForm.cs           # janela, tela inicial, modos e navegação
│   ├── Pages/                # uma classe por aba
│   ├── Advisor.cs            # nota da máquina e recomendações
│   ├── Cleaner.cs  Mft.cs  Smart.cs    # limpeza, análise de disco (MFT) e saúde do disco
│   ├── Optimizer.cs          # otimização com "desfazer"
│   ├── Installer.cs  Uninstall.cs      # instalar e desinstalar programas
│   ├── Updates.cs  Stability.cs        # atualizações e travamentos
│   ├── Net.cs  LanScan.cs    # rede, testes e varredura da rede
│   ├── Security.cs           # proteções do Windows e Defender
│   ├── Devices.cs  Hardware.cs  Sensors.cs  # dispositivos, hardware e sensores (PawnIO)
│   ├── AdminUser.cs  AdminProfiles.cs  # usuário admin e perfis criptografados
│   ├── SecureFiles.cs        # pasta protegida, SHA-256 e assinatura Authenticode
│   ├── Report.cs             # relatório da sessão
│   ├── Shop.cs               # links de afiliado (Mercado Livre)
│   └── Lang.cs  Ui.cs  Appearance.cs   # idiomas, componentes visuais e tema
├── resources/                # logos, ícones, catálogo de afiliados, hashes.txt, licença do PawnIO
├── docs/prints/              # capturas de tela (dados pessoais cobertos)
├── prototipo/                # protótipo HTML e scripts de teste e medição
├── build.ps1                 # build com conferência de hash e assinatura
├── app.manifest              # pede execução como administrador
├── PROXIMA-VERSAO.md         # pedidos para as próximas versões
└── PLANO-SITE-TESTADORES.md  # plano do site de download para testadores
```

## Arquivos de terceiros

Não estão no repositório porque a redistribuição depende da licença de cada fabricante. Baixe da fonte oficial e confira o SHA-256 com o de [`resources/hashes.txt`](resources/hashes.txt):

| Arquivo | Onde colocar | Origem |
|---|---|---|
| `OfficeSetup.exe` | `resources/instaladores/` | Microsoft 365 (portal da Microsoft) |
| `PawnIO_setup.exe`, `IntelMSR.bin`, `AMDFamily17.bin` | `resources/pawnio/` | PawnIO, projeto oficial do driver (licença em [`resources/pawnio/COPYING`](resources/pawnio/COPYING)) |

## Roadmap

Os pedidos para as próximas versões estão em [`PROXIMA-VERSAO.md`](PROXIMA-VERSAO.md). O plano do site de download para testadores está em [`PLANO-SITE-TESTADORES.md`](PLANO-SITE-TESTADORES.md).

---

<div align="center"><sub>Desenvolvido por <b>Raul Barreto</b> · NEXOR SYSTEM</sub></div>
