# 经济事项覆盖表

核查对象为 Steam 构建 27316719，游戏程序集自报 `PlayerStore.GAME_VERSION = 1.0.1.5`。本次静态核查的 `Assembly-CSharp.dll` SHA-256 为 `7736DA3FF7D3278D7EEA21E7205D1B19FEF173643C4F86CAD034C829B9997D6D`。换版后需要重新验证签名、调用位置、参数语义和触发次数。

本表与[提案第 6 节](../Probably_Accountant_Proposal_v0.1.md#6-经济操作与成本覆盖)的 23 类事项逐项对应。入账口径见[会计政策](accounting.md)，测试场景与版本切换见[运行验证](runtime.md)，复测命令见[开发规范](../CONTRIBUTING.md)。

- **已支持**限于列出的代码路径，未标「实机」的游戏入口按静态核查列示。**部分支持**表示只处理特定情形。**待支持**表示尚未实现。**待核**表示单笔金额、归属或成本证据不足。
- **实机**仅覆盖测试档实际走过的场景。第 1、3、5 项共用同一笔整批采购记录。第 11、15、17 项中的服务、租金与应付核对见下文。未找到通用入口不能推断游戏没有这种机制。
- **离线**指项目测试直接调用记账核心，范围见[验证证据](#验证证据)。静态签名通过、核心计算通过都无法证明游戏会触发相应结算。

本构建的 `ModHook` 未提供通用成交、领料或收款事件。适配器按[开发指南](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md#harmony-补丁)通过游戏附带的 Harmony 观察具体结算方法。店外储藏、商家分页和提前清偿另见 [API 变更](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.zh-CN.md)。表中未注明类型的 `On…` 统计方法属于 `RunStats`。

[Economy.cs](../Mod/Economy.cs) 和 [ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 负责常规交易及库存。[OtherProduction.cs](../Mod/OtherProduction.cs) 和 [MoreProduction.cs](../Mod/MoreProduction.cs) 补充[生产流程](production.md)。[VendingLease.cs](../Mod/VendingLease.cs) 核实[设备取得](vending.md)。[Consumption.cs](../Mod/Consumption.cs) 核实顾客退款。[Story.cs](../Mod/Story.cs) 仅在 1.0.1.5 下通过 `ModReflect` 定位[剧情与特殊客户结算](story-hooks.md)，其中包含剧透。

| # | 操作 | 状态与原始数据 | 入账规则及缺口 |
|---|---|---|---|
| 1 | 买入商品／原料 | 已支持柜台 `PlayerStore.OnItemBought → OnItemBought(item,cost,client)` 和 `ForceBuyGamblingItem` 的指定票券。**实机**见第 5 项 | 成交总价分入存货、储能或设备，贷现金。采购时不计销售成本。票券按实增数量和现金变化核对，允许零价。内层已记现金时跳过。 |
| 2 | 售出商品 | 已支持柜台 `PlayerStore.SellItem → OnItemSold(item,cost,boughtFor,client)`，自动售货 `OnVendingSale`、`OnFountainSale` | 柜台取第二个参数的实收额，按账内成本出库。零价按同日取得与移出状态或同一在场对象排重。**实机**第 9 日两次收款 32 和 18，成本 25 和 14，拒收第二件同类商品无分录。第 11 日免费浆果实收 16，外用药膏绷带实收 18、估计成本 16。第 12 日成品酒标价 118，受预算限制实收 116，成本 24。第 13 日六件报价 112，实收合计 111。第 14 日三件商品及两张零价资料合计 105。机器先记应收及销售，`TransferCashToPlayer` 取回时冲应收。`VendingMachineHelper.HandleNight` 核对整件移出，饮水机按容量实减分摊，见[售出与取款](vending.md#售出与取款)。 |
| 3 | 议价、折扣、退款、取消 | 部分支持。按成交价计量，**实机**见第 5 项。[顾客反馈退款](#顾客退款和个人消费)已接入，其他退货或撤销待支持 | **实机**第 10 日取消报价时无凭证，确认 0 实收后只结转商品成本 25。反馈退款核对实际扣款，冲减主商品和关联商品的退款额，额外赔偿列费用，不恢复库存。 |
| 4 | 以物易物 | 已支持 `PlayerStore.AcceptBarter` 前后自有物品的双向增减 | 交出资产的账面净额经临时在制批次转入取得资产，不产生现金流。已识别的单边免费奖励按零成本入账，其余单边变化待核。可对照换入合堆和同一堆的数量变化。补价或特殊估值待核。 |
| 5 | 容器、配件、混合批量交易 | 已支持 `FindAllChildItems`、`OnWholesaleClick` 和 `GetWholesalePrice`。**实机**整批购入两件，合计 36，分配 24 和 12 | **实机**第 15 天混装后同量转出由 45.17 变为 28.23，次日相同。第 15 天还核实 1 个容器及 9 个子件的拾取与放弃。同一科目内的[转液](production.md#容器间转液)按实际容量差移交成本。批量购买按总价和各部件独立基础价值分配，母子件去重，末项承接舍入差额。批发在购入回调内冻结母子件数量，合堆前去重，以实付总额入账。价格矛盾留待核对。容器与配件组合仍待实测。 |
| 6 | 移动、堆叠、拆分 | 已支持同一实例移位、同类可堆叠库存及 `OnToolTarget`、`AddLooseTo`、`TryAbsorb`、`TakeOneOut` | 普通堆叠按单价乘数量，压缩包保留总价。原料和可堆叠同类物品用成本池。不可堆叠的黑灯沿用已有成本池至耗尽，之后按独立编号核对。散件与包内同种材料一端实减一件、另一端唯一实增一件时转移原成本。未匹配的压缩或拆包留待盘点。 |
| 7 | 顾客摆上柜台，尚未成交 | 已支持 `GetAllOwnedItems(false,true)` 和 `IsItemEffectivelyOwned` | 覆盖店内隐藏栏和夜间存放处，另读场外及播放器，去重并验证自身和容器所有权，顾客库存以及等待翻页的货物不计入。 |
| 8 | 生产投料、加工、完工 | 部分支持 `ConsumeRequiredAdditionalItems`、`StampPrintMaterials`、`CraftingRecipe.Craft` 及[熔炉加工](production.md#熔炉分割水培和材料压缩) | 打印按机器建在制，普通配方和打印分别在 `TryCraftInside` 与 `FinishPrinting` 核对有效自有交付。**实机**配给水成本 24 归瓶后开工转入在制，第 10 晚按 24 完工。配方和打印可核对 `SlotMarker.StackItemUnchecked` 合堆，水培按设备与种子跟踪耗水、用电和收获。支持按次领料、压缩包和[跨夜发酵](production.md#装瓶与发酵)。熔炉核对本机输入、输出和助熔剂，产量不匹配时留待盘点。 |
| 9 | 多产品、副产品、拆解、回收 | 部分支持多产物分摊、手工与自动分割、`RecyclerHelper.RunNight` 和 `DeconstructorHelper.RunNight`，详见[生产核对](production.md) | 已知成本通常按产物相对基础价值分配。回收按完工实物相对 BASE 和剩余进度的等价单位分配，[机器转出时处理剩余在制](recycling.md)。[手工整机拆解](manual-dismantling.md)核对散件、合堆和压包，拆解仅结转完整批次，原样转移部件不重计。分步拆解、直接混料或溢出待核。 |
| 10 | 取消、中断、失败、部分完成 | 部分支持 `MachinePrinter.CancelPrinting` 和回收跨夜进度。其他中断路径待支持 | 打印取消时原版解锁机器和芯片，未退回已耗材料，剩余在制转损失。暂停保留在制。打印和配方发生耗用但交付失败时保留待核记录。部分拆解仍有缺口。 |
| 11 | 购买能源、充电、实际耗电 | 部分支持。**实机**夜间 `OnServicePaid("POWER_SERVICE",cost)`。另接 `CurrentConverterHelper.Supply`、`PowerHelper` 储能读数 | 固定电费按实扣列经营费用。夜间转换器仅分配已确认账单的可归属份额，同费率部分抵扣或换机待核，详见[用电分摊](production.md)。可归属的打印、回收、拆解及配方耗电进入批次。整块电池入料扣除已计量电量，续作打印保留未观察到的前期成本缺口。同炉同帧、独立取电且能匹配实物的熔炉批次可归集实际动力支出。 |
| 12 | 免费能源、自产能源 | 部分支持普通电池无直接付款时的充电数量。自产成本归集待支持 | `Supply` 会先用店铺已有能源。发电、转充和共享供电的来源关系不能仅由剩余电量推定。 |
| 13 | 生产设备及经营设备 | 部分支持 `TypeHelper.MACHINE`、购置与处置，以及 [Wild 购买和房东出租](vending.md) | 设备和改良按取得成本持有，不计折旧。卖出时收款列投资流入，售价与账面价值的差额计其他损益。Wild 两类设备按实付现金入账，随附核心零成本。房东出租设备仅按零初始成本登记在用数量。未区分短期转售用途。 |
| 14 | 设备维修与升级 | 部分支持 `HiddenStashHelper.Repair` 和 `AnimalCage.Repair`。升级覆盖冰箱、RAS、反应堆与售货机八个助手，另有 [12 类工具和机身改良](production.md#工具与设备改良)共用原版 `GameItem.Target` | 维修耗材列费用。隐藏箱也核对[压缩包实耗](after-hours.md)。升级核对原物、等级或容量实际增加与材料实耗，按净额追加原设备或商品成本。储水罐扩容只增加罐身成本。`Tinkerer` 保留材料和模块移位不计成本。其他改良待支持。 |
| 15 | 租金、服务、许可及人脉支出 | 部分支持。**实机** `OnRentPaid`、`OnServicePaid`。另接 `OnRentMissed`、`OnPermitBought`、`OnWildUpgradeBought`、`OnInspectorBribe` 及部分[剧情费用](story-hooks.md) | 店铺按周续租，逐日计提，付款冲应付。获宽限当天购店在当周释放未付租金。Wild 设备见第 13 项，其他已匹配项目按现金实扣列费用，消耗人情不等于花费现金。许可实物按账面净额列支。鉴定实收计收入，情报服务完成且扣款相符才列支（**实机**支付 50）。长期许可权和租赁使用权未计量。 |
| 16 | 店铺买断、抵押、借款、提前清偿 | 部分支持 `OnStoreBoughtWithCash`、`OnMortgageTaken`、`OnMortgagePayment` | 买断列长期资产。首付列投资流出，融资部分确认负债。旧按揭缺省值参照原版贷款面板。提前清偿循环触发逐期扣款，不另记一次总额。普通 `GetLoan` 和 `PaidLoan` 在此构建方法体为空，不能由 `loanValue` 认定存在另一笔借款。 |
| 17 | 应收应付、预收预付 | 部分支持。**实机**[应付租金](../Core/Lease.cs)计提与清偿。另接 `OnGeorgioLoan`、`OnGeorgioPayback`、机内待收款与[食品券预付余额](commissary.md) | 借出列应收，分次收回按剩余本金为限，超额计其他损益，均列投资现金流。[贷款回放](../Tests/Adapters/LoanTests.cs)核对分次归还和累计通知排重。机内款项领取时冲应收。宽限按实际结转欠款校准应付。食品券按账面净额转预付，站内实领商品按所用点数结转成本。仅核实旧余额时每点按 0.75 估计。其他赊购、预收和预付待支持。 |
| 18 | 奖励、赠品、拾取、免费取得 | 部分支持[拾荒、寄存与放弃](after-hours.md)、通缉及 Lou 奖励、单张和批量兑奖、委托交付及[部分剧情奖励](story-hooks.md) | **实机**退休酿酒师套装 11 件。首次开隐藏箱、14 项 Wild 升级、[导师、供应商、Lou 答谢、Li 回访和分红](story.md)等按实收登记零成本。现金奖励计其他损益，兑奖核对销毁票券与实收，票成本冲收益。`StoreRequest.FillRequest` 须核对请求移除、交货对象数及 `creditReward` 后计销售。另核对第 12 天资料、开门教学、福利、奖券与多种专门赠品。其他赠品待核。 |
| 19 | 失窃、没收、丢弃、损毁 | 部分支持 `StealItem`、`DisposeContraband`、`ClearTrash`、`PlayerStore.Repo` 和部分剧情实物交接 | 夜间前柜台清台只按自有物实际销毁、净减少量结转。夜间外出核对落地、带回与遗弃，剧情食物援助按实际移交确认。 失窃、没收、清运（**实机**过夜成本 25）和追缴须同时确认自有对象已销毁、同池实物净减少。取回、原物还在、同池补回或内层已记的减少不会重复冲减。金额或数量冲突待核。含 Lun 突查、Lou 代管与实物抵偿、Eleanor 物资箱剧情追缴，原物仍在时不转销。独立腐烂、其他销毁及未经确认的结局清算待核。 |
| 20 | 店主食用、用药等 | 部分支持 `StartingPerkContent.HandleNightEating`、`HealthData.ConsumeImmunivax(GameItem)`、`ConsumeNarcotic(GameItem)`、`TakeZeroChew` 和指定 `ActivateSlotItem` 动作 | 饮酒留瓶按前后 BASE 分摊。Li 的自愿物资援助和 Eleanor 零价食物援助按自有实物转提款。夜间进食和补充剂按实减数量，注射与用药按回调中可确认自有的物件列业主提款。其他消耗的判定条件见[个人消费](#顾客退款和个人消费)。未确认日间通用进食结算。 |
| 21 | 农业、养殖和活体 | 部分支持 `HydroponicHelper.ContinueGrowing`、`PlantHarvest.Deliver` 及动物和鱼类的手工、自动分割 | 仅在一次性种子销毁且收获物交付可核实时结转种子成本。多年生植株不逐次重扣。分割须确认原料消失和产物全部归属。[水培跨日批次](production.md#水培批次与跨夜核对)按实耗水和匹配动力归集，清除时核对损失。未证实的额外营养、繁育和活体重估待支持。 |
| 22 | 临时市场事件与价格变动 | 已支持按成交金额结算及可选的日结存货减值 | 商品、原料按独立基础价值估计可变现净值，剔除临时报价、零售加成和子件重复价值。开启减值时才调整准备，真实灭失独立于该开关。 |
| 23 | 第三方模组或未知来源变动 | 部分支持现金、库存和储能差额核对，来源可能无法读取 | 已接入的路径沿用同一规则。未解释的库存增加按可读 BASE 估计，减少按账面净额转待核。现金差额列待核现金流。两次观察间互抵的变化无法复原。 |

## 剧情收付与结局

[剧情适配（含剧透）](story-hooks.md)按回调核对现金或指定物品的实际增减。普通剧情收付与内层已记金额相符时不重记，不符时标待核。行会入会与晋级、协助费及实付罚款列经营费用，勒索和 Lou 索款列损失。周期性委托交货按实际减量结转成本，后续周津贴只在收到时确认。结局展示的估计总财富不计销售收入，未保存的最终变动可能无法恢复。

## 计量与核对

- **期初存货**先核验 `BOUGHT_PRICE_TAG`。价格为正、数量为一、无子件且无堆叠委托时使用该历史总价。其余按基础价值估算，无法合理估计时保留缺失标记。基础值与 `GetBaseValue()` 同源，按物件的 `unitValue`、复杂属性、其他价值和液体容器价组成，去掉子件重复计价。历史估计不产生本期营业收入。
- **成交排重**在价格为正且 `runStats` 可用时，[TradeId](../Mod/Economy.cs) 组合事件来源、营业日和原版结算后的累计计数。普通购入和批发使用 `stockSpent` 与 `drJacksonSpent`，卖出使用 `itemsSold` 与 `totalSales`。同组计数重放不会重复入账，同价连续成交可通过计数变化区分。零价或缺少统计数据时改用账簿顺序编号，不能保证跨回调排重。
- **已知总额分摊**按数量乘以单位基础价值加权。单位权重非正时按每单位 1 参与分摊。每次以剩余金额和剩余权重计算，保留两位小数，末项承接余数。适用于多件购销、配方和普通多产物。回收机按[进度等价单位](production.md#分摊与缺口)处理。
- **BASE 估计**用于找不到在制批次、在制有缺失标记且净额为零的完工，以及日结盘盈。完工按产物数量乘可读单位基础价值估计。此时回收进度只记数量并标缺失。已知零成本维持零成本，部分成本可追溯且净额为正时保留已归集额及缺失标记。盘盈按同成本池实有本体总价值乘多出数量占比估计。估计金额借相应资产、贷待核，无销售收入或现金流。缺价或未解释的储能增加只登记数量并标缺失。盘亏按账面净额转待核。详见[记账核心](../Core/Posting.cs)。
- **店铺租金**按[周租规则](../Core/Lease.cs)计提。旧档期初含 `temporaryRent` 和本周已过日数对应的租金。日结应付目标为 `旧欠款 + 当前 rentValue × 本周累计使用日数 ÷ 7`，与已记应付的差额计入当日租金。宽限按实际结转欠款校准。付款先补足或冲回估计差额，再冲应付、列经营现金流出。付款或宽限当日不再计提。[房东出租设备](vending.md#房东出租)使周租提高 150，签约时不额外扣现。
- **核对范围**涵盖店内、外出栏和 `HiddenStashHelper.GetParkedItems()`。剔除 `EmporiumEntry.AddAlwayItems` 每次重建的固定功能件 −101、−102 和 −103，保留其中可归属库存。无购价且基础价值为零的重要文档，如教程页和报纸，按备查资料排除。情报、采购和检查单另按原版编号及对应标签识别。单件无子项、无在账成本的零价交付保留备查凭证。仅读取现有编号，避免调用会写入编号的 `GetUniqueID()`。零编号对象临时按种类合并，后续编号变化可能需要待核调整。
- **抵押本金**取 `propertyBoughtAt`，首付另取 `mortgageDownPaid`。签约时 `OnMortgageTaken` 的总价已含首付。游戏对初始本金计算固定周息并把每期支付额向上取整。账上按剩余期数比例摊本金，每笔实扣减去本次本金为财务费用，含取整差额。本金还款列筹资流出，利息列经营流出。缺失期限或本金时标待核。店铺买断按成本持有。
- **跨档编号**由 `SaveManager.EncodeNode` 写入 `SaveItemNode.uniqueId`，`DecodeNodesInternal` 读回原编号，并恢复标识符和数量。原生持久化实例正常往返有相同键。丢失编号、重新生成或其他模组改写标识符时不保证相同。`GetAllOwnedItems` 已递归包含子件，盘点不对它再展开。成交时对交易根逐一展开，按对象引用去重。
- **减值测算**默认关闭。开启后仅对无成本缺失标记的商品和原料，按成本池汇总独立基础价值，作为稳定估计。柜台成交未发现另扣销售费，暂按已识别销售费为零处理。不以某位顾客或单日行情、临时特征及事件报价推定日结净额，未对在制品预测完工余费。关闭后保留已有减值准备。设备与店铺不计折旧，旧账已有的折旧记录保留。
- **能源**按 `GetPowerSourceItemValue` 中扣除 `unitBaseValue` 后的储能价值和本体价值分摊普通电池取得成本。实际数量取 `power_source_item_energy`。对比 `DrawPowerSource`、`TryRemoveEnergy`、`RemoveMaxEnergy` 和两个 `ChargeBattery` 重载前后的读数。充电增加的单位按零新增直接成本计入，服务实扣另记。耗电按账面均价出库。缺乏批次归属时列经营费用。转换器不作电池，特殊无限供能对象不虚构耗用。未接入的转充、直接写入储能标签或无成本来源的数量变化待核。
- **饮水机**在 `VendingFountainHelper.SimulateWaterSale` 前后核对水源容量下降及机内 `VENDING_CASH` 增量。[出水分摊](vending.md#售出与取款)独立于 `OnFountainSale` 的收入确认。

## 验证证据

[运行验证](runtime.md)按版本记录了实机测试的范围，以下按证据来源区分。

| 来源 | 能核对的内容 | 范围限制 |
| --- | --- | --- |
| [首晚探针](P0.log.txt) | 原型记录第 1 日关店及 `SleepEarly` 均为 550，`Paid POWER_SERVICE 5` 早于 `ServiceEarly`，第 2 日余额 545。 | 当时没有正式交易明细，只验证事件顺序与扣款。 |
| [集成日志](integration.log.txt)与[测试档记录](runtime.md) | 第 2 日整批购入 36，另付电费 5，余额 504。后续含清洁费、保险和周租。第 7 日 V00041 补计 28.57，再冲应付并付款 200。第 8 日重启仍为 45 条记录，现金 247。 | 集成版从第 2 日建账，第 4 日才接入租金计提。第 9 天另实测两笔柜台销售。设备租购和复杂生产仍需实测。 |
| [Acceptance.cs](../Tests/Acceptance.cs) 与 [DailyTests.cs](../Tests/DailyTests.cs) | 离线验证购销、在制、生产用电、固定电费、减值、升级与处置、出水成本及读档排重。 | 直接操作合成账簿，未触发游戏补丁。 |
| [LeaseAndBaseTests.cs](../Tests/LeaseAndBaseTests.cs) | 离线验证周租计提、宽限、跨周付款、旧档期初、已知投入按 BASE 权重分配，以及全缺、部分缺失、已知零成本。 | 不含房东对话、机器身份与物品交付。 |
| [VerifyAdapters.ps1](../tools/VerifyAdapters.ps1) | 离线回放库存、交易、剧情、制作、售货、设备租购、个人消费及隐藏箱。 | 合成游戏接口，不能核实游戏调用时序。 |
| [VerifyHooks.ps1](../tools/VerifyHooks.ps1) | 本构建有 123 个静态指定目标和 56 个动态解析的剧情目标，共 179 个，含生命周期补丁。检查唯一性、方法体与观察器签名。 | 不执行补丁，不证明原版触发次数、条件或金额。 |

`PlayerStore.EndNight` 每扣除一项启用服务的费用后调用一次 `OnServicePaid`。正常过夜由 [Main.cs](../Mod/Main.cs) 在 `BeginDay` 入口结清上一营业日，`SaveGame` 入口暂存检查点。读档时 `OnGameLoadedInit` 清空旧账套，`OnGameLoadedLate` 恢复当前账套。[保存时序](timing.md)记录了触发顺序及例外。

**早期临时回放**曾模拟 `OnServicePaid` 同日重复回调、保存恢复、次日扣款和回档，余额依次保持 545、降至 540、恢复 545。该回放未纳入项目测试套件。服务按营业日和服务 ID 排重。若第三方模组同日对同一 ID 多次真实扣款，多出的现金差额待核。

## 建议实机复核

1. 在单件议价、整批折扣有尾差和未成交翻页各试一次，核对实收实付、库存件数和撤销后记录。分别把已购货物移进容器、店外储藏点再取回，检查不增加采购。
2. 启动带有两种耗材的打印，跨夜读档后分别完成与取消。逐项核对实际领用、在制余额、退料、额外复制件、耗电及后续销售成本。
3. 比较已售未领款、第一次取款和重复取款，核对售货收入只确认一次。清空含保留物的垃圾桶，核对损失只含实际消失的货物。
4. 对比买断、抵押后普通还款、提前清偿及重载。核对产权金额、剩余本金、累计财务费用与实付总额。再用无历史成本旧档和记录缺口检查待核提示。

## 顾客退款和个人消费

**顾客反馈退款**只针对第 3 项中的特殊退款路径。原版 `ChemicalFeedbackHelper.QueueFeedbackClient` 把售出记录交给 `StoreClientListSpec.CreateChemicalFeedbackClient`。同意退款的选项由 `Dialogue.AddChoice` 稍后加入。原版最终在 `Dialogue.ExecuteEndAction` 内调用 `ModCash` 扣款，拒绝分支只扣声望。[Consumption.cs](../Mod/Consumption.cs) 通过对话对象追踪该选项，核对结束动作首次执行和现金实减。创建顾客、看到报价或拒绝退款都不入账。

退款部分按主商品原售价加关联商品原售价乘反馈比例的合计数冲减销售收入。关联部分沿用原版 `GetRelatedItemMultipler` 的浮点计算，合计后截去小数。原版最低索赔额或双倍赔偿超过这部分的金额列经营费用。两者均列经营现金流出。原版没有收回实物，故库存与已结转销售成本保持不变。原销售若早于账套启用日，退款仍列实际扣款当日。对话关联仅在内存中保留，读档后未重建的旧对话或被第三方改写的对话可能无法匹配。金额不符或未匹配到的现金变动待核。

**店主个人消费**按作用和实物分别核对。`ActivateSlotItem` 期间出现 `ConsumeAlcohol`、`ConsumeNicotine`、`RemoveOneRandomAddiction` 或同一物件的 `ConsumeNarcoticRelief`，且激活物件已销毁并脱离容器时才记提款。`ConsumeImmunivax` 和 `ConsumeNarcotic(GameItem)` 则在回调后判断自有状态，未另核销毁。

**日常进食未找到额外的可靠扣料点。** `InitFoodItem` 仅标记食物与热量。本机构建中，`StartingPerkContent.AddNightEatingKcal` 的直接调用仅有已接入的 `HandleNightEating` 和 `TakeZeroChew`。`FoodItemHelper.SplitFood` 只改变队伍成员的口渴数值，未检出其直接调用或方法内扣料。`GameCharacterItem.set_currentCalorie` 的直接调用仅在构造函数中。食物热量还被养殖、制饲料及剧情条件读取。给剧情角色送餐的 `SerpicoStoryline.PayGeorgioForFood` 由 [Story.cs](../Mod/Story.cs) 按援助实付列业主提款。Eleanor 援助和保释也按个人支出列提款。以上均不重复扣减店主食品。

**早期退款模拟**曾以记账核心和模拟对话回放普通退款、额外赔偿、两种最低索赔额、拒绝和金额不符共 6 例，重复执行对话未重记。临时模拟未纳入项目测试套件，退款场景尚未实机验证。
