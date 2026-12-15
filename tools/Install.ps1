param([string]$DataDir)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Files.ps1')

# 指定目录时仅复制文件，供自定义安装路径与自动测试使用。
if ($DataDir) {
    Copy-ChumoFiles ([IO.Path]::GetFullPath($DataDir))
    return
}

$homeDir = Find-Weasel
$settings = Get-ItemProperty -LiteralPath 'HKCU:\Software\Rime\Weasel' -ErrorAction SilentlyContinue
$profilePath = $settings.RimeUserDir
if (!$profilePath) { $profilePath = Join-Path $env:APPDATA 'Rime' }
$profilePath = [Environment]::ExpandEnvironmentVariables($profilePath)
if (!(Test-Path -LiteralPath (Join-Path $homeDir 'data\luna_pinyin_simp.schema.yaml'))) {
    throw '小狼毫缺少朙月拼音·简化字，请使用包含默认词库的小狼毫安装包。'
}
Copy-ChumoFiles $profilePath
$version = [IO.File]::ReadAllText((Join-Path $ProjectRoot 'VERSION')).Trim()
if ($version -match '^\d+\.\d+\.\d+$') {
    Install-ChumoAppearance $profilePath (Join-Path $ProjectRoot ".local\preview-$version\profile\appearance.txt")
}
Write-Host "初墨方案已复制到 $profilePath"
Write-Host '请在小狼毫设置中勾选「初墨拼音」，保留你常用的其他方案，确认并等待部署。'
Write-Host '在记事本中切换到小狼毫，按 F4 选择「初墨拼音」。'
$deployer = Join-Path $homeDir 'WeaselDeployer.exe'
$setup = Start-Process -FilePath $deployer -PassThru -Wait
if ($setup.ExitCode -ne 0) { throw '小狼毫设置未完成，请从开始菜单打开小狼毫设置。' }
Write-Host '若更新后未生效，请在小狼毫托盘菜单中点「重新部署」。'
