# 牌序执行器（PlayOrder）项目档案

- 模组名称：牌序执行器
- 作者：XER
- 模组 ID：PlayOrder
- 目标游戏版本：清单 `min_game_version` = 0.113.1；本机开发环境已升到 0.114.0（2026-11-28 核对 `release_info.json`），0.114.0 下的完整适配尚未验证
- 模组 API 或框架版本：原生 C# 模组（`MegaCrit.Sts2.Core.Modding.ModInitializer` + GodotSharp）；无 Harmony patch、无第三方框架依赖
- 项目类型：原生 DLL 模组（`has_dll`=true，`has_pck`=false，无本地化与美术资源）
- 当前阶段：开发中

## 项目目标

玩家在游戏内用面板编辑「出牌 / 用药 / 结束回合」序列：支持严格预选、循环容器（次数或条件）、IF 分支、指标条件、从 CombatSolver 导入牌序；按热键逐条执行或停止，多人局中通过原生选牌界面点选完成选牌。

## 已完成

- v2 牌序格式（`sts2.playorder/v2`）：严格预选、循环（次数 / 条件 AND-OR）、IF-else、指标求值、目标解析
- 面板 UI：四栏布局、ItemList 点选卡牌、Shift 框选创建循环、循环头二次编辑、状态栏条件显示
- 面板重排（2026-11-28）：顶部「方案」条（载入 / 保存 / 另存为 / 重命名 / 删除 + 脏标记 ●）、右列「执行 / 编辑步骤 / 导入导出」分组卡片；快照入口收进「更多」并补说明；删除改软删除到 `plans\_trash`，清空自动备份；状态消息不再被每秒刷新覆盖
- 设置面板（2026-11-28）：标题旁「设置」可改 5 个热键（含快照，默认空）、出牌间隔、单人选牌方式（`selectionMode`：ui 原生界面 / direct 直接返回，默认 ui），并把复制牌序 JSON / 导出局面快照 / 打开牌序目录 / 打开快照目录收进来；「导入」卡只留导入文件 / 粘贴导入 / 从求解器导入（无求解器时隐藏）；旧配置的 F10 快照热键自动清空
- 执行引擎：按步执行、动作/回合/选牌超时、安全停止（F9 / 战斗结束 / 步骤失败）、F10 快照导出、F11 剪贴板导入
- 选牌：单人走 `ICardSelector` 预选；多人走原生 UI 点选并用 `NConfirmButton.ForceClick()` 确认；支持抽牌堆 / 弃牌堆 / 消耗堆作为选牌来源
- CombatSolver 导入：按回合生成 `IF turn == N`，按 `stateKey + occurrence + combatId` 精确匹配
- Core 逻辑（解析 / 校验 / 序列化 / 指标 / 求解器导入）与 `tests\PlayOrder.Core.Tests` 自测

## 正在处理

- 分支 `wip-native-hand`（当前检出）：原生手牌与牌堆选牌界面的接管、等待面探测

## 已知问题

- `main` 与 `wip-native-hand` 已分叉：`main` 是「单人选择器修好 + 原生手牌回滚」的可回退线，`wip-native-hand` 是原生手牌试验线，两者尚未合并
- 清单声明的 `min_game_version` 是 0.113.1，而本机游戏已是 0.114.0；本轮只核对清单与环境，未做 0.114.0 适配验证
- 初始化日志仍打印 `PlayOrder initializing (game 0.113.x)`，版本字符串过时（仅日志文案，不影响行为）
- 其余运行时边界见 `README.md`「已知边界」：非卡牌抉择仍需手动、无安全轮数上限、改 DLL 必须重启游戏

## 项目专用约定

