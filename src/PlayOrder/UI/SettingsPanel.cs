using Godot;
using PlayOrder.IO;

namespace PlayOrder.UI;

/// <summary>设置浮层：热键、出牌间隔，以及原来放在导入导出卡里的低频动作。</summary>
public sealed class SettingsPanel : Control
{
    private readonly PlayOrderRoot _root;
    private readonly PlanEditorPanel _owner;

    private LineEdit _toggle = null!;
    private LineEdit _run = null!;
    private LineEdit _stop = null!;
    private LineEdit _snapshot = null!;
    private LineEdit _paste = null!;
    private SpinBox _delay = null!;
    private OptionButton _selection = null!;
    private Label _notice = null!;

    public SettingsPanel(PlayOrderRoot root, PlanEditorPanel owner)
    {
        _root = root;
        _owner = owner;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Build();
    }

    private void Build()
    {
        var dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.6f), MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(600, 0) };
        card.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.09f, 0.10f, 0.13f, 0.99f), 10, 1, new Color(0.42f, 0.48f, 0.6f, 0.85f)));
        center.AddChild(card);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        card.AddChild(box);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        header.AddChild(Ui.Lbl("设置", 18));
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        header.AddChild(Ui.Btn("关闭 (Esc)", Close, 28));
        box.AddChild(header);

        box.AddChild(Ui.Lbl("热键：留空 = 不绑定；只填一个键名（F6 / J / Space …），不支持组合键。", 12, new Color(0.62f, 0.68f, 0.76f)));

        _toggle = AddKeyRow(box, "面板开关", _root.Config.ToggleEditor);
        _run = AddKeyRow(box, "开始执行", _root.Config.Run);
        _stop = AddKeyRow(box, "停止", _root.Config.Stop);
        _snapshot = AddKeyRow(box, "导出局面快照", _root.Config.Snapshot);
        _paste = AddKeyRow(box, "粘贴导入", _root.Config.ImportClipboard);

        var delayRow = new HBoxContainer();
        delayRow.AddThemeConstantOverride("separation", 8);
        delayRow.AddChild(Ui.Lbl("出牌间隔", 14));
        _delay = new SpinBox
        {
            MinValue = 0,
            MaxValue = 10000,
            Step = 50,
            Value = _root.Config.StepDelayMs,
            CustomMinimumSize = new Vector2(150, 0),
            Suffix = " ms",
        };
        StyleInput(_delay.GetLineEdit());
        delayRow.AddChild(_delay);
        delayRow.AddChild(Ui.Lbl("每一步执行完后等待的时间", 12, new Color(0.6f, 0.66f, 0.74f)));
        box.AddChild(delayRow);

        var selectionRow = new HBoxContainer();
        selectionRow.AddThemeConstantOverride("separation", 8);
        var selectionLabel = Ui.Lbl("单人选牌", 14);
        selectionLabel.CustomMinimumSize = new Vector2(130, 0);
        selectionRow.AddChild(selectionLabel);
        _selection = new OptionButton { CustomMinimumSize = new Vector2(150, 0) };
        _selection.AddItem("UI 选牌（默认）");
        _selection.AddItem("直接选牌");
        _selection.Selected = 0;
        selectionRow.AddChild(_selection);
        var selectionHint = Ui.Lbl("UI 选牌 = 走游戏原生选牌界面；直接选牌 = mod 内部直接返回选牌，不弹界面", 12, new Color(0.6f, 0.66f, 0.74f));
        selectionHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        selectionHint.CustomMinimumSize = new Vector2(220, 0);
        selectionRow.AddChild(selectionHint);
        box.AddChild(selectionRow);

        box.AddChild(Ui.Lbl("牌序与快照", 13, new Color(0.62f, 0.7f, 0.82f)));
        var actions = new HFlowContainer();
        actions.AddThemeConstantOverride("h_separation", 6);
        actions.AddThemeConstantOverride("v_separation", 6);
        box.AddChild(actions);
        actions.AddChild(Ui.Btn("复制牌序 JSON", () =>
        {
            _owner.CopyPlanJson();
            ShowNotice("已复制当前牌序 JSON 到剪贴板。");
        }));
        actions.AddChild(Ui.Btn("导出局面快照", () =>
        {
            _root.ExportSnapshot();
            ShowNotice("已导出局面快照（见「打开快照目录」）。");
        }));
        actions.AddChild(Ui.Btn("打开牌序目录", () => OpenFolder(PlayOrderPaths.Root)));
        actions.AddChild(Ui.Btn("打开快照目录", () => OpenFolder(PlayOrderPaths.ExportsDir)));

        _notice = Ui.Lbl("设置会写入 config.json，改热键立即生效（Enter 保存，Esc 关闭）。", 12, new Color(0.6f, 0.68f, 0.76f));
        _notice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _notice.CustomMinimumSize = new Vector2(300, 0);
        box.AddChild(_notice);

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        footer.Alignment = BoxContainer.AlignmentMode.End;
        footer.AddChild(Ui.Btn("保存", SaveSettings, 32));
        footer.AddChild(Ui.Btn("关闭", Close, 32));
        box.AddChild(footer);
    }

    private static LineEdit AddKeyRow(VBoxContainer parent, string label, string value)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var text = Ui.Lbl(label, 14);
        text.CustomMinimumSize = new Vector2(130, 0);
        row.AddChild(text);
        var edit = new LineEdit
        {
            Text = value ?? "",
            PlaceholderText = "留空 = 不绑定",
            CustomMinimumSize = new Vector2(150, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        StyleInput(edit);
        row.AddChild(edit);
        parent.AddChild(row);
        return edit;
    }

    private static void StyleInput(LineEdit edit)
    {
        edit.AddThemeStyleboxOverride("normal", Ui.Box(new Color(0.15f, 0.17f, 0.21f, 1f), 6, 1, new Color(0.32f, 0.38f, 0.48f, 0.9f)));
        edit.AddThemeStyleboxOverride("focus", Ui.Box(new Color(0.17f, 0.20f, 0.25f, 1f), 6, 1, new Color(0.52f, 0.72f, 0.98f, 0.95f)));
        edit.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1f));
        edit.AddThemeColorOverride("font_placeholder_color", new Color(0.55f, 0.6f, 0.68f));
        edit.AddThemeColorOverride("caret_color", new Color(0.7f, 0.85f, 1f));
    }

    public void Open()
    {
        _toggle.Text = _root.Config.ToggleEditor ?? "";
        _run.Text = _root.Config.Run ?? "";
        _stop.Text = _root.Config.Stop ?? "";
        _snapshot.Text = _root.Config.Snapshot ?? "";
        _paste.Text = _root.Config.ImportClipboard ?? "";
        _delay.Value = _root.Config.StepDelayMs;
        _selection.Selected = string.Equals(_root.Config.SelectionMode, "direct", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _notice.Text = "设置会写入 config.json，改热键立即生效。Enter 保存，Esc 关闭。";
        Visible = true;
    }

    private bool _enterDown;
    private bool _escDown;

    /// <summary>由 Panel 的按帧轮询驱动（没有 Godot 源生成器，不能用 _Input）。</summary>
    public void Tick()
    {
        if (!Visible) return;
        var enter = Input.IsPhysicalKeyPressed(Key.Enter) || Input.IsPhysicalKeyPressed(Key.KpEnter);
        if (enter)
        {
            if (!_enterDown) { _enterDown = true; SaveSettings(); }
        }
        else _enterDown = false;

        var esc = Input.IsPhysicalKeyPressed(Key.Escape);
        if (esc)
        {
            if (!_escDown) { _escDown = true; Close(); }
        }
        else _escDown = false;
    }

    public void Close()
    {
        Visible = false;
    }

    private void SaveSettings()
    {
        if (!TryKey(_toggle.Text, "面板开关", out var toggle)) return;
        if (!TryKey(_run.Text, "开始执行", out var run)) return;
        if (!TryKey(_stop.Text, "停止", out var stop)) return;
        if (!TryKey(_snapshot.Text, "导出局面快照", out var snapshot)) return;
        if (!TryKey(_paste.Text, "粘贴导入", out var paste)) return;

        var config = _root.Config;
        config.ToggleEditor = toggle;
        config.Run = run;
        config.Stop = stop;
        config.Snapshot = snapshot;
        config.ImportClipboard = paste;
        config.StepDelayMs = (int)_delay.Value;
        config.SelectionMode = _selection.Selected == 1 ? "direct" : "ui";
        config.Save();

        _root.RefreshHotkeyHints();
        _owner.RefreshAll();
        ShowNotice($"已保存（面板 {OrNone(toggle)} / 执行 {OrNone(run)} / 停止 {OrNone(stop)} / 快照 {OrNone(snapshot)} / 粘贴 {OrNone(paste)}，间隔 {config.StepDelayMs} ms，单人选牌 {(_selection.Selected == 1 ? "直接" : "UI")}）。");
        Log.Info($"设置已保存：toggle={toggle} run={run} stop={stop} snapshot={snapshot} paste={paste} delay={config.StepDelayMs} selection={config.SelectionMode}");
    }

    private static string OrNone(string value) => string.IsNullOrWhiteSpace(value) ? "无" : value;

    private bool TryKey(string text, string label, out string value)
    {
        value = (text ?? "").Trim();
        if (value.Length == 0) return true;
        if (!Enum.TryParse<Key>(value, true, out var key) || !Enum.IsDefined(typeof(Key), key))
        {
            ShowNotice($"{label} 的热键无效：{value}（只填一个键名，如 F6）");
            return false;
        }
        value = key.ToString();
        return true;
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            OS.ShellOpen(path);
        }
        catch (Exception ex)
        {
            ShowNotice("打开目录失败：" + ex.Message);
        }
    }

    private void ShowNotice(string message)
    {
        _notice.Text = message;
    }
}
