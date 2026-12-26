# EM2026-ModSuite 变更记录

> 从工作区根目录 `c:\AI A\AGENTS.md` 归档复制至本项目目录，后续变更请直接追加至本文件。

### 补充更新（2026-12-03 — EM2026 Major 按城市独立图标、历史战绩导出及 21 城按年精准匹配）

- **EM2026-ModSuite**：
  - 为全部 21 座 Major 举办城市配置独立 `LogoKey`（`major_<id>`）及 21 张 512×512 透明图标，轮换新赛季 Major 时按城市独立切换图标且绝不影响历史已完赛 Major 与 3D 奖杯（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)、[major_cities.json](config/major_cities.json)）。
  - 新增 [HistoryExportModule.cs](src/EM.ClubAndTourneySuite/HistoryExportModule.cs) 与 F9 面板导出按钮（[SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs)），导出 `#!EM2026CHRONICLE v1` 历史战绩 `.txt`（全历史赛事、比赛、主队阵容/选手、VRS 排名），编译 0 警告 0 错误并同步至游戏与整合包目录。
  - 将 EM2026 21 城 Major 独立图标与历史战绩导出改动提交至 Git（`764cda4`）。
- **EM2026 全部 21 城 Major 图标按年精准匹配（2020–2036 + 2020 前原版保留 + 无年份兜底，2026-12-03）**：
  - 新增 [generate_yearly_major_logos.py](tools/generate_yearly_major_logos.py)，复用原版花体字形（含上海 Major 花体 `0` 及原版 `20`/`2`/`4`/`6` 等），生成全部 21 城 `major_<city>_2020..2036.png`（357 张）、无年份兜底 `major_<city>.png`（21 张）及 2020 前原版保留（3 张），总计 381 张 512×512 透明 PNG。
  - 在 [ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs) 实现按赛事年份优先匹配 `major_<city>_<year>`、范围外自动回退无年份 `major_<city>`，零警告重编并同步 381 张图标与 DLL 至游戏目录及整合包。

### 补充更新（2026-12-03 — `HullMatchCenterAndLife.dll` v1.1.0 原生全屏化、首页开播常驻入口与密集赛程引擎）

- 在 `src\EM.MatchCenterAndLife` 完成独立原创插件 v1.1.0 升级并部署至独立发布包及游戏目录（`0` 警告、`0` 错误，12 个 Harmony Hook 全部 `[OK]` 零风险，SHA-256：`873CDE8F3E965073FC758B83F119F734E6257B69C9CC3B3351BA59069245BC76`）：
  - 新增 `NativeShellIntegration.cs`：将 HLTV 比赛详情与 CSTV 职业生态中心改为挂载于 `MainWindows` 原生内容区视口；在原生左侧导航栏注册 **`CSTV`** 入口；在 `HomeWindow_rd2` 训练赛邀请区（`skrimsHolder`）注入常驻 **「天梯直播 / 立即开播」** 卡片，彻底移除外挂式弹窗与浮窗按钮。
  - 修复 `UiThemeFactory.cs` 中 `VerticalLayoutGroup.childControlHeight = true` 导致的滚动列表行重叠折叠 Bug，并升级 `ProLifeHubPanel.cs` 为响应式 5 页签。
  - 新增 `DenseCalendarModule.cs`：实现适配本套 VRS/TOR 生态的**多线上赛并发**、**线上赛一天双赛**、**T1/T2 线上封闭预选赛**以及**赛前退赛与 VRS 递补**，并在第 5 页签「赛程调度 & 递补」提供可视化退赛让位、递补确认与预选赛战况查看。

### 补充修复（2026-12-03 — `HullMatchCenterAndLife.dll` 侧栏间距、主页假邀请堆叠与按钮点击路由修复）

- 新增 `UiClickRouter.cs`（Hook `UnityEngine.UI.Button.Press` `[OK]` 144B），将插件内全部按钮（侧栏 `CSTV`、主页「立即开播」、页签/列表/退赛/递补）统一接入指针级点击分发并关闭克隆按钮的持久化 Inspector 监听器。
- 修复 `NativeShellIntegration.cs`：压缩 `LeftMenu` 内 `------spacer` 至 `10px` 消除「术语库 / 设置」拥挤；替换 `CSTV` 为独立 64×64 转播图标；清理主页未初始化 `#2 Navi are calling` 占位卡片并按实际行数同步 `skrimsHolder` 高度，避免覆盖「» 组织」；原生内容区改为直接挂载至 `Canvas/MainWindows/Windows` 去除重复边距。
- Release 零警告编译，全部 13 个 Harmony Hook 零风险通过，同步部署至独立发布包及游戏目录。

### 补充更新（2026-12-03 — `EM.MatchCenterAndLife` v2.0.0 全游戏深蓝紫 UI 风格重构）

- 在 `src\EM.MatchCenterAndLife` 中完成全游戏深蓝紫现代电竞 UI 风格重构：
  - 新增 [GlobalUiOverhaulModule.cs](src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)：隐藏原版灰绿 `3dBg` 与四角暗边阴影，设置相机底色并挂载 `480×270` 抖动深蓝紫（`#10124A`）柔光渐变背景，增量换肤全游戏原生页面与弹窗（严格保护队标/头像/国旗/奖杯/状态色）。
  - 新增 [ModernSidebarAndTopBarModule.cs](src/EM.MatchCenterAndLife/ModernSidebarAndTopBarModule.cs)：以 `220px` 分组深蓝紫侧栏（俱乐部徽章卡、五大分组、未读红标、强调色流光选中态、`CSTV`、底部固定 `术语库`/`设置`）替代原版左侧栏视觉，并重绘顶栏 `<` `>`、面包屑眉标与拼接圆角 `继续 / 进行比赛` + `»` 按钮（去除原版绿光）。
  - 升级 [UiThemeFactory.cs](src/EM.MatchCenterAndLife/UiThemeFactory.cs)、[UiClickRouter.cs](src/EM.MatchCenterAndLife/UiClickRouter.cs)、[NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)、[MatchCenterConfig.cs](src/EM.MatchCenterAndLife/MatchCenterConfig.cs)、[HltvMatchDetailPanel.cs](src/EM.MatchCenterAndLife/HltvMatchDetailPanel.cs)、[ProLifeHubPanel.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.cs) 与 [MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)。
  - `15/15` Harmony Hook 通过 `audit_harmony_safety --check`（`0` RISK / `0` Missing），Release 编译 `0` 警告 `0` 错误，已同步部署至整合包 `Release` 与游戏目录（`200,192 bytes`，SHA-256 `4404EC833D56852532A105A279FB489BBAF027F0BB3FE3C33CBE438162AE6162`）。

### 补充更新（2026-12-03 — `EM.MatchCenterAndLife` v2.1.0 修复左上角/切页卡顿/堆叠与开播无效，上线开播三选一）

- **4 项交互与性能修复**（[ModernSidebarAndTopBarModule.cs](src/EM.MatchCenterAndLife/ModernSidebarAndTopBarModule.cs)、[GlobalUiOverhaulModule.cs](src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)、[NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)）：
  - 修复左上角俱乐部徽章空白（直接镜像原版 `_topLogo._imageLoader._logo.sprite`）与点击跳转组织详情页（`SquadWindow.OnMoreInfo()`）；修正顶栏 `< >` 箭头 90° 偏转。
  - 缓存所有侧栏/顶栏引用及已换肤窗口 `(InstanceID, childCount)`，移除 `Tick()` 中全部 `GameObject.Find` 与重复扫树，彻底消除切页卡顿。
  - 为首页有效 `HomeSkrimInvite` 补齐 `LayoutElement(68px)` 及无布局组时的显式 Y 坐标错位，彻底解决「立即开播」卡与真实训练赛邀请堆叠遮挡及点击无效问题。
- **开播三选一直播中心**（[Cs2CaseSimulatorModule.cs](src/EM.MatchCenterAndLife/Cs2CaseSimulatorModule.cs)、[LiveTalkShowModule.cs](src/EM.MatchCenterAndLife/LiveTalkShowModule.cs)、[LadderPugMatchModule.cs](src/EM.MatchCenterAndLife/LadderPugMatchModule.cs)、[ProLifeHubPanel.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.cs)）：
  - **🎁 CS2 直播开箱**：内置 6 款经典武器箱、程序化武器/刀/手套贴图、真实 CS2 掉率/磨损/暗金及 52 格平滑转盘模拟器。
  - **💬 直播杂谈**：内置 6 话题自动模拟多轮互动，并预留 OpenAI 兼容 `/chat/completions` 手动自由对话 API 接口（支持游戏内配置，绝不后台自动调用）。
  - **🎮 直播打天梯（真实进比赛）**：生成 5 名 1–2★ 临时高分路人假人队（CS2 Premier `Team <队长>` 红/金徽章 & FACEIT `team_<队长>` 10 级橙环徽章，通过安全 Hook `ImageLoader.Init` 注入），以 `TypeMatch.TRAINING` BO1 真实载入游戏对局（零 VRS、不自动存档），赛后返回生涯自动结算 PR/礼物/连播掉状态并彻底清除临时队与假人。
- **验证与部署**：`16/16` Harmony Hook 审计 `0` RISK / `0` Missing，Release 编译 `0` 警告 `0` 错误，已同步部署至整合包 `Release` 与游戏目录（`262,144 bytes`，SHA-256 `C2BA099E678E35A540AF3EC73F9A1BE1C51369B8E5C5168B9F9EE5F258CB1B62`）。

### 补充更新（2026-12-04 — `EM.MatchCenterAndLife` v2.1.1 消除切页卡顿与首页开播点击兜底修复）

- 优化 [GlobalUiOverhaulModule.cs](src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)、[ModernSidebarAndTopBarModule.cs](src/EM.MatchCenterAndLife/ModernSidebarAndTopBarModule.cs) 与 [NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)：
  - 为 `HullPageBackdrop`、`HullModernSidebar`、`HullNativeViewportHost` 挂载独立嵌套 `Canvas` 隔离 UGUI 批次重绘；将换肤改为切页后延后 2 帧、每帧 `<= 1.2ms` 时间片分帧执行并优先按 `Image.color` 预筛；移除切页时的重复 `ForceRefreshNow` 与多级 `ForceRebuildLayout`。
  - 为首页「立即开播」增加 `GoLivePill` 独立 `Button`、`» 邀请` 标题栏外置「● 立即开播」胶囊键、清除同级装饰 `raycastTarget` 与无弹窗防护的鼠标抬起屏幕矩形命中兜底，解决 `Scroll View` 吞点击问题。
  - Release 编译 `0` 警告 `0` 错误，已部署至 `Release` 与游戏目录（`265,728 bytes`，SHA-256 `19A8E86236B508DA0202E2218D4AE24227241C63F012615B304CEA23D90952BB`）。

### 补充更新（2026-12-04 — `Hull Match Center & Life v2.2.0`：修复开箱黑屏与路人数值、3D 比赛实时弹幕及「先定后果再写文案」全生态 AI 接入）

