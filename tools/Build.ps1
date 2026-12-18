param([string]$Tag)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Files.ps1')
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$version = (Get-Content -LiteralPath (Join-Path $ProjectRoot 'VERSION') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION 应为数字版本号，例如 0.1.0。' }
if ($Tag -and $Tag -cne "v$version") { throw "发布标签 $Tag 与 VERSION 文件不一致。" }

foreach ($type in 'schema', 'dict') {
    $file = Join-Path $ProjectRoot "src\chumo_pinyin.$type.yaml"
    if (!([IO.File]::ReadAllText($file) -match ('(?m)^\s*version: "' + [regex]::Escape($version) + '"\s*$'))) {
        throw "版本号不一致 $file"
    }
}

$files = @(
    'README.md', 'CHANGELOG.md', 'VERSION', 'install.cmd', 'preview.cmd', 'docs\preview.png', 'docs\panel.png',
    'tools\Files.ps1', 'tools\Install.ps1', 'tools\Run.ps1', 'tools\Preview.cs', 'tools\Engine.cs',
    'tools\Bar.xaml', 'tools\DesktopGlass.cs', 'tools\Editor.cs', 'tools\Editor.xaml', 'tools\Host.cs',
    'tools\Clips.cs', 'tools\ClipboardPanel.cs', 'tools\Learning.cs',
    'tools\LexiconWindow.cs', 'tools\Lexicon.xaml', 'docs\lexicon.png',
    'docs\clipboard.png', 'docs\split.png', 'docs\next.png',
    'tools\Windows.ps1', 'tools\Service.ps1', 'install-weasel.cmd', 'uninstall.cmd', 'docs\spelling.png', 'docs\sentence.png',
    'build\Chumo32.dll', 'build\Chumo64.dll'
)
$files += $Payload | ForEach-Object { "src\$_" }
$dist = Join-Path $ProjectRoot 'dist'
[IO.Directory]::CreateDirectory($dist) | Out-Null
$name = "chumo-pinyin-v$version"
$zipFile = Join-Path $dist "$name.zip"
$temporary = Join-Path $dist ("build-" + [guid]::NewGuid().ToString('N') + '.zip')
$archive = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($item in $files) {
        $path = Join-Path $ProjectRoot $item
        $entry = $name + '/' + $item.Replace('\', '/')
        # 同一份源码在不同平台检出后，脚本统一使用 CRLF 与 UTF-8。
        if ($item -match '\.(ps1|cmd)$') {
            $content = [IO.File]::ReadAllText($path) -replace "\r?\n", "`r`n"
            $encoding = New-Object System.Text.UTF8Encoding($item.EndsWith('.ps1'))
            $stream = $archive.CreateEntry($entry).Open()
            $writer = New-Object IO.StreamWriter($stream, $encoding)
            try { $writer.Write($content) } finally { $writer.Dispose() }
        } else {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $entry) | Out-Null
        }
    }
} finally {
    $archive.Dispose()
}
[IO.File]::Copy($temporary, $zipFile, $true)
[IO.File]::Delete($temporary)
$hash = (Get-FileHash -LiteralPath $zipFile -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zipFile.sha256", "$hash  $name.zip`n", $Utf8)
Write-Host "打包完成 $zipFile"
Write-Host "SHA-256 $hash"
