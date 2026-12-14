param(
    [ValidatePattern('^v[0-9]+\.[0-9]+(?:\.[0-9]+)?$')][string]$Version = 'v2.8.1',
    [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SourceCommit
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath
$required = @('ResourceESP.exe', '启动物资ESP.cmd', 'launch.ps1', 'stop.ps1', 'README.md', 'LICENSE',
    'data\README.md', 'data\pois.json', 'data\regions.json', 'data\sn2map-user-config.example.json',
    'docs\USAGE.zh-CN.md', 'docs\screenshot-menu.png', 'docs\screenshot-map.png',
    'docs\screenshot-map-filtered.png', 'docs\screenshot-memory.png',
    'docs\screenshot-attributes.png', 'docs\screenshot-inventory-60.png')
foreach ($name in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf)) { throw "Missing package file: $name" }
}
$dist = Join-Path $root 'dist'
$release = Join-Path $dist ($Version + '-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $release 'Subnautica2ResourceESP'
$validation = Join-Path $release 'validation'
New-Item -ItemType Directory -Path $payload, $validation -Force | Out-Null
foreach ($name in $required) {
    $destination = Join-Path $payload $name
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination $destination
}
# Run against a clean copy; never include a user's settings or generated test state.
Copy-Item -LiteralPath (Join-Path $payload 'ResourceESP.exe') -Destination (Join-Path $validation 'ResourceESP.exe')
Copy-Item -LiteralPath (Join-Path $payload 'data') -Destination (Join-Path $validation 'data') -Recurse
$tests = @()
foreach ($mode in @('--self-test', '--economy-ui-test', '--visual-ui-test', '--movement-ui-test', '--longarm-ui-test', '--autopickup-ui-test', '--memory-ui-test')) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $validation 'ResourceESP.exe'
    $info.WorkingDirectory = $validation
    $info.Arguments = $mode
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $process = [System.Diagnostics.Process]::Start($info)
    try {
        if (-not $process.WaitForExit(30000)) { throw "Package test timed out: $mode (PID $($process.Id))" }
        if ($process.ExitCode -ne 0) { throw "Package test failed: $mode (exit $($process.ExitCode)); inspect $validation" }
        $tests += [ordered]@{ command = $mode; exit_code = $process.ExitCode }
    } finally { $process.Dispose() }
}
$exeHash = (Get-FileHash -LiteralPath (Join-Path $payload 'ResourceESP.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
$files = @($required | ForEach-Object {
    [ordered]@{ path = $_.Replace('\', '/'); sha256 = (Get-FileHash -LiteralPath (Join-Path $payload $_) -Algorithm SHA256).Hash.ToLowerInvariant() }
})
$manifest = [ordered]@{
    version = $Version; source_commit = $SourceCommit.ToLowerInvariant(); platform = 'windows-x64'
    created_utc = [DateTime]::UtcNow.ToString('o'); executable_sha256 = $exeHash
    tests = $tests; files = $files
}
$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $payload 'BUILD-MANIFEST.json'), ($manifest | ConvertTo-Json -Depth 8), $utf8)
$archiveName = 'Subnautica2ResourceESP-' + $Version + '-win-x64.zip'
$archive = Join-Path $release $archiveName
Compress-Archive -LiteralPath $payload -DestinationPath $archive -CompressionLevel Optimal
# Inspect every entry and prove runtime settings/logs were not shipped.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entries = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
    foreach ($name in ($required + 'BUILD-MANIFEST.json')) {
        if ($entries -notcontains ('Subnautica2ResourceESP/' + $name.Replace('\', '/'))) { throw "ZIP entry missing: $name" }
    }
    if ($entries | Where-Object { $_ -match '(^|/)(settings\.json|status\.json|ResourceESP\.log|error\.txt|evidence|icons)(/|$)' }) { throw 'Unexpected runtime state in ZIP' }
} finally { $zip.Dispose() }
Copy-Item -LiteralPath (Join-Path $payload 'ResourceESP.exe') -Destination (Join-Path $release 'ResourceESP.exe')
$archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $release 'SHA256SUMS.txt'), "$archiveHash  $archiveName`n$exeHash  ResourceESP.exe`n", $utf8)
[IO.File]::WriteAllText((Join-Path $release 'release-manifest.json'), ($manifest | ConvertTo-Json -Depth 8), $utf8)
Write-Output "PACKAGE_OK $archive"
Write-Output "PACKAGE_DIR $release"
Write-Output "EXE_SHA256 $exeHash"
Write-Output "ZIP_SHA256 $archiveHash"
