# Build a portable archive from an explicit file list, never the full build directory.
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    & .\Build.ps1
    $null = New-Item -ItemType Directory -Path 'dist' -Force
    $archive = 'QingTodo-Windows.zip'
    $path = Join-Path 'dist' $archive
    Compress-Archive -LiteralPath 'build\QingTodo.exe','LICENSE' -DestinationPath $path -Force
    $digest = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath 'dist\SHA256SUMS.txt' -Value "$digest  $archive" -Encoding ASCII
    Get-Item -LiteralPath $path,'dist\SHA256SUMS.txt' | Select-Object FullName, Length
}
finally { Pop-Location }
