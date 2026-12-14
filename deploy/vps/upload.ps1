<#
Packs only what the backend image needs (no Unity Library, no local database, no secrets),
copies it to the VPS and runs the setup there. Run from anywhere on the dev machine:

  ./deploy/vps/upload.ps1 -Server root@203.0.113.10                     # first time, free <ip>.sslip.io domain
  ./deploy/vps/upload.ps1 -Server root@203.0.113.10 -Domain game.example.com
  ./deploy/vps/upload.ps1 -Server root@203.0.113.10 -UpdateOnly         # later: new code, same secrets
  ./deploy/vps/upload.ps1 -PackOnly                                     # just build the archive

Uses Windows' built-in tar, scp and ssh. With a password login you are asked twice (scp, ssh);
add an SSH key to skip that.
#>
param(
    [string]$Server,
    [string]$Domain,
    [switch]$UpdateOnly,
    [switch]$PackOnly
)
$ErrorActionPreference = 'Stop'
if (-not $PackOnly -and -not $Server) { throw 'Give -Server user@ip (or -PackOnly).' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Push-Location $repo
try {
    # Same whitelist as the root .dockerignore: backend sources and the Assets files the csproj links.
    $files = New-Object System.Collections.Generic.List[string]
    $files.Add('Dockerfile.railway'); $files.Add('.dockerignore')
    Get-ChildItem 'deploy/vps' -File | Where-Object { $_.Name -notlike '.env*' -and $_.Extension -ne '.ps1' } |
        ForEach-Object { $files.Add('deploy/vps/' + $_.Name) }
    $backend = Join-Path $repo 'Backend/GameBackend'
    Get-ChildItem $backend -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($repo.Length + 1).Replace('\', '/')
        if ($rel -match '^Backend/GameBackend/(bin|obj|data)/') { return }
        if ($rel -match '/appsettings\.(Local|Development)\.json$') { return }
        if ($rel -match '\.(cs|csproj|json)$') { $files.Add($rel) }
    }
    foreach ($line in Get-Content '.dockerignore') {
        if ($line -match '^!(Assets/[^*]+)$') {
            if (-not (Test-Path -LiteralPath $Matches[1])) { throw "Missing file listed in .dockerignore: $($Matches[1])" }
            $files.Add($Matches[1])
        }
    }
    $work = Join-Path ([IO.Path]::GetTempPath()) 'ValeyGalaxy-VPS'
    $null = New-Item -ItemType Directory -Force $work
    $list = Join-Path $work 'files.txt'
    $archive = Join-Path $work 'valeygalaxy-src.tgz'
    [IO.File]::WriteAllLines($list, $files, (New-Object System.Text.UTF8Encoding($false)))
    & "$env:SystemRoot\System32\tar.exe" -czf $archive -T $list
    if ($LASTEXITCODE -ne 0) { throw 'tar failed.' }
    Write-Host ("Packed {0} files -> {1} ({2:N0} KB)" -f $files.Count, $archive, ((Get-Item $archive).Length / 1KB))
    if ($PackOnly) { return }

    & scp $archive "${Server}:/tmp/valeygalaxy-src.tgz"
    if ($LASTEXITCODE -ne 0) { throw 'scp failed.' }
    $run = if ($UpdateOnly) { 'bash deploy/vps/deploy.sh' } else { "bash deploy/vps/server-setup.sh $Domain" }
    $remote = "set -e; mkdir -p /opt/valeygalaxy/src; cd /opt/valeygalaxy/src; " +
              "rm -rf Backend Assets deploy; tar -xzf /tmp/valeygalaxy-src.tgz; rm /tmp/valeygalaxy-src.tgz; " +
              "sed -i 's/\r$//' deploy/vps/*.sh deploy/vps/Caddyfile; $run"
    & ssh -t $Server $remote
    if ($LASTEXITCODE -ne 0) { throw "Remote setup failed (exit $LASTEXITCODE)." }
}
finally { Pop-Location }
