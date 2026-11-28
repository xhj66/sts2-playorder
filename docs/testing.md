# 测试清单（v2）

## 自动化

```powershell
$env:DOTNET_CLI_HOME="$pwd\.dotnet-home"
.\.dotnet-sdk\dotnet.exe run --project tests\PlayOrder.Core.Tests\PlayOrder.Core.Tests.csproj -c Release
```

预期 `38 passed, 0 failed`。

## 手动

1. 启动后 `logs\playorder.log` 有 `PlayOrder UI ready`；旧 v1 会被备份并生成空 v2。
2. F6 面板：四栏、ItemList 点选卡片、Shift+点击步骤框选、创建循环。
3. 循环头「编辑」：切换次数/条件、添加/删除条件、保存后循环摘要更新。
4. 单人选牌：
   - 有 `chooseCard`：按预选执行；
   - 无预选且强制选牌：动作结束后停止并提示；
   - 无可选选牌：静默跳过。
5. 条件求值：循环头显示轮次；状态栏显示每个条件的当前值/真假。
6. 君王之剑在抽/弃牌堆时伤害指标可读；消耗堆里的不读。
7. 多人：预选 UI 点选；无预选暂停手动；预选卡不在选项 → 报错停止但保留 UI。
8. F9 / 战斗结束 / 步骤失败：安全停止。
9. 方案条：输入名称 → 「另存为」→ 下拉出现该方案；改一步后标题出现 ●，「保存」后 ● 消失。
10. 删除：选中方案 → 「删除」→ 出现「确认删除?」→ 3 秒内再点一次 → 文件进 `plans\_trash\`。
11. 快照：设置里点「导出局面快照」→ 状态栏显示文件名，`exports\` 出现新的 `handstate-*.json`。
12. 设置：改「面板开关」热键 → Enter 保存 → 旧键失效、新键生效；改「出牌间隔」→ 保存后 `config.json` 里 `stepDelayMs` 变化。
13. 设置：Esc 关闭浮层；关掉后「设置」按钮仍可再次打开（拖动手柄只剩标题文字）。
14. 单人选牌方式：设置里切「UI 选牌 / 直接选牌」并保存 → `config.json` 的 `selectionMode` 变为 `ui` / `direct`；执行时日志打印 `选牌方式：…`。
