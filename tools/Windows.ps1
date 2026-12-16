param([switch]$Remove, [switch]$Machine)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Files.ps1')
$version = [IO.File]::ReadAllText((Join-Path $ProjectRoot 'VERSION')).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw '版本号无效。' }
if ([Environment]::Is64BitOperatingSystem -and ![Environment]::Is64BitProcess) {
    throw '请使用 64 位 Windows PowerShell 运行。'
}
$programs = [Environment]::GetFolderPath('ProgramFiles')
$base = Join-Path $programs 'ChumoPinyin'
$folder = Join-Path $base $version
$exe = Join-Path $folder 'Chumo.exe'
$item = Join-Path ([Environment]::GetFolderPath('Programs')) '初墨拼音.lnk'
$system = [Environment]::GetFolderPath('System')
$components = @{}
if ([Environment]::Is64BitOperatingSystem) {
    $components['32'] = Join-Path ([Environment]::GetFolderPath('SystemX86')) 'regsvr32.exe'
    $components['64'] = Join-Path $system 'regsvr32.exe'
} else {
    $components['32'] = Join-Path $system 'regsvr32.exe'
}
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

function Register-ChumoComponent([string]$Bits, [bool]$Disable) {
    $dll = Join-Path $folder "Chumo$Bits.dll"
    $arguments = if ($Disable) { '/s /u "{0}"' -f $dll } else { '/s "{0}"' -f $dll }
    $task = Start-Process -FilePath $components[$Bits] -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($task.ExitCode) { throw "初墨 $Bits 位组件注册操作失败，退出码 $($task.ExitCode)。" }
}

function Invoke-ChumoMachineAction {
    if (!$admin) { throw '安装到 Program Files 和注册输入服务需要 Windows 管理员权限。' }
    foreach ($path in $base,$folder) {
        if ((Test-Path -LiteralPath $path) -and
            ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "安装路径为链接，已停止 $path"
        }
    }
    $key = 'HKLM:\SOFTWARE\Classes\CLSID\{042f8bc1-b3b2-4994-8f22-9ffba636c287}\InprocServer32'
    $current = if (Test-Path -LiteralPath $key) { (Get-Item -LiteralPath $key).GetValue('') }
    if ($Remove) {
        if ($current -and (Split-Path -Parent $current) -ne $folder) {
            throw '请使用当前安装版本的卸载脚本。'
        }
        foreach ($bits in $components.Keys) {
            if (Test-Path -LiteralPath (Join-Path $folder "Chumo$bits.dll") -PathType Leaf) {
                Register-ChumoComponent $bits $true
            }
        }
        # Only remove known files. Never recursively erase an installation tree.
        $manifest = Join-Path $folder 'files.txt'
        if (Test-Path -LiteralPath $manifest -PathType Leaf) {
            $remaining = $false
            foreach ($name in [IO.File]::ReadAllLines($manifest)) {
                if ($name -notmatch '^(Chumo(32|64)\.dll|Chumo\.exe|rime\.dll|(data|src)\\[\w.\\-]+)$' -or
                    $name.Contains('..')) { continue }
                $path = Join-Path $folder $name
                if (Test-Path -LiteralPath $path -PathType Leaf) {
                    try { [IO.File]::Delete($path) } catch { $remaining = $true }
                }
            }
            if ($remaining) { Write-Warning '仍有文件被占用，重启后可以再次运行卸载脚本。' }
            else { [IO.File]::Delete($manifest) }
        }
        return
    }
    & (Join-Path $PSScriptRoot 'Run.ps1') -PrepareService $folder
    $names = @(Get-ChildItem -LiteralPath $folder -Recurse -File | ForEach-Object {
        $_.FullName.Substring($folder.Length + 1)
    } | Where-Object { $_ -ne 'files.txt' })
    [IO.File]::WriteAllLines((Join-Path $folder 'files.txt'), [string[]]$names, $Utf8)
    try {
        foreach ($bits in $components.Keys) { Register-ChumoComponent $bits $false }
    } catch {
        if (!$current) {
            foreach ($bits in $components.Keys) {
                try { Register-ChumoComponent $bits $true } catch { Write-Warning $_ }
            }
        }
        throw
    }
}

if ($Machine) { Invoke-ChumoMachineAction; return }
if (!$Remove) {
    if (!(Test-Path -LiteralPath (Join-Path $ProjectRoot 'build\Chumo64.dll'))) {
        throw '请下载完整的初墨拼音 ZIP，或从源码运行 tools\Native.ps1 构建组件。'
    }
    if (!(Test-Path -LiteralPath (Join-Path $ProjectRoot '.local\weasel\rime.dll'))) { $null = Find-Weasel }
    Write-Host "即将安装初墨拼音 $version，保留其他输入法和当前默认选择。"
}
function Stop-ChumoHost {
    $stop = Start-Process -FilePath $exe -ArgumentList '--stop' -WindowStyle Hidden -Wait -PassThru
    if ($stop.ExitCode) { throw '初墨后台服务尚未退出。请重新登录 Windows，再运行本脚本。' }
}
if ($Remove -and (Test-Path -LiteralPath $exe -PathType Leaf)) { Stop-ChumoHost }
if ($admin) { Invoke-ChumoMachineAction }
else {
    $arguments = '-NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "{0}" -Machine' -f $PSCommandPath
    if ($Remove) { $arguments += ' -Remove' }
    $adminTask = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -Verb RunAs -WindowStyle Hidden -ArgumentList $arguments -PassThru -Wait
    if ($adminTask.ExitCode) { throw '系统注册操作失败。请确认小狼毫版本为 0.17.4，并在关闭正在使用初墨的程序后重试。' }
}

# Update only the calling user's Chinese input list, outside the elevated step.
Add-Type -TypeDefinition @'
using System.Runtime.InteropServices;
public static class ChumoUserProfile {
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("input.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    public static extern bool InstallLayoutOrTip(string profile, uint flags);
}
'@
$tip = '0x0804:{042F8BC1-B3B2-4994-8F22-9FFBA636C287}{C1682561-EE85-40E7-BFEA-33DD9331193B}'
if ($Remove) {
    $null = [ChumoUserProfile]::InstallLayoutOrTip($tip, 1)
    if (Test-Path -LiteralPath $item) {
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut($item)
        if ($link.TargetPath -eq $exe) { [IO.File]::Delete($item) }
    }
    Write-Host '已移除初墨输入服务。保留本机个人词库与偏好。'
    return
}
if (![ChumoUserProfile]::InstallLayoutOrTip($tip, 0)) {
    Write-Warning '请到 Windows 设置的「中文（简体，中国）」语言选项中添加「初墨拼音」键盘。'
}
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($item)
$link.TargetPath = $exe
$link.Arguments = '--service'
$link.WorkingDirectory = $folder
$link.Save()
# Use the newly installed binary to signal the old service for this user only.
Stop-ChumoHost
$service = Start-Process -FilePath $exe -WorkingDirectory $folder -ArgumentList '--service' -WindowStyle Hidden -PassThru
if ($service.WaitForExit(1000) -and $service.ExitCode) { throw '输入服务启动失败。' }
Write-Host '请等词库初始化后按 Win + 空格选择「初墨拼音」。下次登录后从开始菜单打开「初墨拼音」。'