- 升级独立插件 `src\EM.MatchCenterAndLife`（`HullMatchCenterAndLife.dll` v2.2.0，Release + Analyzers 编译 0 警告 0 错误，13 项游戏 Harmony Hook 全量审计 `0 RISK / 0 Missing`，SHA-256 `A4997C5F13D3C5FB0EAE2F5A938E0A38BCDDC2731009495E2415AFA28A5E1F8D`）：
  - **修复开箱转盘黑屏与 UI 反馈缺失**（`ProLifeHubPanel.cs`、`Cs2CaseSimulatorModule.cs`）：修复 `_caseReelStrip` 轴心偏移导致转盘滚出遮罩、修复重建面板时清空弹幕的问题、清理全部 `□` 豆腐块 Emoji，新增实时观众人数/热度/打赏动态条及观众反应聊天墙。
  - **修复实战天梯 1–2★ 路人数值暴走**（`LadderPugMatchModule.cs`）：查明游戏底层 `Attributes` 为 `1–20` 刻度（原误填 `42–58` 被钳位为 `20` 满级神仙），已重标定为真 1–2★ 高分路人（枪法 `5.6–8.0`、配合/道具 `3.0–5.2`）并补齐 `Initialize()` 与健康/合同子对象。
  - **新增 3D 比赛内实时滚动弹幕浮层**（`LiveMatchDanmakuOverlay.cs`）：零 Hook 轮询 `SimulationMod` 实时击杀、爆头、3K/4K/ACE、1vN 残局、A/B 点安放与赛点，自动在比赛画面上方呈现穿透式弹幕与在线观众胶囊（支持一键开关及 AI 观众动态生成）。
  - **新增「先定后果 → 再写文案」统一 AI 生态引擎与发布会/董事会玩法**（`AiEcosystemEngine.cs`、`PressConferenceModule.cs`、`BoardReviewModule.cs`、`ProLifeHubPanel.AiAndPressTabs.cs`、`LiveTalkShowModule.cs`）：通过严格 JSON 协议让 AI 先决定 `pr_delta`/`budget_delta`/`morale_delta`/`form_delta`/`board_trust_delta`/`viewer_delta` 再撰写合理化文案与弹幕；新增赛前/赛后新闻发布会、俱乐部董事会（含持久化信任度与指令）及 0–3 级接入深度 / 4 角色独立开关的「AI 生态配置」页签（离线全本地回退）。
  - 已同步部署至 Release 目录与游戏 `BepInEx\plugins\Hull Match Center & Life\`。

### 补充修复（2026-12-04 — `Hull Match Center & Life v2.2.1`：发布会无赛禁假比分 + 天梯直播按勾选选手真实出战）

- 修复 `PressConferenceModule.cs` / `AiEcosystemEngine.cs` / `ProLifeHubPanel.AiAndPressTabs.cs`：改用 `MatchStorage.GetByDateRange` 检索近 3 天真实正赛；无真实目标比赛时直接提示「暂无赛前/赛后新闻发布会可开」，彻底移除假 `2:1` 与假对手回退。
- 修复 `LadderPugMatchModule.cs` / `LifeStateStore.cs` / `ProLifeHubPanel.cs`：天梯实战进入前持久化备份原 `MainSquad`（`PendingRestoreMainSquadIds`），按开播页实际勾选的 `1–5` 名俱乐部选手（含替补）出战并自动为不足 5 人的车队补齐临时 1–2★ 路人队友（`hull_pugt_*`），赛后/崩溃重进自动无损还原原首发并清理临时实体。
- Release + Analyzers 编译 0 警告 0 错误（`360,448 bytes`，SHA-256 `02ECD11836049D9FF9ED232C30C43F50A2E5B57DF7A51284FFBC56209DA4E8C8`），已更新 Release 包（游戏进程运行中未强行覆盖游戏目录）。

### 补充修复（2026-12-04 — `Hull Match Center & Life v2.2.2`：恢复 3D 队服/奖杯显示 + 赛前/赛后弹窗原生「接受采访」按钮并同步部署游戏）

- 修复 `GlobalUiOverhaulModule.cs`：不再禁用 `3dBg`（其下挂载 3D 队服 `_shirtControllers` 与 3D 奖杯 `cupsController`），改为仅调整主非 RT 相机背景与 `_bgMat` 着色至 `#10124A`，并在 `Organization` / `KitEditor` / `TrophyRoom` / `Tournament` / `Basecamp` 或任意 3D 模型激活时自动隐藏 `HullPageBackdrop`，彻底恢复 3D 队服与奖杯展示。
- 升级 `NativeShellIntegration.cs` / `PressConferenceModule.cs` / `ProLifeHubPanel.AiAndPressTabs.cs`：在赛前对阵弹窗 `PopupStartDebugMatch` 中央 `VS` 下方注入原生「接受赛前采访」按钮（并在发布会页眉提供「返回开赛界面」按钮一键回到开赛弹窗），同时在 `WinLossPopup` 注入「接受赛后采访」按钮，自动锁定当场真实正赛。
- Release + Analyzers 编译 0 警告 0 错误，已同步部署至 Release 与游戏 `BepInEx\plugins\Hull Match Center & Life\`（`365,568 bytes`，SHA-256 `0E5ECCCF537166360327AEE45E47C4AC7BD9F49F6ED5C15B41A94EDA7E6E929D`，含 v2.2.1 全部修复）。

### 补充更新（2026-12-04 — EM2026-ModSuite 全量 26 项静态审计修复 + 高分天梯撞车职业哥隔离克隆）

- 在 `c:\AI A\EM2026-ModSuite` 完成全部 26 项静态审计问题修复（覆盖 `STATIC_AUDIT_2026-12-04.md` 全部 16 项与额外审计 10 项 `N01`–`N10`），并新增高分天梯职业哥克隆功能：
  - **存档安全与跨档隔离**：`LifeStateStore.cs` 改为存档槽内原子写入（`Save/<slot>/HullMatchCenterLife/life_<career>.json`，`.tmp` + `Flush(true)` + `File.Replace(.bak)`，自动 `.bak` 恢复与 `.corrupt_*` 留证、旧档一次迁移、回档负数天数保护）；`AiEcosystemEngine.cs` 与各面板模块加入 `CareerIdentity` 过期丢弃与跨档状态重置；`MatchCenterConfig.cs` 对 `TalkAiApiKey` 启用 `obf:v1:` 混淆落盘。
  - **实战天梯与高分撞车职业哥**：`LadderPugMatchModule.cs` 修复启动异常局部回滚、早退刷奖励漏洞与无 IGL 补位，并在 CS2 Premier 25k+ / FACEIT Level 10 中概率克隆 1–2 名非本队现役职业选手（通过 `PhotoKey` + `ImageLoader.Init` ID 重定向实现完全一致的头像与昵称，退出即删零污染）；`LiveMatchDanmakuOverlay.cs` 新增撞车弹幕与回放/测试赛抑制。
  - **其余插件与工具链**：`EM.SimFixKit/SlotSnapshotStore.cs` 支持损坏快照回退与跨生涯无效回档隔离；`DenseCalendarModule.cs`、`ProLifeEngine.cs`、`NativeShellIntegration.cs`、`UiThemeFactory.cs`、`GlobalUiOverhaulModule.cs`、`EM.AiBridgeProbe`、`EM.ZhAndVrsPatch`、`EM.ClubAndTourneySuite` 全部完成对应修复并消除全部 3 处 `[RISK]` Harmony Hook；`tools/sync-to-game.ps1` 与 `tools/restore-backup.ps1` 升级覆盖全部 6 插件与 `CustomAssets` 备份/回滚。
  - 全部 6 个插件 `Release` + Analyzers 编译均为 **0 警告 / 0 错误**，Harmony 安全审计 **0 RISK / 0 Missing**，`SlotSnapshotStore` 与 `RxErsZh` 单元测试全部通过，已同步部署至游戏目录与 `Release\`（`HullMatchCenterAndLife.dll` `v2.3.0.0`，SHA-256 三端一致）。

### 补充更新（2026-12-04 — EM2026-ModSuite 二轮静态审计 20 项边界加固与实测通过）

- 完成 [STATIC_AUDIT_2026-12-04_ROUND2.md](STATIC_AUDIT_2026-12-04_ROUND2.md) 全部 14 项（`R2-01`–`R2-14`）及自查 6 项（`S2-01`–`S2-06`）修复：
  - `LifeStateStore.cs`（`.bak` 恢复后立即原子重建主档、稳定 `CareerId` 迁移与临时文件名提正、首发恢复绑定 `TeamId`）、`AiEcosystemEngine.cs`（本机独立 `local_ai_quota.json` 现实日额度）、`MatchCenterConfig.cs` & `ProLifeHubPanel.AiAndPressTabs.cs`（`obf:v2:` HMAC-SHA256 校验，环境变化时保原密文并提示重填）。
  - `BoardReviewModule.cs` / `PressConferenceModule.cs` / `LiveTalkShowModule.cs`（单调请求令牌互斥锁）、`LiveMatchDanmakuOverlay.cs`（场次号 + 地图标识防串台）。
  - `LadderPugMatchModule.cs` & `MatchCenterPlugin.cs`（`Clear()` 前臂装回滚状态、绑定生涯/球队身份防跨档覆写首发、按 `StreamerIds` 结算、清理 `GlobalValues.CurrentMatch` 与残留天梯赛、关闭弹幕独立轮询回合比分、职业哥筛选排除解散队并补齐人数）、`DenseCalendarModule.cs`（`CreateQualifierMatch` 内层失败自回滚）。
  - `EM.SimFixKit/SlotSnapshotStore.cs`（缺失 `manifest.json`/载荷事务隔离解锁 F8）、`tools/sync-to-game.ps1` & `tools/restore-backup.ps1`（`.staging_<stamp>` 原子发布、`schemaVersion=2` 逐文件 SHA-256 清单、安全清理新增 DLL/配置且保留玩家自改文件）。
  - 全 6 插件 `Release` + Analyzers 零警告零错误编译，通过 `R2-01`/`R2-02`/`R2-12` 沙箱端到端测试及 `R2-13`/`R2-14` 单元测试，已部署至游戏目录与 `Release\`（`HullMatchCenterAndLife.dll` `v2.3.0.0`, `391,168 B`, SHA-256 `3EADC5456922F516...`；`EM.SimFixKit.dll` `26,112 B`, `C8540DA17E708C0D...`）。

### 补充更新（2026-12-04 — `Hull Match Center & Life v2.3.1` 赛前弹窗防堆叠与发布会 3 题单次作答锁定）

- 修复 `src\EM.MatchCenterAndLife` 两项实测体验问题并升级至 `v2.3.1`：
  - [NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)：新增 `ResolvePopupHeaderHost` 将 `HullPreMatchInterviewBtn` 与 `HullPostMatchInterviewBtn` 移至弹窗左上角标题栏空白处（`LayoutElement.ignoreLayout = true`），彻底解决赛前弹窗点开「显示胜率」后与「冒险进行快速比赛」堆叠的问题，并动态显示 `X/3` 进度。
  - [LifeStateStore.cs](src/EM.MatchCenterAndLife/LifeStateStore.cs)、[PressConferenceModule.cs](src/EM.MatchCenterAndLife/PressConferenceModule.cs)、[ProLifeHubPanel.AiAndPressTabs.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)：新增 `AnsweredPressQuestionKeys` 持久化与旧存档自动迁移，强制每场赛前/赛后发布会总计 3 题（每题限答一次、入口与回调双重防重），UI 标注 `[已答]` 并锁定已答问题控件且答完自动跳转下一未答记者。
  - 已完成 `Release` + Analyzers 0 警告 0 错误编译，并同步部署至 `Release\` 与游戏插件目录（`HullMatchCenterAndLife.dll` `v2.3.1.0`，`396,800 B`，三端 SHA-256 `3D6E8FB2D288087E...` 一致）。

### 补充更新（2026-12-04 — `Hull Match Center & Life v2.3.2` 发布会 FM/EA FC 风格题库与发言卡片改版）

- 升级 `src\EM.MatchCenterAndLife` 至 `v2.3.2`：
  - [PressConferenceModule.cs](src/EM.MatchCenterAndLife/PressConferenceModule.cs)：引入 `MatchPressContext`、`PressToneKind`（6 种语气）与 `PressAnswerOption`，结合实时 VRS 排名差、主客队首选地图、核心/IGL/低状态/有合约诉求选手、对手核心及赛后真实比分与 MVP 按场次稳定抽选 3 道情境题，每题配备 4 条针对性发言选项与对应本地舆情文案。
  - [ProLifeHubPanel.AiAndPressTabs.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)：左侧改为 4 张带色条和语气标签的完整发言卡片（保留已答锁定、每场 3 题上限与自由输入）。
  - [NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)：收敛布局相关注释为客观行为描述。
  - 已完成 `Release` + Analyzers 0 警告 0 错误编译并同步至 `Release\` 与游戏目录（`HullMatchCenterAndLife.dll` `v2.3.2.0`，`428,544 B`，三端 SHA-256 `EF6CD7E329227B9C...` 一致）。

### 补充更新（2026-12-04 — EM2026 港澳区旗/台湾奥运旗替换与无指挥自动分配 IGL）

- **旗帜替换（`EM.ClubAndTourneySuite`）**：
  - 下载并归一化 `480×320` 不透明 PNG 素材至 `assets\flags_png\`（`Hong Kong.png`、`Macau.png`、`Taiwan.png`），更新 [sync-to-game.ps1](tools/sync-to-game.ps1) 纳入 `CustomAssets\Flags` 同步。
  - 新增 [RegionalFlagOverrideModule.cs](src/EM.ClubAndTourneySuite/RegionalFlagOverrideModule.cs) 并接入 [ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)（同时在 `AutoAlphaModule` 跳过 `ImageLoaderType.FLAG`）：覆盖 `GameManager._flags`、`CountriesDatabase.Instance.Countries`、`ImageLoader.Init`（`FLAG`）、荣誉室/赛事页/赛前赛后弹窗/阵容行，港澳台举办城市（含 `Country="China", City="Hong Kong"` 现有存档）自动展示对应区旗或中华台北奥运旗。
- **无指挥自动分配 IGL（`EM.MatchCenterAndLife v2.3.3`）**：
  - 修改 [LifeStateStore.cs](src/EM.MatchCenterAndLife/LifeStateStore.cs) 与 [LadderPugMatchModule.cs](src/EM.MatchCenterAndLife/LadderPugMatchModule.cs)：天梯 5 人阵容无 IGL 时按 `AttributeType.Leader` 最高者临时指派 IGL（持久化原 IGL 列表并在赛后/回滚/崩溃加载时还原）；常规生涯主力 5 人组缺 IGL 或开赛前自动指派给领袖最高队员。
- **编译与部署**：两插件 `Release` + Analyzers 均为 0 警告 0 错误，确认 `EsportsManager.exe` 未运行后已同步至 `Release\`、游戏插件目录、配置目录及 `LocalLow\...\CustomAssets\Flags\`，三端 SHA-256 核对一致（`EM.ClubAndTourneySuite.dll` `872B32740211C77A...`，`HullMatchCenterAndLife.dll` `v2.3.3.0` `B3A22783040119A6...`）。

### 补充更新（2026-12-04 — EM2026 P0 关键修复：CSTV 输入框激活与草稿保护、Major 枚举序倒置、F9 按钮遮埋与发布包配置清理）

- **CSTV 输入框「点不动」与全链路输入保护**：
  - [UiThemeFactory.cs](src/EM.MatchCenterAndLife/UiThemeFactory.cs)：`CreateInputField` 改为先创建未激活节点（`SetActive(false)`），配齐 `textViewport` / `textComponent` / `placeholder` / `fontAsset` / `contentType` 后再激活，使首次 `TMP_InputField.OnEnable()` 完整创建光标与内部缓存；同时将单行输入 `Text` 改为 `TextOverflowModes.Overflow` + `richText = false`，启用 `customCaretColor = true`、`caretWidth = 2` 及清晰聚焦态色彩，并新增 `IsAnyInputFieldFocused()`。
  - [MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)、[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)、[SaveSnapshotModule.cs](src/EM.SimFixKit/SaveSnapshotModule.cs)、[VrsSupplementUi.cs](src/EM.HullRealizationSupplement/VrsSupplementUi.cs)：全部热键（含 `Escape` 含 1 帧失焦防误关锁存、`F6`/`F7`/`F8`/`F9`/`F10`）在任意输入框聚焦时自动屏蔽。
  - [ProLifeHubPanel.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.cs)、[ProLifeHubPanel.AiAndPressTabs.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)：切页/重建前自动保留 AI 配置 5 栏与杂谈/发布会/董事会草稿；修复 `EcoTestBtn` 忙碌态守卫与 `EcoSaveBtn` 空模型回退 `"gpt-4o-mini"`；异步 AI 回调增加生涯场景与当前页签/子页签守卫，消除跨页签劫持。
  - [ZhAndVrsPlugin.cs](src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)：`OnTmpSetTextPrefix` 与 `RefreshAllActiveTmpTexts` 跳过 `TMP_InputField` 子节点，避免输入含 `ERS` 等词串时篡改渲染文本导致光标错位。
- **Major 退赛枚举倒置修复（`EM.MatchCenterAndLife`）**：
  - [DenseCalendarModule.cs](src/EM.MatchCenterAndLife/DenseCalendarModule.cs)：新增 `GetTierPrestigeRank`（按原版 `T1=0, T2=1, Major=2, T3=3, T4=4` 显式映射为 `Major=0, T1=1, T2=2, T3=3, T4=4`），修正 `TryFindWithdrawingAiTeam` 与 `OnRegisterPlayerPrefix`，防止 AI 战队因与 T1/T2 线下赛撞期而退出 Major。
- **F9 Tab 0 深度恢复按钮遮埋修复（`EM.ClubAndTourneySuite`）**：
  - [SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs)：将「预览空阵容」与「确认按预览恢复」放入顶部锚定 `HintBar`（`top 48..76`，位于 `TeamScroll` `topInset=80` 上方），并补充 `_searchInput` 字体刷新与光标/溢出设置。
- **发布包配置清理**：
  - [ua.esm26.godpanel.cfg](Release/EM2026_真实化与综合增强整合包/1_复制到游戏根目录/BepInEx/config/ua.esm26.godpanel.cfg)：将 `ToggleKey` 恢复为 `F12`（与安装教程一致），并将 `OpenOnStart`、`ForceAcceptSponsors`、`GuaranteedQuickMatch` 均置为 `false`。
- **编译与部署验证**：全部 6 个插件 `Release` 编译均为 `0` 警告 `0` 错误；5 个变更 DLL 已同步至游戏插件目录及对应 `Release\` 目录且三端 SHA-256 全部核对一致（`HullMatchCenterAndLife.dll` `8D769448624E1565...`、`EM.ClubAndTourneySuite.dll` `944FF990AB3B249D...`、`EM.ZhAndVrsPatch.dll` `F9A92BD3EC1A6E75...`、`EM.SimFixKit.dll` `88235C541F98A062...`、`HullRealizationSupplement.dll` `6EA6AD27294F6455...`）。

### 2026-12-04 — 发布会真实后果与邮件入口

- 发布会公开发言中的同意/拒绝会调用游戏原版 TransferEmailActions.Confirm()/Cancel()，真实穿透转会/租借/合同状态。
- 邮件页左下角新增「召开转会/事件特别发布会」按钮；邮件扫描改为按日期取最新转会邮件并支持每次新邮件轮询。
- 新增队内闭门会议、事件特别发布会、AI 记者提问与球员 AI 角色扮演；构建 0 警告 0 错误并同步游戏目录。

### 补充更新（2026-12-04 — 转会特别发布会 AI 意图判断）

- 邮件页在记者 AI 可用时显示特别发布会入口，点击时读取当前邮件。AI 只为本场绑定的转会报价判断明确同意或拒绝；含糊发言、请求失败、换档或报价操作不可用时不执行。普通赛前赛后发布会移除关键词触发交易。
- 比赛中心 Release 编译通过。AI 联机与游戏内交易操作待实机验证。
- 已备份旧 DLL 并同步游戏目录及独立 Release 包，三处 SHA-256 一致。

### 补充更新（2026-12-04 — 邮件特别发布会入口只对待处理报价显示）

- 邮件页仅在记者 AI 可用，且当前邮件是原版允许确认或拒绝的转会或租借报价时显示「召开转会特别发布会」。点击时复查当前邮件和原版操作状态。保留 AI 判断发言意图。
- Release 编译 0 警告、0 错误。已备份旧 DLL，游戏目录与独立发布包同步并通过 SHA-256 校验。游戏内显示待实机核对。

### 补充更新（2026-12-04 — 修复有效租借邮件的特别发布会入口被隐藏）

- 邮件入口从原版 InboxWindow 的邮件详情读取实际展示的邮件，通过 IL2CPP 类型转换复用该邮件自带的原版 TransferEmailActions。显示和点击时检查报价操作状态，执行时仍校验绑定邮件和原版状态。
- Release 编译 0 警告、0 错误。旧 DLL 已备份，游戏目录与独立发布包的新 DLL 哈希一致。实际邮件切换仍待游戏内验证。

### 补充更新（2026-12-04 — 特别发布会报道布局与连续追问）

- 将报道、问答记录和游戏影响移到特别发布会右侧独立滚动栏，按实际换行高度排版。左侧保留提问、备选回答与输入。
- AI 追问携带最近四轮记者问题、经理原话及媒体追问，并优先延续最后一轮新话题。生成失败可以重试。首问异步完成后自动刷新当前页。
- Release 编译 0 警告、0 错误。已备份并同步游戏目录与独立发布包，SHA-256 一致。实机布局及真实模型追问待验证。

### 补充更新（2026-12-06 — 新功能 P0/P1 修复与首轮遗留 P1 全量收口）

- **`EM.MatchCenterAndLife v2.4.0`（新功能闭门会议 / 特别发布会 / 邮件监听与首轮遗留 P1 修复）**：
  - **界面布局与点击防穿透**：重写队内闭门会议右侧双分栏布局与动态测量行高，修复按钮文字截断与上下控件堆叠遮挡（[ProLifeHubPanel.TeamMeetingTab.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.TeamMeetingTab.cs)）；修复第 4 子页签高亮漏刷、赛前/赛后发布会与转会特别发布会状态串音、特别发布会/闭门会议输入草稿保护与非生涯场景刷新越界（[ProLifeHubPanel.AiAndPressTabs.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)、[ProLifeHubPanel.SpecialPressTab.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.SpecialPressTab.cs)）；`UiClickRouter` 补齐 `IsActive() && IsInteractable()` 禁用按钮拦截（[UiClickRouter.cs](src/EM.MatchCenterAndLife/UiClickRouter.cs)）；现代侧栏中部导航改为可滚动裁切视口，弹窗前恢复底层窗口防白屏，原生队伍页「队内会议」按钮仅对玩家本队显示，并阻止鼠标抬起直判穿透 F9 / GodPanel 高优画布（[ModernSidebarAndTopBarModule.cs](src/EM.MatchCenterAndLife/ModernSidebarAndTopBarModule.cs)、[NativeShellIntegration.cs](src/EM.MatchCenterAndLife/NativeShellIntegration.cs)、[HltvMatchDetailPanel.cs](src/EM.MatchCenterAndLife/HltvMatchDetailPanel.cs)、[GlobalUiOverhaulModule.cs](src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)、[LiveMatchDanmakuOverlay.cs](src/EM.MatchCenterAndLife/LiveMatchDanmakuOverlay.cs)）。
  - **AI 生态、发布会与后台线程安全**：将 `ContractEngine.NextDay()` 后台线程触发的 `OnNewEmailReceived` 封送回 Unity 主线程并加去重队列，补齐原版转会操作失败原因回传与收件箱详情刷新（[TransferEventWatcher.cs](src/EM.MatchCenterAndLife/TransferEventWatcher.cs)）；修复 `AppendActivityContext` 循环下界死循环、`PlayerVoice` 角色开关校验、推理模型 `<think>` 剥离与 4096 Token 预算、特别发布会单事件后果结算次数上限（3 轮）及赛后 `_pinnedPostMatch` 自动释放（[AiEcosystemEngine.cs](src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[TeamMeetingModule.cs](src/EM.MatchCenterAndLife/TeamMeetingModule.cs)、[SpecialPressModule.cs](src/EM.MatchCenterAndLife/SpecialPressModule.cs)、[PressConferenceModule.cs](src/EM.MatchCenterAndLife/PressConferenceModule.cs)）。
  - **赛程调度、天梯恢复与存档迁移**：`DenseCalendarModule` 补齐开赛前待定递补自动回填、LAN/大赛撞期保留、5 人阵容与同俱乐部重复报名校验及切档重置（[DenseCalendarModule.cs](src/EM.MatchCenterAndLife/DenseCalendarModule.cs)）；`FindNextUpcomingUserMatch` 排除训练赛（[ProLifeEngine.cs](src/EM.MatchCenterAndLife/ProLifeEngine.cs)）；天梯崩溃恢复要求 5 人全量归位后才清除备份（[LadderPugMatchModule.cs](src/EM.MatchCenterAndLife/LadderPugMatchModule.cs)）；云存档 ID 生成后自动识别迁移 `life_local_*.json`（[LifeStateStore.cs](src/EM.MatchCenterAndLife/LifeStateStore.cs)）。
- **`EM.ClubAndTourneySuite`（修改器兼容、自动抠图、赞助商与旗帜对象池修复）**：
  - 联动 `ESM26.GodPanel` 输入锁（`SetGameUiBlocked` / `InternalInputAccess` / `DebugModeConfig`），将 F9 返回胶囊画布提升至 `30050` 并绕过按键拦截（[TrophyAndGodPanelModules.cs](src/EM.ClubAndTourneySuite/TrophyAndGodPanelModules.cs)、[SuiteUguiPanel.cs](src/EM.ClubAndTourneySuite/SuiteUguiPanel.cs)、[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）。
  - 修复 `AutoAlphaModule` 对 `_lastType`/国旗/地图误抠、双重 `ReadPixels` 及 `ClearCache` 销毁在用贴图；修复赞助商买断暂存品类冲突校验、移除未签约自定义赞助商提前 `InitializeQuest()`、修复 `ReloadConfigs` 集合残留与任务奖励未领即清，并补齐 6 家改名赞助商在 [sponsors_countries.json](config/sponsors_countries.json) 与 [sponsors_tier_overrides.json](config/sponsors_tier_overrides.json) 中的精确映射（[SponsorRealismModule.cs](src/EM.ClubAndTourneySuite/SponsorRealismModule.cs)）；修复港澳台旗帜兜底污染复用行 `imgs[0]` 的问题（[RegionalFlagOverrideModule.cs](src/EM.ClubAndTourneySuite/RegionalFlagOverrideModule.cs)）。
- **`EM.SimFixKit`、`EM.HullRealizationSupplement`、`EM.ZhAndVrsPatch`、`EM.AiBridgeProbe` 与工具脚本**：
  - F8 回档优先按核心原版存档 `SlotData.mpack` 哈希比对，杜绝模组侧边 JSON 落盘劫持回档至当天（[SlotSnapshotStore.cs](src/EM.SimFixKit/SlotSnapshotStore.cs)、[SaveSnapshotModule.cs](src/EM.SimFixKit/SaveSnapshotModule.cs)）。
  - VRS 状态库补齐切档重置、`.bak` 自动恢复、Major 初始赛区归属持久化、未保存强退世界状态对账、选手 ID 索引加速与首页/F10 区域快照缓存，修正 `OnCanParticipatePostfix` 硬性参赛前置校验与 `NA` 词边界误判，并统一 `VrsMathAndDisplayModule` 小图回合差计算口径（[CareerVrsStateStore.cs](src/EM.HullRealizationSupplement/CareerVrsStateStore.cs)、[MajorAndTorInvitationEngine.cs](src/EM.HullRealizationSupplement/MajorAndTorInvitationEngine.cs)、[VrsMathAndDisplayModule.cs](src/EM.HullRealizationSupplement/VrsMathAndDisplayModule.cs)、[HomeRegionalRankingUiModule.cs](src/EM.HullRealizationSupplement/HomeRegionalRankingUiModule.cs)、[VrsSupplementUi.cs](src/EM.HullRealizationSupplement/VrsSupplementUi.cs)）。
  - 差旅悬浮条增加 `dialog.IsEnd` 防二次扣款校验；将 `EM.AiBridgeProbe` 跨程序集调用全部封装进 `NoInlining` 运行时守卫消除 `SoftDependency` 缺失崩溃；调试桥写接口强制 `POST` + 同源校验，修复 `/openorg` 传参、`/kitsetpos` 不变文化浮点解析与 `EndMatchPostfix` FIFO 去重（[ZhAndVrsPlugin.cs](src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)、[AiBridgeProbePlugin.cs](src/EM.AiBridgeProbe/AiBridgeProbePlugin.cs)）。
  - 修复 [sync-to-game.ps1](tools/sync-to-game.ps1) 与 [restore-backup.ps1](tools/restore-backup.ps1) 的 `-GameDir` 尾斜杠规整、唯一暂存目录及两阶段先全量校验再覆盖恢复。
- **全量编译与三端同步验证**：全部 6 个插件 `Release` 编译均为 `0` 警告、`0` 错误；已创建原子备份 `backups/20261206_140415`，同步全部 6 个 DLL 与 12 份配置 JSON 至游戏目录及三套 `Release\` 发布包，18 项产物三端 SHA-256 100% 一致（`HullMatchCenterAndLife.dll` `AADF88B49D322978...`、`EM.ClubAndTourneySuite.dll` `51F02A5660710C96...`、`HullRealizationSupplement.dll` `1141877028F5BAA3...`、`EM.SimFixKit.dll` `259382D028449764...`、`EM.ZhAndVrsPatch.dll` `FFB4631F01F00571...`、`EM.AiBridgeProbe.dll` `2F1FE68D48229E00...`）。

### 补充更新（2026-12-06 — 修复 AI 买卖/视角混淆与新增 FM/EA FC 风格社媒广场 + 原生 AI 邮件新闻系统）

- **结构化交易方向与全链路视角防混淆**：
  - [TransferEventWatcher.cs](src/EM.MatchCenterAndLife/TransferEventWatcher.cs)：直接读取原版 `TransferOfferContent.ContractData`（`ContractOffer`）与 `DataEmail.Author`，提取结构化 `StructuredOfferContext`（精确区分 `TeamInput` 买方/租入方、`TeamOutput` 卖方/出借方、续约、自由人、租期、报价/还价/挂牌价、谈判轮次、标的球员归属及原版按钮操作含义），并明确标注邮件正文中的“我们/我方”指代发件方而非玩家俱乐部；同时优化阵容变动日志为 `【我方引援/入队】` 与 `【我方离队/转出】`。
  - [AiEcosystemEngine.cs](src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[PressConferenceModule.cs](src/EM.MatchCenterAndLife/PressConferenceModule.cs)、[SpecialPressModule.cs](src/EM.MatchCenterAndLife/SpecialPressModule.cs)、[TeamMeetingModule.cs](src/EM.MatchCenterAndLife/TeamMeetingModule.cs)、[LiveTalkShowModule.cs](src/EM.MatchCenterAndLife/LiveTalkShowModule.cs)：补全俱乐部实况档案中的选手主力首发/替补席（含坐板凳周数）、位置、年龄、薪资、身价、合同到期、租借母队、退役计划与离队原因，补齐比赛赛事级别/LAN、我方与对手比分方向、MVP 归属（我方队员 vs 对手队员）及下一对手 VRS 排名与核心阵容；同步加固全部场景系统提示词的视角与买卖方向硬约束。
- **FM / EA FC 风格「社媒广场」与原生收件箱 AI 新闻邮件**：
  - 新增 [SocialMediaAndNewsModule.cs](src/EM.MatchCenterAndLife/SocialMediaAndNewsModule.cs) 与 [ProLifeHubPanel.SocialFeedTab.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.SocialFeedTab.cs)，并在 [LifeStateStore.cs](src/EM.MatchCenterAndLife/LifeStateStore.cs)、[MatchCenterConfig.cs](src/EM.MatchCenterAndLife/MatchCenterConfig.cs)、[ProLifeHubPanel.AiAndPressTabs.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)、[ProLifeHubPanel.TeamMeetingTab.cs](src/EM.MatchCenterAndLife/ProLifeHubPanel.TeamMeetingTab.cs) 接入持久化与 UI：
    - 在 CSTV Tab 2 新增 `[社媒广场] 热搜 & 网友评论` 子页签，支持按「全部 / 权威媒评 / 贴吧热议 / 选手动态 / 官微董事会」筛选，动态渲染带认证徽章、热搜话题、赞转评与多立场网友高赞评论区的社媒卡片，并配实时热搜榜与舆论风向统计。
    - 仅在已接入 AI 且 AI 成功生成内容时（未接 AI 时默认绝不发送），自动将发布会、特别发布会、董事会决议、直播爆火切片与手动生成的 AI 社媒头条通过原生 `DataEmails.Add` 投递至游戏收件箱（支持在社媒广场与 AI 配置页随时开关 `EnableAiSocialInboxEmails`），并防止自发新闻邮件回环触发转会监听。
- **编译与部署验证**：全 6 插件 `Release` 编译 `0` 警告、`0` 错误；已创建原子备份 `backups/20261206_161314`，`HullMatchCenterAndLife.dll` 同步至游戏目录与独立 `Release\` 包且三端 SHA-256 一致（`CCF786DB329C8725...`）。

### 补充修复（2026-12-06 — 修正原版还价阶段 `CounterOffer` 与被拒 `TransferPrice` 字段反转）

- [TransferEventWatcher.cs](src/EM.MatchCenterAndLife/TransferEventWatcher.cs)、[SpecialPressModule.cs](src/EM.MatchCenterAndLife/SpecialPressModule.cs)：适配游戏原版谈判数据结构特性——当 `ContractOffer.CounterOffer > 0`（还价回复阶段）时，将 `CounterOffer` 明确标为 **「对方最新还价（当前实际报价/要价）」**，将 `TransferPrice` 标为 **「我方被拒的上一轮要价/出价」**，并在特别发布会提示词中强制区分两者，避免 AI 把玩家被拒绝的旧要价误当成对方当前报价。
- `EM.MatchCenterAndLife` `Release` 编译 `0` 警告、`0` 错误（SHA-256：`54D4C96F21FDA4CE...`），已同步更新独立 `Release\` 包（因游戏进程运行中，未强制覆盖游戏目录 DLL）。

### 补充更新（2026-12-06 — 原版还价邮件正文只增不减明示对方最新报价/要价）

- [TransferEventWatcher.cs](src/EM.MatchCenterAndLife/TransferEventWatcher.cs)、[MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)：新增 `BuildCounterOfferBodyNote` 并挂载 `EmailView.SetupBody` Postfix——仅在渲染层向还价阶段（`CounterOffer > 0`）的转会邮件正文末尾追加一行醒目提示（卖方显示「对方目前可接受的报价为 `$X`」，买方显示「对方目前开出的要价为 `$X`」，并附我方被拒旧价对照），不改动原版价格框显示，也不污染存档内的 `DataEmail` 原文。
- `EM.MatchCenterAndLife` `Release` 编译 `0` 警告、`0` 错误，已同步至游戏目录与独立 `Release\` 包，三端 SHA-256 核对一致（`14B787F7095F4B4E...`）。

## 2026-12-06（新增独立可卸载扩展包 `Hull Sell-On Clauses` 永久转会二转分成系统 MVP 第一期 + AI 特别发布会软桥接）

- **新增独立可卸载插件 `src/EM.SellOnClauses` -> `HullSellOnClauses.dll`**（零外部插件硬依赖、不修改原版 `SlotData.mpack`，删除 `BepInEx\plugins\Hull Sell-On Clauses\` 即可彻底卸载）：
  - **报价弹窗二转选择栏（[SellOnPopupUi.cs](src/EM.SellOnClauses/SellOnPopupUi.cs)）**：挂钩 `TransferOfferPopup`，在涉及玩家的永久转会（`TypeContract.FULLTIME`）弹窗内注入 `0% / 10% / 15% / 20% / 25% / 30%` 总价二转选择栏与实时等效价值/转售率/对方接受度提示；租借、挂牌与员工转会时自动隐藏。
  - **谈判等效价接受度引擎（[SellOnValuationEngine.cs](src/EM.SellOnClauses/SellOnValuationEngine.cs)、[SellOnHooks.cs](src/EM.SellOnClauses/SellOnHooks.cs)）**：综合选手年龄/潜力/评分/退役倾向、俱乐部层级与非线性抵触曲线，在 `ContractEngine.TickDueTransferOfferReplies` 评估期通过 `Finalizer` 安全回滚机制让买方提供二转换取真实现金让步、卖方索要过高二转时触发对方还价/拒绝，且绝不篡改真实转会费显示与扣款。
  - **二次转出自动分账与收件箱财务通知（[SellOnStateStore.cs](src/EM.SellOnClauses/SellOnStateStore.cs)、[SellOnHooks.cs](src/EM.SellOnClauses/SellOnHooks.cs)）**：按槽位+生涯隔离的原子 JSON 持久化（`.tmp` + `Flush(true)` + `.bak` 恢复），跨线程安全派发至 Unity 主线程执行 `DataFinances.AddBudget` 预算划转与 `DataEmails.Add` 财务通知；自由离队/退役/原受益方回购自动核销。
  - **二转条款一览面板（[SellOnOverviewPanel.cs](src/EM.SellOnClauses/SellOnOverviewPanel.cs)）**：支持 `F4`（可配置，已加 `TMP_InputField.isFocused` 防误触）打开三页签面板（我方分成权 / 我方分成义务 / 历史已结算账单）。
- **AI 特别发布会反射软桥接（[SellOnBridgeApi.cs](src/EM.SellOnClauses/SellOnBridgeApi.cs)、[TransferEventWatcher.cs](src/EM.MatchCenterAndLife/TransferEventWatcher.cs)、[SpecialPressModule.cs](src/EM.MatchCenterAndLife/SpecialPressModule.cs)）**：
  - `EM.MatchCenterAndLife` 仅通过运行时反射探测 `HullSellOnClauses`：启用时自动将当前报价附带的真实二转比例注入 `moneyTerms` 并允许 AI 记者/经理真实讨论二转；卸载后自动切换为禁止虚构二转条款的提示约束，保持零耦合。
- **构建与三方同步验证**：更新 [sync-to-game.ps1](tools/sync-to-game.ps1) 与独立发布包 `Release\Hull Sell-On Clauses\`；全量 7 个插件 `Release` 编译 `0` 警告 `0` 错误，`HullSellOnClauses.dll`（`53081DA1A2A96C91B5A60D45FCFAF7B6A40AA64D0019DE5759AD38B797546AA5`）与 `HullMatchCenterAndLife.dll`（`7C81D79F3838041443B61EAF5A4781B9224803BDEC916A4D2EFE14478D049CEA`）工作区/游戏目录/Release 三方 SHA-256 完全一致。

### 2026-12-06 · 整理发布文件

- 将临时 BUG 检查报告、轮次汇总和静态审计报告移出发布提交，保留本地副本，并忽略同类临时报告。

### 补充修复（2026-12-06 — 新闻与二转财务邮件改为非阻塞普通新闻级别）

- 修复 [SocialMediaAndNewsModule.cs](src/EM.MatchCenterAndLife/SocialMediaAndNewsModule.cs) 与 [SellOnHooks.cs](src/EM.SellOnClauses/SellOnHooks.cs) 在创建游戏内邮件时误设 `email.IsActive = true` 导致右上角出现「前往邮件回复邮件」气泡并打断模拟日程推进的问题：
  - 统一改为 `DataEmailBuilder.WithActiveState(email, false)` 并在 `email.Initialize()` 后再次保持 `email.IsActive = false`，使其与原版 `CS2 News` / `DRAFT5.gg` 新闻邮件同级（仅收件箱未读展示，绝不强制要求查阅、不阻塞「继续」按钮推进日程）。

## 2026-12-06（全套件主线程减负与卡顿治理）

- **`EM.ZhAndVrsPatch`（[ZhAndVrsPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)）**：移除每 `1.2s` 执行一次的全场景 `FindObjectsOfType<TMP_Text>(true)` 定时扫描（动态文本已由 `TMP_Text.set_text` 实时覆盖），并为 `OnTmpSetTextPrefix` 增加长度与关键字前置短路，显著降低每次切页时的文本赋值开销；战术描述轮询由 `0.25s` 放宽至 `0.5s`。
- **`EM.SimFixKit`（[SaveSnapshotModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.SimFixKit/SaveSnapshotModule.cs)、[SlotSnapshotStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.SimFixKit/SlotSnapshotStore.cs)）**：将 34–58 MB 存档快照拷贝与 SHA-256 校验彻底移出 Unity 主线程改为 `Task.Run` 后台异步执行（主线程预先读取 `Career` 标识保证 IL2CPP 线程安全），移除主线程 `SaveWriter.WaitForPendingSave()` 硬阻塞，并新增 `25s` 自动防抖与 `SaveRecoveryMarker` 写入态跳过，消除连拍 3 次导致的明显卡死。
- **`EM.AiBridgeProbe`（[AiBridgeProbePlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.AiBridgeProbe/AiBridgeProbePlugin.cs)）**：将开发期调试探针 `EnableAutoUiScan` 默认值改为 `false`，消除每 `8s` 执行一次的 `Resources.FindObjectsOfTypeAll<TMP_Text>()` 全内存扫描（仍可通过 HTTP 调试接口按需触发）。
- **`EM.MatchCenterAndLife`（[MatchCenterPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)、[NativeShellIntegration.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/NativeShellIntegration.cs)）**：消除生涯界面中每 `0.6s` 无条件触发的全场景 `FindObjectOfType<SimulationMod>()` 扫描（仅在离开生涯且无活跃战队时才检测），并将场景检测放宽至 `1.2s`、按钮状态检测由 `0.20s` 放宽至 `0.65s`。
- **`EM.ClubAndTourneySuite`（[ClubAndTourneyPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）**：将未安装 GodPanel 时的反射连接重试限制为最多 5 次（不再永久轮询），并将低频覆盖层 Tick 由 `0.25s` 放宽至 `0.60s`。
- **构建与同步**：全部 7 个插件 `Release` 编译 `0` 警告 `0` 错误，已同步至游戏目录与 `Release` 发布目录（备份 `20261206_192056`）。

## 2026-12-06（参照 `iamgri mod` 背景策略修复全局 UI 背景卡顿与 GPU 双重重绘）

- **`EM.MatchCenterAndLife`（[GlobalUiOverhaulModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)）**：
  - **2D 页面按需关闭 `3dBg`**：参照 `iamgri mod`（`EMSkinCore.Backdrop`）直接关闭重度 3D 场景的做法，在首页/邮件/阵容/转会/财务/CSTV 等普通 2D 页面将 `3dBg` 设为 `SetActive(false)`，仅留轻量相机底色 + 静态 2D 渐变底图，彻底消除“3D 背景全天候渲染 + 全屏 2D 底图盖顶”的双重全屏 Overdraw；切至俱乐部/球衣/奖杯/赛事/基地等需要 3D 舞台的页面时再按需开启 `3dBg`。
  - **移除每帧 60 FPS 背景与 3D 控制器扫描**：将 `EnsureBackdropAndCamerasOnce()` 改为初始化一次后零开销快路径，背景与 `3dBg` 显隐切换仅在窗口名或 CSTV 状态变化时触发（辅以 `1.2s` 低频兜底），并移除 `_pageBackdrop` 多余的嵌套 `Canvas`。
  - **零分配弹窗脏检测**：`ComputeWindowDirtySignature` 改为纯 O(1) 的 `childCount` 签名，消除弹窗开启时每 `1.0s` 执行一次的 `GetComponentsInChildren<Image>(false)` 整树枚举，轮询间隔放宽至 `1.5s`。
- **构建与三方同步**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误，三方 SHA-256 一致（`427040422FD40A74ACA2B4751320060103B489C628FA347B429DF1515D6FA440`）。

## 2026-12-06（修复阵容页 2.8s 卡顿与右侧悬停高亮延迟 + `3dBg` 真正按白名单关闭）

- **`EM.MatchCenterAndLife`（[GlobalUiOverhaulModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)）**：
  - **修复 `3dBg` 死循环导致从未关闭的 Bug**：原 `ShouldReveal3dStage` 会检查 `_msbc._shirtControllers[i].shirtGo.activeInHierarchy`，而 3D 球衣挂在 `3dBg` 下在首页/阵容页始终为激活态，导致 `3dBg` 一次都没关掉。现改为**严格按真实 3D 舞台窗口白名单**（`organization/kit/trophy/tournament/basecamp`）开启 `3dBg`，其余 2D 页面（含 `home/squad/inbox/transfers`）100% 关闭 `3dBg`；并修复 `_bg3dRoot` 首次查找为 `null` 时不再重试的问题。
  - **恢复 `_pageBackdrop` 独立静态子 `Canvas`**：隔离全屏底图批次，防止在阵容页右侧移动鼠标触发按钮高亮时把全屏底图拖入主 Canvas 重建。
- **`EM.ClubAndTourneySuite`（[ClubAndTourneyPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）**：
  - 优化 `AutoAlpha`：`src.isReadable == true` 时直接走内存 `GetPixels32()` 零 GPU 管线停顿，不再无条件创建 `RenderTexture` + `ReadPixels`；对 `>1024` 不可读大图集直接跳过，显著缓解切入阵容页时的加载卡顿。
- **构建与三方同步**：`HullMatchCenterAndLife.dll`（`6696A5A555FA1B53E8A643A9EA1A4977B25ECA60076C383947F9600454D84AE9`）与 `EM.ClubAndTourneySuite.dll`（`DBB80EAA47006C3D6F834328ED7F7401F7549B23330031E9EE6FC11F021BAFB2`）`Release` 编译 `0` 警告 `0` 错误，三方 SHA-256 一致。

## 2026-12-06（修复邮件「报名」按钮被 TOR 静默拦截与切换邮件反射/读盘卡顿）

- **`EM.HullRealizationSupplement`（[MajorAndTorInvitationEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/MajorAndTorInvitationEngine.cs)）**：
  - 修复 `OnTryRegisterPlayerPrefix` 对已记录拒绝的赛事静默返回 `TournamentRegistration.Refused` 导致收件箱「报名」按钮看似失效无响应的问题（日志曾连打 8 次 `Blocked re-registration`）；现仅对 AI 队拦截，放行玩家在收件箱主动点击官方邀请邮件的「报名」按钮。
- **`EM.SellOnClauses`（[SellOnHooks.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.SellOnClauses/SellOnHooks.cs)、[SellOnStateStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.SellOnClauses/SellOnStateStore.cs)）**：
  - 将 `EmailView.SetupBody` 钩子改为强类型零反射，并在无谈判中二转条款（`!HasPendingOffers`）时 O(1) 立即短路；缓存槽位 `CareerId` 避免每次切邮件或定时检查重复调用 `SlotController.ReadSlotMeta()` 读盘。
- **构建状态**：`HullRealizationSupplement.dll` 与 `HullSellOnClauses.dll` 均已 `Release` 编译 `0` 警告 `0` 错误并同步至 `Release`（检测到游戏正在运行，待关闭游戏后同步至游戏目录）。

## 2026-12-06（第二轮深度性能审计与全套件底层热路径优化）

- **`EM.ClubAndTourneySuite`（[ClubAndTourneyPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）**：
  - **`ERSPlaces/ERSTable` 版本化缓存与无解散队 O(1) 短路**：修复此前每次查询 `DataTeams.ERSPlaces()` 都重新对 475 支队伍调用 `ERSTable()` 全量排序并跨 IL2CPP 重写字典的问题；无解散球队时 `0ms` 直接返回，有解散球队时仅在 `DataStandings.RecomputeAll` 或解散/恢复发生时重算一次。
  - **`AutoAlpha` 原版贴图直跳与枚举零分配**：原版内置 AssetBundle 贴图（`!tex.isReadable`）直接 `0ms` 跳过，仅对外部/工坊可读 PNG 执行纯色抠底，彻底消除首次打开球探/阵容/收件箱/赞助商时的 GPU `ReadPixels` 停顿；并将 `ImageLoaderType` 判断由字符串匹配改为纯整数比较。
- **`EM.HullRealizationSupplement`（[CareerVrsStateStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/CareerVrsStateStore.cs)、[MajorAndTorInvitationEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.HullRealizationSupplement/MajorAndTorInvitationEngine.cs)）**：
  - **解决 `vrs_state_*.json` 1.8 MB 无限膨胀与主线程刷盘卡顿**：新增加载期与运行期去重压缩（同赛区且同核心阵容原地更新时间戳而非每周重复追加 460 条，并自动裁剪超过 105 天的旧记录，体积立减 90%+）；缓存槽位路径消除本地存档每次 `EnsureLoaded` 重复触发的 `Directory.Exists` 与 `SlotController.ReadSlotMeta` 读盘；落盘改为紧凑 JSON + 后台单队列异步原子写入。
  - **区域 T2/T3 名额 O(1) 缓存**：按 `(赛事ID, 日期)` 缓存赛区合格队伍计数，消除 `IsTeamInviteEligible` 中每场赛事 `475 × 475` 的嵌套全表扫描。
- **`EM.MatchCenterAndLife`（[LifeStateStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/LifeStateStore.cs)、[TransferEventWatcher.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TransferEventWatcher.cs)、[GlobalUiOverhaulModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/GlobalUiOverhaulModule.cs)）**：
  - **`LifeStateStore` 零系统调用快路径与异步落盘**：缓存槽位 `CareerId` 与路径，消除每次访问 `LifeStateStore.Current` 时触发的 `SlotController.ReadSlotMeta`（本地无 `CloudId` 存档尤为明显）与 `Directory.Exists`；`Save()` 改为紧凑 UTF-8 内存序列化 + 后台线程异步原子写入。
  - **`TransferEventWatcher` 500 封收件箱与阵容轮询零 GC 化**：`ScanRecentEmails` 新增收件箱数量与最新邮件指针比对，未变化时 `0` 分配直接跳过（此前每 `2s` 遍历全部 500 封邮件的正文与标题）；`PollSquadAndBudget` 新增整数滚动哈希快检。
  - **窗口换肤合批提速**：将 `GlobalUiOverhaulModule` 单帧上限提升至 `256`（`2.8ms`），让新窗口在切页后 1–2 帧内完成换肤，避免连续 8–10 帧反复触发主 Canvas 整页重建。
- **全量构建与三方同步**：全部 7 个插件 `Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏目录与 `Release` 发布目录（备份 `20261206_221818`，7 个 DLL 三方 SHA-256 全部一致）。


