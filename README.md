# 深空当铺：可能是会计 / Probably an Accountant

**0.11.0 试验版 · Windows · Probably Stolen 1.0.1.5（101-REV5）**

模组自动记录店铺交易，睡觉时日结。红本查今天的 T 账，青本看截至昨天的报表。玩家无需录入分录。

[English](#english) · [文档与验收进度](docs/README.md) · [版本记录](CHANGELOG.md) · [开发与发布规范](CONTRIBUTING.md)

![桌角双账本像素图放大预览 · Desk books preview](docs/DeskBooks.png)

## 安装与备份

GitHub 的 **Code → Download ZIP** 只含源码。要从源码生成安装包，请按[构建与打包步骤](CONTRIBUTING.md)使用本机游戏程序集编译。

1. 退出游戏。先将游戏存档与已有的 `ModData\probably_accountant` 目录一起备份。建议先用独立测试档核对。
2. 解压 `ProbablyAccountant-0.11.0.zip`，把整个 `probably_accountant` 文件夹放进游戏目录的 `Mods` 下。确认 `Mods\probably_accountant\manifest.xml` 与 `ProbablyAccountant.dll`、`Localization` 同级。
3. 进入「改装件」启用模组并重启游戏。中途启用会按当前可见资产和负债建账，先前交易无法补录。若已安装本地版本，直接检查启用状态即可。

**降版提醒**　从 0.10 起，已有瓶身分拆的存档带附加成本记录。0.9 可读的旧档能在新版打开，0.9 无法打开已写入新分拆的账簿。回退旧版时请同时还原升级前的游戏存档与模组数据，详见[存档格式](docs/data.md)。

**迁移和回档**　换电脑或手动恢复备份时，存档和模组数据目录要来自同一份备份。较长账簿可能依赖 `ledger/v1`，请勿假定 Steam 已同步这些文件。遇到账簿读取或保存警告，先退出游戏并保留现有文件，再按[数据恢复说明](docs/data.md)检查。卸载时先停用并退出游戏，只移走 `Mods\probably_accountant`。

## 查账

默认打开商店日历的「会计」页签。要换成柜台左侧电话下的两本书，打开任一本，在「政策与设置」点「切换入口」。两种入口使用同一份账。点「语言」可以选择跟随游戏、简体中文或 English。日历目录显示现金、今日凭证数和本周已结净利。默认大字版，点书页上方的「缩小」或「放大」可记住阅读尺寸。

| 想查什么 | 操作 |
| --- | --- |
| 今天的钱去了哪里 | 红本 →「日常 T 账」→ 现金。左借右贷，点击金额行查看凭证。同价商品按批次区分。页脚「无现金收付」可查赠品、投料和租金计提。输入游戏日后按回车，或选日、周、月。 |
| 拾荒与外出 | 同一天连续的零成本拾取、放弃或清台记录会收在一行。点「+ 笔数」查组内原凭证，点「逐笔展开」恢复整页明细。估计、待核和有金额的记录始终分列。 |
| 一笔交易的成本 | 在「日记账」按科目、事项类型、待核或估计标记、现金流类别筛选，可用物品的当前语言名称、原编号、凭证号或摘要搜索。「成本台账」显示含今天的现存批次，可按编号、净额、名称或数量排序，筛选后查看合计，悬停看原编号，点名称看各步成本与整张凭证现金，点账面价值看批次明细、瓶身与内容物、最近五张凭证及本科目今日 T 账。制作各步的成本可能相同，不能相加。超过两页时可输入页码回车直达。 |
| 本周房租够不够 | 青本 →「房租与产权」。看原版报价、现金预留和账上应付，点击某行看付款凭证，点击科目看相应 T 账。此页包含今天，三表截止昨天。付款日补提差额和实际付款分列。 |
| 上周和上月经营情况 | 青本 →「周报与月报」按周或月并排看收入、毛利、净利润和经营现金流。点金额追溯，点周次或月份看三表。点三表金额查科目或现金流明细。「比较同期」按已结天数对比，「比较上期全期」取整个上期。 |
| 指标怎么算 | 点「财务比率」中的指标展开公式，再点分子或分母看来源。平均余额可逐日查期初期末。「现金流折现」有[估值复算示例](docs/valuation.md)。「趋势图」可选「全部已结日」，打开对比看同点差额，毛利率和净利率用百分点。点日期查期末 T 账，返回后仍在刚才的读数。 |
| 留住查询条件 | 「加书签」保存当前查询，点「读书签」恢复。「返回」回到上一层。书签在重新载入账簿时清空。 |

「尚未日结」表示今日仍在营业。点「已核对」「待核」或「记录缺口」可查四项差额、缺失日期、估计和更正凭证。周中和月中显示进度。缺日的合计仅涵盖已有数据。点上期标签查看原因。缺日、天数不等或核对未通过时，三表变动栏显示「—」。估计可与已核对并存。资料缺失或差额待核时部分比率和估值会暂停。详见[会计政策和例题](docs/accounting.md)。

## 导出账务 CSV

在账簿选好期间，点「导出 CSV」。导出全部历史可在「日记账」先点「全部日期」。从期初追溯进入时先点「清除筛选」。导出包含该期间**所有科目和全部事项**，忽略搜索和筛选。日常账簿可包含未结的今天，报表页截至昨天。

Windows 可在资源管理器地址栏粘贴以下路径。成功提示也会给出文件位置。

```text
%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\probably_accountant\exports\
```

文件名含游戏起止日和 UTC 时间。每个借贷组合占一行，同一凭证可有多行。快照等非过账记录的借贷金额留空。末两列单列科目内转移成本和商品毛利，各在凭证首行出现一次。导出只读账簿，生成独立快照，编辑 CSV 不会改账，回档不会重写旧文件。见[27 列字段及核对方法](docs/data.md)。界面翻译表另见 [zh.csv](Localization/zh.csv) 和 [en.csv](Localization/en.csv)。

## 当前口径与限制

- 每周 7 天，4 周为一个 28 天会计月。店铺周租每日计提，付款冲应付，宽限欠款结转。设备按成本及升级支出持有，**不计折旧**。存货减值默认关闭。
- 旧档缺少可靠成本时用可读基础价值估计。多产出制作通常按产物基础价值比例分配实际成本，回收机还会为剩余进度保留等价成本。成本完全缺失时用产出 BASE 估计，部分已知则保留可追踪金额并标待核。可归属的生产用电进入批次，固定电费列经营费用。
- DCF 的默认月折现率为 12%，可在模组设置中调整。至少需要两个完整且已核对的周，再检查收入、自由现金流与模型稳定性。估值不入账。
- 复杂制作、特殊退款、剧情与第三方模组改动仍有覆盖缺口。查阅[经济事项覆盖表](docs/coverage.md)和[实机记录](docs/runtime.md)。源码构建、测试和打包命令见[开发规范](CONTRIBUTING.md)。

[配给站](docs/commissary.md)的可用点数和取得成本分列在「成本台账」。兑换食品券时转为预付款，站内领货按消耗点数分配成本。

制作范围与限制见[生产核对](docs/production.md)。可从销售凭证查看单笔毛利和估计依据，沿批次号打开早期凭证。已接入夜间转换器分摊、按次领用、水培批次、配方和易物合堆、发酵排空和[特殊赠品](docs/story.md)。已有账簿的补录条件见[升级说明](docs/accounting.md#旧版盘点范围的补录)。

## English

**Preview 0.11.0 for Probably Stolen 1.0.1.5 on Windows.** The mod records shop transactions automatically. Open a sale to see its gross profit, estimate notes and earlier vouchers for the same items. Sleep closes the day. The book tracks confirmed deliveries, partial tool use and fermentation across saves. Unexplained differences remain flagged. Daily Books shows live T-accounts. Ledger & Reports shows closed periods through yesterday.

### Install and recover

GitHub’s **Code → Download ZIP** contains source files. [Build from source](#build-from-source) using your local game installation to create an installable mod.

1. Close the game. Back up the save files and any existing `ModData\probably_accountant` folder together. Start with a test save.
2. Extract `ProbablyAccountant-0.11.0.zip` into the game's `Mods` folder. Check that `Mods\probably_accountant\manifest.xml` sits alongside `ProbablyAccountant.dll` and `Localization`.
3. Enable the mod in the mod menu and restart. Enabling mid-run creates opening balances from available assets and liabilities. Earlier trades cannot be reconstructed.

**Downgrades.** Starting in 0.10, the ledger can store a split between a container and its contents. This build reads 0.9 ledgers. Version 0.9 cannot open a ledger containing the new split. Restore the pre-upgrade game save and mod data together before using 0.9 again.

When moving to another computer or restoring a backup, use the save and the mod data folder from the same backup. Long histories may depend on `ledger/v1`. Steam may not sync these files. If a ledger warning appears, exit and preserve the current files before checking the backup. To uninstall, disable the mod, exit and remove only `Mods\probably_accountant`.

### Read the books

Open **Accounts** in the shop calendar. To use the two books below the phone on the left of the counter, choose **Policies → Switch entrance** in either book. Both entrances share the ledger. **Language** cycles through Follow game, Simplified Chinese and English. The calendar shows cash, today's voucher count and net income for closed days this week. **Smaller** and **Larger** save your reading size. Press Enter in the day or search field to run a query.

- In **Daily Books → T-Accounts**, choose an account and a game day, then select Daily, Weekly or Monthly. Debits are on the left and credits on the right. Select a line to see its voucher.
- Consecutive zero-cost pickups, abandoned goods and cleared counter items are grouped by day and source. Select the count to see the vouchers or choose **Show all**. Estimated, flagged and priced entries stay separate. Grouping never changes exports.
- Filter **Journal** by account, event, status or cash flow. Select **Noncash activity** on the Cash T-account for gifts, production and accruals. Search by localized item name, original ID, lot, voucher number or description. **Costs** shows current lots including today's changes. Sort by ID, net book value, name or quantity. Select a name to trace production and sale. Select a book value for the stock card, container and contents split when known, five recent vouchers and the account’s live T-account. Each step can carry the same cost. The cash column covers the entire voucher. Commissary points carry the cost of redeemed stamps. Purchases transfer cost in proportion to points spent. Type a page number and press Enter on long lists. Select the reconciliation status for gaps, estimates and corrections.
- **Rent & property** includes today's activity. Check the current quote against cash, open a rent entry or inspect the T-account. The last day's accrual and the full cash settlement appear separately. Historical balances use the amounts booked at the time.
- In **Ledger & Reports → Report archive**, compare revenue, gross profit, net income and operating cash flow by week or month. Select a period for statements or a number for details. Open a statement amount to inspect the underlying accounts or cash flows. Compare like days or the full prior period. Select the prior label to investigate gaps. Changes require two reconciled periods of equal length.
- Expand a metric in **Ratios** for its formula and select an input for supporting entries or daily averages. In **Charts**, choose **All closed days** or compare a period with the previous one. The change row shows current less prior, in percentage points for margins. Select a date to open its T-accounts. Returning restores the selected point. **Bookmark** and **Recall** keep one query until the ledger reloads. **Back** restores the previous view.

An open day can still change. A partial period may be in progress or lack earlier records. A missing-history warning means totals include only the available activity. Estimates describe the cost basis. Unverified items can affect profit and prevent ratios or valuations from being shown.

### Export CSV

Select a period and choose **Export CSV**. For the full history, first choose **All dates** in **Journal**. Export includes all accounts and events in the selected dates, regardless of filters or searches. Live books can include today. Reports stop at yesterday.

```text
%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\probably_accountant\exports\
```

The filename includes the game days and UTC timestamp. Group paired lines by voucher number within each export. Nonposting records have blank debit and credit cells. The last two [columns](docs/data.md) show transfers within one account and gross profit on goods sold, once per voucher. Exports are independent snapshots. Editing them cannot change or restore the ledger. Rollbacks leave older exports intact. The [English](Localization/en.csv) and [Chinese](Localization/zh.csv) interface files are separate.

### Accounting and limitations

Weeks contain 7 days and accounting months contain 4 weeks. Weekly rent accrues daily. Payments clear rent payable and grace carries arrears forward. Equipment carries cost and upgrades with **no depreciation**. Inventory write-downs default to off.

Opening stock without reliable costs uses flagged base value estimates when available. Most multi-output recipes allocate actual costs by relative output base value. The recycler retains a share for unfinished work. Missing costs use output BASE estimates. Partial costs keep the known amount and a warning. Traceable production power enters the batch. Fixed power service is an operating expense.

DCF uses an adjustable monthly discount rate of 12% by default. It requires at least two complete, reconciled weeks and a stable cash flow history. The calculation shows sample estimates, reinvestment, cash reserves and present values. Valuations create no postings. Complex production, refunds, story events and modded transactions have remaining gaps. See the [coverage matrix](docs/coverage.md), [test record](docs/runtime.md) and [build guide](CONTRIBUTING.md) in Chinese.

### Build from source

Run the following commands in PowerShell 7 at the project root. Replace the example path with your game folder. The build uses the local game assemblies and writes to `dist\probably_accountant`. With the game closed, add `-Install` to the build command to copy the result to the game's Mods folder.

```powershell
$game = 'F:\SteamLibrary\steamapps\common\Probably Stolen'
.\build.ps1 -GamePath $game -Test
pwsh -NoProfile -File .\tools\VerifyHooks.ps1 -GamePath $game
pwsh -NoProfile -File .\tools\VerifyLocales.ps1
pwsh -NoProfile -File .\tools\VerifyDesk.ps1
pwsh -NoProfile -File .\tools\VerifyDocs.ps1
```

For a local ZIP, follow the [packaging steps](CONTRIBUTING.md#打包与升级). The diagnostic `-Probe` and `-ReaderQA` builds live in separate folders under `.scratch/`.
