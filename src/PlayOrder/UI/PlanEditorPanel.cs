using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using PlayOrder.Core;
using PlayOrder.Game;

namespace PlayOrder.UI;

public sealed class PlanEditorPanel : PanelContainer
{
    private readonly PlayOrderRoot _root;

    private readonly ItemList _browserList = new();
    private readonly VBoxContainer _seqList = new();
    private Label _countLabel = null!;
    private Label _statusLabel = null!;
    private Label _modeLabel = null!;
    private LineEdit _search = null!;
    private OptionButton _source = null!;
    private OptionButton _color = null!;
    private OptionButton _type = null!;
    private OptionButton _rarity = null!;
    private OptionButton _planCombo = null!;
    private OptionButton _planMode = null!;
    private LineEdit _planName = null!;
    private Label _planCaption = null!;
    private Button _saveAsButton = null!;
    private Button _deleteButton = null!;
    private Button _clearButton = null!;

    private string? _currentPlanName;
    private string _savedJson = "";
    private string? _pendingKey;
    private ulong _pendingUntil;
    private Button? _pendingButton;
    private string _pendingText = "";
    private string? _notice;
    private ulong _noticeUntil;
    private SettingsPanel? _settings;
    private Label? _hintLabel;
    private Button? _solverButton;
    private VBoxContainer? _seqBox;
    private ScrollContainer? _scroll;
    private Control? _execCard;
    private Control? _editCard;
    private Control? _dataCard;

    private List<PlanStep>? _selList;
    private readonly List<DropZone> _dropZones = new();
    private (List<PlanStep> Steps, PlanStep Step)? _dragSource;
    private bool _dragging;
    private int _dragDepth;
    private Label? _dragGhost;
    private Vector2 _dragStart;
    private int _selStart = -1;
    private int _selEnd = -1;

    private readonly List<Entry> _entries = new();
    private readonly Dictionary<string, string> _cardNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _potionNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _typeValues = new();
    private readonly List<string> _colorValues = new();

    public Control MoveHandle { get; private set; } = null!;

    /// <summary>可以按住拖动面板的空白区域：标题整行 + 方案条空白处（按钮自己会吃掉点击）。</summary>
    public List<Control> DragSurfaces { get; } = new();
    private PlayOrderPlan _plan = new();
    private ulong _lastLiveMsec;
    private bool _suppress;