## 2026-12-06（修复队内闭门会议 AI 备选回复选项错用队员视角的问题）

- **`EM.MatchCenterAndLife`（[TeamMeetingModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TeamMeetingModule.cs)）**：
  - 修复 `RequestPlayerQuestion` 的系统提示词：此前提示词开头固定为“你是CS2职业选手，必须完全以该球员本人身份说话”，且未在 `options` 说明中指明发言主体，导致 AI 把供玩家（俱乐部经理）点击的 4 条备选回复也写成了球员第一人称口吻。
  - 现改为“闭门一对一谈心会议对话编剧”双重角色设定，明确区分：`mood`/`question` 严格以球员第一人称向经理提问；`options` 4 条（坦诚/强硬/安抚/幽默）严格以**玩家（俱乐部经理/主教练）**第一人称当面回复球员，并附加禁止队员口吻反例约束与明确的 JSON 字段模板。
- **构建状态**：`EM.MatchCenterAndLife` `Release` 编译 `0` 警告 `0` 错误（SHA-256：`D5DDA81CFE7CFED885658C54D7CF48DCA03C70DE8DCC347464049AE59970B341`），已同步更新 `Release` 发布包（检测到游戏进程运行中，待关闭游戏后同步至游戏目录）。


## 2026-12-06（消除每次鼠标左键松开的全场景 `FindObjectsOfType<Canvas>()` 扫描并完成三方同步）

