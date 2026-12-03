# EM2026-ModSuite 后续开发与原版更新适配指南 (`DEV_REFERENCE.md`)

> 本文档面向后续二次开发、Bug 排查以及 **《Esports Manager 2026》原版 Steam 更新后的快速适配**，记录当前稳定基线的完整架构、Harmony Hook 清单、数据结构约束、IL2CPP 避坑经验与自动化构建同步流程。

---

## 1. 基线运行环境与工具链

| 项目 | 当前已验证基线 |
|---|---|
| 目标游戏 | `Esports Manager 2026` (`D:\SteamLibrary\steamapps\common\Esports Manager 2026`) |
| Unity 引擎 | `Unity 6000.5.10f1` (IL2CPP x64) |
| Mod 框架 | `BepInEx 6.0.0-be.785` (`.NET 6.0.7` 运行时) |
| 依赖插件 | `EM.Framework 0.1.0` (`EM.Framework.dll` / `EM.Core.dll` / `EM.Sdk.dll`) |
| 共存第三方 Mod | `PlayerControl` (F11/K)、`ESM26.GodPanel` (F12，本套件已桥接汉化) |
| 编译工具链 | 工作区内置便携版 `.dotnet\dotnet.exe` (`.NET 6` TargetFramework) |
| 公共构建配置 | [Directory.Build.props](Directory.Build.props)（直接引用游戏 `BepInEx\core`、`BepInEx\interop` 与 `EM.Framework`） |

### 常用构建与部署命令

> **重要**：构建/同步 DLL 前必须先关闭 `EsportsManager.exe`，否则目标 `.dll` 会被 Windows 文件锁占用导致覆盖失败（纯替换 `.json` 或 `.png` 图标不受锁限制）。

```powershell
# 1. 完整编译全部 3 个插件 + 自动备份旧文件 + 同步 DLL/配置/自定义图标到游戏
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1

# 2. 仅同步配置与图标（跳过编译）
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipBuild

# 3. 仅编译与同步 DLL/配置（跳过 760+ 张图标拷贝，开发期提速）
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipLogos

# 4. 单独编译某一个插件（PowerShell 5.1 下勿使用 &&）
$env:DOTNET_CLI_TELEMETRY_OPTOUT="1"
.\.dotnet\dotnet.exe build src\EM.ClubAndTourneySuite\EM.ClubAndTourneySuite.csproj -c Release --nologo

# 5. 从时间戳备份回滚
powershell -ExecutionPolicy Bypass -File .\tools\restore-backup.ps1
```

---

## 2. 工作区与游戏目录映射（单一事实源）

工作区 `.\` 为**唯一开发修改源**，通过 [tools/sync-to-game.ps1](tools/sync-to-game.ps1) 单向同步至游戏与存档素材目录（每次同步自动在 `backups\yyyyMMdd_HHmmss\` 创建回滚快照）：

| 工作区路径 | 同步目标路径 | 说明 |
|---|---|---|
| `src\EM.AiBridgeProbe\bin\Release\*.dll` | `<GameDir>\BepInEx\plugins\EM.AiBridgeProbe\` | AI 本地调试桥 (`127.0.0.1:27499`) |
| `src\EM.ZhAndVrsPatch\bin\Release\*.dll` | `<GameDir>\BepInEx\plugins\EM.ZhAndVrsPatch\` | 全量汉化 / VRS 真实化 / 差旅防骚扰 |
| `src\EM.ClubAndTourneySuite\bin\Release\*.dll` | `<GameDir>\BepInEx\plugins\EM.ClubAndTourneySuite\` | F9 控制中心 / 破产解散 / 动态赛事 / 奖杯 / 抠图 / 赞助商 / 自建球员 |
| `config\*.json` | `<GameDir>\BepInEx\config\EM.ModSuite\` | 11 份核心外置配置（热加载/重启加载） |
| `assets\tournaments_png\*.png` (104 张) | `%USERPROFILE%\AppData\LocalLow\NeuronaGames\EsportsManager\CustomAssets\Tournaments\` | 512×512 透明底官方赛事 Logo |
| `assets\sponsors_png\*.png` (659 张) | `%USERPROFILE%\AppData\LocalLow\NeuronaGames\EsportsManager\CustomAssets\Sponsors\` | 原版 400 + Mod 257 赞助商真实 Logo |
| `assets\players_png\*.png` | `%USERPROFILE%\AppData\LocalLow\NeuronaGames\EsportsManager\CustomAssets\Players\` | 自建球员透明底肖像（如安东内利） |
| `assets\custom_trophies\*` | `<GameDir>\BepInEx\config\EM.ModSuite\custom_trophies\` | 可选自定义 3D 奖杯 `.obj/.png` |
| `EM2026_Sponsors_Atlas.html` | 独立离线网页（工作区根目录） | 657 家赞助商交互式图鉴（含原版分级吐槽） |

---

## 3. 代码结构与全量 Harmony Hook 清单

当原版游戏更新导致某个功能失效或启动报错时，直接对照下表核查 `BepInEx\interop\EsportsManager.dll` 中对应类/方法签名是否变更。

### 3.1 `EM.AiBridgeProbe`（本地调试桥与采集探针）
- 源码：[src/EM.AiBridgeProbe/AiBridgeProbePlugin.cs](src/EM.AiBridgeProbe/AiBridgeProbePlugin.cs)（1122 行）
- 监听：`http://127.0.0.1:27499/`（端点：`/health`, `/snapshot`, `/teams`, `/tournaments`, `/tactics`, `/i18n/dump`, `/i18n/untranslated`, `/i18n/reload`, `/inspect/type`, `/inspect/ui`, `/probe/events`, `/probe/flush`, `/rpc`）
- 配套 MCP 桥：[tools/em2026_mcp_bridge.py](tools/em2026_mcp_bridge.py)

| 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|
| `RoundTacticsUi` | `SetupNextRound` | Postfix | 记录赛中战术界面的采集事件 |
| `TalkEventEngine` | `CreateDialogBySubject` | Postfix | 监听对话事件主题，辅助抓取差旅/新弹窗 |
| `TournamentEngine` | `CreateSchedule` | Postfix | 监听赛程创建事件 |
| `DataTournament` | `Finish` | Postfix | 监听赛事完赛事件 |

### 3.2 `EM.ZhAndVrsPatch`（汉化、VRS 真实化、自动差旅）
- 源码：[src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs](src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)（1277 行）

| 模块 | 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|---|
| 战术/策略汉化 | `TacticsLocalization` | `GetDesc` | Postfix | 赛中战术说明汉化 |
| 战术/策略汉化 | `RoundTacticsUi` | `SetupNextRound`, `SetupTactics`, `SelectTactics` | Postfix | 刷新赛中战术面板中文文本 |
| 战术/策略汉化 | `StrategySelectBtnUi` | `Setup` | Postfix | 策略按钮中文覆写 |
| 战术/策略汉化 | `StrategyManager` | `LoadDefaultTactics`, `LoadDefaultStrategies` | Postfix | 默认战术与策略名称汉化 |
| 邮件/词典/UI 汉化 | `CreatorDataEmails` | `PublishEmailTexts` | Postfix | 邮件正文汉化 + `ERS → VRS` |
| 邮件/词典/UI 汉化 | `GlossaryTexts` | `Title`, `Body`, `Ui` | Postfix | 术语库汉化 |
| 邮件/词典/UI 汉化 | `LocalizedHomeLabel`, `LocalizedTournamentLabel` | `ApplyLocalizedText` | Postfix | 首页与赛事标签二次替换 |
| 全局文本兜底 | `TMP_Text` | `set_text` | Prefix | 拦截动态拼装文本的 VRS 替换与漏翻捕获 |
| VRS 真实化 | `VrsModel` | `Compute` | Prefix | 对齐 Valve 180 天窗/30 天宽限/Top10 桶/3 人核心 |
| VRS 真实化 | `VrsModel` | `TierWeight` | Postfix | 修正 Major/T1–T4 权重系数 |
| 自动差旅防骚扰 | `TalkEventEngine` | `CreateDialogBySubject` | Prefix | 自动拦截并预订头等舱/五星酒店 |
| 自动差旅防骚扰 | `FinancesEventEngine` | `SendTravelLetter` | Prefix | 可选静默差旅回执废话邮件 |
| 自动差旅防骚扰 | `TalkContent` | `Init`, `OnDisable` | Postfix | 聊天页底部挂载「自动订舱/订房」记忆按钮 |

### 3.3 `EM.ClubAndTourneySuite`（核心玩法与内容增强套件）

#### A. 破产解散队伍 & 动态随机赛事 & 自动抠图
- 源码：[src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)（1875 行）
- UI 面板：[src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs)（1356 行，纯原生 UGUI `F9` 控制中心）

| 模块 | 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|---|
| 破产解散 | `DataTeams` | `ERSTable`, `ERSPlaces`, `GetERSPlace` | Postfix | 将破产队伍移出 VRS 排行榜 |
| 破产解散 | `TournamentEngine` | `GetAvailableTeams` | Postfix | 过滤破产队伍不进入候选名单 |
| 破产解散 | `TournamentEngine` | `IsTeamInviteEligible`, `CanParticipateInTournament`, `IsAutoFillEligible` | Prefix | 禁止破产队被邀请、报名或自动补位 |
| 破产解散 | `OrganizationWindow` | `Renew`, `OnEnable`, `OnDisable` | Postfix | 俱乐部详情页展示「已破产解散」横幅 |
| 动态赛事调度 | `TournamentYearScheduler` | `ScheduleYear` | Prefix + Postfix | 按自然年替换 Major 城市 + 轮换 T1/T2–T4 赛事池、应用 `next_cycle_plan.json` 预载、注入额外 T3/T4 槽位及松弛排期 (`FindRelaxedLowTierEndDate`) |
| 赛事图标绑定 | `ImageLoader` | `Init`, `InitTournamentByLogoKey`, `LoadTournamentLogo` | Prefix | 强制按当前 `DataTournament.LogoKey` 从 `CustomAssets\Tournaments\{LogoKey}.png` 加载并按 `LogoKey` 缓存，绕过原版按旧 `t.Id` 缓存导致轮换后图标错位 |
| 自动透明通道 | `ImageLoader` | `SetSprite`, `ApplySprite` | Prefix | 运行时边界洪泛去背（Border Flood-Fill）+ 抗锯齿 + 1:1 居中防拉伸 |

#### B. 真实赞助商系统（400 原版重构 + 257 新增 + 3 个独立分类）
- 源码：[src/EM.ClubAndTourneySuite/SponsorRealismModule.cs](src/EM.ClubAndTourneySuite/SponsorRealismModule.cs)（785 行）

