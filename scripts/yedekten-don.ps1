# Bir yedegi YEREL PostgreSQL'de YENI bir veritabanina acar (yedek saglam mi, icinde ne var diye bakmak ya da
# eski bir veriyi bulmak icin). Var olan hicbir veritabaninin ustune yazmaz: hedef varsa durur.
#
# Kullanim:
#   .\scripts\yedekten-don.ps1 -Dosya "$env:LOCALAPPDATA\Karalevha\yedekler\karalevha_2026-11-30_120000.dump"
#   .\scripts\yedekten-don.ps1 -Dosya ... -Hedef karalevha_eski
#
# Yerel sunucu: localhost:5433 (scripts\db-start.ps1). Kullanici ve sifre PGUSER / PGPASSWORD ortam
# degiskenlerinden, yoksa 'postgres' kullanicisi ve psql'in kendi sorusuyla.
#
# Canli veritabanina geri donmek bu betigin isi degil: o, barindirma saglayicisinin panelinden (Render/Neon
# yedekten geri yukleme) ya da README'deki adimlarla, bilerek ve elle yapilir.

param(
    [Parameter(Mandatory = $true)][string]$Dosya,
    [string]$Hedef = ('karalevha_yedek_' + (Get-Date -Format 'yyyyMMdd_HHmmss')),
    [int]$Port = 5433
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dosya)) { throw "Dosya yok: $Dosya" }
if ($Hedef -notmatch '^[a-z_][a-z0-9_]*$') { throw 'Hedef veritabani adi yalnizca kucuk harf, rakam ve _ icermeli.' }

$pgBin = if ($env:KARALEVHA_PG_BIN) { $env:KARALEVHA_PG_BIN } else {
    Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Name -replace '\D', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName 'bin' } |
        Where-Object { Test-Path (Join-Path $_ 'pg_restore.exe') } |
        Select-Object -First 1
}
if (-not $pgBin) { throw 'pg_restore bulunamadi.' }
$user = if ($env:PGUSER) { $env:PGUSER } else { 'postgres' }

$exists = & "$pgBin\psql.exe" -h localhost -p $Port -U $user -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$Hedef'"
if ($LASTEXITCODE -ne 0) { throw 'Yerel PostgreSQL''e baglanilamadi (scripts\db-start.ps1 calisiyor mu?).' }
if ($exists -eq '1') { throw "$Hedef zaten var; ustune yazilmaz. Baska bir -Hedef adi verin." }

& "$pgBin\createdb.exe" -h localhost -p $Port -U $user $Hedef
if ($LASTEXITCODE -ne 0) { throw 'Veritabani olusturulamadi.' }
& "$pgBin\pg_restore.exe" -h localhost -p $Port -U $user --no-owner --no-privileges --dbname $Hedef "$Dosya"
if ($LASTEXITCODE -ne 0) { throw 'Geri yukleme hatayla bitti (ayrintilar yukarida).' }

# Windows PowerShell 5.1 programa giden argümandaki çift tırnağı düşürür: \" ile kaçırılır
$users = & "$pgBin\psql.exe" -h localhost -p $Port -U $user -d $Hedef -tAc 'SELECT count(*) FROM \"Users\"'
Write-Host "Yedek acildi: $Hedef (localhost:$Port), $users kullanici."
