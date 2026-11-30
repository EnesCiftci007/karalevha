# Veritabaninin yedegini alir (pg_dump, sikistirilmis "custom" bicim). Yalnizca okur; veritabaninda hicbir
# seyi degistirmez.
#
# Kullanim:
#   $env:KARALEVHA_YEDEK_DB = 'postgresql://kullanici:sifre@sunucu:5432/veritabani?sslmode=require'
#   .\scripts\yedekle.ps1                       # %LOCALAPPDATA%\Karalevha\yedekler klasorune
#   .\scripts\yedekle.ps1 -Klasor D:\yedek -Sakla 30
#
# Baglanti URI biciminde (Render/Neon "External Database URL") ya da Npgsql biciminde
# (Host=...;Port=...;Database=...;Username=...;Password=...) olabilir. Sifre komut satirina yazilmaz;
# pg_dump'a ortam degiskeniyle (PGPASSWORD) verilir ve betik bitince silinir.
#
# Not: Yuklenen dosyalar (R2 / wwwroot\uploads) bu yedege dahil degildir; onlarin yedegi depolama
# saglayicisinda ayrica alinir. pg_dump surumu sunucunun surumunden eski olmamali.

param(
    [string]$Baglanti = $env:KARALEVHA_YEDEK_DB,
    [string]$Klasor = (Join-Path $env:LOCALAPPDATA 'Karalevha\yedekler'),
    # En yeni kac yedek tutulsun (eskiler silinir). 0: hicbiri silinmez.
    [int]$Sakla = 14
)

$ErrorActionPreference = 'Stop'

if (-not $Baglanti) { throw 'Baglanti yok: -Baglanti verin ya da KARALEVHA_YEDEK_DB ortam degiskenini tanimlayin.' }

$pgBin = if ($env:KARALEVHA_PG_BIN) { $env:KARALEVHA_PG_BIN } else {
    Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Name -replace '\D', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName 'bin' } |
        Where-Object { Test-Path (Join-Path $_ 'pg_dump.exe') } |
        Select-Object -First 1
}
if (-not $pgBin) { throw 'pg_dump bulunamadi. PostgreSQL kurun ya da KARALEVHA_PG_BIN ortam degiskenini bin klasorune ayarlayin.' }

function ConvertFrom-Baglanti([string]$text) {
    $p = @{ Host = 'localhost'; Port = '5432'; Database = ''; User = ''; Password = ''; SslMode = '' }
    if ($text -match '^postgres(ql)?://') {
        $uri = [Uri]$text
        $p.Host = $uri.Host
        if ($uri.Port -gt 0) { $p.Port = "$($uri.Port)" }
        $p.Database = $uri.AbsolutePath.TrimStart('/')
        $userInfo = $uri.UserInfo.Split(':', 2)
        $p.User = [Uri]::UnescapeDataString($userInfo[0])
        if ($userInfo.Count -gt 1) { $p.Password = [Uri]::UnescapeDataString($userInfo[1]) }
        if ($uri.Query -match 'sslmode=([^&]+)') { $p.SslMode = $Matches[1] }
    } else {
        foreach ($part in $text.Split(';')) {
            $kv = $part.Split('=', 2)
            if ($kv.Count -ne 2) { continue }
            $key = $kv[0].Trim().ToLowerInvariant() -replace '\s', ''
            $value = $kv[1].Trim()
            switch ($key) {
                { $_ -in 'host', 'server' } { $p.Host = $value }
                'port' { $p.Port = $value }
                { $_ -in 'database', 'db' } { $p.Database = $value }
                { $_ -in 'username', 'userid', 'user' } { $p.User = $value }
                'password' { $p.Password = $value }
                'sslmode' { $p.SslMode = $value.ToLowerInvariant() }
            }
        }
    }
    if (-not $p.Database) { throw 'Baglantida veritabani adi yok.' }
    return $p
}

$db = ConvertFrom-Baglanti $Baglanti
New-Item -ItemType Directory -Force $Klasor | Out-Null
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmmss'
$file = Join-Path $Klasor "$($db.Database)_$stamp.dump"

$saved = @{ PGHOST = $env:PGHOST; PGPORT = $env:PGPORT; PGUSER = $env:PGUSER; PGPASSWORD = $env:PGPASSWORD; PGDATABASE = $env:PGDATABASE; PGSSLMODE = $env:PGSSLMODE }
try {
    $env:PGHOST = $db.Host
    $env:PGPORT = $db.Port
    $env:PGUSER = $db.User
    $env:PGPASSWORD = $db.Password
    $env:PGDATABASE = $db.Database
    if ($db.SslMode) { $env:PGSSLMODE = $db.SslMode }

    Write-Host "Yedek aliniyor: $($db.Database) @ $($db.Host):$($db.Port)"
    # --no-owner / --no-privileges: yedek baska bir kullaniciyla (yerelde) geri yuklenebilsin
    & "$pgBin\pg_dump.exe" --format=custom --no-owner --no-privileges --file "$file"
    if ($LASTEXITCODE -ne 0) {
        Remove-Item $file -ErrorAction SilentlyContinue
        throw "pg_dump basarisiz (cikis kodu $LASTEXITCODE)."
    }

    # Dosya okunabiliyor mu: icindekiler listelenebilmeli
    $entries = & "$pgBin\pg_restore.exe" --list "$file" | Where-Object { $_ -match 'TABLE DATA' }
    if ($LASTEXITCODE -ne 0 -or -not $entries) { throw "Yedek dosyasi okunamadi: $file" }
} finally {
    foreach ($k in $saved.Keys) { Set-Item "env:$k" -Value $saved[$k] -ErrorAction SilentlyContinue; if (-not $saved[$k]) { Remove-Item "env:$k" -ErrorAction SilentlyContinue } }
}

$size = [math]::Round((Get-Item $file).Length / 1KB, 1)
Write-Host "Yedek hazir: $file ($size KB, $(@($entries).Count) tablo verisi)"

if ($Sakla -gt 0) {
    $old = Get-ChildItem $Klasor -Filter "$($db.Database)_*.dump" | Sort-Object Name -Descending | Select-Object -Skip $Sakla
    foreach ($f in $old) { Remove-Item $f.FullName; Write-Host "Eski yedek silindi: $($f.Name)" }
}
