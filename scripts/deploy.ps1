<#
Puts the public demo on a server, or updates the one that is there. docs/HOSTING.md explains how to get a server.

  .\scripts\deploy.ps1 -Server ubuntu@203.0.113.10 -Site redline.duckdns.org -KeyFile $HOME\.ssh\redline.key

It builds the app on this computer (so the server can be small), copies it over, starts it, and checks that it answers.
The server needs nothing installed: only Ubuntu, and a user who may use sudo.
#>
param(
    [Parameter(Mandatory)] [string] $Server,   # user@address
    [Parameter(Mandatory)] [string] $Site,     # the name people type, without https://
    [string] $KeyFile,                         # the server's private key, if ssh doesn't find it by itself
    [int] $SshPort = 22,
    [switch] $Fresh                            # make the fictional season again (needed when the seeder has changed)
)
$ErrorActionPreference = 'Stop'

$repo = Split-Path $PSScriptRoot -Parent
$images = 'redline-api:public', 'redline-seeder:public', 'redline-web:public'
$folder = 'redline'          # on the server, in the user's home
$certificateWaitS = 120      # the first https certificate usually takes seconds, now and then a minute or two

# "accept-new": trust a server the first time, and refuse if it later turns out to be a different one.
$options = @('-o', 'StrictHostKeyChecking=accept-new', '-o', 'ConnectTimeout=15')
if ($KeyFile) { $options += @('-i', $KeyFile, '-o', 'IdentitiesOnly=yes') }

function Assert-Worked([string] $what) { if ($LASTEXITCODE -ne 0) { throw "$what didn't work (see above)." } }
function Invoke-Server([string] $command) { ssh @options -p $SshPort $Server $command; Assert-Worked "On the server: $command" }
function Copy-ToServer([string[]] $files) { scp @options -P $SshPort @files "${Server}:$folder/"; Assert-Worked 'Copying to the server' }

if ($Site -match '[/:]') { throw "-Site is only the name, like redline.duckdns.org (no https://, no /)." }

Write-Host '== Checking the server'
$processor = (Invoke-Server 'uname -m' | Select-Object -Last 1).Trim()
$platform = switch ($processor) { 'x86_64' { 'linux/amd64' } 'aarch64' { 'linux/arm64' } default { throw "The app isn't built for a $processor server." } }
Write-Host "   $processor, so building for $platform"

$work = New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) "redline-deploy-$PID")
$tar = Join-Path $work 'images.tar'
Push-Location $repo
try {
    Write-Host '== Building the app'
    # Compose wants every setting filled in, even to build. The real ones are made on the server.
    $env:POSTGRES_PASSWORD = $env:REDLINE_JWT_SIGNING_KEY = 'made-on-the-server'; $env:SITE_ADDRESS = $Site
    $env:DOCKER_DEFAULT_PLATFORM = $platform
    docker compose -f docker-compose.public.yml build --quiet; Assert-Worked 'Building'
    docker save -o $tar @images; Assert-Worked 'Packing'

    Write-Host "== Copying it over ($([math]::Round((Get-Item $tar).Length / 1MB)) MB)"
    Invoke-Server "mkdir -p $folder"
    Copy-ToServer $tar, 'docker-compose.public.yml', 'scripts/server-setup.sh'
}
finally {
    Remove-Item $work -Recurse -ErrorAction SilentlyContinue
    Remove-Item Env:POSTGRES_PASSWORD, Env:REDLINE_JWT_SIGNING_KEY, Env:SITE_ADDRESS, Env:DOCKER_DEFAULT_PLATFORM -ErrorAction SilentlyContinue
    Pop-Location
}

$mode = if ($Fresh) { 'fresh' } else { '' }
Invoke-Server "sudo bash $folder/server-setup.sh '$Site' $mode"

Write-Host '== Opening it from here, as a visitor would'
$until = (Get-Date).AddSeconds($certificateWaitS)
do {
    curl.exe --silent --fail --max-time 10 --output NUL "https://$Site/health"
    if ($LASTEXITCODE -eq 0) { Write-Host "`nRedline is live: https://$Site" -ForegroundColor Green; exit 0 }
    Start-Sleep -Seconds 5
} while ((Get-Date) -lt $until)

Write-Warning @"
Redline is running on the server, but https://$Site doesn't answer from here yet. Usually it is one of these:
  - the name $Site doesn't point at the server's address yet
  - ports 80 and 443 aren't open in the hosting company's own firewall
Both are explained in docs/HOSTING.md. Nothing needs to be deployed again: once they are right, it starts answering by itself.
"@
exit 1
