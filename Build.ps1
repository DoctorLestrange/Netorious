#Requires -Version 5.1
<#
  Build.ps1 - Compiles Netorious.exe directly from Netorious.cs using Windows' built-in .NET C# compiler (csc.exe).
  Usage: double-click Build.bat (or run: powershell -File Build.ps1).
  Administrator rights and external dependencies are NOT required.
#>

$ErrorActionPreference = 'Stop'
$dir      = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$src      = Join-Path $dir 'Netorious.cs'
$manifest = Join-Path $dir 'Netorious.manifest'
$exe      = Join-Path $dir 'Netorious.exe'
$ico      = Join-Path $dir 'Netorious Windows Icon.ico'

function Say($m, $c = 'Gray') { Write-Host $m -ForegroundColor $c }

Say '=== Building Netorious.exe ===' 'Cyan'

if (-not (Test-Path -LiteralPath $src))      { Say "Missing source file: $src" 'Red'; exit 1 }
if (-not (Test-Path -LiteralPath $manifest)) { Say "Missing manifest file: $manifest" 'Red'; exit 1 }

# 1. Locate built-in .NET Framework 4.x C# compiler
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = "$env:SystemRoot\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path -LiteralPath $csc)) {
    Say '[1/4] .NET Framework 4.x C# compiler (csc.exe) not found.' 'Red'
    exit 1
}
Say "[1/4] Compiler: $csc" 'Green'

# 2. Verify application icon exists
if (-not (Test-Path -LiteralPath $ico)) {
    Say "[2/4] Missing icon file: $ico" 'Red'
    exit 1
}
Say '[2/4] Netorious Windows Icon.ico found' 'Green'

# 3. Stop running instance so Netorious.exe is not locked
$run = Get-Process -Name 'Netorious' -ErrorAction SilentlyContinue
if ($run) {
    Say '[3/4] Stopping running Netorious.exe...' 'Yellow'
    try {
        $run | Stop-Process -Force -ErrorAction Stop
        Start-Sleep -Seconds 1
    } catch {
        Say '     Could not close running instance (elevated). Close Netorious via Tray -> Exit and retry.' 'Red'
        exit 1
    }
} else {
    Say '[3/4] No running instance found' 'Green'
}

# 4. Compile native WinForms executable
Say '[4/4] Compiling Netorious.exe...' 'Yellow'
$cscArgs = @(
    '/nologo',
    '/optimize+',
    '/platform:anycpu',
    '/target:winexe',
    "/out:`"$exe`"",
    "/win32icon:`"$ico`"",
    "/win32manifest:`"$manifest`"",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Management.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:Microsoft.CSharp.dll',
    "`"$src`""
)

$outText = & $csc @cscArgs 2>&1
if ($LASTEXITCODE -ne 0) {
    Say 'Compilation failed:' 'Red'
    $outText | ForEach-Object { Say "  $_" 'Red' }
    exit 1
}

if (Test-Path -LiteralPath $exe) {
    Say ''
    Say "DONE: Netorious.exe ($([math]::Round((Get-Item -LiteralPath $exe).Length / 1KB)) KB)" 'Green'
    Say 'Launch by double-clicking Netorious.exe' 'Cyan'
} else {
    Say 'Error: Netorious.exe was not created.' 'Red'
    exit 1
}
