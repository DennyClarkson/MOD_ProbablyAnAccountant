# 店铺日历、日结与存档边界

**核查范围**　2026-12-12，Steam 应用 4348910，本地 `appmanifest_4348910.acf` 的 BuildID 为 `27316719`。只读取安装目录中 `Probably Stolen_Data/Managed/Assembly-CSharp.dll` 的元数据和方法体，SHA-256 为 `7736DA3FF7D3278D7EEA21E7205D1B19FEF173643C4F86CAD034C829B9997D6D`。下文的 IL 偏移用于复核此构建。未在这项静态核查中运行游戏或读取玩家存档。下述独立测试使用合成数据和内存文件。

**已实施的接入点**　正常过夜时，在睡前记录营业日 D，在 `PlayerStore.BeginDay()` 入口完成 D 日结。在 `PlayerStore.SaveGame()` 入口核对 D+1 日初变动并暂存检查点。新局首次保存只建期初。恢复旧档时在 `OnGameLoadedInit` 清空旧状态，在 `OnGameLoadedLate` 按该档检查点重建。实测证据见[运行验证](runtime.md)、[原型日志](P0.log.txt)及[集成日志](integration.log.txt)。

## 日期和报表

| 本地证据 | 可用结论 |
| --- | --- |
| `PlayerStore..ctor` 00b0–00b1、`StartNewGame` 00ec–00f7、`StoreStation.StartDay` 0000–0014 | 默认 `startingDay = 1`。开局把它写入 `StoreStation.dayCounter`，此后每日先加 1，再触发 `OnDayStart`。可读取 `StoreStation.GetDayCounter()`，未初始化时返回 0，应等待有效日号。 |
| `StoreCalendar.Update` 00b9–00d2 和 `GetDayOfWeek` 0000–009c | 原版显示日号和星期，日号除以 7 的余数 1 代表周一，0 代表周日。 |
| `AdvCalendarUIManager.Init` 0012–0045 和 `OpenUI` 001a–00b0 | 原版创建 14 格，从本周一填到下周日，随周滚动。两周的可见范围不能用来定月界。 |
| 在该程序集全部类型及嵌套类型中查找 `StoreDate` 成员引用，核查 `TurnManager.GetMonths/GetDays/GetHours/GetMinutes` | `StoreDate.AdvanceDay` 内部使用公历加一天，但没有找到该类型之外的直接调用。另一个 `TurnManager` 从回合数推月，与店铺日号没有已确认的映射。尚无证据支持原生店铺月长或公历起始日。 |

对于 D ≥ 1，周首日为 `D - ((D - 1) % 7)`。D=7 时本周累计取 1–6 日，D=8 时尚无已结账日，若第 7 日已完整核对，可以展示其日终余额和上周报告。第 7 日若缺失，应直接展示缺口。会计月按约定从第 1 天起固定为 4 个完整游戏周（28 天），第 28 天月末结转，第 29 天进入新月。周、月报按各自范围独立查询，经营发生额不含结转。

## 从关店到晨报