| 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|
| `DataSponsors` | `InitializeInternal(IEnumerable<DataSponsor>)` | Postfix | 改写原版 400 家名称/简介/国家/分级并注入 257 家自定义赞助商 |
| `ChooseOfSponsors` | `OnEnable` / `ChooseSponor` | Prefix / Postfix | 同步自定义赞助商列表与选中状态 |
| `SponsorsEventEngine` | `GetConflictingSponsor`, `SponsorLetter` | Prefix | 同类别冲突检测（兼容自定义分类码 `15/16/17`） |
| `ChooseSponsorPrefab` | `Init` | Postfix | 渲染自定义分类标签与配色 |
| `SponsorFiltersPanel` | `FillOptions`, `ReadControls`, `ResetAll` | Postfix | 向下拉框注入「网络安全 / 电信通信 / 域名与主机」并绕过 `Nullable` 装箱问题 |
| `SponsorFilterValues` | `Clear` | Postfix | 重置自定义分类选中态 |
| `SponsorFilter` | `TypeName` / `Matches` | Prefix / Prefix+Postfix | 映射分类中文名并在匹配期间临时切换 `sponsor.Type` 哨兵值 |
| `RosterBuyoutWindow` | `TypeColor` | Prefix | 为自定义分类提供安全颜色回退，防 `Switch` 越界 |
| `ShirtController` | `ResolveSponsorTexture` | Prefix | 球衣赞助商贴图优先加载 `CustomAssets\Sponsors\` 高清图 |

#### C. 自建球员（安东内利）与出生年龄实时联动
- 源码：[src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs](src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs)（442 行）

| 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|
| `DataPlayers` | `InitializeInternal` | Postfix | 注入自由球员 `Andrea Kimi Antonelli`（并自动修复旧存档中缺失的子对象） |
| `DataSponsors` | `InitializeInternal(IEnumerable<DataSponsor>)` | Postfix | 存档加载兜底检查自建球员注入 |
| `PlayerOverview` | `Init`, `Renew` | Postfix | 同步选手简介中的出生日期/年份与界面 `_age` 显示 |
| `DataUser` | `set_BirthDate` | Postfix | 修改器改动出生日期时即时触发简介与年龄刷新（辅以 `SuiteUiBehaviour.Update` 0.25s 轮询） |
| `ImageLoader` | `Init` | Postfix | 预热自建球员透明头像贴图 |

#### D. 3D 奖杯室定制与 GodPanel 汉化桥接
- 源码：[src/EM.ClubAndTourneySuite/TrophyAndGodPanelModules.cs](src/EM.ClubAndTourneySuite/TrophyAndGodPanelModules.cs)（563 行）

| 目标类 | 目标方法 | 类型 | 作用 |
|---|---|---|---|
| `TrophyRoomStage` | `BuildTrophy` | Prefix + Postfix | 按 `trophy_styles.json` 覆写奖杯材质色系或挂接自定义 `.obj` 模型 |
| `ESM26.GodPanel` (反射动态定位) | 运行时 IMGUI/面板绘制方法 | Prefix/Postfix | 动态接管 GodPanel 按钮/标签中文化及 F9 一键切换入口 |

---

## 4. 原版游戏更新适配标准流程（SOP）

当 Steam 推送《Esports Manager 2026》版本更新后，按以下 6 步排查与适配：

### Step 1：先让游戏冷启动一次，刷新 Interop 程序集
1. 启动一次游戏到主菜单后退出。
2. BepInEx 的 `Il2CppInterop` 会根据新的 `GameAssembly.dll` 重新生成 `<GameDir>\BepInEx\interop\EsportsManager.dll` 等代理程序集。
3. 打开 `<GameDir>\BepInEx\LogOutput.log`，重点搜索：
   - `Unity 版本自检`（确认 Unity 主/次版本是否升级）
   - `PatchSafe` / `WARN` / `MissingMethodException` / `TypeLoadException` / `Harmony`

### Step 2：执行编译检测 API 破坏性变更
```powershell
powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipLogos
```
- 如果原版重命名/删除了类、属性或修改了方法参数签名，`dotnet build` 会第一时间在编译期给出精确行号报错。
- 若编译通过但某项功能运行时未生效，先看 `LogOutput.log` 是否有 `Method not found`（特别是 `AccessTools.Method(...)` 字符串反射调用的钩子）。

### Step 3：利用内置 AI 调试桥实时探测新版游戏类结构
无需每次手动全量反编译，游戏运行后直接请求本机 `EM.AiBridgeProbe`（仅监听 `127.0.0.1:27499`）：
```powershell
Invoke-RestMethod "http://127.0.0.1:27499/health"
Invoke-RestMethod "http://127.0.0.1:27499/inspect/type?name=DataPlayer"
Invoke-RestMethod "http://127.0.0.1:27499/inspect/type?name=TournamentYearScheduler"
Invoke-RestMethod "http://127.0.0.1:27499/inspect/ui"
```

### Step 4：检查原版静态数据槽位是否增减（极易被忽略！）
原版更新若新增/重排了内置赞助商或内置赛事模板，需复查：
1. **赞助商槽位**：目前基于原版 `SlotData.mpack[16]` 共 **400 家**赞助商（ID `0`–`399`）。如果原版扩充赞助商数量：
   - 运行 [tools/extract_and_audit.py](tools/extract_and_audit.py) 重新核对原版列表。
   - 检查 [config/sponsors_realnames.json](config/sponsors_realnames.json)、[config/sponsors_countries.json](config/sponsors_countries.json)、[config/sponsors_tier_overrides.json](config/sponsors_tier_overrides.json) 是否出现新未映射槽位。
   - 如需更新离线图鉴，运行 `python tools\build_sponsors_atlas_html.py` 重建 [EM2026_Sponsors_Atlas.html](EM2026_Sponsors_Atlas.html)。
2. **赛事年度槽位**：原版 `TournamentYearScheduler.ScheduleYear` 每年默认生成 **51 个槽位**（4 Major 模板、10 T1、17 T2 [8 LAN + 9 Online]、10 T3、10 T4）。若原版改变 Major 模板数或 T1–T4 数量，检查 `DynamicTournamentModule` 中的按 `Tier` 分类与 `CupId` 绑定逻辑。
3. **汉化词条**：原版新增 UI 文案后，在游戏内打开 `F9 → Tab 3` 点击「导出未汉化探针清单到磁盘 (`untranslated_ui.json`)」，将新增词条补入 [config/zh_overrides.json](config/zh_overrides.json) 或 [config/tactics_zh.json](config/tactics_zh.json)，点热重载即可验证。

### Step 5：第三方兼容插件复核
- 检查 `EM.Framework` 是否随游戏更新发布新版本（若 `EM.Framework` 升级，核对 `Directory.Build.props` 引用）。
- 检查 `ESM26.GodPanel` 是否更新，若修改了窗口类名或字段名，复查 `TrophyAndGodPanelModules.cs` 内的反射定位。

### Step 6：版本回归冒烟清单（每次发版/适配必测）
- [ ] **转会与球探页**：打开「转会 / 球探」列表正常显示所有球员（不出现 `无结果`），能搜到自由球员 `Kimi (Andrea Kimi Antonelli)`。
- [ ] **GodPanel 转会 & 年龄联动**：通过 GodPanel 把 `Kimi` 转入玩家战队无 `NullReferenceException`；改任意球员出生年份后，选手介绍页的简介出生日期与年龄实时同步。
- [ ] **赞助商筛选与球衣**：在「赞助商」页筛选「网络安全 / 电信通信 / 域名与主机」能准确返回对应品牌，球衣贴图显示真实透明 Logo，简介中无多余“友情提醒”。
- [ ] **赛事日历与规划器**：打开「赛事」页确认 Logo 清晰无黑底隐身、无假盾牌；打开 `F9 → Tab 4` 检查本年锁定提示与明年预载规划器、T2–T4 比例与追加场次滑块正常。
- [ ] **赛中战术与自动差旅**：进一场模拟比赛确认战术页全中文；推进日期确认机票/酒店自动预订不弹窗骚扰。
- [ ] **破产解散与奖杯室**：测试解散/恢复一支 AI 队后 VRS 榜单立即刷新，且奖杯室 3D 奖杯正常渲染。

---

## 5. IL2CPP 与引擎深坑记录（严禁重踩）

1. **禁止在 Harmony Hook 中直接装箱/构造 `Il2CppSystem.Nullable<T>`，且必须用 Prefix 钩住筛选回调**
   - 在 IL2CPP 下，对 `SponsorFilterValues.Type` 等 `Nullable<Enum>` 属性执行常规读写或装箱会破坏 `HasValue`/`Value` 内存布局，导致自定义赞助商分类筛选返回 0 条结果。
   - **同时要注意同步回调顺序**：`SponsorFiltersPanel.ReadControls()` 与 `ResetAll()` 会在方法**内部**同步触发 `OnChanged` → `ChooseOfSponsors.OnFiltersChanged()` → `SponsorFilter.Matches()`。如果只挂 Postfix，下拉框选完当场会显示 `无结果`，必须离开页面再回来才出现。
   - **正确解法**（见 `SponsorRealismModule.cs`）：将 `ReadControls`、`ResetAll`、`SponsorFilterValues.Clear` 以及 `ChooseOfSponsors.OnFiltersChanged`/`CheckSearch` 全部挂为 **Prefix**，在 `Matches` 执行前先同步托管侧 `_trackedFilterType`，再于 `SponsorFilter.Matches` 的 Prefix/Postfix 中临时交换 `sponsor.Type` 为哨兵枚举值（`15/16/17`）。

2. **新建 `DataTournament` 必须先设合法 `DateEnd` 再调用 `Setup()`**
   - `DataTournament.Setup(prize, ers)` 内部会通过 `DateEnd.AddDays(-N)`（`DateTime.AddTicks`）计算开赛/报名日期；若对刚 `new DataTournament()` 的对象直接调用 `Setup()`（此时 `DateEnd` 为 `0001-01-01`），会立即抛出 `ArgumentOutOfRangeException`，导致额外加场 T3/T4 全部失败（显示追加 0 场）。
   - **正确顺序**：先计算并赋值合法 `DateEnd` 与 `HasSchedule = true` → `CreateStages()` → `Setup(prize, ers)` → 校验 `DayLength` 并 `Initialize()` → `DataTournaments.Add(nt)`。

2. **自建自由球员 `DataPlayer` 的必需子对象约束**
   - 仅仅 `new DataPlayer()` 注入会导致转会页排序/筛选抛异常（界面变成 `无结果`），且 GodPanel 转会报 `NullReferenceException`。
   - **必须满足以下全部不变量**（见 `CustomPlayersAndBioSyncModule.cs` → `EnsurePlayerSubObjects`）：
     - 使用 `new DataPlayer(true)` 构造（或确保 `Attributes` 非空）；
     - 自由球员 `TeamId` 必须是空字符串 `""`，**绝不能为 `null`**；
     - `Contract` 必须非空：`new MemberContract(p)` 且 `IsContract = false`，调用 `Initialize(p)`；
     - `MentalStatus`、`PhysicalStatus(p)` 必须非空；
     - 潜力值必须调用 `SetAuthoredPotential(0.94f)`（范围 `0f..1f`，**切勿传 8.0/94 之类的非归一化数值**）；
     - 对已存在该球员的旧存档，注入逻辑必须幂等执行 `EnsurePlayerSubObjects` 自动自愈。

3. **Major 3D 奖杯死锁规则**
   - 游戏内 3D 奖杯模型由赛事的 `CupId` 决定。动态轮换 Major 城市时，**绝不可篡改或清空原版 Major 槽位的 `CupId`**，否则奖杯室会丢模或退化为占位方块。

4. **动态赛事编辑锁与自然年周期**
   - 游戏底层按**自然年**触发 `TournamentYearScheduler.ScheduleYear`。
   - 允许在 `F9` 中实时重排本年赛事的前提是：**本年全部赛事（含纯 AI 赛事）均未开始报名**（`State == Upcoming`、`Participants.Count == 0`、`MatchIdList.Count == 0`、`today < DateRegistration`）。一旦任意赛事开始报名，必须锁死本年编辑，仅允许编辑写入 `next_cycle_plan.json` 供下一年自动消费。

5. **Logo 资源制作与暗色 UI 规范**
   - 游戏卡片底色为深蓝灰（约 `#17223a`），**纯黑字/深色单色透明 Logo 会直接隐身**。
   - 抓取赛事 Logo 优先走 **Liquipedia Counter-Strike / Commons API**（`https://liquipedia.net/counterstrike/api.php`、`https://liquipedia.net/commons/api.php`），必须带描述性 Bot `User-Agent` 与 `Accept-Encoding: gzip` 并礼貌限速，优先取 `*_darkmode.png` > `*_allmode.png`。
   - 抓取品牌/SVG 走 Wikimedia Commons 时务必带 `iiurlwidth=512` 获取服务端预渲染透明 PNG，避免本地 SVG 字体缺失。
   - 所有赛事/赞助商图标统一输出 **512×512 RGBA PNG**，主体缩放至 `464×464` 内居中留边，并经深色背景拼图人工肉眼核验后再同步。

6. **赞助商文案隔离原则**
   - [config/custom_sponsors.json](config/custom_sponsors.json) 中：
     - `DescriptionZh`：仅放正式品牌介绍，**严禁**混入“友情提醒 / 风险提示 / 吐槽”等破坏游戏沉浸感的元文案；
     - `AtlasNote`：专门存放图鉴趣味备注/科普提醒，**仅**渲染在离线 [EM2026_Sponsors_Atlas.html](EM2026_Sponsors_Atlas.html) 弹窗中，游戏内永不显示。

---

## 6. 核心配置文件一览 (`config/`)

| 文件 | 作用 |
|---|---|
| `zh_overrides.json` | 通用 UI/系统漏翻词条热重载字典 |
| `tactics_zh.json` | 赛中战术与策略专有中文术语字典 |
| `godpanel_zh.json` | GodPanel 桥接汉化词表 |
| `t1_pool.json` | 27 项 T1 旗舰/巡回/经典复古赛事池（含 `LogoKey`、`CupId`、`TrophyStyle`） |
| `tournaments_pool.json` | 78 项 T2–T4 动态轮换赛事池（含权重、冷却、LAN/Online 属性、`LogoKey`） |
| `major_cities.json` | 21 座 Major 轮换主办城市（20 历史/官宣 + 拉斯维加斯彩蛋） |
| `trophy_styles.json` | 奖杯室自定义金属/发光色系与按赛事覆写规则 |
| `sponsors_realnames.json` | 原版 400 家假名赞助商 → 真实品牌名与中文简介映射 |
| `sponsors_countries.json` | 原版 400 家赞助商真实总部国家修正表 |
| `sponsors_tier_overrides.json` | 110 家原版离谱分级赞助商的 S/A/B/C/D 平衡修正表 |
| `custom_sponsors.json` | 257 家新增真实赞助商完整定义（含独立分类 `15/16/17`、`AtlasNote`、官网、LogoKey） |

