# Instala o host nativo do FSK Jornada para o Chrome do usuário atual (não precisa de administrador).
# Uso: powershell -ExecutionPolicy Bypass -File src\FskJornada.NativeHost\instalar-host.ps1
$ErrorActionPreference = 'Stop'
$idExtensao = 'pobnbchedakbkldcnjaogijlalmjpjpi'
$nomeHost   = 'com.fsk.jornada'
$destino    = Join-Path $env:LOCALAPPDATA 'FSKJornada\NativeHost'
$projeto    = Join-Path $PSScriptRoot 'FskJornada.NativeHost.csproj'

Write-Host "Publicando o host em $destino ..."
dotnet publish $projeto -c Release -r win-x64 --self-contained false -o $destino | Out-Null

$exe = Join-Path $destino 'fsk-jornada-host.exe'
$manifesto = Join-Path $destino "$nomeHost.json"
@{
    name            = $nomeHost
    description     = 'FSK Jornada - informações da máquina para o registro de ponto'
    path            = $exe
    type            = 'stdio'
    allowed_origins = @("chrome-extension://$idExtensao/")
} | ConvertTo-Json | Set-Content -Path $manifesto -Encoding UTF8

foreach ($navegador in 'Google\Chrome', 'Microsoft\Edge') {
    $chave = "HKCU:\Software\$navegador\NativeMessagingHosts\$nomeHost"
    New-Item -Path $chave -Force | Out-Null
    Set-ItemProperty -Path $chave -Name '(default)' -Value $manifesto
}

Write-Host "Pronto. Feche e abra o popup da extensão: o nome do computador aparece no rodapé."
