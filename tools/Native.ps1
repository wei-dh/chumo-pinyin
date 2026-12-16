param([string]$TestDirectory, [switch]$Fetch, [switch]$PeerOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sdk = 'llvm-mingw-20250910-ucrt-x86_64'
$local = Join-Path $root '.local'
$bin = Join-Path $local "$sdk\bin"
if ($Fetch) {
    [IO.Directory]::CreateDirectory($local) | Out-Null
    $zip = Join-Path $local "$sdk.zip"
    $sha = 'bd88084d7a3b95906fa295453399015a1fdd7b90a38baa8f78244bd234303737'
    if (!(Test-Path -LiteralPath $zip)) {
        Invoke-WebRequest -Uri "https://github.com/mstorsjo/llvm-mingw/releases/download/20250910/$sdk.zip" -OutFile $zip -UseBasicParsing
    }
    if ((Get-FileHash -LiteralPath $zip).Hash -ne $sha) { throw 'LLVM-MinGW SHA-256 mismatch' }
    if (Get-Command 7z.exe -ErrorAction SilentlyContinue) {
        & 7z.exe x -y "-o$local" $zip
        if ($LASTEXITCODE) { throw 'LLVM-MinGW extraction failed' }
    } else {
        Expand-Archive -LiteralPath $zip -DestinationPath $local -Force
    }
}
$output = Join-Path $root 'build'
if ($TestDirectory) { $output = $TestDirectory }
[IO.Directory]::CreateDirectory($output) | Out-Null
$flags = @('-std=c++17', '-O2', '-Wall', '-DUNICODE', '-D_UNICODE', '-D_WIN32_WINNT=0x0601',
    '-static', '-Wl,--no-insert-timestamp')
$libs = @('-lole32', '-loleaut32', '-luuid', '-luser32', '-ladvapi32')
if ($TestDirectory) { $flags += '-DCHUMO_TEST' }
foreach ($bits in 32, 64) {
    $target = if ($bits -eq 32) { 'i686' } else { 'x86_64' }
    $cc = Join-Path $bin "$target-w64-mingw32-clang++.exe"
    if (!(Test-Path -LiteralPath $cc)) { throw '请先运行 tools\Native.ps1 -Fetch 获取编译器，或使用预编译发布包。' }
    if ($PeerOnly) {
        & $cc @flags -municode (Join-Path $root 'tests\Peer.cpp') -o (Join-Path $local "Peer$bits.exe") @libs
        if ($LASTEXITCODE) { throw "编译 $bits 位服务验证工具失败" }
        continue
    }
    $dll = Join-Path $output "Chumo$bits.dll"
    & $cc @flags -shared (Join-Path $root 'native\Chumo.cpp') (Join-Path $root 'native\Chumo.def') '-Wl,--kill-at' -o $dll @libs
    if ($LASTEXITCODE) { throw "编译 $dll 失败" }
    if ($TestDirectory) {
        & $cc @flags (Join-Path $root 'tests\TextStore.cpp') -o (Join-Path $output "Test$bits.exe") @libs
        if ($LASTEXITCODE) { throw '编译 TSF 测试失败' }
    }
    Write-Host "Built $dll"
}
