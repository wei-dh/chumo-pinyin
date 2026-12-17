param([string]$WeaselDir)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Files.ps1')

$dict = [IO.File]::ReadAllLines((Join-Path $ProjectRoot 'src\chumo_pinyin.dict.yaml'))
$start = [array]::IndexOf($dict, '...')
if ($start -lt 1) { throw '缺少词典头结束标记。' }
$entries = @{}
for ($i = $start + 1; $i -lt $dict.Length; $i++) {
    $line = $dict[$i]
    if (!$line.Trim() -or $line.StartsWith('#')) { continue }
    if ($line -cnotmatch '^([^\t]+)\t([a-z]+(?: [a-z]+)*)\t([1-9][0-9]*)$') {
        throw "词表第 $($i + 1) 行格式错误，应使用 Tab 分隔词条、拼音和权重。"
    }
    $key = $Matches[1] + '/' + $Matches[2]
    if ($entries.ContainsKey($key)) { throw "词条重复 $key" }
    $entries[$key] = $true
}
if (!$entries.Count) { throw '扩展词表为空。' }
Write-Host "词表检查通过，共 $($entries.Count) 条公开词条。"

$common = [IO.File]::ReadAllText((Join-Path $ProjectRoot 'src\lua\chumo_common.lua'))
if ($common -notmatch '(?s)return \[\[(.*?)\]\]') { throw '缺少纠错基础词。' }
$spellings = @{}
foreach ($item in ($Matches[1].Trim() -split '\s+')) {
    if ($item -cnotmatch '^([a-z]{4,33})=[\u3400-\u9fff]+$' -or $spellings.ContainsKey($Matches[1])) {
        throw "纠错表含无效或重复全拼 $item"
    }
    $spellings[$Matches[1]] = $true
}
Write-Host "纠错基础词检查通过，共 $($spellings.Count) 条。"

$pairs = [IO.File]::ReadAllText((Join-Path $ProjectRoot 'src\lua\chumo_phrases.lua'))
if ($pairs -notmatch '(?s)local data = \[\[(.*?)\]\]') { throw '缺少常用联想表。' }
$contexts = @{}
$total = 0
foreach ($line in ($Matches[1].Trim() -split '\r?\n')) {
    $terms = $line.Trim() -split '\s+'
    if ($terms.Count -lt 2 -or $terms.Count -gt 16 -or $terms[0].Length -gt 6 -or
        $contexts.ContainsKey($terms[0]) -or ($terms | Sort-Object -Unique).Count -ne $terms.Count) {
        throw "联想表含重复、超长或无效条目 $line"
    }
    $contexts[$terms[0]] = $true
    $total += $terms.Count - 1
}
Write-Host "联想检查通过，共 $($contexts.Count) 组，$total 条常用搭配。"

$profilePath = Join-Path $ProjectRoot ('.local\install-' + [guid]::NewGuid().ToString('N') + '\含 空格')
$install = Join-Path $ProjectRoot 'tools\Install.ps1'
& $install -DataDir $profilePath
$private = Join-Path $profilePath 'chumo_private.txt'
if (!(Test-Path -LiteralPath $private -PathType Leaf)) { throw '未生成个人短语文件。' }
$unchanged = 'chumo_private.txt', 'weasel.custom.yaml', 'default.custom.yaml', 'chumo_pinyin.custom.yaml'
foreach ($name in $unchanged) { [IO.File]::WriteAllText((Join-Path $profilePath $name), 'preserve', $Utf8) }
$script = Join-Path $profilePath 'lua\chumo_quick.lua'
[IO.File]::WriteAllText($script, 'modified', $Utf8)
& $install -DataDir $profilePath
& $install -DataDir $profilePath
foreach ($name in $unchanged) {
    if ([IO.File]::ReadAllText((Join-Path $profilePath $name)) -cne 'preserve') { throw "误改了 $name" }
}
$backups = @(Get-ChildItem -LiteralPath (Join-Path $profilePath 'chumo-backups') -Recurse -File)
if ($backups.Count -ne 1 -or [IO.File]::ReadAllText($backups[0].FullName) -cne 'modified') {
    throw '安装备份失败。'
}
foreach ($item in $Payload) {
    if ((Get-FileHash -LiteralPath (Join-Path $profilePath $item)).Hash -ne
        (Get-FileHash -LiteralPath (Join-Path $ProjectRoot "src\$item")).Hash) {
        throw "升级后文件不一致 $item"
    }
}
Write-Host '全新安装、升级备份和重复安装检查通过。'

$prefs = Join-Path $profilePath 'appearance.txt'
$look = Join-Path $profilePath 'chumo_appearance.yaml'
[IO.File]::WriteAllText($prefs, '35,1,2,2,12,0,1', $Utf8)
Install-ChumoAppearance $profilePath $prefs
$expected = [IO.File]::ReadAllText($look)
foreach ($item in 'style/font_face: KaiTi','style/font_point: 21','style/label_font_point: 0',
                  'style/color_scheme: chumo_dark','back_color: 0xa6232736') {
    if (!$expected.Contains($item)) { throw "外观转换失败 $item" }
}
[IO.File]::WriteAllText($prefs, '100,1,2,2,12,0,1', $Utf8)
Install-ChumoAppearance $profilePath $prefs
if ([IO.File]::ReadAllText($look) -cne $expected) { throw '不应导入无效外观' }
[IO.File]::WriteAllText($look, 'preserve', $Utf8)
[IO.File]::WriteAllText($prefs, '48,1,0,0,4,1,1', $Utf8)
Install-ChumoAppearance $profilePath $prefs
if ([IO.File]::ReadAllText($look) -cne 'preserve') { throw '不应覆盖用户外观' }
Write-Host '外观转换和用户配置保护检查通过。'

$runner = Join-Path $ProjectRoot 'tools\Run.ps1'
& $runner -WeaselDir $WeaselDir
& $runner -WeaselDir $WeaselDir -TestTsf
$staging = Join-Path (Split-Path -Parent $profilePath) 'Program Files\ChumoPinyin'
& $runner -WeaselDir $WeaselDir -PrepareService $staging
foreach ($item in 'Chumo.exe', 'Chumo32.dll', 'Chumo64.dll', 'rime.dll', 'data\luna_pinyin_simp.schema.yaml', 'src\lua\chumo_model.lua') {
    if (!(Test-Path -LiteralPath (Join-Path $staging $item) -PathType Leaf)) { throw "安装文件不完整 $item" }
}
if (Test-Path -LiteralPath (Join-Path $staging 'src\chumo_private.txt')) { throw '检测到私人短语' }
$errorFile = Join-Path (Split-Path -Parent $profilePath) 'diagnostics.txt'
$check = Start-Process -FilePath (Join-Path $staging 'Chumo.exe') -WorkingDirectory $staging -ArgumentList '--self-check' -RedirectStandardError $errorFile -WindowStyle Hidden -Wait -PassThru
if ($check.ExitCode) {
    Write-Host ([IO.File]::ReadAllText($errorFile))
    throw "发布版输入服务自检失败，退出码 $($check.ExitCode)"
}
Write-Host '发布版输入服务自检通过。'
