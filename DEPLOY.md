# FSK Jornada — deploy e piloto

Um servidor Linux com Docker roda tudo: PostgreSQL 17, API, portal com HTTPS automático (Caddy + Let's Encrypt) e backup diário do banco.

```
Internet ──443──▶ web (Caddy: portal + HTTPS) ──/api──▶ api (.NET 10, Hangfire) ──▶ postgres
                                                                         backup ──▶ ./backups
```

Só as portas 80 e 443 ficam abertas. O banco não é exposto.

## 1. Servidor

- VPS com 2 vCPU / 4 GB de RAM / 40 GB de disco atende o piloto com folga (Ubuntu 24.04 LTS).
- Instale o Docker: `curl -fsSL https://get.docker.com | sh`
- Firewall: libere 22, 80 e 443 (`ufw allow OpenSSH && ufw allow 80 && ufw allow 443 && ufw enable`).
- Fuso do servidor não importa: o banco guarda UTC e as rotinas agendam em America/Sao_Paulo.

## 2. DNS

Crie um registro **A** (e AAAA, se tiver IPv6) de `ponto.suaempresa.com.br` para o IP do servidor **antes** de subir. O Caddy só consegue emitir o certificado com o DNS já resolvendo.

## 3. Configuração

```bash
git clone https://github.com/ffirmino/fsk-jornada.git && cd fsk-jornada
cp .env.example .env && chmod 600 .env
```

Preencha o `.env`. Para gerar os segredos:

```bash
openssl rand -base64 32 | tr -d '/+='      # PG_OWNER_SENHA e PG_APP_SENHA (uma de cada)
openssl rand -base64 64 | tr -d '\n'       # JWT_CHAVE
```

- `PRIMEIRO_*`: só valem com o banco vazio. Criam a empresa e o **administrador do sistema** (Admin + RH + superadmin, que é quem vê a tela Administração). A senha precisa seguir a política (mín. 8 caracteres, com letras e números).
- `SMTP_*`: sem SMTP os e-mails (convites, aprovações, lembretes, alertas) só aparecem no log da API.
- `TABELAS_FONTE_URL`: endereço do arquivo de tabelas legais publicado pela FSK (seção 7). Vazio = só cadastro manual.

## 4. Subir

```bash
docker compose -f docker-compose.prod.yml up -d --build
docker compose -f docker-compose.prod.yml ps          # api deve ficar "healthy"
docker compose -f docker-compose.prod.yml logs -f api # migrations + primeiro acesso aparecem aqui
```

Na primeira subida a API aplica as migrations (como `fsk_owner`), instala o schema do Hangfire e cria o primeiro acesso. Depois ela conecta como `fsk_app`, que não ignora o RLS.

Abra `https://ponto.suaempresa.com.br`, entre com o administrador e **apague as variáveis `PRIMEIRO_*` do `.env`**.

## 5. Primeiro acesso (checklist do RH)

1. **Estabelecimentos**: endereço e raio da cerca virtual (se for usar).
2. **Jornadas**: confira a "Comercial" criada e cadastre as demais.
3. **Feriados**: nacionais já vêm; inclua os municipais/estaduais.
4. **Equipes** e **gestores**.
5. **Colaboradores**: cadastre e envie os convites. O administrador também precisa de um colaborador vinculado se for bater ponto (sem isso "Meu ponto" avisa que não há vínculo).
6. **Fechamento**: confira o dia de início do período.
7. **Administração** (superadmin): confira as rotinas agendadas e as vigências das tabelas legais.

## 6. Backup e restauração

O serviço `backup` gera `./backups/fsk_jornada_AAAA-MM-DD_HHMM.dump` todo dia às `BACKUP_HORA` (Brasília) e apaga os arquivos com mais de `BACKUP_RETENCAO_DIAS`.

**Cópia fora do servidor é obrigatória**: um backup que fica só no mesmo disco não protege contra a perda do servidor. Exemplo com rclone para um bucket S3/B2/Drive (crontab do host):

```bash
0 5 * * * rclone sync /opt/fsk-jornada/backups remoto:fsk-jornada-backups
```

Os anexos (atestados) ficam no volume `anexos`. Inclua-o na cópia externa:

```bash
docker run --rm -v fsk-jornada-prod_anexos:/dados -v $PWD/backups:/saida alpine \
  tar czf /saida/anexos_$(date +%F).tar.gz -C /dados .
```

Backup manual a qualquer momento:

```bash
docker compose -f docker-compose.prod.yml exec backup /bin/sh /backup.sh agora
```

Restauração (com a API parada):

```bash
docker compose -f docker-compose.prod.yml stop api
docker compose -f docker-compose.prod.yml exec -T postgres dropdb -U fsk_owner fsk_jornada
docker compose -f docker-compose.prod.yml exec -T postgres createdb -U fsk_owner fsk_jornada
docker compose -f docker-compose.prod.yml exec -T postgres pg_restore -U fsk_owner -d fsk_jornada < backups/ARQUIVO.dump
docker compose -f docker-compose.prod.yml start api
```

O dump traz os grants e as políticas de RLS. O papel `fsk_app` é do cluster, então já existe. Em um servidor novo ele é criado pelo `deploy/postgres/01-papeis.sh` na primeira subida.

**Teste a restauração uma vez por mês** em um banco temporário (`createdb restore_teste` + `pg_restore -d restore_teste`).

## 7. Tabelas legais (INSS, IRRF, Simples)

Nenhum valor legal entra no cálculo sem aprovação humana:

- **Rotina diária (6h)**: lê `TABELAS_FONTE_URL`, compara com o que está no banco e cria **propostas**. O superadmin recebe e-mail.
- **Tela Administração**: mostra as diferenças, roda os **casos de conferência** (INSS de R$ 3.000, no teto, do sócio…) com a tabela vigente e com a proposta, e só então permite **Aplicar** ou **Descartar**.
- **Alerta**: a partir de 15/01, se não houver INSS do ano corrente, a tela avisa.

### Publicando a fonte (FSK)

O arquivo segue o formato de `dados/tabelas-legais.json` (`{"versao":1,"tabelas":[{tipo, vigenciaInicio, fonte, dados}]}`). Fluxo sugerido a cada janeiro (ou quando sair portaria):

1. Num ambiente seu, cadastre a nova vigência pela tela, confira os casos e aplique.
2. **Exportar arquivo** na mesma tela.
3. Publique num repositório público só para isso (ex.: `ffirmino/fsk-jornada-tabelas`) e use a URL "raw" em `TABELAS_FONTE_URL` de cada instalação. Um gist público também serve.

Cada instalação recebe a proposta no dia seguinte e o administrador de lá aprova. Se a fonte for comprometida, o pior caso é uma proposta errada esperando conferência; nada é aplicado sozinho.

## 8. Atestados e leitura por IA

- O colaborador envia o atestado (foto ou PDF, até 5 MB) em **Atestados**; o RH aceita (vira abono homologado em cada dia, com o arquivo anexado) ou recusa com motivo.
- Coordenador **não** vê atestados (dado de saúde, LGPD art. 11): só o próprio colaborador e o RH.
- Leitura por IA é opcional. Para ligar: crie uma chave em console.anthropic.com, preencha `IA_CHAVE_API` no `.env`, reinicie a API e, em cada empresa, ligue **Atestados › Ler atestados com IA**.
- A IA só lê campos administrativos (paciente, datas, médico, CRM, assinatura, sinais de rasura); o prompt e o esquema proíbem CID e diagnóstico. A comparação com o pedido é feita em código e gera alertas para o RH. O colaborador não vê a análise.
- Custo aproximado: uma chamada por atestado (e por "Ler de novo"). Sem chave, nada é enviado para fora.
- Avise no aviso de privacidade da empresa que o documento pode ser processado por um operador de IA (Anthropic) quando a leitura estiver ligada.

## 9. Selfie na marcação (app)

- Gere a chave **uma vez**: `openssl rand -base64 32` e coloque em `SELFIE_CHAVE` no `.env`. Guarde-a junto com o backup: sem ela as selfies gravadas não abrem (o arquivo fica cifrado com AES-256-GCM).
- O Admin liga em **Aparência › Selfie na marcação**: Desligada, Opcional (o app pede, dá para pular) ou Obrigatória (sem foto o app não marca), e o prazo de retenção (30 a 1825 dias; padrão 90).
- Vale só para o app. O portal e a extensão não pedem selfie; se a selfie for obrigatória para todos, restrinja a marcação ao celular.
- No espelho aparece um ícone de câmera nas marcações com selfie. Abrem a foto: a própria pessoa, o coordenador da equipe e o RH; cada abertura fica em `ponto.acesso_selfie`.
- A rotina "Expurgo das selfies" (todo dia às 03:30) apaga os arquivos vencidos; o hash da foto continua na marcação, então a cadeia segue íntegra.
- Inclua no aviso de privacidade que a foto é coletada no momento da marcação, para quê e por quanto tempo.

## 9.1 Arquivos fiscais da Portaria 671 (AFD, AEJ e comprovante)

- **Certificado:** a Portaria exige assinatura qualificada (ICP-Brasil). Use um **A1 (.pfx)** do desenvolvedor do REP-P (FSK) ou do empregador. Converta para base64 (`base64 -w0 certificado.pfx`) e coloque em `ASSINATURA_PFX`, com a senha em `ASSINATURA_SENHA`. Sem certificado, a API gera um **certificado de teste** a cada início: os arquivos saem e conferem, mas não valem para a fiscalização. A tela **Relatórios › Fiscal** mostra qual certificado está em uso, a validade e o que falta.
- **REP-P no INPI:** o AFD leva o número de registro do programa no INPI (17 dígitos). Enquanto não houver registro, preencha nada em `REP_NUMERO_INPI`: o campo sai com zeros e a tela avisa. Preencha também `REP_DOCUMENTO_DESENVOLVEDOR` (CNPJ da FSK) e `REP_EMAIL`.
- **AFD:** Relatórios › Fiscal › Baixar AFD (até 1 ano por arquivo). Sai um .zip com `AFD<INPI><CNPJ>REP_P.txt` (leiaute 004, ISO 8859-1) e o `.p7s` (CAdES destacado). Cada marcação tem NSR, CPF, data e hora da marcação e da gravação, coletor, on-line/off-line e o código hash SHA-256 encadeado ao registro anterior da empresa. O hash é gravado na hora da marcação, em `ponto.marcacao_afd` (só inclusão, como a marcação).
- **AEJ:** Relatórios › Fiscal › Baixar AEJ do mês (leiaute 002): vínculos, horários contratuais, marcações tratadas (originais, incluídas e desconsideradas por ajuste, com o motivo), faltas, DSR e o banco de horas.
- **Comprovante:** PDF com os dados do art. 79 e a assinatura PAdES embutida. A pessoa baixa no Início logo depois de marcar (botão PDF) ou clicando na hora da marcação no espelho; coordenador e RH baixam pelo espelho de quem gerem. O Adobe Reader e o validador do ITI mostram a assinatura.
- Antes de usar com fiscal, confira os arquivos no validador do MTE, se disponível, e guarde o Atestado Técnico e Termo de Responsabilidade.

## 9.2 Envio para a contabilidade

- Em **Contabilidade**, o RH cadastra o escritório (nome e até 5 e-mails), o sistema de folha e o código de cada rubrica (horas extras 50/100, noturno, faltas, atrasos, DSR, banco). Pergunte ao escritório os códigos; sem código, o evento só aparece no CSV.
- **Domínio:** gera o `.txt` de lançamentos (registro "10", 48 posições) para *Utilitários › Importação › de Arquivo Texto › de Lançamentos*. O código do empregado é a **matrícula** do colaborador (numérica) e o código da empresa vem da configuração. Confirme com o escritório como o Domínio lê as horas (10h30 = 10,30 ou 10,50).
- **Pacote do mês** (só para mês fechado): folha em CSV, arquivo de importação, ocorrências, espelhos em um PDF assinado, AFD e AEJ com .p7s, atestados aceitos e um LEIA-ME com avisos. Fica guardado em `Armazenamento:Pasta` (`<empresa>/contabilidade/<mês>/`) — entra no backup.
- O escritório recebe um e-mail com o link `https://<domínio>/pacote?token=…` (sem login, vale 1 a 90 dias). Cada download fica registrado (data, IP) e ele confirma o recebimento na página. Reenviar gera um link novo e invalida o anterior; Revogar corta o acesso.
- **Envio automático:** marque *Enviar sozinho quando o mês for fechado*. Com as rotinas ligadas, o pacote é montado em segundo plano (Hangfire) e o e-mail sai quando ele fica pronto. Precisa do SMTP configurado.

## 10. Atualizar versão

```bash
git pull
docker compose -f docker-compose.prod.yml up -d --build
docker image prune -f
```

As migrations rodam na partida. Faça um backup manual antes de atualizar.

## 11. Extensão do Chrome

Na tela de opções da extensão, preencha **Endereço da API** e **Endereço do portal** com `https://ponto.suaempresa.com.br` (o mesmo domínio). O Chrome pede permissão de acesso ao site na primeira vez. Para distribuir no piloto sem a Chrome Web Store, use "Carregar sem compactação" ou uma política de instalação forçada (Google Admin) com o pacote assinado.

## 12. Checklist do piloto

- [ ] DNS resolvendo e HTTPS válido (cadeado sem aviso).
- [ ] `https://.../health` responde `Healthy`.
- [ ] Login do administrador e variáveis `PRIMEIRO_*` removidas.
- [ ] E-mail de teste chegou (convite de um colaborador).
- [ ] 3 a 10 colaboradores convidados, com gestor definido.
- [ ] Uma semana de batidas pelo portal e pela extensão.
- [ ] Um ajuste solicitado → aprovado pelo gestor → homologado pelo RH.
- [ ] Primeiro fechamento de período e espelho impresso/assinado.
- [ ] Card "Marcações íntegras" verde em Fechamento (rotina das 3h rodando).
- [ ] Backup do dia na pasta e cópia externa funcionando; uma restauração de teste feita.
- [ ] Calculadora PJ conferida com a contabilidade para pelo menos um caso real.

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| Caddy em loop "obtaining certificate" | DNS ainda não aponta para o servidor, ou porta 80 bloqueada. |
| API reinicia com "Jwt:Chave precisa de pelo menos 32 bytes" | `JWT_CHAVE` vazio ou curto. |
| `password authentication failed for user "fsk_app"` | `PG_APP_SENHA` mudou depois da primeira subida. Ajuste com `ALTER ROLE fsk_app PASSWORD '...'`. |
| IP de todos os usuários aparece igual | `Proxy__Encaminhado` desligado; ele precisa ficar `true` atrás do Caddy. |
| Rotinas não aparecem na Administração | `Rotinas__Habilitadas=false` ou API ainda subindo. |
