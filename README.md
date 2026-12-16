# 初墨拼音

[![Windows 测试](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/wei-dh/chumo-pinyin/actions/workflows/windows.yml) · [下载最新版本](https://github.com/wei-dh/chumo-pinyin/releases/latest) · [更新日志](CHANGELOG.md)

初墨是 Windows 简体中文全拼输入法，使用 Rime 引擎和朙月拼音词库。试打和独立版 Windows 输入服务都用 [同一扇候选窗](tools/Bar.xaml) 和 [同一套选词逻辑](tools/Preview.cs)。拼音在正文光标处按音节显示，例如 `ni'hao`。按空格，拼音变为「你好」，候选栏左端出现星芒，提示可以接着选联想词。

![正在输入 nihao 的单行全拼候选栏](docs/spelling.png)

![选中「你好」后的下一词联想](docs/preview.png)

## 第一次使用

1. 在 Windows 10 1809 及以上版本或 Windows 11 上保留 [小狼毫 0.17.4](https://github.com/rime/weasel/releases/tag/0.17.4) 的默认词库。初墨从中取用 `rime.dll` 和词库。项目目录已有经过校验的 `.local\weasel` 时无需再安装小狼毫。
2. 从 [GitHub 发布页](https://github.com/wei-dh/chumo-pinyin/releases/latest) 下载 `chumo-pinyin-v版本号.zip` 并完整解压到可写目录。源代码压缩包不含编译好的输入组件。安装工具使用 Windows PowerShell 5.1 与 .NET Framework 4.8。
3. **试打**　双击 `preview.cmd`，稍等几秒，在空白编辑区直接输入 `nihao`。空格选「你好」，数字 `3` 继续选「世界」。正文可换行、编辑、选择和复制，关闭时不保存正文。试打不注册输入法。
4. **日常输入**　双击 `install.cmd`。安装时需要管理员权限，将 32 位和 64 位组件放在 Program Files 并注册 Windows 文本服务。安装后等词库初始化，再按 `Win + 空格` 选择 **初墨拼音**。在桌面应用中重复上面的输入操作。若列表尚未更新，可到 Windows 的「中文（简体，中国）」语言选项中添加「初墨拼音」键盘。
5. **重新登录后**　先从开始菜单打开「初墨拼音」启动候选服务。它在后台运行，不弹出试打编辑器。安装程序不添加开机启动项。候选服务未运行时，输入组件将按键交还给应用。

### 候选栏与设置

试打和通过 `install.cmd` 安装的独立版都使用直角磨砂候选栏。上下各一条 35% 不透明度的细线，左右无边框。首选词加粗，下方的亮条与底线齐平。首次使用默认深色、21 px 字号和 48% 背景透明度。已有设置会保留，实际透出的底色取决于光标下方的应用背景。

连续输入 `jintianwanshangwomenyiqiquchifanba`，可以看到整句候选。长词保持设定字号，候选栏先按词宽展开，超过可用宽度再按整词分页。单个候选超过一页宽时会换行。每页从 1 重新编号，空格选择当前页首项。点击出现的翻页箭头，或按 `Page Up`、`Page Down` 翻页。

![长句候选示例](docs/sentence.png)

独立版在支持 Windows TSF 组合输入的应用中显示行内拼音，下划线样式由应用决定。遇到选中文字或应用拒绝行内组合时，拼音临时浮在候选栏外，直到选词才替换选区。`Esc` 取消，回车输入原始按键，不会写入自动添加的分隔符。

只有输入拼音、显示联想或打开设置时才出现候选栏。右侧只显示齿轮，点击或按 `Ctrl + ,` 可调透明度、磨砂、配色、字号、字体、序号和联想。再点齿轮或按 `Esc` 收起。偏好存放在 `%LOCALAPPDATA%\ChumoPinyin\appearance.txt`，试打和独立版下次获得输入焦点时沿用。系统不支持磨砂时保留透明底色。

![齿轮展开后的面板](docs/panel.png)

独立版目前是 Windows 桌面测试版，面向支持 TSF 同步编辑的 x86 和 x64 应用。有些应用无法提供光标位置，此时会尝试系统插入点或鼠标位置。受保护的输入框、部分商店应用、管理员权限窗口和 ARM64 原生应用可能无法使用。组件不会安装全局按键钩子，不读取应用正文。输入和联想在本机处理，系统版的 Rime 可在本地学习选词，试打关闭学习。

## 剪贴板与拆词粘贴

在输入框里按 `Ctrl + ,`，或点候选栏齿轮，再选 **剪贴板**。试打窗口和日常输入共用这个面板。

![剪贴板列出文字、文件名和图片名](docs/clipboard.png)

- **整段粘贴**　点文字右侧的「粘贴」。原文中的换行和空格会保留。目标位置有选区或正在输入拼音时，粘贴内容会替换它。
- **拆词粘贴**　点「拆词」，再点想保留的词。比如从「今天我们一起去图书馆学习，晚上六点见！」里选「今天」「去」「图书馆」，下方就会预览「今天去图书馆」。点「粘贴所选」写入原输入框。按原文顺序组合，再点一次可取消选择。切换「按字」可精确挑字，空格、换行和标点也能单独选择。
- **长文**　超过 320 个字符时，列表先显示开头，点「拆词」可翻页查看和跨页选择。一次最多提交 4096 个 UTF-16 代码单元，超出时请分段粘贴。
- **文件和图片**　当前复制的一个或多个文件只显示名称及后缀，点「粘贴名称」可插入名称。无原文件名的截图或位图会按剪贴板格式临时命名。要插入实际文件或图片，请在支持的应用中使用原来的粘贴功能。

![按词或按字选择，预览后粘贴](docs/split.png)

初墨只在打开或刷新剪贴板页时读取当前内容和 [Windows 剪贴板历史](https://learn.microsoft.com/zh-cn/uwp/api/windows.applicationmodel.datatransfer.clipboard.gethistoryitemsasync)，不在后台监听或另存历史，也不改动系统剪贴板。关闭面板或切换输入窗口后会释放列表和选择。历史关闭或不可用时，只显示当前内容。按 `Win + V` 可检查系统历史。Windows 没有保留的旧文件名无法追溯。初墨会跳过来源应用标记为[不允许记录](https://learn.microsoft.com/zh-cn/windows/win32/dataxchg/clipboard-formats)的当前内容。

## 下一词联想

输入 `nihao`，按空格选「你好」，再按 `3` 选「世界」，结果是「你好世界」。只会追加选中的词。试试下面两个例子，连续按空格就能选到每一步的首选。

| 输入拼音 | 第一词 | 接着选 | 再接着选 |
| --- | --- | --- | --- |
| `wo` | 我 | 想 → 去 | 吃饭 |
| `jintian` | 今天 | 天气 | 真好 |

- **选联想词**　按空格选首项、按数字 `1` 至 `5` 选对应词，或点击候选。没有合适搭配时，候选栏自动收起。
- **继续输入**　直接打拼音或标点即可。按 `Esc` 或退格只收起当前联想，已输入的字会保留。需要删除上一字时再按一次退格。
- **回车**　仅显示联想时，回车收起联想并执行原应用的回车操作，例如在记事本中换行。正在输拼音时，回车上屏原始字母。
- **开关**　默认开启。在齿轮菜单里切换联想。关闭联想后全拼候选和选词照常使用。

联想在本机完成。它优先匹配[常用搭配](src/lua/chumo_phrases.lua)，再从小狼毫自带的 `essay.txt` 中按词频补充。连续选择时参考最多六个汉字。联想模块不会读取聊天记录、上传输入内容或另存输入历史。遇到生僻搭配可能没有候选。

### 自定义联想顺序

在独立版用户目录 `%LOCALAPPDATA%\ChumoPinyin\profile` 中编辑 `chumo_pinyin.custom.yaml`，保存为 UTF-8，重新登录并启动初墨。已有 `patch` 时把下面缩进的两行合并进去。每行最多写五个词，使用空格分隔。自定义项排在词表匹配结果之前。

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

空格选首项，数字 `1` 至 `5` 选词，`-` 和 `=` 翻页，`Esc` 取消。可用单引号分隔音节，例如 `xi'an`。日期和时间来自电脑本地时钟。

## 用自己的词

**只给自己用**　打开 `%LOCALAPPDATA%\ChumoPinyin\profile`，编辑 `chumo_private.txt`。每行写一条，文字、连续小写编码和权重之间各用一个真实的 Tab 键分隔。以 UTF-8 保存后，重新登录并启动初墨。

```text
周五下午三点开会	vkh	100
会议结束后我发纪要	vkh	90
```

打 `vkh` 可看到两条短语。试打窗口有自己的 `.local\preview\profile\chumo_private.txt`，不会加载系统里的私人词条。

**想随版本分享**　编辑 [公开扩展词表](src/chumo_pinyin.dict.yaml)，在末尾按「词条、逐音节拼音、权重」添加一行，列间用 Tab 分隔。更改快捷指令请编辑 [chumo_quick.lua](src/lua/chumo_quick.lua)。重新运行安装脚本并部署后生效。

```text
离线输入	li xian shu ru	500
```

本项目的 Lua 指令只在本机运行。Git 忽略个人短语、学习词库、编译缓存和本地工具，发布脚本只打包清单中的文件。请勿把姓名、地址、账号等个人资料写进公开词表或提交整个 Rime 用户目录。

## 升级与移除

- **日常升级**　先选完正在输入的词或按 `Esc`，解压新版，运行 `install.cmd`。安装器先自检，再切换当前登录会话的初墨后台服务。看到「已就绪」后，直接在原窗口继续输入。切换的几秒内请稍等，服务尚未启动时按键会交给原应用。
- **免重启范围**　应用已加载 0.6.0 或更新的输入组件时，兼容版本的候选栏、词库、联想和引擎更新可以直接生效。组件会核对同一安装根目录下的服务与系统登记路径。若更新涉及应用内部的 Windows 输入组件本身，重新打开该应用后才会用上那部分改动。独立试打窗口随自己的版本运行。
- **首次从 0.4 或 0.5 迁移**　旧组件只认识同版本的服务。升级到 0.6.0 时，如果 0.5.2 服务正在运行，安装器会保留它，已有窗口可以继续使用。下次登录后，从开始菜单启动新版初墨。仍在用旧组件的应用只需完整退出并重新打开一次，就能获得以后跨版本连接的能力。
- 从 0.3 升级时安装新版本并切换到「初墨拼音」。原有的小狼毫方案可以保留。若要沿用私人词条，可将原用户目录中的 `chumo_private.txt` 合并到独立版的用户目录。保留独立版配置中的 `menu/page_size: 5`。
- 运行 `uninstall.cmd` 注销本版本系统组件、移除快捷方式和已安装的文件。个人词库和偏好保留在 `%LOCALAPPDATA%\ChumoPinyin`。若组件被应用占用，重启后再次运行卸载脚本。
- 下载后如遇脚本被阻止，请先核对 ZIP 与发布页附带的 SHA-256，再根据 Windows 的提示处理。
- **兼容模式**　只有想继续使用小狼毫界面时才运行 `install-weasel.cmd`。在小狼毫设置里勾选「初墨拼音」，部署后用 `F4` 选方案。此模式沿用小狼毫自己的候选窗和 `%APPDATA%\Rime` 用户目录，外观、齿轮菜单和联想开关与独立版有差异。移除时在小狼毫设置取消勾选并重新部署。

## 开发和版本管理

在项目根目录打开 Windows PowerShell。脚本优先使用 `.local\weasel` 中的测试引擎，然后查找系统安装的小狼毫。也可以向 `tests\Test.ps1` 传入 `-WeaselDir` 指定包含 `rime.dll` 和 `data` 的目录。

```powershell
.\tools\Native.ps1 -Fetch  # 首次下载校验 LLVM-MinGW 并编译，之后可省略 -Fetch
.\tests\Test.ps1
.\tools\Build.ps1
```

测试会在 `.local` 创建隔离目录，检查词表、备份、引擎选词、WPF 键盘路由和安装目录自检。32 位与 64 位文档测试使用 Windows TSF 和内存文本框，由测试程序调用按键接口，不改本机注册。测试会比对七种画面，验证拆词粘贴，并在同一文档里切换服务目录，验证未登记的服务被拒绝、新词库和联想生效。本机测试只使用合成剪贴板样例。GitHub 托管的临时 Windows 机器还会测试系统剪贴板、系统注册、两种位数的实际服务校验、升级和注销。打包结果与 SHA-256 文件位于 `dist`。自动测试使用官方小狼毫 0.17.4，校验安装程序摘要后只解包测试所需的文件。

日常修改提交到 `main` 或通过拉取请求合并。每次推送都会触发 [Windows 检查](.github/workflows/windows.yml)。发布前同步修改 `VERSION`、方案和词表中的版本号，并在 `CHANGELOG.md` 顶部写本次更新。提交并推送后，在通过测试的提交上打标签。

```powershell
$tag = 'v' + (Get-Content -LiteralPath VERSION -Raw).Trim()
git tag -a $tag -m "初墨拼音 $tag"
git push origin $tag
```

`v` 开头的标签通过测试和版本号校验后，GitHub Actions 会创建 Release 并附上 ZIP 和校验文件。

## 依赖与致谢

感谢 [小狼毫](https://github.com/rime/weasel)、[librime](https://github.com/rime/librime)、[朙月拼音](https://github.com/rime/rime-luna-pinyin)、[librime-lua](https://github.com/hchunhui/librime-lua) 和 [OpenCC](https://github.com/BYVoid/OpenCC)。项目通过本机小狼毫调用这些组件。更多定制方法见 [Rime 定制指南](https://github.com/rime/home/wiki/CustomizationGuide)。
