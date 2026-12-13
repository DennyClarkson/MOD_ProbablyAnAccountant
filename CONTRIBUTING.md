# 开发、验证与发布规范

从[需求与验收表](docs/README.md)找到本次变更的 R 编号。核对[会计口径](docs/accounting.md)、[经济事项表](docs/coverage.md)和[数据格式](docs/data.md)后，再决定要改的模块。原始提案保留立项记录，后续确定的规则和新证据写入对应专题。

## 构建环境

本项目使用 Windows、PowerShell 7 的 Roslyn、Windows .NET Framework 64 位参考程序集和本机游戏的托管程序集。当前测试环境为 PowerShell 7.7.0、.NET Framework 4.8 系列。项目从源码直接构建，无需安装额外的 NuGet 包。以下命令在项目根目录执行。

```powershell
$game = 'F:\SteamLibrary\steamapps\common\Probably Stolen'
.\build.ps1 -GamePath $game -Test
pwsh -NoProfile -File .\tools\VerifyHooks.ps1 -GamePath $game
pwsh -NoProfile -File .\tools\VerifyLocales.ps1
pwsh -NoProfile -File .\tools\VerifyDesk.ps1
pwsh -NoProfile -File .\tools\VerifyDocs.ps1
```

安装位置不同时替换 `$game`，它指向包含游戏可执行文件的目录。逐项检查退出码。任一步失败，先解决问题再打包。签名检查应在完整构建之后执行，否则可能读到旧 DLL。默认不会启动游戏或安装模组。

| 操作 | 作用与边界 |
| --- | --- |
| `.\build.ps1 -OnlyTests` | 运行[核心](Tests/)、[生命周期回放](Tests/Replay/)、[适配器回放](Tests/Adapters/)和[物品名和导出菜单检查](Tests/ItemLabels/)，不需要游戏程序集。 |
| `.\build.ps1 -GamePath $game -Test` | 先测核心、生命周期和适配器，再编译完整模组，产物写到 `dist\probably_accountant`。不加 `-Test` 只构建。 |
| `.\build.ps1 -GamePath $game -Test -Install` | 在游戏关闭时，将完整构建复制到游戏的 `Mods\probably_accountant`。会覆盖同名文件。启停仍由游戏管理。 |
| `.\build.ps1 -GamePath $game -Probe` | 仅编译[入口与时序探针](tools/Probe.cs)，写入 `.scratch\probe\probably_accountant`。探针只使用 `probe` 键。配合 `-Install` 会替换本机安装的 DLL，测试后需装回正式版本。 |
| `.\build.ps1 -GamePath $game -ReaderQA` | 编译[阅读器排版检查](tools/ReaderQA.cs)到 `.scratch\reader-qa\probably_accountant`。只在独立测试环境配合 `-Install` 使用，不能与 `-Probe` 同时启用。 |
| [VerifyItemLabels](tools/VerifyItemLabels.ps1) | 编译物品名解析和双语表，核对单独选语言、旧批次、第三方缺译与名称回退，无需运行游戏。 |
| [VerifyAdapters](tools/VerifyAdapters.ps1) | 在内存中编译实际核心和部分完整适配器，使用合成物品、现金与通知复现游戏事件。无需游戏。无法证明原版触发时机。 |
| [VerifyHooks](tools/VerifyHooks.ps1) | 用游戏随附的 `DseCecil.dll` 读取程序集，检查目标唯一性、参数、状态传递与源码声明数。显式传入 `-DllPath` 时跳过与工作区的部分比对。 |
| [VerifyLocales](tools/VerifyLocales.ps1) | 静态核对中英键、格式占位符和可识别的代码引用。文字截断、字体和运行时回退需实测。 |
| [VerifyDesk](tools/VerifyDesk.ps1) | 离线核对透视、边界与两本书的碰撞轮廓。加 `-Preview` 输出 `dist\DeskBooks.png`，只含模组精灵。 |
| [MeasureLedger](tools/MeasureLedger.ps1) | 以合成交易分别测页查询、存取和兼容 CSV 的内存生成。加 `-Documents` 单测 Excel 全账、单月与双语 PDF（0.32.0 起）。使用 `-Days 448 -Pairs 32 -Samples 7 -Hashes`，指定 `-Source` 可对照另一份兼容源码。加 `-Charts` 可对照全范围汇总与可见页读取，限含 `ChartWindow.cs` 的源码。使用相同环境和参数，另开 PowerShell 进程，不操作游戏和存档。 |
| [VerifyDocs](tools/VerifyDocs.ps1) | 检查项目内 Markdown 链接、版本、需求与覆盖表编号、导出表头。仅改文档可单独运行。 |

