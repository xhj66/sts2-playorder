using Godot;
using PlayOrder.Core;

namespace PlayOrder.UI;

/// <summary>Edits the per-action preselection list (choices) without hand-editing JSON.</summary>
public sealed class ChoiceEditorOverlay : Control
{
    private readonly List<ChoiceSpec> _choices;
    private readonly Action<List<ChoiceSpec>> _onSave;
    private readonly VBoxContainer _rows = new();

    public ChoiceEditorOverlay(IEnumerable<ChoiceSpec> choices, Theme theme, Action<List<ChoiceSpec>> onSave)
    {
        _choices = choices.Select(c => c.Clone()).ToList();
        _onSave = onSave;
        Theme = theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.65f) };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(760, 520) };
        frame.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.07f, 0.08f, 0.10f, 0.98f), 8, 1, new Color(0.35f, 0.4f, 0.5f, 0.7f)));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        frame.AddChild(root);
        root.AddChild(Ui.Lbl("编辑预选牌（choices）", 18));
        root.AddChild(Ui.Lbl("按顺序消费；卡牌可点「选择卡牌」更换。occurrence 用于同名同状态副本。", 12, new Color(0.65f, 0.72f, 0.8f)));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 360),
        };
        root.AddChild(scroll);
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _rows.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_rows);

        var addRow = new HBoxContainer();
        addRow.AddChild(Ui.Btn("＋ 添加选牌", () =>
        {
            _choices.Add(new ChoiceSpec { FromSolver = false });
            Render();
        }));
        root.AddChild(addRow);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        buttons.AddChild(Ui.Btn("取消", QueueFree));
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        buttons.AddChild(spacer);
        buttons.AddChild(Ui.Btn("保存", () =>
        {
            _onSave(_choices);
            QueueFree();
        }, 34));
        root.AddChild(buttons);

        Render();
    }

    private void Render()
    {
        foreach (var child in _rows.GetChildren()) child.QueueFree();
        for (var i = 0; i < _choices.Count; i++)
        {
            var spec = _choices[i];
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);

            var pick = Ui.Btn(string.IsNullOrWhiteSpace(spec.Card) ? "选择卡牌" : spec.Card, () =>
            {
                var picker = new CardPickerOverlay(id =>
                {
                    spec.Card = id;
                    spec.FromSolver = false;
                    spec.Uid = null;
                    spec.UpgradeLevel = 0;
                    spec.Occurrence = 0;
                    spec.StateKey = null;
                    Render();
                });
                AddChild(picker);
            }, 30);
            pick.CustomMinimumSize = new Vector2(260, 0);
            row.AddChild(pick);

            row.AddChild(Ui.Lbl("升级", 12));
            var up = new SpinBox { MinValue = 0, MaxValue = 9, Step = 1, Value = spec.UpgradeLevel ?? 0, CustomMinimumSize = new Vector2(70, 0) };
            up.ValueChanged += v => spec.UpgradeLevel = (int)v;
            row.AddChild(up);

            row.AddChild(Ui.Lbl("occurrence", 12));
            var occ = new SpinBox { MinValue = 0, MaxValue = 99, Step = 1, Value = spec.Occurrence ?? 0, CustomMinimumSize = new Vector2(80, 0) };
            occ.ValueChanged += v => spec.Occurrence = (int)v;
            row.AddChild(occ);

            var del = Ui.Btn("×", () =>
            {
                _choices.Remove(spec);
                Render();
            }, 26);
            row.AddChild(del);
            _rows.AddChild(row);
        }
    }
}


