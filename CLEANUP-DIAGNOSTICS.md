# 清理诊断

## V0.5.1 手动权限

扫描记录分别保留旧规则命中和手动权限。旧规则报告中的软件保护、项目保护描述的是自动清理拦截原因；手动权限由独立状态说明。系统目录、注册的服务及启动依赖、共享系统组件及无法排除系统风险的路径继续锁定。

可执行手动文件在扫描时记录文件 ID、时间和大小，执行前再用安全句柄复核身份、删除权限、父级路径、链接、系统风险和软件进程。同一次扫描能识别的硬链接会锁定，未枚举到的链接也会在删除前拦截。占用和权限问题可能直到尝试取得句柄时才被识别。容量汇总分别记录可默认清理的垃圾、普通手动文件、高风险文件以及系统保护。

| 软件 | 普通手动候选 | 高风险候选 | 锁定或不可操作 |
| --- | ---: | ---: | ---: |
| 微信 | 4,637 | 9,907 | 2,144 |
| QQ | 2,483 | 2,801 | 12 |
| 剪映 | 884 | 74,298 | 72 |
| CapCut | 23 | 53,927 | 53 |

以上是同一台 Windows 10 上枚举 809,099 个路径得到的分类计数。该表对软件分类内的 NTFS 别名去重，并单列手动权限；已匹配可信垃圾规则的项目未计入普通手动候选。只读扫描耗时 28.22 秒，峰值工作集 551.5 MiB。手动候选的实时占用、权限与身份仍在执行前复核。此次只读核验未删除应用文件。

## V0.5.0 自动清理历史数据

诊断按软件或 Temp 范围、匹配规则和拦截原因汇总文件数与逻辑字节。无法枚举的目录只记目录次数。数据来自实际只读扫描和隔离测试。

可从 PowerShell 运行诊断。报告保存在指定位置。

~~~powershell
$report = Join-Path $env:TEMP 'snkwz-cleanup-diagnostics.md'
Start-Process -FilePath '.\SNKWZ Cleaner.exe' -ArgumentList @('--cleanup-diagnostics', ('"' + $report + '"')) -Wait
~~~

| 原因 | 含义 |
| --- | --- |
| AbsoluteProtection / ProjectProtection | 显式保护目录、敏感路径、系统属性或工程标记拦截。 |
| SoftwareProtection | 软件数据默认保护，缺少同时匹配路径、版本和归属的可信例外。 |
| OutsideRulePath / TooDeep / WrongFileType / TooRecent | 不在已安装规则目录、递归层级越界、文件名不匹配或保留期限未到。 |
| Excluded / Unverified | 命中排除项，或只有只读规则、无法核实文件用途或身份。 |
| Running / InUse | 专用软件处于运行状态，或文件由于共享、锁定而不可打开。 |
| AccessDenied / Link / IdentityChanged | 无权限、硬链接或目录链接、文件身份或属性已经变化。 |
| Candidate | 通过当时的规则匹配，执行清理前还会重新验证。 |

只读扫描不会试图取得删除句柄，因此某些占用、权限和身份变化只有在清理执行时才能确认。隔离测试覆盖这些操作阶段的拒绝；本次在宿主 C 盘只读测量。

## 软件范围结论

- 微信、QQ 的聊天目录受默认或绝对保护。普通缓存、聊天缩略图及收发文件需要与账号、索引、附件关联实测后分别判定。QQ 暂未新增可执行规则。
- 剪映和 CapCut 的草稿、工程和关联媒体受保护。现有可执行范围为精确命名的旧诊断日志。代理、渲染、字幕和下载素材缺少真实工程回归，保持原权限。
- 用户 Temp 与 Windows Temp 可识别指定过期文件名和限定层数的子目录。系统更新、系统组件、旧安装、传递优化以及确认无用的空目录可由 Windows 的存储或磁盘清理工具处理。应用内置删除仅处理文件。

## 本机聚合

以下为 Windows 10 LTSC 19044 上的本机只读结果。Windows Temp 根目录因权限未能读取，所以这次不能评估其候选容量。条目数只统计已看到的文件路径，与磁盘去重后的容量不可直接相加。

| Scope | Rule | Reason | Files | Logical bytes | Directories |
| --- | --- | --- | ---: | ---: | ---: |
| CapCut | — | OutsideRulePath | 13,699 | 3,882,786,714 | 0 |
| CapCut | — | AbsoluteProtection | 601 | 548,110,882 | 0 |
| CapCut | — | ProjectProtection | 17,756 | 2,775,310,755 | 0 |
| CapCut | CapCut diagnostics | Candidate | 2 | 140,186 | 0 |
| CapCut | CapCut unverified cache | TooDeep | 12,528 | 236,502,929 | 0 |
| CapCut | CapCut unverified cache | Unverified | 9,419 | 544,456,667 | 0 |
| Jianying | — | OutsideRulePath | 20,796 | 12,255,693,826 | 0 |
| Jianying | — | AbsoluteProtection | 1,909 | 1,919,729,696 | 0 |
| Jianying | — | ProjectProtection | 36,882 | 11,377,963,929 | 0 |
| Jianying | Jianying diagnostics | TooRecent | 15 | 709,594 | 0 |
| Jianying | Jianying diagnostics | WrongFileType | 13 | 1,075,963 | 0 |
| Jianying | Jianying unverified cache | TooDeep | 11,064 | 328,649,814 | 0 |
| Jianying | Jianying unverified cache | TooRecent | 204 | 62,945,388 | 0 |
| Jianying | Jianying unverified cache | Unverified | 4,371 | 581,524,770 | 0 |
| QQ | — | OutsideRulePath | 120 | 269,578,973 | 0 |
| QQ | — | AbsoluteProtection | 55 | 17,723,920 | 0 |
| QQ | — | SoftwareProtection | 3,786 | 452,691,216 | 0 |
| QQ | — | ProjectProtection | 1,335 | 411,400,718 | 0 |
| User Temp | — | OutsideRulePath | 5,671 | 376,863,565 | 0 |
| User Temp | — | AbsoluteProtection | 157 | 147,353,812 | 0 |
| User Temp | — | ProjectProtection | 14,702 | 670,118,309 | 0 |
| User Temp | — | AccessDenied | 0 | 0 | 1 |
| User Temp | User temporary diagnostics review | TooDeep | 69 | 87,864 | 0 |
| User Temp | User temporary diagnostics review | TooRecent | 23 | 5,777,039 | 0 |
| User Temp | User temporary diagnostics review | WrongFileType | 1,797 | 2,526,253,411 | 0 |
| User Temp | UserTemp | TooRecent | 20 | 0 | 0 |
| User Temp | UserTemp | WrongFileType | 476 | 173,732,929 | 0 |
| WeChat | — | OutsideRulePath | 9,336 | 4,311,299,890 | 0 |
| WeChat | — | AbsoluteProtection | 2,695 | 2,119,832,858 | 0 |
| WeChat | — | SoftwareProtection | 4,159 | 2,564,941,569 | 0 |
| WeChat | — | ProjectProtection | 450 | 5,618,664 | 0 |
| WeChat | WeChat diagnostics review | WrongFileType | 5 | 614,480 | 0 |
| WeChat | WeChat legacy diagnostics review | Unverified | 21 | 1,438,085 | 0 |
| WeChat | Weixin4 diagnostics | TooRecent | 8 | 277,357,434 | 0 |
| WeChat | Weixin4 diagnostics | WrongFileType | 6 | 768,102 | 0 |
| Windows Temp | — | AccessDenied | 0 | 0 | 1 |