## 代码与数据边界

| 变更类型 | 放置位置和约束 |
| --- | --- |
| 游戏生命周期 | [Main.cs](Mod/Main.cs) 负责载入、重置、日结、暂存和入口生命周期。遵守[日结顺序](docs/timing.md)。回调中止或保存失败不得阻断原版流程。 |
| 原版或第三方交易 | [Economy.cs](Mod/Economy.cs) 及同目录专题适配器只观察实际结果。不要调用原版结算来推算金额，不改物品编号、现金、随机结果或所有权。 |
| 账务与报告 | [Model](Core/Model.cs)、[Posting](Core/Posting.cs)、[Reports](Core/Reports.cs) 和 [Analytics](Core/Analytics.cs) 保持与 Unity 解耦。金额用 `decimal`，分摊尾差有归属。一个经济事项可有多行，所有行借贷平衡。 |
| 展示与导出 | [Reader](Mod/Reader.cs) 及其分部类读取同一账套。查询、切换入口、生成估值和[导出](Core/Csv.cs)不能触发交易。历史分析使用原日结的参数和模型。 |
| 序列化 | 修改存档字段、枚举顺序、分块或版本前缀前，检查 [v1 合约](docs/data.md)。保留旧档读取和回滚路径，不能用最新文件替代存档引用。 |

`build.ps1` 的正式构建仅包含 `Core` 和 `Mod` 顶层的 `*.cs`。`Tests` 顶层、`Tests/Replay`、`Tests/Adapters`、`Tests/ItemLabels` 分别对应四套独立入口，替身类不进入游戏。新增子目录时同时调整构建与分析工具。格式遵循 [.editorconfig](.editorconfig)，避免顺手重排无关源码。游戏导出 CSV 的 BOM 和 CRLF 由导出器控制。

### 财报资源与导出

- [报表数据](Core/ReportExport.cs)和[凭证数据](Core/Csv.cs)按列输出类型。Excel 与兼容 CSV 共用取数。改表头或移动字段后核对 [ExcelRows](Core/ExcelRows.cs) 的格式、列宽和简报公式，更新[字段说明](docs/data.md)。[导出回放](Tests/DocumentExportTests.cs)涵盖字面文本、数字精度、截止日、书签、字体、文件写入和读回。表格资源在 [Workbook.xml](Reports/Workbook.xml) 和 [Theme.xml](Reports/Theme.xml)，顺序与样式编号保持一致。
- PDF 使用 [Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc) 的静态子集 Shop Ledger，保留[许可证](Reports/OFL.txt)。更新中英报表用字时，在装有 fonttools 和 reportlab 的开发环境运行 `python tools/BuildReportFace.py <原始字体文件路径>`。脚本记录上游来源和版本摘要，生成 `Reports/ShopLedger.ttf`。编译、安装和运行时无需 Python，无需系统字体或在线服务。报表正文仅使用固定词表和数字。
- 四个报表资源跟随 DLL、清单和两份翻译一起安装。使用真实游戏检查模组加载日志、两种语言和导出。测试文件和玩家数据不得放入仓库。单元测试不代表已在游戏内启用。

### 新增经济事件

1. 在矩阵中确定行号，记录目标游戏构建、类型、方法、参数及调用顺序。说明何时算成交，哪些分支只是预览、拒绝或取消。版本敏感的动态目标参考 [Story.cs](Mod/Story.cs)。
2. 选择一次可靠的结算观察点。若外层和内层都可能收到同一结果，明确由哪一层入账。优先使用持久化的结算计数或确定事件键。`Book.Id` 根据当前条数生成新编号，单独使用无法消除重复回调。
3. 记录实收实付、自有库存实差、批次、现金流类别和失败路径。区分已知零成本、缺成本及部分可核实成本。无法归因的差异列待核。确认日结盘点不会再次处理已匹配的物品。
4. 在 [Tests](Tests/) 增加可复现用例，覆盖正常交易、取消或失败、重复通知、存读往返和新分支。核对现金、数量、成本、借贷、损益与截止日。新增测试类要从 [Acceptance.Main](Tests/Acceptance.cs) 调用。
5. 同步中文、英文、凭证摘要、导出和支持范围。只有签名证据时写明尚待实机验证。

