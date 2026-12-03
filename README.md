# EM2026 Mod Suite (`Esports Manager 2026` · Unity 6000.5.10f1)

一套面向《电竞经理 2026》的模块化 BepInEx 6 IL2CPP 增强与真实化插件套件，并附带 657 家真实赞助商交互式离线图鉴。

> 后续二次开发、Harmony Hook 清单、IL2CPP 避坑指南与**原版更新适配 SOP** 请直接查阅：[DEV_REFERENCE.md](DEV_REFERENCE.md)。

## 核心模块

1. **`EM.AiBridgeProbe.dll`** — AI 本地调试桥 + 自动采集探针
   - 监听 `http://127.0.0.1:27499/`（纯本机回环 + 主线程安全调度）
   - 支持 `/health`, `/snapshot`, `/teams`, `/tournaments`, `/tactics`, `/i18n/*`, `/inspect/type`, `/inspect/ui`, `/probe/*`, `/rpc`
   - 附带 MCP stdio 桥接脚本：`tools/em2026_mcp_bridge.py`

2. **`EM.ZhAndVrsPatch.dll`** — 全量汉化 + VRS 真实化 + 差旅一键记忆防骚扰
   - **四层完全汉化**：Unity Localization + 赛中战术/策略专项汉化 + 邮件/术语库替换 + 外置 JSON 热重载
   - **VRS 真实化**：全量 `ERS` → `VRS` / `Valve 地区排名` + 可开关 Valve 官方 VRS 参数对齐（180 天窗 / 30 天宽限 / Top-10 桶 / 3 人核心 / Tier 权重）
   - **差旅自动预订**：拦截机票（头等舱）与酒店（五星酒店）重复对话，并可选静默回执废话邮件

3. **`EM.ClubAndTourneySuite.dll`** — 综合玩法与真实化总控套件（游戏内按 `F9` 呼出原生 UGUI 面板）
   - **破产解散队伍**：保留历史战绩与奖杯可点击、移出 VRS 排名并禁赛/禁补人，支持「破产+全队退役」与「仅解散变自由人」及撤销恢复
   - **动态赛事调度与预载规划器**：Major 21 城轮换（死锁 `CupId` 保住 3D 奖杯）、27 项 T1 + 78 项 T2–T4 真实赛事池，支持本年未开报名前手动轮换、明年预载名单、T2–T4 比例与额外 T3/T4 场次定制、松弛排期；**104/104 赛事全部配备官方高清深色模式透明 Logo**
   - **真实赞助商体系（657 家）**：原版 400 家全量真实品牌名/真实总部国家/真实高清 Logo + 110 项合理分级修正；新增 257 家真实赞助商与独立「网络安全 / 电信通信 / 域名与主机」三大分类，同步提供独立图鉴 [EM2026_Sponsors_Atlas.html](EM2026_Sponsors_Atlas.html)
   - **自建球员 & 选手年龄实时联动**：内置自由球员 F1 天才车手 `Andrea Kimi Antonelli (Kimi)`（含透明底肖像与完整合同/状态初始化），并实现修改器改出生年份/年龄时同步刷新选手简介与资料页显示
   - **3D 奖杯室定制 + 自动透明通道去背 + GodPanel 汉化桥接**

## 快速构建与同步

```powershell
# 全量编译并备份同步到游戏目录（请先关闭 EsportsManager.exe）
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1

# 仅同步配置与图标（不重新编译 DLL）
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipBuild
```


---

## 后续增量更新记录（2026-11-27 ~ 2026-11-29）

- **真实赞助商体系扩展至 700 家商业 + 20 家独立公益伙伴（共 720 家）**：
  - 独立自定义分类扩展至 6 个：**网络安全 / 电信通信 / 域名与主机 / 大型机械 / 公益 / 人工智能**（人工智能与基础设施互不冲突；公益伙伴独立计数，月赞助额象征性 `$50–$200` 且永不生成商业任务）。
  - 新增 720 条按品牌定制的主营业务简介（`config/sponsor_briefs.json`）与 5 份纯文本 JSON 导出；可签约赞助商上限由 6 扩至 **9 家**（含 9 槽位「我的赞助商」自适应列表 UI）。
  - 全部 300 家新增商业赞助商自动生成原生赞助商任务，且每届 **Major 完赛后自动轮换刷新**全部商业赞助商任务（已达成未领取的奖励自动代领）。