- **`EM.MatchCenterAndLife`（[NativeShellIntegration.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/NativeShellIntegration.cs)）**：
  - 将 `IsHighPriorityOverlayOpen()`（内部执行 `UnityEngine.Object.FindObjectsOfType<Canvas>()`）从“每次鼠标左键松开无条件执行”调整为**仅在坐标实际命中首页直播按钮或赛前/赛后采访按钮矩形时才执行**，在完全保留 F9/F10/GodPanel 防穿透保护的同时消除其余所有界面点击（含切页、阵容、收件箱等）的冗余全场景扫描。
- **构建与三方同步**：`HullMatchCenterAndLife.dll`（包含本轮点击路径优化与上一轮闭门会议 AI 视角提示词修复）`Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏插件目录及 `Release` 发布包，三方 SHA-256 一致（`61E6EFE4D948E771DEF52F744BD033FEF6EAC5A1D5C0F6C1D3F370649175E0A3`）。


## 2026-12-06（AI 选手档案接入真实伤病/休养/心理状态，全面消除“机器人念面板数值”话术）

- **`EM.MatchCenterAndLife`（[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[TeamMeetingModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TeamMeetingModule.cs)、[PressConferenceModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/PressConferenceModule.cs)）**：
  - **补全真实身体与心理状态上下文**：`FormatPlayerFactLine` 接入原版 `DataUser.PhysicalStatus`（`Injured` 受伤休养 / `Sick` 生病休养 / `Vacation` 休假 / `OnEvent` 外部活动，含预计剩余恢复天数与医生治疗状态）与 `DataUser.MentalStatus`（10 档心理状态中文映射）；当球员因伤病/休假/外部活动而处于替补席时，明确标为 `暂列替补席(因受伤休养无法出战)` 等原因，杜绝 AI 球员无视自身伤病抱怨“被无故雪藏”或要求带伤强行出战。
  - **去机器人化自然语言改造**：将 `FormatPlayerFactLine` 中的抽象游戏数值（`评分 16.5 / Form 97 / PR / 士气 / 体能`）与 `BuildOpponentBrief` 中的对手评分括号替换为人类自然定性档位（如 `一线明星核心级 / 近期手感火热 / 士气高涨 / 体能充沛`），仅保留真实世界会谈及的数字（年龄、薪资、身价、合同到期、比分、VRS 排名、休养天数），并在闭门会议、新闻发布会与全局 AI 生态提示词中同步加入“严禁口播游戏内部量化数值”与“伤病休养事实铁律”。
- **构建与三方同步**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏插件目录及 `Release` 发布包，三方 SHA-256 一致（`13B38F3D4A288179670331D50FBE55A24A6E3F06F6758F6174831933BAA6074E`）。


## 2026-12-06（AI 上下文与发布会全面接入单图小分与 BO1/BO3/BO5 局势权重评估）

- **`EM.MatchCenterAndLife`（[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[PressConferenceModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/PressConferenceModule.cs)）**：
  - **新增 `MatchRoundAnalysis` / `AnalyzeMatchRounds`（读取 `MapStats` / `MapStatsStorage` 单图小分）**：
    - **BO1（100% 权重看单图小分）**：严格区分 `13:0`（剃光头零封血洗）、`13:1–13:4`（单边碾压大胜）、`13:5–13:8`（稳健掌控）、`13:9–13:11`（胶着苦战险胜）与加时（`16:12/16:14+`，加时鏖战），彻底修复此前 BO1 `1:0` 无论小分多少都被误判为“零封横扫”的问题。
    - **BO3 / BO5 零封大比分（`2:0` / `3:0`）**：兼顾大比分与各图分差（如两图皆为 `13:11`/加时则定性为“大比分虽为 2:0，但图图鏖战极度胶着，绝非轻松碾压”；含 `13:0` 配胶着图则点出“冷热不均”；均分差 `>= 7` 回合才定性为全程碾压横扫）。
    - **BO3 / BO5 丢图/打满（`2:1` / `3:1` / `3:2`）**：综合系列赛胜负、决胜图分差/加时权重、单图惨败反弹与总回合净胜差给出客观局势定性。
  - **全链路接入**：将单图小分与局势定性注入 `BuildLiveClubContextSnapshot`（最近正赛 + 近 6 场正赛记录 + 历史交手）、`PressConferenceModule.DescribeTargetMatch`（发布会顶部实况栏 + AI 记者/媒体裁决场景）、`MatchPressContext`（修复本地题库 `IsSweep` / `IsSweptLoss` / `IsCloseWin` 与提问措辞），并在全局与发布会系统提示词补充大小比分与赛制权重铁律。
- **构建状态**：`EM.MatchCenterAndLife` `Release` 编译 `0` 警告 `0` 错误（SHA-256：`396832E884EE5234C65E1350C766530CB13E2AD3A9A062292D32D663223D6706`），已同步更新 `Release` 发布包（检测到游戏运行中，待关闭游戏后同步至游戏目录）。


## 2026-12-06（补全 `CountriesDatabase` 中缺失的澳门/台湾国籍条目与中文词条）

- **`EM.ClubAndTourneySuite`（[RegionalFlagOverrideModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/RegionalFlagOverrideModule.cs)）**：
  - 修复此前 `EnsureVanillaDatabasesPatched()` 只覆盖 `CountriesDatabase.Instance.Countries` 中已存在的条目（原版仅内置了 `Hong Kong`，导致侦察筛选国籍下拉框只有香港而没有澳门和台湾）：现自动从 `db._blacklist` 移除港澳台（若被原版隐藏），并为缺失的 `Macau` / `Taiwan`（及 `Hong Kong`）补充创建带对应区旗/奥委会会旗的 `CountryData` 写入 `CountriesDatabase.Instance.Countries`。
- **`EM.ZhAndVrsPatch`（[ZhAndVrsPlugin.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)）**：
  - 在中文语言包 `Countries` StringTable 注入阶段，若缺失则自动补充 `Hong Kong -> 香港`、`Macau / Macao -> 澳门`、`Taiwan -> 台湾`、`Chinese Taipei -> 中华台北`，确保侦察国籍下拉框显示规范中文而非英文键名。
- **构建状态**：`EM.ClubAndTourneySuite.dll`（`7C346DE55F154758...`）与 `EM.ZhAndVrsPatch.dll`（`B4352F56DD343297...`）均已 `Release` 编译 `0` 警告 `0` 错误并同步至 `Release`（检测到游戏运行中，待关闭游戏后同步至游戏目录）。


## 2026-12-06（新增真实中国台湾与澳门自由球员并完成全量三方同步）

- **`EM.ClubAndTourneySuite`（[CustomPlayersAndBioSyncModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs)）**：
  - 新增 `EnsureTaiwanAndMacauPlayersInjected()`（支持老存档读取后自动补注入），按原版 1–20 能力体系横向校准并注入两位真实背景自由球员：
    - **中国台湾（`Taiwan`）**：**Marek**（黄子齐，1993-08-22，Rifler / IGL，曾效力 TYLOO / Invictus Gaming / Wings Up / FengDa Gaming；定位亚洲 T2 资深指挥型步枪手，综合评分约 `11.8`，潜力 `0.62`，PR `28`）；若原版或工坊库已存在 `Marek`，则自动改注 **CrazyFace**（张圣仑，1996-11-12，GEX 狙击手，综合评分约 `10.6`，潜力 `0.60`，PR `20`）避免重名。
    - **中国澳门（`Macau`）**：**riMZI**（李志达，1998-06-15，Rifler，Macau Legend / WESG 港澳区代表选手；定位港澳地区 T3 职业步枪手，综合评分约 `9.4`，潜力 `0.58`，PR `12`）。
  - 优化 `OnImageLoaderInitPostfix`：自定义选手若本地无专用 PNG 头像时不再提前短路，允许自动走 `WorkshopFallback` 按昵称匹配工坊头像包。
- **构建与三方同步**：`EM.ClubAndTourneySuite.dll`（`5444638915C0E776...`）、`EM.ZhAndVrsPatch.dll`（`B4352F56DD343297...`）、`HullMatchCenterAndLife.dll`（`396832E884EE5234...`，含上一轮小分/BO3权重更新）均已完成工作区 / 游戏插件目录 / `Release` 三方同步与 SHA-256 一致性校验。


## 2026-12-06（更正 Marek 中文名「黄梓旂」、扩充台湾/澳门真实选手至 8 人并生成透明通道头像）

- **`EM.ClubAndTourneySuite`（[CustomPlayersAndBioSyncModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.ClubAndTourneySuite/CustomPlayersAndBioSyncModule.cs)）**：
  - 更正 `Marek` 中文名为 **黄梓旂**（含老存档简介自动修正 `黄子齐` → `黄梓旂`）。
  - 扩充中国台湾与澳门自由球员至 **8 位真实选手**（老存档自动补注、带防重名校验）：
    - **中国台湾（4 人）**：**Marek**（黄梓旂，1993-08-22，Rifler/IGL，~11.8）、**FlykingJVE**（卓子翔，2002-11-18，Rifler/IGL，~10.5，潜力 0.68）、**Crazyface**（张圣仑，1999-11-26，AWPer，~10.6）、**Cedrik**（陈子岸，1989-07-29，Rifler/IGL，~10.0）。
    - **中国澳门（4 人）**：**hyper**（洪俊华，HLTV #18184，Macau Legend，AWPer，~9.8）、**riMZI**（李志达，Macau Legend，Rifler，~9.4）、**ad9N**（何文谦，Macau Legend，Rifler，~9.1）、**Ak1noame**（澳门首位 CS2 线下赛选手，Vulpini Gaming，2004-05-14，Rifler，~8.8，潜力 0.66）。
  - 头像透明通道（`CustomAssets\Players\`）：已生成 `custom_player_tw_marek.png`（512×512 RGBA 透明抠图，源自工坊 `Staffs\Marek.png`）与 `custom_player_tw_crazyface.png`（512×512 RGBA 羽化透明半身像，源自 eXTREMESLAND 2018 存档实拍）；其余选手均已开启 `PhotoKey = id`，放入对应 PNG 即自动生效。
- **构建状态**：`EM.ClubAndTourneySuite.dll` `Release` 编译 `0` 警告 `0` 错误，已同步至 `Release` 包（检测到游戏运行中，待关闭游戏后同步至游戏目录）。


## 2026-12-06（新增 AI 自动判定「媒体收证/记者禁入与谨慎氛围」真实后果 + 青训队/青年队上下调动监听与上下文）

- **`EM.MatchCenterAndLife`（[LifeStateStore.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/LifeStateStore.cs)、[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[PressConferenceModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/PressConferenceModule.cs)、[TransferEventWatcher.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TransferEventWatcher.cs)）**：
  - **AI 自动判定记者禁令与采访氛围持久化**：
    - `AiConsequences` 新增 `ban_reporter / banned_reporter_name / ban_reason / media_climate_shift`，由 AI 根据发布会对话自动判定经理是否明确要求收证/驱逐/拉黑记者（正常回怼不会误触发），并持久化至存档侧边 JSON（`BannedReporters` 持续 6 场发布会、`MediaClimate` `cautious / hostile` 持续 4 场并按场次自动衰减）。
    - 后续发布会中，本地槽位会自动把被禁记者替换为同媒体替补记者（如 `Lucas · HLTV（替补记者）` / `阿哲 · 完美电竞（替补记者）` / `Sam · 外媒特派（替补记者）`），AI 数据记者上下文也会强制要求更换新记者名并按当前【谨慎斟酌】氛围更注意措辞分寸。
  - **青训队（青年队）实况上下文与建队/提拔/下放事件监听**：
    - 新增 `FindUserAcademyTeam()`（基于原版 `DataTeam.IsAcademy && OriginTeamId == myId`），在 `BuildLiveClubContextSnapshot` 中注入青训队现役名单或“暂未组建”状态。
    - `TransferEventWatcher.PollSquadAndBudget()` 在保持零 GC 滚动哈希快检的前提下，精准识别**新建青训队**、**一线队下放青年队**（不再误记为“离队/转出”）与**青年队提拔上一线队**（不再误记为“引援/入队”），自动写入日志并推送给赛前/赛后发布会作为优先提问素材。
- **构建与三方同步**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏插件目录及 `Release` 发布包，三方 SHA-256 一致（`901604A33EB38D26...`）。


## 2026-12-07（闭门会议加入青训队队员 + 独立「青训流动特别发布会」入口）

- **`EM.MatchCenterAndLife`（[ProLifeHubPanel.TeamMeetingTab.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/ProLifeHubPanel.TeamMeetingTab.cs)、[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[TeamMeetingModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TeamMeetingModule.cs)、[TransferEventWatcher.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/TransferEventWatcher.cs)、[SpecialPressModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/SpecialPressModule.cs)、[ProLifeHubPanel.AiAndPressTabs.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)）**：
  - **闭门会议支持青训队成员**：左侧球员列表在存在青训队时自动追加 `— 青训队 · {队名} —` 分组并展示所有青训队员（`[青训] 昵称 · 评分 · Form`）；`FormatPlayerFactLine` 同步识别青训归属（标注为 `青训队主力` / `青训队替补`），AI 球员将以青训队员真实身份围绕争取提拔、刚被下放的心态或梯队成长规划展开一对一谈心。
  - **独立「召开青训流动发布会」入口**：`TransferEventWatcher` 新增 `_recentAcademyEvents` 记录建队/下放/提拔动态；`SpecialPressModule` 新增 `BeginAcademyMovement()` 专门围绕青训建队、下放锻炼、提拔上一线队与梯队建设召开多轮特别发布会；`[新闻厅]` 顶栏在拥有青训队或近期青训变动时自动提供 `召开青训流动发布会` 按钮（若同时有待处理转会报价则并排显示 `转会发布会` 与 `青训发布会`）。
- **构建与三方同步**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏插件目录及 `Release` 发布包，三方 SHA-256 一致（`C6E80E38B30EE4C5...`）。


## 2026-12-07（AI 上下文接入青训队实时 VRS 排名与近期战绩 + 青训队赛后发布会 + 无青训队完全隐藏入口）

- **`EM.MatchCenterAndLife`（[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[SpecialPressModule.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/SpecialPressModule.cs)、[ProLifeHubPanel.AiAndPressTabs.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/ProLifeHubPanel.AiAndPressTabs.cs)）**：
  - **青训队实时 VRS 排名与战绩注入**：`BuildLiveClubContextSnapshot` 与 `SpecialPressModule.BeginAcademyMovement` 自动注入青训队真实 VRS 世界排名、积分及近 7 天最近完赛正赛（含单图小分、局势定性与 MVP），杜绝 AI 质疑青训队“世界第一”等真实排名。
  - **新增「青训赛后发布会」**：新增 `AiEcosystemEngine.FindLastFinishedTeamMatch(teamId, maxDaysAgo)` 与 `SpecialPressModule.BeginAcademyPostMatch(acadTeam, acadMatch)`，支持专门就青训队刚打完的正式比赛召开多轮 AI 赛后特别发布会。
  - **无青训队零占位**：将青训发布栏严格限定为**仅在本档实际已组建青训队（`FindUserAcademyTeam() != null`）时才渲染**（`青训赛后发布会` 亦仅在青训队近 7 天有完赛正赛时显示）；未创建青训队的存档完全不显示任何青训按钮、不占用一像素空间。
- **构建与三方同步**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误，已同步至工作区、游戏插件目录及 `Release` 发布包，三方 SHA-256 一致（`67F064E4FEED0F25...`）。


## 2026-12-07（AI 上下文按需注入全队/青训所有冠军荣誉、选手年度 TOP 与近期赛事 MVP）

- **`EM.MatchCenterAndLife`（[AiEcosystemEngine.cs](file:///c:/AI%20A/EM2026-ModSuite/src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)）**：
  - 新增 `FormatTeamChampionships(teamId)`（直读原版 `TrophyRoomData.Collect` 全部 `Place == 1` 奖杯，按时间倒序汇总年份、赛事名与级别），在 `BuildLiveClubContextSnapshot` 中分别按需注入**一线队全部历史冠军**与**青训队全部历史冠军**（无冠军时不占任何字符）。
  - 新增 `FormatPlayerHonours(player, fullForFocus)`（直读原版 `PlayerHonoursBuilder.Build(player.Id)`），精准提取选手全部**年度 TOP**（`PlayerHonourKind.TopOfYear`，如 `2026年度TOP1`）、**近期赛事 MVP**（近两年内最多 3–5 项 `TournamentMvp`）及焦点选手的 **Major 冠军**，按需附着在一线队/青训队名单行与闭门会议/直播焦点选手行上（无荣誉选手零 Token 占用）。
- **构建状态**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误（SHA-256：`66283318B0EDCDF6...`），已同步更新 `Release` 发布包（检测到游戏运行中，待关闭游戏后同步至游戏目录）。

### 补充优化（2026-12-07 — 全员 Major/荣誉上下文补齐与资深记者反业余考据铁律）

- **全员 Major 与近期冠军荣誉注入**（[AiEcosystemEngine.cs](src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)）：
  - 移除 `FormatPlayerHonours` 中 `PlayerHonourKind.MajorTitle` 的 `fullForFocus` 限制，一线队与青训队所有选手的实况档案均会直接携带其 **Major 冠军（具体年份与赛事名）**、**年度 TOP**、**近 2 年赛事 MVP（及生涯总 MVP 次数）** 与 **近期赛事冠军**，确保 AI 记者无需猜测即可准确掌握选手完整荣誉履历。
- **资深专业记者素养铁律（反业余考据）**（[AiEcosystemEngine.cs](src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)、[SpecialPressModule.cs](src/EM.MatchCenterAndLife/SpecialPressModule.cs)、[PressConferenceModule.cs](src/EM.MatchCenterAndLife/PressConferenceModule.cs)）：
  - 在发布会全局系统提示词、赛前/赛后 AI 记者提问与特别发布会提问/裁决提示词中统一加入专业素养约束：严禁在简报未穷尽某项历史年份细节时像业余记者一样反问“是哪一届 Major / 哪个榜单”或杜撰“社区开始考据真伪”来挑刺，改为得体承接背景并将报道与追问聚焦于战术适配、当前状态、位置竞争与梯队规划。
- **编译与三端同步**：`EM.MatchCenterAndLife` `Release` 编译 `0` 警告 `0` 错误，已同步更新 `Release\` 与游戏插件目录，三端 SHA-256 一致（`81472A1FC964D267...`）。

### 补充修复（2026-12-07 — 修复奖杯陈列室 3D 墙面与侧栏未匹配对应年份 Major 图标）

- **奖杯陈列室按年份精准加载 Major 图标**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - 查明奖杯陈列室右侧详情直接调用 `ImageLoader.InitTournamentByLogoKey(entry.LogoKey)`，而 3D 墙面徽标直接调用 `TrophyRoomStage.TournamentLogo(entry.LogoKey)`，此前均绕过了按 `DataTournament.Id` 解析年份图标的钩子，导致 2030 年科隆 Major 仍显示原版 `COLOGNE MAJOR 2026`。
  - 新增 `TrophyRoomData.Collect` Postfix（对 `Featured` / `Minor` 全部奖杯条目按城市与完赛年份重写 `entry.LogoKey` 为 `major_<city>_<year>`，超出 2020–2036 自动回退无年份 `major_<city>`）及 `TrophyRoomStage.TournamentLogo` Prefix（直接向 3D 墙面返回自定义年份/兜底 Sprite）。
- **编译与三端同步**：`EM.ClubAndTourneySuite` `Release` 编译 `0` 警告 `0` 错误，已同步更新 `Release\` 与游戏插件目录，三端 SHA-256 一致（`22F1254F748AAC43...`）。

### 补充更新（2026-12-07 — T1/T2 赛事图标 2020–2036 年份细化制作与全级别通用年份自动匹配）

- **26 组含内置年份的 T1/T2 赛事图标全量精细化重制**（[generate_yearly_t1t2_logos.py](tools/generate_yearly_t1t2_logos.py)、`assets/tournaments_png/`）：
  - 排查全部 T1/T2 赛事图标，对 **26 组**原图带固定年份的赛事生成 **2020–2036 逐年独立版（17 张）+ 无年份兜底版（1 张）**，共 **468 张** 512×512 RGBA 透明 PNG，涵盖：`IEM Cologne`（移除误标 `MAJOR`）、`Intel Extreme Masters Cologne`、`IEM Dallas`、`BLAST Open Lisbon/Rotterdam/Fall`、`BLAST Rivals/Fall`、`PGL Cluj-Napoca`、`PGL Bucharest`、`PGL Astana`、`PGL Belgrade`、`CS Asia Championships`、`Thunderpick World Championship`、`ELEAGUE Premier`、`Journey Spring`、`Elisa Masters Espoo`、`YaLLa Compass`、`Skyesports Championship`、`IESF World Esports Championship`、`iBUYPOWER Masters`、`Toyota Master Bangkok`、`WCA`、`WePlay Academy League`、`Malta Vibes`、`MESA Pro Series`，全部完成可视化预览抽检与边缘精修。
- **全级别赛事通用年份自动匹配**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)、[t1_pool.json](config/t1_pool.json)）：
  - 将原先仅限 `Major` 的年份匹配逻辑泛化为通用 `StripTrailingYearSuffix` + `ResolveYearlyCustomKey`，同时覆盖赛事总览/首页/赛程（`ResolveBestLogoKeyForTournament`）、奖杯陈列室 3D 墙面与侧栏（`ResolveBestLogoKeyForTrophyEntry`）以及年度轮换分配（`ApplyPlanToTournamentList`）；新增 `_missingTourneyLogos` 负缓存避免无年份变体图标重复扫盘；修正 `t1_iem_cologne` 的 `LogoKey` 为 `IEM Cologne`（并自动兼容旧存档内非 Major 却沿用 `IEM Cologne Major` 的条目）。
- **编译与三端同步**：`EM.ClubAndTourneySuite` `Release` 编译 `0` 警告 `0` 错误，已将全部 955 张赛事 PNG、`t1_pool.json` 与 `EM.ClubAndTourneySuite.dll` 同步至 `CustomAssets\Tournaments\`、`Release\` 整合包与游戏插件目录，三端 DLL SHA-256 一致（`7666AE73ABD85B72...`）。

### 补充更新（2026-12-07 — 补全 2013–2019 历史全部 12 届真实 Major 当年官方图标）

- **全历史 25 届 CS:GO / CS2 Major 当年真实图标全覆盖**（`assets/tournaments_png/`）：
  - 补齐 2013–2019 历史举办过的 12 届真实 Major 当年官方图标（512×512 RGBA 透明 PNG）：`major_jonkoping_2013`（DreamHack Winter 2013）、`major_jonkoping_2014`（DreamHack Winter 2014）、`major_katowice_2014`（EMS One Katowice 2014）、`major_katowice_2015`（ESL One Katowice 2015）、`major_katowice_2019`（IEM Katowice Major 2019）、`major_cologne_2014`（ESL One Cologne 2014）、`major_cologne_2015`（ESL One Cologne 2015）、`major_cologne_2016`（ESL One Cologne 2016）、`major_columbus_2016`（MLG Columbus 2016）、`major_atlanta_2017`（ELEAGUE Atlanta 2017）、`major_krakow_2017`（PGL Kraków 2017）、`major_boston_2018`（ELEAGUE Boston 2018）。
  - 连同已有 `cluj-napoca_2015` / `london_2018` / `berlin_2019` 与 2021–2026 全部 10 届 Major，历史上真实举办过的年份一律精确展示当年真实官方图标，其余年份自动使用 2020–2036 通用改年份图标或无年份兜底图标。
  - 已同步至 `CustomAssets\Tournaments\` 与 `Release\` 整合包目录。

### 补充修复（2026-12-07 — 重制 `PGL Bucharest` 与 `PGL Belgrade` 叠排年份角标，还原原版边框、字色与右下折角）

- 修复 [generate_yearly_t1t2_logos.py](tools/generate_yearly_t1t2_logos.py) 中 `PGL Bucharest` 与 `PGL Belgrade` 叠排年份角标发灰、外框与右下折角被裁切的问题：
  - 改为仅重填角标内部底色（布加勒斯特深炭灰 `#231F20` + 亮冰白字 `#D8ECEC` + 橙色外框；贝尔格莱德金米色底 `#D8B06B` + 正红字 `#D81E2B`），保留 `2025` 原图不动；
  - 直接复用原版上排 `2` 与 `0` 字形，其余数字加粗匹配原版笔画粗细与高度，并在最上层无损叠回原版右下角折页三角形。
  - 已同步全部 36 张更新 PNG 至 `CustomAssets\Tournaments\` 与 `Release\` 整合包目录。

### 补充更新（2026-12-09 — 720 家赞助商高清 Logo 替换、国家归属修正与水月雨 MOONDROP 换位）

- **30 张高清透明 `512×512` PNG 替换**（`assets/sponsors_png/`）：
  - 12 家公益赞助商升级高清矢量/去水印版：`Child's Play`、`Habitat for Humanity`、`Make-A-Wish`、`Doctors Without Borders`、`One Foundation`、`Special Olympics`、`St. Jude`、`The Nature Conservancy`、`WHO`、`WWF`、`Gamers Outreach`、`Project Hope（CYDF 去百度水印反白版）`。
  - 修复 5 家配错品牌图的 D 级赞助商：`ASTRO Gaming`、`Fellow`、`Midnite`、`Rivalry`、`PDP`。
  - 升级 12 家模糊/App 图标商业赞助商：`西风 ZEPHYR（薄荷绿原标）`、`中国邮政`、`itch.io`、`ROCCAT`、`Rosetta Stone`、`LeoVegas`、`Codecademy`、`T-Mobile`、`Mad Catz`、`Refrag`、`Tangem`、`Todoist`。
