# Starts the game server on this PC for players over the Internet (through a Cloudflare tunnel).
# Usage (PowerShell, from the repository root):
#   powershell -ExecutionPolicy Bypass -File tools\server\start-server.ps1
# Then, in a second window:  cloudflared tunnel --url http://127.0.0.1:5055
# See Backend\SELF_HOST_CLOUDFLARE.vi.md.

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$project = Join-Path $root 'Backend\GameBackend\GameBackend.csproj'
$publish = Join-Path $root 'Backend\server-publish'
$data = Join-Path $root 'Backend\server-data'

# The admin password never lives in a file: take it from DOAN_ADMIN_PASSWORD or ask once.
$password = $env:DOAN_ADMIN_PASSWORD
if ([string]::IsNullOrWhiteSpace($password)) {
    $secure = Read-Host 'Mat khau admin (it nhat 12 ky tu)' -AsSecureString
    $password = [Runtime.InteropServices.Marshal]::PtrToStringAuto(
        [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
if ($password.Length -lt 12) { throw 'Mat khau admin phai co it nhat 12 ky tu.' }

Write-Host 'Dang build server (Release)...'
dotnet publish $project -c Release -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Build server that bai.' }

New-Item -ItemType Directory -Force $data | Out-Null

# SECURITY_HASH_SECRET signs land ids and hashed lookups: made once, then kept with the
# database (changing it breaks existing data). Back it up together with game.db.
$secretFile = Join-Path $data 'hash-secret.txt'
if (-not (Test-Path $secretFile)) {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    Set-Content -Path $secretFile -Value ([Convert]::ToBase64String($bytes)) -Encoding ascii -NoNewline
}
$env:SECURITY_HASH_SECRET = (Get-Content $secretFile -Raw).Trim()

$env:ASPNETCORE_ENVIRONMENT = 'Production'
# Only this PC listens: players arrive through cloudflared, never directly.
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5055'
$env:Database__UseSqlite = 'true'
$env:GAME_DB_PATH = Join-Path $data 'game.db'
# The admin name is only listed in the Development settings, so name it here too.
$env:Admin__Usernames = 'admin'
$env:Admin__Password = $password

Write-Host "Server: http://127.0.0.1:5055  |  Database: $env:GAME_DB_PATH"
Write-Host 'Giu cua so nay mo. Nhan Ctrl+C de tat server.'
Set-Location $publish
dotnet GameBackend.dll
