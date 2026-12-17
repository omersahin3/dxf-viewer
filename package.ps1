<#
  DXF Görüntüleyici'yi .NET kurulumu gerektirmeyen, tek dosyalık bir Windows uygulamasına (dist\dxf-viewer.exe) dönüştürür.
  Arayüz, ayarlar ve .NET çalışma zamanı exe'nin içindedir; exe'nin yanında başka dosya bulunmaz.
  Veritabanı (viewer.db) ve yüklenen dosyalar her kullanıcının %LOCALAPPDATA%\dxf-viewer klasöründe tutulur.
  exe çift tıklanınca konsol penceresi açılmaz; arayüz kendi penceresinde açılır, pencere kapanınca uygulama da kapanır.
  Kullanım:  powershell -ExecutionPolicy Bypass -File .\package.ps1 [-SkipUiBuild] [-SampleData <arşiv.zip>]
    -SkipUiBuild  Angular arayüzünü yeniden derlemez (wwwroot hazırsa).
    -SampleData   İlk açılışta veri klasörüne çıkarılacak örnek veri arşivi (viewer.db, files/); exe'ye gömülür.
                  Arşiv değişince (yeni exe) veri klasöründeki önceki veriler backup-… klasörüne taşınıp yeniden kurulur.
                  Verilmezse exe boş bir proje listesiyle açılır.
                  Arşiv aynı şema sürümüyle üretilmelidir (ör. docs\Örnek Mimari Projeler\tutorial\kayit\ornek-veri.py).
#>
param([switch]$SkipUiBuild, [string]$SampleData)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$localDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $localDotnet 'dotnet.exe')) { $env:PATH = "$localDotnet;$env:PATH" }
if (-not ((dotnet --list-sdks 2>$null) -match '^10\.')) { throw '.NET 10 SDK bulunamadı (bkz. README).' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$api = Join-Path $root 'backend\src\DxfViewer.Api'
$publishArgs = @()
if ($SampleData) {
    if (-not (Test-Path -LiteralPath $SampleData -PathType Leaf) -or [IO.Path]::GetExtension($SampleData) -ne '.zip') {
        throw "Örnek veri arşivi bulunamadı (.zip olmalı): $SampleData"
    }
    $SampleData = (Resolve-Path -LiteralPath $SampleData).ProviderPath
    $publishArgs += "-p:DesktopSampleData=$SampleData"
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
if (-not (Test-Path (Join-Path $api 'wwwroot\index.html'))) { throw 'Arayüz derlenmemiş; -SkipUiBuild olmadan çalıştırın.' }

$dist = Join-Path $root 'dist'
$publish = Join-Path $dist '.publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Write-Host 'Tek dosya olarak yayımlanıyor (win-x64, .NET ve arayüz dahil)...'
dotnet publish (Join-Path $api 'DxfViewer.Api.csproj') -c Release -r win-x64 --self-contained true `
    -p:DesktopPackage=true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:IsTransformWebConfigDisabled=true @publishArgs -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Yayımlama başarısız.' }

# Yayın klasöründe exe'nin yanında kalan wwwroot vb. kopyalar exe'nin içinde de bulunur; yalnızca exe alınır.
$exe = Join-Path $dist 'dxf-viewer.exe'
Move-Item -Force (Join-Path $publish 'DxfViewer.Api.exe') $exe
Remove-Item -Recurse -Force $publish

Write-Host ("`nPaket hazır: {0}  ({1:N0} MB)" -f $exe, ((Get-Item $exe).Length / 1MB)) -ForegroundColor Green
Write-Host "Veriler çalıştırıldığı bilgisayarda: $env:LOCALAPPDATA\dxf-viewer"
if ($SampleData) { Write-Host "Örnek veri gömüldü: $SampleData" }
