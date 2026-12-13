# 深空当铺：可能是会计 / Probably an Accountant

**0.33.0 试验版 · Windows · Probably Stolen 1.0.1.5（101-REV5）**

模组自动记录店铺交易，睡觉时日结。红本查今天的 T 账，青本先看本周已结的盈亏和现金变化。周初就看今天的钱和上周小结。玩家无需录入分录。点击收款、付款、余额或盈亏就能看明细。制作与拆解可按批次追溯，交付不明时会标出估算。

[English](#english) · [文档与验收进度](docs/README.md) · [版本记录](CHANGELOG.md) · [开发与发布规范](CONTRIBUTING.md)

![桌角双账本像素图放大预览 · Desk books preview](docs/DeskBooks.png)

## 安装与备份

GitHub 的 **Code → Download ZIP** 只含源码。要从源码生成安装包，请按[构建与打包步骤](CONTRIBUTING.md)使用本机游戏程序集编译。

1. 退出游戏。先将游戏存档与已有的 `ModData\probably_accountant` 目录一起备份。建议先用独立测试档核对。
2. 解压 `ProbablyAccountant-0.33.0.zip`，把整个 `probably_accountant` 文件夹放进游戏目录的 `Mods` 下。确认 `Mods\probably_accountant\manifest.xml` 与 `ProbablyAccountant.dll`、`Localization` 和 `Reports` 同级。
3. 进入「改装件」启用模组并重启游戏。中途启用会按当前可见资产和负债建账，先前交易无法补录。若已安装本地版本，直接检查启用状态即可。

**降版提醒**　从 0.10 起，已有瓶身分拆的存档带附加成本记录。0.9 可读的旧档能在新版打开，0.9 无法打开已写入新分拆的账簿。回退旧版时请同时还原升级前的游戏存档与模组数据，详见[存档格式](docs/data.md)。

**迁移和回档**　换电脑或手动恢复备份时，存档和模组数据目录要来自同一份备份。较长账簿可能依赖 `ledger/v1`，请勿假定 Steam 已同步这些文件。遇到账簿读取或保存警告，先退出游戏并保留现有文件，再按[数据恢复说明](docs/data.md)检查。卸载时先停用并退出游戏，只移走 `Mods\probably_accountant`。

## 查账

默认打开商店日历的「会计」页签。要换成柜台左侧电话下的两本书，打开任一本，在「设置与说明」点「桌角双账本」。两种入口使用同一份账。语言可直接选跟随游戏、简体中文或 English。日历目录显示现金、今日凭证数和本周已结净利。周初会注明上周净利。默认大字版，点书页上方的「缩小」或「放大」可记住阅读尺寸。

| 想查什么 | 操作 |
| --- | --- |
| 第一次用，从哪里开始 | 「设置与说明」→「新手指南」。选一个问题，点整行打开账页。选「成本与房租」看简答，点一项再看算法。「进阶设置」可调减值和月折现率，各存档在下次日结时使用，历史金额不变。 |
| 今天收了多少，还剩多少 | 红本顶部看收款、付款、手头现金和未结盈亏。点金额直接查明细。在总 T 账或经营简报首页直接选今天、昨天、本周、上周、本月或上月。点日期旁的「+」可输入具体日号、前后翻页或切换日周月。 |
| 新的一周或一个月刚开始 | 青本上半页看今天，夜费和租金是预计数。下半页回顾上周。月初选「本月」可同时看上月回顾，选「上月」直接进上月简报。点上期金额只查那段时间。刚开始记账时会有简短指引。 |
| 有收款，为什么还亏钱 | 青本 →「经营简报」先看「盈亏怎么算」。点「算上今天」预览本周或本月的未结业务，再点「只看已结账」切回。点已售商品成本，显示每笔成本对利润的影响。再看「为什么现金不同」，点库存、房租等调整追到原交易。 |
| 今天买了什么，钱从哪里出 | 红本 →「日常 T 账」默认选「总 T 账」。按发生顺序逐行列借贷，例如现金买货 30，左边借商品 30，右边贷现金 30。一笔销售的收款与成本会放在同一页，只有单张超过五行的凭证才会跨页。点整行任意位置查原凭证。只有一笔没涉及金额的事件时，表下直接显示物品与原因，点它就能看到原凭证。可选日、周、月，或切换到单一科目查对方科目和余额。在现金账点「无现金收付」查赠品、投料和租金计提。 |
| 拾荒与外出 | 当天还没有金额分录时，红本先列最近三组记录。点「看借贷余额」查看完整 T 账。第一笔金额入账后直接显示借贷。同一天连续的零成本拾取、放弃或清台记录会收在一行。点「+ 笔数」查组内原凭证，点「逐笔展开」恢复整页明细。日终盘点另成一组。点进组内可以对照每件的金额、计价依据和对应凭证。 |
| 一批成品花了多少钱 | 从交易明细点投料或完工，查看制作成本单。点完工单上的投入看原凭证，再点具体材料查截至当时的记录。分摊后的成品已含投料和用电，两边的金额不要相加。点「看借贷分录」可切回分录。 |
| 一笔交易的成本 | 打开「交易明细」→「筛选」，按科目、事项类型、待核或估计标记、现金流类别筛选，可用物品的当前语言名称、原编号、凭证号或摘要搜索。「库存成本」显示含今天的现存批次，可按编号、净额、名称或数量排序，合计覆盖筛选结果的所有页。单件显示类别，多件显示单位成本，有减值时显示抵减和净额。悬停看原编号，点名称看各步成本与整张凭证现金，点右侧看批次明细、瓶身与内容物、最近五张凭证及本科目今日 T 账。制作各步的成本可能相同，不能相加。四页起可去首页或末页，八页起也可输入页码回车直达。 |
| 本周房租够不够 | 红本 →「房租与买店」。红本首页分开显示现有现金够不够交租、今晚扣完服务费还剩多少。点「查看租约」看交租前几晚的合计、交租时和当晚预计余款或缺口。若现金不足并已解锁宽限，会提示可以找房东。白天参考昨晚实付，关店后优先使用本晚报价。昨晚没扣服务费时先按现有现金算房租。付租或获宽限后，点该行直达凭证，今晚只估服务费。点「昨晚账单」查计算依据。从历史简报进入时，可点「回到本周」查看现行合同。付款日补提差额和实际付款分列。 |
| 上周和上月经营情况 | 青本 →「周报与月报」。周月合看时一页一个月，月报已含下方各周。先看盈亏，再看收入、毛利和经营现金流。点期间看简报，点金额看对应交易，点右侧「三大报表」查报表。点三表中的科目查本期，点上期金额查上期。利润表直达交易，资产负债表点单个科目查 T 账。点「显示全部科目」可查看空行，统一导出一直保留完整报表。默认按相同天数比较。选择「对比完整上期」看整个上期，再选「改比相同天数」切回。 |
| 指标怎么算 | 展开「更多报表」可查三表、总账、比率和估值。点「财务比率」中的一行，看每卖出 100 能留下多少、库存够卖几天等解释。再点毛利、收入等金额看来源。点日均余额查每天的期初和期末，再点金额看当天账户，点凭证号看日结。「趋势图」点「看全部走势」，可逐日查看或按周汇总。标 * 的周只含部分天数。只有一组读数时看横条，实心是本期，空心是上期。选择「对比上期」看同点差额，毛利率和净利率用百分点。悬停预览、点图固定。点「看这笔数据」查日或周简报，点日期看期末 T 账。点列名可以只看一条线，再点恢复。多色交替的线表示两端数值都重合。 |
| 店铺值多少 | 青本 →「更多报表」→「店铺估值」。点保守、基准或乐观金额看未来八周预测和[估值算法](docs/valuation.md)。没有估值时，先看缺几天、哪段记录有问题或经营还差多少。点日期看周报，点销售收入查交易，点自由现金流查利润怎样变成现金。 |
| 昨天关店时留下什么 | 今天还没发生金额变动时，红本直接列出昨天的盈亏、现金变化和日结单。影响盈亏的项目按绝对金额排序，超过四项时单列前三项，剩余合计一行。点单笔看凭证，点合计看对应明细。平时可点「昨天」→「日结单」，对照现金、库存和未付房租的期初、变化与期末。点一行查对应的账。月末还可直接看结转凭证。 |
| 留住查询条件 | 打开「书签」，点「加书签」保存当前查询，点「读书签」恢复。「返回」回到上一层。书签在重新载入账簿时清空。 |

如果第 2 天才装模组，首周会写「已记 6 天」，首月会写「已记 27 天」。建账前的天数不补零。真正缺日会提示「记录缺口」。

日结后报表直接显示收入、净利和期末现金。系统自动比对余额，点状态可看盘点调整、现金差额和成本不全的原因。点类别可直接查看相关凭证。同一批原料的成本缺失可能影响后续制作和销售，笔数不代表漏记了多少次收付款。今天未结时，日常 T 账仍会更新。缺日或天数不等时不计算两期差额。日结齐全但成本或来源不明时，按账面数显示暂计金额和能计算的比率。估值仍需可靠的整周数据。详见[会计政策和例题](docs/accounting.md)。

## 统一导出账簿和报表

在任一本账右上角点「统一导出」。每次点击只保存一个文件。

| 想做什么 | 选择 |
| --- | --- |
| 在电脑上查完整账本 | 「全账 Excel」生成一个带目录的 `.xlsx`。23 张工作表含简报、三表、总 T 账、明细、周月报、比率、估值、趋势、租金和制作成本等。点目录里的表名可跳转。只查选定日期时选「本期 Excel」。 |
| 阅读或打印财务报告 | 「双语财报 PDF」或「全账双语 PDF」生成[七页财报](docs/data.md#双语财报-pdf)，中英同页。从封面目录可跳转到三大报表、第 5 页的 12 项财务比率、第 6 页的四张折线图和第 7 页的附注。三表和比率有上期数据时并列展示。游戏账簿未经审计。 |
| 只要凭证流水 | 「凭证 CSV」沿用 27 列，适合自行筛选和分析。 |

PDF 中的比率按实际期间计算，不做年化，算不出时会说明原因。折线图只看本期。28 天以内每天一个点，超过 28 天自动分组。营业收入、净利润和经营净现金流按组加总，期末现金取每组最后一天的余额。缺日或重建期初的组会断线，实际为零时仍画出数据点。

成功后点「复制文件夹路径」，在 Windows 资源管理器的地址栏粘贴。也可从以下目录找回以前的导出。

```text
%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\probably_accountant\exports\
```

导出包含所选日期的全部记录，忽略搜索、筛选和分页。简报和明细可含今天，正式报表以日结为准。只选未结的今天时，Excel 保留今日流水与可用的昨日余额。「昨天财报 PDF」单独取昨日已结数据。库存及合同为导出当日快照。以前的导出独立保留，编辑文件不会改账。见[工作表与凭证列说明](docs/data.md)和界面词表 [zh.csv](Localization/zh.csv)、[en.csv](Localization/en.csv)。

## 当前口径与限制

- 日终实物盘点和储能变化在简报中与现金收付分开。点「日终库存调整」查看盘盈、盘亏或余电依据。点销售凭证可区分已结转部分成本和完全没有成本分录的情形。未查明的现金差额单列。
- 每周 7 天，4 周为一个 28 天会计月。店铺周租每日计提，付款冲应付，宽限欠款结转。设备按成本及升级支出持有，**不计折旧**。存货减值默认关闭。
- 旧档缺少可靠成本时用可读基础价值估计。多产出制作通常按产物基础价值比例分配实际成本，回收机还会为剩余进度保留等价成本。成本完全缺失时用产出 BASE 估计，部分已知则保留可追踪金额并标待核。可归属的生产用电进入批次，固定电费列经营费用。
- DCF 的默认月折现率为 12%，可在模组设置中调整。至少需要两个完整且已核对的周，再检查收入、自由现金流与模型稳定性。估值不入账。
- 复杂制作、特殊退款、剧情与第三方模组改动仍有覆盖缺口。查阅[经济事项覆盖表](docs/coverage.md)和[实机记录](docs/runtime.md)。源码构建、测试和打包命令见[开发规范](CONTRIBUTING.md)。

[配给站](docs/commissary.md)的可用点数和取得成本分列在「成本台账」。兑换食品券时转为预付款，站内领货按消耗点数分配成本。

制作范围与限制见[生产核对](docs/production.md)。可从销售凭证查看单笔毛利和估计依据，沿批次号打开早期凭证。已接入夜间转换器分摊、按次领用、水培批次、配方和易物合堆、发酵排空和[特殊赠品](docs/story.md)。已有账簿的补录条件见[升级说明](docs/accounting.md#旧版盘点范围的补录)。

## English

**Preview 0.33.0 for Probably Stolen 1.0.1.5 on Windows.** The mod records shop transactions automatically. Open a sale to see its gross profit, estimate notes and earlier vouchers for the same items. Sleep closes the day. The book tracks confirmed deliveries, partial tool use, fermentation and verified night salvage across saves. Select a total for its underlying transactions. Unexplained differences remain flagged. Daily Books shows live T-accounts. Ledger & Reports opens with this week’s closed shop results. On the first day of the week, it shows today’s money above last week’s results.

### Install and recover

GitHub’s **Code → Download ZIP** contains source files. [Build from source](#build-from-source) using your local game installation to create an installable mod.

1. Close the game. Back up the save files and any existing `ModData\probably_accountant` folder together. Start with a test save.
2. Extract `ProbablyAccountant-0.33.0.zip` into the game's `Mods` folder. Check that `Mods\probably_accountant\manifest.xml` sits alongside `ProbablyAccountant.dll`, `Localization` and `Reports`.
3. Enable the mod in the mod menu and restart. Enabling mid-run creates opening balances from available assets and liabilities. Earlier trades cannot be reconstructed.

**Downgrades.** Starting in 0.10, the ledger can store a split between a container and its contents. This build reads 0.9 ledgers. Version 0.9 cannot open a ledger containing the new split. Restore the pre-upgrade game save and mod data together before using 0.9 again.

When moving to another computer or restoring a backup, use the save and the mod data folder from the same backup. Long histories may depend on `ledger/v1`. Steam may not sync these files. If a ledger warning appears, exit and preserve the current files before checking the backup. To uninstall, disable the mod, exit and remove only `Mods\probably_accountant`.

### Read the books

Open **Accounts** in the shop calendar. To use the two books below the phone on the left of the counter, choose **Settings & help → Desk books** in either book. Both entrances share the ledger. Choose Follow game, Simplified Chinese or English directly. The calendar shows cash, today's voucher count and net income for closed days this week. **Smaller** and **Larger** save your reading size. Press Enter in the day or search field to run a query.

- **On the first day of a week or month**, check today’s cash and estimated bills at the top. Select a figure below for its previous-period details. Choose the month view on day 29 for the first month’s results. First-time users get a guide in place of missing history. If the book opens on day 2, the first week shows six days of activity. Missing days after opening are flagged separately.
- Before the first monetary posting, **T-accounts** shows today's recent records, including free pickups and items left behind. Select **Show balances** for the full T-account. It appears automatically once a transaction posts an amount.
- **Settings & help → Quick guide** takes you to the page that answers each question. Expand a row in **Costs & rent** to see how amounts are calculated. **Advanced** sets write-downs and the monthly discount rate. All slots use these settings at their next close. Existing results stay unchanged.
- **Shop results** opens with profit and its components. Choose **Include today** on the current week or month, then **Closed days only** to switch back. Select a cost to see each voucher’s impact on profit. Choose **Why cash differs** to trace changes in stock, unpaid rent and other adjustments. Use **More reports** for statements, the trial balance, ratios and DCF.
- **Daily Books** shows live cash in, cash out, cash on hand and profit so far. Select a figure for its sources. On the main T-account and shop results pages, choose today, yesterday, this or last week, or this or last month. Use the date marked **+** to enter a day or browse earlier periods.
- **Daily Books → T-Accounts** opens the **General T-account** in posting order. A cash purchase of 30 shows a debit of 30 to goods on the left and a credit of 30 to cash on the right. Select either side for the same voucher. Collections and costs for the same sale stay together. Only vouchers longer than five lines span multiple pages. Choose a day, week or month, or switch to a single account to see its balances and counterparties.
- Consecutive zero-cost pickups, abandoned goods and cleared counter items are grouped by day and source. Select the count to see the vouchers or choose **Show all**. Day-end counts form a separate expandable group. The exports keep all individual records.
- Open a production entry to see its materials, power and outputs. Select an input on a completion to open its voucher, then select a material to trace it up to that point. Output costs already include those inputs. **Show postings** opens the debits and credits.
- A single event with no debit or credit lines appears below the general T-account. Select it for the original voucher. Confirmed free items lost to theft show zero cost.
- In **Transactions**, open **Filters** to narrow entries by account, event, status or cash flow. Select **Noncash activity** on the Cash T-account for gifts, production and accruals. Search by localized item name, original ID, lot, voucher number or description. **Stock costs** shows current lots including today's changes. Sort by ID, net book value, name or quantity. Totals include all matching pages. Single units show categories, bulk lots show unit costs and written-down stock shows the deduction and net amount. Select a name to trace production and sale. Select the right side for the stock card, container and contents split when known, five recent vouchers and the account’s live T-account. Each step can carry the same cost. The cash column covers the entire voucher. Commissary points carry the cost of redeemed stamps. Purchases transfer cost in proportion to points spent. First and Last appear from four pages. From eight pages you can also enter a page number. Select the balance status to inspect gaps, estimates and corrections.
- **Rent & property** follows the selected date. The live book shows the rent date and how much you can cover now. The home page separates rent coverage from tonight's costs. Select **View lease** for the nights until rent, the projected balance at payment and the balance after that night's services. If cash is short and grace is unlocked, the page explains how it works. After payment or a deferral, select the rent row to open its voucher. The estimate uses last night's payment during trading and prefers the current quote after closing. If no service payment was recorded last night, it does not repeat an earlier bill. After payment the estimate covers services only. The settings and export notes show the rent paid today, even when next week’s price has changed. **Last bill** opens the invoices. Check the current quote against cash, open a rent entry or inspect the T-account. The last day's accrual and the full cash settlement appear separately. Historical balances use the amounts booked at the time.
- Before today’s first monetary entry, the red book shows yesterday’s profit, cash change and daily close. The largest contributions to profit appear first. With more than four items, the fourth line combines all items after the top three. Select an amount to see the voucher or its contributing transactions. Later, choose **Yesterday**, then open the closing voucher. See how cash, stock, rent due and any debt changed from opening to closing. Select a row for the underlying accounts. On the last day of a month, you can also open the month-end transfer.
- In **Ledger & Reports → Report archive**, compare revenue, gross profit, net income and operating cash flow by week or month. The combined view keeps a month and its weeks together. Select a period for shop results, an amount for its transactions or **Statements** on the right for the three reports. Select a row for the current period or its prior amount for the earlier dates. Income statement rows open the transactions and individual balance sheet accounts open their T-accounts. **Show all rows** reveals inactive lines. The export always includes the full statement. Compare like days or the full prior period. Select the prior label to investigate gaps. Changes require two equal periods with no missing days. Provisional changes are labelled.
- Under **More reports → Shop value**, select a conservative, base or optimistic estimate for the assumptions and eight weekly projections. When an estimate is unavailable, check the earliest possible close, the affected dates or the actual cash shortfall. Select a week for shop results, sales for transactions or free cash flow to see how it was calculated.
- Select a row in **Ratios** for a plain explanation using your figures, such as how much you keep per 100 in sales. Select an input like gross profit or sales for supporting entries or daily averages. On the daily breakdown, select a balance for that day’s accounts or the voucher ID for the closing entry. In **Charts**, select **By day** or **By week**, then **Compare prior**. One observation uses bars on a shared zero axis. Solid bars show this period, outlines show the prior period. Select a bar for the closing T-accounts. Choose **Full history** for the entire ledger. An asterisk identifies weeks with fewer than seven selected days. The change row shows current less prior, in percentage points for margins. Hover to preview and click the plot to keep a reading. Select **Reading details** for daily or weekly results, or select a date for closing T-accounts. Select a heading to show a single curve, then select it again to restore all. Alternating colors indicate lines that coincide. Returning restores the selected point and curve. **Bookmark** and **Recall** keep one query until the ledger reloads. **Back** restores the previous view.

Statements show sales, net profit and closing cash automatically. Select the status to see the reasons for any differences. Totals exclude missing days. When all days are present, ratios based on uncertain costs or unclassified entries are marked provisional. The valuation still requires reliable weekly data.

### Export books and reports

Choose **Export** in either book. Each button saves one file. Use **Copy folder path** to find it in File Explorer.

- **Full Excel** or **Period Excel** saves a formatted workbook with 23 sheets. Select a sheet name on the contents page for shop results, statements, T-accounts, weekly and monthly results, ratios, DCF, trends, rent, inventory or production costs.
- **Bilingual PDF** or **Full bilingual PDF** saves a seven-page report in Chinese and English. Use the cover links to open the three statements, 12 financial ratios on page 5, four line charts on page 6 or notes on page 7. The statements and ratios include prior figures when available. These game accounts are unaudited.
- **Journal CSV** keeps the original 27-column layout.

The PDF shows non-annualized ratios and explains any missing values. Charts cover the current period only, with one point per day for periods of up to 28 days. Longer periods use groups of days. Revenue, net income and net cash from operations are totals for each group. Closing cash is the balance on its last day. Groups with missing days or rebuilt opening balances leave gaps in the lines. Actual zeros still appear as points.

```text
%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\probably_accountant\exports\
```

Filters and folded rows never remove entries from the selected dates. The journal and results include open entries. Statements use closed days. If only today is selected, **Today Excel** includes live vouchers and any previous closing position. **Prior day PDF** covers yesterday. Stock and terms are snapshots taken at export. Edits to these files cannot change the book. A rollback leaves old exports in place. See the [file guide](docs/data.md) and separate [English](Localization/en.csv) and [Chinese](Localization/zh.csv) translations.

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