> 运行期由插件自动生成并持久化的用户状态文件（位于 `<GameDir>\BepInEx\config\EM.ModSuite\`，不纳入源码仓库）：`disbanded_teams.json`、`tourney_history.json`、`next_cycle_plan.json`、`untranslated_ui.json`、`probe\`。

---

## 7. Git 仓库管理规范

- **已纳入版本控制**：`src/`（全部 C# 源码与 `.csproj`）、`config/`（11 份配置文件）、`tools/`（构建同步脚本、图鉴生成器与数据工具）、`assets/tournaments_png/`、`assets/sponsors_png/`、`assets/players_png/`、`assets/vanilla_sponsors_png/`、`Directory.Build.props`、`README.md`、`DEV_REFERENCE.md`、`EM2026_Sponsors_Atlas.html`。
- **已由 `.gitignore` 排除**：`.dotnet/`（本地 SDK 二进制）、`backups/`（同步时间戳快照）、`src/**/bin/`、`src/**/obj/`、`assets/sponsors_raw*`、`assets/sponsors_fix/`、Python 缓存与系统临时文件。
- 每次完成大功能或适配完一次原版更新后，建议先跑一遍 `sync-to-game.ps1` 验证编译零警告，再按语义化提交信息 commit，并在必要时打 Git Tag（如 `v1.0-unity6000.5.10f1`）。



## 6. 队伍误解散完整回退（v2 快照）

> 误操作批量解散后，旧版仅清除 IsDisbanded，没有恢复被清空的阵容、赞助、预算和未开始赛事报名。v2 起改为破坏前持久化完整快照。

### 6.1 新增能力

| 能力 | 说明 |
|---|---|
| 破坏前快照 | KillTeam 在写入 IsDisbanded 和清空阵容/赞助前，先写 disbanded_teams.json.tmp，原子替换主文件并保留 .bak。 |
| 单队真回退 | RestoreTeam 恢复 IsDisbanded、选手 Retired/WillRetire/TeamId、MainSquad、FullSquad、FullStaff、SponsorList、四项预算和赛事报名。 |
| 一键全恢复 | F9 第 1 页新增「一键全恢复」，调用 BankruptTeamModule.RestoreAllDisbanded()。 |
| 旧记录迁移 | 用 AffectedPlayerIds 重建 MainSquad（前 5 人）和 FullSquad，恢复自由人并重新挂回原队；已转会选手不强行拉回。 |

### 6.2 使用流程

1. 关闭游戏，在 . 执行 `powershell -ExecutionPolicy Bypass -File .\tools\sync-to-game.ps1 -SkipLogos`。
2. 启动游戏并载入出问题的存档，按 F9 进入「1. 破产解散队伍」。
3. 点击右上角「一键全恢复」，状态栏会显示恢复的战队/选手/赛事数量。
4. 保存游戏；建议保留 BepInEx\config\EM.ModSuite\disbanded_teams.json.bak。

### 6.3 注意

- 旧记录没有保存赞助商 ID，迁移时会调用 DataTeam.InitSponsors() 重建默认赞助；新版快照可完整还原。
- 已结束赛事的奖杯和历史不会被删除，本回退只补回被 RemoveParticipant 移出的未开始赛事。
- 恢复后会删除对应记录，避免下次载入时 IsDisbandedSafe 再次把队伍标成解散。

## 9. 深度恢复（旧回退记录已被删除时）

F9 第 1 页新增「深度恢复(其他存档)」。它会扫描所有非玩家队中 IsDisbanded=true、FullSquad=0 或 MainSquad<5 的战队，并通过 SlotController.LoadSlot 读取其它存档槽，按队伍 ID 补回阵容；最后用游戏自带 default.emdb 的 roster_order.json / Players.csv 兜底。
只补回自由人或仍属于该队的选手，已正常转会到其他俱乐部的选手会跳过；玩家自己执教的队伍完全跳过。执行前会自动复制当前 SlotData.mpack 为 .deeprecover_时间戳.bak。
## 10. EM.Sdk 胜率 / 单场 MVP 钩子兼容修复

游戏更新后 MatchesEngine.GetTeamOneWinPercentage 改名为 GetTeamOneSeriesChance，且 EndMatch 变为 1/2/3 参数重载，导致 EM.Sdk.CompatibilityGate 按方法名探测时误判缺失并打印已禁用注入。
EM.AiBridgeProbe 新增 SdkHookCompatModule：修正 CompatibilityGate.ProbeSignature 的名称/重载探测；安装 GetTeamOneSeriesChance -> WinrateHooks.Postfix；安装 EndMatch(2/3) 去重 -> MatchHooks.PostfixEndMatch；安装 AutoGenerateMatch -> MatchHooks.PostfixAutoGenerate；并接管 EM.Sdk 的 WinrateHooks.TryInstall / MatchHooks.TryInstall。
验证结果：三件套 hook 签名自检均为 11/11 全部就位，CompatibilityGate Passed=True，不再输出胜率/单场 MVP 缺失警告。

## 11. 历史自由球员重新归队

深度恢复现在会读取所有非当前存档槽，统计每名自由球员的历史 TeamId 归属；按出现次数多数决定原队，并在目标队非玩家队、且历史归属至少出现 2 次或目标队有空位时重新挂回。不会把其他队正常签下的球员拉走，也完全跳过玩家执教队伍。
本次验证：donk 从自由球员恢复至 Team Spirit，并重新进入主阵容；共重新归队 321 名历史自由球员。

## 12. VRS 积分与破产排名重排

深度恢复会先强制初始化 DataTeams.ERSTable()，避免懒加载导致队伍 ERS 暂时显示为 400 时被错误覆盖；对当前 ERS/StartERS 已丢失的队伍，优先从历史存档参考值恢复。
新增 BankruptTeamModule.RepairErsRankings()：按当前积分重新生成连续名次，并写回每支队伍的 PrevRank，修复第1破产后第2仍显示第2的 UI 排名错位。AI Bridge 路由 GET /repair/rankings。
验证：修复后 VRS 前 8 名为 Spirit/Falcons/MOUZ/9z/Vitality/NAVI/Legacy/FURIA，rank 与 prevRank 连续一致，无破产队伍残留。

## 13. 编辑球衣崩溃修复

崩溃根因是实验性的 KitSponsorSlotsFix：它把球衣编辑器赞助位从 6 扩展到 9，并会向玩家队 SponsorList 强制补入签约赞助商。玩家队点击编辑球衣时，原生 KitEditor 对超过 6 个赞助位/Draft 条目处理不安全，导致游戏原生崩溃。
现已新增配置 [KitEditor] EnableExtraSponsorSlots，默认 false；关闭时不再安装 KitLayout.SponsorAnchors / KitEditorDraft / KitEditorWindow.DecalEntries / ShirtController.Bake 的 9 槽补丁。验证：Solstice 队点击编辑球衣可正常打开，游戏不再崩溃。

## 14. 九赞助位安全实现

崩溃根因已确认：KitEditorDraft 构造期间 SyncUserTeamSponsorList 直接修改 team.SponsorList，原生 KitEditor 正在使用该列表，导致原生崩溃。
安全实现：保留 KitLayout.SponsorAnchors 扩展（最多 9 个锚点）；KitEditorDraft 构造不再注入/修改 SponsorList；仅在 KitEditorWindow.DecalEntries 原生列表生成后追加只读额外赞助行；ShirtController.Bake 不再修改列表。
配置 [KitEditor] EnableExtraSponsorSlots 默认 true。验证 Solstice：球衣编辑器打开不崩，teamSponsors 与 draftSponsors 一致，decalRows 包含 8 个赞助 + 旗帜 + 队徽。

## 15. 九赞助位与赞助轮换独立性说明

ShirtController.Bake 原来的 SponsorList 注入只是视觉同步，不属于 919246c 的赞助任务轮换逻辑。919246c 的核心仍是 DataSponsor.GenerateNewQuests 前缀（排除 Charity）、DataTournament.Finish Postfix（Major 完赛后轮换全部赞助任务）、SponsorsEventEngine.Start 回填缺失任务；这些均不依赖 KitEditorDraft。
为避免旧存档 SponsorList 缺失影响球衣显示，已把安全补齐移动到 SponsorsEventEngine.Start 后置：SyncUserTeamSponsorListSafe()，仅在赞助引擎生命周期执行，不在 KitEditorDraft 构造期间修改列表。

## 16. 球衣编辑器中线自动吸附

新增 KitEditorCenterSnapModule：在原生 KitEditorWindow.OnShirtDrag / OnShirtUp 执行完成后，读取 SelectedDrawn() 的 U 坐标；当 |U - 0.5| 小于阈值时，通过 KitEditorDraft.MoveDecal 将图案/赞助商吸附到球衣中线，再调用 Changed() 刷新。
配置：[KitEditor] AutoAlignCenterline = true；AutoAlignCenterlineThreshold = 0.035。不修改 Draft 构造、不触碰 SponsorList，因此不影响九赞助位与赞助任务轮换。

## 17. F9 面板新增中线吸附开关

F9 → 4. 动态赛事 / 奖杯 / 抠图 → 基础开关页新增全宽开关「球衣编辑器中线自动吸附」，直接绑定 SuiteConfig.AutoAlignKitCenterline，与配置文件双向同步。开启时拖动图案/赞助商靠近 U=0.5 自动吸附。

## 18. 中线拖拽按住键

新增 [KitEditor] CenterlineHoldKey 配置，默认 LeftShift。球衣编辑器中按住该键拖动任意图案/赞助商时，无视自动吸附阈值强制保持 U=0.5；松开后恢复正常自由拖动/靠近吸附。

## 19. 中线拖拽未生效修复

仅靠 OnShirtDrag Postfix 可能因为选中贴花尚未 Materialize 而拿到 null，导致按住 Shift 看起来无效果。现改为三层兜底：KitEditorDraft.MoveDecal Prefix 直接改写传入 U=0.5；KitEditorWindow.Update Postfix 在左键+HoldKey 按住时持续校正 SelectedDrawn() 或 draft.Find(selectedKind, selectedRef)；OnShirtDrag/OnShirtUp 仍保留作为收尾。
配置：[KitEditor] CenterlineHoldKey 默认 LeftShift。验证启动日志应出现 Installed MoveDecal prefix + drag/up/update fallback。

## 20. 中线吸附修正：按正/反面岛中心对齐

球衣贴花 U 坐标是整张球衣 UV 的全局坐标，不是每个岛内的 0..1。直接使用 U=0.5 会落在正面/背面岛之间的边界，所以看起来跑到侧面/错误位置。
现在通过当前 ShirtController.Layout.TryGetIsland(decal.Island) 读取 KitIsland.Uv，目标 U = Uv.x + Uv.width * 0.5。实测正面岛中心约 0.2427，背面岛中心约 0.7224；袖岛也按各自岛中心处理。MoveDecal Prefix、Update 兜底和拖动收尾均使用该岛中心。


---

## 21. 赞助商体系扩展（700 商业 + 20 公益）、9 槽位与任务轮换（补录）

> 补录 2026-11-27 ~ 2026-11-29 期间已完成但尚未写入本参考文档的赞助商与任务改动（对应提交 `1375fdb` ~ `b84e086`）。

### 21.1 规模与分类扩展
- **总规模**：原版 400 家商业赞助商 + Mod 新增 300 家商业赞助商 = **700 家商业赞助商**；另独立收录 **20 家公益伙伴**（`UNICEF`、`UNHCR`、`ICRC`、`Doctors Without Borders`、`WWF`、`World Food Programme`、`WHO`、`UNESCO`、`Save the Children`、`Greenpeace`、`The Nature Conservancy`、`Habitat for Humanity`、`Special Olympics`、`Make-A-Wish`、`St. Jude`、`AbleGamers`、`Gamers Outreach`、`Child's Play`、`One Foundation`、`Project Hope`），总计 **720 家**。
- **6 个独立自定义分类**（均采用 `SponsorType` 哨兵枚举 + `GetEffectiveCategory` 冲突隔离，与原版分类互不冲突）：
  - `#15` `网络安全 / Cybersecurity`
  - `#16` `电信通信 / Telecom`
  - `#17` `域名与主机 / Web Hosting`
  - `#18` `大型机械 / Heavy Machinery`（11 家重工/航空巨头）
  - `#19` `公益 / Charity`（20 家公益伙伴，月赞助额通过 `OnCalculateIncomePrefix` 与 `ChooseOfSponsors.ChooseSponor` Postfix 锁定为象征性 `$50–$200`）
  - `#20` `人工智能 / AI`（23 家 AI 品牌从 `Infrastructure` 拆出，可与基础设施同时签约互不冲突）
- **品牌与数据修正**：原版 `Discord` / `Discord Nitro` 修正归类至 `Media`；`LC IMI` 归入 `Lifestyle`；`ASUS ROG` 规范为 `ASUS`；新增 [config/sponsor_briefs.json](config/sponsor_briefs.json)（720 条按品牌单独编写的主营业务简介）；通过 `extract.py` 输出 5 份纯文本 JSON（`EM2026_All_Sponsors.json`、`EM2026_Mod_S.json`、`EM2026_Mod_AB.json`、`EM2026_Mod_CD.json`、`EM2026_Humanitarian_Agency.json`）。

### 21.2 最大可签约赞助商 6 → 9 与 UI 适配
- **IL2CPP 安全绕过**（`SponsorRealismModule.cs`，提交 `5e7219a`）：禁止 Hook 字段访问器 `get_MaxSponsors` 或短方法 `ReturnSponsorsCount`（会导致读档原生崩溃）；改为在 `SendOffer` / `ContractSponsor` 前后暂存/恢复超出的赞助商状态与 `team.SponsorList` 条目，并在 `ChooseOfSponsors.RenewStatus` Postfix 中于未满 9 家时解锁签约按钮。
- **我的赞助商 9 槽位 UI**（`SponsorSlotsUi.cs`）：Hook `ChooseOfSponsors.CheckSearch` / `RenewFound` / `OnDisable`，在原 6 行高度内自适应缩放展示全部 9 个赞助商卡片，并渲染「槽位 N · 空闲」占位行。

### 21.3 商业赞助商原生任务补齐、Major 周期自动轮换与公益排除
- **补齐与轮换**（提交 `919246c`）：新增商业赞助商注入时调用原生 `GenerateNewQuests()` / `InitializeQuest()`；读档时在 `SponsorsEventEngine.Start` 后置调用 `BackfillMissingSponsorQuests()` 回填旧档空任务；Hook `DataTournament.Finish` Postfix，每当 `TournamentType.Major` 完赛（无论玩家是否参赛），自动代领已达成未手领的奖励，并调用 `RotateAllSponsorQuests()` 刷新全部商业赞助商任务。
- **公益赞助商彻底排除任务**（提交 `b84e086`）：Hook `DataSponsor.GenerateNewQuests` 与 `DataSponsor.InitializeQuest` Prefix，凡 `IsCharitySponsor` 一律拦截返回 `false` 并清理已有任务（`ClearCharityQuests`）；`ApplyToLiveDatabase`、`BackfillMissingSponsorQuests`、`EnsureSponsorHasQuests` 与 Major 轮换均跳过公益分类。

---

## 22. F9 总控中心一键日志与诊断导出（补录）