- **原版槽位换新与简介修正**：
  - 将原版 `Sportsbat → Sportsbet`（`v_210`）替换为 **水月雨 `MOONDROP`**（`China`，`C` 级，`外设装备`，官网 `https://moondroplab.com/`，同步写入 `sponsors_realnames.json`、`sponsors_countries.json`、`sponsors_tier_overrides.json`、`sponsor_briefs.json` 与 `210.png`）。
  - 更新 `custom_sponsor_zephyr`（西风 `ZEPHYR`）官网为 `https://www.zephyrsz.com/` 及客观评价简介；补充 `MPChat` 美国主体 + 新加坡 Uqpay 发卡说明。
- **全库国家归属修正（31 处）**：
  - 修正 15 家硬错误归属：`Nova AI → Turkey`、`LumiTok / LC IMI → United Kingdom`、`CMLink / Tevau / YPT / DPT → Hong Kong`、`MPChat → United States`、`HuitongCard → Singapore`、`Roobet / Duelbits / Thunderpick / Pinnacle → Curacao`、`Vave → Costa Rica`、`Kaiyun Sports → Philippines`。
  - 统一 `Etihad Airways → UAE`，对齐 `Holafly → Ireland`、`DataCamp → United States`、`Todoist → Portugal`、`eSTK.me → Hong Kong`，并将原版 11 家台湾硬件品牌统一为 `Taiwan` 与 `mod` 组口径保持一致。

