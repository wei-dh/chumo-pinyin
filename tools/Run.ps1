param([switch]$Preview, [string]$WeaselDir, [switch]$CheckWindow)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Files.ps1')

if (!$WeaselDir) {
    $WeaselDir = Join-Path $ProjectRoot '.local\weasel'
    if (!(Test-Path -LiteralPath (Join-Path $WeaselDir 'rime.dll'))) { $WeaselDir = Find-Weasel }
}
$WeaselDir = (Resolve-Path -LiteralPath $WeaselDir).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '请启用 Windows 的 .NET Framework 4.x。' }

if ($Preview -or $CheckWindow) {
    $version = (Get-Content -LiteralPath (Join-Path $ProjectRoot 'VERSION') -Raw).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION 版本号格式错误。' }
    $runName = "preview-$version"
    $entry = 'tools\Preview.cs'
    $target = '/target:winexe'
    if ($CheckWindow) {
        $runName = 'window-' + [guid]::NewGuid().ToString('N')
        $target = '/target:exe'
    }
} else {
    $runName = 'test-' + [guid]::NewGuid().ToString('N')
    $entry = 'tests\Smoke.cs'
    $target = '/target:exe'
}
$runDir = Join-Path $ProjectRoot ".local\$runName"
$userDir = Join-Path $runDir 'profile'
$shared = Join-Path $WeaselDir 'data'
$exe = Join-Path $runDir 'Chumo.exe'
Copy-ChumoFiles $userDir
if ($Preview -and !$CheckWindow) {
    # 各版引擎缓存互相隔离，私人短语沿用最初的试打目录，避免覆盖旧版本。
    $sourceDir = Join-Path $ProjectRoot '.local\preview\profile'
    $sourceFile = Join-Path $sourceDir 'chumo_private.txt'
    $trialFile = Join-Path $userDir 'chumo_private.txt'
    if (Test-Path -LiteralPath $sourceFile -PathType Leaf) {
        [IO.File]::Copy($sourceFile, $trialFile, $true)
    } else {
        [IO.Directory]::CreateDirectory($sourceDir) | Out-Null
        [IO.File]::Copy($trialFile, $sourceFile)
    }
}
[IO.File]::WriteAllLines((Join-Path $userDir 'default.custom.yaml'), [string[]]@(
    'patch:', '  schema_list:', '    - schema: chumo_pinyin'
), $Utf8)
if ($Preview -or $CheckWindow) {
    [IO.File]::WriteAllLines((Join-Path $userDir 'chumo_pinyin.custom.yaml'), [string[]]@(
        'patch:', '  translator/enable_user_dict: false', '  menu/page_size: 5'
    ), $Utf8)
} else {
    [IO.File]::WriteAllLines((Join-Path $userDir 'chumo_pinyin.custom.yaml'), [string[]]@(
        'patch:', '  "chumo_next/版本管理": "自定联想"'
    ), $Utf8)
    [IO.File]::WriteAllText((Join-Path $userDir 'chumo_private.txt'), "初墨私有测试`tvcs`t100`n", $Utf8)
}

# 小狼毫 0.17.4 的 rime.dll 是 32 位，哪怕系统是 64 位也要编译为 x86。
Copy-Item -LiteralPath (Join-Path $WeaselDir 'rime.dll') -Destination $runDir -Force
$sources = @((Join-Path $PSScriptRoot 'Engine.cs'), (Join-Path $ProjectRoot $entry))
if ($Preview -or $CheckWindow) {
    $framework = Split-Path -Parent $compiler
    $sources += (Join-Path $PSScriptRoot 'DesktopGlass.cs')
    $sources += '/resource:' + (Join-Path $PSScriptRoot 'Bar.xaml') + ',Bar.xaml'
    foreach ($dll in 'WPF\PresentationFramework', 'WPF\PresentationCore', 'WPF\WindowsBase', 'System.Xaml') {
        $sources += '/reference:' + (Join-Path $framework "$dll.dll")
    }
    if ($CheckWindow) {
        $sources += '/define:VERIFY', (Join-Path $ProjectRoot 'tests\Window.cs')
    }
}
& $compiler /nologo /codepage:65001 /platform:x86 $target "/out:$exe" @sources
if ($LASTEXITCODE) { throw '编译失败。' }
if ($CheckWindow) {
    $image = Join-Path $runDir 'preview.png'
    & $exe $shared $userDir $image
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $image)) { throw '试打窗口验证失败。' }
    Write-Host "试打窗口验证通过 $image"
} elseif ($Preview) {
    Write-Host '正在启动初墨试打，首次构建词库需要几秒钟。'
    $app = Start-Process -FilePath $exe -ArgumentList ('"{0}" "{1}"' -f $shared, $userDir) -PassThru -Wait
    if ($app.ExitCode) { throw '试打窗口启动失败。' }
} else {
    & $exe $shared $userDir
    if ($LASTEXITCODE) { throw '引擎测试失败。' }
}
