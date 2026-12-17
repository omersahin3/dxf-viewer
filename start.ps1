<#
  DXF Görüntüleyici'yi yerel olarak derler ve başlatır (giriş yoktur; tarayıcıda http://localhost:5080).
  Kullanım:  powershell -ExecutionPolicy Bypass -File .\start.ps1 [-Reset] [-SkipUiBuild]
    -Reset        Görüntüleyicinin veritabanını ve yüklenen dosyaları (backend\src\DxfViewer.Api\data\viewer) silip
                  boş veritabanıyla yeniden başlatır. Aynı klasördeki başka veriler silinmez.
    -SkipUiBuild  Angular arayüzünü yeniden derlemeden yalnızca sunucuyu başlatır.
#>
param([switch]$Reset, [switch]$SkipUiBuild)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# .NET 10 SDK: kullanıcı klasörüne kurulmuş SDK makine genelindekinden önce tercih edilir.
$localDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $localDotnet 'dotnet.exe')) { $env:PATH = "$localDotnet;$env:PATH" }
if (-not ((dotnet --list-sdks 2>$null) -match '^10\.')) {
    throw ".NET 10 SDK bulunamadı. https://dot.net/v1/dotnet-install.ps1 ile kurun: .\dotnet-install.ps1 -Channel 10.0"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$api = Join-Path $root 'backend\src\DxfViewer.Api'
$data = Join-Path $api 'data\viewer'
if ($Reset -and (Test-Path $data)) {
    Write-Host 'Yerel veri siliniyor...' -ForegroundColor Yellow
    Remove-Item -Recurse -Force $data
}

if (-not $SkipUiBuild) {
    Push-Location (Join-Path $root 'frontend')
    try {
        if (-not (Test-Path 'node_modules')) { Write-Host 'npm paketleri kuruluyor...'; npm ci }
        Write-Host 'Arayüz derleniyor...'
        npx ng build
        if ($LASTEXITCODE -ne 0) { throw 'Arayüz derlenemedi.' }
    } finally { Pop-Location }
}

Write-Host "`nDXF Görüntüleyici başlatılıyor: http://localhost:5080  — durdurmak için Ctrl+C" -ForegroundColor Green
Push-Location $api
try { dotnet run --launch-profile http } finally { Pop-Location }
