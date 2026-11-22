# PlayOrder / 牌序执行器（v2）

《杀戮尖塔 2》（v0.113.x）的出牌序列 mod。

## v2 变化

- **严格预选**：删除自动选择策略（fallback/prefer/avoid），选牌只按 `chooseCard`/`choices` 预选执行；没有预选时：
  - 强制选牌 → 当前动作结束后停止并报错；
  - 可选选牌（可跳过）→ 静默跳过。
- **循环容器**：Shift+点击连续步骤 →「创建循环」；支持次数（默认 10，0=无限）或终止条件（最多 8 个，AND/OR）。
- 条件指标：生命/最大生命/格挡/能量/星星/手牌/抽/弃/消耗/能力层数/卡牌伤害/攻击次数/总伤害/即将受到伤害/存活敌人数。
- schema 升为 `sts2.playorder/v2`；旧 v1 文件会被备份为 `plan.v1.backup-<时间戳>.json` 并重置为空牌序。

## 构建与部署

```powershell
# 首次：下载便携 .NET 9 SDK
node tools/fetch-dotnet.mjs C:\Users\XER\DSH\STS2PlayOrder
Expand-Archive .\.dotnet-sdk.zip .\.dotnet-sdk -Force

pwsh tools/build.ps1
pwsh tools/install.ps1 -SkipBuild
```

通过 Steam 启动游戏。

## 热键

| 键 | 功能 |
|---|---|
| F6 | 面板开关 |
| F7 | 执行 |
| F9 | 停止 |
| F10 | 导出局面快照 |
| F11 | 剪贴板导入 |

## 目录

- `%APPDATA%\SlayTheSpire2\PlayOrder\plan.json`
- `plans\` 命名方案
- `inbox\` 外部导入（自动载入最新）
- `exports\handstate-latest.json` 快照
- `logs\playorder.log`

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
