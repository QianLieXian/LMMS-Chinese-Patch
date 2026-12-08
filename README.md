# LMMS 简体中文汉化补丁 · Windows Nightly

适用于 Windows x64 的 **LMMS 1.3 系列 Qt 6 每日构建版**。双击 BAT 选择 LMMS 安装目录，即可安装简体中文、创建桌面和开始菜单快捷方式，并查看这个版本还有多少界面词条没有翻译。

**[下载最新正式版 ZIP](https://github.com/QianLieXian/LMMS-Chinese-Patch/releases/latest)** · [反馈漏译或错译](https://github.com/QianLieXian/LMMS-Chinese-Patch/issues/new/choose) · [自助补译](#自助补译)

## 安装和更新

1. 从 [LMMS 官方发布页](https://github.com/LMMS/lmms/releases) 或官方 Nightly 渠道取得并安装或解压 LMMS。
2. 下载本项目发布页的 `LMMS-Chinese-Patch-v版本-Windows-x64.zip`，完整解压。在解压后的文件夹里双击 **`Install-LMMS-Chinese.bat`**。
3. 选择包含 `lmms.exe` 的文件夹，例如 `C:\Program Files\LMMS`。核对显示的版本与路径，点击确定。
4. 安装完成后，从桌面或开始菜单打开 **「LMMS 简体中文」**。之后更新 LMMS，再运行同一个 BAT，选择更新后的 LMMS 目录并检查新报告。

语言包安装在当前用户目录，通常无需管理员权限。补丁通过 LMMS 自带的语言加载机制生效，安装器只在需要时更新 LMMS 的语言选项并备份原设置。现有项目、乐器 DLL 及 LMMS 主程序无需覆盖。已打开的 LMMS 需要重启才能加载新语言包。要切回英文，在 LMMS 的 **编辑 → 设置 → 通用 → 语言** 中选英语并重启。

### 每日构建版的漏译统计

| 计数 | 含义 |
| --- | --- |
| 当前可翻译词条 | 从所选 `lmms.exe` 对应提交中提取的 Qt 界面词条数 |
| 未汉化 | 当前版本的词条中，基础语言包和已完成的自定义译文都没有覆盖的数量 |
| 相对基准版新增 | 当前版本新增或原文、模块、消歧说明及复数类型有变化的词条 |
| 其中未汉化 | 新增词条中缺少译文的数量 |

基准版为 **1.3.0-alpha.2.62+dc2b71e**，该提交扫描到的 **3,053 条**均有译文。本基准清单随包附带，可以离线核对。其他每日构建首次扫描需要访问 GitHub，以下载对应提交的源码并用 Qt Linguist 的 `lupdate` 重新提取词条。同一提交可使用本机缓存。如果找不到提交、无法联网或提取失败，安装器仍会安装基础译文，并报告**未汉化数量未知**。

报告保存在用户的 **文档 → LMMS 中文补丁报告**，可在结果窗口直接打开。若有漏译，目录内会同时生成 `未翻译.ts`。统计范围包含源码中的可选功能。预设名、项目或模板保存的轨道名、图片与第三方插件界面不计入 Qt 词条。

## 自助补译

1. 在安装结果点击 **打开报告**，用 Qt Linguist 打开 `未翻译.ts`。如尚未安装 Qt Linguist，可通过 [Qt Linguist 文档](https://doc.qt.io/qt-6/qtlinguist-index.html)了解工具。
2. 根据所在模块翻译词条，并在 Qt Linguist 中标记为已完成。保留 `%1`、`%2`、`%n` 等占位符、链接和文件扩展名。音频缩写、专有名词和和弦标记可以保留原文。直接编辑 XML 时，完成后从对应的 `<translation>` 元素上去掉 `type="unfinished"`。
3. 将译文另存为 **`zh_CN.custom.ts`**，放在 BAT 的同级目录，再运行 BAT。安装器会按模块、原文、消歧说明与复数类型匹配词条，使用已完成的自定义译文重新生成语言包，报告也会更新。没有标记完成的草稿会继续计为未译。
4. 换用新发行包时，把原来的 `zh_CN.custom.ts` 一并复制过去。如已有自定义译文，请先留存备份，将新译文加入同一 TS 文件后再重跑。

也可以点击安装结果中的 **提交 Issue**。附上 LMMS 版本、补丁版本、`统计结果.txt`，有漏译时可一并附 `未翻译.ts`。个别错译请附界面位置、英文和建议译文。补丁不会自动上传扫描结果。

## 构建发布包

Windows 10 或 11 x64，使用系统 .NET Framework 的 C# 编译器，以及 Qt 6.8.3 的 Windows x64 工具。复现发布包时，可安装 `PySide6-Essentials==6.8.3`，将其 `PySide6` 目录传给构建脚本。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-Release.ps1 -QtDirectory 'C:\path\to\PySide6' -OutputDirectory 'C:\path\to\release'
```

`catalog/zh_CN.ts` 是 LMMS 简体中文译文，`catalog/upstream-baseline.ts` 是基准提交的词条清单。LMMS 译文采用 GPL-2.0-or-later。Qt 语言文件和工具的出处与许可证见 [第三方组件说明](licenses/THIRD-PARTY.md)。

LMMS Chinese Patch for Windows Nightly builds. Includes a BAT installer, launch shortcuts, per-build missing translation reports and a workflow for optional custom Simplified Chinese translations.

此项目是独立社区汉化补丁。[LMMS 官方网站](https://lmms.io/) · [LMMS 官方源码](https://github.com/LMMS/lmms)
