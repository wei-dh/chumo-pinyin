param([switch]$Preview, [string]$WeaselDir, [switch]$CheckWindow,
    [string]$PrepareService, [switch]$TestTsf)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Files.ps1')

if (!$WeaselDir) {
    $WeaselDir = Join-Path $ProjectRoot '.local\weasel'
    if (!(Test-Path -LiteralPath (Join-Path $WeaselDir 'rime.dll'))) { $WeaselDir = Find-Weasel }
}
$WeaselDir = (Resolve-Path -LiteralPath $WeaselDir).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '请启用 Windows 的 .NET Framework 4.x。' }

if ($TestTsf) { $CheckWindow = $true }
if ($Preview -or $CheckWindow -or $PrepareService) {
    $version = (Get-Content -LiteralPath (Join-Path $ProjectRoot 'VERSION') -Raw).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION 版本号格式错误。' }
    $runName = "editor-$version"
    $entry = 'tools\Preview.cs'
    $target = '/target:winexe'
    if ($CheckWindow) {
        $runName = 'window-' + [guid]::NewGuid().ToString('N')
        $target = '/target:exe'
    }
    if ($PrepareService) { $runName = 'service-' + [guid]::NewGuid().ToString('N') }
} else {
    $runName = 'test-' + [guid]::NewGuid().ToString('N')
    $entry = 'tests\Smoke.cs'
    $target = '/target:exe'
}
$runDir = Join-Path $ProjectRoot ".local\$runName"
if ($TestTsf) {
    $next = Join-Path $runDir '2.0.0'
    $runDir = Join-Path $runDir '1.0.0'
}
$userDir = Join-Path $runDir 'profile'
$shared = Join-Path $WeaselDir 'data'
$exe = Join-Path $runDir 'Chumo.exe'
if ($Preview -and (Get-Process -Name Chumo -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })) {
    Write-Host '初墨试打窗口已打开，在任务栏中切换到它即可。'
    return
}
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
if ($Preview -or $CheckWindow -or $PrepareService) {
    [IO.File]::WriteAllLines((Join-Path $userDir 'chumo_pinyin.custom.yaml'), [string[]]@(
        'patch:', '  translator/enable_user_dict: false', '  menu/page_size: 5'
    ), $Utf8)
    if ($CheckWindow) {
        # Deterministic multi-page fixture, never copied to the user profile.
        [IO.File]::WriteAllLines((Join-Path $userDir 'chumo_private.txt'), [string[]]@(
            "明天上午我们一起去图书馆学习吧`tvcs`t500",
            "明天上午我们一起去图书馆看书吧`tvcs`t400",
            "明天上午我们一起去图书馆复习吧`tvcs`t300",
            "明天上午我们一起去图书馆借书吧`tvcs`t200",
            "明天上午我们一起去图书馆自习吧`tvcs`t100",
            "明天上午我们一起去图书馆学习吧，中午在学校附近吃饭，下午再去公园散步看日落。`tvcc`t100"
        ), $Utf8)
    }
} else {
    [IO.File]::WriteAllLines((Join-Path $userDir 'chumo_pinyin.custom.yaml'), [string[]]@(
        'patch:', '  "chumo_next/版本管理": "自定联想"'
    ), $Utf8)
    [IO.File]::WriteAllText((Join-Path $userDir 'chumo_private.txt'), "初墨私有测试`tvcs`t100`n", $Utf8)
}

