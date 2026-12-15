# 安装与打包都只使用此清单，不递归收集用户文件。
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$Payload = @(
    'chumo_pinyin.schema.yaml'
    'chumo_pinyin.dict.yaml'
    'lua\chumo_quick.lua'
    'lua\chumo_predict.lua'
    'lua\chumo_model.lua'
    'lua\chumo_phrases.lua'
)
$Utf8 = New-Object System.Text.UTF8Encoding($false)

function Find-Weasel {
    $candidates = @(
        foreach ($key in 'HKLM:\SOFTWARE\Rime\Weasel', 'HKLM:\SOFTWARE\WOW6432Node\Rime\Weasel') {
            (Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue).WeaselRoot
        }
        foreach ($base in [Environment]::GetFolderPath('ProgramFilesX86'), [Environment]::GetFolderPath('ProgramFiles')) {
            if ($base) {
                Get-ChildItem -LiteralPath (Join-Path $base 'Rime') -Directory -Filter 'weasel-*' -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending | ForEach-Object { $_.FullName }
            }
        }
    )
    foreach ($dir in $candidates) {
        if ($dir -and (Test-Path -LiteralPath (Join-Path $dir 'WeaselDeployer.exe') -PathType Leaf)) {
            return $dir
        }
    }
    throw '未检测到小狼毫。请先安装 https://github.com/rime/weasel/releases/tag/0.17.4 ，或按 README 手动复制方案。'
}

function Copy-ChumoFiles([string]$Destination) {
    $source = Join-Path $ProjectRoot 'src'
    $backup = Join-Path $Destination ('chumo-backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    foreach ($item in $Payload) {
        if (!(Test-Path -LiteralPath (Join-Path $source $item) -PathType Leaf)) {
            throw "缺少文件 $item，请重新解压完整发布包。"
        }
    }
    foreach ($item in $Payload) {
        $from = Join-Path $source $item
        $to = Join-Path $Destination $item
        if (Test-Path -LiteralPath $to -PathType Leaf) {
            if ((Get-FileHash -LiteralPath $from).Hash -eq (Get-FileHash -LiteralPath $to).Hash) { continue }
            $saved = Join-Path $backup $item
            [IO.Directory]::CreateDirectory((Split-Path -Parent $saved)) | Out-Null
            [IO.File]::Copy($to, $saved)
            Write-Host "备份旧文件到 $saved"
        }
        [IO.Directory]::CreateDirectory((Split-Path -Parent $to)) | Out-Null
        [IO.File]::Copy($from, $to, $true)
    }
    $private = Join-Path $Destination 'chumo_private.txt'
    if (!(Test-Path -LiteralPath $private)) {
        $header = '# 私人短语，每行依次为文字、编码、权重。用 Tab 分隔，保存为 UTF-8 后重新部署。'
        [IO.File]::WriteAllLines($private, [string[]]@($header, "# 示例短语`tvmc`t100"), $Utf8)
    }
}