### 双语与界面

所有新增玩家文字通过 [L.T](Mod/Language.cs) 读取。在 [zh.csv](Localization/zh.csv) 和 [en.csv](Localization/en.csv) 同时增加同名键。每行采用 `key,正文`，首个逗号后是完整值，换行使用字面量 `\n`。两种语言的 `{0}`、`{1}` 等参数索引及次数一致，顺序可变。科目、事项和现金流键分别采用 `a`、`k`、`f` 前缀。翻译表与账务 CSV 的编码和解析规则不同。

分别检查跟随游戏、简体中文和 English。用同一凭证比较两种入口，核对金额、期间、表头、长标签、悬停、折线缺口与返回行为。涉及桌面改动时复测[入口清单](docs/entrances.md)。

## 记录验证结果

实机测试用独立测试档，先备份并记录初始启用状态。保存后退出并重读同一检查点，另取较早的历史档核对未来交易已经消失。测试结束恢复原启用状态。只保留必要的脱敏日志片段，避免将存档、玩家路径、原版程序集、模组数据或个人导出放进项目。

按变更更新[玩家指南](README.md)、[验收进度](docs/README.md)、相关专题与[变更记录](CHANGELOG.md)。实机证据追加到[运行记录](docs/runtime.md)，保留前一构建的结论及局限。可用以下格式记录一次验证。

```text
日期与版本      YYYY-MM-DD，模组版本，游戏版本及 BuildID，构建摘要
范围与环境      R 编号、覆盖表行号，静态 / 离线 / 实机，语言、分辨率和相关模组
前置与动作      测试档日号、关键余额和批次，操作、重载或回档步骤
预期与实得      凭证、余额、物品数量、状态标记，复测命令或日志相对路径
结论与限制      通过 / 失败 / 未触发 / 未测，剩余风险、下一步和测试环境恢复情况
```

## 打包与升级

核对 [manifest.xml](manifest.xml) 的 ID、版本、目标游戏、入口 DLL 与能力声明。游戏换版时重查方法体、时序、场景、动态剧情目标和存档兼容。记录新证据后再扩大适配范围。升级账簿格式时先用旧版样本验证恢复、同日分叉、缺块和写入失败。所有发布检查都使用完整构建。

使用[打包脚本](tools/Package.ps1)重新编译并验证所有项目检查。只在 ZIP 不存在时创建，重复运行逐项校验已存在的 ZIP，不会覆盖不同的构建。

```powershell
pwsh -NoProfile -File .\tools\Package.ps1 -GamePath $game
```

检查 ZIP 顶级只有 `probably_accountant/`，八个文件与本次输出一致。把实际构建日期、包名、摘要、数据格式变化、实测路径和未测增量写入版本记录。重新打包应保留旧产物的身份信息。`dist` 与 `.scratch` 均为本地产物目录。

## 游戏内排版复测

关闭游戏后以 `-ReaderQA -Install` 临时安装测试版，在独立测试档点开一次账本。首次打开时渲染器暂时读取一份 59 个已结日（共 61 天，断档两天）的合成账，逐页切换双语，完成后回到原先页面和语言。检查期间请勿操作或存档。它不会把合成交易写入当前账套，仍使用游戏自身的字体、Canvas 和滚动布局。检查结束在本机日志中搜索 `QA result`，记录页数、文字控件数、`flags` 和 `sourceUnchanged`。看不到汇总或中途关闭窗口不能算通过。

检查覆盖文字越界、截断、金额列边缘、整行点击区域和长页初始滚动位置。日志中 `QA time` 的 `median` 为重绘回调耗时，`canvasMedian` 还包含同步刷新画布，单位为毫秒。比较时使用同一分辨率、游戏版本和页面集合，另需手动查看字号、颜色、图表点选和下拉菜单。关掉游戏后用 `.\build.ps1 -GamePath $game -Test -Install` 覆盖回普通构建。正式打包始终重新编译，不读取检查版或探针 DLL。