- **球衣编辑器增强（9 赞助位安全实现 + 中线自动吸附）**：
  - 为 3D 球衣补齐第 7–9 号默认赞助商锚点并修复构造期原生崩溃；安全同步移至赞助引擎启动期。
  - 新增 `KitEditorCenterSnapModule`：支持按球衣正面/背面/袖子各 UV 岛中心自动吸附中线，按住 `LeftShift` 拖动可强制锁死中线，F9 面板第 4 页提供可视化开关。
- **存档与调试工具增强**：
  - F9 面板新增「一键导出控制台日志与诊断报告」、破产队伍 v2 完整快照回退、跨存档槽「深度恢复」与 VRS 排名修复（`RepairErsRankings`）。
  - `EM.AiBridgeProbe` 新增 `SdkHookCompatModule`（修复游戏更新后 `EM.Sdk` 胜率/单场 MVP 钩子兼容）及 9 条球衣编辑器调试路由。
- **新增第 4 个独立插件 `EM.SimFixKit.dll`**（详见 [PROJECT.md](PROJECT.md)）：
  - 提供 AI 起枪经济降档规则（`BuyPhaseModule`）、速模胜率曲线陡化防爆冷（`SimOddsModule`）及每日自动存档快照 / `F7` 手动快照 / `F8` 双击安全回档（`SaveSnapshotModule`）。

## 2026-11-30 静态检查修复

- 当前赞助商图鉴为 **720 家**，包括 700 家商业赞助商和 20 家公益伙伴。发布包已同步图鉴及全部 12 份 JSON 配置。
- `tools/sync-to-game.ps1` 现同步四个插件，包括 `EM.SimFixKit`。`-SkipBuild` 跳过编译，仍会同步现有 DLL。
- 每日快照和 F7 均复制当前槽位的磁盘存档 `SlotData.mpack`。F8 在同一槽位内二次确认后安排回档，重启游戏时应用，并保留回档前的副本。

## 2026-11-30 独立全屏开场署名

- 游戏启动时显示独立的全屏署名画面。画面采用黑金电竞场馆背景，赫尔城中文站徽章与五个 AI 品牌图标均保留透明通道。原版场景加载页保持原有流程。
- 模型完整名单按指定参与范围顺序展示，品牌图标按首次出现顺序各展示一次。离线赞助商图鉴的隐藏声明与游戏内署名共用 `assets/loading_credits/credits.txt`。
- 新版综合套件和图鉴已同步到本地整合包，综合套件 DLL 已更新到游戏目录。

## 文档导航

新增 [EM2026-ModSuite 文档总纲](DOCS_INDEX.md)。安装、开发、存档恢复、素材维护和历史排查可按需求从总纲进入。

## 2026-11-30 首页与赛事页赛事图标点击修复

- 修复首页（顶部赛事、焦点/Major 大图标、今日比赛赛事小标）与赛事列表页点击赛事图标无反应的问题：保留原版 `ImageLoader` 初始化流程，并为 `TournamentsRow`、`HomeTourneyIcon` 与 `HomeMatchObj` 补全可复用的赛事详情点击入口。
- 实机确认上述入口均能直达对应赛事详情页；新版 `EM.ClubAndTourneySuite.dll` 已同步到游戏目录与 `Release` 本地整合包。

## 2026-11-30 自建球员更新适配与首页小头像点击修复

- 修复 `DataPlayers.InitializeInternal` 重载歧义与 `DataUser.set_BirthDate` IL2CPP 字段访问器启动警告，并将 `PlayerOverview.Init` Postfix 参数对齐为 `DataUser`。
- 为首页阵容小头像 `HomeTeamMember` 补齐点击跳转，同时为 `ImageLoader.OnClick` 与 `MainWindows.ClickPlayer` 增加自建球员（含安东内利）兜底解析；实机确认可正常点击进入球员资料页，已同步至游戏目录与 `Release` 本地整合包。

## 2026-11-30 点击「继续」崩溃修复（`VrsModel.TierWeight`）

- 修复推进日期点击「继续」触发 `0xc0000005` 崩溃的问题：原因为 `EM.ZhAndVrsPatch` 对开头含密集短跳转的 `VrsModel.TierWeight` 打了 Harmony 跳板补丁导致重定位跳转到不可执行内存；已移除该不安全补丁（保留 `VrsModel.Compute` 的 VRS 参数调整），实机确认可正常推进日期。
- 同步将首页小头像与赛事图标点击层改为单次注册 `UnityAction` + 托管字典刷新，避免反复销毁/重建 IL2CPP 委托。