- 在 [SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs) 的「2. 汉化 & VRS 真实化」页签新增「一键导出控制台日志与诊断报告」与「打开日志导出文件夹」按钮（提交 `1375fdb`）。
- 使用 `FileShare.ReadWrite` 安全拷贝 `BepInEx\LogOutput.log`、Unity `Player.log` 并生成 `Diagnostic_Summary.txt` 至 `<GameDir>\BepInEx\config\EM.ModSuite\exports\log_export_<timestamp>\`，便于定位运行期问题。

---

## 23. 独立玩法修复插件 EM.SimFixKit 接入说明（补录）

> 对应提交 `fea754f`，完整架构与配置参考见 [PROJECT.md](PROJECT.md)。

- **定位**：独立 BepInEx 6 IL2CPP 插件 `src/EM.SimFixKit/EM.SimFixKit.csproj`（GUID `com.em2026.simfixkit`），不依赖套件内其他三个 DLL，可独立启用或共存。
- **三大模块**：
  1. `BuyPhaseModule`：Postfix Hook 私有嵌套类 `MatchAIGenerator+TeamEconomy.PlanBuy(bool)`，当队内经济低于配置阈值（默认 `4500/2500/1500`）时逐级降档起枪（`FullBuy -> SemiBuy -> ForceBuy -> Eco`），仅降不升。
  2. `SimOddsModule`：Prefix Hook `MatchAIGenerator.RoundChanceForMapChance(double)`，使用 `odds^k / (1 + odds^k)`（默认 `k = 1.15`）陡化回合胜率曲线，减少速模爆冷。
  3. `SaveSnapshotModule`：Postfix Hook `CalendarController.NextDayDate()`，按游戏日自动备份 `.emdb` 存档至 `persistentDataPath/EM2026_SimFixKit/Snapshots/`（默认保留 30 份）；支持 `F7` 手动快照、`F8` 5 秒内双击确认回档（覆写前先生成 `_prerestore` 安全副本，回档后需重启游戏生效）。
- **部署注意**：`tools/sync-to-game.ps1` 暂未自动拷贝 `EM.SimFixKit.dll`，需按 [PROJECT.md](PROJECT.md) 说明手动复制到 `<GameDir>\BepInEx\plugins\EM.SimFixKit\`。

## 24. 2026-11-30 静态检查修复与发布包更新

- `SaveSnapshotModule` 使用 `SlotController.CurrentSlot` 定位 `Save/<槽位>/SlotData.mpack`，按槽位隔离快照和保留数量。自动快照在当前槽位和游戏日内仅在复制成功后去重，快照内容取自磁盘。
- F8 在同一槽位内 5 秒内二次确认，将该槽最新的常规快照复制到 `restore.pending`。下次插件启动用文件替换操作恢复存档并生成 `_prerestore_*.mpack`。失败会保留待恢复副本并记录日志。此前的 `.emdb` 文件和安全副本均不进入常规快照候选。恢复范围为 `SlotData.mpack`。
- F7/F8 监听器在挂载前注册 IL2CPP 类型，并提供 `IntPtr` 构造器。球衣扩槽保留第 7–9 位默认锚点补丁，删除未注册的构造器和贴花列表处理，以及无操作的 `Bake` 前缀。启动日志对应实际补丁。
- 同步脚本会构建、备份并同步四个插件。此轮也刷新了 `Release` 本地整合包中的四个 DLL、配置和离线图鉴。四项目构建零警告、零错误，临时目录中验证了分槽快照、延迟回档、回档安全副本、同步及已有插件回滚。游戏内热键与读档仍待实机验证。

## 25. 2026-11-30 队徽离线自检与自动补图

- 在现有 Workshop 离线素材补图路径中增加战队队徽自检。队伍数据库初始化后，首次渲染队徽时按存档 `DataTeam.LogoKey` 汇总离线候选。没有 LogoKey 的请求使用游戏传入的 ID。
- 仅在队徽为空或使用已核实的原版 `defaultTeam` 占位图时加载离线队徽。已正常显示的内置、工坊和本地覆盖图保持优先。相同键按女子战队队徽包、EM26 Logo Megapack、其余工坊项 ID 排序，读取失败时尝试下一份。
- BepInEx 日志以 `[TeamLogoFallback]` 记录自检、替换成功、缺文件或解码失败。补图在内存中完成，无需复制 PNG 到本地覆盖目录，也无需写入存档。
- Release 构建零警告、零错误。使用存档槽 `50989` 的 130 个候选键和本机工坊目录，通过隔离测试验证了选图顺序、已有图保护、失败重试和日志。综合套件 DLL 已单独备份并更新至游戏及本地整合包，游戏内画面待验证。
- 实机补充验证：载入 `50989` 后自检覆盖 475 支，198 个键在工坊索引中有候选（包含已能由游戏正常显示的队徽）。首页确认女子战队和榜尾 SINQU REHTI、SKADE、BTH Esports 均显示队徽，`SlotData.mpack` 哈希一致。本次运行游戏正常挂载工坊，离线替换分支已做隔离测试，尚未在禁用工坊的实机环境复现。

## 26. 2026-11-30 独立全屏开场署名及图鉴声明

- `LoadingCreditsModule` 在启动场景的 `IntroView.Start` 创建独立的全屏 Canvas。黑金场馆图覆盖整屏，底层另外提供不透明深色底。进入主菜单或 Intro 销毁时移除署名并释放纹理。该模块不挂接 `LoadingScreenView`，因此后续原版读档和场景加载照常显示。
- 署名内容的唯一来源为 `assets/loading_credits/credits.txt`，作为资源内嵌于综合套件 DLL。图鉴构建器读取同一份文件并输出隐藏声明。图鉴现有 HTML 和本地发布包中的 HTML 均已更新。
- 品牌图示顺序为赫尔城中文站、Gemini、DeepSeek、Xing、GPT、Claude。赫尔城徽章根据用户提供的参考图通过 ImageGen 产生透明版本，场馆背景通过 ImageGen 生成。Gemini 使用 Google 的官方图标，Xing 使用 XingChen-AGI 官方组织标识，另外三项沿用已有图鉴素材。
- Release 构建通过，零警告、零错误。确认八项内嵌资源齐全，已核对 HTML 文案与资源文件完全一致。综合套件 DLL 和发布包校验通过。最终全屏版尚未做实机画面验收。

## 27. 2026-11-30 赛中战术汉化与 SimFixKit 实测

- 回合准备页按战术 ID 调用 `TacticsLocalization.GetDesc` 获取本地化说明，处理 UI 动画延迟写回英文的情况。对使用原始说明的游戏入口，按当前地图和默认战术原句匹配。已识别的自定义战术保留自己的说明。
- 扫描了 648 个默认战术。新增 75 个名称覆盖和 183 个说明覆盖，主要补齐地图站位术语。将比赛顶部 LIVE 汉化为「直播」，并覆盖 SimUi 战术筛选的「风俗」误译。实机战术预览读到了中文「提速中路」和神庙说明，另通过运行中游戏数据确认「夹击 B 点」的中文说明。退出原对局后的最终 DLL 未在同一回合准备页做画面对照。
- SimFixKit 用原生 `TeamEconomy.PlanBuy` 做开关及阈值对照。默认阈值在 13 个资金样本上与原版相同，临时调高对应阈值后，全起降半起、半起降强起、强起降经济局均通过。
- 修正旧胜率模块把整图输入直接当作回合概率的问题。现通过 Postfix 对原版回合概率应用赔率指数。75% 整图输入在旧版得到 77.96% 的单回合概率，新版由原版的 56.35% 调整至 57.29%。50% 保持不变。
- 原生快生成器在两项调用测试中产生了回合，带回调的一次记录了 14 个回合，但未观测到 `PlanBuy` 或胜率换算钩子的调用。当前结果只验证两个目标函数本身，未证明真实速模或 3D 对局会经过它们。临时诊断 DLL 已从游戏插件目录移除。
- 四项目构建零警告零错误。本轮的两个 DLL、两份配置同步到游戏目录和整合包，并核对哈希。原存档 `50989/SlotData.mpack` 的哈希在验证前后保持一致。

## 28. 2026-11-30 首页与赛事页赛事图标点击跳转修复

- **根因**：此前 `DynamicTournamentModule` 对 `ImageLoader.Init` / `ImageLoader.InitTournamentByLogoKey` 使用 Prefix 提前返回，跳过了原版初始化；且原版在首页顶部/焦点赛事图标（`HomeTourneyIcon`）、首页今日比赛赛事小标（`HomeMatchObj`）与赛事列表行图标（`TournamentsRow`）上缺少稳定的图标点击跳转入口。
- **改动**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - 将 `ImageLoader.Init` 与 `ImageLoader.InitTournamentByLogoKey` 补丁改为 Postfix，保留原版初始化后再覆盖自定义 `LogoKey` 图标。
  - 新增 `OnTournamentsRowInit`（Postfix `TournamentsRow.Init`），为列表 `_logo` 挂载透明点击层 `EM.ModSuite.TournamentLogoClick` 并复用原版 `ClickDetails()`。
  - 新增 `OnHomeTourneysSetup`（Postfix `HomeTourneyIcon.Setup` 全部重载）与 `OnHomeMatchSetup`（Postfix `HomeMatchObj.Setup`），为首页顶部/焦点/Major 图标及「今日比赛」赛事小标挂载可复用的点击层，点击后调用 `MainWindows.Instance.SwitchWindows("Tournament", DataTournaments.Get(id), false)` 打开对应赛事详情；控件复用时先清空旧监听防止串跳。
- **验证与同步**：已在游戏内实机确认首页顶部图标、科隆 Major 大图标、今日比赛赛事小标及赛事列表图标点击跳转均恢复正常，BepInEx 日志无 `[DynamicTourney]` 异常。已将验证通过的 `EM.ClubAndTourneySuite.dll` 同步至游戏目录与 `Release` 本地整合包并核对 SHA256 一致。

## 29. 2026-11-30 CustomPlayers 更新适配与首页小头像点击修复

- **更新适配**（[CustomPlayersAndBioSyncModule.cs](src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs)）：
  - `DataPlayers.InitializeInternal` 补丁改为显式指定两个重载参数类型（`IEnumerable<DataPlayer>` 与 `IReadOnlyDictionary<string, DataPlayer>`），消除启动期 `Ambiguous match` 补丁失败。
  - 移除无法在 IL2CPP 下原生挂钩的 `DataUser.set_BirthDate` 补丁（`TickLiveSync` 与 `PlayerOverview.Init`/`Renew` 已覆盖生日与简介同步），消除 `Il2CppInterop` 字段访问器警告；并将 `OnPlayerOverviewInitPostfix` 参数签名对齐为 `DataUser`。
- **首页小头像与自定义球员点击**：
  - 新增 `HomeTeamMember.Setup(string, MessageTone)` 与空槽 `HomeTeamMember.Setup()` Postfix，挂载置顶透明点击层 `EM.ModSuite.HomeMemberClick`，点击后打开对应球员资料页。
  - 新增 `ImageLoader.OnClick` 与 `MainWindows.ClickPlayer(string)` Prefix，对 `custom_player_*`（含安东内利）按 `Id` 兜底打开球员资料页，避免 `Id != Nick` 导致无法点击。
- **验证与同步**：Release 零警告零错误编译，实机确认首页安东内利小头像可正常点击进入资料页，新版 `EM.ClubAndTourneySuite.dll` 已同步至游戏目录与 `Release` 本地整合包并核对 SHA256 一致。
- **IL2CPP 泛型共享补丁修正**：日志复核发现挂钩继承自 `DataBase<TSelf, T>` 的泛型方法 `InitializeInternal(IReadOnlyDictionary<string, T>)` 会命中共享原生函数指针，导致 `EntityStats` 等其他表初始化报 `MethodAccessException`；已移除 `DataPlayers` 与 `DataTeams` 对 `IReadOnlyDictionary` 重载的挂钩，仅保留各自重写的具体 `IEnumerable` 方法。重编零警告零错误并已同步至 `Release` 整合包（SHA256 `C18BD7C2...`，游戏目录待关机后覆盖生效）。
- **静态复核与正式部署**：经 `EsportsManager.dll` 元数据核验，`DataPlayers` 仅声明 `InitializeInternal(IEnumerable<DataPlayer>)`（`IReadOnlyDictionary` 属继承泛型方法），而 `DataTeams` 自身同时声明了 `IEnumerable<DataTeam>` 与 `IReadOnlyDictionary<string, DataTeam>` 两个具体重写，不存在泛型共享冲突；已恢复 `DataTeams` 字典重载挂钩以完整保留队徽自检重置逻辑。确认 `DataUser.BirthDate` 为原生字段（`NativeFieldInfoPtr_BirthDate`），移除 `set_BirthDate` 后生日/简介联动仍由 `PlayerOverview.Init`/`Renew` 与 `TickLiveSync` 完整覆盖。最终零警告零错误构建已同步至游戏目录与 `Release` 整合包（三处 SHA256 一致：`E60EF83F...`）。

## 30. 2026-11-30 点击「继续」崩溃修复（`VrsModel.TierWeight` 短跳转跳板冲突）与点击委托加固

- **问题根因**：解析两份崩溃转储（`EsportsManager.exe.58408.dmp` / `36324.dmp`）的异常寄存器现场（`RIP = 0x7ff91f453849`, DEP 执行冲突 `rw=8`, `RSP` 返回地址指向 `GameAssembly.dll+0x415ade`）定位到真正诱因为 `EM.ZhAndVrsPatch` 对短方法 `VrsModel.TierWeight(TournamentType)`（`GameAssembly.dll+0xd54ab0`）的 Harmony 挂钩。该方法开头 20 字节连续包含 4 条 2 字节相对短跳转（`sub ecx,1; je rel8`），Dobby 重定位跳板时导致分支跳转至不可执行内存，在推进日期触发 `VrsModel.Compute` 命中该分支时引发 `0xc0000005`（CoreCLR 终止于 `coreclr.dll+0x1d1fdd`）。
- **修复内容**：
  - [ZhAndVrsPlugin.cs](src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)：移除 `VrsModel.TierWeight` 补丁，保留 `VrsModel.Compute` Prefix 注入 Valve VRS 参数；实机验证点击「继续」恢复正常推进。
  - [CustomPlayersAndBioSyncModule.cs](src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs) 与 [ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)：`HomeMemberClick` 与 `TournamentLogoClick` 统一改为首次创建按钮时只注册一次 `UnityAction` 委托，刷新时仅更新托管字典，不再反复 `RemoveAllListeners()`；首页小头像使用 `HomeTeamMember.Setup(string, MessageTone)` Postfix（不挂钩无参短方法 `HomeTeamMember.Setup()`）。
- **编译与同步**：`EM.ZhAndVrsPatch.dll`（`3C35AED8...`）已零警告编译并同步至游戏目录与 `Release` 整合包；`EM.ClubAndTourneySuite.dll`（`F362283C...`）已零警告编译并同步至 `Release` 整合包，待游戏退出后覆盖至游戏目录。

## 31. 2026-11-30 瑞士轮/淘汰赛/小组赛/首页比赛战队小图标点击补全

- **问题原因**：瑞士轮小组赛对阵图（`TournamentGroupSwissMatch`）、淘汰赛对阵图（`TournamentPlayoffMatch`）、小组赛积分榜（`TournamentGroupRow`）与首页今日比赛（`HomeMatchObj`）中的战队小图标（`ImageLoader` / `TeamLogoPrefab`）缺少直达俱乐部详情页（`Organization`）的点击入口。
- **改动**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - 抽象通用单次注册 `UnityAction` + 托管字典点击层 `BindImageClick`，为 `TournamentGroupSwissMatch.Init`（`_team1`/`_team2`）、`TournamentPlayoffMatch.Init`（`_logo1`/`_logo2`）、`TournamentGroupRow.Init`（`_logo`）与 `HomeMatchObj.Setup`（`team1`/`team2`）补齐点击直达 `Organization` 页面的绑定，不挂钩短方法 `SetEmpty`/`Clear`。
- **编译与同步**：Release 零警告零错误编译通过，已同步至 `Release` 整合包（SHA256 `B2051516...`，待游戏退出后部署至游戏目录）。

## 32. 2026-11-30 双页开场扉页（署名页 + 免责声明/制作人页对半平分）

- **第二页素材**（[disclaimer_overlay.png](assets/loading_credits/disclaimer_overlay.png)）：
  - 基于同一黑金电竞场馆底图（`backdrop.png`）风格设计 1920×1080 透明叠加层，采用暗金半透明玻璃卡片与 **Palatino Linotype + Georgia + Candara** 英文排版组合（替代微软雅黑），去除全部中文标点并完整呈现 Disclaimer、Producer（`A3200006431`）、Executive Producer（`Cao Hongqian` 及履历说明）与 Communication 联系方式。
- **时间平分与切换逻辑**（[LoadingCreditsModule.cs](src/EM.ClubAndTourneySuite/LoadingCreditsModule.cs)、[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - Prefix 挂钩 `IntroView.WaitIntro(float duration)` 读取开场总等待时长，将展示时间 50% / 50% 均分给第一页（团队/AI 署名页）与第二页（免责声明与制作人页）；未触发前默认回退 2.8 秒切换。
  - 在 `SuiteUiBehaviour.Update()` 中逐帧驱动 `LoadingCreditsModule.Tick(Time.unscaledDeltaTime)`，通过双 `CanvasGroup` 实现 0.35 秒平滑淡入淡出切换。
- **编译与部署**：Release 零警告零错误编译通过，校验 9 项内嵌资源完整，已同步覆盖至游戏目录与 `Release` 本地整合包（三处 SHA256 一致：`E70997EB...`，同时包含上一轮瑞士轮/淘汰赛/小组赛/首页战队小图标点击修复）。
- **启动栈溢出修正**：实机启动崩溃转储（`61036.dmp`）定位到在 IL2CPP + HarmonyX 下给返回 `IEnumerator` 协程的 `IntroView.WaitIntro(float)` 打 Prefix 会导致 `il2cpp_runtime_invoke` 无限重入（796 层栈溢出 `0xc00000fd`）。现已移除 `IntroView.WaitIntro` 补丁，改为在 `IntroView.Start` Postfix 中通过反射读取 `_videoPlayer.clip.length * 0.5`（默认回退 2.8 秒）确定切换时机。重编零警告零错误并已同步至游戏目录与 `Release` 整合包（三处 SHA256 一致：`EDEAC0DD...`）。
- **启动栈溢出真正根因修正（ICF 折叠空壳方法）**：复查 `52312.dmp` 栈底元数据与全部补丁方法的 `CallerCountAttribute` 后确认，真正导致 `0xc00000fd` 的元凶并非 `IntroView.WaitIntro`，而是此前挂钩的两个废弃空壳方法 `TournamentPlayoffMatch.Init` 与 `TournamentGroupRow.Init`（两者 `CallerCount = 22686`, `Xref = 1322..24008`，被 MSVC `/OPT:ICF` 合并至全游戏 22,686 个空方法共用的全局 `ret` 地址），挂钩它们会劫持全局 `ret` 并导致紧随其后的 `SponsorRealismModule.Initialize` 触发 796 层死循环栈溢出。游戏真实的双败/单败淘汰赛（`DEPlayoffStageView`/`SEPlayoffStageView`）与瑞士轮均共用 `TournamentGroupSwissMatch`（`CallerCount = 14`）。现已移除那两个空壳补丁并对所有改动补丁完成 `CallerCount` 全量审计，零警告重编并同步至游戏目录与 `Release` 整合包（三处 SHA256 一致：`B79B1B38...`）。
- **第二页署名修正**：已将 [disclaimer_overlay.png](assets/loading_credits/disclaimer_overlay.png) 中 Executive Producer 姓名更新为带小号上标的 `Cao Hongqian†`，重新内嵌编译并同步。
- **角标悬挂居中微调**：`Cao Hongqian` 姓名本身严格按画布中轴居中，小号上标 `†` 悬挂于末尾不拉偏视觉重心；零警告重编并已同步至游戏目录与 `Release` 本地整合包（三处 SHA256 一致：`E600EADD...`）。
- **战队小图标跳转参数修正**：实机点击瑞士轮战队图标进入未初始化占位页（`#1 Natus Vincere 2000 VRS`），日志显示 `OrganizationWindow.Renew` 与 `GetFirstTitle` 抛出 `NullReferenceException`。原因为 `OrganizationWindow.Init<T>` 期望接收 `string`（`teamId`）而非 `DataTeam` 对象，导致 `_team` 保持为 `null`。现已将 `BindTeamLogoById` 改为调用 `windows.SwitchWindows("Organization", team.Id, false)`，零警告重编并已同步至游戏目录与 `Release` 本地整合包（三处 SHA256 一致：`A55D0E78...`）。

