# 初墨拼音

[![Windows 测试](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml) · [下载最新版本](https://github.com/wei-dh/chumo-pinyin/releases/latest) · [更新日志](CHANGELOG.md)

初墨是为 Windows 设计的简体中文全拼方案。它用 [Rime 小狼毫](https://github.com/rime/weasel) 接入系统，沿用朙月拼音的基础词库和拼写规则。你可以改公开词表、添加私人短语，或用几个字母输入当前日期和常用回复。

![初墨试打窗口，输入 chumopinyin 后首选为初墨拼音](docs/preview.png)

## 第一次使用

1. 安装 [小狼毫 0.17.4](https://github.com/rime/weasel/releases/tag/0.17.4)，保留默认词库。已装这个版本可以跳过。
2. 下载 [最新发布](https://github.com/wei-dh/chumo-pinyin/releases/latest) 中的 `chumo-pinyin-v版本号.zip`，完整解压到可写目录。
3. 双击 `preview.cmd` 可先在独立窗口试打。首次编译词库需要几秒。试打仅使用项目 `.local` 里的临时配置，关闭窗口后不改变 Windows 输入法设置。
4. 要在其他软件里输入，双击 `install.cmd`。在小狼毫设置中勾选「初墨拼音」，保留需要的其他方案，确认后等待部署。
5. 打开记事本，按 `Win + 空格` 切换到小狼毫，按 `F4` 选择「初墨拼音」。输入 `chumopinyin`，空格上屏「初墨拼音」。

试打窗口用于体验候选与选词。日常打字使用小狼毫的系统候选窗，外观随系统及小狼毫配置而变。发布包仅含本项目的方案、工具源码与说明，依赖 Windows PowerShell 5.1 和 .NET Framework 4.x。无需 Python 或 Node.js。

## 键盘和快捷词

| 输入 | 结果 |
| --- | --- |
| `nihao` / `shurufa` | 你好 / 输入法 |
| `banbenguanli` | 版本管理 |
| `vhelp` | 查看五个快捷指令 |
| `vrq` | 今天的日期，含中文、数字、带星期等格式 |
| `vsj` / `vxq` | 当前时间 / 星期 |
| `vsd` / `vxx` | 收到、感谢等常用回复 |

空格选首项，数字 `1` 至 `5` 选词，`-` 和 `=` 翻页，`Esc` 取消。在小狼毫中可用单引号分隔音节，例如 `xi'an`。日期和时间来自电脑本地时钟。

## 用自己的词

**只给自己用**　打开小狼毫托盘菜单的「用户文件夹」，编辑 `chumo_private.txt`。每行写一条，文字、连续小写编码和权重之间各用一个真实的 Tab 键分隔。以 UTF-8 保存后，在托盘菜单点「重新部署」。

```text
周五下午三点开会	vkh	100
会议结束后我发纪要	vkh	90
```

打 `vkh` 可看到两条短语。默认用户文件夹是 `%APPDATA%\Rime`，安装时选择过其他位置则以托盘打开的文件夹为准。试打窗口有自己的 `.local\preview\profile\chumo_private.txt`，不会加载系统里的私人词条。

**想随版本分享**　编辑 [公开扩展词表](src/chumo_pinyin.dict.yaml)，在末尾按「词条、逐音节拼音、权重」添加一行，列间用 Tab 分隔。更改快捷指令请编辑 [chumo_quick.lua](src/lua/chumo_quick.lua)。重新运行安装脚本并部署后生效。

```text
离线输入	li xian shu ru	500
```

本项目的 Lua 指令只在本机运行。Git 忽略个人短语、学习词库、编译缓存和本地工具，发布脚本只打包清单中的文件。请勿把姓名、地址、账号等个人资料写进公开词表或提交整个 Rime 用户目录。

## 升级、手动安装与移除

- 升级时解压新版本，再运行 `install.cmd`。有变化的同名方案文件会先备份到用户目录的 `chumo-backups`。脚本保留个人短语和已有的自定义设置，由小狼毫的设置界面管理启用的方案。
- 若 Windows 阻止下载的脚本，确认下载来源与 SHA-256 后，可在 ZIP 属性里解除锁定再解压。也可以直接手动安装。
- 手动安装时，将 `src` 下的 `chumo_pinyin.schema.yaml`、`chumo_pinyin.dict.yaml` 复制到用户目录，将 `src\lua\chumo_quick.lua` 复制到用户目录的 `lua` 子目录。打开小狼毫设置，勾选初墨并重新部署。手动安装可自行创建 `chumo_private.txt`。
- 移除时，先在小狼毫设置取消勾选初墨，保留至少一个其他方案，再移走上述三个文件并重新部署。保留 `chumo_private.txt` 和 `chumo_pinyin.userdb` 可以留住个人数据。

## 开发和版本管理

在项目根目录打开 Windows PowerShell。脚本优先使用 `.local\weasel` 中的测试引擎，然后查找系统安装的小狼毫。也可以向 `tests\Test.ps1` 传入 `-WeaselDir` 指定包含 `rime.dll` 和 `data` 的目录。

```powershell
.\tests\Test.ps1
.\tools\Build.ps1
```

测试会在 `.local` 创建隔离目录，检查词表、重复安装、备份、引擎选词和窗口渲染。打包结果与 SHA-256 文件位于 `dist`。自动测试使用官方小狼毫 0.17.4，校验安装程序摘要后只解包测试所需的文件。

日常修改提交到 `main` 或通过拉取请求合并。每次推送都会触发 [Windows 检查](.github/workflows/windows.yml)。发布前同步修改 `VERSION`、方案和词表中的版本号，并在 `CHANGELOG.md` 顶部写本次更新。提交并推送后，在通过测试的提交上打标签。

```powershell
$tag = 'v' + (Get-Content -LiteralPath VERSION -Raw).Trim()
git tag -a $tag -m "初墨拼音 $tag"
git push origin $tag
```

`v` 开头的标签通过测试和版本号校验后，GitHub Actions 会创建 Release 并附上 ZIP 和校验文件。

## 依赖与致谢

感谢 [小狼毫](https://github.com/rime/weasel)、[librime](https://github.com/rime/librime)、[朙月拼音](https://github.com/rime/rime-luna-pinyin)、[librime-lua](https://github.com/hchunhui/librime-lua) 和 [OpenCC](https://github.com/BYVoid/OpenCC)。项目通过本机小狼毫调用这些组件。更多定制方法见 [Rime 定制指南](https://github.com/rime/home/wiki/CustomizationGuide)。