## 2026-11-30 瑞士轮/淘汰赛/小组赛与首页比赛战队小图标点击修复

- 为瑞士轮小组赛对阵图、淘汰赛对阵图、小组赛积分榜与首页「今日比赛」中的战队小图标补齐点击直达俱乐部详情页的入口，统一采用单次注册 `UnityAction` + 托管字典刷新机制。

## 2026-11-30 双页开场扉页（署名页 + 免责声明/制作人页）

- 开场全屏扉页时长现 50% / 50% 平分给两页：前半段展示原团队与 AI 署名页，后半段通过 0.35 秒淡入淡出切换至新增的第二页（黑金场馆风格暗金卡片 + Palatino Linotype / Georgia / Candara 排版，呈现完整英文免责声明、制作人、执行制作人与联系方式，已去除所有中文标点）。
- 新版 `EM.ClubAndTourneySuite.dll` 已同步部署至游戏目录与 `Release` 本地整合包。

## 2026-12-01 首页 MVP 头像点击补全

- 为首页「最近结果」中的 MVP 展示卡片（`HomeMvp`）头像补齐点击跳转至对应球员资料页的入口，同时支持自建球员（安东内利）与所有原版选手。


## 2026-12-01 全游戏 UI 图标点击全量排查与根因修复

- **系统性根因修复**：查明自定义赛事图标、自建球员（安东内利）以及离线创意工坊回退的选手/职员/队徽在全游戏多处页面点不进去的共同根源——Mod 此前调用的 `ImageLoader.SetSprite` 会清空底层 `_link` / `_lastId` / `_lastLogoKey` 跳转链接；现已将全部 5 处替换为仅更新贴图的 `ImageLoader.ApplySprite`，一次性恢复首页 MVP、赛历条、排名榜、转会、训练、统计、邮件等 70+ 界面的原生图标点击跳转。
- **原版漏绑/坏链补全**：同步修复职员资料页所属俱乐部名称坏链（原版指向缺失的 `Player.ClickTeam`）、比赛详情弹窗与赛前弹窗顶栏赛事图标无点击、阵容页左上角俱乐部大队徽无点击、年度最佳球员邮件卡片球员照/对手队徽/赛事图标无点击，以及弹窗内点击历史比赛图标时自动关闭弹窗防遮挡。
- 新版 `EM.ClubAndTourneySuite.dll` 已零警告编译并同步部署至游戏目录与 `Release` 本地整合包（三处 SHA256 一致：`0CF299AD...`）。


### 2026-12-01（全局 Harmony 安全审计 + 最新调试修复 + 本体财务排序修复）
- **SimFixKit 修复**：移除已被原版内联且带早跳崩溃风险的 `TeamEconomy.PlanBuy` 钩子；为 `SimOddsModule` 补齐快模主路径 `MatchOddsCalculator.MapChance` 钩子使爆冷压制真正生效；加固 `SlotSnapshotStore` 跳过损坏快照避免 F8 回档卡死，并自动清理中断残留临时目录。
- **全套件安全与泄漏修复**：消除启动日志中 35+ 段 `HarmonyX ReflectionTypeLoadException` 刷屏；修复 `BankruptTeamModule` 返回 `-1` 违反本体 `int.MaxValue` 未上榜约定、赞助商空列表半恢复与深恢复后未重排 VRS 的问题；替换 `ChooseOfSponsors.OnFiltersChanged`（7B 跳板）与 `KitEditorDraft.MoveDecal`（早跳）两处高风险钩子；将赞助上限暂存改为可重入 `Finalizer`；修复 `VrsModel.TimeModifier` 使 VRS 窗口/宽限天数配置真正生效；清理多处 UI 闭包/纹理/RenderTexture 泄漏及 `defaultTeam` 误报警告。
- **游戏本体 Bug 修复**：修复财务界面（`Finances_rd`）近期流水表头 5 个排序按钮指向失效 `NULL(TransactionsScroll).ChangeSort` 的原版 Bug，现点击表头可正常按日期/预算/类型/金额/描述升降序排序。
- 4 个插件 DLL 已全部零警告编译并同步部署至游戏目录与 `Release` 本地整合包（三处 SHA256 一致）。


