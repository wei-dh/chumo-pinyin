param(
    [Parameter(Mandatory)][string]$Tag,
    [string]$LogPath,
    [string]$Repository = 'wei-dh/chumo-pinyin'
)
$ErrorActionPreference = 'Stop'
if (!$LogPath) { $LogPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'CHANGELOG.md' }
if ($Tag -cnotmatch '^v\d+\.\d+\.\d+$') { throw "无效的版本标签 $Tag" }
$log = [IO.File]::ReadAllText($LogPath).Replace("`r", '')
$sections = @()
foreach ($section in ($log -split '(?m)^## ')) {
    if ($section -cnotmatch '^v\d') { continue }
    $parts = $section.Trim() -split "\n", 2
    if ($parts[0] -cnotmatch '^(v\d+\.\d+\.\d+) · (\d{4}-\d\d-\d\d) · (.+)$') {
        throw "版本标题缺少日期或具体内容 $($parts[0])"
    }
    $version, $date, $summary = $Matches[1], $Matches[2], $Matches[3].Trim()
    if ($parts.Count -lt 2 -or $parts[1] -notmatch '(?m)^- \S' -or !$summary) {
        throw "$version 缺少具体更新条目"
    }
    if ($sections.Count -and [version]$version.Substring(1) -ge [version]$sections[-1].Tag.Substring(1)) {
        throw "版本号重复或未按从新到旧排列 $version"
    }
    $sections += [pscustomobject]@{ Tag = $version; Date = $date; Summary = $summary; Details = $parts[1].Trim() }
}
$index = [array]::IndexOf([string[]]@($sections | ForEach-Object { $_.Tag }), $Tag)
if ($index -lt 0) { throw "CHANGELOG.md 中没有 $Tag 的更新说明" }
$item = $sections[$index]
$url = "https://github.com/$Repository"
$links = "[本版使用说明]($url/blob/$Tag/README.md)"
if ($index + 1 -lt $sections.Count) {
    $previous = $sections[$index + 1].Tag
    $links += " · [对比 $previous 与 $Tag]($url/compare/$previous...$Tag)"
}
[pscustomobject]@{
    Tag = $Tag
    Title = "初墨拼音 $Tag · $($item.Summary)"
    Body = "$($item.Date)`n`n### 本次更新`n`n$($item.Details)`n`n$links"
}
