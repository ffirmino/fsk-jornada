# Remove o host nativo do FSK Jornada do usuário atual.
$nomeHost = 'com.fsk.jornada'
foreach ($navegador in 'Google\Chrome', 'Microsoft\Edge') {
    Remove-Item -Path "HKCU:\Software\$navegador\NativeMessagingHosts\$nomeHost" -ErrorAction SilentlyContinue
}
Remove-Item -Recurse -Force (Join-Path $env:LOCALAPPDATA 'FSKJornada\NativeHost') -ErrorAction SilentlyContinue
Write-Host 'Host nativo removido.'
