# FSK Jornada

Controle de ponto, timesheet e calculadora CLT x PJ x Cooperado — **FSK IT**.

Arquitetura completa: doc "FSK Jornada — Documento de Arquitetura".

## Stack

- API: .NET 10 (LTS), ASP.NET Core minimal APIs, Clean Architecture
- Banco: PostgreSQL 17, EF Core 10 (Npgsql), snake_case
- Portal: Angular (a partir do bloco 2) · App: .NET MAUI (Fase 2)

## Estrutura

```
src/
  FskJornada.Domain           entidades e regras (sem dependências)
  FskJornada.Calculo          motor de cálculo puro (blocos 4 e 6)
  FskJornada.Application      casos de uso e porta de dados (IJornadaDbContext)
  FskJornada.Infrastructure   EF Core, migrations, interceptores (tenant, sessão PG, auditoria)
  FskJornada.Api              endpoints, ProblemDetails, OpenAPI, health checks
tests/
  FskJornada.Domain.Tests
  FskJornada.Calculo.Tests
  FskJornada.Api.IntegrationTests   PostgreSQL real (Testcontainers)
```

## Rodando local

Pré-requisitos: .NET SDK 10 (vem com o Visual Studio 2026), Docker Desktop e Node.js 22 LTS ou mais novo.

```powershell
docker compose up -d                       # PostgreSQL em 127.0.0.1:5433 + Mailpit
dotnet tool restore                        # dotnet-ef 10
dotnet run --project src/FskJornada.Api --launch-profile FskJornada.Api
```

Na primeira subida em Development a API aplica as migrations e cria a empresa **FSK Demo**
com quatro usuários (senha `Fsk@2026` para todos):

| E-mail | Perfis |
| --- | --- |
| `admin@fsk.local` | Admin + RH |
| `rh@fsk.local` | RH |
| `coordenador@fsk.local` | Coordenador (gestor da equipe Desenvolvimento) |
| `operador@fsk.local` | Operador |

- Documentação interativa: `https://localhost:7180/scalar` (faça login em `POST /api/v1/auth/login`
  e cole o `accessToken` no botão de autenticação)
- Saúde: `/health` (processo) e `/health/pronto` (banco)
- E-mails de teste (convites): `http://localhost:8025` (Mailpit; nada sai para a internet)
- pgAdmin (opcional): `docker compose --profile ferramentas up -d` → `http://localhost:5050`

### Portal (Angular 22)

```powershell
cd web/portal
npm install
npm start                                  # http://localhost:4200
```

O `ng serve` repassa `/api` para `https://localhost:7180` (`proxy.conf.json`), então a API precisa
estar rodando. O refresh token do portal fica num cookie HttpOnly; o access token só em memória.

## Autenticação

- `POST /api/v1/auth/login` → access token JWT (15 min) + refresh token (30 dias).
  Com `usarCookie: true` (portal) o refresh vai num cookie HttpOnly/SameSite=Strict e não no corpo.
- Refresh rotativo: cada uso gera um novo; reapresentar um já usado revoga a sessão inteira.
- 5 senhas erradas seguidas bloqueiam a conta por 15 min. Limites por IP: 30 logins e 300 refresh por minuto.
- Permissões finas por perfil em `Domain/Core/Permissoes.cs`; cada endpoint exige uma delas.
- **Produção:** defina `Jwt__Chave` (32+ bytes) por variável de ambiente ou user-secrets.
  A chave de `appsettings.Development.json` é só para a máquina local.

## Jornadas e feriados

- Jornada semanal com os 7 dias (guardados em jsonb), tolerâncias, hora extra após horário fixo ou
  pelo excedente da carga, adicional noturno e banco de horas. A API recusa o que a CLT não permite:
  mais de 44h na semana, mais de 10h no dia, jornada acima de 6h sem 1h de intervalo, tolerância
  acima de 5/10 min, HE abaixo de 50% e noturno abaixo de 20%.
- Feriados nacionais são **calculados** (inclusive Sexta-feira Santa pela Páscoa e Consciência
  Negra desde 2024); no banco ficam só os estaduais, municipais e da empresa, opcionalmente por
  estabelecimento e recorrentes.

## Marcação de ponto (bloco 3)

- Pelo **portal** (botão Registrar no Meu ponto) ou pela **extensão do Chrome** (`web/extensao`, ver o LEIAME de lá).
- Cada navegador/extensão vira um **dispositivo** do colaborador na primeira marcação; o usuário vê e revoga em
  *Meus dispositivos*. `POST /api/v1/marcacoes` exige o login **e** o cabeçalho `X-Dispositivo-Token`.
