# Builds DeskNotes with the C# compiler that ships with Windows. No installs needed.
#   dist\DeskNotes.exe        the app (runs from anywhere, portable)
#   dist\DeskNotes-Setup.exe  the installer to share with others (contains the app)
$ErrorActionPreference = 'Stop'
$here   = $PSScriptRoot
$csc    = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src    = Join-Path $here 'src'
$dist   = Join-Path $here 'dist'
$ico    = Join-Path $src 'app.ico'
$app    = Join-Path $dist 'DeskNotes.exe'
$setup  = Join-Path $dist 'DeskNotes-Setup.exe'
$common = Join-Path $src 'Common.cs'
$refs   = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
            '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll')

New-Item -ItemType Directory -Force $dist | Out-Null

function Invoke-Csc([string]$out, [string[]]$files, [string[]]$extra) {
    # A running copy locks its .exe, but Windows allows renaming it: move it aside and build a fresh one.
    if (Test-Path $out) {
        try { [IO.File]::Open($out, 'Open', 'ReadWrite', 'None').Dispose() }
        catch {
            $old = "$out.old"
            Remove-Item $old -ErrorAction SilentlyContinue
            if (-not (Test-Path $old)) { Rename-Item $out (Split-Path $old -Leaf) }
        }
    }
    # Retry a few times: antivirus may briefly lock a freshly written .exe.
    for ($try = 1; $try -le 5; $try++) {
        & $csc /nologo /target:winexe /optimize+ "/out:$out" @refs @extra @files
        if ($LASTEXITCODE -eq 0) { return }
        Start-Sleep -Seconds 2
    }
    throw "Could not build $out. If DeskNotes is running from the dist folder, exit it from the tray and try again."
}

$appFiles = @((Join-Path $src 'DeskNotes.cs'), (Join-Path $src 'Reminders.cs'), $common)

if (-not (Test-Path $ico)) {
    # First build: compile once, let the app draw its own icon, then compile again with it.
    Invoke-Csc $app $appFiles @()
    Start-Process -FilePath $app -ArgumentList '--write-icon', "`"$ico`"" -Wait
}

Invoke-Csc $app $appFiles @("/win32icon:$ico")
Invoke-Csc $setup @((Join-Path $src 'Setup.cs'), $common) @("/win32icon:$ico", "/resource:$app,DeskNotes.exe")

Write-Host "Built:"
Get-Item $app, $setup | ForEach-Object { Write-Host ("  {0}  ({1:N0} KB)" -f $_.FullName, ($_.Length / 1KB)) }