### 2026-12-01（生涯隔离、F8 整槽回档与深度恢复核验及残留缺陷修复）
- **解散记录生涯隔离加固**：修复 `CurrentRecordPath` 误用 `SlotController.GetCurrentMeta()` 在新生涯未缓存 `CloudId` 时每次生成随机 GUID 导致解散失败的隐蔽 Bug，改为读取持久化的 `SlotMeta` 并在离线场景下按 `StartGameDate.Ticks` 隔离；核验全部 6 个存档槽位均无跨生涯污染，并无损归档旧全局 `disbanded_teams.json`。
- **F8 整槽快照回档加固**：修复 F8 整槽替换时未将原版 `Backups/`（`prev`/`monthly`）移回槽位的问题并自动清理旧 `_prerestore_*`；新增 `SaveRecoveryMarker` 存盘中断检测与全层级 `.tmp`/`.bak` 过滤，优化未变更状态的零拷贝去重（已通过 6 项端到端集成测试）。
- **深度恢复预览与执行完善**：F9「预览空阵容」现以结构化自适应换行卡片逐队展示来源（本生涯解散快照 / 现有合同重建）、队名、选手昵称与跳过人数，修复多选手截断问题并加固中途异常时的 VRS 排名重排。
- `EM.ClubAndTourneySuite.dll` 与 `EM.SimFixKit.dll` 已零警告编译并同步部署至游戏目录与 `Release` 本地整合包（三处 SHA256 一致）。


### 2026-12-01（独立扩展包 `Hull realization supplement`：真实 CS2 VRS 赛区 / Major 动态名额 / TOR 规范 / BO3-BO5 小图分 / 赞助商默认月费）
- **独立封装**：新建独立项目 `EM.HullRealizationSupplement`（产出 `HullRealizationSupplement.dll`）与独立发布包 `Release/Hull realization supplement/`，零依赖 `EM.Framework` 或原有整合包，可独立安装或无冲突共存。
- **真实 VRS 三大赛区与 Major / TOR 体系**：实现 2025/06 五人首发国籍映射（EU 含 CIS/MENA、AM、AS 含大洋洲、撒哈拉以南非洲向下兼容浮动、`EU > AM > AS` 平票裁定）、2026/10 跨赛区 3 个自然月冷却期、Major 32 席纯 VRS 直邀与次届动态配额结转（Stage 1 固定 `6欧/6美/4亚` + 上届 1–8 名/9–16 名决定下届 Stage 3/2 席位 + 阶段内全球 VRS 排种），以及第三方赛事 Valve TOR 规则（T1 全球顺位、T2+ 严禁邀请全球前 12 名、区域/子区域筛选、拒邀不得反悔）。
- **VRS 细节与赞助商月费修复**：保留真实连续浮点 VRS 运算（自然允许 `+0 / -0`），修复胜方误标红色 `0` 的显示问题并支持 BO1/BO3/BO5 小图比分权重；签约赞助商默认按月发放基础赞助费（任务保留为额外奖励）。
- **游戏内看板**：按 `F10` 打开独立原生 UGUI 面板查看欧/美/亚三大区域 VRS 实时榜单、Major 32 席动态配额、本队首发/替补合规体检及规则开关；全部 19 个钩子通过 x64 安全审计、27/27 单元测试通过，三处 SHA256 一致（`46243792...`）。


### 2026-12-01（`Hull realization supplement`：首页 VRS 排名栏原版风格大洲循环切换）
- 在主页右侧 `VRS 全球排名` 标题栏右上角新增原版视觉风格的切换按钮（复刻深色半透卡片背景、原版橙色 `»` 标识与原生字体），单击即可在 **`世界排名` → `欧洲排名` → `美洲排名` → `亚洲排名` → `世界排名`** 间循环切换。
- 切换大洲时，首页原生排名列表与 `STAGE 3 / STAGE 2 / STAGE 1 / MAJOR 线外` 分组线均实时按该大洲真实 VRS 排名及当届 Major 席位配额动态更新，点击回到「世界排名」即完整还原原版全球榜（23/23 钩子安全通过，三处 SHA256 一致：`4BE9DB9E...`）。


### 2026-12-01（`Hull realization supplement`：首页 VRS `?` 说明弹窗按当前大洲动态适配）
- 挂钩 `InfoPopupUI.Show`，使主页排名栏 `?` 解释弹窗严格随当前切换的榜单视图（**世界排名 / 欧洲 / 美洲 / 亚洲**）动态适配标题与正文（支持中英双语）。
- 每个大洲说明弹窗均包含对应地理覆盖（含欧洲 MENA、亚洲大洋洲/中亚、美洲南北合并）、5 首发归属与平票/撒哈拉以南非洲浮动规则、3 个月跨区冷却期，以及**实时同步本生涯当届 Major 的 `Stage 3 / Stage 2 / Stage 1` 席位数字与顺位区间**（24/24 钩子安全通过，31/31 单测通过，三处 SHA256 一致：`75E6869F...`）。


