<#
  Diag-Net.ps1 — Network Priority & Routing Diagnostics for Netorious.

  Purpose:
    Inspects physical adapters, IP configuration, IPv4/IPv6 interface metrics,
    active and persistent default routes, Windows route selection, live TCP
    connections, and Wi-Fi auto-switching settings.

  Usage (no administrator rights required, read-only):
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Diag-Net.ps1

  The report is printed to the console and saved to Diag-Net.txt next to the script.
#>
param(
    [switch]$NoPause
)

$ErrorActionPreference = 'SilentlyContinue'
$L = New-Object System.Collections.Generic.List[string]

function Say([string]$t = '') { [void]$L.Add($t); Write-Host $t }
function Head([string]$t) { Say ''; Say ('=' * 70); Say $t; Say ('=' * 70) }
function Dump($obj) {
    $txt = ($obj | Format-Table -AutoSize | Out-String -Width 200)
    foreach ($line in $txt -split "`r?`n") { if ($line.Trim()) { Say ('  ' + $line.TrimEnd()) } }
}

Say 'Netorious — Network Diagnostics'
Say ("Date: {0}   PC: {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $env:COMPUTERNAME)

# ---------------------------------------------------------------- 1
Head '1. PHYSICAL ADAPTERS'
Dump (Get-NetAdapter -Physical -ErrorAction SilentlyContinue |
      Select-Object Name, InterfaceIndex, Status, LinkSpeed, PhysicalMediaType, InterfaceDescription)

# ---------------------------------------------------------------- 2
Head '2. IP CONFIGURATION OF ACTIVE ADAPTERS'
$ups = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' })
foreach ($a in $ups) {
    $ip  = Get-NetIPAddress -InterfaceIndex $a.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
           Where-Object { $_.IPAddress -notlike '169.254.*' } | Select-Object -First 1
    $cfg = Get-NetIPConfiguration -InterfaceIndex $a.InterfaceIndex -ErrorAction SilentlyContinue
    $gw  = ($cfg.IPv4DefaultGateway.NextHop | Select-Object -First 1)
    $dns = ($cfg.DNSServer | Where-Object { $_.AddressFamily -eq 2 }).ServerAddresses -join ', '
    Say ("  {0,-24} IP = {1,-16} /{2,-3} GW = {3,-16} DNS = {4}" -f `
         $a.Name, $ip.IPAddress, $ip.PrefixLength, $gw, $dns)
}

# ---------------------------------------------------------------- 3
Head '3. INTERFACE METRICS (note: IPv4 and IPv6 are separate stacks)'
Dump (Get-NetIPInterface -ErrorAction SilentlyContinue |
      Where-Object { $_.ConnectionState -eq 'Connected' } |
      Sort-Object InterfaceAlias, AddressFamily |
      Select-Object InterfaceAlias, AddressFamily, InterfaceMetric, AutomaticMetric, ConnectionState)
Say '  Expected in manual priority mode: priority adapter InterfaceMetric = 25 (or configured),'
Say '  secondary = 9999, AutomaticMetric = Disabled on BOTH IPv4 and IPv6.'

# ---------------------------------------------------------------- 4
Head '4. IPv4 DEFAULT ROUTES (total = RouteMetric + InterfaceMetric)'
$rows = foreach ($r in @(Get-NetRoute -DestinationPrefix '0.0.0.0/0' -PolicyStore ActiveStore -ErrorAction SilentlyContinue)) {
    $ifm = (Get-NetIPInterface -InterfaceIndex $r.InterfaceIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).InterfaceMetric
    [PSCustomObject]@{
        Alias       = $r.InterfaceAlias
        NextHop     = $r.NextHop
        RouteMetric = $r.RouteMetric
        IfMetric    = $ifm
        TOTAL       = ([int]$r.RouteMetric + [int]$ifm)
        Protocol    = $r.Protocol
    }
}
Dump ($rows | Sort-Object TOTAL)
Say '  >>> Windows picks the row with the LOWEST TOTAL. If the top row is not'
Say '      the adapter selected in Netorious, check RouteMetric above.'

# ---------------------------------------------------------------- 5
Head '5. PERSISTENT ROUTES (can override interface metrics)'
$pers = @(Get-NetRoute -PolicyStore PersistentStore -ErrorAction SilentlyContinue)
if ($pers.Count) {
    Dump ($pers | Select-Object DestinationPrefix, NextHop, InterfaceAlias, RouteMetric)
    Say '  !!! Persistent routes exist. A persistent 0.0.0.0/0 route can pin'
    Say '      traffic to one adapter regardless of interface metrics.'
} else {
    Say '  No persistent routes found (normal).'
}

# ---------------------------------------------------------------- 6
Head '6. PRIMARY TEST: which interface Windows picks for new connections'
foreach ($dst in @('8.8.8.8', '1.1.1.1')) {
    $fr    = @(Find-NetRoute -RemoteIPAddress $dst -ErrorAction SilentlyContinue)
    $src   = ($fr | Where-Object { $_.IPAddress } | Select-Object -First 1).IPAddress
    $alias = ($fr | Select-Object -First 1).InterfaceAlias
    Say ("  -> {0,-9} routes via `"{1}`"   (source IP {2})" -f $dst, $alias, $src)
}
Say ''
Say '  >>> This is the routing verdict. If the chosen adapter appears here,'
Say '      routing has switched; existing apps may only need a connection restart.'

# ---------------------------------------------------------------- 7
Head '7. ARE BOTH ADAPTERS BEHIND THE SAME GATEWAY?'
$gws = @()
foreach ($a in $ups) {
    $g = (Get-NetIPConfiguration -InterfaceIndex $a.InterfaceIndex -ErrorAction SilentlyContinue).IPv4DefaultGateway.NextHop |
         Select-Object -First 1
    if ($g) { $gws += $g }
}
Say ("  Gateways: {0}" -f ($gws -join ', '))
if ($gws.Count -ge 2 -and (@($gws | Select-Object -Unique).Count -eq 1)) {
    Say '  !!! BOTH adapters share the SAME gateway (same router).'
    Say '      Public IP lookups will show the same external IP on both adapters.'
} elseif ($gws.Count -ge 2) {
    Say '  Gateways differ — switching should be reflected in your public IP.'
} else {
    Say '  Only one default gateway found — the other adapter has no internet route.'
}

# ---------------------------------------------------------------- 8
Head '8. ACTIVE ESTABLISHED CONNECTIONS'
$map = @{}
Get-NetIPAddress -ErrorAction SilentlyContinue | ForEach-Object {
    if ($_.IPAddress) { $map[$_.IPAddress] = $_.InterfaceAlias }
}
$conns = @(Get-NetTCPConnection -State Established -ErrorAction SilentlyContinue |
           Where-Object { $_.LocalAddress -notmatch '^(127\.|::1$|0\.0\.0\.0$|::$)' })
if ($conns.Count) {
    $conns | Group-Object LocalAddress | Sort-Object Count -Descending | ForEach-Object {
        $ali = $map[$_.Name]; if (-not $ali) { $ali = '?' }
        Say ("  {0,-16} [{1,-22}] connections: {2}" -f $_.Name, $ali, $_.Count)
    }
    Say ''
    Say '  Top processes by active connection count:'
    foreach ($g in @($conns | Group-Object OwningProcess | Sort-Object Count -Descending | Select-Object -First 10)) {
        $pid0  = [int]$g.Name
        $pname = (Get-Process -Id $pid0 -ErrorAction SilentlyContinue).ProcessName
        if (-not $pname) { $pname = "PID $pid0" }
        $addr  = ($g.Group | Select-Object -First 1).LocalAddress
        $ali   = $map[$addr]; if (-not $ali) { $ali = '?' }
        Say ("    {0,-22} [{1,-22}] connections: {2}" -f $pname, $ali, $g.Count)
    }
} else {
    Say '  No established external connections found.'
}

# ---------------------------------------------------------------- 9
Head '9. IPv6 DEFAULT ROUTES'
$r6 = @(Get-NetRoute -DestinationPrefix '::/0' -PolicyStore ActiveStore -ErrorAction SilentlyContinue)
if ($r6.Count) {
    Dump ($r6 | Select-Object InterfaceAlias, NextHop, RouteMetric)
    Say '  If IPv6 is active and its metrics differ from IPv4, dual-stack traffic'
    Say '  may prefer the other adapter over IPv6.'
} else {
    Say '  No IPv6 default routes found — all internet traffic uses IPv4.'
}

# ---------------------------------------------------------------- 10
Head '10. WI-FI: AUTO-DISABLE / ROAMING PROPERTIES'
$wifi = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object {
             $_.PhysicalMediaType -match '802\.11|Wireless' -or $_.InterfaceDescription -match 'Wi-?Fi' })
if ($wifi.Count) {
    foreach ($w in $wifi) {
        Say ("  {0}: Status = {1}" -f $w.Name, $w.Status)
        $props = @(Get-NetAdapterAdvancedProperty -Name $w.Name -ErrorAction SilentlyContinue |
                   Where-Object { $_.DisplayName -match 'Wireless|Switch|Roam|Power|Smart' })
        if ($props.Count) { Dump ($props | Select-Object DisplayName, DisplayValue) }
    }
} else {
    Say '  No Wi-Fi adapter found.'
}

# ---------------------------------------------------------------- save
$dir = if ($PSScriptRoot) { $PSScriptRoot } elseif ($PSCommandPath) { Split-Path -Parent $PSCommandPath } else { '.' }
$outFile = Join-Path $dir 'Diag-Net.txt'
try {
    ($L -join "`r`n") | Set-Content -Path $outFile -Encoding UTF8
    Say ''
    Say ("Report saved to: {0}" -f $outFile)
} catch {
    Say ''
    Say ("Failed to save report: {0}" -f $_.Exception.Message)
}
if (-not $NoPause) {
    Say ''
    [void](Read-Host 'Press Enter to exit')
}
