using Godot;
using PlayOrder.Core;
using PlayOrder.Game;

namespace PlayOrder.UI;

/// <summary>Modal editor for one loop container: count mode or termination conditions.</summary>
public sealed class LoopEditorWindow : Control
{
    private readonly LoopSpec _original;
    private readonly LoopSpec _draft;
    private readonly bool _conditionsOnly;

    private readonly OptionButton _mode;
    private readonly LineEdit _count;
    private readonly VBoxContainer _conditionsBox;
    private readonly Label _hint;
    private readonly PanelContainer _scroll;

    public event Action? Saved;

    public LoopEditorWindow(LoopSpec loop, Theme theme, bool conditionsOnly = false)
    {
        _original = loop;
        _draft = loop.Clone();
        _conditionsOnly = conditionsOnly;
        Theme = theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.65f) };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(980, 820) };
        frame.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.07f, 0.08f, 0.10f, 0.98f), 8, 1, new Color(0.35f, 0.4f, 0.5f, 0.7f)));
        center.AddChild(frame);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        frame.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        margin.AddChild(root);

        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(modeRow);
        modeRow.AddChild(Ui.Lbl("模式", 15));
        _mode = new OptionButton();
        _mode.AddItem("次数");
        _mode.AddItem("终止条件");
        _mode.Selected = conditionsOnly || string.Equals(_draft.Mode, "conditions", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _mode.ItemSelected += _ => SyncMode();
        _mode.Disabled = conditionsOnly;
        modeRow.AddChild(_mode);

        modeRow.AddChild(Ui.Lbl("次数（0=无限）", 13));
        _count = new LineEdit
        {
            Text = _draft.Count.ToString(),
            CustomMinimumSize = new Vector2(90, 0),
        };
        modeRow.AddChild(_count);
        modeRow.Visible = !conditionsOnly;

        _hint = Ui.Lbl("", 12, new Color(0.65f, 0.72f, 0.8f));
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_hint);

        _scroll = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ClipContents = true,
            CustomMinimumSize = new Vector2(0, 620),
        };
        _scroll.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0, 0, 0, 0), 0));
        root.AddChild(_scroll);

        _conditionsBox = new VBoxContainer();
        _conditionsBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _conditionsBox.AddThemeConstantOverride("separation", 8);
        _scroll.AddChild(_conditionsBox);

        var addRow = new HBoxContainer();
        addRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(addRow);
        addRow.AddChild(Ui.Btn("＋ 添加条件（最多 8 个）", AddCondition));

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        root.AddChild(buttons);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        buttons.AddChild(spacer);
        buttons.AddChild(Ui.Btn("保存", Save, 34));
        buttons.AddChild(Ui.Btn("取消", QueueFree, 34));

        RebuildConditions();
        SyncMode();
    }

    private void SyncMode()
    {
        var conditionsMode = _mode.Selected == 1;
        _count.Editable = !conditionsMode;
        _scroll.Visible = conditionsMode;
        _hint.Text = conditionsMode
            ? "每轮完整结束后求值；为真即停止循环。条件按从上到下、从左到右求值，AND/OR 不带括号。"
            : _count.Text == "0"
                ? "无限循环：只有 F9 / 步骤失败 / 战斗结束会停止。"
                : "按次数循环。";
    }

    private void AddCondition()
    {
        if (_draft.Conditions.Count >= 8) return;
        _draft.Conditions.Add(new LoopCondition
        {
            Left = new ConditionOperand { Kind = "metric", Metric = "hp", Scope = "self" },
            Op = ">=",
            Right = new ConditionOperand { Kind = "number", Number = 0m, Scope = "self" },
            Connector = "and",
        });
        RebuildConditions();
    }

    private void RebuildConditions()
    {
        foreach (var child in _conditionsBox.GetChildren()) child.QueueFree();

        for (var i = 0; i < _draft.Conditions.Count; i++)
        {
            var index = i;
            var condition = _draft.Conditions[i];
            _conditionsBox.AddChild(BuildConditionRow(condition, index));
        }

        if (_draft.Conditions.Count == 0)
        {
            _conditionsBox.AddChild(Ui.Lbl("（还没有条件）点下面「添加条件」。", 13, new Color(0.6f, 0.65f, 0.7f)));
        }
    }

    private Control BuildConditionRow(LoopCondition condition, int index)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.10f, 0.13f, 0.18f, 0.95f), 6, 1,
            new Color(0.3f, 0.4f, 0.5f, 0.6f)));

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        var line1 = new HBoxContainer();
        line1.AddThemeConstantOverride("separation", 6);
        box.AddChild(line1);

        var connector = new OptionButton { CustomMinimumSize = new Vector2(80, 0) };
        connector.AddItem("并且");
        connector.AddItem("或者");
        connector.Disabled = index == 0;
        connector.Selected = string.Equals(condition.Connector, "or", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        connector.ItemSelected += v => condition.Connector = v == 1 ? "or" : "and";
        line1.AddChild(connector);
        line1.AddChild(Ui.Lbl("左值", 13));
        line1.AddChild(new OperandEditor(condition.Left, () => ApplyDefaultOp(condition)));
        line1.AddChild(Ui.Btn("×", () =>
        {
            _draft.Conditions.RemoveAt(index);
            RebuildConditions();
        }, 26));

        var line2 = new HBoxContainer();
        line2.AddThemeConstantOverride("separation", 6);
        box.AddChild(line2);
        line2.AddChild(Ui.Lbl("比较", 13));
        var op = new OptionButton { CustomMinimumSize = new Vector2(70, 0) };
        foreach (var candidate in PlanMetrics.Ops)
        {
            op.AddItem(candidate);
        }
        op.Selected = Math.Max(0, Array.IndexOf(PlanMetrics.Ops, condition.Op));
        op.ItemSelected += v => condition.Op = PlanMetrics.Ops[(int)v];
        line2.AddChild(op);
        line2.AddChild(Ui.Lbl("右值", 13));
        line2.AddChild(new OperandEditor(condition.Right, null));

        return panel;
    }

    private static void ApplyDefaultOp(LoopCondition condition)
    {
        if (string.Equals(condition.Left.Kind, "metric", StringComparison.OrdinalIgnoreCase))
        {
            condition.Op = PlanMetrics.DefaultOp(condition.Left.Metric);
        }
    }

    private void Save()
    {
        if (!int.TryParse(_count.Text.Trim(), out var count) || count < 0 || count > 1_000_000)
        {
            _hint.Text = "次数必须是 0-1000000 的整数（0=无限）。";
            return;
        }

        if (_conditionsOnly) _mode.Selected = 1;
        if (_mode.Selected == 1 && _draft.Conditions.Count == 0)
        {
            _hint.Text = "条件模式至少需要 1 个条件。";
            return;
        }

        _original.Mode = _conditionsOnly || _mode.Selected == 1 ? "conditions" : "count";
        _original.Count = count;
        _original.Conditions = _mode.Selected == 1 ? _draft.Conditions : new List<LoopCondition>();
        Saved?.Invoke();
        QueueFree();
    }

    /// <summary>Compact operand editor: kind / number / metric / scope / enemy index / id.</summary>
    private sealed class OperandEditor : HBoxContainer
    {
        private readonly ConditionOperand _operand;
        private readonly OptionButton _kind = new();
        private readonly LineEdit _number = new();
        private readonly OptionButton _metric = new();
        private readonly OptionButton _scope = new();
        private readonly LineEdit _enemy = new();
        private readonly LineEdit _id = new();
        private readonly OptionButton _enemyPick = new();
        private readonly LineEdit _combatId = new();
        private readonly LineEdit _slot = new();

        private static readonly string[] MetricValues = PlanMetrics.All;

        public OperandEditor(ConditionOperand operand, Action? onChanged)
        {
            _operand = operand;
            AddThemeConstantOverride("separation", 4);

            _kind.AddItem("常数");
            _kind.AddItem("指标");
            _kind.Selected = string.Equals(operand.Kind, "metric", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _kind.ItemSelected += _ =>
            {
                operand.Kind = _kind.Selected == 1 ? "metric" : "number";
                if (operand.Kind == "metric" && string.IsNullOrWhiteSpace(operand.Metric))
                {
                    operand.Metric = MetricValues[Math.Max(0, _metric.Selected)];
                }
                Sync();
                onChanged?.Invoke();
            };
            AddChild(_kind);

            _number.Text = (operand.Number ?? 0m).ToString("0.##");
            _number.CustomMinimumSize = new Vector2(70, 0);
            _number.TextChanged += t =>
            {
                if (decimal.TryParse(t, out var v)) operand.Number = v;
            };
            AddChild(_number);

            foreach (var metric in MetricValues)
            {
                _metric.AddItem(PlanMetrics.Label(metric) + " (" + metric + ")");
            }
            _metric.Selected = Math.Max(0, Array.IndexOf(MetricValues, operand.Metric));
            _metric.ItemSelected += v =>
            {
                operand.Metric = MetricValues[(int)v];
                _id.Text = operand.PowerId ?? operand.CardId ?? "";
                onChanged?.Invoke();
                Sync();
            };
            AddChild(_metric);

            _scope.AddItem("我方");
            _scope.AddItem("敌人");
            _scope.Selected = string.Equals(operand.Scope, "enemy", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _scope.ItemSelected += v =>
            {
                operand.Scope = v == 1 ? "enemy" : "self";
                Sync();
            };
            AddChild(_scope);

            _enemy.Text = (operand.EnemyIndex ?? 0).ToString();
            _enemy.CustomMinimumSize = new Vector2(38, 0);
            _enemy.TooltipText = "存活敌人序号（0 起）";
            _enemy.TextChanged += t =>
            {
                if (int.TryParse(t, out var v)) operand.EnemyIndex = v;
            };
            AddChild(_enemy);

            _id.PlaceholderText = "powerId / cardId";
            _id.CustomMinimumSize = new Vector2(170, 0);
            _id.Text = operand.PowerId ?? operand.CardId ?? "";
            _id.TextChanged += t =>
            {
                var metric = operand.Metric ?? "";
                if (string.Equals(metric, "power", StringComparison.OrdinalIgnoreCase)) operand.PowerId = t.Trim();
                else operand.CardId = t.Trim();
            };
            AddChild(_id);

            _enemyPick.AddItem("手动/全部敌人");
            try
            {
                var combat = CombatAccess.Combat;
                if (combat != null)
                {
                    var enemies = combat.Creatures.Where(c => !c.IsPlayer).ToList();
                    for (var i = 0; i < enemies.Count; i++)
                    {
                        var e = enemies[i];
                        _enemyPick.AddItem($"#{i} {e.Name} id={(e.CombatId?.ToString() ?? "-")} hp={e.CurrentHp}/{e.MaxHp} {(e.IsAlive ? "活" : "死")}/{(e.IsHittable ? "可选" : "不可选")}");
                    }
                }
            }
            catch { }
            _enemyPick.ItemSelected += idx =>
            {
                if (idx <= 0) return;
                try
                {
                    var combat = CombatAccess.Combat;
                    var enemies = combat?.Creatures.Where(c => !c.IsPlayer).ToList();
                    if (enemies == null || idx - 1 >= enemies.Count) return;
                    var e = enemies[(int)idx - 1];
                    operand.EnemyCombatId = e.CombatId;
                    operand.EnemySlot = e.SlotName;
                    operand.EnemyIndex = (int)idx - 1;
                    _combatId.Text = e.CombatId?.ToString() ?? "";
                    _slot.Text = e.SlotName ?? "";
                    _enemy.Text = ((int)idx - 1).ToString();
                }
                catch { }
            };
            AddChild(_enemyPick);

            _combatId.PlaceholderText = "enemyCombatId";
            _combatId.CustomMinimumSize = new Vector2(90, 0);
            _combatId.Text = operand.EnemyCombatId?.ToString() ?? "";
            _combatId.TextChanged += t =>
            {
                operand.EnemyCombatId = uint.TryParse(t, out var v) ? v : null;
            };
            AddChild(_combatId);

            _slot.PlaceholderText = "slot";
            _slot.CustomMinimumSize = new Vector2(70, 0);
            _slot.Text = operand.EnemySlot ?? "";
            _slot.TextChanged += t => operand.EnemySlot = string.IsNullOrWhiteSpace(t) ? null : t.Trim();
            AddChild(_slot);

            AddChild(Ui.Btn("选卡", () =>
            {
                var overlay = new CardPickerOverlay(id =>
                {
                    operand.CardId = id;
                    _id.Text = id;
                });
                AddChild(overlay);
            }, 26));

            Sync();
        }

        private void Sync()
        {
            var metricMode = _kind.Selected == 1;
            var metric = _operand.Metric ?? "";
            var isPower = string.Equals(metric, "power", StringComparison.OrdinalIgnoreCase);
            var isCard = PlanMetrics.IsCardMetric(metric) ||
                         string.Equals(metric, "handCardCount", StringComparison.OrdinalIgnoreCase);
            var needsId = isPower || isCard;

            _number.Visible = !metricMode;
            _metric.Visible = metricMode;
            _scope.Visible = metricMode;
            _enemy.Visible = metricMode && string.Equals(_operand.Scope, "enemy", StringComparison.OrdinalIgnoreCase);
            _enemyPick.Visible = _enemy.Visible;
            _combatId.Visible = _enemy.Visible;
            _slot.Visible = _enemy.Visible;
            _id.Visible = metricMode && needsId;
            _id.PlaceholderText = isPower ? "powerId（如 StrengthPower）" : "cardId（如 SovereignBlade）";
        }
    }
}













