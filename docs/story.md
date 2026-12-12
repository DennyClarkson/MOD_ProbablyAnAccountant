# 剧情赠品和实物分红

包含剧情信息。对应 [R06](README.md) 和[经济事项表](coverage.md)第 1、2、15、17、18 项。下文按 Windows 构建 27316719（游戏 1.0.1.5）的程序集及离线回放核对。这些路线还需游戏内复测。其他剧情收付见[剧情与特殊客户](story-hooks.md)。

## 赠品怎样入账

[Story.cs](../Mod/Story.cs) 在交付动作前后用 [Economy.Stock](../Mod/Economy.cs) 比较指定物品的自有数量。只有实增部分进入 [Book.Gift](../Core/Posting.cs)，取得成本为零。物品的基础价值不产生收入。送入已有成本池的物品会增加数量，原总成本保持不变。例如花 18 买入两份矿石，再收到三份赠品，五份的总成本仍为 18，单位成本为 3.60。

柜台放不下、只排入来访队列或重复通知但没有新物品时，均不增加库存。同一次动作的后置通知只处理一次。收礼前后切换账套会放弃这次观察。导师、幸运液、供应商首赠、实物分红、Lou 的清晨答谢和 Li Bei Wen 的最终赠品都要求游戏现金与账面现金没有变化。意外收付款标待核，实物留待盘点。

## 剧情复测

