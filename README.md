# 初墨拼音

[![Windows 测试](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml) · [下载最新版本](https://github.com/wei-dh/chumo-pinyin/releases/latest) · [更新日志](CHANGELOG.md)

初墨是基于 [Rime 小狼毫](https://github.com/rime/weasel) 的 Windows 简体中文全拼方案，沿用朙月拼音的基础词库和拼写规则。选完一个词，候选栏会接着推荐下一个词。也支持私人短语、日期时间和常用回复。

![初墨试打窗口，选中「你好」后出现「呀、吗、世界、啊、朋友」](docs/preview.png)

## 第一次使用

1. 安装 [小狼毫 0.17.4](https://github.com/rime/weasel/releases/tag/0.17.4)，保留默认词库。已装这个版本可以跳过。
2. 下载 [最新发布](https://github.com/wei-dh/chumo-pinyin/releases/latest) 中的 `chumo-pinyin-v版本号.zip`，完整解压到可写目录。
3. 双击 `preview.cmd` 可先在独立窗口试打。首次编译词库需要几秒。试打仅使用项目 `.local` 里的临时配置，关闭窗口后不改变 Windows 输入法设置。
4. 要在其他软件里输入，双击 `install.cmd`。在小狼毫设置中勾选「初墨拼音」，保留需要的其他方案，确认后等待部署。
5. 打开记事本，按 `Win + 空格` 切换到小狼毫，按 `F4` 选择「初墨拼音」。输入 `chumopinyin`，空格上屏「初墨拼音」。

发布包仅含本项目的方案、工具源码与说明，依赖 Windows PowerShell 5.1 和 .NET Framework 4.x。无需 Python 或 Node.js。

## 单行候选栏

**本地试打**　双击 `preview.cmd` 后直接打拼音。初次启动展示「你好」的联想示例，按 `3` 得到「你好世界」，直接输入新拼音会跳过示例。候选栏右端只显示齿轮。点击它或按 `Ctrl + ,` 展开面板，调整透明度、磨砂效果、配色、字体、字号、序号和联想。再点齿轮或按 `Esc` 收起。

![齿轮展开后的试打面板](docs/panel.png)

面板底部可以查看和复制试打结果、清空、切换示例或退出。收起面板后也可按 `Ctrl + C` 复制结果，按 `Alt + F4` 退出。试打只在窗口获得焦点时接收输入，结果不写入文件。磨砂取决于 Windows 桌面合成效果，不支持时保留半透明底色。

**日常打字**　小狼毫在完整的五候选页末尾显示齿轮，点击可切换联想、简繁体、标点和全半角。按 `5` 或 `Esc` 返回。短候选页或分段输入时可能没有齿轮，有候选时可按 `Ctrl + ,` 打开菜单。齿轮本身不输入文字，原有的五个选词键仍可用。

若在试打中改过外观，收起面板后运行同一目录的 `install.cmd` 并部署，可将字体、字号、序号、配色和透明度带入系统方案。小狼毫使用半透明背景与选中底色，试打窗口的实时磨砂和首选下划线只在独立窗口显示。安装脚本生成的 `chumo_appearance.yaml` 只影响初墨，个人的 `chumo_pinyin.custom.yaml` 优先。

## 下一词联想

输入 `nihao`，按空格选「你好」，再按 `3` 选「世界」，结果是「你好世界」。只会追加选中的词。试试下面两个例子，连续按空格就能选到每一步的首选。

| 输入拼音 | 第一词 | 接着选 | 再接着选 |
| --- | --- | --- | --- |
| `wo` | 我 | 想 → 去 | 吃饭 |
| `jintian` | 今天 | 天气 | 真好 |

- **选联想词**　按空格选首项、按数字 `1` 至 `5` 选对应词，或点击候选。没有合适搭配时，候选栏自动收起。
- **继续输入**　直接打拼音或标点即可。按 `Esc` 或退格只收起当前联想，已输入的字会保留。需要删除上一字时再按一次退格。
- **开关**　默认开启。在齿轮菜单里切换联想。系统小狼毫也可按 `F4` 打开方案选单，展开选项后切换联想。试打窗口与系统的联想开关互相独立。

联想在本机完成。它优先匹配[常用搭配](src/lua/chumo_phrases.lua)，再从小狼毫自带的 `essay.txt` 中按词频补充。连续选择时参考最多六个汉字。联想模块不会读取聊天记录、上传输入内容或另存输入历史。遇到生僻搭配可能没有候选。

### 自定义联想顺序

在小狼毫用户文件夹中编辑 `chumo_pinyin.custom.yaml`，保存为 UTF-8，然后重新部署。已有 `patch` 时把下面缩进的两行合并进去。每行最多写五个词，使用空格分隔。自定义项排在词表匹配结果之前。

```yaml
patch:
  "chumo_next/你好": "朋友 世界 呀"
  "chumo_next/下班": "一起吃饭 回家了 明天见"
```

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
- 手动安装时，将 `src` 下的 `chumo_pinyin.schema.yaml`、`chumo_pinyin.dict.yaml` 复制到用户目录，将 `src\lua` 下的四个 `chumo_*.lua` 文件复制到用户目录的 `lua` 子目录。打开小狼毫设置，勾选初墨并重新部署。手动安装可自行创建 `chumo_private.txt`。
- 移除时，先在小狼毫设置取消勾选初墨，保留至少一个其他方案，再移走上述六个文件和安装时生成的 `chumo_appearance.yaml` 并重新部署。保留 `chumo_private.txt`、`chumo_pinyin.custom.yaml` 和 `chumo_pinyin.userdb` 可以留住个人数据。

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
