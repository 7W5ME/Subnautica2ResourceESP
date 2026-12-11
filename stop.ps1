$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath
Set-Content -LiteralPath (Join-Path $root 'quit.request') -Value 'quit' -Encoding ascii