    public PlanEditorPanel(PlayOrderRoot root)
    {
        _root = root;
        _plan = root.Store.Current;

        Theme = Ui.MakeTheme(root.Config.FontFamily);
        CustomMinimumSize = new Vector2(860, 520);
        AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.07f, 0.08f, 0.10f, 0.97f), 10, 1, new Color(0.35f, 0.4f, 0.5f, 0.7f)));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        AddChild(margin);

        var rootBox = new VBoxContainer();
        rootBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(rootBox);

        // ---------------- header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(header);
        header.MouseFilter = MouseFilterEnum.Stop;
        var titleLabel = Ui.Lbl("牌序执行器", 22);
        titleLabel.MouseFilter = MouseFilterEnum.Stop;
        titleLabel.MouseDefaultCursorShape = CursorShape.Move;
        header.AddChild(titleLabel);
        _modeLabel = Ui.Lbl("", 14, new Color(0.7f, 0.8f, 1f));
        _modeLabel.MouseFilter = MouseFilterEnum.Ignore;
        header.AddChild(_modeLabel);
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        header.AddChild(spacer);
        header.AddChild(Ui.Btn("设置", OpenSettings, 28));
        header.AddChild(Ui.Btn("关闭 (Esc)", () => _root.ClosePanel(), 28));
        MoveHandle = titleLabel;
        header.MouseDefaultCursorShape = CursorShape.Move;
        DragSurfaces.Add(header);

        // ---------------- plan bar (file management, spans full width)
        var planBar = BuildPlanBar();
        rootBox.AddChild(planBar);
        planBar.MouseDefaultCursorShape = CursorShape.Move;
        DragSurfaces.Add(planBar);

        // ---------------- body
        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 12);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        rootBox.AddChild(body);

        body.AddChild(BuildBrowser());
        body.AddChild(BuildSequence());

        // ---------------- footer
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 10);
        rootBox.AddChild(footer);
        _hintLabel = Ui.Lbl("", 12, new Color(0.6f, 0.65f, 0.72f));
        footer.AddChild(_hintLabel);
        var spacer2 = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        footer.AddChild(spacer2);
        footer.AddChild(Ui.Lbl("编辑即写入 plan.json；「保存」只更新当前方案文件", 12, new Color(0.5f, 0.56f, 0.64f)));

        RefreshHotkeyHints();
        _savedJson = PlanSerializer.Serialize(_plan);
        RefreshFilters();
        RefreshAll();
    }

    public void RefreshHotkeyHints()
    {
        if (_hintLabel == null) return;
        var config = _root.Config;
        string Name(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
        _hintLabel.Text = $"热键：{Name(config.ToggleEditor)} 开关 / {Name(config.Run)} 执行 / {Name(config.Stop)} 停止 / {Name(config.ImportClipboard)} 粘贴导入（可在「设置」里改）";
    }

    public void OpenSettings()
    {
        _settings ??= BuildSettingsOverlay();
        _settings.Open();
    }

    private SettingsPanel BuildSettingsOverlay()
    {
        var settings = new SettingsPanel(_root, this);
        AddChild(settings);
        settings.SetAnchorsPreset(LayoutPreset.FullRect);
        return settings;
    }

    private Control BuildBrowser()
    {
        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(430, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.55f,
        };
        box.AddThemeConstantOverride("separation", 6);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 6);
        box.AddChild(top);

        _source = new OptionButton();
        _source.AddItem("手牌");
        _source.AddItem("药水");
        _source.AddItem("牌库");
        _source.AddItem("抽牌堆");
        _source.AddItem("弃牌堆");
        _source.AddItem("消耗堆");
        _source.AddItem("全部卡");
        _source.Selected = 0;
        _source.ItemSelected += _ => RefreshBrowser();
        top.AddChild(_source);

        _search = new LineEdit
        {
            PlaceholderText = "搜索卡名 / id",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(200, 0),
        };
        _search.TextChanged += _ => RefreshBrowser();
        top.AddChild(_search);

        var filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 6);
        box.AddChild(filters);

        _color = new OptionButton();
        _color.ItemSelected += _ => RefreshBrowser();
        filters.AddChild(_color);

        _type = new OptionButton();
        _type.ItemSelected += _ => RefreshBrowser();
        filters.AddChild(_type);

        _rarity = new OptionButton();
        _rarity.ItemSelected += _ => RefreshBrowser();
        filters.AddChild(_rarity);

        _countLabel = Ui.Lbl("", 12, new Color(0.65f, 0.7f, 0.78f));
        filters.AddChild(_countLabel);

        _browserList.SizeFlagsVertical = SizeFlags.ExpandFill;
        _browserList.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _browserList.CustomMinimumSize = new Vector2(0, 240);
        _browserList.AllowReselect = true;
        _browserList.MaxTextLines = 1;
        _browserList.ItemActivated += index =>
        {
            if (index >= 0 && index < _entries.Count) AddStep(_entries[(int)index]);
        };
        box.AddChild(_browserList);

        return box;
    }

    private Control BuildSequence()
    {
        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(360, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.45f,
        };
        box.AddThemeConstantOverride("separation", 6);

        box.AddChild(Ui.Lbl("当前牌序", 17));

        var planModeRow = new HBoxContainer();
        planModeRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(planModeRow);
        planModeRow.AddChild(Ui.Lbl("默认匹配", 13));
        _planMode = new OptionButton();
        _planMode.AddItem("模糊");
        _planMode.AddItem("精准");
        _planMode.Selected = string.Equals(_plan.Options.MatchMode, "exact", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _planMode.ItemSelected += v =>
        {
            _plan.Options.MatchMode = v == 1 ? "exact" : "fuzzy";
            Persist();
        };
        planModeRow.AddChild(_planMode);

        _execCard = BuildExecGroup();
        box.AddChild(_execCard);
        _editCard = BuildEditGroup();
        box.AddChild(_editCard);
        _dataCard = BuildDataGroup();
        box.AddChild(_dataCard);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            CustomMinimumSize = new Vector2(0, 120),
        };
        box.AddChild(scroll);
        _scroll = scroll;

        _seqList.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _seqList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_seqList);

        _seqBox = box;
        return box;
    }

    public void DumpLayout()
    {
        Log.Info($"[layout] panel={Size}/{GetCombinedMinimumSize()} seqBox={_seqBox?.Size} exec={_execCard?.Size} edit={_editCard?.Size} data={_dataCard?.Size} scroll={_scroll?.Size} list={_seqList.Size} status={_statusLabel?.Size}");
    }

    private Control BuildEditGroup()
    {
        var card = Card("编辑步骤", out var content);
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 6);
        content.AddChild(row);

        row.AddChild(Ui.Btn("＋ 结束回合", () =>
        {
            _plan.Steps.Add(new PlanStep { EndTurn = true });
            Persist();
        }));
        row.AddChild(Ui.Btn("＋ 注释", AddCommentStep));
        row.AddChild(Ui.Btn("创建循环", CreateLoopFromSelection));
        row.AddChild(Ui.Btn("创建条件分支", CreateIfFromSelection));
        row.AddChild(Ui.Btn("开始选牌", OpenStartChoicesEditor));

        _clearButton = Ui.Btn("清空", () => ConfirmThen("clear", _clearButton, "确认清空?", () =>
        {
            _root.Store.BackupCurrent("clear");
            _plan.Steps.Clear();
            _selList = null;
            _selStart = _selEnd = -1;
            Persist();
            Notify("已清空当前牌序（清空前已备份到 plans\\_trash）。");
        }), 30);
        _clearButton.TooltipText = "清空当前牌序；需连点两次确认，清空前自动备份";
        row.AddChild(_clearButton);

        var hint = Ui.Lbl("Shift+点首尾框选，再点「创建循环」；循环 / IF 不能嵌套。", 12, new Color(0.62f, 0.68f, 0.76f));
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(260, 0);
        content.AddChild(hint);
        return card;
    }

    private Control BuildExecGroup()
    {
        var card = Card("执行", out var content);
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 8);
        row.AddThemeConstantOverride("v_separation", 6);
        content.AddChild(row);

        var start = Ui.Btn("▶ 开始执行 (F7)", () =>
        {
            SyncPlanToStore();
            _root.StartPlan();
        }, 34);
        Tone(start, new Color(0.16f, 0.42f, 0.24f, 0.95f), new Color(0.40f, 0.86f, 0.50f));
        start.TooltipText = "把当前牌序交给引擎，从第 1 步开始执行";
        row.AddChild(start);

        var stop = Ui.Btn("■ 停止 (F9)", () => _root.StopPlan(), 34);
        Tone(stop, new Color(0.44f, 0.17f, 0.19f, 0.95f), new Color(0.92f, 0.45f, 0.45f));
        stop.TooltipText = "立即停止执行（循环只在 F9、步骤失败、战斗结束时停）";
        row.AddChild(stop);

        _statusLabel = Ui.Lbl("空闲", 14, new Color(0.75f, 0.9f, 0.75f));
        _statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _statusLabel.CustomMinimumSize = new Vector2(240, 0);
        content.AddChild(_statusLabel);
        return card;
    }

    private Control BuildDataGroup()
    {
        var card = Card("导入", out var content);
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 6);
        row.AddThemeConstantOverride("v_separation", 6);
        content.AddChild(row);

        row.AddChild(Ui.Btn("导入文件…", OpenFileDialog));
        row.AddChild(Ui.Btn("粘贴导入", () => _root.ImportClipboard()));
        _solverButton = Ui.Btn("从求解器导入", OpenSolverImport);
        _solverButton.TooltipText = "把 CombatSolver 缓存的路线转成牌序";
        _solverButton.Visible = HasCombatSolver();
        row.AddChild(_solverButton);

        var hint = Ui.Lbl("复制 JSON、导出局面快照、打开牌序 / 快照目录都在标题旁的「设置」里。", 12, new Color(0.6f, 0.66f, 0.74f));
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(260, 0);
        content.AddChild(hint);
        return card;
    }

    private static PanelContainer Card(string title, out VBoxContainer content)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.10f, 0.11f, 0.14f, 0.92f), 8, 1, new Color(0.28f, 0.33f, 0.42f, 0.55f)));
        content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 4);
        content.AddChild(Ui.Lbl(title, 12, new Color(0.55f, 0.62f, 0.72f)));
        card.AddChild(content);
        return card;
    }

    private static void Tone(Button button, Color background, Color border)
    {
        button.AddThemeStyleboxOverride("normal", Ui.Box(background, 6, 1, border));
        button.AddThemeStyleboxOverride("hover", Ui.Box(background.Lightened(0.08f), 6, 1, border));
        button.AddThemeStyleboxOverride("pressed", Ui.Box(background.Darkened(0.12f), 6, 1, border));
        button.AddThemeColorOverride("font_color", new Color(0.94f, 0.97f, 0.95f));
    }

    private Control BuildPlanBar()
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.11f, 0.12f, 0.15f, 0.96f), 8, 1, new Color(0.32f, 0.38f, 0.48f, 0.7f)));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        row.MouseFilter = MouseFilterEnum.Pass;
        card.AddChild(row);

        _planCaption = Ui.Lbl("方案（未命名）", 13, new Color(0.62f, 0.7f, 0.82f));
        _planCaption.TooltipText = "当前牌序对应的方案文件；● 表示与文件不一致";
        _planCaption.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(_planCaption);

        _planCombo = new OptionButton { CustomMinimumSize = new Vector2(170, 30), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _planCombo.TooltipText = "载入已保存的方案（plans 目录）";
        _planCombo.ItemSelected += index => LoadNamed(_planCombo.GetItemText((int)index));
        row.AddChild(_planCombo);

        _planName = new LineEdit
        {
            PlaceholderText = "方案名",
            CustomMinimumSize = new Vector2(150, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _planName.TooltipText = "另存为 / 重命名使用的文件名（不含 .json）";
        row.AddChild(_planName);

        var save = Ui.Btn("保存", SaveToCurrent, 30);
        save.TooltipText = "把当前牌序写回当前方案文件；没有当前方案时按「名称」另存为";
        row.AddChild(save);

        _saveAsButton = Ui.Btn("另存为", SaveAsNew, 30);
        _saveAsButton.TooltipText = "用「名称」里的名字存成新方案；同名会要求再点一次覆盖";
        row.AddChild(_saveAsButton);

        row.AddChild(Ui.Btn("重命名", RenameCurrent, 30));
        _deleteButton = Ui.Btn("删除", () => ConfirmThen("delete", _deleteButton, "确认删除?", DeleteCurrentPlan), 30);
        _deleteButton.TooltipText = "删除当前方案文件（需连点两次；当前牌序不会丢）";
        row.AddChild(_deleteButton);

        return card;
    }

    // ------------------------------------------------------------------ plan files

    private void SaveToCurrent()
    {
        if (string.IsNullOrWhiteSpace(_currentPlanName))
        {
            SaveAsNew();
            return;
        }
        WriteNamed(_currentPlanName, "已保存到");
    }

    private void SaveAsNew()
    {
        var name = (_planName.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) name = _currentPlanName ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            Notify("先在「名称」里输入方案名，再点「保存」或「另存为」。");
            _planName.GrabFocus();
            return;
        }
        if (_root.Store.ExistsNamed(name))
        {
            ConfirmThen("overwrite", _saveAsButton, "覆盖 " + name + "?", () => WriteNamed(name, "已覆盖"));
            return;
        }
        WriteNamed(name, "已另存为");
    }

    private void WriteNamed(string name, string verb)
    {
        SyncPlanToStore();
        if (!_root.Store.SaveNamed(name, out var storedName, out var error))
        {
            Notify("保存失败：" + error);
            return;
        }
        _currentPlanName = storedName;
        _savedJson = PlanSerializer.Serialize(_plan);
        _planName.Text = storedName;
        RefreshPlanCombo();
        RefreshStatus();
        Notify($"{verb}：{storedName}.json（{_root.Store.PlansDir}）");
    }

    private void RenameCurrent()
    {
        var target = (_planName.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(_currentPlanName))
        {
            Notify("当前没有已保存的方案；先在「名称」里输入名字再点「另存为」。");
            return;
        }
        if (string.IsNullOrWhiteSpace(target) || target == _currentPlanName)
        {
            Notify("在「名称」里输入新名字，再点「重命名」。");
            return;
        }
        if (_root.Store.ExistsNamed(target))
        {
            Notify($"已经有同名方案：{target}");
            return;
        }
        if (!_root.Store.RenameNamed(_currentPlanName, target, out var error))
        {
            Notify("重命名失败：" + error);
            return;
        }
        _currentPlanName = target;
        RefreshPlanCombo();
        RefreshStatus();
        Notify($"已重命名为：{target}.json");
    }

    private void DeleteCurrentPlan()
    {
        if (string.IsNullOrWhiteSpace(_currentPlanName))
        {
            Notify("当前没有选中已保存的方案。");
            return;
        }
        var name = _currentPlanName;
        if (!_root.Store.DeleteNamed(name, out var error))
        {
            Notify("删除失败：" + error);
            return;
        }
        _currentPlanName = null;
        _savedJson = PlanSerializer.Serialize(_plan);
        RefreshPlanCombo();
        RefreshStatus();
        Notify($"已删除方案：{name}.json（已移入 plans\\_trash，可手动恢复）");
    }

    public void CopyPlanJson()
    {
        DisplayServer.ClipboardSet(PlanSerializer.Serialize(_plan));
        Log.Info("已复制牌序 JSON");
    }

    private void ConfirmThen(string key, Button button, string confirmText, Action action)
    {
        var now = Time.GetTicksMsec();
        if (_pendingKey == key && now <= _pendingUntil)
        {
            CancelConfirm();
            action();
            return;
        }
        CancelConfirm();
        _pendingKey = key;
        _pendingUntil = now + 3000;
        _pendingButton = button;
        _pendingText = button.Text;
        button.Text = confirmText;
        Notify(confirmText + "（3 秒内再点一次确认）");
    }

    private void CancelConfirm()
    {
        if (_pendingButton != null && IsInstanceValid(_pendingButton)) _pendingButton.Text = _pendingText;
        _pendingButton = null;
        _pendingKey = null;
    }

    private void TickConfirm()
    {
        if (_pendingKey == null) return;
        if (Time.GetTicksMsec() > _pendingUntil) CancelConfirm();
    }

    private bool IsDirty() => PlanSerializer.Serialize(_plan) != _savedJson;

    private void UpdatePlanCaption()
    {
        if (_planCaption == null) return;
        var name = string.IsNullOrWhiteSpace(_currentPlanName) ? "（未命名）" : _currentPlanName;
        _planCaption.Text = "方案 " + name + (IsDirty() ? " ●" : "");
        _planCaption.AddThemeColorOverride("font_color", IsDirty() ? new Color(0.95f, 0.82f, 0.45f) : new Color(0.62f, 0.7f, 0.82f));
    }

    // ------------------------------------------------------------------ data

    public void RefreshAll()
    {
        _plan = _root.Store.Current;
        if (_planMode != null)
        {
            _planMode.Selected = string.Equals(_plan.Options.MatchMode, "exact", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
        RefreshFilters();
        RefreshBrowser();
        RefreshSequence();
        RefreshPlanCombo();
        RefreshStatus();
        UpdatePlanCaption();
        if (_solverButton != null) _solverButton.Visible = HasCombatSolver();
    }

    public void RefreshStatus()
    {
        var engine = _root.Engine;
        _modeLabel.Text = $"{CombatAccess.ModeLabel}";
        var color = engine.State switch
        {
            EngineState.Failed => new Color(1f, 0.55f, 0.55f),
            EngineState.Stopped => new Color(0.9f, 0.8f, 0.5f),
            EngineState.Completed => new Color(0.6f, 0.95f, 0.6f),
            EngineState.Idle => new Color(0.7f, 0.75f, 0.8f),
            _ => new Color(0.7f, 0.85f, 1f),
        };
        var step = engine.TotalSteps > 0 ? $" · 步骤 {engine.CurrentStep}/{engine.TotalSteps}" : "";
        var loop = engine.LoopRound > 0
            ? (engine.LoopTotal > 0 ? $" · 循环 {engine.LoopRound}/{engine.LoopTotal}" : $" · 循环 {engine.LoopRound}/∞")
            : "";
        var text = engine.Status + step + loop + (engine.LastError != null ? "\n" + engine.LastError : "");
        if (!string.IsNullOrWhiteSpace(engine.LoopConditionText))
        {
            text += "\n" + engine.LoopConditionText;
        }
        if (!string.IsNullOrWhiteSpace(_root.Choice.LastStatus))
        {
            text += "\n" + _root.Choice.LastStatus;
        }
        text = text.Replace("\n\n", "\n");
        if (_notice != null)
        {
            if (Time.GetTicksMsec() > _noticeUntil) _notice = null;
            else text = _notice + "\n" + text;
        }
        _statusLabel.Text = text;
        _statusLabel.AddThemeColorOverride("font_color", color);
    }

    public void GrabSearchFocus() => _search.GrabFocus();

    public void OnPlanImported(string message)
    {
        Notify(message);
        RefreshAll();
    }

    public void TickLive()
    {
        TickDrag();
        TickConfirm();
        _settings?.Tick();
        var now = Time.GetTicksMsec();
        if (now - _lastLiveMsec < 500) return;
        _lastLiveMsec = now;
        RefreshStatus();
        UpdatePlanCaption();
        if (_source.Selected == 0 && !_root.Engine.IsRunning)
        {
            RefreshBrowser();
        }
    }

    public void SyncPlanToStore()
    {
        _root.Store.Current = _plan;
        _root.Store.SaveCurrent();
    }

    private void Persist()
    {
        SyncPlanToStore();
        RefreshSequence();
        RefreshStatus();
    }

    private void RefreshFilters()
    {
        _suppress = true;
        try
        {
            _color.Clear();
            _colorValues.Clear();
            _colorValues.Add("");
            _color.AddItem("全部颜色");
            try
            {
                foreach (var pool in ModelDb.AllCardPools)
                {
                    var title = pool.Title;
                    if (_colorValues.Contains(title)) continue;
                    _colorValues.Add(title);
                    _color.AddItem(title);
                }
            }
            catch
            {
                // ignore
            }
            _color.Selected = 0;

            _type.Clear();
            _typeValues.Clear();
            _typeValues.Add("");
            _type.AddItem("全部类型");
            foreach (var (label, value) in new[]
                     {
                         ("攻击", "Attack"), ("技能", "Skill"), ("能力", "Power"),
                         ("状态", "Status"), ("诅咒", "Curse"), ("任务", "Quest"),
                     })
            {
                _typeValues.Add(value);
                _type.AddItem(label);
            }
            _type.Selected = 0;

            _rarity.Clear();
            _rarity.AddItem("全部稀有度");
            foreach (var r in new[] { "Basic", "Common", "Uncommon", "Rare", "Special", "Curse" })
            {
                _rarity.AddItem(r);
            }
            _rarity.Selected = 0;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void RefreshBrowser()
    {
        if (_suppress) return;

        foreach (var child in _browserList.GetChildren()) child.QueueFree();
        _browserList.Clear();
        _entries.Clear();

        var source = _source.Selected;
        var query = _search.Text.Trim();
        var colorFilter = _color.Selected >= 0 && _color.Selected < _colorValues.Count ? _colorValues[_color.Selected] : "";
        var typeFilter = _type.Selected >= 0 && _type.Selected < _typeValues.Count ? _typeValues[_type.Selected] : "";
        var rarityFilter = _rarity.Selected > 0 ? _rarity.GetItemText(_rarity.Selected) : "";

        if (source == 1)
        {
            AddPotionEntries();
        }
        else
        {
            AddCardEntries(source, query, colorFilter, typeFilter, rarityFilter);
        }

        _countLabel.Text = $"{_entries.Count} 项";
        foreach (var entry in _entries)
        {
            var index = _browserList.AddItem(entry.Display);
            _browserList.SetItemCustomFgColor(index, entry.Color);
            _browserList.SetItemTooltipEnabled(index, true);
            _browserList.SetItemTooltip(index, entry.Tooltip);
        }
    }

    private void AddPotionEntries()
    {
        var player = CombatAccess.LocalPlayer;
        if (player == null)
        {
            _countLabel.Text = "不在战斗中";
            return;
        }

        var slots = player.PotionSlots;
        for (var i = 0; i < slots.Count; i++)
        {
            var potion = slots[i];
            if (potion == null) continue;
            var name = potion.Title.GetFormattedText();
            _potionNames[potion.Id.Entry] = name;
            _entries.Add(new Entry
            {
                Kind = "potion",
                PotionId = potion.Id.Entry,
                Slot = i,
                Display = $"[{i}] {name} · {potion.TargetType}",
                Tooltip = $"{name}\n{potion.Id.Entry}\n目标类型：{potion.TargetType}\n用法：{potion.Usage}",
                Color = new Color(0.95f, 0.85f, 0.55f),
                RequiresTarget = potion.TargetType is TargetType.AnyEnemy,
            });
        }
    }

    private void AddCardEntries(int source, string query, string colorFilter, string typeFilter, string rarityFilter)
    {
        IEnumerable<CardModel> cards;
        try
        {
            cards = source switch
            {
                0 => CombatAccess.Pcs?.Hand.Cards ?? (IReadOnlyList<CardModel>)Array.Empty<CardModel>(),
                2 => GetDeckCards(),
                3 => GetDrawPileCards(),
                4 => GetDiscardPileCards(),
                5 => GetExhaustPileCards(),
                _ => ModelDb.AllCards,
            };
        }
        catch (Exception ex)
        {
            Log.Warn($"读取卡池失败：{ex.Message}");
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards)
        {
            var id = card.Id.Entry;
            // Hand/pile copies must stay distinct (base vs upgraded, different uid).
            if (source == 6 && !seen.Add(id)) continue;
            _cardNames[id] = StripPlus(card.Title);

            if (query.Length > 0 &&
                !card.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var poolTitle = SafePoolTitle(card);
            if (colorFilter.Length > 0 && !string.Equals(poolTitle, colorFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (typeFilter.Length > 0 && !string.Equals(card.Type.ToString(), typeFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (rarityFilter.Length > 0 && !string.Equals(card.Rarity.ToString(), rarityFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_entries.Count >= 200) break;

            var kind = "card";
            var uid = source is 0 or 2 or 3 or 4 or 5 ? CardResolver.GetUid(card) : null;
            var canPlay = source is 2 or 3 or 4 or 5 || CardResolver.TryCanPlay(card, out _);
            var upgrade = card.IsUpgraded ? "+" : "";
            var cost = CardResolver.DisplayCost(card);
            var color = Ui.PoolColor(SafePoolColor(card));

            _entries.Add(new Entry
            {
                Kind = kind,
                CardId = id,
                Card = card,
                Uid = uid,
                Display = $"[{cost}] {StripPlus(card.Title)}{upgrade} · {card.Type}",
                Tooltip = $"{StripPlus(card.Title)}{upgrade}\n{id}\n类型：{card.Type}  稀有度：{card.Rarity}  颜色：{poolTitle}\n目标：{card.TargetType}" +
                          (source == 0 && !canPlay ? "\n（当前不可打出）" : ""),
                Color = color,
                RequiresTarget = card.TargetType is TargetType.AnyEnemy or TargetType.AnyAlly,
                CanPlay = canPlay,
            });
        }

        if (source == 0 && CombatAccess.Pcs == null)
        {
            _countLabel.Text = "不在战斗中";
        }
    }

    private IEnumerable<CardModel> GetDeckCards()
    {
        var player = CombatAccess.LocalPlayer;
        var result = new List<CardModel>();
        if (player != null) result.AddRange(player.Deck.Cards);
        var pcs = CombatAccess.Pcs;
        if (pcs != null)
        {
            result.AddRange(pcs.DrawPile.Cards);
            result.AddRange(pcs.DiscardPile.Cards);
            result.AddRange(pcs.ExhaustPile.Cards);
        }
        return result;
    }

    private IEnumerable<CardModel> GetDrawPileCards()
        => CombatAccess.Pcs?.DrawPile.Cards ?? Array.Empty<CardModel>();

    private IEnumerable<CardModel> GetDiscardPileCards()
        => CombatAccess.Pcs?.DiscardPile.Cards ?? Array.Empty<CardModel>();

    private IEnumerable<CardModel> GetExhaustPileCards()
        => CombatAccess.Pcs?.ExhaustPile.Cards ?? Array.Empty<CardModel>();

    private static string SafePoolTitle(CardModel card)
    {
        try
        {
            return card.Pool.Title;
        }
        catch
        {
            return "?";
        }
    }

    private static Color SafePoolColor(CardModel card)
    {
        try
        {
            return card.Pool.DeckEntryCardColor;
        }
        catch
        {
            return new Color(0.8f, 0.8f, 0.85f);
        }
    }

    private void AddStep(Entry entry)
    {
        var step = new PlanStep();
        if (entry.Kind == "potion")
        {
            step.Potion = entry.PotionId;
            step.Slot = entry.Slot;
        }
        else
        {
            if (entry.CardId == null) return;
            step.Card = entry.CardId;
            step.Uid = entry.Uid;
            step.UpgradeLevel = entry.Card?.CurrentUpgradeLevel ?? 0;
            if (entry.RequiresTarget && CombatAccess.AliveEnemies.Count > 1)
            {
                Notify($"已加入「{entry.Card?.Title ?? entry.CardId}」：多敌人战斗，请在右侧为它选择目标。");
            }
        }

        _plan.Steps.Add(step);
        Notify($"已加入第 {_plan.Steps.Count} 步。需要选牌时点该行的「选牌」按钮。");
        Persist();
    }

    private void RefreshSequence()
    {
        _dropZones.Clear();
        _dragSource = null;
        if (_dragging) { _dragging = false; _dragGhost?.QueueFree(); _dragGhost = null; }
        foreach (var child in _seqList.GetChildren()) child.QueueFree();

        if (_plan.Steps.Count == 0)
        {
            _seqList.AddChild(Ui.Lbl("（空）从左侧点选卡牌/药水加入牌序。", 13, new Color(0.6f, 0.65f, 0.7f)));
            return;
        }

        RenderSteps(_plan.Steps, _seqList, 0);
    }

    private void RenderSteps(List<PlanStep> steps, VBoxContainer parent, int depth)
    {
        var zone = new DropZone(steps, parent, depth);
        _dropZones.Add(zone);
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (!string.IsNullOrWhiteSpace(step.Comment))
            {
                parent.AddChild(BuildCommentRow(steps, i, step, depth));
                zone.Rows.Add((parent.GetChild(parent.GetChildCount() - 1) as Control ?? parent, i));
                continue;
            }
            if (step.Loop != null)
            {
                var loopRow = BuildLoopRow(steps, i, step.Loop, depth);
                parent.AddChild(loopRow);
                zone.Rows.Add((loopRow, i));
                continue;
            }
            if (step.If != null)
            {
                var ifRow = BuildIfRow(steps, i, step.If, depth);
                parent.AddChild(ifRow);
                zone.Rows.Add((ifRow, i));
                continue;
            }

            var index = i;
            var row = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            var selected = depth == 0 && ReferenceEquals(_selList, steps) &&
                           index >= Math.Min(_selStart, _selEnd) && index <= Math.Max(_selStart, _selEnd) &&
                           _selStart >= 0;
            row.AddThemeStyleboxOverride("panel", Ui.Box(
                selected ? new Color(0.18f, 0.30f, 0.48f, 0.75f) : new Color(0, 0, 0, 0), 4));

            AttachDrag(row, steps, step, depth);

            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 4);
            row.AddChild(line);
            AttachDrag(line, steps, step, depth);
            var handle = Ui.Btn("⣿", () => { }, 26);
            handle.TooltipText = "按住拖动";
            handle.ButtonDown += () => BeginDrag(steps, step, depth);
            line.AddChild(handle);
            if (depth > 0)
            {
                line.AddChild(Ui.Btn("移出", () => MoveOut(step), 26));
            }

            var kindText = step.Kind switch
            {
                "card" => "卡",
                "potion" => "药",
                "discardPotion" => "丢",
                "endTurn" => "回合",
                "chooseCard" => "选牌",
                _ => "?",
            };
            var indexLabel = Ui.Lbl($"{new string(' ', depth * 2)}{i + 1,2}.", 13, new Color(0.6f, 0.65f, 0.75f));
            indexLabel.MouseFilter = MouseFilterEnum.Ignore;
            line.AddChild(indexLabel);
            var kindLabel = Ui.Lbl($"[{kindText}]", 12, new Color(0.7f, 0.8f, 1f));
            kindLabel.MouseFilter = MouseFilterEnum.Ignore;
            line.AddChild(kindLabel);

            var nameLabel = Ui.Lbl(StepName(step), 14);
            nameLabel.MouseFilter = MouseFilterEnum.Ignore;
            nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nameLabel.TooltipText = StepTooltip(step);
            line.AddChild(nameLabel);
            if (step.Kind is "card" or "potion" or "endTurn")
            {
                var choiceCount = step.Choices?.Count ?? 0;
                var choiceButton = Ui.Btn($"选牌({choiceCount})", () => OpenChoiceEditor(step), 26);
                choiceButton.TooltipText = choiceCount == 0
                    ? "没有预选；点击添加"
                    : "预选：" + string.Join("、", step.Choices!.Select(c => WithUpgrade(CachedCardName(c.Card), c.UpgradeLevel)));
                line.AddChild(choiceButton);
            }

            if (NeedsTargetOption(step))
            {
                var target = new OptionButton { CustomMinimumSize = new Vector2(150, 28) };
                target.AddItem("自动目标");
                var enemies = CombatAccess.AliveEnemies;
                for (var e = 0; e < enemies.Count; e++)
                {
                    target.AddItem($"#{e} {enemies[e].Name} {enemies[e].CurrentHp}/{enemies[e].MaxHp}");
                }
                target.Selected = TargetSelection(step, enemies);
                target.ItemSelected += value =>
                {
                    var s = (int)value;
                    step.Target = s <= 0 ? null : new TargetSpec { Index = s - 1 };
                    Persist();
                };
                line.AddChild(target);
            }

            var match = new OptionButton { CustomMinimumSize = new Vector2(70, 26) };
            match.AddItem("继承");
            match.AddItem("模糊");
            match.AddItem("精准");
            match.Selected = step.Match switch { "exact" => 2, "fuzzy" => 1, _ => 0 };
            match.ItemSelected += v =>
            {
                step.Match = (int)v switch { 2 => "exact", 1 => "fuzzy", _ => null };
                Persist();
            };
            line.AddChild(match);
            var note = new LineEdit
            {
                Text = step.Note ?? "",
                PlaceholderText = "行尾注释",
                CustomMinimumSize = new Vector2(120, 26),
                TooltipText = "行尾注释（回车保存）",
            };
            note.TextSubmitted += text => { step.Note = string.IsNullOrWhiteSpace(text) ? null : text.Trim(); Persist(); };
            line.AddChild(note);
            line.AddChild(Ui.Btn("↑", () => MoveStep(steps, index, -1), 26));
            line.AddChild(Ui.Btn("↓", () => MoveStep(steps, index, 1), 26));
            line.AddChild(Ui.Btn("×", () => DeleteStep(steps, index), 26));

            parent.AddChild(row);
            zone.Rows.Add((row, index));
        }
    }

    private Control BuildLoopRow(List<PlanStep> steps, int index, LoopSpec loop, int depth)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.10f, 0.14f, 0.20f, 0.95f), 6, 1,
            new Color(0.35f, 0.55f, 0.75f, 0.6f)));

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 4);
        box.AddChild(header);
        AttachDrag(header, steps, steps[index], depth);
        var loopHandle = Ui.Btn("⣿", () => { }, 26);
        loopHandle.TooltipText = "按住拖动循环";
        loopHandle.ButtonDown += () => BeginDrag(steps, steps[index], depth);
        header.AddChild(loopHandle);
        _dropZones.Add(new DropZone(loop.Steps, header, depth + 1));
        var loopTitle = Ui.Lbl($"🔁 循环 #{index + 1}（{LoopSummary(loop)}）", 15, new Color(0.75f, 0.9f, 1f));
        loopTitle.MouseFilter = MouseFilterEnum.Ignore;
        header.AddChild(loopTitle);
        var loopMatch = new OptionButton { CustomMinimumSize = new Vector2(70, 26) };
        loopMatch.AddItem("继承");
        loopMatch.AddItem("模糊");
        loopMatch.AddItem("精准");
        loopMatch.Selected = loop.MatchMode switch { "exact" => 2, "fuzzy" => 1, _ => 0 };
        loopMatch.ItemSelected += v =>
        {
            loop.MatchMode = (int)v switch { 2 => "exact", 1 => "fuzzy", _ => null };
            Persist();
        };
        header.AddChild(loopMatch);
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddChild(spacer);
        header.AddChild(Ui.Btn("收纳选中", () => MoveSelectionInto(loop.Steps), 26));
        header.AddChild(Ui.Btn("编辑", () => OpenLoopEditor(loop), 26));
        header.AddChild(Ui.Btn("解散", () => DissolveLoop(steps, index), 26));
        header.AddChild(Ui.Btn("↑", () => MoveStep(steps, index, -1), 26));
        header.AddChild(Ui.Btn("↓", () => MoveStep(steps, index, 1), 26));
        header.AddChild(Ui.Btn("×", () => DeleteStep(steps, index), 26));

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 2);
        box.AddChild(body);
        RenderSteps(loop.Steps, body, depth + 1);

        return panel;
    }

    private static string LoopSummary(LoopSpec loop)
    {
        if (string.Equals(loop.Mode, "count", StringComparison.OrdinalIgnoreCase))
        {
            return loop.Count == 0 ? "次数：无限" : $"次数：{loop.Count}";
        }
        return $"条件：{loop.Conditions.Count} 个";
    }

    private void SelectRow(List<PlanStep> steps, int index, bool refresh = true)
    {
        if (!ReferenceEquals(_selList, steps) || _selStart < 0)
        {
            _selList = steps;
            _selStart = index;
            _selEnd = index;
        }
        else if (Input.IsKeyPressed(Key.Shift))
        {
            _selEnd = index;
        }
        else
        {
            _selStart = index;
            _selEnd = index;
        }
        if (refresh) RefreshSequence();
    }

    private void CreateLoopFromSelection()
    {
        if (_selList == null || !ReferenceEquals(_selList, _plan.Steps) || _selStart < 0)
        {
            Notify("先 Shift+点击步骤首尾选一个连续区间。");
            return;
        }

        var start = Math.Min(_selStart, _selEnd);
        var end = Math.Max(_selStart, _selEnd);
        if (start < 0 || end >= _plan.Steps.Count) return;

        for (var i = start; i <= end; i++)
        {
            if (_plan.Steps[i].Loop != null)
            {
                Notify("选中的区间里有循环，不能嵌套循环。");
                return;
            }
        }

        var body = _plan.Steps.GetRange(start, end - start + 1);
        _plan.Steps.RemoveRange(start, body.Count);
        _plan.Steps.Insert(start, new PlanStep
        {
            Loop = new LoopSpec { Mode = "count", Count = 10, Steps = body },
        });
        _selStart = _selEnd = -1;
        Notify("已创建循环：默认 10 次，点循环上的「编辑」改条件。");
        Persist();
    }

    private void DissolveLoop(List<PlanStep> steps, int index)
    {
        if (index < 0 || index >= steps.Count || steps[index].Loop == null) return;
        var loop = steps[index].Loop!;
        steps.RemoveAt(index);
        steps.InsertRange(index, loop.Steps);
        Persist();
    }

    private void MoveStep(List<PlanStep> steps, int index, int delta)
    {
        var target = index + delta;
        if (target < 0 || target >= steps.Count) return;
        (steps[index], steps[target]) = (steps[target], steps[index]);
        Persist();
    }

    private void DeleteStep(List<PlanStep> steps, int index)
    {
        if (index < 0 || index >= steps.Count) return;
        steps.RemoveAt(index);
        Persist();
    }

    private void OpenLoopEditor(LoopSpec loop)
    {
        var editor = new LoopEditorWindow(loop, Theme);
        _root.AddChild(editor);
        editor.Saved += () =>
        {
            Notify("循环已更新。");
            Persist();
        };
    }


    private static bool HasCombatSolver()
    {
        try
        {
            // ModManager.Mods 里包含「已发现但被禁用」的模组，不能用来判断是否可用；
            // 被禁用的模组不会加载程序集，所以直接看进程里有没有 CombatSolver 程序集。
            return AppDomain.CurrentDomain.GetAssemblies().Any(a =>
                string.Equals(a.GetName().Name, "CombatSolver", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    private void AddCommentStep()
    {
        _plan.Steps.Add(new PlanStep { Comment = "注释" });
        Persist();
    }

    private Control BuildCommentRow(List<PlanStep> steps, int index, PlanStep step, int depth)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        row.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.10f, 0.12f, 0.10f, 0.65f), 4));
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 4);
        row.AddChild(line);
        line.AddChild(Ui.Lbl($"{new string(' ', depth * 2)}注", 13, new Color(0.7f, 0.8f, 0.6f)));
        var edit = new LineEdit
        {
            Text = step.Comment ?? "",
            CustomMinimumSize = new Vector2(380, 27),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        edit.TextSubmitted += text => { step.Comment = string.IsNullOrWhiteSpace(text) ? "注释" : text.Trim(); Persist(); };
        line.AddChild(edit);
        line.AddChild(Ui.Btn("↑", () => MoveStep(steps, index, -1), 26));
        line.AddChild(Ui.Btn("↓", () => MoveStep(steps, index, 1), 26));
        line.AddChild(Ui.Btn("×", () => DeleteStep(steps, index), 26));
        return row;
    }

    private void OpenStartChoicesEditor()
    {
        var editor = new ChoiceEditorOverlay(_plan.StartChoices, Theme, list =>
        {
            _plan.StartChoices = list;
            Persist();
        });
        _root.AddChild(editor);
    }
    private void OpenChoiceEditor(PlanStep step)
    {
        var editor = new ChoiceEditorOverlay(step.Choices ?? new List<ChoiceSpec>(), Theme, list =>
        {
            step.Choices = list.Count > 0 ? list : null;
            Persist();
        });
        _root.AddChild(editor);
    }
    private void OpenSolverImport()
    {
        var overlay = new SolverImportOverlay(plan =>
        {
            _root.Store.Current = plan;
            _root.Store.SaveCurrent();
            RefreshAll();
        });
        _root.AddChild(overlay);
    }

    private void ApplySolverPlan(PlayOrderPlan plan)
    {
        _root.Store.Current = plan;
        _root.Store.SaveCurrent();
        RefreshAll();
    }
    private void CreateIfFromSelection()
    {
        if (_selList == null || !ReferenceEquals(_selList, _plan.Steps) || _selStart < 0)
        {
            Notify("先 Shift+点击步骤首尾选一个连续区间。");
            return;
        }

        var start = Math.Min(_selStart, _selEnd);
        var end = Math.Max(_selStart, _selEnd);
        if (start < 0 || end >= _plan.Steps.Count) return;
        for (var i = start; i <= end; i++)
        {
            if (_plan.Steps[i].If != null)
            {
                Notify("选中的区间里有 IF，不能嵌套 IF。");
                return;
            }
        }

        var body = _plan.Steps.GetRange(start, end - start + 1);
        _plan.Steps.RemoveRange(start, body.Count);
        _plan.Steps.Insert(start, new PlanStep
        {
            If = new IfSpec
            {
                Conditions = new List<LoopCondition>
                {
                    new()
                    {
                        Left = new ConditionOperand { Kind = "metric", Metric = "hp", Scope = "self" },
                        Op = ">=",
                        Right = new ConditionOperand { Kind = "metric", Metric = "maxHp", Scope = "self" },
                    },
                },
                Then = body,
                Else = new List<PlanStep>(),
            },
        });
        _selStart = _selEnd = -1;
        Notify("已创建 IF：点「编辑条件」改条件，点「添加 ELSE」加否则分支。");
        Persist();
    }

    private Control BuildIfRow(List<PlanStep> steps, int index, IfSpec ifSpec, int depth)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.12f, 0.10f, 0.16f, 0.95f), 6, 1,
            new Color(0.65f, 0.45f, 0.8f, 0.6f)));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 4);
        box.AddChild(header);
        AttachDrag(header, steps, steps[index], depth);
        var ifHandle = Ui.Btn("⣿", () => { }, 26);
        ifHandle.TooltipText = "按住拖动 IF";
        ifHandle.ButtonDown += () => BeginDrag(steps, steps[index], depth);
        header.AddChild(ifHandle);
        _dropZones.Add(new DropZone(ifSpec.Then, header, depth + 1));
        var ifTitle = Ui.Lbl($"❓ IF #{index + 1}（{ifSpec.Conditions.Count} 个条件）", 15, new Color(0.85f, 0.75f, 1f));
        ifTitle.MouseFilter = MouseFilterEnum.Ignore;
        header.AddChild(ifTitle);
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddChild(spacer);
        header.AddChild(Ui.Btn("收纳选中", () => MoveSelectionInto(ifSpec.Then), 26));
        header.AddChild(Ui.Btn("编辑条件", () => OpenIfEditor(ifSpec), 26));
        header.AddChild(Ui.Btn("添加 ELSE", () => { if (ifSpec.Else.Count == 0) ifSpec.Else.Add(new PlanStep { EndTurn = true }); Persist(); }, 26));
        header.AddChild(Ui.Btn("↑", () => MoveStep(steps, index, -1), 26));
        header.AddChild(Ui.Btn("↓", () => MoveStep(steps, index, 1), 26));
        header.AddChild(Ui.Btn("×", () => DeleteStep(steps, index), 26));

        box.AddChild(Ui.Lbl("THEN", 12, new Color(0.7f, 0.9f, 0.7f)));
        var thenBox = new VBoxContainer();
        thenBox.AddThemeConstantOverride("separation", 2);
        box.AddChild(thenBox);
        RenderSteps(ifSpec.Then, thenBox, depth + 1);

        if (ifSpec.Else.Count > 0)
        {
            box.AddChild(Ui.Lbl("ELSE", 12, new Color(0.9f, 0.75f, 0.5f)));
            var elseBox = new VBoxContainer();
            elseBox.AddThemeConstantOverride("separation", 2);
            box.AddChild(elseBox);
            RenderSteps(ifSpec.Else, elseBox, depth + 1);
        }

        return panel;
    }

    private void OpenIfEditor(IfSpec ifSpec)
    {
        var tmp = new LoopSpec { Mode = "conditions", Conditions = ifSpec.Conditions, Steps = ifSpec.Then };
        var editor = new LoopEditorWindow(tmp, Theme, conditionsOnly: true);
        _root.AddChild(editor);
        editor.Saved += () =>
        {
            ifSpec.Conditions = tmp.Conditions;
            Notify("IF 条件已更新。");
            Persist();
        };
    }
    private void MoveSelectionInto(List<PlanStep> target)
    {
        if (_selList == null || !ReferenceEquals(_selList, _plan.Steps) || _selStart < 0)
        {
            Notify("先在顶层 Shift+点击选中要移入的连续步骤。");
            return;
        }
        var start = Math.Min(_selStart, _selEnd);
        var end = Math.Max(_selStart, _selEnd);
        if (start < 0 || end >= _plan.Steps.Count) return;
        var moving = _plan.Steps.GetRange(start, end - start + 1);
        if (moving.Any(s => IsDescendant(s, target)))
        {
            Notify("不能把容器移进它自己的内部。");
            return;
        }
        if (moving.Any(s => s.Loop != null) && ListInsideLoop(_plan.Steps, target) ||
            moving.Any(s => s.If != null) && ListInsideIf(_plan.Steps, target))
        {
            Notify("循环不能嵌套循环，IF 不能嵌套 IF。");
            return;
        }
        _plan.Steps.RemoveRange(start, moving.Count);
        target.AddRange(moving);
        _selStart = _selEnd = -1;
        Notify("已移入容器。");
        Persist();
    }

    private void MoveOut(PlanStep step)
    {
        var parent = FindParentList(_plan.Steps, step);
        if (parent == null || ReferenceEquals(parent, _plan.Steps)) return;
        parent.Remove(step);
        _plan.Steps.Add(step);
        Notify("已移出到顶层。");
        Persist();
    }

    private bool IsLoopBody(List<PlanStep> list) => AnyLoopBody(_plan.Steps, list);

    private bool IsIfThen(List<PlanStep> list) => AnyIfThen(_plan.Steps, list);

    private static bool AnyLoopBody(List<PlanStep> steps, List<PlanStep> target)
    {
        foreach (var step in steps)
        {
            if (step.Loop != null)
            {
                if (ReferenceEquals(step.Loop.Steps, target) || AnyLoopBody(step.Loop.Steps, target)) return true;
            }
            if (step.If != null && (AnyLoopBody(step.If.Then, target) || AnyLoopBody(step.If.Else, target))) return true;
        }
        return false;
    }

    private static bool AnyIfThen(List<PlanStep> steps, List<PlanStep> target)
    {
        foreach (var step in steps)
        {
            if (step.If != null)
            {
                if (ReferenceEquals(step.If.Then, target) || AnyIfThen(step.If.Then, target) || AnyIfThen(step.If.Else, target)) return true;
            }
            if (step.Loop != null && AnyIfThen(step.Loop.Steps, target)) return true;
        }
        return false;
    }
    private static List<PlanStep>? FindParentList(List<PlanStep> steps, PlanStep target)
    {
        if (steps.Contains(target)) return steps;
        foreach (var step in steps)
        {
            if (step.Loop != null)
            {
                var found = FindParentList(step.Loop.Steps, target);
                if (found != null) return found;
            }
            if (step.If != null)
            {
                var found = FindParentList(step.If.Then, target) ?? FindParentList(step.If.Else, target);
                if (found != null) return found;
            }
        }
        return null;
    }
    private void BeginDrag(List<PlanStep> steps, PlanStep step, int depth)
    {
        _dragSource = (steps, step);
        _dragStart = GetGlobalMousePosition();
        _dragDepth = depth;
        var index = steps.IndexOf(step);
        if (depth == 0 && index >= 0) SelectRow(steps, index, refresh: false);
    }
    private void AttachDrag(Control control, List<PlanStep> steps, PlanStep step, int depth)
    {
        control.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                BeginDrag(steps, step, depth);
            }
        };
    }
    private void TickDrag()
    {
        if (_dragSource is not { } source) return;
        var mouse = GetGlobalMousePosition();
        if (Input.IsMouseButtonPressed(MouseButton.Left))
        {
            if (!_dragging && (mouse - _dragStart).Length() > 12)
            {
                _dragging = true;
                Log.Info("drag ghost created");
                _dragGhost = new Label { Text = StepName(source.Step), MouseFilter = MouseFilterEnum.Ignore };
                _dragGhost.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.7f));
                _dragGhost.AddThemeFontSizeOverride("font_size", 16);
                _dragGhost.ZIndex = 200;
                Theme?.GetType();
                _root.AddChild(_dragGhost);
            }
            if (_dragging && _dragGhost != null)
            {
                _dragGhost.GlobalPosition = mouse + new Vector2(14, 14);
            }
            return;
        }

        if (_dragging) DropAt(mouse);
        else if (_dragDepth == 0) RefreshSequence();
        _dragging = false;
        _dragGhost?.QueueFree();
        _dragGhost = null;
        _dragSource = null;
    }

    private void DropAt(Vector2 mouse)
    {
        if (_dragSource is not { } source) return;
        var srcList = source.Steps;
        var sourceIndex = srcList.IndexOf(source.Step);
        if (sourceIndex < 0)
        {
            var parent = FindParentList(_plan.Steps, source.Step);
            if (parent != null)
            {
                srcList = parent;
                sourceIndex = parent.IndexOf(source.Step);
            }
        }
        if (sourceIndex < 0)
        {
            Log.Warn("drop: 找不到拖拽步骤的父列表");
            return;
        }
        var step = source.Step;

        DropZone? target = null;
        for (var i = _dropZones.Count - 1; i >= 0; i--)
        {
            var zone = _dropZones[i];
            if (!zone.Container.IsVisibleInTree()) continue;
            if (zone.Container.GetGlobalRect().HasPoint(mouse))
            {
                target = zone;
                break;
            }
        }
        Log.Info($"drop at {mouse} target={(target == null ? "null" : target.Steps.Count.ToString())}");
        if (target == null) return;

        var can = CanDrop(step, target.Steps);
        Log.Info($"drop can={can}");
        if (!can)
        {
            Notify("不能把循环放进循环体、不能把 IF 放进 IF 分支、也不能把容器放进自己内部。");
            return;
        }

        var insert = target.Steps.Count;
        foreach (var (row, index) in target.Rows)
        {
            var rect = row.GetGlobalRect();
            if (mouse.Y < rect.Position.Y + rect.Size.Y / 2f)
            {
                insert = index;
                break;
            }
        }

        if (srcList.Count == 1 && IsLoopBody(srcList))
        {
            Notify("循环体不能为空；请先往循环里放别的步骤。");
            return;
        }
        if (srcList.Count == 1 && IsIfThen(srcList))
        {
            Notify("IF 的 THEN 不能为空；请先往 THEN 里放别的步骤。");
            return;
        }
        var sameList = ReferenceEquals(srcList, target.Steps);
        Log.Info($"drop src={srcList.Count}/{sourceIndex} target={target.Steps.Count} insert={insert} same={sameList}");
        srcList.RemoveAt(sourceIndex);
        if (sameList && insert > sourceIndex) insert--;
        insert = Math.Clamp(insert, 0, target.Steps.Count);
        target.Steps.Insert(insert, step);
        Notify("已移动步骤。");
        Persist();
    }

    private bool CanDrop(PlanStep step, List<PlanStep> target)
    {
        if (IsDescendant(step, target)) return false;
        if (step.Loop != null && ListInsideLoop(_plan.Steps, target)) return false;
        if (step.If != null && ListInsideIf(_plan.Steps, target)) return false;
        return true;
    }

    private static bool IsDescendant(PlanStep step, List<PlanStep> target)
    {
        if (step.Loop != null)
        {
            if (ReferenceEquals(step.Loop.Steps, target)) return true;
            return step.Loop.Steps.Any(s => IsDescendant(s, target));
        }
        if (step.If != null)
        {
            if (ReferenceEquals(step.If.Then, target) || ReferenceEquals(step.If.Else, target)) return true;
            return step.If.Then.Any(s => IsDescendant(s, target)) || step.If.Else.Any(s => IsDescendant(s, target));
        }
        return false;
    }

    private static bool ListInsideLoop(List<PlanStep> steps, List<PlanStep> target)
    {
        foreach (var step in steps)
        {
            if (step.Loop != null)
            {
                if (ReferenceEquals(step.Loop.Steps, target) || step.Loop.Steps.Any(s => ListInsideLoop(new List<PlanStep> { s }, target))) return true;
            }
            if (step.If != null)
            {
                if (ListInsideLoop(step.If.Then, target) || ListInsideLoop(step.If.Else, target)) return true;
            }
        }
        return false;
    }

    private static bool ListInsideIf(List<PlanStep> steps, List<PlanStep> target)
    {
        foreach (var step in steps)
        {
            if (step.If != null)
            {
                if (ReferenceEquals(step.If.Then, target) || ReferenceEquals(step.If.Else, target)) return true;
                if (ListInsideIf(step.If.Then, target) || ListInsideIf(step.If.Else, target)) return true;
            }
            if (step.Loop != null && ListInsideIf(step.Loop.Steps, target)) return true;
        }
        return false;
    }

    private sealed class DropZone
    {
        public DropZone(List<PlanStep> steps, Control container, int depth)
        {
            Steps = steps;
            Container = container;
            Depth = depth;
        }

        public List<PlanStep> Steps { get; }
        public Control Container { get; }
        public int Depth { get; }
        public List<(Control Row, int Index)> Rows { get; } = new();
    }
    private string StepName(PlanStep step)
    {
        return step.Kind switch
        {
            "card" => WithUpgrade(CachedCardName(step.Card), step),
            "potion" => $"使用 {CachedPotionName(step.Potion)}" + (step.Slot.HasValue ? $"（槽 {step.Slot}）" : ""),
            "discardPotion" => "丢弃 " + CachedPotionName(step.Potion),
            "endTurn" => "结束回合",
            "chooseCard" => "预装选牌：" + WithUpgrade(CachedCardName(step.ChooseCard), step),
            _ => step.Kind,
        };
    }

    private string StepTooltip(PlanStep step)
    {
        var target = step.Target == null
            ? "目标：自动"
            : step.Target.CombatId.HasValue ? $"目标：combatId={step.Target.CombatId}"
            : step.Target.Index.HasValue ? $"目标：敌人 #{step.Target.Index}"
            : step.Target.Slot != null ? $"目标：{step.Target.Slot}"
            : $"目标：{step.Target.Policy}";
        return step.Kind + "\n" + target;
    }

    private bool NeedsTargetOption(PlanStep step)
    {
        var cardId = step.Kind == "card" ? step.Card : step.Kind == "chooseCard" ? step.ChooseCard : null;
        if (cardId != null)
        {
            var model = FindCardModel(cardId);
            return model != null && model.TargetType is TargetType.AnyEnemy or TargetType.AnyAlly;
        }
        if (step.Kind == "potion")
        {
            var potion = FindPotionModel(step.Potion);
            return potion != null && potion.TargetType == TargetType.AnyEnemy;
        }
        return false;
    }

    private static int TargetSelection(PlanStep step, IReadOnlyList<Creature> enemies)
    {
        if (step.Target == null) return 0;
        if (step.Target.Index.HasValue) return Math.Clamp(step.Target.Index.Value + 1, 0, enemies.Count);
        if (step.Target.CombatId.HasValue)
        {
            for (var i = 0; i < enemies.Count; i++)
            {
                if (enemies[i].CombatId == step.Target.CombatId) return i + 1;
            }
        }
        return 0;
    }

    private static string WithUpgrade(string name, int? level)
    {
        var l = level ?? 0;
        if (l <= 0) return name;
        return l == 1 ? name + "+" : name + "+" + l;
    }
    private static string StripPlus(string name)
        => name.EndsWith("+", StringComparison.Ordinal) ? name[..^1] : name;

    private static string WithUpgrade(string name, PlanStep step)
    {
        var level = step.UpgradeLevel ?? (step.Upgraded == true ? 1 : 0);
        if (level <= 0) return name;
        return level == 1 ? name + "+" : name + "+" + level;
    }
    private string CachedCardName(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "(未指定)";
        if (_cardNames.TryGetValue(id, out var name)) return name;
        var model = FindCardModel(id);
        if (model != null)
        {
            _cardNames[id] = model.Title;
            return model.Title;
        }
        return id;
    }

    private string CachedPotionName(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "(未指定)";
        if (_potionNames.TryGetValue(id, out var name)) return name;
        var model = FindPotionModel(id);
        if (model != null)
        {
            name = model.Title.GetFormattedText();
            _potionNames[id] = name;
            return name;
        }
        return id;
    }

    private static CardModel? FindCardModel(string id)
    {
        try
        {
            return ModelDb.AllCards.FirstOrDefault(c =>
                string.Equals(c.Id.Entry, id, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return null;
        }
    }

    private static PotionModel? FindPotionModel(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try
        {
            return ModelDb.AllPotions.FirstOrDefault(p =>
                string.Equals(p.Id.Entry, id, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return null;
        }
    }

    private void RefreshPlanCombo()
    {
        try
        {
            _planCombo.Clear();
            _planCombo.AddItem("（未选择）");
            foreach (var name in _root.Store.ListNamed())
            {
                _planCombo.AddItem(name);
            }
            var index = 0;
            if (!string.IsNullOrWhiteSpace(_currentPlanName))
            {
                for (var i = 0; i < _planCombo.ItemCount; i++)
                {
                    if (_planCombo.GetItemText(i) == _currentPlanName) { index = i; break; }
                }
            }
            _planCombo.Select(index);
        }
        catch
        {
            // ignore
        }
    }

    private void LoadNamed(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name == "（未选择）") return;
        var dirty = IsDirty();
        var previous = _currentPlanName;
        if (_root.Store.LoadNamed(name, out var error))
        {
            _plan = _root.Store.Current;
            _currentPlanName = name;
            _savedJson = PlanSerializer.Serialize(_plan);
            _planName.Text = name;
            RefreshAll();
            Notify(dirty
                ? $"已载入方案：{name}（{previous ?? "未命名"} 的未保存改动已丢弃）"
                : $"已载入方案：{name}");
        }
        else
        {
            Notify("载入失败：" + error);
        }
    }

    private void Notify(string message, double seconds = 5)
    {
        _notice = message;
        _noticeUntil = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        if (_statusLabel != null) _statusLabel.Text = message;
    }

    private void OpenFileDialog()
    {
        var dialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Title = "导入牌序 JSON",
            UseNativeDialog = true,
        };
        dialog.Filters = new[] { "*.json ; JSON 牌序" };
        AddChild(dialog);
        dialog.FileSelected += path =>
        {
            if (_root.Store.ImportFile(path, out var error))
            {
                _plan = _root.Store.Current;
                RefreshAll();
                Notify("已导入：" + Path.GetFileName(path));
            }
            else
            {
                Notify("导入失败：" + error);
            }
            dialog.QueueFree();
        };
        dialog.Canceled += () => dialog.QueueFree();
        dialog.PopupCentered(new Vector2I(820, 560));
    }

    private sealed class Entry
    {
        public string Kind = "card";
        public string? CardId;
        public CardModel? Card;
        public string? PotionId;
        public int Slot = -1;
        public long? Uid;
        public string Display = "";
        public string Tooltip = "";
        public Color Color = new(0.9f, 0.9f, 0.9f);
        public bool RequiresTarget;
        public bool CanPlay = true;
    }
}
