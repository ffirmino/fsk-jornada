# FSK Jornada — app Android (.NET MAUI)

Guia para quem nunca mexeu com MAUI: o que instalar, como rodar contra a API local, como o projeto está organizado e como gerar o APK.

O app fica em `mobile/`, numa solução própria (`mobile/FskJornada.Mobile.slnx`). Ela é separada da solução principal porque compilar MAUI exige o workload do Android: assim `dotnet test` na raiz e o Docker continuam funcionando em qualquer máquina.

## 1. Instalar (uma vez)

1. No **Visual Studio Installer**, clique em *Modificar* na sua instalação do Visual Studio 2026 e marque a carga de trabalho **Desenvolvimento .NET Multi-platform App UI**. Ela já traz o SDK do Android, o JDK e o emulador.
2. Abra o Visual Studio e vá em **Ferramentas › Android › Gerenciador de Dispositivos Android**. Crie um emulador (sugestão: *Pixel 7*, Android 15 ou 16, imagem **x86_64** com *Google APIs*).
3. Para o emulador rodar rápido, o Windows precisa da **Plataforma do Hipervisor do Windows** ligada: *Ativar ou desativar recursos do Windows* › marque *Plataforma do Hipervisor do Windows* › reinicie.

Pelo terminal dá para conferir: `dotnet workload list` deve mostrar `maui-android`. Se não mostrar: `dotnet workload install maui-android`.

## 2. Rodar no emulador

1. Suba a API normalmente: `dotnet run --project src/FskJornada.Api`. Ela atende em `http://localhost:5180`.
2. Abra `mobile/FskJornada.Mobile.slnx` no Visual Studio.
3. Na barra de cima, escolha o emulador no lugar de *Windows Machine*: seta ao lado do botão ▶ › *Emuladores do Android*.
4. Aperte **F5**. A primeira compilação demora alguns minutos, porque baixa os pacotes do AndroidX.
5. Entre com um usuário demo, por exemplo `operador@fsk.local` / `Fsk@2026`.

No emulador, **10.0.2.2 é o "localhost" do seu PC**, e por isso o endereço padrão do app em Debug é `http://10.0.2.2:5180`. Para mudar, toque em *Servidor* na tela de login.

### Testando o que o app tem de especial

| O quê | Como fazer no emulador |
|---|---|
| Biometria | No Android do emulador: *Configurações › Segurança › Bloqueio de tela*: crie um PIN e depois cadastre uma *Impressão digital*. Na hora de tocar o sensor, use os **⋯ (Controles estendidos) › Fingerprint › Touch sensor**. |
| Localização | **⋯ › Location**: escolha um ponto e clique em *Set location*. Para testar o alerta de cerca, use um ponto longe do estabelecimento. |
| GPS falso | Em *Opções do desenvolvedor › Selecionar app de local fictício*, instale um app de "fake GPS". A marcação sai com "localização simulada" e o espelho do coordenador mostra o alerta. |
| Sem internet | Ligue o **modo avião** e bata o ponto: aparece "Sem internet: marcação guardada". Desligue o modo avião: a marcação sobe sozinha com a hora em que foi feita. |
| Recusa offline | Uma marcação offline com mais de 72 h, ou de um período já fechado, é recusada e aparece em *Conta › Recusadas*. A pessoa então pede ajuste ao RH. |

## 3. Rodar no seu celular

1. No celular: *Configurações › Sobre o telefone* › toque 7 vezes em *Número da versão* para liberar as **Opções do desenvolvedor**. Depois ligue *Depuração USB*.
2. Ligue o cabo e aceite a chave RSA que aparece no celular. Ele aparece no Visual Studio, na lista de *Dispositivos locais do Android*.
3. Para o celular enxergar a API do PC sem mexer em firewall, rode uma vez por sessão:
   ```powershell
   & "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe" reverse tcp:5180 tcp:5180
   ```
   Isso faz o `localhost:5180` **do celular** apontar para o PC. No app, em *Servidor*, use `http://localhost:5180`.

## 4. Como o projeto está organizado

```
mobile/
├─ FskJornada.Mobile.slnx         solução só do app
├─ Directory.Build.props          regras de compilação do app (não herda as da raiz)
├─ Directory.Packages.props       versões dos pacotes do app
└─ FskJornada.Mobile/
   ├─ MauiProgram.cs              "Program.cs" do app: fontes e injeção de dependência
   ├─ App.xaml(.cs)               ciclo de vida: tela inicial, enviar fila ao voltar para o app
   ├─ AppShell.xaml               navegação: login + abas Ponto, Espelho, Conta
   ├─ Paginas/                    telas em XAML; o .xaml.cs só liga a tela ao ViewModel
   ├─ ViewModels/                 estado e ações de cada tela (MVVM)
   ├─ Servicos/                   API, sessão, fila offline, GPS, biometria
   ├─ Modelos/Api.cs              DTOs da API + contexto de JSON gerado na compilação
   ├─ Conversores.cs              ajudantes de binding (texto → visível etc.)
   ├─ Resources/                  ícone, splash, fontes, cores e estilos
   └─ Platforms/Android/          o que é só do Android: manifesto, Activity, biometria
```

