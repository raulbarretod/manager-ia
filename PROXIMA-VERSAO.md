# ManagerIA – pedidos para a próxima versão

Aplicar depois do teste da versão 1.0 (pedido em 24/11/2026).

## Aba Update (ou nova aba "Dispositivos")
- **Dispositivos:** listar tudo que está plugado e conectado (USB, Bluetooth, monitores, câmeras etc.) com as informações de cada um.
- **Som:** headsets, fones e caixas: modelo, tipo de conexão (USB, Bluetooth, P2) e se o driver está ok.
- **Impressoras:** impressoras configuradas com IP, modelo e forma de conexão (rede, USB, compartilhada). Opção de adicionar uma nova impressora.

## Nova aba "Sensores" (estilo CPU-Z)
- Temperatura da CPU e informações importantes da máquina (clock atual, uso, núcleos, cache, tensões etc.).
- Atenção: o Windows não informa a temperatura real da CPU sem um driver de hardware. Ver a decisão pendente abaixo.

## Aba Informações – saúde do disco (estilo CrystalDiskInfo)
- Estado de saúde, horas ligado, quantidade de vezes ligado, temperatura, desgaste/vida restante (SSD), erros de leitura.
- Dá para ler pelo próprio Windows (SMART / contadores de confiabilidade), sem driver extra.

## Relatório da sessão
- Desde a abertura do programa, anotar tudo que foi identificado (hardware, usuários, drivers, travamentos etc.) e todas as alterações feitas (limpezas, instalações, usuários excluídos, atualizações, Pro, admin).
- Ao fechar, perguntar se quer salvar o relatório. Se sim, salvar o arquivo.

## Decisões pendentes
1. **Temperatura da CPU:** usar um driver de leitura de sensores (como o da LibreHardwareMonitor). O driver antigo WinRing0 é bloqueado pelo Microsoft Defender por ter falha de segurança conhecida, então só vale usar o driver novo (PawnIO) ou ficar sem temperatura.
2. **Adicionar impressora:** por IP direto no programa (escolhendo o driver) ou abrindo o assistente do Windows.
3. **Formato do relatório:** HTML (abre no navegador e imprime em PDF), PDF ou texto. Onde salvar: Área de Trabalho, pasta escolhida na hora ou pasta fixa definida.
