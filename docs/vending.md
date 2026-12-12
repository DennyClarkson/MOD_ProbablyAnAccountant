# 售货机与饮水机的租购、结算和 Wild 升级赠品

适用于 Steam 构建 27316719、游戏 1.0.1.5。下列设备路径已接入，**尚未在游戏内验证租购、售货或取款**。店铺周租实测见[运行验证](runtime.md)，成本及现金流分类见[会计政策](accounting.md)。

[社区 Wiki 的店铺页](https://probablystolen.wiki.gg/wiki/Player_Shop)列出房东、Wild 网络和开局特性等设备来源。[租金页](https://probablystolen.wiki.gg/wiki/Rent)可帮助定位周租、宽限和抵押路线。以下回调顺序依据本机构建静态检查。模组不按攻略中的剧情日期、基础租金或设备报价入账。

## 房东出租

房东顾客标识为 `landlordVending`。按该构建的原版调用顺序，同意后调用 `UnlockVendingMachine(0)` 或 `UnlockVendingFountain()`，返回后将店铺周租 `rentValue` 增加 150。签约没有现金支出。

[VendingLease.cs](../Mod/VendingLease.cs) 在解锁前后核对设备格从空到安装、解锁标志变化、主件实增和现金不变。匹配时以零成本登记在用主件和可确认新增的核心，不确认受赠收益、使用权资产或租赁负债。这里不校验租金涨幅，也不另记 150 的费用。

[Lease.cs](../Core/Lease.cs) 日结时按当前周租和本周已用日数计算累计应计额，再加旧欠款，与已记应付的差额计入当日租金。`RunStats.OnRentPaid` 用实付款校准并冲销应付，`OnRentMissed` 按实际结转欠款校准。这两种情况下当日不重复计提。

## 租期结束和买店

设备随周租加价，物业仍按购店时的成交总价单独入账。核对同一笔付款时，先确认走的是哪一条原版路径。

| 路径 | 原版结算与账簿核对 |
| --- | --- |
| 正常付租或宽限 | `OnRentPaid` 扣除本期周租与旧欠款之和后报告付款。`OnRentNotPaid` 先把本期周租转入 `temporaryRent`，再报告宽限。两条路径随后才上调下周租金，设备带来的涨幅也在后续调租基数内。 |
| 全款买断 | `BuyOutStore` 按当时总价一次扣现，`OnStoreBoughtWithCash` 记录店铺资产和投资流出。买断选项本身不另扣当周租金。 |
| 抵押签约 | `TakeMortgage` 只扣首付，`OnMortgageTaken` 报告的总价已含首付。首付列投资流出，余额借店铺、贷借款，不虚构借入现金。 |
| 正常还款或提前清偿 | `PayWeeklyMortgage` 先减少剩余期数，再实扣一期并报告。`PayOffMortgage` 循环执行同样的扣款和报告。逐期核对剩余本金，利息含取整差额，不再记一笔清偿总额。 |
| 无力还款，收走货物 | `CreateLoanSharkCollect` 中的 `PlayerStore.Repo` 会移走货物并重置计时。此方法不扣现金，也不减少抵押剩余期数。只按自有库存实际减少的账面成本列损失，不能把收据金额当作已还本金。触发 `repo` 结局另见[结局与缺口](story-hooks.md#结局与缺口)。 |

买断或进入抵押后，`IsPayingRent()` 返回假。若当天既未付租也未办理宽限，账簿在正常日结时把此前尚未结算的租金计提调至零。结局前没有日结时，不能保证这项调整已经保存。后续还款只核对抵押本金和利息，不再单列设备加租。

抵押期间首次建账时，`propertyBoughtAt` 是签约时的贷款本金，店铺原值还需加上 `mortgageDownPaid`。账簿将原本金乘剩余期数再除以总期数，保留两位小数作为借款余额。每期付款中，借款余额的减少额列筹资流出，其余列利息和经营流出。

## Wild 网络直接购买

原版 `WildNetworkUI.OnUseClicked` 和 `WildUIManager.OnUnlockClicked` 都先扣人情点，再扣剩余现金。`OnWildUpgradeBought` 的参数是现金部分，可能为零。适配器将其与本次现金实减核对，再用随后 `NetworkUpgrade.Unlock` 的运行时对象确认项目。普通非设备项目仍按实扣现金列经营费用。全额人情点支付不虚构现金流，也未给人情点单独估价。

| 项目 | 设备格 | 主件与核心 |
|---|---|---|
| `VENDING_MACHINE` | `vendingMachineElement` | `vending_machine`、`vending_machine_core` |
| `VENDING_FOUNTAIN` | `vendingFountainElement` | `vending_fountain`、`vending_fountain_core` |

两个主件都经 `MachineryHelper.InitMachinery` 标为 `MACHINE`。解锁函数尝试把主件和核心分别放入设备格和机内。适配器核对主件标识、数量、安装位置及自有库存增量。实付现金全部计入设备成本及投资现金流出，设备不计折旧。只有在主件内找到新增的对应核心才以零成本另记，缺少核心不阻止主件入账。

购入期间跳过房东路径。开局特性或调试功能直接解锁不构成购买。已收到支付回调但项目、金额或主件交付未匹配时记待核。缺少回调时只可能通过后续现金和库存核对发现差异。

## Wild 升级赠品

[退休酿酒师](https://probablystolen.wiki.gg/wiki/Retired_Winemaker_%28network_upgrade%29)解锁时立即发放入门套装。本机构建的 `NetworkUpgradeList.UnlockActions` 为 `WINEMAKER` 尝试投递 [3 包酵母](https://probablystolen.wiki.gg/wiki/Yeast)、[3 个酒瓶](https://probablystolen.wiki.gg/wiki/Wine_Bottle)、[2 份浆果](https://probablystolen.wiki.gg/wiki/BloomBerry)、[1 份标准配给水](https://probablystolen.wiki.gg/wiki/Sealed_Water_Ration_%28Standard%29)、放大镜和酿酒指南各 1 件。合计 11 件。全部用人情支付且全数收到时，实物以零成本入账，现金、收益和费用均不变。以后向酿酒师买货另按成交价入账。

[升级说明](https://probablystolen.wiki.gg/wiki/Game_text/NetworkUpgrade/en)用于核对奖励性质。以下 14 项已按本机构建的实际投递路径接入。

| 升级标识 | 可核对的投递内容 |
| --- | --- |
| `WINEMAKER`、`RETIRED_FARMER`、`RETIRED_RANCHER`、`RETIRED_CHEMIST`、`WATER_TRADER` | 酿酒、水培、养殖、化学和水交易套装。容器内的自有子件及电池余电分别核对。 |
| `AQUACULTURE`、`AQUACULTURE_II`、`PLANT_DNA` | 水产养殖套装、第二阶段的鱼、植物遗传设备及数据盘。 |
| `RUINED_MACHINE1`、`COUNTERFEIT_SPOTTING` | 拆解套装及招牌、辨伪用品。仅预约来访的 `RUINED_MACHINE_UNLOCK` 不提前登记套装。 |
| `GUN_PERMIT_I`、`GUN_PERMIT_III`、`RETIRED_GUNSMITH`、`AMMO_RELOADING` | 许可招牌和对应升级的入门套装。 |

[观察器](../Mod/VendingLease.cs)只在已匹配购买的 `NetworkUpgrade.Unlock` 执行期间，记录 `GraphUtils.EmporiumTryAdd(GraphNodeStorage, GameItem)` 发往后柜台的物品。原版放不下时可能改投其他仓位，也可能销毁未放入的物品。确认解锁后，用 [Economy.Stock](../Mod/Economy.cs) 检查实际归属和数量，包含容器的所有权。按独立编号或成本池计算实增，再以投递数量和尚未入账的数量为上限。物品合并进旧堆叠时保留原总成本，只增加实收数量。丢失、未放入、原有设备及核心、已入账实物和零价值重要文档均不补记。供应商名片和交换指示属于这类文档，另见[供应商首赠及分红](story.md#供应商首赠与每周分红)。

沿用普通人脉升级口径。原版只报告整项解锁的现金支出，附赠物品没有独立成交价。实付现金部分按 `network` 列经营费用，随附实物按 `network.grant` 记零成本 `Gift`，即使套装附有设备也不另分摊。上节两种直接购买的在用设备单独计价。扣款不符或解锁未确认时记 `network.mismatch` 待核。其他模组若在相同解锁动作内也向后柜台投递，单靠此次观察无法完全区分来源。

## 核心升级

[售货机](https://probablystolen.wiki.gg/wiki/Vending_Machine)可扩容或提升吸引力，[饮水机](https://probablystolen.wiki.gg/wiki/Vending_Fountain)可提升吸引力。本机构建的 `UpgradeCapacity` 和 `UpgradeAttractiveness` 都把核心作为第一个参数传入。核心没有独立的设备成本。

[ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 在升级前记录自有材料，升级后确认材料已销毁并离开库存，再通过核心所在的格子查找主机。核心标识匹配、主机归玩家所有且账上只有一台对应设备时，材料账面净额转入该设备成本。租来的设备也可以因升级而增加账面价值。特性保留材料时没有这笔分录。若材料已耗用但主机无法匹配，则记 `upgrade.unmatched` 待核。

## 售出与取款

- 夜间结算前，原版会检查供电和库存。售货机空架或饮水机所有水源均空时直接跳过。上架、留在货架上未售出和缺货都不产生销售分录。有货并运行时即使没有成交，也可能耗电。
- [Economy.cs](../Mod/Economy.cs) 在 `OnVendingSale`、`OnFountainSale` 按正额借应收款项、贷营业收入。两台设备共用 `TransferCashToPlayer`。设备的 `VENDING_CASH` 从正数清零时按原余额借现金、贷应收，列经营流入。只收取一台时，另一台的应收保留。重复领取空机不入账。旧档首次建账也导入可读的机内待收款。
- 本机构建的售货机销毁售出对象后报告成交额。账簿按 `VendingMachineHelper.HandleNight` 前后移出货格的整件及子件结转成本。若其他模组仅减少堆叠数量且让原对象留在格内，这一观察点无法拆出成本。
- [ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 在 `SimulateWaterSale` 检查机内款增加和同一水源容量下降。账内为单件商品或原料时，按 `液体价值 ÷（液体价值 + 容器价值）× 耗用量 ÷ 原容量` 分摊原成本与减值准备，差额计销售成本，容器件数保留。转灌、补水和滤芯尚未单独归集。

## 验证范围

- [VerifyHooks.ps1](../tools/VerifyHooks.ps1) 可静态检查 `VendingLease.cs` 的 6 个补丁目标。[DailyTests.cs](../Tests/DailyTests.cs) 离线验证设备升级、处置与部分出水的账簿计算，[LeaseAndBaseTests.cs](../Tests/LeaseAndBaseTests.cs) 验证店铺周租和欠租。
- [升级赠品回放](../Tests/Vending/WildGiftTests.cs)模拟第 8 天现金 247、实扣 0、收到 11 件酿酒用品。合成场景另设两台已登记设备和核心，存读盘点后应仍各有 1 件。另测部分交付、跨仓、合并堆叠、现金补差、嵌套记账、重复通知及切换账套。
- 在仓库根目录运行 `pwsh -NoProfile -File tools/VerifyAdapters.ps1`。[设备回放](../Tests/Vending/VendingTests.cs)和[店铺回放](../Tests/Vending/ShopLeaseTests.cs)使用合成的设备格、库存和支付回调，编译并调用实际记账代码。覆盖房东出租、两种 Wild 入口、全额或部分现金及零现金、交付异常、升级耗材与保留、缺货、部分出水、分机取款、重载、周租宽限、买断、分期与追缴。回放直接给出原版报告的现金部分，不执行人情点扣减、销售概率、供电判断或 Harmony 补丁安装。
- 实机复测时分别核对签约前后周租、现金与设备数量。升级时核对主机成本增加额与实际消耗的材料成本。比较首次售出、领取和重复领取的应收与收入。再重载检查同一设备和核心各登记一次。
- 在同一租金到期日前的测试档分别验证付租、宽限与买断，记录当期应付、次周周租和现金。另存抵押档，比较正常还款、提前还清及追缴货物后的剩余期数。核对追缴没有现金流，提前清偿各期本金之和等于清偿前借款余额。
