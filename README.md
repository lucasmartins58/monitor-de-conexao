<p align="center">
  <img src="assets/logo.png" alt="Logo do Monitor de Conexão" width="120">
</p>

<h1 align="center">Monitor de Conexão</h1>

<p align="center">
  Ping contínuo, estabilidade e relatório detalhado em PDF <strong>por rede</strong>, num único executável para Windows, sem instalação.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/C%23-5-239120?logo=csharp&logoColor=white" alt="C# 5">
  <img src="https://img.shields.io/badge/.NET_Framework-4.8-512BD4?logo=dotnet&logoColor=white" alt=".NET Framework 4.8">
  <img src="https://img.shields.io/badge/Windows_Forms-GUI-0078D4" alt="Windows Forms">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white" alt="Windows 10 e 11">
  <img src="https://img.shields.io/badge/depend%C3%AAncias-nenhuma-success" alt="Sem dependências">
</p>

---

## O problema

Em uma IES com várias redes (Wi-Fi de setores, rede cabeada, redes de laboratório), a reclamação "a internet está caindo" raramente vem com dados. Um teste de velocidade pontual não mostra **quando** a conexão oscila nem **em qual rede**, e instalar ferramentas de monitoramento em cada máquina não é viável.

O Monitor de Conexão resolve isso: basta copiar um `.exe` para qualquer computador com Windows, escolher até que horas medir e deixar rodando, inclusive em segundo plano. Ao final, ele gera um relatório que mostra a perda de pacotes, a variação de latência (jitter), **as horas com mais variação e mais perdas** e uma seção separada para cada rede medida. Com isso, dá para comparar redes e levar evidências concretas para a equipe de infraestrutura ou para o provedor.

**Uso real:** na primeira rodada de testes, o app registrou mais de **53 mil pings** (cerca de 15 horas de medição) ao longo de **3 dias**, em 5 sessões de teste. Os relatórios resultantes apontaram em quais faixas de horário a perda e o jitter se concentravam.

## Telas

| Janela principal | Relatório (dados de exemplo) |
|:---:|:---:|
| <img src="docs/tela-principal.png" alt="Janela principal do Monitor de Conexão" width="420"> | <img src="docs/relatorio-exemplo.png" alt="Trecho do relatório em PDF" width="420"> |

> As imagens usam valores fictícios: rede "Rede-Exemplo" e IPs da faixa de documentação 192.0.2.0/24.

## Destaques

| Recurso | Como funciona |
|---|---|
| **Ping contínuo** | 1 ping por segundo (timeout de 2 s) para o destino escolhido (padrão `8.8.8.8`), até o horário de término ou sem limite. |
| **Identifica a rede sozinho** | Lê o SSID e o sinal do Wi-Fi via `netsh wlan`; em cabo, ou sem permissão de localização, usa o perfil de rede do Windows (WMI). Detecta de novo a cada 30 s. |
| **IP e gateway** | Registra o IP que a máquina recebeu e o gateway, e mostra no relatório cada troca de IP com o horário. |
| **Segundo plano** | Fechar a janela durante um teste mantém o app rodando no ícone da área de notificação, com menu para gerar o relatório, parar ou sair. |
| **Não deixa o PC dormir** | Durante o teste, impede a suspensão por inatividade (`SetThreadExecutionState`). |
| **Instância única** | Abrir o app de novo só traz de volta a janela que já está rodando (Mutex + evento nomeado). |
| **Relatório por rede** | HTML e PDF com veredito, métricas, horas com mais variação e mais perdas, gráfico por minuto de cada dia, barras por hora e resumo por hora e por dia. |
| **Testes de vários dias** | Junta vários arquivos de medição num só relatório; se forem de redes diferentes, traz um comparativo e uma seção completa para cada rede. |
| **Resistente a quedas** | Cada ping é gravado imediatamente no CSV (`AutoFlush`), então nada se perde se o app ou o PC forem fechados. Períodos sem rede são anexados à rede em uso, com a duração da queda. |
| **Modo linha de comando** | `--relatorio a.csv b.csv --saida pasta` gera relatórios sem abrir a janela; `--iniciar --ate 17:00` começa um teste direto. |

## Como funciona

```mermaid
flowchart LR
    A["Janela (WinForms)<br/>destino e horário de término"] --> B["PingMonitor<br/>thread de 1 ping/s"]
    B --> C["NetworkInfo<br/>SSID, sinal, IP e gateway a cada 30 s"]
    B --> D["CSV por teste<br/>Documentos\Monitor de Conexao\dados"]
    B --> E["Painel ao vivo<br/>cards e gráfico dos últimos 5 min"]
    D --> F["ReportBuilder<br/>agrupa por rede, dia, hora e minuto"]
    F --> G["Relatório HTML<br/>gráficos em SVG inline"]
    G --> H["PdfPrinter<br/>Edge ou Chrome headless"]
    H --> I["Relatório PDF"]
```

**Métricas usadas no relatório**