下表列出普通流程的调用顺序。钩子名称参见[官方钩子表](https://github.com/dragonpan2/probably-stolen-modding/blob/1d0a0f8de64002b4e82985c6d708ae22564a03d5/ModdingGuide.zh-CN.md#L567-L584)。

| 顺序 | 本地路径与 IL 偏移 | 对账含义 |
| --- | --- | --- |
| 1　关店 | `StoreShutterButton.EndAndClose` 000d、0032、00a8、0140 | `OnShutterClosedEarly` → 移除桌上非自有物品 → `PlayerStore.EndDay` 清理顾客队列并更新服务报价 → `OnShutterClosedLate`。实际服务费尚待扣除。 |
| 2　确认结束当天 | `EndOfDayUIManager.OnEndDayButtonClick` 0067–0088 → `StoreUIManager.BlackScreenSequence` | 注册黑屏中与黑屏结束后两个回调。前者先强制关门和关闭界面，再调用 `EndNight`。点击时显示的保存提示不能用作提交凭据。 |
| 3　夜间开始 | `PlayerStore.EndNight` 0016–008b | 遣散顾客、`RunStats.OnDayEnded`、`OnGoingSleepEarly`、转换器夜间取能、反应堆夜间处理、更新供电状态、第一轮物品 `onCycleEndEarlySlotItemFunc`。生产相关处理可能早于扣款。 |
| 4　实际扣款 | 同方法 00e6–017b | 对每项已解锁、正在使用的服务，直接从 `playerCash` 减去 `StoreService.cost`，紧接着调用 `RunStats.OnServicePaid(string serviceId, int cost)` 并设置冷却。只监听现金增减方法会漏记。服务明细与现金差额不可重复入账。 |
| 5　夜间服务及物品处理 | 同方法 017b–0318，另见 `PlayerStore/<>c.<EndNight>b__313_0/1/2` | `OnHandlingNightlyServicesEarly` → 服务、保险与可能的失窃、夜间进食等 → `OnHandlingNightlyServicesLate` → 健康、清理、化学模拟 → 料斗窗口 1 → 物品普通轮 → 窗口 2 → 物品晚轮 → 窗口 3 → 冷藏效果到期处理 → `OnGoingSleepLate`。两次服务钩子都在服务扣款之后，且晚钩子仍早于后两轮物品处理。 |
| 6　跨日 | `EndOfDayUIManager/<>c__DisplayClass27_0.<OnEndDayButtonClick>b__0` 0045–009d | `EndNight` 返回后调用 `StoreEventManager.OnDayEnd`，再调用 `PlayerStore.BeginDay` 和教程日初逻辑。日末事件仍在睡眠晚钩子之后。 |
| 7　日初 | `PlayerStore.BeginDay` 000a–0051 | `StoreStation.StartDay` 增日并处理新日事件、订单等，再递减租期计数，处理错标销售声誉、多个新日回调和分红公告。倒计时或公告本身不能证明付款或收款。 |
| 8　尝试保存 | 上述黑屏回调 `b__0` 00a2–00ef | 反应堆爆炸和满足条件的 AUG 终局会提前返回，普通路径才进入 `PlayerStore.SaveGame()`。 |
| 9　晨报 | 黑屏后回调 `b__1` 0000–002e、`StartOfDayUIManager.OpenUI` 0000–0029 | 非终局时 `OnWakingUpEarly` → `ShowMorningReport` → 成就检查 → `OnWakingUpLate`。此时已错过本次写档。`InitPanel` 0220–0258 另有执行并清空 `nightlyAction` 的逻辑，需留意扩展引入的存档后变化。 |

**当前归属规则**　[Main.Sleep](../Mod/Main.cs) 在 `OnGoingSleepEarly` 记录 D。到 `BeginDay` 入口，原版已处理日末事件，`CloseDay` 核对睡眠日、账簿日与游戏日，处理租金、库存盘点与现金差额，再调用 [Book.Close](../Core/Posting.cs) 封存 D 并把账簿日期推进至 D+1。随后原版推进游戏日期。日初新交易进入未结的 D+1。在 `SaveGame` 入口再核对日号和现金，暂存包括未结交易的检查点。无法归属的现金差额进待核，不以净变动推断销售。原型首夜没有生产机器，三轮物品处理的内部顺序来自静态核查。

## 建账、写档与回档

- **新局**　`EmporiumEntry.Start` 0bf2–0c1b 依次调用开局、天赋前置、发放物品、跳过教程处理、天赋处理和 `InitialSave`。`OnNewGameStarted` 位于发放物品阶段的 `NewGameData.GivePerkStartingItems` 00c2，随后仍可能补发物品。`PlayerStore.InitialSave` 0000–0022 分配槽位和 `runID`，0073 调用 `SaveGame`。首次保存入口适合取完整期初，不能生成第 0 日日结。
- **原版写入**　`PlayerStore.SaveGame` 0033–01bc 编码库存，0290 调用带重试的原版流程，回调 `<SaveGame>b__0` 0014–0024 轮换历史并调用 `WriteSlotFile`。后者 0018–0034 依次写入 `playerStore`、`storeStation` 并保存。模组只需在编码前同步随档数据，无需直接调用原版文件读写。
- **失败路径**　`SaveGame` 029a–0338 对锁定等失败可能恢复历史并继续，也可能尝试重写。黑屏协程 `MoveNext` 00ed–0125 对黑屏中回调异常记录后仍可继续。方法正常返回、出现晨报或内存键回读成功，都不能单独证明写盘成功。
- **载入**　`PlayerStore.LoadGame` 0060 先触发 `OnGameLoadedInit`，0071、0082 才分别恢复 `PlayerStore` 和 `StoreStation`，0105 触发 Early，01dc 触发 Normal，01f7 起恢复各库存及物品特性，0597 触发 Late。尽管指南称 Init 起即可读取，目标构建中此时尚未完成反序列化。实现中 Init 清理旧局缓存，Late 恢复或重建账簿并核对现金。同日恢复的批次来自检查点，常规实物盘点安排在下一次日结。读档后如有夜报，`EmporiumEntry.Start` 0bcf–0beb 直接调用 `ShowMorningReport`，这条路径没有唤醒钩子。

## 官方接口与容量

[保存模组数据](https://github.com/dragonpan2/probably-stolen-modding/blob/1d0a0f8de64002b4e82985c6d708ae22564a03d5/ModdingGuide.zh-CN.md#L731-L765)建议把随档数据控制在几 KB。这个数量级是使用建议。本次静态核查未发现精确字节上限，`ModHelper.SetModData` 本身也未见长度判断。已验证合成账本的分块往返与内存耗时，大体量账簿仍需实机测量。

- `ModHelper.SetModData(modId, key, value)` 写入当前局字符串字典，返回 `void`。`GetModData(modId, key, fallback)` 读取。主菜单无有效局时不要写入。禁用模组后原键可能保留，应比较检查点日号与实际载入日号，识别停用缺口。
- [模组数据文件辅助方法](https://github.com/dragonpan2/probably-stolen-modding/blob/1d0a0f8de64002b4e82985c6d708ae22564a03d5/ModdingGuide.zh-CN.md#L1747-L1770)支持 `ModHelper.WriteModDataFileText` 和 `ReadModDataFileText` 等。使用自身 ID 和相对路径，无需申请 `files`。文件夹按模组共享，不能假定随槽位回滚或随云存档同步。该构建的文本写入会覆盖同名文件，读取缺失文件返回 `null`。
- 官方生命周期钩子未提供专用保存前事件。当前实现使用[静态指定原版方法的 Harmony Prefix](https://github.com/dragonpan2/probably-stolen-modding/blob/1d0a0f8de64002b4e82985c6d708ae22564a03d5/ModdingGuide.zh-CN.md#L1852-L1900)，目标为 `PlayerStore.SaveGame`。仅同步自身状态，异常不得阻止原版保存。遵守[能力限制](https://github.com/dragonpan2/probably-stolen-modding/blob/1d0a0f8de64002b4e82985c6d708ae22564a03d5/ModdingGuide.zh-CN.md#L1718-L1723)，不调用或修补 `SaveFiles`。

### 检查点格式 v1

[Storage.cs](../Core/Storage.cs) 实现两种根对象存放形式。备份、恢复分支和二进制字段顺序见[数据格式与恢复](data.md)。每个检查点由根对象的 SHA-256 标识。根对象包括局标识、日期、会计参数、批次成本、日记账长度及其完整内容或有序分块摘要。相同局、相同日期的不同历史有各自的根摘要。分支按内容区分，检查点可独立恢复，无需追溯父链。

- 不超过 1,024 条的账本先尝试整本压缩，GZip 结果至多 2,250 字节时，版本、摘要和 Base64 一起存入随档键。总计最多 3,070 个 ASCII 字符。
- 超出时按 256 条凭证分块，文件名为 `ledger/v1/<SHA-256>.gz`。根对象仍可内联，超过同一压缩阈值则只保存 69 字符的版本和摘要。写入新块后回读校验，已有块校验通过后复用。单块与根对象各自限制解压后 32 MiB。这些限值都是模组自身的选择。
- 载入只跟随当前存档的引用，校验摘要、局标识、顺序和分录索引。缺失或损坏时，模组保留原键、显示警告并锁定检查点写回。若使用了外部文件，跨设备迁移需同时携带本模组的 `ledger/v1` 目录。旧分支可能依赖历史块，因此当前不自动删除文件。

[StorageTests.cs](../Tests/StorageTests.cs) 在本机 .NET Framework 下以合成账本测试，2 条记录随档 286 字符、601 条记录随档 386 字符及 3 个外部块、大状态（502 个批次）随档 69 字符。重复保存、同日分叉回滚、跨局拒绝、缺失或损坏、写入未生效和不合法路径测试通过。这些数字随数据内容与压缩实现变化，不能推定游戏内实际 I/O 用时。

### 合成账本的内存基准

2026-12-12 在 Windows 11 x64 10.0.26300、Intel Core Ultra 9 290HX Plus、.NET Framework 4.8 系列（CLR 4.0.30319.42000，64 位）、Roslyn Release 编译下运行 `StorageTests.Measure`。两组均从 1,000 信用点开始，每天购买 10 件不同批次的商品并逐件售完，再加一条模拟日结记录。每项预热 2 次，取随后 15 次耗时中位数。

| 模拟日数 | 凭证数 | 随档 ASCII 字符 | 外部文件数 | 外部总字节 | 首次保存 | 重复保存 | 读取及重建索引 |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 7 | 148 | 2,202 | 0 | 0 | 0.143 ms | 0.139 ms | 0.094 ms |
| 1,000 | 21,001 | 69 | 84 | 221,440 | 24.034 ms | 0.428 ms | 50.862 ms |

文件由内存字典模拟，读写会复制字节数组。首次保存从空字典开始。0.11.0 重复保存复用已结整块摘要，仍需读取和校验历史。基准另检验 1,024 和 1,025 张超长合成凭证的分块边界。测试核对恢复后的现金和凭证数，不含业务采集、日结分析、磁盘、Steam 云同步或游戏序列化。样本商品种类和交易结构重复，实际数据压缩率可能更低。可在 PowerShell 项目根目录复测。

```powershell
$env:PA_STORAGE_BENCHMARK = '1'
try { ./build.ps1 -OnlyTests }
finally { Remove-Item Env:PA_STORAGE_BENCHMARK }
```

## 实机回归清单

使用独立测试局，在各回调记录递增序号、日号、现金、关键物品数量与处理状态、服务 ID 和实扣额、检查点 ID 及长度。日历、真实过夜扣款、普通重启、历史存档和第 7→8 日已在测试局走通。下面还列出换版时的复测项及待测情境。

1. 对照正常开局和跳过教程，检查首次保存的期初资产、局标识、日号，以及重新载入后是否一致。
2. 完成一次实际关店、过夜生产与付费服务，核对三轮物品处理、服务费、日末和日初事件、保存、晨报的顺序与金额。另测免费供电、未完成生产及失窃。
3. 在第 7→8 日和会计月末验证截止日。读档后不重放当夜结算，今日新增不改变昨日快照。
4. 连续保存两晚，载入较早历史档再走不同交易分支。反复读档、切换槽位、重开游戏后，核对每条分支的凭证、成本、未结记录和报告。
5. 在隔离测试数据中模拟停用、外部文件缺失、损坏和写入失败。验证账务缺口可见、旧档可继续读、原版保存没有被阻断。
6. 分别记录小型和长期账簿的键值字节数、外部文件大小、保存与载入耗时和恢复后校验结果，复核当前分块方案的实际开销。模拟写入和内存回读不能替代真实读档。