### Os conceitos que você vai usar

- **XAML + binding.** A tela (`PontoPage.xaml`) não tem lógica. Ela faz `{Binding Relogio}` e `Command="{Binding BaterPontoCommand}"`, e o `x:DataType` no topo faz o compilador conferir esses nomes.
- **MVVM com CommunityToolkit.Mvvm.**
  - No ViewModel, `[ObservableProperty] public partial string Relogio { get; set; }` gera a propriedade que avisa a tela quando muda.
  - `[RelayCommand] async Task BaterPontoAsync()` gera o `BaterPontoCommand`.
  - É o mesmo papel do `signal` e do `(click)` no Angular.
- **Injeção de dependência.**
  - É igual à da API: os registros ficam em `MauiProgram.cs`.
  - As páginas recebem o ViewModel pelo construtor, e o ViewModel recebe os serviços.
  - Serviço com estado (sessão, fila) é `Singleton`; tela e ViewModel são `Transient`.
- **Shell.** A navegação é por rota: `Shell.Current.GoToAsync("//app/ponto")`. O `//` troca a pilha inteira (do login para as abas).
- **APIs do aparelho.** Ficam no próprio MAUI: `Geolocation`, `Connectivity`, `SecureStorage`, `Preferences`, `Permissions`. A biometria usa o `BiometricPrompt` do AndroidX, em `Platforms/Android/BiometriaAndroid.cs`.

### O caminho de um toque em "Registrar entrada"

1. **Botão → comando.** `PontoPage.xaml` liga o botão a `BaterPontoCommand`, que chama `PontoViewModel.BaterPontoAsync()`.
2. **Identidade.** `IBiometria.ConfirmarAsync` abre a janela do sistema (digital, rosto ou PIN do celular). Cancelou, não marca.
3. **Localização.** `Localizacao.LerAsync` pede a permissão na primeira vez e lê o GPS. Ela marca `Simulada` quando o Android diz que é GPS falso. Sem GPS, segue sem local.
4. **Envio.** `ApiCliente.MarcarAsync` faz o `POST /api/v1/marcacoes` com o token do dispositivo e uma chave de idempotência.
5. **Sem rede.** Se não houver conexão, `FilaOffline.AdicionarAsync` grava no SQLite do celular. Depois o `Sincronizador` envia com `offline: true` e a mesma chave, então reenviar nunca duplica.

### Onde mexer

| Quero… | Arquivo |
|---|---|
| mudar cores, fonte ou botões | `Resources/Styles/Cores.xaml` e `Estilos.xaml` |
| mudar o texto ou o layout de uma tela | `Paginas/*.xaml` (com o app rodando, o *Hot Reload* do XAML aplica sem recompilar) |
| usar um endpoint novo da API | `Modelos/Api.cs` (DTO + linha `[JsonSerializable]`) e `Servicos/ApiCliente.cs` |
| mudar o endereço padrão de produção | `Servicos/Configuracao.cs` (`EnderecoPadrao`, no `#else`) |
| pedir outra permissão do Android | `Platforms/Android/AndroidManifest.xml` |

Para depurar, ponha breakpoints no C# normalmente. Os logs do Android ficam em **Exibir › Outras janelas › Log de Dispositivos (Logcat)**.

> Todo tipo novo que vai ou volta da API precisa entrar no `JsonApi` (em `Modelos/Api.cs`). No Release o app é "trimado" e o JSON por reflexão fica desligado; sem isso, funciona em Debug e quebra no APK.

## 5. Gerar o APK

**APK de teste.**
- **Pelo CI:** o CI gera um APK a cada push. Abra o run no GitHub › *Artifacts* › `fsk-jornada-apk`. Ele vem assinado com a chave de debug: serve para o piloto, não para a Play Store.
- **Na sua máquina:**
  ```powershell
  dotnet publish mobile\FskJornada.Mobile\FskJornada.Mobile.csproj -c Release -f net10.0-android -r android-arm64 -o publicado
  ```
  O arquivo `publicado\br.com.fskit.jornada-Signed.apk` é o que se instala.
- **Para instalar:** mande o arquivo pelo WhatsApp ou e-mail, abra no celular e permita "instalar apps desconhecidos" para esse app. Ou, pelo cabo: `adb install publicado\br.com.fskit.jornada-Signed.apk`.