- **Jitter:** média da diferença absoluta entre pings consecutivos bem-sucedidos.
- **Oscilação:** ping acima de `max(50 ms, mediana + 30 ms)`, um limite que se adapta à latência normal de cada rede.
- **Veredito:** *estável*, *instabilidade moderada* (perda ≥ 0,5 %, jitter ≥ 10 ms ou média ≥ 80 ms) ou *instável* (perda ≥ 2 %, jitter ≥ 30 ms ou média ≥ 150 ms).
- **Horas destacadas:** uma hora só recebe a etiqueta de "mais variação" quando o jitter fica bem acima da mediana das horas. A etiqueta de "mais perdas" exige pelo menos 25 % da pior hora. Isso evita destacar horas apenas marginalmente piores.

## Decisões técnicas

| Decisão | Motivo |
|---|---|
| **C# 5 + .NET Framework 4.8, compilado com o `csc.exe` do próprio Windows** | O .NET Framework 4.8 já vem no Windows 10 e 11. O app roda em qualquer máquina sem instalar nada, e qualquer pessoa recompila sem Visual Studio nem SDK. |
| **Um único arquivo-fonte e um único `.exe`** | Basta levar o executável num pendrive ou por e-mail. Os ícones vão embutidos como recursos. |
| **Windows Forms com controles desenhados à mão** | Tema escuro consistente (barra de título escura via DWM, cards e botões próprios) sem bibliotecas de UI externas. Tem suporte a telas com escala de DPI. |
| **CSV como formato de medição** | É simples, legível, abre no Excel e aguenta gravação contínua: uma linha por ping, com flush imediato. |
| **Relatório em HTML impresso como PDF pelo Edge ou Chrome headless** | Gera um layout rico (tabelas, gráficos SVG) sem biblioteca de PDF. Se nenhum navegador estiver disponível, o HTML continua sendo um relatório completo e imprimível. |
| **Gráficos em SVG gerados no código** | Ficam nítidos no PDF em qualquer zoom e não dependem de bibliotecas de gráficos. |
| **`netsh` + WMI para identificar a rede** | `netsh wlan` dá o nome real do Wi-Fi e o sinal. O perfil de rede via WMI cobre cabo e o Windows 11 sem permissão de localização. |
| **Limite de oscilação relativo à mediana** | Uma rede com latência base de 120 ms não deve ser marcada como "oscilando" o tempo todo, e uma de 15 ms não deve esconder picos de 45 ms. |

## Estrutura de pastas

```
.
├── MonitorConexao.cs      # todo o app: janela, monitor de ping, análise e relatório
├── build.bat              # compila com o csc.exe do Windows e embute os ícones
├── LEIA-ME.txt            # guia de uso para quem recebe o .exe
├── assets/
│   ├── app.ico            # ícone do app (vários tamanhos)
│   ├── logo.png, escudo.png, ico_*.png   # ícones usados na interface e no relatório
│   ├── gerar_icones.cs    # gera os ícones acima a partir das imagens originais
│   ├── gerar_icones.bat
│   └── originais/         # imagens-fonte (1254×1254)
└── docs/                  # imagens deste README
```

## Como rodar localmente

**Requisitos:** Windows 10 ou 11 (o .NET Framework 4.8 já vem instalado). Para o PDF, Microsoft Edge ou Google Chrome.

1. Clone o repositório:
   ```powershell
   git clone https://github.com/lucasmartins58/monitor-de-conexao.git
   cd monitor-de-conexao
   ```
2. Compile (gera `MonitorConexao.exe` na mesma pasta):
   ```powershell
   .\build.bat
   ```
3. Abra `MonitorConexao.exe`, escolha o horário de término e clique em **Iniciar teste**.

As medições ficam em `Documentos\Monitor de Conexao\dados` e os relatórios em `Documentos\Monitor de Conexao\relatorios`.

Para gerar um relatório a partir de arquivos já salvos, sem abrir a janela:

```powershell
.\MonitorConexao.exe --relatorio "C:\caminho\teste1.csv" "C:\caminho\teste2.csv" --saida ".\relatorios"
```

Para trocar os ícones, substitua as imagens em `assets\originais` (PNG 1254×1254, mesmos nomes) e rode `assets\gerar_icones.bat` e depois `build.bat`.

## Sobre esta cópia

Este repositório é uma cópia de portfólio do projeto original, preparada para publicação:

- **Removido:** arquivos de medição e relatórios reais, que continham o nome da rede da instituição e os IPs internos, e o executável compilado (`.exe`), que é gerado pelo `build.bat`.
- **Substituído:** nas imagens do README, o nome da rede, o IP e o caminho de usuário foram trocados por valores fictícios. O relatório de exemplo foi gerado a partir de dados sintéticos.
- **Não publicado:** histórico de commits do projeto original.
- O código-fonte é o mesmo do original. Não havia nele dados pessoais, credenciais nem referências à instituição.

---

<p align="center">Desenvolvido por Lucas Martins, com o Claude Code como apoio no desenvolvimento.</p>
