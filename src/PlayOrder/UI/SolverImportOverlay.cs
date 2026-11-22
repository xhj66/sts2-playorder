using Godot;
using PlayOrder.Core;
using PlayOrder.Game;


namespace PlayOrder.UI;

/// <summary>Lists CombatSolver route caches, previews the converted plan, and imports on confirm.</summary>
public sealed class SolverImportOverlay : Control
{
    private readonly Action<PlayOrderPlan> _onImport;
    private readonly ItemList _list = new();
    private readonly VBoxContainer _preview = new();
    private readonly Button _importButton;
    private List<SolverCacheEntry> _entries = new();
    private SolverImportResult? _result;

    public SolverImportOverlay(Action<PlayOrderPlan> onImport)
    {
        _onImport = onImport;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.7f) };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(1100, 620) };
        frame.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.07f, 0.08f, 0.10f, 0.98f), 8, 1, new Color(0.35f, 0.4f, 0.5f, 0.7f)));
        center.AddChild(frame);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        frame.AddChild(root);
        root.AddChild(Ui.Lbl("从 CombatSolver 导入路线", 18));
        root.AddChild(Ui.Lbl("读取 combat-solver-routes 缓存；只读，不修改求解器。", 12, new Color(0.65f, 0.72f, 0.8f)));
        root.AddChild(Ui.Lbl("注意：求解器搜索完成后才会写入缓存；正在搜索/本回合临时采用的路线可能不在列表里。", 12, new Color(0.95f, 0.75f, 0.45f)));

        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);

        _list.CustomMinimumSize = new Vector2(560, 500);
        _list.SizeFlagsVertical = SizeFlags.ExpandFill;
        _list.ItemSelected += index =>
        {
            if (index < 0 || index >= _entries.Count) return;
            LoadPreview(_entries[(int)index]);
        };
        body.AddChild(_list);

        var scroll = new PanelContainer { CustomMinimumSize = new Vector2(0, 500), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.ClipContents = true;
        scroll.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.04f, 0.05f, 0.06f, 0.8f), 6));
        body.AddChild(scroll);
        scroll.AddChild(_preview);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        root.AddChild(buttons);
        buttons.AddChild(Ui.Btn("取消", QueueFree));
        buttons.AddChild(Ui.Btn("刷新列表", RefreshList));
        buttons.AddChild(Ui.Btn("导入当前求解器路线", LoadLiveRoute));
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        buttons.AddChild(spacer);
        _importButton = Ui.Btn("导入并替换", Confirm, 34);
        _importButton.Disabled = true;
        buttons.AddChild(_importButton);

        _entries = SolverImporter.ListCaches().ToList();
        foreach (var entry in _entries) _list.AddItem(entry.Display);
        if (_entries.Count == 0)
        {
            _preview.AddChild(Ui.Lbl("没有找到 combat-solver-routes/*.json 缓存。先让 CombatSolver 完成一次搜索。", 13));
        }
        else
        {
            _list.Select(0);
            LoadPreview(_entries[0]);
        }
    }

    private void RefreshList()
    {
        _entries = SolverImporter.ListCaches().ToList();
        _list.Clear();
        foreach (var entry in _entries) _list.AddItem(entry.Display);
        _result = null;
        _importButton.Disabled = true;
        if (_entries.Count > 0)
        {
            _list.Select(0);
            LoadPreview(_entries[0]);
        }
    }
    private void LoadPreview(SolverCacheEntry entry)
    {
        _result = SolverImporter.Import(entry.Path);
        RenderPreview(entry.Path);
    }

    private void LoadLiveRoute()
    {
        if (!SolverLiveBridge.TryGetCurrentRouteJson(out var json, out var error))
        {
            _result = null;
            RenderPreview("当前求解器路线：" + error);
            return;
        }
        _result = SolverImporter.ImportText(json, "当前求解器路线");
        RenderPreview("当前求解器路线（内存）");
    }

    private void RenderPreview(string label)
    {
        foreach (var child in _preview.GetChildren()) child.QueueFree();
        _preview.AddChild(Ui.Lbl(label, 11, new Color(0.6f, 0.65f, 0.7f)));
        if (_result == null)
        {
            _importButton.Disabled = true;
            return;
        }

        if (_result.Errors.Count > 0)
        {
            foreach (var error in _result.Errors) _preview.AddChild(Ui.Lbl("错误：" + error, 12, new Color(1f, 0.55f, 0.55f)));
        }
        if (_result.Warnings.Count > 0)
        {
            foreach (var warning in _result.Warnings) _preview.AddChild(Ui.Lbl("警告：" + warning, 12, new Color(1f, 0.8f, 0.45f)));
        }

        if (_result.Plan is { } plan)
        {
            _preview.AddChild(Ui.Lbl($"转换后：{plan.Steps.Count} 个顶层步骤（IF/注释），matchMode={plan.Options.MatchMode}", 13, new Color(0.7f, 0.9f, 0.7f)));
            foreach (var step in plan.Steps.Take(30)) _preview.AddChild(Ui.Lbl(FormatStep(step), 12, new Color(0.85f, 0.85f, 0.9f)));
        }

        _importButton.Disabled = _result.Plan == null;
    }
    private static string FormatStep(PlanStep step)
    {
        if (!string.IsNullOrWhiteSpace(step.Comment)) return "// " + step.Comment;
        if (step.If != null) return $"IF turn == {(step.If.Conditions.FirstOrDefault()?.Right.Number?.ToString("0") ?? "?")}  (THEN {step.If.Then.Count} 步)";
        if (step.Loop != null) return $"LOOP ({step.Loop.Steps.Count} 步)";
        if (step.EndTurn == true) return "END TURN" + (string.IsNullOrWhiteSpace(step.Note) ? "" : "  // " + step.Note);
        if (!string.IsNullOrWhiteSpace(step.Card)) return $"{step.Card} +{step.UpgradeLevel ?? 0} occ={step.Occurrence}  // {step.Note}";
        if (!string.IsNullOrWhiteSpace(step.Potion)) return $"药水 {step.Potion} slot={step.Slot}";
        return step.Kind;
    }

    private void Confirm()
    {
        if (_result?.Plan is not { } plan) return;
        _onImport(plan);
        QueueFree();
    }
}