**APK de produção (assinado com a chave da FSK).** Crie a chave **uma vez** e guarde-a com a senha num lugar seguro: sem ela não dá para atualizar o app depois.
```powershell
keytool -genkeypair -v -keystore fsk-jornada.keystore -alias fskjornada -keyalg RSA -keysize 2048 -validity 10000
dotnet publish mobile\FskJornada.Mobile\FskJornada.Mobile.csproj -c Release -f net10.0-android -r android-arm64 -o publicado `
  -p:AndroidKeyStore=true -p:AndroidSigningKeyStore=fsk-jornada.keystore -p:AndroidSigningKeyAlias=fskjornada `
  -p:AndroidSigningKeyPass=env:FSK_KEY_PASS -p:AndroidSigningStorePass=env:FSK_KEY_PASS
```
Antes de distribuir:
- Troque `EnderecoPadrao` (Release) em `Configuracao.cs` pelo domínio de produção.
- Suba `ApplicationVersion` (número inteiro) e `ApplicationDisplayVersion` no `.csproj`.

## 6. Regras que valem para o app

**Biometria**
- Nenhum dado biométrico sai do celular.
- A marcação guarda só `biometria_ok` e o tipo de confirmação (`biometria` ou `credencial_aparelho`).
- Celular sem bloqueio de tela marca sem essa confirmação.

**Offline**
- Vale a hora do celular, dentro de limites. A API recusa marcação:
  - com mais de **72 h** (`Ponto:OfflineMaxHoras`);
  - com hora no futuro (mais de 2 min);
  - em período já fechado;
  - a menos de 1 minuto de outra marcação.
- O espelho mostra "feita sem internet (hora do celular)" para o coordenador conferir.
- A hora em que o servidor recebeu fica guardada.

**GPS simulado**
- Não bloqueia a marcação: registra e alerta no espelho, como o "fora da cerca".

**Dispositivo**
- Cada pessoa autoriza o celular no primeiro login.
- Revogar em *Meus dispositivos*, no portal, bloqueia na hora. O app pede para entrar de novo.

**Dados no celular**
- Tokens ficam no `SecureStorage` (Keystore do Android).
- A fila fica no SQLite privado do app.
- O backup automático do Android está desligado (`allowBackup=false`).

### Selfie na marcação

- Quando a empresa liga a selfie (portal › Aparência), o app abre a câmera depois da biometria. Foto pequena: até 640 px, JPEG 70% (~50 KB).
- **Opcional**: cancelar a câmera segue sem foto. **Obrigatória**: sem foto não marca (o servidor também recusa com `selfie_obrigatoria`).
- O modo vem em `GET /marcacoes/hoje` e fica guardado no celular: sem internet vale o último modo conhecido, e a foto vai na fila junto com a marcação.
- A câmera do Android pode abrir na traseira; a pessoa vira para a frontal no próprio app de câmera (o `MediaPicker` não escolhe a lente).

### Atestados pelo app

- Aba **Atestados**: tipo (atestado em dias ou comparecimento em horas), datas e o arquivo. O botão principal abre a **câmera**; também dá para escolher da galeria ou um PDF.
- A foto já sai girada e reduzida (até 1800 px, JPEG 80%), em poucas centenas de KB; o limite da API é 5 MB. O envio usa um prazo de 2 minutos (a marcação continua com 15 s).
- A permissão de câmera é pedida só quando a pessoa toca em "Tirar foto". A foto não vai para a galeria.
- No emulador, a câmera traseira mostra uma cena virtual (sala 3D): serve para testar o fluxo. Em *Extended controls › Camera* dá para usar a webcam do PC.
- O colaborador vê só o status (Com o RH, Aceito, Recusado com o motivo, Cancelado); a leitura da IA é exclusiva do RH.

## 7. Problemas comuns (vistos na primeira instalação)

| Sintoma | Solução |
|---|---|
| `http://10.0.2.2:5180` não abre no navegador do PC | Normal: esse endereço só existe **dentro** do emulador. No PC use `http://localhost:5180/health`; no Chrome do emulador, `http://10.0.2.2:5180/health`. |
| Build: *"the following workloads must be installed: maui-android"* (e NU1012) | O `global.json` faz o build usar o SDK .NET mais novo da máquina, que pode não ter o MAUI do Visual Studio. Na pasta do repositório, como Administrador: `dotnet workload install maui-android`. |
| O ▶ do Visual Studio mostra só "Android" e não lista o emulador | Não pode existir `Properties/launchSettings.json` no projeto do app: um perfil ali toma o lugar do seletor de dispositivos. Apague, reabra o Visual Studio e escolha o emulador na seta do ▶. Confira também *Tools › Options › .NET MAUI › Android*: **Android SDK Location** = `C:\Program Files (x86)\Android\android-sdk`. Enquanto isso, dá para rodar pelo terminal (abaixo). |
| Relógio do emulador 3 horas adiantado (UTC) | Ver abaixo: acertar o fuso pelo `adb`. |

Rodar o app sem o Visual Studio (compila, instala no emulador ligado e abre):

```powershell
cd D:\SOURCE\Pessoal\FSKJornada\mobile\FskJornada.Mobile
dotnet build -t:Run -f net10.0-android
```

Acertar o fuso do emulador para Brasília:

```powershell
$adb = "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe"
& $adb devices                                   # deve listar emulator-5554  device
& $adb shell settings put global auto_time_zone 0
& $adb shell service call alarm 3 s16 America/Sao_Paulo
```