### 2026-12-01（`Hull realization supplement`：修复主页 `?` 解释弹窗挂钩目标）
- 查明主页 `?` 按钮实际挂载 `TipPopup`（`TipPopupEnum.ers`）并通过 `PopupCreator.ShowInfoPopup` 弹出说明（而非 `InfoPopupUI.Show`），现已改为精准挂钩 `TipPopup.Click` 并按当前显示大洲直接弹出对应 VRS 规则说明（24/24 钩子 `[OK]`，三处 SHA256 一致：`51F9283C...`）。


### 2026-12-01（`Hull realization supplement` — TOR 区域分级门槛与国际外卡补位修复 + 赞助商月费细节完善）
- **修复区域 T3/T4 抢占高排名战队问题**：在 `MajorAndTorInvitationEngine.cs` 中为所有区域与全球赛事统一实施分级排名下限（T2 `#13+`、T3 自动填充 `#33+` / 邀请 `#25+`、T4 `#65+`），避免 T4 小型杯赛抢走亚洲/美洲头部战队导致随后的 T2 线下赛只能邀请 #50～#250 队伍。
- **修复小赛区 T2 线下赛队伍池枯竭与青训队误入**：取消 T2 线下赛按举办国强制锁定单赛区（如全球巡回赛 `FISSURE Playground` 恢复全球 T2）；亚洲/美洲区域 T2 优先邀请区域内 `#13–#85` 一线队伍，余位由全球 `#13+` 国际外卡顺位补齐；Major / T1 / T2 严格轮次排除青训队（`IsAcademy`）。
- **赞助商月收入细节加固**：实盘确认每月 20 日签约赞助商默认月费已正确入账（9 家赞助商合计 `\$114,200`）；额外增加读档重置静态月度发放标记（防止同局回档至 20 日前被跳过）并同步解锁后月收入标题绿色配色。
- Release 构建（0 警告 0 错误）与 36/36 单元测试全部通过，已同步至独立发布目录 `Release\Hull realization supplement\`。
- **青训队资格调整**：移除 Major / T1 / T2 对青训队的额外排除，青训队若真实打进对应 VRS 排名即正常受邀，仅通过同俱乐部去重（`takenOrgs`）防止主队与青训队同时参加同一赛事。

### 2026-12-02 开屏署名名单补充与联系方式修正
- 在唯一名单源 `assets/loading_credits/credits.txt` 中，于 GPT 6.2 Sol 后追加 GPT 6.2 Astra，并在名单末尾追加 GPT 5.6 Luna；开屏模块校验、实时排版和图鉴 HTML 隐藏声明同步更新。
- 保持品牌 Logo 按首次出现位置各显示一次，未重复增加 GPT Logo。
- `assets/loading_credits/disclaimer_overlay.png` 仅移除底部联系方式中的英国手机号，其他号码、文字和版式保留。
- `EM.ClubAndTourneySuite` Release 构建通过：0 警告、0 错误。


### 2026-12-02（P0 修复：跨年 Major/T1/T2 缓存消失 + 切换赛事页巨卡）
- **修复跨年排期后首页与 F9 丢失 Major / T1 / T2 赛事**（`EM.ClubAndTourneySuite`）：移除 `OnScheduleYearPostfix` 中过早触发的 `DataTournaments.RefreshActiveTournamentsCache(true)`，改为在 `TournamentEngine.CreateSchedule` Postfix（所有基准与加场赛事入库后）统一刷新活跃赛事缓存。
- **修复切换赛事页严重卡顿**（`Hull realization supplement`）：在 `MajorAndTorInvitationEngine` 中新增按日/按排名版本失效的区域 VRS 快照缓存（`GetCachedRegionalSnapshot()`），消除赛事列表页单帧重复计算 60+ 次全库 475 支队伍国籍映射的性能瓶颈。
- 两套插件 Release 构建（0 警告 0 错误）与 36/36 单元测试全部通过，发布包已同步更新。


### 2026-12-02（全项目代码注释规范清理）
- 通检 `src/` 下全部 24 个 C# 文件，删除自我解释/辩解型注释，仅保留功能与实现方式的客观说明（未改动任何业务逻辑）；全量 5 个项目 Release 编译 0 警告 0 错误，36/36 单元测试通过。


### 2026-12-02 更新
- **修复 9 赞助商上限扩展失效**（`EM.ClubAndTourneySuite`）：补齐 `ChooseOfSponsors.ClickOffer`（点击报价弹窗检查）与 `SponsorsEventEngine.NextDay`（报价次日回复结算）的 9 槽位上限放行逻辑，修复第 9 个赞助商签约被原生 6 赞助商上限拦截的问题，并确保每月 20 日赞助商月结收入完整按全部已签约赞助商发放。

- **修复独立自定义赞助商类别在签约阶段误判冲突**（`EM.ClubAndTourneySuite`）：Hook `SponsorsEventEngine.SameTypeSponsor`，按自定义有效类别（网络安全、电信通信、域名与主机、重工、公益、AI 等）判定重复类别，修复如“GoDaddy（域名与主机）与 Tigo（电信通信）误判同类别拒签”的问题。

- **全量补齐自定义赞助商类别与 9 槽位上限在搜索及阵容买断中的原版限制**（`EM.ClubAndTourneySuite`）：
  - 修复赞助商搜索框（`SponsorFilter.Matches` / `Columns`）无法直接搜索“网络安全 / 电信通信 / 域名与主机 / 大型机械 / 公益 / 人工智能”且搜索“基础设施”误命中自定义类别的问题；
  - 修复阵容买断（`RosterBuyoutSponsors.Plan` / `StillFollowing`、`RosterBuyoutWindow.FillSponsors` / `SameTypeReason`）继承赞助商时的 6 槽位硬上限截断（含 `/6` 显示修正为 `/9`）、同类别误判冲突、徽章颜色/分类名回退原版，以及公益赞助商月收入显示问题。


### 2026-12-03 更新（独立新插件：`HullMatchCenterAndLife.dll`）
- 新增可单独装卸的独立插件 **`Hull Match Center & Life`**（深紫蓝靛青独立界面，零外部依赖，兼容现有整合包与赫尔大补存档）：
  - **HLTV 风格比赛详情页**：点击任意比赛打开宽屏赛后/赛前详情（逐图背景与 CT/T 半场分卡、自选/决胜角标、地图禁选 BP 时间线、比赛 MVP 大卡、所有地图/单图切换数据表、预计与实得 VRS 变化、原版弹窗一键回退）。
  - **CSTV 今日赛程观赛中心（`F6` 或左下角悬浮按钮）**：按赛事级别筛选今日全部比赛，一键看详情或进场观赛。
  - **职业圈场外生态与娱乐玩法（严格零 VRS 变动）**：直播打天梯（FACEIT FPL / 完美 / 5EPL，6 轨实时滚动弹幕、PR 与礼物分成、通宵/连播掉状态）、直播间开箱整活、公益慈善表演赛（自动联动公益赞助商 +50% PR）、主播/名宿跨界娱乐赛、1v1 Aim 擂台单挑、赛前放狠话/攒人品/梗图（赛后自动结算含回旋镖邮件）及《队内语音 / 战队纪录片》发布。

---

## 更新记录（2026-12-03 — 独立插件 `Hull Match Center & Life` v1.1.0 原生全屏化 + 密集赛程引擎）

- **原生界面无缝集成**：
  - 移除悬浮弹窗与遮挡「设置」的左下角浮窗按钮，将 **CSTV 职业赛事与生态中心** 与 **HLTV 比赛详情页** 全面改造为原生全内容区界面，左侧原生导航栏自动新增 **`CSTV`** 入口并与原版页面切换完美联动。
  - 在主页原版训练赛邀请位置新增常驻 **「天梯直播 · 立即开播」** 入口卡片，点击一键直达直播打天梯与实时弹幕界面。
  - 修复 CSTV 今日赛程等滚动列表行高折叠重叠问题。
- **新增第 2 步密集赛程与生态机制（新增第 5 页签「赛程调度 & 递补」）**：
  - **多线上赛并发**：支持多场非 LAN 线上赛同档期举办，单支战队可同时兼顾最多 2 项线上赛（线下 LAN 依然保持严格物理互斥）。
  - **线上赛一天双赛**：线上赛事小组赛/瑞士轮阶段支持同日进行上午与下午双轮对决（单队每日上限 2 场）。
  - **T1/T2 封闭预选赛**：开赛前 3-5 天为 VRS 边缘强队自动组织四强 BO3 线上封闭预选赛，冠军直通正赛。
  - **赛前退赛与 VRS 递补**：支持开赛前一键主动「退赛让位」与 AI 突发退赛后的 VRS 顺位紧急递补邀请（邮件通知 + 一键接受/婉拒）。
