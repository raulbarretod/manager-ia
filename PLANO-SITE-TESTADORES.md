# Plano – site de download do Manager IA para testadores

Objetivo: a pessoa preenche nome, e-mail, telefone e empresa, aceita os termos e recebe o link para baixar o Manager IA. O autor fica com a lista de quem baixou.

---

## Fase 0 – Preparar o programa (obrigatório antes de publicar)

| # | Item | Por quê |
|---|------|---------|
| 0.1 | **Nenhuma credencial fixa no programa** (o técnico informa usuário e senha na hora) | Um exe distribuído não deve carregar credenciais. |
| 0.2 | **Revisar o instalador do Office na versão pública** (baixar da fonte oficial na hora) | A redistribuição depende da licença; também deixa o arquivo menor. |
| 0.3 | **Assinatura de código** (certificado de assinatura de código, ex.: Microsoft Trusted Signing ou certificado OV/EV de uma autoridade) | Sem assinatura, o SmartScreen mostra "editor desconhecido" e antivírus bloqueiam o exe. |
| 0.4 | Build separado: `Manager IA.exe` (interno, completo) e `ManagerIA-publico.exe` | Evita publicar a versão interna por engano. |
| 0.5 | Tela "Sobre" com versão, termos de uso e contato | Exigência de transparência e suporte. |

## Fase 1 – Textos legais (LGPD)

- **Política de privacidade:** quais dados (nome, e-mail, telefone, empresa), para quê (liberar o download, contato sobre o teste, novidades do Manager IA), por quanto tempo ficam guardados, quem é o responsável (o autor) e como pedir exclusão.
- **Caixa de consentimento** no formulário (não marcada por padrão). Se quiser mandar novidades/marketing, uma segunda caixa separada.
- **Termos de uso do teste:** programa em teste, uso por conta do técnico, roda como administrador, sem garantia.
- Canal para pedir exclusão dos dados (e-mail de contato).

## Fase 2 – Escolher onde hospedar

### Opção A – Microsoft 365 (mais rápida, sem código)
1. Microsoft Forms com os campos + caixa de consentimento.
2. Mensagem de agradecimento do Forms com o link de download.
3. Exe numa pasta do SharePoint/OneDrive com link "qualquer pessoa com o link", com data de expiração.
4. Respostas vão para uma planilha Excel automaticamente.

Limitação: quem pegar o link pode repassá-lo sem se cadastrar; o visual é o do Forms.

### Opção B – AWS (site próprio, link que expira) – recomendada se quiser site com marca própria
Conta AWS conferida: plano pago, **região selecionada sa-east-1 (São Paulo)** (confirme em AWS Settings > View all projects > Overview > Additional Info > Region). Tudo é criado em sa-east-1; só o CloudFront (serviço global) fica fora.

```
Navegador ──► CloudFront (site estático, HTTPS, domínio ex.: manageria.seudominio.com.br)
                 │
                 ├─► S3 "site" (sa-east-1, privado, acesso só pelo CloudFront)
                 │
                 └─► POST /cadastro ──► API Gateway HTTP API (sa-east-1)
                                            │
                                            ▼
                                     Lambda (sa-east-1)
                                     1. valida os campos e o consentimento
                                     2. grava na tabela DynamoDB (sa-east-1)
                                     3. gera link do S3 "downloads" que expira em 15 min
                                            │
                                            ▼
                                 S3 "downloads" (sa-east-1, privado) – ManagerIA-publico.exe
```

Componentes:
| Peça | Configuração |
|------|--------------|
| S3 site | Privado, Block Public Access ligado, acesso via CloudFront (OAC). |
| S3 downloads | Privado, criptografado, versionamento ligado (guarda versões antigas do exe). |
| CloudFront | HTTPS obrigatório, certificado do domínio, cabeçalhos de segurança. |
| API Gateway (HTTP API) | Rota POST /cadastro, CORS só para o domínio do site, limite de requisições (throttling). |
| Lambda | Node.js ou Python; permissão só para gravar na tabela e ler o objeto do exe. |
| DynamoDB | Tabela `manageria-testadores` (chave: e-mail), sob demanda, criptografada, backup contínuo (PITR). |
| Anti-spam | Limite de requisições no API Gateway + captcha no formulário (ex.: Cloudflare Turnstile ou AWS WAF CAPTCHA). |
| Opcional | Amazon SES para mandar o link por e-mail (confirma que o e-mail é real). |
| Custos | Orçamento (AWS Budgets) com alerta; com poucos testadores o custo é baixo (centavos a poucos dólares por mês). |

Infraestrutura descrita em código (AWS CDK ou CloudFormation) para recriar/apagar tudo de uma vez.

## Fase 3 – Site
- Uma página: logo, o que o Manager IA faz, requisitos (Windows 10/11, executar como administrador), capturas de tela (as de `prototipo\telas`), formulário, link para política e termos.
- Depois do envio: botão "Baixar Manager IA" + hash SHA-256 do arquivo para conferência.

## Fase 4 – Acompanhamento
- Exportar a lista de testadores (Excel/CSV) para o autor.
- Opcional: o programa público pergunta na primeira abertura se pode avisar quando houver versão nova (sem enviar dados da máquina sem consentimento).

## Ordem sugerida
1. Fase 0 (versão pública + assinatura) – sem isso não publicar.
2. Fase 1 (textos LGPD).
3. Opção A para começar já, ou Opção B para o site próprio.
4. Testar com 2–3 pessoas conhecidas antes de divulgar.

## Pendências de decisão
- Opção A (Microsoft 365) ou B (AWS).
- Domínio do site (ex.: subdomínio próprio).
- Qual certificado de assinatura de código.
