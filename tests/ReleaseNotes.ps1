$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$render = Join-Path $root 'tools\ReleaseNotes.ps1'
$tag = 'v' + (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
$current = & $render -Tag $tag
if ($current.Tag -cne $tag -or !$current.Body.Contains("/blob/$tag/README.md")) {
    throw "发布说明未指向对应版本 $tag"
}

# Exercise the exact match, not just the first section. Never create a real tag.
$fixture = [IO.Path]::GetTempFileName()
try {
    $log = @'
## 仓库维护 · 2026-01-04

维护记录

## v1.10.0 · 2026-01-03 · 新版选词

- 增加一键选词。

## v1.1.0 · 2026-01-02 · 支持翻页

- 按 Page Down 翻到下一页。

## v1.0.0 · 2026-01-01 · 初次发布

- 输入拼音。
'@
    [IO.File]::WriteAllText($fixture, ($log -replace '\r?\n', "`r`n"))
    $item = & $render -Tag v1.1.0 -LogPath $fixture
    if ($item.Title -cne '初墨拼音 v1.1.0 · 支持翻页' -or !$item.Body.Contains('Page Down') -or
        $item.Body -match '新版选词|一键选词|输入拼音|维护记录' -or !$item.Body.Contains('/compare/v1.0.0...v1.1.0')) {
        throw '更新说明串入其他版本或缺少对比链接'
    }
    $first = & $render -Tag v1.0.0 -LogPath $fixture
    if ($first.Body.Contains('/compare/')) { throw '首版不应包含无效的对比链接' }
    foreach ($invalid in $log.Replace('v1.1.0', 'v1.2.0'), $log.Replace('v1.10.0', 'v1.1.0'),
        $log.Replace(' · 支持翻页', ''), $log.Replace('- 按 Page Down 翻到下一页。', '')) {
        [IO.File]::WriteAllText($fixture, $invalid)
        $rejected = $false
        try { $null = & $render -Tag v1.1.0 -LogPath $fixture } catch { $rejected = $true }
        if (!$rejected) { throw '缺失、重复或不完整的记录不应通过' }
    }
} finally {
    [IO.File]::Delete($fixture)
}
Write-Host "更新说明校验通过 $($current.Title)"
