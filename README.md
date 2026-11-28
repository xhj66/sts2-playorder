# PlayOrder / 牌序执行器（v2）

《杀戮尖塔 2》的出牌序列 mod。项目档案、约定与验证记录见 [PROJECT.md](PROJECT.md)。

> 兼容基线：清单 `min_game_version` 是 0.113.1，本机开发环境已是 0.114.0；0.114.0 下尚未做完整适配验证。

## 状态与分支

| 分支 | 内容 | 用途 |
|---|---|---|
| `wip-native-hand` | 原生手牌 / 牌堆选牌接管 | 当前开发线，已部署 |
| `main` | 单人选择器修好 + 原生手牌回滚 | 可回退线 |

两条线已分叉（`main` 有单人选择器修复，`wip-native-hand` 有原生手牌试验），合并前需先定选牌策略；差异见 `PROJECT.md`「已知问题」。

## v2 变化

- **严格预选**：删除自动选择策略（fallback/prefer/avoid），选牌只按 `chooseCard`/`choices` 预选执行；没有预选时：
  - 强制选牌 → 当前动作结束后停止并报错；
  - 可选选牌（可跳过）→ 静默跳过。
- **循环容器**：Shift+点击连续步骤 →「创建循环」；支持次数（默认 10，0=无限）或终止条件（最多 8 个，AND/OR）。
- 条件指标：生命/最大生命/格挡/能量/星星/手牌/抽/弃/消耗/能力层数/卡牌伤害/攻击次数/总伤害/即将受到伤害/存活敌人数。
- schema 升为 `sts2.playorder/v2`；旧 v1 文件会被备份为 `plan.v1.backup-<时间戳>.json` 并重置为空牌序。

## 构建与部署

前置：.NET 9 SDK（net8 引用 `sts2.dll` 会 CS1705）。仓库自带便携 SDK，首次使用先下载到仓库根：

```powershell
node tools/fetch-dotnet.mjs            # 可选参数：目标目录，缺省当前仓库
Expand-Archive .\.dotnet-sdk.zip .\.dotnet-sdk -Force
```

编译与部署（游戏装在非默认盘时用 `-Sts2Dir` 指定）：

```powershell
pwsh tools/build.ps1                     # 产物 out\PlayOrder\PlayOrder.dll + PlayOrder.json
pwsh tools/install.ps1 -SkipBuild        # 只复制，不重编
pwsh tools/install.ps1 -Sts2Dir "D:\SteamLibrary\steamapps\common\Slay the Spire 2"
```

通过 Steam 启动游戏；改 DLL 后必须重启游戏才生效。

## 自测

```powershell
$env:DOTNET_CLI_HOME="$pwd\.dotnet-home"
.\.dotnet-sdk\dotnet.exe run --project tests\PlayOrder.Core.Tests\PlayOrder.Core.Tests.csproj -c Release
```

预期 `38 passed, 0 failed`；手动测试清单见 `docs\testing.md`。

## 热键

| 键 | 功能 |
|---|---|
| F6 | 面板开关 |
| F7 | 执行 |
| F9 | 停止 |
| F11 | 粘贴导入 |

> 热键全部可在面板标题旁的「设置」里改；导出局面快照默认不绑热键（旧配置里的 F10 会自动清空）。

## 面板（F6）

- 标题旁「设置」：改热键（留空 = 不绑定）、改出牌间隔（每步之间的等待毫秒）、单人选牌方式（UI 选牌 / 直接选牌，默认 UI）、复制牌序 JSON、导出局面快照、打开牌序 / 快照目录；Enter 保存、Esc 关闭，保存写入 `config.json` 且热键立即生效
- 拖动：标题整行 + 方案条空白处都能按住拖动面板（按钮和输入框照常点击），边缘 / 四角可缩放
- 顶部「方案」条：下拉载入、名称框、保存、另存为、重命名、删除；标题带 ● 表示与方案文件不一致
- 删除是软删除：文件移到 `plans\_trash\`，需要时可手动拿回；清空前自动备份到同一目录
- 右列三组卡片：「执行」（F7/F9 + 引擎状态）、「编辑步骤」、「导入」（导入文件 / 粘贴导入；检测到 CombatSolver 时才多出「从求解器导入」）
- 导出局面快照 = 把当前战斗状态（手牌 / 牌堆 / 药水 / 敌人 / 能量）写成 JSON 给求解器或外部 AI 读，游戏内不消费，文件在 `%APPDATA%\SlayTheSpire2\PlayOrder\exports\`

## 运行期数据目录

- `%APPDATA%\SlayTheSpire2\PlayOrder\plan.json`
- `plans\` 命名方案
- `inbox\` 外部导入（自动载入最新）
- `exports\handstate-latest.json` 快照
- `logs\playorder.log`

## 仓库结构

- `src\PlayOrder\` 模组本体（UI / Game / IO）；`src\PlayOrder.Core\` 可测逻辑，编译进同一 DLL
- `tests\PlayOrder.Core.Tests\` Core 自测；`tools\` 构建、部署与 SDK 下载脚本
- `docs\plan-format.md` 牌序协议；`docs\testing.md` 测试清单；`docs\screenshots\` 历史验证截图（未跟踪）
- `PROJECT.md` 项目档案；`任务记录\`、`决策记录\`、`测试记录\` 按需使用

## 已知边界

- 非卡牌抉择仍手动。
- 多人：预选通过选牌 UI 点选；没有预选时暂停等手动；预选卡不在选项 → 报错停止并保留 UI。
- 无安全轮数上限（按设计）；条件循环只在 F9、步骤失败、战斗结束停止。
- 改 DLL 需重启游戏。

## 新增（v2.1 语义，仍用 v2 schema）

- 精准/模糊匹配：默认模糊；精准要求 uid、升级等级；单敌人目标可宽容、多敌人必须 combatId。
- IF 条件分支：条件成立执行 then，否则 else；循环可含 IF，IF 不能嵌套 IF。
- 指标新增 handCardCount、enemyAlive/Hittable、enemyDeathCount、enemyDiedThisTurn、enemyDeathCountThisTurn。
- 敌人条件目标包含死亡/不可选中敌人，支持 combatId/slot 跟随复活。

## 从 CombatSolver 导入

检测到 CombatSolver mod 时，面板显示「从求解器导入」：列出 `combat-solver-routes` 缓存，预览后替换当前牌序。按回合生成 `IF turn == N`，卡牌按 `stateKey + occurrence + combatId` 精确匹配；`comment`/`note` 自动生成。
