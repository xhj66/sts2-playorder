using Godot;
using MegaCrit.Sts2.Core.Modding;
using PlayOrder.Game;
using PlayOrder.IO;
using PlayOrder.UI;
using MegaCrit.Sts2.Core.Combat;

namespace PlayOrder;

[ModInitializer("Init")]
public static class ModEntry
{
    public static void Init()
    {
        try
        {
            PlayOrderPaths.EnsureAll();
            Log.Init(PlayOrderPaths.LogPath);
            Log.Info("PlayOrder initializing (game 0.113.x)");

            var config = PlayOrderConfig.Load();
            var store = new PlanStore(config);
            store.LoadCurrent();

            var root = new PlayOrderRoot(config, store);
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree?.Root != null)
            {
                tree.Root.AddChild(root);
                root.Attach();
                Log.Info("PlayOrder root attached");
            }
            else
            {
                Log.Warn("SceneTree 尚未就绪，延迟挂载 PlayOrder root");
                Callable.From(() =>
                {
                    var t = Engine.GetMainLoop() as SceneTree;
                    if (t?.Root != null)
                    {
                        t.Root.AddChild(root);
                        root.Attach();
                        Log.Info("PlayOrder root attached (deferred)");
                    }
                    else
                    {
                        Log.Error("SceneTree 始终不可用，PlayOrder UI 未挂载");
                    }
                }).CallDeferred();
            }
        }
        catch (Exception ex)
        {
            Log.Error($"PlayOrder 初始化失败：{ex}");
        }
    }
}

/// <summary>
/// Global root. Deliberately avoids Godot virtual callbacks (_Ready/_Process/_Input):
/// the mod is compiled without the Godot source generator, so we drive everything from
/// the SceneTree.ProcessFrame signal and poll input instead.
/// </summary>
public sealed class PlayOrderRoot : CanvasLayer
{
    private readonly PlayOrderConfig _config;
    private readonly PlanStore _store;
    private readonly ChoiceAutomation _choice;
    private readonly ExecutionEngine _engine;

    private PlanEditorPanel? _panel;
    private FloatingPanelHost? _panelHost;
    private Button? _toggle;
    private SceneTree? _tree;

    private readonly Dictionary<Key, bool> _keyDown = new();
    private ulong _lastInboxMsec;
    private bool _attached;
    private bool _tickLogged;

    public PlayOrderRoot(PlayOrderConfig config, PlanStore store)
    {
        _config = config;
        _store = store;
        GameThread.Initialize();
        NativeChoiceCapture.Install();
        _choice = new ChoiceAutomation(config);
        NativeChoiceCapture.SelectionProvider = _choice.TryConsumeNativeSelection;
        _engine = new ExecutionEngine(this, config, _choice);
        Layer = 100;
        Log.Info("PlayOrderRoot constructed");
    }

    public PlayOrderConfig Config => _config;
    public PlanStore Store => _store;
    public ExecutionEngine Engine => _engine;
    public ChoiceAutomation Choice => _choice;

    public void Attach()
    {
        if (_attached) return;
        _attached = true;

        try
        {
            BuildUi();
            _tree = GetTree();
            if (_tree != null)
            {
                _tree.Connect(SceneTree.SignalName.ProcessFrame, Callable.From(OnTick));
            CombatManager.Instance.CombatSetUp += DeathTracker.OnCombatSetup;
            CombatManager.Instance.TurnStarted += DeathTracker.OnTurnStarted;
            CombatManager.Instance.CreaturesChanged += DeathTracker.OnCreaturesChanged;
                Log.Info("PlayOrder UI ready (ProcessFrame hooked)");
            }
            else
            {
                Log.Error("GetTree() 为空，无法挂接 ProcessFrame");
            }
        }
        catch (Exception ex)
        {
            Log.Error($"构建 UI 失败：{ex}");
        }
    }

    private void BuildUi()
    {
        _panel = new PlanEditorPanel(this);
        _panel.Visible = true;
        _panelHost = new FloatingPanelHost(_panel);
        _panelHost.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_panelHost);
        _panelHost.SetInitialRect();
        if (_panel.DragSurfaces.Count > 0)
        {
            foreach (var surface in _panel.DragSurfaces) _panelHost.AttachMoveHandle(surface);
        }
        else
        {
            _panelHost.AttachMoveHandle(_panel.MoveHandle);
        }
        _panelHost.Visible = false;

