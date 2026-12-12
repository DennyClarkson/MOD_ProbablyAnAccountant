# 剧情与特殊客户的经济事项

**包含剧透。** 依据 Windows 构建 27316719（1.0.1.5）的 `Assembly-CSharp.dll`。下列路线已接入并静态核对，尚无逐线实机验证记录。金额示例取自该构建，入账以实际变动为准。分类见[会计政策](accounting.md)，现有证据和复测方法见[运行验证](runtime.md)。

其他交付点见[剧情赠品和实物分红](story.md)。这些回调只认实际到手的物品。

## 结算观察点

[Story.cs](../Mod/Story.cs) 仅在 `ModHelper.GetGameVersion()` 返回 `1.0.1.5` 时启用。通过 [ModReflect](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md#反射) 按类型、方法、参数表查找 57 个目标。找不到的目标记录 `CSA skipped` 后跳过。适配器只观察具体结算回调，没有全局拦截 `ModCash`、`PayMoney` 或直接写入 `playerCash` 的操作。部分对话回调名由编译器生成，换版后需重新核对。柜台和易物界面的补丁另在 [Economy.cs](../Mod/Economy.cs)，不计入上述目标数。

| 路线 | 结算方法或对话回调所属函数 | 会计处理 |
| --- | --- | --- |
| Li Bei Wen | `CreateWanted6Supply`，由 `OnItemSold` 确认 | 指定客人零价收取本次请求的自有物资列店主提款，后续答谢按实际收到物品单列。详见[交付条件](story.md)。 |
| Eleanor | `Eleanor4`、`CreateEleanorBailOfficer`、`Eleanor8` | 实际支付的 50 援助和 500 保释支出暂作店主个人提款。交付线索取得的 300 奖励计其他损益。未付时不产生分录。 |
| Eleanor 实物 | `OnItemSold`、`CreateEleanorUncle`、`AddEleanorCrateTrap`、`Eleanor9` | 零价食物援助按账面成本列提款。收走物资箱列损失。告别时实际收到的自动补充香水按零成本登记。 |
| 免费自选奖励 | `EleanorWarned`、`CreateLouGift`、`SerpicoStoryline.CreateConclusion` → `PlayerStore.AcceptBarter` | 只在确认领取并实际取得物品后登记零成本赠品。翻页、预览和拒绝不记。 |
| Georgio 与 Serpico | `CreateGeorgioAssistance`、`PayGeorgioForFood` | 夜间协助费按实付列当期服务费用。代为送餐视作店主援助，列提款。已经送餐、现金不足的跳过路径不扣款。 |
| 鉴定行会 | `CreateStoryAppraisalBoard`、`CreateStoryAppraisalBoard2`、`CreatePromotionOffer` | 两次入会机会及晋级分别按实际扣款列费用。指引手册、放大镜及晋级赠书只按新增自有数量记录。未购买、零价值的重要证书按备忘排除。 |
| 举报与安保 | `OnCustomerReported`、`CreateStolenReportReward`、`SecurityDialogInspectionFine` 的两条付款路径、`GraftFineDialogue` 的两条路径 | 错报罚款、检查罚款和安保追缴列费用。举报赃物获得的奖励列其他损益。错报计数增加并不保证扣钱，拒付或逮捕结局不自动记罚款。 |
| Lun 突击检查 | `CreateOfficerLunInspection` 主对话结束动作 | 对检查范围内实际消失的自有物品按账面净额记损失。未被取走的同类货物保留。 |
| Lou | `CreateRevealDialogue`、`CreateLouDemandCollect`、`CreateOperativeIntro` | 按当次实际支付额记损失，允许部分付款。初次会面的一次性实收列其他损益。普通任务奖励仍由已有 `PayReward` 处理。 |
| Lou 实物 | `GiveLocker`、`CollectLocker`、`RemoveTransmitters` | 新增交接箱和发信器按赠品登记。收走箱子及其自有内容物、收回发信器时按实际减少的账面成本出库，归入剧情损失。归还后仍在自有库存中的物品不重复扣减。 |
| Lou 托管箱、抵偿与答谢 | `LouToyBoxHelper.GiveToyBox`、`CollectBox`、`RunStats.OnItemSold`、`LouOperativeHelper.OnMorning` | 托管箱及原附物以零成本登记。收回托管箱、零价交付抵偿品时按实际交出部分结转损失。后续现金补付和[清晨答谢](story.md#lou-的清晨答谢)独立核对。 |
| Li Bei Wen | `CreateWanted6Finale` 交付对话的开始动作 | [最终回访的手写配方与样品](story.md#li-bei-wen-的最终回访)按实收登记零成本。首访的同类商品仍按普通采购处理。 |
| 周期性委托 | `CreateCartelHandlerWeekly` 的交货回调、`BuildNextWeekChain` 的付款回调 | 交货时按自有货物减量结转成本，后续销毁不重复出库。实际周津贴计其他损益，随附材料和模块仅按自有增量入账。未完成任务不会预先确认下一周收入。 |
| 受托废物返还 | 次晨开门、`CreateGeorgioNuclearWaste` 的送还动作 | 托管收入只在最初收款时登记。前柜清台或外出放弃时移除实物，再次出现时须核对前柜、待还数量清零、实际新增物和资金不变。只按成功放下的数量登记零成本，不重计收入或损失。教学奖励与送还可以在同一次开门发生，逐类核对。见[返还回放](../Tests/Adapters/ReturnedWaste.cs)。 |
| 特殊客户与事件 | `CreateBlackmailer`、`TakeNuclearWaste`、`AugHelper.OnGoodKill`、`GunOrderData.OnOrderAccepted` | 勒索实付列损失。受托收取废物和现金订单的实收列营业收入，领取物件以实际接收为准。事件奖金列其他损益。实物订单奖励及对应交付成本仍需单独追踪。 |
| 强制购买 | `StartingPerkContent.ForceBuyGamblingItem` | 内层未记现金且 `lottery_ticket`、`scratcher` 或 `scratcher_stack` 实增时，按现金实减确认采购，允许零价。普通柜台购票与后续兑奖另走专用入口。 |

附赠物取得成本为零。个人援助和保释暂未发现明确可收回的债权，计业主提款，现金支出列筹资流出。实物交付不产生现金流。经营罚款、勒索及任务支出按实际结算处理，未对尚未付款的要求计提负债。

## 第 12 天的导师资料

跳过开场后仍可能触发。导师交付的 `aug_id_guide` 与教程页均为重要资料。指南可读基础价值为 50，核实免费交付后按零成本登记。未购入的零价教程页只备查。已经在旧存档按期初 BASE 建账的资料不会事后改写。

在 1.0.1.5，`StoreTransferButton.OnClick` 会尝试把未固定的资料随商品移到后柜。后柜保留的指南继续用原成本。`EndNight` 调用 `ClearFrontInv` 清理前柜时，仅对确认销毁、在店内各处合计净减少且尚未转出的自有物结转损失。免费物只销数量。退出场景清空界面、移位、顾客所有物及嵌套回调已转出的金额不会重复入账。见[资料与前柜台回放](../Tests/Adapters/MentorDocuments.cs)。

## 免费奖励和 Eleanor 交接

[社区 Wiki 的 Eleanor 路线](https://probablystolen.wiki.gg/wiki/Eleanor)描述了举报后的二选一奖励、物资箱、食物求助和告别赠礼。以下结算点按本机构建静态核对。攻略中的来访日和标价都不参与记账。

- **免费自选**。三条路线使用 `BarterOfferList.CreateFreeRewardChoice`。切换选项会清掉上次展示的非自有物品。确认时 `AcceptBarter` 先完成顾客交易，再转移柜台所有权。适配器要求同一账套、顾客从未完成变为已完成、`isFreeReward` 为真、现金不变、自有对象只增不减，才记 `barter.reward`。普通易物仍需双向变化。可核实的原堆数量变化和 `Merge` 合堆按实差记账。多头混合后无法分清数量、夹带补价或赠品同时移出自有物品时，留待核对。
- **实物援助**。`eleanor4` 的预算为零，可接收食物、零食和饮料。`PlayerStore.SellItem` 先按预算封顶，再把实收额传给 `RunStats.OnItemSold`，最后解除物品所有权。虽然零价不会增加原版销售统计，补丁仍可在回调返回时观察自有主件与子件。仅对这位顾客此次零价交付记 `story.eleanor.food`，其他有偿交易照常确认销售。
- **物资箱**。`CreateEleanorUncle` 的举报动作和 `AddEleanorCrateTrap` 的延迟动作均可收走 `luxury_supply_crate`。对比动作前后的自有箱子和内容物，按成本池合并核对箱外同类物资。若逮捕失败并恢复归属，净减少为零。若收走成功，只在该次净减少时记 `story.eleanor.crate`，后续销毁不再出库。未取得所有权的展示箱不记损失。举报奖金独立核对。
- **告别赠礼**。`Eleanor9` 的交付动作只对实增的 `self_refilling_neuroactive_perfume` 记 `story.eleanor.farewell.grant`。重复对话、柜台已满且物品未放入时均不预记。

## Lun 突查与 Lou 的实物交接

**Lun 突查。** [社区 Wiki 的 Lun 路线](https://probablystolen.wiki.gg/wiki/Lun)给出默认第 24 天。非无尽模式下，`CheckStoryLineOfficerLun` 在 `StorylineSchedule.StartDay("lun") + 13` 检查成瘾等级大于零且未被逮捕。默认起始日为第 11 天。安排来访时没有出库。主对话结束动作 `<CreateOfficerLunInspection>b__0` 直接调用 `GeneralHelper.DestroyGameItems`，绕过普通没收入口 `DisposeContraband`。只筛主库存、前柜台、后柜台及展示柜的直接子件中带 `NARCOTIC` 标记的物品。实际消失的自有主件与附件按账面净额记 `story.lun.seizure`，普通容器内的同类物资不会因标签相同被冲销。举报获得的现金另由原有奖励入口确认。

**Lou 托管箱。** [路线说明](https://probablystolen.wiki.gg/wiki/Lou/Guide)和本机排期一致。剧情继续时，隐藏炸弹来访至少四天后才会交箱，至少再过一天才收回。游戏会把带 `LOU_TOY_BOX_TAG` 的箱子及带 `LOU_TOY_TAG` 的附物标为自有。为避免跨晚盘点按基础价值估算，`GiveToyBox` 只给这次新增的相应实物登记零成本，来源为 `story.lou.custody.grant`。普通 `evidence_box`、柜台未放下的箱子、原有物品和按备忘排除的零价重要文档均不增加库存。

`CollectBox` 会尝试归还夹带的其他物品，再销毁托管箱。收回时先确认原有物件消失，再核对整个成本池的净减量。归还时合堆或仍在店内的货物不出库。箱内确实一并消失的有成本物件按账面净额列 `story.lou.custody.return` 损失。零成本物件归还只减数量。若与有成本库存共用成本池，出库沿用加权平均成本。后续[免费自选奖励](https://probablystolen.wiki.gg/wiki/Lou)由 `AcceptBarter` 单独确认。托管收发与 Lun 突查都核对内层已记数量，相同的不重记，数量冲突或出现意外收付款时列待核。

**Lou 实物抵偿。** 收箱至少四天后可能出现伪装来访，至少再过七天才来索取。另一条剧情可能在来访中途改为[索取货物](https://probablystolen.wiki.gg/wiki/Lou/Dialogue)。两条路线都会先由 `PlayerStore.SellItem` 确定实收，再由顾客的 `OnItemBought` 移除物品上的 `bribeDonation` 特征并计算抵偿额。接下来的 `RunStats.OnItemSold` 即使实收为零也会返回到观察器，之后才解除物品归属。因此只在 Lou 的七个已知来访标识下检查**顾客**的 `clientItemFeatureBuying` 仍有该特征并且实收为零。交出的自有主件和附件按账面净额记 `story.lou.goods` 损失，不确认销售收入或销售成本。后续补付只按实际现金扣款另记。正常来访和有偿交易仍按原销售处理。

## 已有入口与排重

- 同一账套内，普通剧情收付款比较回调前后的游戏现金和账面现金。内层已记且同额时跳过，内层金额不符或收付方向异常时记 `.mismatch`。交接箱收回、发信器收回和周期性交货只检查实物减量。强制购票若内层已有现金分录则直接跳过，残差留待核对。
- `RunStats.OnItemBought/OnItemSold` 负责普通剧情买卖。顾客出现、建立报价、对话介绍和解锁商店都不生成收入。Lou 抵偿的正编号物件按营业日、主件编号和部件次序排重。无正编号时依靠同一账套内的对象引用排重，读档后重新创建的物件不保留这种关联。
- [Economy.cs](../Mod/Economy.cs) 通过 `RunStats.OnGeorgioLoan/OnGeorgioPayback` 处理借出及本息收回。`OnPermitBought`、`OnInspectorBribe`、`OnWildUpgradeBought` 对应许可证、检查员收款与人脉支出。许可证实物交付和没收另行出库。Wild 设备按[租购规则](vending.md)处理。
- [ExtraEconomy.cs](../Mod/ExtraEconomy.cs) 已接鉴定服务费、通缉奖励、Lou 普通任务奖励、信息费、委托交付与兑奖。`StoreRequest.FillRequest` 内部调用 `DispenseReward`，只在外层核对交付和奖励。另见[退款和个人消费](coverage.md#顾客退款和个人消费)。

## 结局与缺口

`GameEnding.Vanilla` 列出 17 个结局。经营与债务类包括 `rent`、`buyout`、`buyout_mortgage`、`repo`。其租金、物业及抵押由独立模块负责。其余为 `arrest`、`execution`、`mob`、`sec`、`hitman`、`sentinel`、`bombed`、`lou_bombed`、`lou_bombed_debt`、`cartel_retired`、`vendor_permit`、`aug`、`reactor`。

`PlayerStore.ExecuteGameOver` 把现金和估计总财富传给 `RunStats.OnRunEnded`，执行结局回调并显示结果。这里没有统一的出售、清算或保存分录。不会把估计总财富当作出售所得，也不会用结局名猜出违约金。结局前尚未保存或日结的事项不能保证形成可恢复的最终报告。

尚未独立支持以下情况。

- `PlayerStore.StartInspection → PaidOrForeclose` 有现金不足时扣尽余额并取走货物的实现，但未在本构建找到直接调用 `StartInspection` 的游戏代码。未假定此旧路径仍实际生效。
- 上述回调以外的箱子转交或归还、零散剧情赠品及其他模组自定义结局仍可能依赖库存差异核对。任务道具归属在两次观察间反复变动时可能缺失明细。
- 无法直接定价的声望、线索、好感度、剧情进度和未来随机奖励均不记现金流。尚未独立量化履约义务、违约概率及非现金清算。

[VerifyHooks.ps1](../tools/VerifyHooks.ps1) 可核对目标与观察器签名，未模拟剧情分支。2026-12-12 使用[合成回调和真实记账核心](../tools/VerifyAdapters.ps1)进行离线断言，涉及免费领取、普通易物、账套切换、存读、零价援助、有偿交易、告别赠礼、追缴与归属恢复。[Lun 与 Lou 回放](../Tests/Adapters/StoryTests.cs)另核对四个检查位置、隐藏库存、内层数量冲突、跨日托管、归还合堆、零价抵偿后的现金补付和清晨答谢。回放随常规测试运行，未执行原版对话或补丁安装。

实机复测时先切换免费奖励并退出，再读回旧档确认领取。核对最终选中物品的数量、零成本和现金不变。分支测试时分别交付有成本的食物、支付援助、举报后失去物资箱、未触发收走并保留箱子。另检查 Lou 部分付款、错报免罚、跨日交货与津贴，以及结局前最后一次保存。