### 补充更新（2026-12-09 — 替换水月雨 MOONDROP 为联名款手写清晰白字标）

- 将 `assets/sponsors_png/210.png`（水月雨 `MOONDROP`）替换为从联名素材右侧裁剪精修的纯白手写体 **`Moondrop 水月雨`** 透明 `512×512` PNG，彻底消除原版细小 `Technology Co.,Ltd.` 发虚问题。

### 2026-12-09（第六批 D 级补遗 Logo 与工商/归属地更新）
- **高清 Logo 替换（8 张 `512×512` 透明 PNG）**：更新 `assets/sponsors_png/` 下的 `custom_ecotalk.png`（亮绿官方矢量字标）、`custom_feiyu_chat.png`（`feiyuchat.io` 白底官标）、`custom_sponsor_merlin_ai.png`（矢量吉祥物标）、`custom_honestmobile.png`（白色官方矢量字标）、`custom_rwgmobile.png`（官方透明矢量横标）、`custom_talkhomemobile.png`（官方深底 5G 矢量标）、`custom_yourcoopmobile.png`（官方纯白堆叠标）、`custom_superdrugmobile.png`（Wikimedia 官方矢量标）。
- **国家归属与图鉴备注更新（`config/custom_sponsors.json`）**：
  - `Feiyu Chat`（`custom_feiyu_chat`）国家归属按官网宣称由 `China` 修正为 `Malaysia`。
  - 为 `众拾 ZSPEEO`、`卡诺基`、`捷硕` 追加工商注册主体与无独立官网说明至 `AtlasNote`。

