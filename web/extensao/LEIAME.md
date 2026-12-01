# Extensão Chrome — FSK Jornada

Registro de ponto direto do navegador (Manifest V3, sem etapa de build).

## Instalar (modo desenvolvedor)

1. Abra `chrome://extensions` e ligue **Modo do desenvolvedor**.
2. **Carregar sem compactação** → escolha a pasta `web/extensao`.
3. O ID da extensão é fixo: `pobnbchedakbkldcnjaogijlalmjpjpi` (vem da chave do `manifest.json`).
4. Fixe o ícone na barra e entre com o seu e-mail e senha do FSK Jornada.

Por padrão ela fala com `https://localhost:7180`. Para outra API, clique com o botão direito
no ícone → **Opções**.

## O que ela faz

- Login próprio (refresh token guardado só nesta extensão) e autorização automática como
  dispositivo do colaborador — aparece em **Meus dispositivos** no portal, onde pode ser revogada.
- Localização pedida ao navegador; hora oficial é a do servidor.
- Hostname do computador, se o **host nativo** estiver instalado (opcional):
  `powershell -ExecutionPolicy Bypass -File src\FskJornada.NativeHost\instalar-host.ps1`
