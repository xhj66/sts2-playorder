# 牌序协议（sts2.playorder/v2）

## 1. 牌序

```json
{
  "schema": "sts2.playorder/v2",
  "name": "demo",
  "options": { "onMissingCard": "stop", "onUnplayable": "stop", "targetFallback": "stop", "stepDelayMs": 250 },
  "steps": [
    { "card": "ACROBATICS" },
    { "chooseCard": "TACTICIAN" },
    {
      "loop": {
        "mode": "count",
        "count": 2,
        "steps": [ { "card": "ACROBATICS" } ]
      }
    },
    {
      "loop": {
        "mode": "conditions",
        "conditions": [
          {
            "left": { "kind": "metric", "metric": "hp", "scope": "self" },
            "op": ">=",
            "right": { "kind": "metric", "metric": "maxHp", "scope": "self" }
          }
        ],
        "steps": [ { "endTurn": true } ]
      }
    }
  ]
}
```

### options

| 字段 | 说明 |
|---|---|
| `onMissingCard` | `stop` / `skip` |
| `onUnplayable` | `stop` / `skip` |
| `targetFallback` | `stop` / `skip` / `lowestHp` / `firstAlive` |
| `stepDelayMs` | 0–10000 |

### 步骤类型（互斥）

- `card` + 可选 `uid`/`upgraded`/`target`/`choices`
- `potion` + 可选 `slot`/`target`/`choices`
- `discardPotion` + 必填 `potion`
- `endTurn` + 可选 `choices`
- `chooseCard`（预装一次选牌）
- `loop`（循环容器，不能与其他类型混用，不能嵌套）

`target`：`{"combatId":...}` / `{"index":0}` / `{"slot":"..."}` / `{"policy":"lowestHp"|"firstAlive"}`。

### 选牌（严格）

- 没有预选时：强制选牌 → 错误停止；可选选牌（min=0）→ 跳过。
- 预选卡不在选项里 → 错误停止。
- 未消费的预选：循环每轮结束 / 整条序列结束 → 错误停止。
- `chooseCard` 可以写在触发动作前，也可以紧跟触发动作后（执行器会在动作前预装并跳过该步骤）。

## 2. 循环

```json
{
  "loop": {
    "mode": "count" | "conditions",
    "count": 10,
    "conditions": [ ... ],
    "steps": [ ... ]
  }
}
```

- `count`：默认 10；`0` = 无限。
- `conditions`：至少 1 个，最多 8 个；与 `count` 二选一。
- 条件在每轮完整执行后求值；循环体以 `endTurn` 结尾时，等下一回合开始再求值。
- 条件为真 → 停止循环，继续循环之后的步骤。
- 无轮数安全上限；F9 / 步骤失败 / 战斗结束停止。

条件：

```json
{
  "connector": "and",
  "left": { "kind": "metric", "metric": "hp", "scope": "self" },
  "op": ">=",
  "right": { "kind": "number", "number": 50 }
}
```

- `connector`：`and` / `or`（第一个条件忽略）；从左到右求值，无括号。
- `op`：`>` `>=` `<` `<=` `==`。
- `kind`：`number` 或 `metric`。
- 指标：

| metric | 说明 | 默认比较符 |
|---|---|---|
| `hp` / `maxHp` / `block` | 生命/最大生命/格挡 | `>=` |
| `energy` / `stars` | 能量/星星 | `>=` |
| `handCount` / `drawCount` / `discardCount` / `exhaustCount` | 牌堆数量 | `>=` |
| `power` | 能力层数（需 `powerId`） | `>=` |
| `cardDamage` | 指定卡当前伤害（需 `cardId`） | `>=` |
| `cardHits` | 指定卡攻击次数（需 `cardId`） | `>=` |
| `cardTotalDamage` | 伤害 × 次数（需 `cardId`） | `>=` |
| `incomingDamage` | 所有敌人攻击意图的直接伤害总和 | `<=` |
| `aliveEnemies` | 存活敌人数 | `<=` |