- 无 Godot 源生成器：不依赖 `_Ready` / `_Process` / `_Input` 等虚方法回调，统一用 `SceneTree.ProcessFrame` 轮询
- 选牌两条路互斥：单人用 `ICardSelector`（PushSelector），多人用原生 UI；单人同时 TickUi 会清空 pending
- 操作 `NPlayerHand` 前必须等 `_prefs.MaxSelect > 0` 且 `_selectionCompletionSource != null`；`IsInCardSelection` 不可靠，改用 `ActiveHolders` + `NCardHolder.Pressed`
- 确认后要等选牌 TCS `RanToCompletion` 且界面关闭才算完成；不要同时调用 `CheckIfSelectionComplete` 与 `OnSelectModeConfirmButtonPressed`
- 战斗切换后 `NPlayerHand` 会 disposed：必须 `IsInstanceValid` + `IsInsideTree` 检查，失效时清 `_handRef` / `_handScreenId`
- 构建必须用 .NET 9 SDK（net8 引用 `sts2.dll` 会 CS1705）；项目自带便携 SDK `.dotnet-sdk`（9.0.321）
- 验收：运行时 / UI 改动必须截图确认实际手牌、弃牌堆与场上目标，不得只凭日志判断成功

## 常见指代

- 项目简称：PlayOrder / 牌序执行器 / 牌序 mod / PO
- 角色或模组口语：「面板」= F6 牌序编辑器；「预选」= `chooseCard`；「循环」= loop 容器；「求解器」= CombatSolver
- 可复用实现关键词：`ModInitializer` 挂 Control 到 SceneTree、`ProcessFrame` 轮询、原生选牌 UI 自动点选、`ForceClick` 确认、多人归属判断

## 证据入口

- 源码：`src\PlayOrder`（模组：UI / Game / IO）、`src\PlayOrder.Core`（可测逻辑，编译进同一 DLL）
- 当前状态：本文件 + `README.md`
- 原作者或移植参考：原创项目；选牌 UI 做法参考 STS2-Agent 与 STS2MCP
- 运行日志与测试：`%APPDATA%\SlayTheSpire2\PlayOrder\logs\playorder.log`；游戏日志 `%APPDATA%\SlayTheSpire2\logs\godot*.log`；自测 `tests\PlayOrder.Core.Tests`；历史截图 `docs\screenshots\`

## 工具与数据位置

- 项目专用工具：`tools\build.ps1`（编译，可传 `-Sts2Dir` / `-DotnetExe` / `-TempRoot`）、`tools\install.ps1`（部署到 `<游戏>\mods\PlayOrder`）、`tools\fetch-dotnet.mjs`（下载便携 .NET 9 SDK）
- 本地化：无（`has_pck`=false，界面文案直接写在 C# 里）
- 美术与音频源文件：无
- 构建与部署入口：产物 `out\PlayOrder\PlayOrder.dll` + `out\PlayOrder\PlayOrder.json`；清单源文件 `src\PlayOrder\PlayOrder.json`
- 运行期数据：`%APPDATA%\SlayTheSpire2\PlayOrder\`（`config.json`、`plan.json`、`plans\`、`inbox\`、`exports\`、`logs\`）

## 验证记录

- 最近一次编译时间：2026-11-28 11:40（`out\PlayOrder\PlayOrder.dll`，`wip-native-hand`）
- 最近一次运行验证时间：2026-11-28 11:40（游戏 0.114.0；设置面板截图 `docs\screenshots\ui-settings-2026-11-28.png`；实测改热键 F6→F8 保存后 F8 生效、F6 失效，再改回 F6 生效）
- 自动化自测：`tests\PlayOrder.Core.Tests`，2026-11-28 实测 `38 passed, 0 failed`
- 仍需用户确认的内容：0.114.0 下选牌与执行是否仍符合预期；面板交互手感（方案保存 / 删除 / 重命名 / 覆盖确认）；`wip-native-hand` 是否并入 `main`

## 相关记录

- 任务记录目录：`任务记录\`
- 决策记录目录：`决策记录\`
- 测试记录目录：`测试记录\`
- 协议文档：`docs\plan-format.md`；测试清单：`docs\testing.md`