| 入口 | 观察点 | 应核对的结果 |
| --- | --- | --- |
| [导师教学](https://probablystolen.wiki.gg/wiki/Mentor) | 教程第 2、3、5 天的 `MentorAfterhoursDialog`、`CreateMentorClientVisualInspection`、`CreateMentorDisplayCase` 交付动作 | 第 2 天为绷带和腰包，第 3 天为鉴别手册、比色卡和放大镜。第 5 天通常为食品和日用品招牌，水商收到饮水招牌，拾荒者分支见下文。跳过教程时不能按日期补记。 |
| [Georgio 赠送幸运液](https://probablystolen.wiki.gg/wiki/Georgio) | `CreateGeorgioLuckIntro` 的赠送动作 | 默认第 27 天免费一瓶。第 32 天另有三瓶待售，摆上柜台时仍属顾客。买入按实际成交价记采购。卖出独立编号的免费瓶时销售成本为零，保留另购瓶的成本。 |
| Georgio 借款 | `CreateGeorgioLoan` 的两条确认动作 | 默认第 43 天，分别选择借出现金的四分之一或一半。以 100 现金为例，借出 25 后应有现金 75、应收 25、投资现金流出 25。纪念章 `scav_token` 实际收到才登记。放不下时保留已借出的本金。 |
| [鉴定晋级](https://probably-stolen.nicokobo.com/en/collections/item-appraisal) | `CreatePromotionOffer` 扣费后调用 `AppraisalRankHelper.Promote` | 按实付列经营费用。前两次晋级分别检查 [Ribwich 手册](https://probablystolen.wiki.gg/wiki/Ribwich_Appraisal_Guide)和[燃料手册](https://probablystolen.wiki.gg/wiki/Plasma_Cartridge_Appraisal_Guide)。游戏检查到已有手册或放置失败时不增记。最高级无新增原版手册。延期或拒绝无扣款。 |

**版本差异。** [官方更新说明](https://store.steampowered.com/news/app/4348910/view/676265139769446361)介绍了 Junker 开局。社区导师页将这一分支的教学赠品列为材料招牌。此构建中 `StartType.SCAV` 分支实际创建带破旧状态的 `sign_ruined_machine`，由 `ToolDirectory.CreateRuinedMachineSign` 定义。复测以实际入库标识符为准。

**剧情排期。** 请在非无尽模式复测 Georgio。他的三次来访分别在 `StorylineSchedule.StartDay("georgio")` 之后 21、26、37 天。默认起始日为第 6 天，具体存档的排期可能不同。

**借款排重。** 两条动作都先扣款，再调用 `RunStats.OnGeorgioLoan`，最后尝试交付纪念章和借条。只有 [Economy.Advance](../Mod/Economy.cs) 记录现金和应收本金。外层逐项比对现金实减、账面现金减少和应收增加。三者不符时标待核，同额的其他支出也无法替代借款。零价重要文档如借条及鉴定证书按备忘资料排除。晋级赠书各有 50 的基础价值，因此会进入库存，但取得成本仍为零。

## Lou 的清晨答谢

[Lou 的剧情说明](https://probablystolen.wiki.gg/wiki/Lou)列出一份破旧的储物舱扩容套件。它与[托管箱、交接箱及自选奖励](story-hooks.md#lun-突查与-lou-的实物交接)分别核对。正常排期下，交接箱或索取结算后通常等两个营业日，另一条成功分支等一天。实际交付发生在早晨开门的 `StoreShutterButton.OnShutterDoorOpenMorning` 内，先处理股东分红，再调用 `LouOperativeHelper.OnMorning`。

到期日后超过三天才执行时，原版仍会把 `isLouThankYouGiven` 置为真，但跳过放置。柜台放不下物品时也可能只留下已送标记。观察器要求该标记从假变真，同时 `storage_bay_expansion_kit` 的自有数量实际增加，才记 `story.lou.thanks.grant`。日历、答谢信、原有套件或单独的标记均不足以确认收到礼物。

实机复测可在开门前保留一件有购价的套件。开门后核对新增套件的数量、零取得成本及现金不变。另在无法放置时复测，确认没有多报库存。已有套件若有独立编号，应保留其原有成本。

## Li Bei Wen 的最终回访

[Li Bei Wen 的首访](https://probablystolen.wiki.gg/wiki/Li_Bei_Wen)会摆出八件 `pink_alt_injector` 供选购。仅摆上柜台时仍属顾客，成交按实付入账。未举报时，原版安排三天后的物资请求。未交物资时可在七天后重访。交付后，[最终回访时间](https://probablystolen.wiki.gg/wiki/Li_Bei_Wen/Guide)取决于这次交货数量，最早也要两天。排期、交货和对话选项均不提前确认赠品。

最终回访中，`<CreateWanted6Finale>b__0` 在交付对话开始时尝试放下手写配方 `handnote` 和两件 `pink_alt_injector`。配方的基础价值为 400，可进入盘点。按这次自有库存实增登记 `story.li.finale.grant`，取得成本为零。基础价值不计收益。复测时保留一件首访购买的样品，分别检查完整交付、柜台只放得下一件和重复通知。日结读回后，原购入成本仍应保留。

## 供应商首赠与每周分红

首次电话只通过 `QueueFuturClient` 安排送货。交付时观察 `StoreClientListSupplier` 中四个名称带 `Free` 的客户回调。另购相应股东升级后，开门时的 `ShareholderHelper.HandleDividends` 才能带来[实物分红](https://probablystolen.wiki.gg/wiki/Game_text/NetworkUpgrade/en)。两条路径分别标记为 `story.supplier.grant` 和 `story.shareholder.grant`。付费订单由普通购入或批发处理。

| 首赠回调所属函数 | 自有物品 | 首赠计划数量 | 每周分红计划数量 |
| --- | --- | ---: | ---: |
| `CreateCourrierBeerFree` | [红啤酒箱及箱内啤酒](https://probablystolen.wiki.gg/wiki/Red_Imp_Beer_Case) | 1 箱，内含 8 瓶 | 周四 1 箱，内含 8 瓶 |
| `CreateCourrierMiningFree` | `common_ore` | 8 | 周五 6 |
| `CreateCourrierChemFree` | `dream_dust` | 8 | 周六 8 |
| `CreateCourrierPharmaFree` | `pink_injector` | 6 | 周日 5 |

以上数量便于安排复测。原版会逐件尝试放置，允许只收到一部分。啤酒箱与自有瓶子各计一次。先让柜台只容纳部分矿石，再留足空间接收下次分红，分别核对实增数量、原有采购成本和现金不变。另做一次有偿订货，确认没有赠品凭证。人脉升级费用仍由原有付款入口处理。

## 检查范围

[离线回放](../Tests/Adapters/StoryTests.cs) 用合成物品触发实际观察器，覆盖借款嵌套、漏回调、同额的其他支出、赠品转售、晋级、部分交付、整箱子件去重、Lou 的答谢标记、Li 首访与最终回访的区分、重复通知、存读和日结盘点。运行 `pwsh -NoProfile -File ./tools/VerifyAdapters.ps1`。按[开发规范](../CONTRIBUTING.md)构建后用 [VerifyHooks](../tools/VerifyHooks.ps1) 对照本机程序集核验目标。这些检查无法证明实际来访和原版对话时序。

只跟踪这里列出的交付动作和原版标识符。其他模组若在同一动作中额外放入同类物品，净增量无法区分来源。旧档中早已入库的物品沿用[期初计量](coverage.md#计量与核对)，不会按来访日倒推为赠品。