- `scope`：`self` / `enemy`；敌人用 `enemyIndex`（存活敌人 0 起，默认 0）。
- 卡牌指标搜索：手牌 → 抽牌堆 → 弃牌堆（不搜消耗堆/出牌区），多副本取第一张。
- 君王之剑 = `SovereignBlade`；攻击力取 `DynamicVars.Damage.BaseValue`（单次，不含力量/易伤）。
- 螺旋钻机 = `HelixDrill`；次数优先 `CalculatedHits.Calculate(目标)`，否则 `HitCount`，兜底 1。
- 能力缺失 = 0；敌人死亡 = 其数值按 0；卡牌指标找不到牌/敌人 → 条件错误停止。

## 3. 快照

`%APPDATA%\SlayTheSpire2\PlayOrder\exports\handstate-latest.json`，字段与 v1 相同（`hand/potions/piles/enemies`）。

## 4. 精准 / 模糊匹配（v2 可选）

- `options.matchMode`: `fuzzy`（默认）或 `exact`；循环 `loop.matchMode`、步骤 `match` 可覆盖。
- `match`: `inherit` / `fuzzy` / `exact`；`choices` 与条件继承所在步骤/循环。
- 精准：卡牌/选牌必须 `uid`（可加 `upgradeLevel`）；也可用 `pile+pileIndex` 兜底（仅出牌，位置易失效）。多敌人目标必须 `combatId`；单敌人可省略/用 index。缺 uid、升级不符、uid 不在牌堆 → 报错停止。
- 模糊：忽略 uid/升级；按 cardId/卡名找第一张；有 uid 先试 uid。
- 同一 uid 精准模式重复引用 → 第二次报错。

## 5. IF 条件分支

```json
{ "if": {
    "conditions": [ ... ],
    "then": [ ... ],
    "else": [ ... ]
}}
```

- 到达 IF 时求值一次；循环内每轮重新求值。
- 分支步骤失败 → 停止；分支结束有未消费预选 → 停止。
- 循环可含 IF，IF 可含循环；IF 不能嵌套 IF。
- 条件复用循环条件结构（AND/OR、最多 8 个）。

## 6. 新增指标

- `handCardCount`：手牌中指定 cardId 数量（精准可写 uid）。
- `enemyAlive` / `enemyHittable`：0/1。
- `enemyDeathCount`：该敌人战斗内累计死亡次数（锁存，复活不清零）。
- `enemyDiedThisTurn`：本回合是否死亡（0/1）。
- `enemyDeathCountThisTurn`：本回合死亡次数（回合开始重置）。
- 敌人目标支持 `enemyCombatId`（优先）、`enemySlot`、`enemyIndex`（全部敌人，含死亡/不可选中）。

## 7. 注释

```json
{ "comment": "第 1 回合" },
{ "card": "ACROBATICS", "note": "把战术大师拿回来" }
```

- `comment`：独立注释步骤，不执行，可拖动/放进循环或 IF。
- `note`：行尾注释，显示在步骤行。

## 8. 从 CombatSolver 导入

- 缓存目录：`%APPDATA%\SlayTheSpire2\combat-solver-routes\*.json`。
- 读取 `BestNode.Actions`，按 `Turn` 分组生成 `IF turn == N`；`endTurn` 放在 IF 内。
- 卡牌写 `cardId + upgradeLevel + occurrence + stateKey + target.combatId`，`options.matchMode = exact`。
- `stateKey` 只比较白名单字段（卡种/升级/费用/星级/重放/消耗·虚无·保留/关键词/双方都有的动态变量）；`vars` 缺少的键忽略。
- `TurnStartChoices` 挂到上一回合 `endTurn.choices`，跨回合预装。
- 不修改求解器；仅在检测到 CombatSolver mod 时显示导入按钮。

## 9. `turn` 指标

`turn` 为当前玩家回合数（1 起），默认比较符 `==`，用于求解器导入的 `IF turn == N`。