### 2026-12-09（补全卡诺基与捷硕精确工商/商标登记号）
- `config/custom_sponsors.json`：
  - **卡诺基**（`custom_sponsor_kanoe`）：更新 `AtlasNote`，补充历史香港运营主体深港永恆科技（香港）有限公司（`HK-BRN/UBI: 35545043`，原 `CRN: 0964674`）及大陆全资子公司世通亿利科技（深圳）有限公司（统一社会信用代码 `91440300785277228H`）。
  - **捷硕**（`custom_sponsor_jieshuo`）：更新 `AtlasNote`，补充工商主体深圳市捷硕电子商务有限公司（统一社会信用代码 `91440300052772993H`）、中国商标注册号第 9 类 `69626193` / 第 35 类 `69860047` 及英国 UKIPO 商标号 `UK00003743816`。

### 2026-12-09（移除 Mod 配置中的工商/商标打破第四面墙备注）
- `config/custom_sponsors.json`：还原 `众拾 ZSPEEO`、`卡诺基`、`捷硕` 的原有 `AtlasNote`，移除工商登记号与商标号等仅适用于网页图鉴的现实核验备注（仅保留 8 张高清 Logo 与 `Feiyu Chat` → `Malaysia` 归属地修正）。

### 2026-12-09（修复 24 处赞助商主营业务截断文案）
- `config/sponsor_briefs.json`：修复因历史括号正则与硬截断导致的 24 处主营业务摘要残缺（含 `HTX`、`Drimsim`、`Thermalright`、`Honest Mobile`、`Leaseweb`、`CMLink`、`Proton`、`EA`、`Activision`、`Blizzard`、`Perfect World Arena`、`Axe`、`Asda Mobile`、`Jimmy AI`、`Superdrug Mobile`、`Finalmouse`、`PDP`、`BT`、`GLS`、`Telefónica`、`giffgaff`、`Lebara`、`Amazon`、`Canal+`）。

### 补充更新（2026-12-09 — 适配 12-09 游戏本体更新、BepInEx 控制台/日志时间戳与 F9 导出完整时间戳）

- **2026-12-09 游戏本体更新兼容性全量校验**：
  - 基于游戏重建后的新版 `BepInEx\interop\EsportsManager.dll`（`15,136,768 B`）与 `LogOutput.log` 检查，全部 7 个插件运行期 0 报错、Harmony Hook 全部正常加载，Release 全量重编均为 **0 警告 / 0 错误**。