- Hora oficial = servidor. NSR sequencial por empresa (`ponto.nsr_controle`) e hash SHA-256 encadeado por colaborador.
- Três travas contra edição: o `fsk_app` só tem `SELECT/INSERT` em `ponto.marcacao`, um trigger recusa
  `UPDATE/DELETE/TRUNCATE` até para o dono, e `GET /api/v1/marcacoes/cadeia/{colaboradorId}` recalcula a cadeia e
  aponta o primeiro elo adulterado.
- `Idempotency-Key` devolve o mesmo comprovante em reenvios; duas marcações com menos de 60 s são recusadas
  (`Ponto:IntervaloMinimoSegundos`). Fora da cerca do estabelecimento a marcação é aceita e sinalizada com a distância.
- Host nativo opcional (nome do computador): `src/FskJornada.NativeHost/instalar-host.ps1`.

## Convites

O Admin convida pelo e-mail; a pessoa recebe um link de uso único (7 dias) para criar a senha e
já entra. Se o e-mail já tem conta em outra empresa, o acesso é liberado na hora. O link também
volta na resposta para o Admin repassar por outro canal. Em produção, configure `Email__Host`,
`Email__Porta`, `Email__Usuario`, `Email__Senha` e `Portal__Url`; sem `Email:Host` os e-mails só vão para o log.

## Multiempresa: duas barreiras

1. **Filtro global do EF Core**: toda entidade `EntidadeDoTenant` só retorna a empresa ativa,
   e o `TenantId` é carimbado no insert pelo `AuditoriaInterceptor` (nunca vem do cliente).
2. **Row-Level Security no PostgreSQL**: o `ContextoSessaoInterceptor` grava `app.tenant_id`
   em cada conexão, e as policies só liberam as linhas daquela empresa. A API conecta como
   `fsk_app` (sem superusuário e sem BYPASSRLS); as migrations rodam como `fsk_owner`.

> Superusuários ignoram RLS. Nunca use `fsk_owner`/`postgres` na connection string `Default`.

## Auditoria

Cada INSERT/UPDATE/DELETE gera uma linha em `auditoria.audit_log` com o antes/depois em jsonb,
usuário, IP, user agent e correlation id, na mesma transação. `fsk_app` só tem SELECT/INSERT
nessa tabela. Propriedades com `[NaoAuditar]` (ex.: hash de senha) ficam de fora.

## Testes

```powershell
dotnet test
```

Os testes de integração sobem um PostgreSQL 17 via Testcontainers (precisa do Docker rodando).
Para usar um servidor existente, defina `FSK_TEST_PG` com uma conexão de superusuário:

```powershell
$env:FSK_TEST_PG = "Host=127.0.0.1;Port=5433;Username=fsk_owner;Password=fsk_owner_dev"
```

## Migrations

```powershell
dotnet ef migrations add NomeDaMudanca -p src/FskJornada.Infrastructure -s src/FskJornada.Infrastructure -o Persistencia/Migrations
```

Tabelas novas com `tenant_id` precisam de policy de RLS: siga o padrão de
`Persistencia/Migrations/SqlSeguranca.cs`.

## Roadmap do MVP (Fase 1)

- [x] Bloco 1 — Fundação: solução, banco, multiempresa + RLS, auditoria, ProblemDetails, OpenAPI, CI
- [x] Bloco 2a — Autenticação (JWT + refresh), permissões, cadastros e portal Angular com temas
- [x] Bloco 2b — Jornadas, feriados e convite de usuário por e-mail
- [x] Bloco 3 — Marcação (dispositivos, NSR, hash encadeado), portal e extensão Chrome MV3
- [ ] Bloco 4 — Espelho de ponto e motor de apuração
- [ ] Bloco 5 — Ajustes, aprovação e fechamento de período
- [ ] Bloco 6 — Calculadora PJ
- [ ] Bloco 7 — Endurecimento e piloto

## App Android

App .NET MAUI em `mobile/` (solução própria `mobile/FskJornada.Mobile.slnx`): bater ponto com biometria e GPS, fila offline e espelho do mês. Instalação, emulador e APK: veja [MOBILE.md](MOBILE.md).

## Produção

Servidor com Docker, HTTPS automático e backup diário: veja [DEPLOY.md](DEPLOY.md) (`docker-compose.prod.yml` + `.env.example`).
