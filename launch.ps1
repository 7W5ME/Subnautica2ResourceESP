$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" `
        -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"') -Verb RunAs
    return
}

Set-Location -LiteralPath $root
$request = Join-Path $root 'quit.request'
Set-Content -LiteralPath $request -Value 'restart' -Encoding ascii
for ($i = 0; $i -lt 30 -and (Test-Path -LiteralPath $request); $i++) { Start-Sleep -Milliseconds 100 }
if (Test-Path -LiteralPath $request) { Remove-Item -LiteralPath $request }

$exe = Join-Path $root 'ResourceESP.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'ResourceESP.exe not found. Run build.ps1 first.' }

& "$env:SystemRoot\System32\icacls.exe" $exe /setintegritylevel H | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Failed to set the application integrity label. Run from an administrator PowerShell.' }

Start-Process -FilePath $exe -WorkingDirectory $root -Verb RunAs
