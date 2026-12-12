# 售货机与饮水机的租购和结算

适用于 Steam 构建 27316719、游戏 1.0.1.5。下列设备路径已接入，**尚未在游戏内验证租购、售货或取款**。店铺周租实测见[运行验证](runtime.md)，成本及现金流分类见[会计政策](accounting.md)。

## 房东出租

房东顾客标识为 `landlordVending`。按该构建的原版调用顺序，同意后调用 `UnlockVendingMachine(0)` 或 `UnlockVendingFountain()`，返回后将店铺周租 `rentValue` 增加 150。签约没有现金支出。

[VendingLease.cs](../Mod/VendingLease.cs) 在解锁前后核对设备格从空到安装、解锁标志变化、主件实增和现金不变。匹配时以零成本登记在用主件和可确认新增的核心，不确认受赠收益、使用权资产或租赁负债。这里不校验租金涨幅，也不另记 150 的费用。

[Lease.cs](../Core/Lease.cs) 日结时按当前周租和本周已用日数计算累计应计额，再加旧欠款，与已记应付的差额计入当日租金。`RunStats.OnRentPaid` 用实付款校准并冲销应付，`OnRentMissed` 按实际结转欠款校准。这两种情况下当日不重复计提。

## Wild 网络直接购买

原版 `WildNetworkUI.OnUseClicked` 和 `WildUIManager.OnUnlockClicked` 都先扣人情点，再扣剩余现金。`OnWildUpgradeBought` 的参数是现金部分，可能为零。适配器将其与本次现金实减核对，再用随后 `NetworkUpgrade.Unlock` 的运行时对象确认项目。普通非设备项目仍按实扣现金列经营费用。全额人情点支付不虚构现金流，也未给人情点单独估价。

| 项目 | 设备格 | 主件与核心 |
|---|---|---|
| `VENDING_MACHINE` | `vendingMachineElement` | `vending_machine`、`vending_machine_core` |
| `VENDING_FOUNTAIN` | `vendingFountainElement` | `vending_fountain`、`vending_fountain_core` |

两个主件都经 `MachineryHelper.InitMachinery` 标为 `MACHINE`。解锁函数尝试把主件和核心分别放入设备格和机内。适配器核对主件标识、数量、安装位置及自有库存增量。实付现金全部计入设备成本及投资现金流出，设备不计折旧。只有在主件内找到新增的对应核心才以零成本另记，缺少核心不阻止主件入账。

购入期间跳过房东路径。开局特性或调试功能直接解锁不构成购买。已收到支付回调但项目、金额或主件交付未匹配时记待核。缺少回调时只可能通过后续现金和库存核对发现差异。

## 售出与取款

- [Economy.cs](../Mod/Economy.cs) 在 `OnVendingSale`、`OnFountainSale` 按正额借应收款项、贷营业收入。`TransferCashToPlayer` 将 `VENDING_CASH` 从正数清零时按原余额借现金、贷应收，列经营流入。旧档首次建账也导入可读的机内待收款。
- 售货机按 `VendingMachineHelper.HandleNight` 前后移出货格的整件及子件结转成本。原对象仍在格内而只有堆叠数量减少时，这一观察点无法拆出成本。
- [ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 在 `SimulateWaterSale` 检查机内款增加和同一水源容量下降。账内为单件商品或原料时，按 `液体价值 ÷（液体价值 + 容器价值）× 耗用量 ÷ 原容量` 分摊原成本与减值准备，差额计销售成本，容器件数保留。转灌、补水和滤芯尚未单独归集。

## 验证范围

- [VerifyHooks.ps1](../tools/VerifyHooks.ps1) 可静态检查 `VendingLease.cs` 的 5 个补丁目标。[DailyTests.cs](../Tests/DailyTests.cs) 离线验证设备升级、处置与部分出水的账簿计算，[LeaseAndBaseTests.cs](../Tests/LeaseAndBaseTests.cs) 验证店铺周租和欠租。
- 早期曾以模拟现金、库存及设备格回放 12 例，覆盖两种设备的出租、现金购买、全额人情点、未交付、金额不符，及普通项目有无现金付款。临时模拟未纳入项目测试套件。
- 实机复测时分别核对签约前后周租、现金与设备数量，比较首次售出、领取和重复领取的应收与收入。再重载检查同一设备和核心各登记一次。
