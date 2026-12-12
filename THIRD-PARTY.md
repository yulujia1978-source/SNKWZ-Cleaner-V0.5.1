# 开源项目来源及许可证

## V0.5.1 实际复用

- 继续实际使用 Winapp2 的既有改编规则，来源为固定提交 `f967330a5cf0e701954fb51726e85722d0d36487`，许可 CC BY-SA 4.0。依然随程序嵌入 `Winapp2-reviewed.ini`、`Winapp2-v04-narrowed.ini` 和 `Winapp2-v05-narrowed.ini`。后两包分别重建 10 项和 2 项经过审查的选择器。本次没有新增上游规则改编项。[固定快照](https://github.com/MoscaDotTo/Winapp2/tree/f967330a5cf0e701954fb51726e85722d0d36487/Non-CCleaner) · [规则许可](rules/LICENSE.Winapp2.md)
- 继续调用 Windows Shell 的 `ITransferSource::RecycleItem` 与项目已有的原生句柄验证和永久删除。回收失败返回给调用方。依赖保护读取 Windows 原生注册表，不引入其他软件的删除服务、命令执行器、运行时或完整规则库。[回收接口](https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-itransfersource-recycleitem) · [服务注册表](https://learn.microsoft.com/windows-hardware/drivers/install/hklm-system-currentcontrolset-services-registry-tree) · [Run 和 RunOnce](https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys)

### 审查过的候选实现

| 项目 | 固定版本与许可 | 审查结论 |
| --- | --- | --- |
| BleachBit | [e80209d](https://github.com/bleachbit/bleachbit/tree/e80209d3b8c378fa6cd3dc93a4213cf3f6bb66cc)，GPL-3.0-or-later | 审查 Windows 临时文件与命令执行机制。未复制 Python 删除代码。 |
| CleanerML | [c483658](https://github.com/bleachbit/cleanerml/tree/c48365810206ff337b8af6d11173ef6174edbfa5)，GPL-3.0-or-later | 审查社区规则和许可声明。未导入 XML 规则或执行任意动作。 |
| Files | [a86f402](https://github.com/files-community/Files/blob/a86f4027177ec63ba6561bb573a62446cb605468/src/Files.App/Utils/Shell/ShellFileOperations2.cs)，MIT | 审查 Windows Shell 操作和回收。现有项目使用单文件原生句柄验证，继续保留这一入口。未复制 Files 源码。 |
| WinDirStat | [01186c9](https://github.com/windirstat/windirstat/tree/01186c90a19c39d842d0bc0a5e47697e6b38d451)，GPL-3.0 | 审查 Windows 磁盘结果的文件操作范围。未复制 C++ 文件管理代码。 |
| Czkawka | [9945e35](https://github.com/qarmin/czkawka/tree/9945e3521593e5c17247062942906aa0cc04b60e/czkawka_core)，core MIT，其他目录分开授权 | 审查重复分组与保留策略。保留现有 C# 内容复核，未复制 Rust 代码。 |

V0.5.0 从同一 Winapp2 固定提交新增两个收窄选择项，分别来自 `Windows Temporary Files` 和 `AMD`。规则、选择器及测试输入位于 `rules/Winapp2-v05-narrowed.ini`、`rules/winapp2-v05-selection.json` 和 `rules/winapp2-v05-fixtures.json`。改编规则使用 CC BY-SA 4.0，保留上游版权与许可。BleachBit 和 CleanerML 保持独立，V0.5.0 发包没有打包 GPL 程序或 XML 规则。Windows 官方入口依据 Microsoft 的设置 URI 文档。[固定 Winapp2 源文件](https://github.com/MoscaDotTo/Winapp2/blob/f967330a5cf0e701954fb51726e85722d0d36487/Non-CCleaner/Winapp2.ini) · [Windows 设置 URI](https://learn.microsoft.com/windows/apps/develop/launch/launch-settings)

| 来源 | 本项目中的使用 |
| --- | --- |
| [Winapp2](https://github.com/MoscaDotTo/Winapp2/tree/f967330a5cf0e701954fb51726e85722d0d36487/Non-CCleaner) | CC BY-SA 4.0。保留贡献者归属和[许可全文](rules/LICENSE.Winapp2.md)。分支可用、有近期维护。将 Chrome、Edge、Brave、Firefox、Opera、Discord 和部分图形缓存的 Winapp2 路径适配到细粒度白名单，去掉递归、目录删除及可能涉及数据的规则。V0.2 从同一固定版本适配 Telegram、After Effects、Premiere Pro 日志条目。V0.3 审查该固定文件中的 4,068 节。V0.4 由 `convert-winapp2.ps1` 和来源清单从同一 SHA-256 固定文件批量重建 10 个选择项。改编结果位于 `rules/Winapp2-v04-narrowed.ini`。实际适配项目和各项等级见 [规则覆盖](RULE-COVERAGE.md)。改编规则同样以 CC BY-SA 4.0 提供。 |
| [BleachBit](https://github.com/bleachbit/bleachbit) | GPL-3.0，调查版本 [e80209d](https://github.com/bleachbit/bleachbit/tree/e80209d3b8c378fa6cd3dc93a4213cf3f6bb66cc)。仍在维护，支持 Windows，使用 Python 和 GTK。预览与规则设计用于评估；其现有界面及工作流需要额外实现个人文件管理，因此没有引入程序源码。 |
| [Czkawka](https://github.com/qarmin/czkawka) | 仍在维护，Rust 工作区包含 Windows GUI/CLI。各 Cargo 项目和图标有各自许可证，参见上游。参考按大小和内容比较的路线，实际采用 .NET SHA-256 和流式比对。 |
| [CleanerML 社区规则](https://github.com/bleachbit/cleanerml/tree/c48365810206ff337b8af6d11173ef6174edbfa5) | GPL-3.0。评估版固定在该提交，参考诊断和应用数据分离的规则结构。本次发布包没有导入 XML，也未复制 GPL 实现。 |
| [Files](https://github.com/files-community/Files) | MIT。仍在维护，使用 C#、WinUI 和 Windows App SDK。评估文件浏览界面。本项目直接使用 Windows Shell 缩略图和回收接口。 |
| [WinDirStat](https://github.com/windirstat/windirstat) | GPL-3.0。Windows 盘占用分析工具，参考目录与空间排行展示。 |
| [Filelight](https://github.com/KDE/filelight) | 源文件许可见 [KDE LICENSES](https://github.com/KDE/filelight/tree/master/LICENSES)。参考空间可视化。 |
| [Everything SDK](https://www.voidtools.com/en-us/support/everything/sdk/) | SDK 通过 IPC 查询正在运行的 Everything 客户端。评估后选择 Windows 原生目录枚举，保留独立离线运行。 |
| [.NET 与 WPF](https://github.com/dotnet/wpf) | 使用 Microsoft 发布的 .NET Desktop Runtime。随包提供运行时许可和第三方声明。 |

回收使用 Windows Shell 的 [ITransferSource::RecycleItem](https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-itransfersource-recycleitem) 和 [系统缩略图接口](https://learn.microsoft.com/windows/win32/api/shobjidl_core/nn-shobjidl_core-ishellitemimagefactory)。