## 33. 2026-12-01 首页 MVP 头像点击补全

- **问题原因**：首页「最近结果」区域的 MVP 卡片组件 `HomeMvp` 为纯展示控件，缺少点击头像进入球员资料页的交互入口。
- **改动**（[CustomPlayersAndBioSyncModule.cs](src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs)）：
  - 核验 `HomeMvp.Setup(DataMatch)` 元数据（`CallerCount=1`, 36 处 Xref，非空壳/短跳转方法）后新增 Postfix `OnHomeMvpSetupPostfix`，优先读取 `imgLoader._lastId`（无值回退 `imgLoader._link` / `match.MVPId`），复用单次注册 `UnityAction` + 托管字典点击层 `EM.ModSuite.HomeMvpClick`，点击后打开对应球员资料页。
- **编译与同步**：Release 零警告零错误编译通过并已同步至 `Release` 整合包（SHA256 `0E53D965...`，待游戏退出后部署至游戏目录）。


## 34. 2026-12-01 全游戏 UI 图标点击全量审计与系统性根因修复

- **系统性根因定位（`ImageLoader.SetSprite` 清空 `_link` / `_lastId` / `_lastLogoKey`）**：
  - 通过 `UnityPy` 扫描主场景 `level2` + `sharedassets2.assets` 全部 1,295 个 `ImageLoader` 实例并结合 `LibCpp2IL` 反汇编 `GameAssembly.dll`，发现原版 `ImageLoader.SetSprite(Sprite)`（`RVA=0xB16530`）在设置贴图前会主动把 `_lastId`（`+0x40`）、`_link`（`+0x28`）与 `_lastLogoKey`（`+0x50`）全部清零，而内部被调用的 `ImageLoader.ApplySprite(Sprite)`（`RVA=0xB14540`）仅更新 `_logo.sprite` 并启用 `Image`，不破坏点击链接字段。
  - Mod 此前在 5 处贴图替换点调用了 `SetSprite`（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs) 的 `ApplyTourneySprite` / `OnLoadTournamentLogoPrefix` 自定义赛事图标；[CustomPlayersAndBioSyncModule.cs](src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs) 的自建球员 Kimi 头像、离线创意工坊选手/职员回退头像与离线创意工坊战队回退队徽），导致上述所有图标在全游戏 70+ 界面（含 `HomeMvp`、`HomeTeamMember`、`HomeTourneyIcon`、`HomeMatchObj`、`HomeRankObj`、`HomeSkrimInvite`、`TourneyLineUi`、`TournamentsRow`、`TransferRow`、`TransferHistoryPlayerRow`、`MatchHistoryRowView`、`MatchSquadRow`、统计页、训练页、聊天页、邮件页等）原生 `Button -> ImageLoader.OnClick()` 全部失效。
  - **修复**：全部 5 处改为调用 `ApplySprite`（`AutoAlphaModule` 本身已挂钩 `ApplySprite`，透明抠底不受影响），完整保留 `_link` / `_lastId` / `_lastLogoKey`。
- **原版场景/预制体真实漏绑点击审计与补全（均已核验 `CallerCount <= 1` 且入口 ≥14 字节纯序言无短跳转）**：
  - `StaffOverview.Init(DataUser)`（`RVA=0xB4C800`）：修复原版职员详情页 `Team name` 按钮 Inspector 目标丢失（`NULL(Player).ClickTeam`）导致点击所属俱乐部名称无反应的问题，绑定点击跳转至对应俱乐部 `squad` 页（与 `Player.ClickTeam` 一致）。
  - `PopupMatchDetails.Init(string)`（`RVA=0xB5E760`）：为比赛详情弹窗顶栏赛事图标（`_tournamentLogo`，原版无 `Button` 且 `raycastTarget=false`）补齐点击跳转赛事页并自动关闭弹窗。
  - `PopupStartDebugMatch.Init()`（`RVA=0xB60E40`）：为赛前弹窗顶栏赛事图标（`_tournamentLogo`，原版无 `Button`，仅副标题 `stageTxt` 绑了 `GoToTournament`）补齐点击调用 `GoToTournament()`；同时为弹窗内 `HomeMatchObj` 历史战绩行中的队徽/赛事图标补充 `CloseEnclosingMatchPopup`，跳转时自动关闭上层比赛弹窗防止遮挡。
  - `SquadWindow.LoadLogo(string, string)`（`RVA=0xC8CAB0`）：为阵容页左上角俱乐部大队徽补齐点击跳转至对应俱乐部 `Organization` 页面（与旁侧 `OnMoreInfo` 一致）。
  - `EmailPlayerOfYearAwardView.Fill`（`RVA=0xA57630`）与 `EmailPoyMatchRow.Init`（`RVA=0xA5A510`）：为年度最佳球员邮件卡片中的球员大图、对手队徽与赛事图标（原版仅文字有超链接，图片均无 `Button` 且 `raycastTarget=false`）补齐点击跳转。
  - `HomeTeamMember.Setup()`（空槽重载，`RVA=0xA0BC40`）：槽位清空时同步隐藏并移除 `EM.ModSuite.HomeMemberClick` 避免残留点击。
- **编译与全量部署**：Release（开启 Analyzers）0 警告 0 错误通过；游戏未运行，已同步部署至游戏插件目录与 `Release` 本地整合包（含上一轮待部署的 `HomeMvp` 修复），三处 SHA256 一致：`0CF299AD45D2DE4149B4071907359289C48011032E07CF4C60461F081866E0F5`。


## 35. 全局 Harmony 安全审计、最新调试修复与本体漏洞排查（2026-12-01）

- **全套件 94 处 Harmony 钩子 x64 汇编自动化审计**（基于 `LibCpp2IL` + `Iced` 检查共享 RVA / ICF 折叠 / 前 14B 短跳转 / 实际调用链）：
  - **`EM.SimFixKit/BuyPhaseModule.cs`（失效且具 Dobby 崩溃隐患）**：反汇编 `MatchAIGenerator.PlayRounds` 与全量 `GameAssembly.dll` 调用扫描证实，`MatchAIGenerator+TeamEconomy.PlanBuy`（`RVA=0xD34930`, 61B）调用方数为 `0`——已被 MSVC/IL2CPP **完全内联**进 `PlayRounds`；且其前 9B 内含两条 2 字节 `jne short`（与曾致崩的 `VrsModel.TierWeight` 同类风险），本体内联阈值（`$4750/$3500/$2600` + `_keepsGuns`）本身已比 Mod 配置更严格。已移除该无效危险 detour。
  - **`EM.SimFixKit/SimOddsModule.cs`（未命中快模主路径）**：全量调用扫描证实 `MatchAIGenerator.RoundChanceForMapChance`（`RVA=0xD26280`）仅由 `ContinueMapStats`（中途退出观战）和 `MatchOddsCalculator.LiveSimModifier`（3D 实时模拟）调用，普通快模并不经过它。已补充安全钩子 `MatchOddsCalculator.MapChance(float, SeriesType)`（`RVA=0xD28C20`, `Shared=1`, 20B+ 无分支序言），使 `OddsSteepness` 真正同时作用于快模与实时模拟。
  - **`EM.SimFixKit/SlotSnapshotStore.cs`**：修复 `Queue()` 读取候选快照 `manifest.json` 未捕获异常导致单个损坏快照永久卡死 F8 回档的问题；并在 `ApplyPending()` 启动时自动清理上次异常中断残留的 `.capture_*` / `.queue_*` 临时目录。
  - **`EM.ClubAndTourneySuite/SponsorRealismModule.cs`**：将仅有 7B 尾调用跳板的 `ChooseOfSponsors.OnFiltersChanged`（`RVA=0xC7C570`, `Shared=2`）切换至目标方法 `ChooseOfSponsors.RefilterKeepingSelection`（`RVA=0xC7C5D0`, `Shared=1`, 20B 干净序言）；将 `SendOffer`/`ContractSponsor` 的赞助上限暂存钩子改为可重入深度计数 + Harmony `Finalizer`（异常时也能保证还原已签赞助商状态）；补齐 `LoadImage` 失败时的 `Texture2D` 销毁。
  - **`EM.ClubAndTourneySuite/KitEditorCenterSnapModule.cs`**：移除带 `+03 je short` 短跳且每帧调用 `FindObjectOfType<KitEditorWindow>()` 的 `KitEditorDraft.MoveDecal` 前置钩子，统一由 `KitEditorWindow.OnShirtDrag` / `OnShirtUp` / `Update` 后置钩子直接通过 `__instance` 执行中线吸附。
  - **`EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs`（`BankruptTeamModule` + `DynamicTournamentModule` + `AutoAlphaModule`）**：
    - **严重修补**：反汇编 `DataTeams.GetERSPlace`（`RVA=0xEC1560`）与 `GetFullSquadERSPlace`（`RVA=0xEC15E0`）证实本体未上榜哨兵值为 `int.MaxValue`（`0x7FFFFFFF`）而非 `-1`。修复 `OnGetErsPlacePostfix` 返回 `-1` 导致已解散队伍在所有 `place <= N` 判定中反超 `#1` 的隐患，改为返回 `int.MaxValue`。
    - 修复 `RestoreTeamInternal` 在 `team.SponsorList == null` 时中途抛异常导致半恢复状态的问题；修复 `ReviewDeepRecovery` 确认恢复后未调用 `RepairErsRankings()` 的问题；清除第 54 行误嵌的 UTF-8 BOM 字符（`\uFEFF`）。
    - **本体 Bug 修复**：`level2` 场景 `Finances_rd/rightSide/Recent/FormTitle` 下 5 个交易流水表头按钮（`date`、`type budget`、`type_transaction`、`amount`、`description`）在原版 Inspector 中全部指向已删除的 `NULL(TransactionsScroll).ChangeSort`，导致点击表头排序完全无效；新增 `TransactionsScroll.Awake`（`RVA=0x996C90`, `Shared=1`, 25B 干净序言）后置钩子重新绑定全部 5 列至 `SortOffers(TransactionSort)` + `Refresh()`。
    - 生命周期与内存泄漏加固：`BindRectClick` / `BindPlayerClick` 定期清理已销毁 UI 的闭包条目；`TryGetCustomTourneySprite` 与 `TrophyCustomizationModule` 缓存/销毁失败纹理；`AutoAlphaModule.MakeReadableCopy` 补 `try/finally` 释放临时 `RenderTexture`，`ClearCache()` 主动销毁已创建的 `Sprite` 与 `Texture2D`；在线赛事重分档时清理残留的线下 `Country`/`City`。
  - **`EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs`**：`CheckTeamLogo` 跳过内置占位符 `defaultTeam`，消除每次启动时的虚假 `[Warning]`。
  - **`EM.ClubAndTourneySuite/SuiteUguiPanel.cs`**：点击「预览空阵容」时同步刷新状态栏与滚动列表布局。
  - **`EM.AiBridgeProbe/AiBridgeProbePlugin.cs` + `TrophyAndGodPanelModules.cs`**：新增 `SdkHookCompatModule.FindTypeNoScan`（直接调用 `Assembly.GetType` 跳过 `Assembly.GetTypes()` 扫描），彻底消除 `BepInEx\LogOutput.log` 启动期 35+ 段 `HarmonyX ReflectionTypeLoadException` 刷屏日志。
  - **`EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs`**：反汇编证实 `VrsModel.WindowDays` / `GraceDays` / `BucketSize` / `PrizePoolCap` 与 `StandingsCore.CoreSize` 均为编译期 `const`（偏移 `+0x00`，已内联为 `.rdata` 常量 `-180.0` / `-30.0`），原先在 `OnVrsComputePrefix` 写静态字段属于无效操作。改挂 `VrsModel.TimeModifier(DateTime, DateTime)`（`RVA=0xD54AF0`, `Shared=1`, 37B 干净序言），使 `VrsWindowDays` / `VrsGraceDays` 真正生效。
- **全量编译与部署**：4 个项目（`EM.AiBridgeProbe`、`EM.ZhAndVrsPatch`、`EM.ClubAndTourneySuite`、`EM.SimFixKit`）Release + Analyzers 均 **0 警告 / 0 错误**通过；游戏未运行，已同步部署至游戏插件目录与 `Release` 本地整合包，三处 SHA256 全部一致：
  - `EM.AiBridgeProbe.dll`: `9D330A0C00F1D3E994ED6E773B6C8C23EAD9BD75109E57B6D40DDB0745C2F096`
  - `EM.ZhAndVrsPatch.dll`: `39C546FB1DE5FAEA6541CBF23ACE102E133FF282F2360D56825D555226207C49`
  - `EM.ClubAndTourneySuite.dll`: `833D625A941045C75E8FF3DC103E7785B78F92F99E5ADB1345AA86E8B59FA04C`
  - `EM.SimFixKit.dll`: `56C22D4F383F1577918DE1D73F36D5E4FACC344AE83455E5EE4DF727BCD597CC`


## 36. 生涯隔离、整槽快照回档与深度恢复三项高危问题核验与残留缺陷补全（2026-12-01）

- **全量磁盘与反汇编核验**：
  - 核查全部 6 个本地存档槽位（`24610` / `38003` / `50300` / `50989` / `81952` / `99772`）的 `SlotMeta.mpack` 与 `SlotData.mpack`：证实 `50989`（`CloudId = b7bae4f1057644539eee82b4e2e1252a`）中恰好仅原名单 12 支队（`Snegurra` / `Lada` / `Witch` / `Umay` / `NT Gaming` / `Goddess` / `Oxum` / `Freya` / `Melusin` / `Nüwa` / `Lure` / `Kerana`）处于 `IsDisbanded == true` 且双阵容 `0/0`，且已迁移至 `Save\50989\EM.ModSuite\disbanded_b7bae4f1057644539eee82b4e2e1252a.json`；其余 5 个槽位 `IsDisbanded == true` 数量均为 `0`，12 支队均有 ≥5 名首发；`50989` 内 32 支 3–4 人阵容的活跃 AI 队均不在空阵容筛选范围内。
  - 反汇编 `SlotController.BuildSaveJob`（`RVA=0xCEDCE0`）、`SaveWriter.Write`（`RVA=0xCEC140`）、`SaveWriter.WaitForPendingSave`（`RVA=0xCEC060`）、`SlotController.GetCurrentMeta`（`RVA=0xCEFEE0`）、`SlotController.ReadSlotMeta`（`RVA=0xCF9AE0`）、`SlotController.RestoreCloudId`（`RVA=0xCFD7B0`），确认原版后台存盘流程（写 `.tmp` → 建 `Backups/prev` → 创建 `SaveRecoveryMarker` → 依次提交 `SlotData` / `SlotMeta` / `MapOverallRecord` / `DataMatch` / `DataTournament` → 删除 `SaveRecoveryMarker`），并定位出先前补丁中 5 处残留隐蔽缺陷。