# 小狼毫 0.17.4 的 rime.dll 是 32 位，哪怕系统是 64 位也要编译为 x86。
Copy-Item -LiteralPath (Join-Path $WeaselDir 'rime.dll') -Destination $runDir -Force
$sources = @((Join-Path $PSScriptRoot 'Engine.cs'), (Join-Path $ProjectRoot $entry))
if ($Preview -or $CheckWindow -or $PrepareService) {
    $framework = Split-Path -Parent $compiler
    foreach ($file in 'DesktopGlass.cs', 'Editor.cs', 'Host.cs', 'Clips.cs', 'ClipboardPanel.cs', 'Learning.cs', 'LexiconWindow.cs') { $sources += (Join-Path $PSScriptRoot $file) }
    $sources += '/reference:System.Security.dll'
    foreach ($file in 'Bar.xaml', 'Editor.xaml', 'Lexicon.xaml') { $sources += '/resource:' + (Join-Path $PSScriptRoot $file) + ',' + $file }
    foreach ($dll in 'WPF\PresentationFramework', 'WPF\PresentationCore', 'WPF\WindowsBase', 'System.Xaml',
        'System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime') {
        $sources += '/reference:' + (Join-Path $framework "$dll.dll")
    }
    foreach ($part in 'Foundation','Data','ApplicationModel','Storage','System','Globalization') {
        $sources += '/reference:' + (Join-Path $env:WINDIR "System32\WinMetadata\Windows.$part.winmd")
    }
    if ($CheckWindow) {
        $sources += '/define:VERIFY', (Join-Path $ProjectRoot 'tests\Window.cs')
    }
}
& $compiler /nologo /codepage:65001 /platform:x86 $target "/out:$exe" @sources
if ($LASTEXITCODE) { throw '编译失败。' }
if ($PrepareService) {
    $hash = Get-ChumoHash (Join-Path $runDir 'rime.dll')
    if ($hash -ne 'CD3CCDB56CB5DD1B8483F501130D17A1631936D29BB006426D579B383256489C') {
        throw '引擎文件与小狼毫 0.17.4 不符，未安装。'
    }
    [IO.Directory]::CreateDirectory($PrepareService) | Out-Null
    foreach ($item in 'Chumo.exe', 'rime.dll') {
        [IO.File]::Copy((Join-Path $runDir $item), (Join-Path $PrepareService $item), $true)
    }
    foreach ($item in 'Chumo32.dll', 'Chumo64.dll') {
        $from = Join-Path $ProjectRoot "build\$item"
        $to = Join-Path $PrepareService $item
        # Retrying a staged update can encounter this DLL already in use.
        if ((Test-Path -LiteralPath $to -PathType Leaf) -and (Get-ChumoHash $from) -eq (Get-ChumoHash $to)) { continue }
        [IO.File]::Copy($from, $to, $true)
    }
    foreach ($item in $Payload) {
        $dest = Join-Path $PrepareService "src\$item"
        [IO.Directory]::CreateDirectory((Split-Path -Parent $dest)) | Out-Null
        [IO.File]::Copy((Join-Path $ProjectRoot "src\$item"), $dest, $true)
    }
    foreach ($file in Get-ChildItem -LiteralPath $shared -Recurse -File) {
        if ($file.Extension -notin '.txt','.yaml','.ocd2','.json','.png') { continue }
        $dest = Join-Path (Join-Path $PrepareService 'data') $file.FullName.Substring($shared.Length + 1)
        [IO.Directory]::CreateDirectory((Split-Path -Parent $dest)) | Out-Null
        [IO.File]::Copy($file.FullName, $dest, $true)
    }
    Write-Host "已准备初墨输入服务 $PrepareService"
} elseif ($CheckWindow) {
    $image = Join-Path $runDir 'preview.png'
    & $exe $shared $userDir $image
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $image)) { throw '试打窗口验证失败。' }
    Write-Host "试打窗口验证通过 $image"
    if ($TestTsf) {
        & (Join-Path $PSScriptRoot 'Native.ps1') -TestDirectory $runDir
        $nextProfile = Join-Path $next 'profile'
        Copy-ChumoFiles $nextProfile
        foreach ($file in 'Chumo.exe','rime.dll','Chumo32.dll','Chumo64.dll','Test32.exe') {
            Copy-Item -LiteralPath (Join-Path $runDir $file) -Destination $next
        }
        foreach ($file in 'default.custom.yaml','chumo_pinyin.custom.yaml') {
            Copy-Item -LiteralPath (Join-Path $userDir $file) -Destination $nextProfile
        }
        [IO.File]::WriteAllText((Join-Path $nextProfile 'chumo_private.txt'), "升级成功`tvcs`t100`n", $Utf8)
        function Start-ChumoFixture([string]$Directory) {
            Start-Process -FilePath (Join-Path $Directory 'Chumo.exe') -WorkingDirectory $Directory -WindowStyle Hidden -PassThru -ArgumentList (
                '"{0}" "{1}\profile" --bridge-test' -f $shared, $Directory)
        }
        foreach ($bits in 32,64) {
            if ($bits -eq 64 -and ![Environment]::Is64BitOperatingSystem) { continue }
            $hostApp = Start-ChumoFixture $runDir
            try {
                $log = Join-Path $runDir "test$bits.log"
                $client = Start-Process -FilePath (Join-Path $runDir "Test$bits.exe") -WorkingDirectory $runDir -WindowStyle Hidden -PassThru -RedirectStandardError $log -ArgumentList "upgrade $($hostApp.Id)"
                # Windows PowerShell can lose ExitCode for a redirected process
                # if the handle is first requested after that process has exited.
                $null = $client.Handle
                while (!$client.HasExited -and !$hostApp.WaitForExit(100)) { }
                if (!$hostApp.HasExited -or $hostApp.ExitCode) {
                    if ($client.HasExited) { $client.WaitForExit() }
                    throw "TSF $bits 位升级前测试失败，退出码 $($client.ExitCode) $([IO.File]::ReadAllText($log))"
                }
                $hostApp = Start-ChumoFixture $next
                if (!$client.WaitForExit(60000)) { throw "TSF $bits 位升级后测试超时" }
                $client.WaitForExit()
                if ($client.ExitCode -ne 0) {
                    throw "TSF $bits 位升级后测试失败，退出码 $($client.ExitCode) $([IO.File]::ReadAllText($log))"
                }
                if (!$hostApp.WaitForExit(10000) -or $hostApp.ExitCode) {
                    throw "测试服务未正常退出 $($hostApp.ExitCode) $([IO.File]::ReadAllText($log))"
                }
                foreach ($view in 'spelling', 'preview', 'next', 'panel', 'long', 'sentence', 'clipboard', 'split') {
                    $actual = Join-Path $runDir "tsf-$view.png"
                    $expected = Join-Path $runDir "$view.png"
                    if ((Get-ChumoHash $actual) -ne (Get-ChumoHash $expected)) {
                        throw "TSF $bits 位候选窗与试打渲染不同 $view"
                    }
                    [IO.File]::Move($actual, (Join-Path $runDir "tsf$bits-$view.png"))
                }
                Write-Host "TSF $bits 位八种画面与试打一致。拆词粘贴、跨版本全拼、纠错与联想翻页通过。"
            } finally {
                if (!$hostApp.HasExited) {
                    $close = Join-Path (Split-Path -Parent $hostApp.Path) 'Test32.exe'
                    & $close close
                    $null = $hostApp.WaitForExit(5000)
                }
            }
        }
    }
} elseif ($Preview) {
    Write-Host '正在启动初墨试打，首次构建词库需要几秒钟。'
    $app = Start-Process -FilePath $exe -ArgumentList ('"{0}" "{1}"' -f $shared, $userDir) -PassThru -Wait
    if ($app.ExitCode) { throw '试打窗口启动失败。' }
} else {
    & $exe $shared $userDir
    if ($LASTEXITCODE) { throw '引擎测试失败。' }
}
