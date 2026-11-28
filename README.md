# PlayOrder / 牌序执行器（v2）

《杀戮尖塔 2》的出牌序列 mod。项目档案、约定与验证记录见 [PROJECT.md](PROJECT.md)，变更记录见 [CHANGELOG.md](CHANGELOG.md)。

## 核心功能

- **可视化编辑牌序**：F6 面板左侧按 手牌 / 药水 / 牌库 / 抽牌堆 / 弃牌堆 / 消耗堆 浏览并点选，点击即加入步骤；步骤可拖动排序、删除、加注释
- **多种步骤**：出牌（自动或指定目标）、使用药水、丢弃药水、结束回合、注释、循环容器（次数或终止条件）、IF 条件分支、预装选牌
- **严格预选**：选牌只按 `chooseCard` / `choices` 预选执行；没有预选时，强制选牌会在当前动作结束后停止并报错，可选选牌（min=0）静默跳过
- **条件系统**：支持生命 / 最大生命 / 格挡 / 能量 / 星星 / 手牌 / 抽牌堆 / 弃牌堆 / 消耗堆 / 能力层数 / 卡牌伤害 / 攻击次数 / 总伤害 / 即将受到伤害 / 存活敌人数 等指标，最多 8 条条件按 AND / OR 组合
- **执行与保护**：F7 逐条执行、F9 随时停止，面板实时显示步骤进度、循环轮次与条件真假；步骤失败或战斗结束自动停止
- **选牌接管**：单人可选「UI 选牌」（原生界面）或「直接选牌」（不弹界面直接返回）；多人固定走原生选牌界面自动点选，支持手牌、抽牌堆、弃牌堆、消耗堆
- **方案管理**：命名方案保存 / 另存为 / 重命名 / 删除（软删除到 `plans\_trash\`），标题的 ● 表示与文件不一致
- **导入导出**：导入 JSON 文件、粘贴导入、复制牌序 JSON；装了 CombatSolver 时可直接把求解器路线转成牌序；可导出当前战斗状态快照给外部工具
- **可调设置**：热键、出牌间隔、单人选牌方式，保存在 `config.json`，改完立即生效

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

> 热键全部可在面板标题旁的「设置」里修改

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

## 从 CombatSolver 导入

检测到 CombatSolver mod 时，面板显示「从求解器导入」：列出 `combat-solver-routes` 缓存，预览后替换当前牌序。按回合生成 `IF turn == N`，卡牌按 `stateKey + occurrence + combatId` 精确匹配；`comment`/`note` 自动生成。