- **问题 1 残留缺陷修复（解散记录按生涯隔离）**：
  - **`EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs`（`CurrentRecordPath`）**：反汇编证实 `SlotController.GetCurrentMeta()` 在 `_slotMetas` 缓存未命中或 `CloudId` 为空时会调用 `RestoreCloudId(null)` 每次生成全新随机 `Guid.NewGuid()`，导致新开生涯首次存盘前执行 `KillTeam` 时 `SaveRecords()` 复查路径必然判定「生涯已切换」而失败。现改为优先取 `SlotController.GetSlotMeta(slot)` 并回退至持久化读取 `SlotController.ReadSlotMeta(slot)`；无 `CloudId` 的离线兜底标识由固定 `"local"` 升级为 `"local_" + meta.StartGameDate.Ticks`（与 `SaveSnapshotModule.Career` 语义对齐，防止同槽位不同离线生涯冲突）。
  - **`tools/migrate_disband_records.py`**：同步将离线兜底标识升级为基于 `meta[12]`（`StartGameDate`）的 `local_<ticks>`。
  - **旧全局文件归档**：已将确认完整迁移至 `50989` 的旧全局 `BepInEx\config\EM.ModSuite\disbanded_teams.json` 与 `.bak` 无损重命名归档为 `.migrated_to_50989.archive`。
- **问题 2 残留缺陷修复（F8 整槽快照与原子恢复）**：
  - **`EM.SimFixKit/SlotSnapshotStore.cs`**：
    - 修复 `Apply()` 整槽原子替换时把原版 `Save\<slot>\Backups\`（`prev` 与 `monthly`，在 `50989` 中占 241 MB）一并移入 `_prerestore_<id>` 而未归还的问题：在 `Directory.Move(payload, live)` 成功后安全将 `Backups/` 移回 `live\Backups`，同时仅保留最近 3 份 `_prerestore_*` 安全备份避免磁盘无限膨胀。
    - 新增 `EnsureNoRecoveryMarker(live)`，在抓拍前后与入队前检测到原版 `SaveRecoveryMarker` 时拒绝抓拍，杜绝抓取崩溃半提交状态；并将 `.bak` / `.tmp` 过滤扩展至所有子目录（避免 `EM.ModSuite\disbanded_*.json.bak/.tmp` 污染快照）。
    - 优化 `Capture()` 去重顺序：先对现网只读计算 SHA-256 与最新快照比对，状态未变时直接返回 `false`（消除加载存档/重复按 F7 时整槽复制再删除的磁盘抖动），变化后再复制并双向哈希校验。
    - 通过独立集成测试验证全部 6 项场景（`SaveRecoveryMarker` 拦截、整槽抓取与排除规则、去重、跨文件更新与整槽回档、原版 `Backups/prev` & `monthly` 保留、篡改校验拒绝与现网保护）。
- **问题 3 残留缺陷修复（深度恢复预览与安全执行）**：
  - **`EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs` + `SuiteUguiPanel.cs`**：新增结构化预览接口 `BankruptTeamModule.ReviewDeepRecoveryPreview(out List<string> previewRows)`，逐队显示来源标签（`[本生涯解散快照]` / `[现有合同重建]`）、队名与 ID、球员显示昵称（及退役恢复标记 `[恢复现役]`）、跳过人数提示；`SuiteUguiPanel` 取消脆弱的按 `；` 切分，更新顶部提示栏并使用支持自动换行的自适应高度预览行（`AddPreviewRow`）避免多选手名单被裁切；确认恢复循环改用 `try/finally` 确保中途异常时已恢复的队伍仍会触发 `RepairErsRankings()`。
- **编译与部署**：`EM.ClubAndTourneySuite` 与 `EM.SimFixKit` Release + Analyzers 均 **0 警告 / 0 错误**通过；游戏未运行，已同步部署至游戏插件目录与 `Release` 本地整合包，三处 SHA256 一致：
  - `EM.ClubAndTourneySuite.dll`: `70642E45EB5957A1F71F82D605A0026D745B77C27031B8B1AE1FF18F599DDAD0`
  - `EM.SimFixKit.dll`: `EAE4B94F2214EA67FDD48C26187F47208FDBF3FA51832432661B315054BFF127`


## 37. 独立深度真实化扩展包 `Hull realization supplement`（CS2 VRS 三大赛区、Major 次届动态名额、Valve TOR 规范、BO3/BO5 小图分与赞助商月度默认收入，2026-12-01）

- **独立项目与独立发布包（不与原有 ModSuite 混装）**：
  - 源码位置：`src/EM.HullRealizationSupplement/`（产出 `HullRealizationSupplement.dll`，插件名 `Hull realization supplement`，GUID `com.esportsmanager.hullrealizationsupplement`）。
  - 编译期显式 `<Reference Remove="EM.Framework;EM.Core;EM.Sdk" />`，PE 元数据实测 **零依赖** `EM.Framework` 或其他 ModSuite 插件，既可独立安装也可与现有整合包无冲突共存。
  - 独立发布目录：`Release/Hull realization supplement/`（含 `1_复制到游戏根目录/BepInEx/plugins/Hull realization supplement/HullRealizationSupplement.dll` 与 `使用说明_README.md`）。
- **核心模块实现**：
  - **`VrsRegionClassifier.cs`**：严格遵循 Valve 2025/06 VRS 模型，按 5 名首发选手国籍映射至三大赛区（EU 含 CIS/高加索/土耳其/MENA；AM 含北美+南美+加勒比；AS 含东亚/东南亚/南亚/中亚/伊朗+大洋洲）及撒哈拉以南非洲浮动池（自动向下兼容归入队内已有赛区中优先级最低项）；2-2-1 平票严格按 `EU > AM > AS` 裁定；覆盖实测存档中全部 134 个有效国家/地区（零未映射），并提供 Major 替补合规校验（`IsSubstituteRegionSafe`）。
  - **`CareerVrsStateStore.cs`**：按当前生涯槽位 + `SlotMeta.CloudId`（离线回退 `local_<StartGameDate.Ticks>`）独立持久化至 `Save/<slot>/HullRealizationSupplement/vrs_state_<career>.json`，记录上届 Major 产出的下届 32 席大洲配额、2026/10 跨赛区 3 个自然月冷却史（按 3/5 核心重叠加权追踪，支持换俱乐部核心继承）以及 Valve TOR 拒邀黑名单。
  - **`MajorAndTorInvitationEngine.cs`**：
    - 挂钩 `DataStandings.Load` / `StartCareer` / `RecomputeAll`、`TournamentEngine.IsTeamInviteEligible` / `CanParticipateInTournament` / `FillRegisteredList` / `TryRegisterPlayer`、`DataTournament.RemoveParticipant`（安全替代含早跳风险的 `UnregisterPlayer`）、`DataTournament.MajorSeed`、`DataTournament.Finish`。
    - Major 32 席全部通过三大区域 VRS 榜单直邀（无 MRQ）：Stage 1 永久锁定 `6 EU / 6 AM / 4 AS`，Stage 2（8 席）与 Stage 3（8 席）根据上一届 Major 的 9–16 名与 1–8 名赛区归属动态结转；`MajorSeed` 按区域名额确定进驻阶段（`Stage3` / `Stage2` / `Stage1`），并在每个阶段内部严格按全球 VRS 降序排种。
    - 第三方赛事按 Valve TOR 分级管控：Tier 1 从全球第 1 名起顺位直邀；Tier 2 及以下严禁邀请全球 VRS 前 12 名，且对亚洲/美洲/欧洲/北欧/CIS 区域赛事按对应 VRS 赛区与合规则子区域连续顺位筛选；拒邀/退赛后同赛事不得再报名。
  - **`VrsMathAndDisplayModule.cs`**：保留真实连续浮点 VRS 计算（强弱悬殊对局真实变动 `< 0.5` 时自然取整为 `+0 / -0`，不伪造假 `+1`）；挂钩 `VrsModel.Compute` / `SingleMatch`、`MatchesEngine.GetERSChange` / `RecordERSResults` 实现可开关的 BO1 / BO3（`2:0 > 2:1`）/ BO5（`3:0 > 3:1 > 3:2`）小图比分权重调制；挂钩 `PopupMatchDetailsSetup.Setup` 与 `MatchERSDetails.Setup` 修复原版 `0 <= 0` 导致胜方也显示红色 `0` 的误导界面（胜方中性绿 `+0`、败方中性灰 `-0`、无效赛中性灰 `0`，可选显示 1 位小数提示）。
  - **`SponsorRetainerModule.cs`**：挂钩 `SponsorsEventEngine.SendPassiveIncome`（Prefix + Finalizer 作用域深度锁）与 `DataSponsor.HasAllCompletedQuests`（仅在发薪作用域内对已签约赞助商返回 `true`，不误触 `"sponsor_quests_completed"` 关键事件），并在 `ChooseOfSponsors.ChooseSponor` 后置中立即解锁已签约赞助商的月费锁图标与面板透明度。
  - **`VrsSupplementUi.cs`**：内置原生 UGUI 面板（默认快捷键 `F10`，零 IMGUI），支持浏览欧洲/美洲/亚洲三大区域 VRS 实时榜单、当前与次届 Major 32 席动态配额、本队 5 首发映射与替补席合规体检、跨区冷却监控及实时功能开关。
- **全量安全审计、单测与部署**：
  - 全部 19 个 Harmony 挂钩目标均通过 `audit_harmony_safety` x64 序言与 ICF 共享审计（**19/19 `[OK]`，0 RISK**）。
  - 独立单测覆盖 PE 零外部依赖、五洲极端组合 7 条真值表 + Wildcard 案例、134/134 实测国家映射、Major 替补校验、科隆→新加坡 Major 动态配额结转（EU 18 / AM 9 / AS 5 = 32）、BO1/BO3/BO5 权重单调性及 3/5 核心重叠判定（**27/27 PASSED**）。
  - `EM.HullRealizationSupplement` Release + Analyzers **0 警告 / 0 错误**；游戏未运行，已部署至独立插件目录与独立 Release 包，三处 SHA256 一致：
    - `HullRealizationSupplement.dll`: `46243792EE202E7EB7717613CAF22C3606695FADAC200790D83484360B4BCB11`


## 38. 首页 VRS 排名栏右上角原版风格大洲切换按钮（`Hull realization supplement`，2026-12-01）

- **精准场景定位与原生视觉复刻**：
  - 经 `UnityPy` 核查 `level2` 场景 `Home/ratings` 层级：标题行 `titleHolder` 位于 `(x=-20, y=380)`，榜单卡片 `Scroll View/bg` 右缘位于 `x=+260`，其右上角留白与用户圈选区域完全一致；榜单内容 `Scroll View/Viewport/holder` 为 `VerticalLayoutGroup`，包含 3 个原生 `stageTxt`（`STAGE 3` / `STAGE 2` / `STAGE 1`）、2 个间距 `GameObject`、32 个 `homeRateObj_prefab`、底部 4 行 `additionalRanks` 及 `dots (1)`。
  - 新增 **`EM.HullRealizationSupplement/HomeRegionalRankingUiModule.cs`**，仅挂钩 4 个通过 x64 安全审计（`Shared=1`、无早跳）的钩子：`HomeWindow_rd2.Start`、`HomeWindow_rd2.SetupRanks`、`HomeWindow_rd2.ApplyLocalizedSectionLabels`、`LocalizedHomeLabel.ApplyLocalizedText`（避开 ICF 共享 16B 跳板 `OnEnable`/`OnShown`）。
- **交互与联动表现**：
  - 在 `Home/ratings` 标题行右缘与榜单卡片对齐处生成 `HullRegionSwitchBtn`（复刻原版深蓝半透背景 Sprite、1px 微亮描边、原版橙色 `»` 图标及 `titleTxt` 同源 TMP 字体/材质与悬停变亮反馈）。
  - 单击一次循环切换：**`世界排名 >` → `欧洲排名 >` → `美洲排名 >` → `亚洲排名 >` → 回到 `世界排名 >`**，左侧标题同步切换为 `VRS 全球排名` / `VRS 欧洲排名` / `VRS 美洲排名` / `VRS 亚洲排名`。
  - 切入区域榜时，原生 `HomeRankObj` 列表实时渲染对应赛区真实 VRS 排名（按日记忆区域排名变动，避免用全球 `PrevRank` 制造虚假涨跌箭头），并动态通过 `SetSiblingIndex` 将原生 `STAGE 3` / `STAGE 2` / `STAGE 1` 分割标题（以及克隆自原版的 `MAJOR 线外` 分割线）精确重排至该赛区当届实际 Major 席位切线（如亚洲 Stage 3 为 0 时自动隐藏 `STAGE 3`），同时自动处理玩家队在赛区前 32 之外的 `additionalRanks` 窗口与末尾 `dots (1)` 显隐；切回「世界排名」时无损恢复原版顺序与原生逻辑。
- **编译、审计与部署**：
  - 全插件 **23 / 23** Harmony 钩子 x64 审计 `[OK]`（0 风险），**27 / 27** 单测通过，PE 保持零 `EM.Framework` 依赖；Release + Analyzers **0 警告 / 0 错误**；游戏未运行，三处同步部署 SHA256 一致：
    - `HullRealizationSupplement.dll`: `4BE9DB9EDC8700D016A5F4A9DD11ACE80E56A91BB63B2A0B007A0E8BED53219F`


## 39. 首页 VRS `?` 解释弹窗按大洲动态适配（`Hull realization supplement`，2026-12-01）

- **精准挂钩原版弹窗入口**：
  - 核查主页 `DetailsBtn`（`?`）触发路径为 `InfoPopupUI.Show(Transform contextHint, string title, string body)`（`RVA=0xB43AF0`, Size ~768B, `Shared=1`, x64 序言审计 `[OK]`）。
  - 在 `EM.HullRealizationSupplement/HomeRegionalRankingUiModule.cs` 中新增 `InfoPopupUI.Show` 前置钩子，仅当调用来源于 `Home/ratings` 层级（或主页激活且标题含 VRS/ERS）时接管，绝不影响其他界面的 `?` 弹窗。
- **按当前显示榜单动态适配内容（中英双语）**：
  - **全球 / 世界排名**：说明连续浮点 VRS 机制（含自然 `+0 / -0` 取整与 BO1/BO3/BO5 小图分）、全球总榜（Tier 1 顺位直邀 + Major 阶段内排种）与三大区域榜分工、实时显示本周期 `EU / AM / AS` Major 总席位及 TOR 全球前 12 红线。
  - **欧洲 / 美洲 / 亚洲赛区排名**：分别适配该大洲的地理与国籍覆盖（欧洲明确标注 2025/06 新增的 MENA 国家、亚洲标注不含 MENA + 含大洋洲/中亚、美洲标注北美+南美合并）、5 人首发归属与 `EU > AM > AS` 2-2-1 平票优先级、撒哈拉以南非洲向下兼容浮动规则、3 个自然月跨区冷却期，并**实时读取本生涯当前生效的 Major 配额**展示该大洲精准的 `Stage 3 / Stage 2 / Stage 1` 席位数字与区域顺位区间（0 席时自然显示「暂未赢得席位」而不出现 `1–0` 错乱区间）。
- **验证与部署**：
  - 全插件 **24 / 24** Harmony 钩子 x64 审计 `[OK]`，**31 / 31** 单测通过（新增 4 组大洲 `?` 弹窗内容与 0 席边界单测），Release + Analyzers **0 警告 / 0 错误**；游戏未运行，三处同步部署 SHA256 一致：
    - `HullRealizationSupplement.dll`: `75E6869F0153AEFFC436BADBAF7F264771455E178BB12FD400E98CC439B13007`


## 40. 修复主页 `?` 弹窗实际挂载 `TipPopup.Click` → `PopupCreator.ShowInfoPopup`（2026-12-01）

- **根因定位**：通过 `UnityPy` 读取 `level2` 场景 `Home/ratings/titleHolder/DetailsBtn` 的 `m_Script` 确认该按钮挂载的是 **`TipPopup`**（`typeTip == TipPopupEnum.ers`），其 `Click()`（`RVA=0xE53760`, Size~736B, `[OK]`）直接调用 `PopupCreator.Instance.ShowInfoPopup(title, text)`（显示 `_notification_biggerVersion`），而非另一套弹窗类 `InfoPopupUI.Show`，导致前一版挂钩 `InfoPopupUI.Show` 未被触发。
- **修复与部署**：在 `EM.HullRealizationSupplement/HomeRegionalRankingUiModule.cs` 中移除 `InfoPopupUI.Show` 钩子，改挂 **`TipPopup.Click`** 前置钩子：当 `typeTip == TipPopupEnum.ers` 且父链属于 `HomeWindow_rd2` / `Home/ratings` 时，直接以当前大洲适配后的标题与正文调用 `PopupCreator.Instance.ShowInfoPopup(title, body)` 并拦截原版逻辑。全插件 **24 / 24** 钩子审计 `[OK]`、**31 / 31** 单测通过、0 警告编译；游戏未运行，三处同步部署 SHA256 一致：
  - `HullRealizationSupplement.dll`: `51F9283C7D777A128A938E521E7764D3222464368A70AA72B91E4ADE1EA24A42`


---

## §41. Hull realization supplement — TOR 区域分级门槛与国际外卡补位修复 + 赞助商月收入复核（2026-12-01）

### 1. 赞助商月收入实盘核验（Save `50989`）
- 核对 `SponsorsEventEngine.NextDay`（每月 **20 日** `DateTime.Day == 20` 触发）与 `SendPassiveIncome`（调用 `DataSponsor.HasAllCompletedQuests` → `CalculateIncome` → `DataEmails.Add` + `FinancesEventEngine.FinanceOperation(..., FinanceType=8)`）。
- 实盘存档 `Save\50989\SlotData.mpack` 已在 **2023-08-20 08:00** 生成收件箱邮件 `[290] 已收到月度赞助收入` 与财务流水 `[196] 赞助款项发放 +$114,200`（9 家未完成全部任务的签约赞助商全部正确到账：`XCMG $11,000 + Spaceship $9,800 + Tigo $10,500 + LumiTok $2,600 + KFC $16,500 + Secretlab $8,800 + 360 Security $16,000 + ASUS $28,500 + WhiteBIT $10,500`）。
- 补充两项细节完善（[SponsorRetainerModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/SponsorRetainerModule.cs)）：
  - 在 `DataStandings.Load` / `StartCareer` 时清零原版静态内存缓存 `SponsorsEventEngine._lastPassiveIncomeStamp = 0`，避免同进程内回档至当月 20 日之前时二次经过 20 日被静态缓存跳过发放。
  - `ChooseOfSponsors.ChooseSponor` Postfix 同步将 `_revenueTitle.color` 设为原版解锁绿色 `(0, 1, 0, 1)`，与解锁状态视觉一致。

### 2. 赛事邀请邮件机制核验 & TOR 区域分级错配修复（[MajorAndTorInvitationEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/MajorAndTorInvitationEngine.cs)）
- **邀请邮件机制**：反汇编 `TournamentEngine.CheckEvents` + `DataTournaments.RefreshActiveCacheIfNeeded` 确认，原版与动态排期赛事均统一在 `DateRegistration = DateStart - 4 天` 触发 `FillRegisteredList` → `IsTeamInviteEligible` → `SendInviteEmail`，不存在“非原版时间赛事不发邀请邮件”的跳过逻辑；玩家在 2023-08-20 夺得 ESL One Rio 升至全球第 1 后，因触发 Valve TOR「全球前 12 严禁受邀参加 T2/T3/T4 赛事」红线（以及 MESA 归属亚洲赛区），才未收到后续 T2/T3/T4 邀请。
- **MESA Nomadic Masters Spring 出现 #56～#251 队伍的根因与修复**：
  1. **区域 T3/T4 缺失排名下限（核心根因）**：此前 `tierStartRank` 仅对 `TorScope.Global` 生效，导致 $8,900 的 T4 亚洲杯赛 `GangKui Cup`（2023-09-03 结束）从亚洲第 1 直接抽走全部 16 支亚洲头部战队（#18 The MongolZ ～ #106 SemperFi）；两天后 $600,000 的 T2 线下赛 `MESA Nomadic Masters Spring` 开报时前 55 名亚洲队全被占用，被迫一路抓到 #251。现新增 `GetTorFillRankBand(tier, forbidsTop12)`，对全球与区域赛事统一强制分级下限（T1 `#1+`、T2 `#13+`、T3 自动填充 `#33+` / 邀请门槛 `#25+`、T4 统一 `#65+`）。
  2. **小赛区 24 队纯单区锁导致池枯竭**：游戏数据库内亚洲仅 14 支、美洲仅 11 支非青训队位于 `#13–#80`。现移除 T2 线下赛按举办国强制单区锁定的回退（仅保留 T3/T4 举办国区域回退，使 `FISSURE Playground` 等全球巡回 T2 LAN 保持全球 T2）；同时为区域 T2/T3 设置竞争上限（T2 区域上限 `#85`、T3 区域上限 `#160`），区域头部队伍优先入围后，剩余名额由全球同级别顺位（如全球 `#13+` 国际外卡）补齐，并同步更新 `IsTeamInviteEligible` 保持邀请邮件与自动填充规则完全一致。
  3. **过滤青训队误入 Major / T1 / T2**：在 `ComputeMajorAllocation` 与 `FillThirdPartyWithTor` 严格轮次中排除 `IsAcademy == true` 队伍（如 `The MongolZ Academy`、`NEW VISION`），仅在 T3/T4 或极端名额不足保底轮次放行。