        _toggle = new Button { Text = "牌序 (F6)" };
        _toggle.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _toggle.OffsetLeft = -150;
        _toggle.OffsetRight = -16;
        _toggle.OffsetTop = 16;
        _toggle.OffsetBottom = 52;
        _toggle.Pressed += TogglePanel;
        AddChild(_toggle);
    }

    private void OnTick()
    {
        try
        {
            if (!_tickLogged)
            {
                _tickLogged = true;
                Log.Info("ProcessFrame tick received");
            }
            _engine.OnFrame();
            CheckHotkeys();

            if (_toggle != null)
            {
                _toggle.Visible = CombatAccess.InCombat;
                _toggle.Text = _engine.IsRunning ? "执行中…" : ToggleLabel();
            }

            if (_panelHost is { Visible: true })
            {
                _panelHost.Tick();
                _panel?.TickLive();
            }

            var now = Time.GetTicksMsec();
            if (now - _lastInboxMsec >= (ulong)Math.Max(200, _config.InboxPollMs))
            {
                _lastInboxMsec = now;
                if (!_engine.IsRunning && _store.AutoImportInboxIfAny(out var path))
                {
                    _panel?.OnPlanImported($"已从 inbox 导入：{Path.GetFileName(path)}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"PlayOrder tick 异常：{ex.Message}");
        }
    }

    private void CheckHotkeys()
    {
        CheckKey(_config.ToggleEditor, TogglePanel);
        CheckKey(_config.Run, StartPlan);
        CheckKey(_config.Stop, StopPlan);
        CheckKey(_config.Snapshot, ExportSnapshot);
        CheckKey(_config.ImportClipboard, ImportClipboard);
    }

    private string ToggleLabel()
    {
        var key = _config.ToggleEditor;
        return string.IsNullOrWhiteSpace(key) ? "牌序" : $"牌序 ({key})";
    }

    public void RefreshHotkeyHints()
    {
        _panel?.RefreshHotkeyHints();
        if (_toggle != null) _toggle.Text = ToggleLabel();
    }

    private void CheckKey(string name, Action action)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!Enum.TryParse<Key>(name.Trim(), true, out var key)) return;

        var down = Input.IsPhysicalKeyPressed(key) || Input.IsKeyPressed(key);
        _keyDown.TryGetValue(key, out var wasDown);
        _keyDown[key] = down;
        if (!down || wasDown) return;

        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            // F-keys should still work while a text field is focused; only suppress typing.
            if (key < Key.F1 || key > Key.F12) return;
        }
        Log.Info($"hotkey {name} fired");
        action();
    }

    public void ClosePanel()
    {
        if (_panelHost != null) _panelHost.Visible = false;
        if (_panel != null) _panel.Visible = true;
    }

    public void TogglePanel()
    {
        if (_panel == null)
        {
            Log.Warn("TogglePanel: panel is null");
            return;
        }
        if (_panelHost == null) return;
        _panelHost.Visible = !_panelHost.Visible;
        Log.Info($"TogglePanel visible={_panelHost.Visible}");
        if (_panelHost.Visible)
        {
            _panel?.RefreshAll();
            _panel?.DumpLayout();
        }
    }

    public void StartPlan()
    {
        if (_panel == null) return;
        _panel.SyncPlanToStore();
        if (!_store.LoadCurrent())
        {
            _panel.OnPlanImported("当前 plan.json 有错误，请先修正。");
            return;
        }
        _engine.Start(_store.Current);
        _panel.RefreshStatus();
    }

    public void StopPlan()
    {
        _engine.Stop();
        _panel?.RefreshStatus();
    }

    public void ExportSnapshot()
    {
        try
        {
            if (!CombatAccess.InCombat)
            {
                _panel?.OnPlanImported("不在战斗中，无法导出局面快照。");
                return;
            }
            var path = SnapshotExporter.Export();
            _panel?.OnPlanImported("已导出快照：" + Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            Log.Warn($"导出快照失败：{ex.Message}");
            _panel?.OnPlanImported("导出快照失败：" + ex.Message);
        }
    }

    public void ImportClipboard()
    {
        try
        {
            var text = DisplayServer.ClipboardGet();
            if (string.IsNullOrWhiteSpace(text))
            {
                _panel?.OnPlanImported("剪贴板是空的。");
                return;
            }
            if (_store.ImportText(text, out var error))
            {
                _panel?.OnPlanImported("已从剪贴板导入牌序。");
                _panel?.RefreshAll();
            }
            else
            {
                _panel?.OnPlanImported("导入失败：\n" + error);
            }
        }
        catch (Exception ex)
        {
            _panel?.OnPlanImported("导入剪贴板失败：" + ex.Message);
        }
    }
}







