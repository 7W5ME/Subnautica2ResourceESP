$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath
Set-Location -LiteralPath $root

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }

$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw 'No C# sources found under src\' }

$out = Join-Path $root 'ResourceESP.exe'
$manifest = Join-Path $root 'app.manifest'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/win32manifest:$manifest" "/out:$out" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll @sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    & "$env:SystemRoot\System32\icacls.exe" $out /setintegritylevel H | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Warning 'Compiled, but failed to set the high integrity label. launch.ps1 will retry it.' }
} else {
    Write-Warning 'Compiled without administrator rights; launch.ps1 will set the high integrity label when it elevates.'
}

Write-Output "BUILD_OK $out"