- **BepInEx 控制台与 `LogOutput.log` 自动附加本地时间戳**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - 新增 `LogTimestampModule` 与配置项 `[Logging] EnableLogTimestamps = true`，安全挂钩 `BepInEx.Logging.LogEventArgs.ToString` / `ToStringLine`（含防重复前缀守卫），自动在每行控制台与磁盘日志前附加 `[yyyy-MM-dd HH:mm:ss] ` 本地时间戳。
- **F9 导出数据补全完整时间戳**（[HistoryExportModule.cs](src/EM.ClubAndTourneySuite/HistoryExportModule.cs)、[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）：
  - 历史战绩导出文件名升级为 `EM2026_History_<Club>_<GameDate>_exp<yyyyMMdd_HHmmss>.txt`，并在 `meta` 记录中新增 `exported_local`（带时区的本地时间）与 `exported_unix`（Unix 秒级时间戳），保留原有 `exported_utc` 兼容 TimelineAnalyzer。
  - 未汉化 UI 文本清单同步额外落盘带时间戳副本 `untranslated_ui_<yyyyMMdd_HHmmss>.json`（同时更新 `untranslated_ui.json`）。
- **全量同步**：已将本日仓库更新的 5 份赞助商配置 JSON、全部 722 张赞助商 PNG 图标以及新版 `EM.ClubAndTourneySuite.dll`（三端 SHA-256：`B9157F237A1722E7...`）同步至游戏目录、`CustomAssets\Sponsors\` 与 `Release\` 整合包目录。

### 补充优化（2026-12-10 — 启动阶段分帧延后挂载，大幅缩短游戏进画面黑屏等待）

- **拆解启动期 IL2CPP Harmony Hook 阻塞**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)、[SponsorRealismModule.cs](src/EM.ClubAndTourneySuite/SponsorRealismModule.cs)、[MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)）：
  - 将 `SponsorRealismModule` 拆分为 `InitializeCore`（核心数据库/引擎 Hook）与 `InitializeUi`（赞助商筛选/买断/球衣编辑 UI Hook），避免单次阻塞 11 秒。
  - `EM.ClubAndTourneySuite` 与 `EM.MatchCenterAndLife` 在 `Plugin.Load()` 阶段仅保留极轻量的开屏前必装模块（日志时间戳、开屏致谢、GodPanel 桥接、破产、自动去背、点击路由），其余 9 组生涯/UI 模块改为在游戏窗口打开后的 Intro/主菜单阶段按 `0.20s–0.25s` 分帧平滑挂载。
  - 增加 `SceneManager.sceneLoaded` 与生涯场景双重硬兜底：一旦进入生涯/比赛场景或载入存档，立刻同步 `Flush` 完所有尚未挂载的模块，保证 100% 零漏挂。
- **编译与三端同步**：两插件 `Release` 编译均为 `0` 警告 `0` 错误，已同步至 `Release\` 与游戏插件目录，三端 SHA-256 一致（`EM.ClubAndTourneySuite.dll`: `6157FFD921381B2C...`，`HullMatchCenterAndLife.dll`: `DF230AA134119C7E...`）。

### 补充修复（2026-12-10 — 重制 `PGL Astana` 渐变圆角 `'XX` 年份角标）

- 修复 [generate_yearly_t1t2_logos.py](tools/generate_yearly_t1t2_logos.py) 中 `PGL Astana` 年份角标偏移且底色变平的问题：
  - 按 4× 放大精确校准圆角徽章坐标（`x=436..488, y=279..330`），用双线性插值完整还原原版左下亮黄到右上薄荷青的斜向渐变与圆角遮罩；
  - 保留 `2026` 原图不动，其余 2020–2036 年份使用匹配原版倾斜角度的细长斜体镂空 `'XX`，无年份兜底干净移除角标；已同步全部 18 张 PNG 至 `CustomAssets\Tournaments\` 与 `Release\` 整合包目录。

### 补充修复（2026-12-10 — 3D 实时比赛局内自动屏蔽 F4/F7/F8/F9/F10 面板热键，消除与手控 F1–F10 选人冲突）

- 为全部 5 个生涯面板/工具插件增加 `IsInMatchSimulation()` 零帧开销守卫（仅在按下对应热键时检测 `SimulationMod` 与比赛场景），在 3D 实时比赛局内完全屏蔽热键触发，彻底消除与 `EM2026 Player Control` 的 `F1–F10` 选人键冲突：
  - `EM.HullRealizationSupplement`（`F10` VRS 仪表盘，[VrsSupplementUi.cs](src/EM.HullRealizationSupplement/VrsSupplementUi.cs)）
  - `EM.ClubAndTourneySuite`（`F9` 综合控制面板，[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)）
  - `EM.SimFixKit`（`F7`/`F8` 快照与回档，[SaveSnapshotModule.cs](src/EM.SimFixKit/SaveSnapshotModule.cs)）
  - `EM.SellOnClauses`（`F4` 二转条款面板，[SellOnClausesPlugin.cs](src/EM.SellOnClauses/SellOnClausesPlugin.cs)）
  - `EM.MatchCenterAndLife`（`F7` CSTV 生态中心，[MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)）
- 全部 5 个插件 `Release` 编译均为 `0` 警告 `0` 错误，已更新全部 `Release\` 目录（因 `EsportsManager.exe` 运行中，待关闭游戏后同步至游戏目录）。

### 补充更新（2026-12-10 — 新增 3D 局内回合末卡死自动看门狗与手动脱困热键，并同步全部 5 个插件）

- **零 Hook 回合末卡死看门狗**（[RoundEndWatchdogModule.cs](src/EM.SimFixKit/RoundEndWatchdogModule.cs)、[SimFixKitPlugin.cs](src/EM.SimFixKit/SimFixKitPlugin.cs)、[SaveSnapshotModule.cs](src/EM.SimFixKit/SaveSnapshotModule.cs)）：
  - 在 `EM.SimFixKit` 新增 `RoundEndWatchdogModule`（配置 `[MatchWatchdog] EnableRoundEndWatchdog = true`），不挂任何 `SimulationMod` / `SimManager` Hook，每 `0.5s` 轻量巡检 3D 比赛状态：
    - 当 `mgr.IsRoundFinished == true` 且玩家未打开 Esc 暂停菜单、下回合战术页与赛后统计页时开始计时；
    - 持续超过 **7 秒**自动执行温和脱困（恢复 `Time.timeScale = 1f`、清理卡住的 `CancelFastForwardToEndRoundFinished()`）；
    - 持续超过 **11.5 秒**仍未切换时自动重置 `sim.startingNewRoundCo = false` 并调用 `sim.NextRound(0.1f)` 强制推进至下一回合；
    - 额外提供手动脱困快捷键 **`Ctrl + PageDown`** 随时立即触发。
- **全量同步验证**：`EM.SimFixKit` `Release` 编译 `0` 警告 `0` 错误；已将本轮及上轮热键屏蔽涉及的全部 **5 个插件 DLL**（`EM.SimFixKit`、`HullRealizationSupplement`、`EM.ClubAndTourneySuite`、`HullSellOnClauses`、`HullMatchCenterAndLife`）同步至 `Release\` 与游戏插件目录，三端 SHA-256 全部一致。


### 补充优化（2026-12-10 — 3D 实时比赛局内全套件帧率与卡顿深度优化）

- **消除 `Player.log` 高频同步日志刷盘风暴**（[RoundEndWatchdogModule.cs](src/EM.SimFixKit/RoundEndWatchdogModule.cs)）：
  - 诊断发现 `SimulationMod.IsMapFinished()` 每次调用都会触发 `UnityEngine.Debug.Log("Current score X:Y")`（附带完整堆栈采集与同步刷盘，单局累计 3,562 次）；现将 `IsMapFinished()` 严格后移至 `mgr.IsRoundFinished == true` 且疑似卡死超过 5 秒后才检测，正常对战期间 0 次调用，并按场景句柄缓存非比赛场景跳过逻辑。
- **`EM.SimFixKit` 局内零开销化**（[SaveSnapshotModule.cs](src/EM.SimFixKit/SaveSnapshotModule.cs)）：
  - 3D 实时比赛期间跳过 `SaveSnapshotModule.Poll()` 磁盘轮询；将 `Input.GetKeyDown` 判定提前至 `IsAnyInputFieldFocused()` 之前，消除每帧 `EventSystem.current` + `GetComponent` 跨 IL2CPP 开销。
- **`EM.MatchCenterAndLife` 局内生涯模块全短路 + 弹幕 Canvas 批次隔离**（[MatchCenterPlugin.cs](src/EM.MatchCenterAndLife/MatchCenterPlugin.cs)、[LiveMatchDanmakuOverlay.cs](src/EM.MatchCenterAndLife/LiveMatchDanmakuOverlay.cs)）：
  - 3D 比赛场景下在 `MatchCenterHost.Update()` 直接跳过所有生涯专属模块（`GlobalUiOverhaulModule`、`ModernSidebarAndTopBarModule`、`NativeShellIntegration`、`TransferEventWatcher`、`ProLifeHub` 及每帧输入框焦点检测），消除此前在局内每帧重复调用 `ResetSessionHandles()` / `HideCustomPagesOnly()` 的空转；
  - 将 `DanmakuStage` 独立至子 `Canvas`，避免移动弹幕每帧牵连重绘带 `Outline` 的 `LiveViewerPill`；仅在观众数文本实际变化时更新 `_hudPillText.text`，无活跃弹幕时直接短路 `AnimateBullets`。
- **其余 3 个插件局内零开销短路**（[ClubAndTourneyPlugin.cs](src/EM.ClubAndTourneySuite/ClubAndTourneyPlugin.cs)、[ZhAndVrsPlugin.cs](src/EM.ZhAndVrsPatch/ZhAndVrsPlugin.cs)、[SellOnClausesPlugin.cs](src/EM.SellOnClauses/SellOnClausesPlugin.cs)）：
  - `EM.ClubAndTourneySuite` 与 `EM.SellOnClauses` 按场景句柄缓存 3D 比赛状态，局内 `Update()` 直接 O(1) 返回，完全跳过生涯浮层、生物/国旗同步、GodPanel 轮询与二转存档检查；
  - `EM.ZhAndVrsPatch` 在 `TMP_Text.set_text` 钩子入口对数字/计时器/金钱前缀（`0-9`、`$`、`+`、`-`）做 O(1) 首字符快筛，并跳过无活跃对话时的差旅栏检测。
- **构建与同步状态**：5 个修改插件（`EM.SimFixKit`、`EM.ZhAndVrsPatch`、`EM.ClubAndTourneySuite`、`HullMatchCenterAndLife`、`HullSellOnClauses`）均已 `Release` 编译 `0` 警告 `0` 错误并同步至 `Release\`（因 `EsportsManager.exe` 运行中，待关闭游戏后同步至游戏插件目录）。


### 补充修复（2026-12-10 — 修复 CSTV 比赛详情与 AI 赛况分析误显示未打/被禁冗余地图的问题）

- **过滤未打完/残留地图记录**（[HltvMatchDetailPanel.cs](src/EM.MatchCenterAndLife/HltvMatchDetailPanel.cs)、[AiEcosystemEngine.cs](src/EM.MatchCenterAndLife/AiEcosystemEngine.cs)）：
  - 原版 `DataMatch.MapStats` 在已结束的系列赛（如 BO3 `2:0`）中偶尔会残留未实际进行的决胜图或重载/重赛前的禁用图记录（例如截图里 `2:0` 却多出 `Ancient` 与已禁用的 `Nuke`），导致比赛详情页与 MVP/K-D 统计把未打地图一并算入。
  - 现统一通过 `HltvMatchDetailPanel.CollectMapRecords` 按实际完赛图数 `Team1Score + Team2Score` 严格裁剪：优先剔除本场 BP 明确 `Ban` 掉的地图、按地图去重、按 BP `Pick/Decider` 顺序截取前 `playedCount` 张实际进行的地图，同步修复详情页地图卡片、数据页签、总 K-D/MVP 统计及 AI 发布会/战报的单图小分分析。
  - 顺手微调「地图禁选」行高（`36 -> 30`）与间距（`5 -> 3`），让 7 步 BP 与观众人数完整展示无需滚动遮挡第 1 步。
- **构建状态**：`HullMatchCenterAndLife.dll` `Release` 编译 `0` 警告 `0` 错误并已同步至 `Release\`（SHA-256：`DA78E56BAA63F861...`；游戏运行中，待关闭游戏后连同上轮优化的 5 个 DLL 一并同步至游戏目录）。

### 2026-12-13 第一批性能与存档修复

- 调试桥默认关闭自动扫描，启用时按实际检查的有效文本计数。游戏与整合包关闭 AutoScanUntranslatedUi 和 IncludePortraits，保留手动检查、队徽及赛事图标去背。跳过图集与裁切 Sprite，头像缓存命中时跳过文件查询。
- 比赛识别独立于弹幕开关，复用弹幕对象，隐藏弹幕后停止触发新的观众 AI 请求。赛事补位在单批内复用活跃赛事列表，同日 VRS 重算提前跳过球队列表复制。
- VRS 按生涯文件分开排队，写入失败最多重试三次，未成功版本保留在进程内。快照校验槽位元数据，成功或确认重复后才记录时间戳。
- 五个插件 Release 构建均为零警告零错误。临时目录离线验证快照创建、去重、元数据变化、写入标志、重试，以及 VRS 写入逻辑的双路径、文件锁和最新版本发布。游戏及 Release 已同步并核验，原文件备份于 backups/perf-batch1-20261213-020749。未启动游戏，实际性能和游戏内兼容性待验证。

### 2026-12-13 第二批性能修复（转会分成）
- 没有待处理分成时跳过原版报价列表复制和遍历。按报价 ID 和球员、买方、卖方组合建立索引，切换生涯或修改待处理列表时失效，回填报价 ID 后刷新本批索引。
- Release 构建通过。离线对照旧查询 100000 次结果一致。游戏目录及 Release 发布包 DLL 已校验 SHA-256，原件备份于 backups/perf-batch2-20261213-021723。未启动游戏，未测过天耗时或帧率。

### 2026-12-13 第三批性能修复（生涯页面和背景）
- MatchCenterAndLife 新增默认开启的 Performance.DisablePageParking，通过 Harmony 后置补丁将 MainWindows.CanPark 返回值设为 false，首次拦截记日志。调整后需重启。
- Performance.HideCareer3dBackground 默认开启。关闭全局主题时仅对首页、收件箱、阵容、职员、选手和商店尝试暂停 3dBg，记录并恢复相机设置。限制背景查找频率，仅恢复插件主动停用的背景。
- Release 编译通过，离线模拟验证页面判断、相机恢复、停泊返回值。游戏和发布包文件哈希一致。备份 backups/perf-batch3-20261213-022509。未运行游戏，原生钩子命中、页面重开成本和 GPU 变化待实测。

### 2026-12-13 按页面保留停泊
- DisablePageParking 开启时使用 Performance.ParkingExceptions 例外列表，默认仅 SquadWindow 保留游戏原判。逗号分隔，留空禁止全部，重启生效。首次放行记录类型。
- Release 编译和六项离线判断测试通过，游戏与发布包 DLL 哈希已核对，备份 backups/parking-20261213-022740。未运行游戏，未修改抠图。

### 2026-12-13 自动抠图缓存优化
- AutoAlpha 按实例 ID、updateCount、尺寸、容差、羽化、补方和 PPU 快速匹配。新实例通过完整像素 SHA-256 与处理参数复用已转换图，透明且无需补方的图片优先跳过。CPU 读取失败保留原图，不再同步回读 GPU。
- 结果缓存上限 256 项、8388608 像素，索引和跳过记录分别限制为 2048、4096 项。淘汰仅解除缓存引用，不销毁 UI 仍可能使用的对象。
- Release 编译通过，11 项模拟纹理检查通过。游戏及发布包 DLL 已校验，备份 backups/autoalpha-20261213-023120。未启动游戏，未测阵容页耗时。

### 2026-12-13 阵容页和侧栏刷新优化
- 换色保留 IL2CPP 原数组，移除整页引用复制，查询与处理分帧，处理预算由 2.8 调至 1.2 毫秒。切页取消旧页面任务，保留正在处理的弹窗。原生层级查询仍同步执行。
- 侧栏缓存上次标签内容，纯文本跳过正则。非阵容页跳过阵容数据读取，会议按钮已置顶时不再重排。
- Release 编译、离线导航与文本检查通过。游戏和发布包 DLL 哈希一致，备份 backups/squad-ui-20261213-023650。未启动游戏，未改原版列表构建。


### 2026-12-26 — `EM.SellOnClauses` 成交价与条款清理修复、`EM.AiBridgeProbe` 默认令牌与 `Release` 整合包补全
- **`EM.SellOnClauses`（`SellOnHooks.cs`、`SellOnClausesPlugin.cs`）**：
  - 在 `AddToTransfer`、`CommitSellerSideAgreement`、`SendPlayerTransferConfirmationEmail`、`CreateNewContractPlayer` 入口增加 `RestoreOfferFeeBeforeCompletion_Prefix`，确保同步成交时在原版扣款、发邮件与 `HandleCompletedTransfer` 读取前立即将 `offer.TransferPrice` 还原为真实成交价 `origFee`。
  - `DeactivatedOffer_Postfix` 改为经主线程队列延迟 2 秒清理 pending 条款，避免抢在同步成交晋升前误删条款。
  - `PruneExpiredClausesOnMainThread` 新增 `AreSameClub`（兼容主队/青训队互调及租借母队归属），避免同俱乐部内调动误删有效二转条款。
  - 玩家侧二转分成扣款增加 `>= 0` 下限钳制，防止预算下溢。
  - 修复 `SellOnClausesPlugin.IsInMatchSceneCached()` 在 `SimulationMod` 延迟出现时永久缓存 `false` 的问题，增加非主菜单场景的周期性复检。
- **`EM.AiBridgeProbe` 与 `tools/em2026_mcp_bridge.py`**：
  - `AiBridgeProbePlugin` 首次启动若 `AuthToken` 为空则自动生成非空本地 GUID Token 并落盘保存。
  - 修复 `em2026_mcp_bridge.py` JSON 解析崩溃（返回标准 `-32700`）、静默忽略全部无 `id` 的 JSON-RPC notification，并移除失效的 `dump-all` 用法示例。
- **`Release` 整合包同步**：经便携 `.NET 6` SDK `dotnet build -c Release` 零报错编译，向 `Release/EM2026_真实化与综合增强整合包` 补齐 `HullMatchCenterAndLife.dll`、`HullRealizationSupplement.dll`、`HullSellOnClauses.dll` 与更新后的 `EM.AiBridgeProbe.dll`。


## 2026-12-26 - EM2026 MCP Bridge 自动读取 BepInEx AuthToken
- 更新 `tools/em2026_mcp_bridge.py`：新增 `resolve_token()`，当未设置 `EM2026_BRIDGE_TOKEN` 环境变量时自动从 `com.esportsmanager.modkit.aibridgeprobe.cfg`（支持 `EM2026_BRIDGE_CFG` 覆盖及 Steam 默认路径）读取 `[Bridge] AuthToken`，避免 `EM.AiBridgeProbe` 启用随机本地 Token 后 MCP 请求出现 401；已通过语法与单测验证。