- **验证**：Release 编译（含 `.NET Analyzers`）0 警告 0 错误，独立 PE 零 ModSuite 依赖校验与 `test_hull_supplement` **36/36** 全部通过。

- **调整（2026-12-01 补充）**：按用户要求移除 `Major / T1 / T2` 对 `IsAcademy` 青训队的额外排除——青训队若凭实力打进对应 VRS 排名即正常授予资格，仍由 `takenOrgs`（`TournamentEngine.GetOrgRegistrationKey` / `OriginTeamId`）保证同一俱乐部主队与青训队不会进入同一场赛事。

## 42. 开屏署名名单补充与联系方式修正（2026-12-02）

- **名单唯一来源**：`assets/loading_credits/credits.txt` 现按既有顺序在 `GPT 6.2 Sol` 后加入 `GPT 6.2 Astra`，并将 `GPT 5.6 Luna` 置于全部模型名单末尾；`LoadingCreditsModule` 的格式校验由 9 项扩展为 11 项，排版行距同步收紧以容纳新增两项。
- **品牌图标规则**：`AiBrands` 仍仅按首次出现的 Gemini、DeepSeek、Xing、GPT、Claude 各显示一次；Astra 与 Luna 属 GPT 品牌，不重复显示 Logo。
- **HTML 同步**：`EM2026_Sponsors_Atlas.html` 的隐藏声明已同步为同一 11 项名单；后续运行 `tools/build_sponsors_atlas_html.py` 时会继续从 `credits.txt` 读取该声明。
- **第二页素材**：`assets/loading_credits/disclaimer_overlay.png` 仅去除底部联系方式中的英国手机号 `+44 7942 808187` 及其分隔符，保留其余三个号码、联系方式标题、免责声明、制作人信息、边框和背景。
- **验证**：`EM.ClubAndTourneySuite.csproj` Release 构建完成，0 警告、0 错误。


---

## §42. P0 修复：跨年排期 `ActiveTournaments` 缓存污染（Major/T1/T2 消失）与赛事页切换卡顿（2026-12-02）

### 1. 跨年（2024-01-01）后首页与 F9 中 Major / T1 / T2 消失的根因与修复（[ClubAndTourneyPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）
- **实盘验证**：检查 `Save\50989\DataTournament\Tournaments_2024.mpack`，2024 年 63 场赛事全部完整落盘（`Major=2, T1=10, T2=6, T3=19, T4=26`，且 `HasSchedule=True`），问题仅出在内存缓存 `DataTournaments.ActiveTournaments`。
- **根因**：`TournamentEngine.CreateSchedule()` 执行顺序为先调用 `TournamentYearScheduler.ScheduleYear(list, year)`，再遍历 `list` 逐个调用 `DataTournaments.Add(t)`，最后调用 `DataTournaments.RefreshActiveTournamentsCache(forceRefresh: false)`。此前 `DynamicTournamentModule.OnScheduleYearPostfix` 在注入 19 场 `mod_extra_*`（T3/T4）后立即调用了 `RefreshActiveTournamentsCache(true)`，导致缓存提前锁死为 `year="2024"` 且仅包含这 19 场 T3/T4；随后原版添加 51 场基准赛事后调用 `RefreshActiveTournamentsCache(false)` 因 `_cachedYearKey == "2024" && Count > 0` 直接跳过，造成整年内存中缺失全部 Major/T1/T2。
- **修复**：移除 `OnScheduleYearPostfix` 中过早的 `RefreshActiveTournamentsCache(true)`，新增安全的 `TournamentEngine.CreateSchedule` Postfix（`RVA=0xD5A410`, `Size~1232B`, `[OK]`）在原版完成所有基准+加场赛事入库后再统一执行 `DataTournaments.RefreshActiveTournamentsCache(true)`。

### 2. 切换赛事页巨卡的根因与修复（[MajorAndTorInvitationEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/MajorAndTorInvitationEngine.cs)）
- **根因**：打开赛事页时原版 UI 会对页面上 60+ 场赛事逐一调用 `CanParticipateInTournament` / `IsTeamInviteEligible`，每次调用都触发 `BuildRegionalSnapshot()` 重算 475 支队伍 × 5 名首发球员的 IL2CPP 跨界查询与 Major 32 席分配，单帧产生数十万次 IL2CPP 调用导致严重卡顿。
- **修复**：新增按当前游戏日期与排名版本号（`_standingsVersion`）缓存的 `GetCachedRegionalSnapshot()`，在 `DataStandings.Load / StartCareer / RecomputeAll`、`RemoveParticipant` 与 Major `Finish` 时自动失效；赛事页 60+ 张卡片共用同一帧快照，耗时降至 O(1)。
- **验证**：`EM.ClubAndTourneySuite` 与 `EM.HullRealizationSupplement` 均以 Release + `.NET Analyzers` 0 警告 0 错误通过构建，`test_hull_supplement` **36/36** 全部通过。


---

## §43. 全项目代码注释清理（仅保留功能与实现事实，2026-12-02）
- 通检 `src/` 下全部 24 个 C# 源文件，清理所有自我解释/辩解型注释（解释“为什么这样做合理/避免什么旧问题/历史背景辩护”等），统一精简为“这段代码是什么功能、如何实现”的客观技术说明，未修改任何可执行逻辑。
- 涉及模块：`EM.HullRealizationSupplement`、`EM.ClubAndTourneySuite`、`EM.SimFixKit`、`EM.AiBridgeProbe`、`EM.ZhAndVrsPatch`。
- 全部 5 个项目 Release 编译（含 `.NET Analyzers`）0 警告 0 错误，`test_hull_supplement` 36/36 通过。


### 2026-12-02: 修复 9 赞助商上限扩展失效 (`EM.ClubAndTourneySuite`)
- **根因（x64 反汇编 + 实盘存档 `Save\50989` 核验）**：
  1. `ChooseOfSponsors.ClickOffer` (`RVA=0xC7AE90`) 未被 Hook，在 `+1BC` 直接检查 `DataTeam.get_Sponsors().Count >= 6`，导致已签约 6~8 个赞助商时点击“报价”立即弹出“您已达到活跃赞助商的最大数量”。
  2. `SponsorsEventEngine.NextDay` (`RVA=0xC88600`) 未被 Hook，在 `+30D` 结算报价回复前同样检查 `DataTeam.get_Sponsors().Count >= 6`，超过 6 个会直接触发 `SoftRejectSponsor`。
  3. 原 `OnSponsorActionCapBypassPrefix` 以 `signed + awaiting >= 9` 提前退出，导致已签约 8 个 + 1 个待回复（合计 9）时在 `ContractSponsor` 阶段无法暂存，第 9 个赞助商签约被原生 `>= 6` 拦截。
- **修复**（[SponsorRealismModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/SponsorRealismModule.cs)）：
  - 新增 `ChooseOfSponsors.ClickOffer`、`SponsorsEventEngine.NextDay` 的 Prefix/Finalizer 暂存钩子，并与 `SendOffer`、`ContractSponsor` 共用统一的 `EnterSponsorCapBypass` / `RestoreStashedTeamSponsors`（固定暂存 `MaxSponsorSlots - 6 = 3` 条非冲突类型 ID，按原索引还原保持球衣槽位顺序）。
  - 新增 `SponsorsEventEngine.SendPassiveIncome` (`[HarmonyPriority(Priority.First)]`) Prefix，确保每月 20 日在 `NextDay` 末尾发放赞助商月结收入前先还原暂存列表，不漏发任何赞助商收入。
  - 所有 5 个 Hook 目标均通过 `audit_harmony_safety` x64 安全审计（0 Risk），Release 0 警告 0 错误。


### 2026-12-02: 修复赞助商签约阶段独立自定义类别误判冲突 (`EM.ClubAndTourneySuite`)
- **根因**：`SponsorsEventEngine.ContractSponsor` (`RVA=0xC87780`, `+271`) 在签约结算时调用的是 `SponsorsEventEngine.SameTypeSponsor(DataTeam team, SponsorType type)`，而非 `GetConflictingSponsor(candidate)`。`SameTypeSponsor` 仅按原生 `SponsorType` 枚举比对，导致共享原生 `SponsorType.Technology`（或 `GamingHardware`）的独立自定义类别（如 **域名与主机 GoDaddy** 与 **电信通信 Tigo**、网络安全、AI、重工、公益）在签约阶段被误判为同类别并触发 `SoftRejectDuplicateType`。
- **修复**（[SponsorRealismModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/SponsorRealismModule.cs)）：
  - 在 `ContractSponsor` Prefix/Finalizer 中记录当前签约候选 `_activeContractSponsor`（支持重入还原）。
  - 新增 `SponsorsEventEngine.SameTypeSponsor` (`RVA=0xC890B0`, `audit_harmony_safety` `[OK]`) Prefix：签约阶段改为按 `GetEffectiveCategory` 比对 `team.SponsorList` 与 `_stashedTeamSponsorIds`，仅在有效类别真正相同时返回冲突赞助商。
  - Release 0 警告 0 错误，已同步至 `Release\EM2026_真实化与综合增强整合包`（游戏进程运行中，待关闭后同步至游戏目录）。


