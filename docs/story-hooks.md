# 剧情与特殊客户的经济事项

**包含剧透。** 依据 Windows 构建 27316719（1.0.1.5）的 `Assembly-CSharp.dll`。下列路线已接入并静态核对，尚无逐线实机验证记录。金额示例取自该构建，入账以实际变动为准。分类见[会计政策](accounting.md)，现有证据和复测方法见[运行验证](runtime.md)。

## 结算观察点

[Story.cs](../Mod/Story.cs) 仅在 `ModHelper.GetGameVersion()` 返回 `1.0.1.5` 时启用。通过[ModReflect](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md#反射)按类型、方法、参数表查找 27 个目标。找不到的目标记录 `CSA skipped` 后跳过。适配器只观察具体结算回调，没有全局拦截 `ModCash`、`PayMoney` 或直接写入 `playerCash` 的操作。部分对话回调名由编译器生成，换版后需重新核对。

| 路线 | 结算方法或对话回调所属函数 | 会计处理 |
| --- | --- | --- |
| Eleanor | `Eleanor4`、`CreateEleanorBailOfficer`、`Eleanor8` | 实际支付的 50 援助和 500 保释支出暂作店主个人提款。交付线索取得的 300 奖励计其他损益。未付时不产生分录。 |
| Georgio 与 Serpico | `CreateGeorgioAssistance`、`PayGeorgioForFood` | 夜间协助费按实付列当期服务费用。代为送餐视作店主援助，列提款。已经送餐、现金不足的跳过路径不扣款。 |
| 鉴定行会 | `CreateStoryAppraisalBoard`、`CreateStoryAppraisalBoard2`、`CreatePromotionOffer` | 两次入会机会及晋级分别按实际扣款列费用。指引手册、放大镜和证书仅按实际新增自有数量记录附赠。 |
| 举报与安保 | `OnCustomerReported`、`CreateStolenReportReward`、`SecurityDialogInspectionFine` 的两条付款路径、`GraftFineDialogue` 的两条路径 | 错报罚款、检查罚款和安保追缴列费用。举报赃物获得的奖励列其他损益。错报计数增加并不保证扣钱，拒付或逮捕结局不自动记罚款。 |
| Lou | `CreateRevealDialogue`、`CreateLouDemandCollect`、`CreateOperativeIntro` | 按当次实际支付额记损失，允许部分付款。初次会面的一次性实收列其他损益。普通任务奖励仍由已有 `PayReward` 处理。 |
| Lou 实物 | `GiveLocker`、`CollectLocker`、`RemoveTransmitters` | 新增交接箱和发信器按赠品登记。收走箱子及其自有内容物、收回发信器时按实际减少的账面成本出库，归入剧情损失。归还后仍在自有库存中的物品不重复扣减。 |
| 周期性委托 | `CreateCartelHandlerWeekly` 的交货回调、`BuildNextWeekChain` 的付款回调 | 交货时按自有货物减量结转成本，后续销毁不重复出库。实际周津贴计其他损益，随附材料和模块仅按自有增量入账。未完成任务不会预先确认下一周收入。 |
| 特殊客户与事件 | `CreateBlackmailer`、`TakeNuclearWaste`、`AugHelper.OnGoodKill`、`GunOrderData.OnOrderAccepted` | 勒索实付列损失。受托收取废物和现金订单的实收列营业收入，领取物件以实际接收为准。事件奖金列其他损益。实物订单奖励及对应交付成本仍需单独追踪。 |
| 强制购买 | `StartingPerkContent.ForceBuyGamblingItem` | 内层未记现金且 `lottery_ticket`、`scratcher` 或 `scratcher_stack` 实增时，按现金实减确认采购，允许零价。普通柜台购票与后续兑奖另走专用入口。 |

只有各路线列明的实物才按自有库存差量登记，附赠物取得成本为零。个人援助和保释暂未发现明确可收回的债权，计业主提款并列筹资流出。经营罚款、勒索及任务支出按实际结算处理，未对尚未付款的要求计提负债。

## 已有入口与排重

- 同一账套内，普通剧情收付款比较回调前后的游戏现金和账面现金。内层已记且同额时跳过，内层金额不符或收付方向异常时记 `.mismatch`。交接箱收回、发信器收回和周期性交货只检查实物减量。强制购票若内层已有现金分录则直接跳过，残差留待核对。
- `RunStats.OnItemBought/OnItemSold` 负责普通剧情买卖。顾客出现、建立报价、对话介绍和解锁商店都不生成收入。
- [Economy.cs](../Mod/Economy.cs) 通过 `RunStats.OnGeorgioLoan/OnGeorgioPayback` 处理借出及本息收回。`OnPermitBought`、`OnInspectorBribe`、`OnWildUpgradeBought` 对应许可证、检查员收款与人脉支出。许可证实物交付和没收另行出库。Wild 设备按[租购规则](vending.md)处理。
- [ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 已接鉴定服务费、通缉奖励、Lou 普通任务奖励、信息费、委托交付与兑奖。`StoreRequest.FillRequest` 内部调用 `DispenseReward`，只在外层核对交付和奖励。另见[退款和个人消费](coverage.md#顾客退款和个人消费)。

## 结局与缺口

`GameEnding.Vanilla` 列出 17 个结局。经营与债务类包括 `rent`、`buyout`、`buyout_mortgage`、`repo`。其租金、物业及抵押由独立模块负责。其余为 `arrest`、`execution`、`mob`、`sec`、`hitman`、`sentinel`、`bombed`、`lou_bombed`、`lou_bombed_debt`、`cartel_retired`、`vendor_permit`、`aug`、`reactor`。

`PlayerStore.ExecuteGameOver` 把现金和估计总财富传给 `RunStats.OnRunEnded`，执行结局回调并显示结果。这里没有统一的出售、清算或保存分录。不会把估计总财富当作出售所得，也不会用结局名猜出违约金。结局前尚未保存或日结的事项不能保证形成可恢复的最终报告。

尚未独立支持以下情况。

- `PlayerStore.StartInspection → PaidOrForeclose` 有现金不足时扣尽余额并取走货物的实现，但未在本构建找到直接调用 `StartInspection` 的游戏代码。未假定此旧路径仍实际生效。
- Eleanor 箱子临时转交、追缴和归还，零散剧情赠品及其他模组自定义结局仍可能依赖库存差异核对。任务道具归属在两次观察间反复变动时可能缺失明细。
- 无法直接定价的声望、线索、好感度、剧情进度和未来随机奖励均不记现金流。尚未独立量化履约义务、违约概率及非现金清算。

[VerifyHooks.ps1](../tools/VerifyHooks.ps1) 可核对目标与观察器签名，未模拟剧情分支。实机复测时比较同一剧情的拒绝、接受、余额不足、重复打开对话和读回旧档。检查现金收付只计一次，实物增减与成本能逐笔核对。重点查看 Lou 部分付款、错报免罚、跨日交货与津贴，以及结局前最后一次保存。
