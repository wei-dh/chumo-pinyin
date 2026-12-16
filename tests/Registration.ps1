$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw '只允许在 GitHub 托管的临时 Windows 测试机中运行注册检查。'
}
$root = Split-Path -Parent $PSScriptRoot
$script = Join-Path $root 'tools\Windows.ps1'
$id = '{042f8bc1-b3b2-4994-8f22-9ffba636c287}'
$key = "HKLM:\SOFTWARE\Classes\CLSID\$id\InprocServer32"
if (Test-Path -LiteralPath $key) { throw '已有初墨注册，本次测试不会覆盖。' }
. (Join-Path $root 'tools\Service.ps1')
& (Join-Path $root 'tools\Native.ps1') -PeerOnly
$base = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'ChumoPinyin'
$old = Join-Path $base '0.0.1'
$oldExe = Join-Path $old 'Chumo.exe'
if (Test-Path -LiteralPath $base) { throw '测试机已有初墨安装目录。' }
& (Join-Path $root 'tools\Run.ps1') -PrepareService $old
foreach ($bits in 32,64) {
    $system = if ($bits -eq 32) { 'SystemX86' } else { 'System' }
    $reg = Join-Path ([Environment]::GetFolderPath($system)) 'regsvr32.exe'
    $task = Start-Process -FilePath $reg -ArgumentList ('/s "{0}\Chumo{1}.dll"' -f $old,$bits) -WindowStyle Hidden -Wait -PassThru
    if ($task.ExitCode) { throw "旧版本注册失败 $bits" }
}
function Test-ChumoPeer([string]$ClientFolder) {
    foreach ($bits in 32,64) {
        & (Join-Path $root ".local\Peer$bits.exe") (Join-Path $ClientFolder "Chumo$bits.dll")
        if ($LASTEXITCODE) { throw "跨版本服务验证失败 $bits $ClientFolder $LASTEXITCODE" }
    }
}
try {
    Start-ChumoHost $oldExe
    & $script -Machine
    $folder = Split-Path -Parent ((Get-Item -LiteralPath $key).GetValue(''))
    $exe = Join-Path $folder 'Chumo.exe'
    if ((Get-ChumoPreviousHost $base) -ne $oldExe -or (Get-ChumoRunningHost) -ne $oldExe) {
        throw '旧服务登记不一致。'
    }
    Test-ChumoPeer $folder
    Stop-ChumoHost $exe
    Start-ChumoHost $exe
    $active = Get-ChumoRunningHost -TimeoutMs 10000
    if ($active -ne $exe) {
        $hosts = @(Get-Process -Name Chumo -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id) $($_.Path)" })
        throw "未切换到新版服务。预期 $exe，实际 [$active]。初墨进程 [$($hosts -join ', ')]"
    }
    Test-ChumoPeer $old
    foreach ($systemFolder in 'System', 'SystemX86') {
        $ps = Join-Path ([Environment]::GetFolderPath($systemFolder)) 'WindowsPowerShell\v1.0\powershell.exe'
        & $ps -NoProfile -Command "try { [void][Activator]::CreateInstance([Type]::GetTypeFromCLSID([Guid]'$id')) } catch { Write-Error `$_; exit 1 }"
        if ($LASTEXITCODE) { throw "COM 激活失败 $systemFolder" }
        Write-Host "COM activation OK $systemFolder"
    }
    Write-Host 'Installed host upgrade and both production registry views passed.'
} finally {
    Stop-ChumoHost $oldExe
    & $script -Machine -Remove
}
if (Test-Path -LiteralPath $key) { throw '组件没有正确注销。' }