### 2026-12-02: 全二进制排查并消除剩余自定义赞助商类别与 6 槽位原版泄漏 (`EM.ClubAndTourneySuite`)
- **全量排查结果**（扫描 `EsportsManager.dll` 全部 `DataSponsor.Type (+3Ch)` 读取点、`DataTeam.get_Sponsors()` 与 `6` 比较点、`SponsorType` / `SameTypeSponsor` 调用点，以及全部 `src/` 模块）：
  - 全库仅 `SponsorRealismModule` 扩展了独立自定义类别（网络安全 / 电信通信 / 域名与主机 / 大型机械 / 公益 / 人工智能）与 9 槽位上限；`CustomPlayersAndBioSyncModule`、动态赛事与奖杯模块均使用原版标准枚举，无同类枚举/上限泄漏。
  - 在 `EsportsManager.dll` 中新增定位并修复以下 6 处原版泄漏：
    1. **`SponsorFilter.Matches` (`RVA=0xC85200`) 与 `SponsorFilter.Columns` (`RVA=0xC850F0`)**：未选分类下拉框时不再跳过哨兵值替换，改为对所有自定义类别赞助商临时切换哨兵值并在 Finalizer 还原，修复赞助商搜索框无法按自定义中文/英文类别名检索、且搜“基础设施”误命中 6 个自定义类别的问题。
    2. **`RosterBuyoutSponsors.Plan` (`RVA=0xD9FC50`) 与 `RosterBuyoutSponsors.StillFollowing` (`RVA=0xDA04C0`)**：原版硬编码 `6 - buyer.Sponsors.Count` 且内部 `Dictionary<SponsorType, DataSponsor>` / `HashSet<SponsorType>` 与 `SameTypeSponsor` 均按原版枚举判定。现新增玩家买断时的 9 槽位暂存放行 + 买卖双方自定义类别哨兵切换，彻底消除买断阵容继承赞助商时的 6 槽位截断与自定义类别误冲突。
    3. **`RosterBuyoutWindow.FillSponsors` (`RVA=0xAF11E0`) 与 `RosterBuyoutWindow.SameTypeReason` (`RVA=0xAF6580`)**：买断预览窗口与同类别冲突提示临时切换哨兵值，使自定义类别徽章颜色、类别文案、冲突原因全部正确显示；Postfix 同步修正槽位已满提示的 `/6` -> `/9` 及公益赞助商象征月收入 `$50 - $200` 显示。
    4. **`SponsorsEventEngine.SameTypeSponsor` (`RVA=0xC890B0`)**：升级为全局按 `GetEffectiveCategory` 比对 `team.SponsorList` 与 `_stashedTeamSponsorIds`，避免任意直接调用方把 6 个自定义类别误判为原生 `Infrastructure`。
- **验证与部署**：新增 6 个 Hook 均通过 `audit_harmony_safety` x64 安全审计（0 Risk），Release 0 警告 0 错误，已同步至整合包及游戏 `BepInEx\plugins\EM.ClubAndTourneySuite\` 并校验 SHA-256 一致。


---

## 24. Major 按举办城市动态匹配独立图标 & 历史战绩导出（TimelineAnalyzer 联动）

### 24.1 Major 图标按城市独立替换（绝不影响历史赛事）
- 在 [config/major_cities.json](config/major_cities.json) 为全部 21 座 Major 举办城市新增独立 `"LogoKey": "major_<id>"`，并在 `assets/tournaments_png/`（及游戏/整合包 `CustomAssets/Tournaments/`）配齐 21 张独立 512×512 透明暗色 UI 适配图标 `major_<id>.png`。
- [ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)：
  - 轮换新一年 Major 城市时，仅写入该届 `DataTournament.LogoKey = city.LogoKey`，保持 `CupId` 不变（3D 奖杯完好），且绝不覆盖共享图片文件、绝不修改已完赛的历史 Major 记录；
  - `ResolveBestLogoKeyForTournament` 优先尊重已写入的 `major_*` 专属 Key；对更新前已轮换但仍携带旧共享 Key（如 `IEM Cologne Major`）的历史 Major，按该赛事自身的 `City`/`Name` 自动匹配对应城市图标，后续轮换未来赛季时历史赛事图标永久不变。

### 24.2 历史战绩导出与 TimelineAnalyzer 二级页面联动
- 新增 [HistoryExportModule.cs](src/EM.ClubAndTourneySuite/HistoryExportModule.cs)，在 F9 总控中心「2. 汉化 & VRS 真实化」新增「导出历史战绩供 TimelineAnalyzer 分析 (.txt)」按钮（[SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs)）。
- 导出格式为标准化 `#!EM2026CHRONICLE v1` JSONL-in-`.txt`（UTF-8 无 BOM），输出至 `<GameDir>\BepInEx\config\EM.ModSuite\exports\EM2026_History_<Club>_<Date>_<Time>.txt`，涵盖 `meta`（主队概况/VRS/主力阵容）、`tournament`（全历史已完赛/进行中赛事与名次/MVP）、`match`（全历史比赛与主队胜负）、`player`（主队及联盟 Top 120 选手）、`team`（VRS Top 100 与破产俱乐部）。
- **TimelineAnalyzer 桌面版**（`02_源码库_SimHistoryAnalyzer`）：新增 `em2026_mode.py` 并集成至 `app_fast.py` 顶部模式切换栏「电竞经理 2026」二级页面（5 页签：战绩总览、赛事与夺冠史、比赛战绩明细、阵容与选手统计、世界排名与俱乐部，支持 MD/CSV 导出与 `#!EM2026CHRONICLE` 自动识别）。
- **TimelineAnalyzer iOS 版**（`06_iOS_TimelineAnalyzer`）：新增 Rust 解析模块 `core/src/em2026.rs`，接入 `core/src/lib.rs` 与 `app/web/app.js`，支持自动识别 `#!EM2026CHRONICLE v1` 并渲染 5 页签移动端视图与 CSV 导出，经 `build-ios.ps1`（KXBuild）打包为未签名 ARM64 `.ipa`。


### 24.3 全部 21 城 Major 按年份精准匹配（2020–2036 + 历史保留 + 无年份兜底）
- 新增 [tools/generate_yearly_major_logos.py](tools/generate_yearly_major_logos.py)，为全部 21 座 Major 城市批量产出共 **381 张** 512×512 透明图标：
  - **2020–2036 按年图标**（`21 × 17 = 357` 张 `major_<city>_<year>.png`）：凡原图自带 `20xx` 年份及特色字形（如上海 Major 的花体 `0` 及原版橙色 `2`/`4`、科隆/卡托维兹/柏林/克卢日-纳波卡原版 `20`）均直接保留或复用原版字形；
  - **21 张无年份兜底图**（`major_<city>.png`）：供 2020–2036 范围之外的年份自动兜底；
  - **3 张 2020 前原版保留**（`major_berlin_2019.png`、`major_london_2018.png`、`major_cluj-napoca_2015.png`）。
- [ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs) 升级 `ResolveBestLogoKeyForTournament` 与 `ApplyPlanToTournamentList`：按 `DataTournament` 自身年份优先解析 `major_<city>_<year>`，若年份超出 2020–2036 范围（且无对应历史原图）则自动回退到无年份 `major_<city>`，历史已完赛赛事永久保持当年年份图标不受后续轮换影响。


### 2026-12-03: 新增独立插件 `HullMatchCenterAndLife.dll`（HLTV 比赛详情 + CSTV + 直播打天梯弹幕与场外生态，阶段 1）
- **定位与解耦**：新建独立项目 [EM.MatchCenterAndLife.csproj](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/EM.MatchCenterAndLife.csproj)，零依赖 `EM.ClubAndTourneySuite` / `HullRealizationSupplement` / `EM.Framework`，可单独装卸，单独打包至 `Release\Hull Match Center & Life\BepInEx\plugins\Hull Match Center & Life\HullMatchCenterAndLife.dll` 并已部署至游戏目录。
- **Harmony 安全接入（仅 2 个 `[OK]` 钩子，0 Risk）**：
  - `PopupMatchDetails.Init` (`RVA=0xB5E760`, `[OK]`)：接管点击比赛弹出的详情窗，打开深紫蓝靛青风格全宽 HLTV 比赛详情页（支持一键回退“原版弹窗”与 `ESC` 关闭）。
  - `MatchesEngine.RecordERSResults` (`RVA=0xD33790`, `[OK]`)：比赛结束后自动结算本队已声明的赛前表态并推送结果邮件。
- **功能模块**：
  - [HltvMatchDetailPanel.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/HltvMatchDetailPanel.cs)：深紫蓝靛青 HLTV 赛后详情页（顶栏赛事/比分/VRS 变动/观赛回放、左列带原版地图背景与 CT/T 半场及自选角标的逐图比分卡、中列 `MatchVeto.Steps` 禁选时间线、右列 MVP 大卡四宫格、底栏「所有地图/单图」切换双队数据表及分级评分药丸）+ 未开赛前瞻视图（预计 VRS 胜负变化、双方地图池胜率对比、阵容与内联赛前表态）。
  - [ProLifeHubPanel.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/ProLifeHubPanel.cs) & [ProLifeEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/ProLifeEngine.cs) & [LifeStateStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/LifeStateStore.cs)：`F6` 与左下角悬浮胶囊打开的 4 页签「CSTV · 生态中心」：
    1. **CSTV 今日赛程**：聚合 `GlobalValues.TodayMatches` 与当日活跃赛事，按 Major/T1~T4 及赛况筛选，一键进详情或 `MatchWatch.Start` 观赛；
    2. **直播打天梯 & 开箱整活**：支持单排/双排/五排、FACEIT FPL/完美/5EPL、2h/4h/6h 时长，内置 6 轨实时滚动彩色弹幕墙，提供 PR 成长与粉丝礼物分成（严格 0 VRS），连续/通宵直播触发熬夜掉状态，附带 10 连/50 连直播间开箱整活；
    3. **娱乐表演赛 / 公益慈善赛 / 1v1 擂台**：公益慈善赛自动识别签约公益赞助商（`custom_charity_*`）激活 +50% PR 联动；主播跨界赛赚取俱乐部出场费；1v1 Aim BO3 擂台赛提振个人手感 Form；
    4. **赛前表态 & 纪录片/队内语音**：放狠话（赢球暴涨/输球回旋镖）、谦虚攒人品、整活梗图，以及基于近 5 场战绩动态结算播放量/热评/收益的《队内语音》与《战队纪录片》，全链路按存档槽位持久化至独立 JSON。
- **验证**：Release 0 警告 0 错误，三处（`src`、`Release`、游戏插件目录）SHA-256 校验一致。

---

## 补充更新（2026-12-03 — `HullMatchCenterAndLife.dll` v1.1.0 原生全屏界面重构 + 首页开播常驻入口 + 列表布局修复 + 第 2 步密集赛程与封闭预选赛引擎）

- **原生 UI 深度嵌入（彻底移除浮层外挂观感与遮挡）**：
  - 新增 `src/EM.MatchCenterAndLife/NativeShellIntegration.cs`：
    - 将 **HLTV 比赛详情页**（`HltvMatchDetailPanel.cs`）与 **CSTV 职业赛事与生态中心**（`ProLifeHubPanel.cs`）改为直接挂载在 `MainWindows.Instance._home.transform.parent` 同级内容视口容器（`HullNativeViewportHost`），动态测量左侧边栏与顶部栏边界并自适应各分辨率，侧边栏、顶部导航与「继续」按钮始终可点，监听 `MainWindows.OnWindowSwitched` 做到切换任意原生页自动平滑隐藏。
    - 克隆原生左侧栏 `"statistic"` 按钮并通过 `TopMenuLogoAndName.RegisterMenuButton` 正式注册 **`CSTV`** 导航入口（支持原版选中高亮条 `_bgForBtns` 联动，彻底移除原先遮挡「设置」的左下角浮窗胶囊）。
    - Hook `HomeWindow_rd2.Renew`（Postfix），在原版首页训练赛邀请区域（`skrimsHolder` / `skrimsTitle`）注入常驻 **`● LIVE 天梯直播 · 职业生态中心 / 立即开播`** 卡片（支持自动刷新今日可开播人数与待处理 VRS 递补提醒，无训练赛邀请的日子亦常驻显示，点击直达直播打天梯页）。
- **修复 UGUI 列表行折叠重叠 Bug**：
  - 修复 `UiThemeFactory.cs` 中 `CreateVerticalScroll` 的 `vlg.childControlHeight = true`（原 `false` 导致所有 `sizeDelta.y = 0` 的行折叠重叠），新增 `SetRowHeight` 与 `ForceRebuildLayout` 并应用于两套面板全部滚动列表。
- **第 2 步：独立原创密集多赛程与预选赛引擎（`src/EM.MatchCenterAndLife/DenseCalendarModule.cs`）**：
  - **多线上赛并发**：Hook `TournamentYearScheduler.HasTournamentOverlap`、`TournamentEngine.FillRegisteredList`（`Priority.First` 上下文记录，零冲突兼容 `HullRealizationSupplement`）、`TournamentEngine.GetAvailableTeams`、`TournamentEngine.TryRegisterPlayer`（`Priority.Low` 保留 TOR 拒赛拦截）与 `TournamentEngine.RegisterPlayer`，允许非 LAN 线上赛最多 3 项并存、单队同时参加最多 2 项线上赛（严格保持线下 LAN 撞期互斥）。
  - **线上赛一天双赛**：Hook `CalendarController.OnMatchEnded` 与 `MatchesEngine.ProcessAIMatches`，在非淘汰赛阶段的线上赛事中，完成当日首轮后同日排布第二轮（严格封顶每队每日 2 场，不压缩线下 LAN）。
  - **T1/T2 线上封闭预选赛**：Hook `TournamentEngine.CheckEvents`，在符合条件的 T1/T2 赛事开赛前 3-5 天为 VRS 边缘队伍自动组织 4 强 BO3 线上封闭预选赛（生成真实 `DataMatch` 对局，支持玩家亲自出战并同步 CSTV/HLTV 详情），冠军自动晋级正赛席位。
  - **赛前退赛与 VRS 递补**：开赛前 1-2 天处理 AI 因高阶线下赛撞期/阵容不足/签证状况导致的退赛并按 VRS 顺位递补（若玩家俱乐部为第一候补则发邮件并在新 Tab 4「赛程调度 & 递补」提供一键接受/婉拒）；玩家亦可在 Tab 4 对未开赛赛事一键「退赛让位」并自动由 AI 候补补位。
- **构建与安全校验**：
  - 全部 12 个 Harmony Hook 通过 `audit_harmony_safety --check` 审计（`0` 风险、`0` 缺失）。
  - Release 启用分析器编译通过（`0` 警告、`0` 错误），同步部署至 `Release\Hull Match Center & Life\BepInEx\plugins\Hull Match Center & Life\HullMatchCenterAndLife.dll` 及游戏插件目录，SHA-256 一致（`873CDE8F3E965073FC758B83F119F734E6257B69C9CC3B3351BA59069245BC76`，`163,840 bytes`）。
