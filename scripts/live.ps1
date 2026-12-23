# Live phones on the big screen: finds this computer's Wi-Fi address, puts it in the certificate, and opens the live page
# at an address phones on the same Wi-Fi can reach. Phones warn about the certificate once: choose Advanced, Continue.
# Usage: .\scripts\live.ps1

$repo = Split-Path $PSScriptRoot -Parent
# The address of whichever connection reaches the internet (not Docker's or a VPN's virtual ones).
$route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1
$address = (Get-NetIPAddress -InterfaceIndex $route.InterfaceIndex -AddressFamily IPv4 | Select-Object -First 1).IPAddress
if (-not $address) { throw 'No Wi-Fi or network address found. Connect to the Wi-Fi the phones use and try again.' }

$env:REDLINE_LAN_IP = $address
Push-Location $repo
try { docker compose up -d } finally { Pop-Location }

$port = if ($env:REDLINE_HTTPS_PORT) { $env:REDLINE_HTTPS_PORT } else { '8443' }
$url = "https://${address}:$port/live"
Write-Host "Live page: $url"
Write-Host 'If a phone cannot open it, allow Docker Desktop through Windows Firewall on private networks.'
Start-Process $url
