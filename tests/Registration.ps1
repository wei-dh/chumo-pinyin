$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw '只允许在 GitHub 托管的临时 Windows 测试机中运行注册检查。'
}
$root = Split-Path -Parent $PSScriptRoot
$script = Join-Path $root 'tools\Windows.ps1'
$id = '{042f8bc1-b3b2-4994-8f22-9ffba636c287}'
$key = "HKLM:\SOFTWARE\Classes\CLSID\$id\InprocServer32"
if (Test-Path -LiteralPath $key) { throw '已有初墨注册，本次测试不会覆盖。' }
try {
    & $script -Machine
    foreach ($systemFolder in 'System', 'SystemX86') {
        $ps = Join-Path ([Environment]::GetFolderPath($systemFolder)) 'WindowsPowerShell\v1.0\powershell.exe'
        & $ps -NoProfile -Command "try { [void][Activator]::CreateInstance([Type]::GetTypeFromCLSID([Guid]'$id')) } catch { Write-Error `$_; exit 1 }"
        if ($LASTEXITCODE) { throw "COM 激活失败 $systemFolder" }
        Write-Host "COM activation OK $systemFolder"
    }
} finally {
    & $script -Machine -Remove
}
if (Test-Path -LiteralPath $key) { throw '组件没有正确注销。' }
