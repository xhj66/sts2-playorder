using Godot;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using PlayOrder.Core;

namespace PlayOrder.Game;

/// <summary>
/// Strict pre-selection automation.
/// Singleplayer installs an ICardSelector that only ever returns explicitly armed cards;
/// with no armed choice it returns nothing and records an error (the engine stops afterwards).
/// Multiplayer never bypasses PlayerChoiceSynchronizer; it clicks pre-selected cards in the
/// normal selection UI, and leaves the UI to the player when nothing was pre-selected.
/// </summary>
public sealed class ChoiceAutomation
{
    private readonly PlayOrderConfig _config;
    private readonly PlanCardSelector _selector;

    private readonly Queue<ChoiceSpec> _pending = new();
    private IDisposable? _selectorScope;
    private string? _error;

    private ulong _lastScreenId;
    private ulong _handScreenId;
    private ulong _handSelectedAt;
    private ulong _handConfirmAt;
    private bool _handChecked;
    private ulong _lastHandDumpMsec;
    private ulong _lastDisposedLogMsec;
    private ulong _lastScreenDebugMsec;
    private ulong _handReadyAt;
    private string _lastHandDumpSig = "";
    private ulong _handLastClickMsec;
    private ulong _lastActionMsec;
    private readonly HashSet<ulong> _completedScreens = new();

    public ChoiceAutomation(PlayOrderConfig config)
    {
        _config = config;
        _selector = new PlanCardSelector(this);
    }

    public bool Active { get; private set; }
    public string Mode { get; private set; } = "fuzzy";

    public void SetMode(string mode) => Mode = string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase) ? "exact" : "fuzzy";
    public string LastStatus { get; private set; } = "";
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Harmony prefix path: resolve a CardSelectCmd request directly from armed choices.
    /// Returning null leaves the native screen untouched.
    /// </summary>
    public IReadOnlyList<CardModel>? TryConsumeNativeSelection(
        IReadOnlyList<CardModel> options, int minSelect, int maxSelect)
    {
        if (!DirectMode) return null;
        if (_pending.Count == 0) return null;
        var result = new List<CardModel>();
        var target = Math.Max(0, Math.Min(Math.Max(minSelect, 1), Math.Max(maxSelect, 1)));
        while (result.Count < target && _pending.Count > 0)
        {
            var remaining = options.Except(result).ToList();
            var card = FindOption(remaining, _pending.Peek());
            if (card == null) return null;
            result.Add(card);
            _pending.Dequeue();
        }
        return result;
    }

    public bool IsSurfaceOpen => FindActiveScreen() != null;
    private NPlayerHand? _handRef;
    public bool IsHandPending
    {
        get
        {
            if (_handScreenId == 0 || _handRef == null) return false;
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var source = typeof(NPlayerHand).GetField("_selectionCompletionSource", flags)?.GetValue(_handRef);
                var task = source?.GetType().GetProperty("Task")?.GetValue(source) as System.Threading.Tasks.Task;
                if (task == null) return true;
                return task.Status is System.Threading.Tasks.TaskStatus.WaitingForActivation
                    or System.Threading.Tasks.TaskStatus.Running;
            }
            catch { return true; }
        }
    }

    public void Start()
    {
        Active = true;
        _pending.Clear();
        _completedScreens.Clear();
        _error = null;
        LastStatus = "";
        Log.Info($"选牌方式：{(DirectMode ? "直接选牌（不打界面）" : "UI 选牌（原生界面）")}");
        if (DirectMode) AttachSelector();
        else DetachSelector();
    }

    /// <summary>单人「直接选牌」：装 ICardSelector + 拦截牌库选择，不弹原生界面。</summary>
    public bool DirectMode => !CombatAccess.IsMultiplayer &&
        string.Equals(_config.SelectionMode, "direct", StringComparison.OrdinalIgnoreCase);

    public void Stop()
    {
        Active = false;
        _pending.Clear();
        DetachSelector();
    }

    public void Arm(IEnumerable<ChoiceSpec>? choices)
    {
        if (choices == null) return;
        foreach (var c in choices)
        {
            if (!string.IsNullOrWhiteSpace(c.Card)) _pending.Enqueue(c);
        }
    }

    public void ClearPending() => _pending.Clear();

    public bool TryTakeError(out string error)
    {
        if (string.IsNullOrEmpty(_error))
        {
            error = "";
            return false;
        }
        error = _error;
        _error = null;
        return true;
    }

    private void SetError(string message)
    {
        _error = message;
        LastStatus = message;
        Log.Warn(message);
    }

    public void AttachSelector()
    {
        if (CombatAccess.IsMultiplayer) return;
        try
        {
            var player = CombatAccess.LocalPlayer;
            if (player == null) return;
            var existing = RunManager.Instance.CardSelectorStack.GetSelector(player);
            if (existing != null)
            {
                Log.Warn($"执行前已存在其他 selector：{existing.GetType().FullName}");
            }
            _selectorScope?.Dispose();
            _selectorScope = RunManager.Instance.CardSelectorStack.PushSelector(player, _selector);
            Log.Info("已安装严格预选 selector（单人）");
        }
        catch (Exception ex)
        {
            Log.Warn($"安装预选 selector 失败：{ex.Message}");
        }
    }

    public void DetachSelector()
    {
        try
        {
            _selectorScope?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"释放预选 selector 失败：{ex.Message}");
        }
        finally
        {
            _selectorScope = null;
        }
    }

    public void OnFrame()
    {
        if (!Active) return;

        try
        {
            if (_handRef != null && _handScreenId != 0)
            {
                if (IsLiveHand(_handRef))
                {
                    TickHand(_handRef, _handScreenId);
                }
                else
                {
                    _handRef = null;
                    _handScreenId = 0;
                    _handSelectedAt = 0;
                }
            }
            if (!DirectMode) TickUi();
        }
        catch (Exception ex)
        {
            if (ex.Message.Contains("disposed", StringComparison.OrdinalIgnoreCase))
            {
                _handRef = null;
                _handScreenId = 0;
                _handSelectedAt = 0;
                _handConfirmAt = 0;
                if (Time.GetTicksMsec() - _lastDisposedLogMsec > 3000)
                {
                    _lastDisposedLogMsec = Time.GetTicksMsec();
                    Log.Warn("手牌节点已释放，清除缓存。");
                }
            }
            else
            {
                SetError("多人预选点选异常：" + ex.Message);
            }
        }
    }

    // ---------------------------------------------------------------- strict selector

    private IReadOnlyList<CardModel> Pick(IReadOnlyList<CardModel> options, int minSelect, int maxSelect)
    {
        Log.Info($"选牌请求 min={minSelect} max={maxSelect} pending={_pending.Count} options={string.Join(",", options.Select(c => c.Id.Entry))}");

        if (_pending.Count == 0)
        {
            if (minSelect <= 0)
            {
                LastStatus = "没有预选，按可选处理：跳过";
                Log.Info(LastStatus);
                return Array.Empty<CardModel>();
            }
            SetError($"需要选 {minSelect} 张牌，但当前没有预选（请在牌序里加 chooseCard）。");
            return Array.Empty<CardModel>();
        }

        var picked = new List<CardModel>();
        var limit = maxSelect > 0 ? maxSelect : minSelect;
        while (picked.Count < limit && _pending.Count > 0)
        {
            var spec = _pending.Dequeue();
            var card = FindOption(options, spec);
            if (card == null)
            {
                var want = string.Equals(Mode, "exact", StringComparison.OrdinalIgnoreCase)
                    ? $"uid={spec.Uid} +{(spec.UpgradeLevel ?? 0)}"
                    : spec.Card ?? $"uid={spec.Uid}";
                SetError($"{(string.Equals(Mode, "exact", StringComparison.OrdinalIgnoreCase) ? "精准" : "模糊")}选牌失败：预选「{want}」不在本次选项里。可选：{string.Join("；", options.Select(DescribeOption))}");
                return Array.Empty<CardModel>();
            }
            picked.Add(card);
        }

        if (picked.Count < minSelect)
        {
            SetError($"需要选 {minSelect} 张牌，但只预选了 {picked.Count} 张。");
            return Array.Empty<CardModel>();
        }

        LastStatus = "预选：" + string.Join(" / ", picked.Select(c => c.Title));
        Log.Info(LastStatus + " [" + string.Join(",", picked.Select(c => c.Id.Entry)) + "]");
        return picked;
    }

    private CardModel? FindOption(IReadOnlyList<CardModel> options, ChoiceSpec spec)
    {
        if (string.Equals(Mode, "exact", StringComparison.OrdinalIgnoreCase))
        {
            var level = spec.UpgradeLevel ?? 0;
            if (spec.Uid.HasValue)
            {
                return options.FirstOrDefault(c =>
                    CardResolver.GetUid(c) == spec.Uid.Value &&
                    c.CurrentUpgradeLevel == level &&
                    (string.IsNullOrWhiteSpace(spec.Card) || Match(c, spec.Card!)));
            }
            var candidates = options.Where(c =>
                c.CurrentUpgradeLevel == level &&
                (string.IsNullOrWhiteSpace(spec.Card) || Match(c, spec.Card!)) &&
                (string.IsNullOrWhiteSpace(spec.StateKey) || SolverStateKey.Matches(c, spec.StateKey, out _))).ToList();
            if (candidates.Count == 0)
            {
                if (!spec.FromSolver && string.IsNullOrWhiteSpace(spec.StateKey)) return null;
                var relaxed = options.Where(c =>
                    c.CurrentUpgradeLevel == level &&
                    (string.IsNullOrWhiteSpace(spec.Card) || Match(c, spec.Card!))).ToList();
                var fallback = relaxed.Count > 0 ? relaxed[0] : options.FirstOrDefault();
                if (fallback != null) Log.Warn($"求解器预选「{spec.Card}」不在本次选项，回退 {fallback.Id.Entry}，请检查路线是否已偏离。");
                return fallback;
            }
            var occurrence = spec.Occurrence ?? (candidates.Count == 1 ? 0 : (int?)null);
            if (occurrence is >= 0 && occurrence < candidates.Count) return candidates[occurrence.Value];
            if (candidates.Count == 1) return candidates[0];
            return null;
        }

        if (spec.Uid.HasValue)
        {
            var byUid = options.FirstOrDefault(c => CardResolver.GetUid(c) == spec.Uid.Value);
            if (byUid != null) return byUid;
        }
        return string.IsNullOrWhiteSpace(spec.Card)
            ? null
            : options.FirstOrDefault(c => Match(c, spec.Card!));
    }

    private static string DescribeOption(CardModel card)
        => $"uid={CardResolver.GetUid(card)} {card.Id.Entry} +{card.CurrentUpgradeLevel}";

    private static bool Match(CardModel card, string key)
    {
        var k = key.Trim();
        return string.Equals(card.Id.Entry, k, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Title, k, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class PlanCardSelector : ICardSelector
    {
        private readonly ChoiceAutomation _owner;
        public PlanCardSelector(ChoiceAutomation owner) => _owner = owner;

        public Task<IEnumerable<CardModel>> GetSelectedCards(IEnumerable<CardModel> options, int minSelect, int maxSelect)
        {
            return Task.FromResult<IEnumerable<CardModel>>(_owner.Pick(options.ToList(), minSelect, maxSelect));
        }

        public CardRewardSelection GetSelectedCardReward(
            IReadOnlyList<MegaCrit.Sts2.Core.Entities.Cards.CardCreationResult> options,
            IReadOnlyList<MegaCrit.Sts2.Core.Entities.CardRewardAlternatives.CardRewardAlternative> alternatives)
        {
            return new CardRewardSelection
            {
                card = options.Count > 0 ? options[0].Card : null,
                alternative = null,
            };
        }
    }

    // ---------------------------------------------------------------- multiplayer UI backend

    private void TickUi()
    {
        if (_pending.Count == 0) return; // no pre-selection: leave the UI to the player

        var control = FindActiveScreen();
        if (control == null)
        {
            if (_pending.Count > 0 && Time.GetTicksMsec() - _lastActionMsec > 1000)
            {
                _lastActionMsec = Time.GetTicksMsec();
                var ctxType = "null";
                var ctxVisible = "?";
                try
                {
                    var ctx = ActiveScreenContext.Instance?.GetCurrentScreen();
                    ctxType = ctx?.GetType().FullName ?? "null";
                    ctxVisible = ctx is CanvasItem ci ? ci.Visible.ToString() : "?";
                }
                catch { }
                var overlayTypes = "";
                try
                {
                    overlayTypes = NOverlayStack.Instance == null ? "null"
                        : string.Join(",", NOverlayStack.Instance.GetChildren().Select(c => c.GetType().Name + ":" + (c as CanvasItem)?.Visible));
                }
                catch { }
                Log.Info($"等待选牌界面（pending={_pending.Count}）ctx={ctxType} ctxVisible={ctxVisible} overlays=[{overlayTypes}]");
                try
                {
                    if (ActiveScreenContext.Instance?.GetCurrentScreen() is Control room)
                    {
                        var pile = (room.FindChild("NCombatPileCardSelectScreen", true, false) ?? room.FindChild("CombatPileCardSelectScreen", true, false)) as Control;
                        var gridNode = room.FindChild("CardGrid", true, false);
                        var cards = room.FindChildren("*", "", true, false).OfType<NGridCardHolder>().Count();
                        Log.Info($"等待选牌/room: pile={pile?.GetType().Name ?? "null"} grid={gridNode?.GetType().Name ?? "null"} gridHolders={cards}");
                    }
                }
                catch (Exception ex) { Log.Warn("room probe: " + ex.Message); }
            }
            return;
        }

        var id = control.GetInstanceId();
        if (_completedScreens.Contains(id)) return;
        if (control is NPlayerHand hand)
        {
            TickHand(hand, id);
            return;
        }
        var holders = FindHolders(control);
        if (holders.Count == 0) return;

        var chosen = PickFromHolders(holders);
        if (chosen.Count == 0)
        {
            SetError($"预选的「{_pending.Peek().Card}」不在当前选牌界面里。");
            return;
        }

        _lastScreenId = id;
        _lastActionMsec = Time.GetTicksMsec();

        if (control is NChooseACardSelectionScreen && chosen.Count >= 1)
        {
            control.Call("SelectHolder", chosen[0]);
            _pending.Dequeue();
            _completedScreens.Add(id);
            LastStatus = "预选：" + chosen[0].CardModel?.Title;
            Log.Info(LastStatus);
            return;
        }

        var grid = control.FindChildren("*", "NCardGrid", true, false).OfType<NCardGrid>().FirstOrDefault();
        if (grid == null) return;

        foreach (var holder in chosen)
        {
            grid.EmitSignal("HolderPressed", holder);
            if (_pending.Count > 0) _pending.Dequeue();
        }

        var confirm = control.FindChild("Confirm", true, false);
        confirm?.EmitSignal("Released", confirm);

        _completedScreens.Add(id);
        LastStatus = "预选：" + string.Join(" / ", chosen.Select(h => h.CardModel?.Title));
        Log.Info(LastStatus);
    }

    private static bool IsLiveHand(NPlayerHand? hand)
    {
        if (hand == null) return false;
        try
        {
            return GodotObject.IsInstanceValid(hand) && hand.IsInsideTree();
        }
        catch
        {
            return false;
        }
    }

    private static NPlayerHand? GetLiveHand()
    {
        try
        {
            var hand = NPlayerHand.Instance;
            if (IsLiveHand(hand)) return hand;
        }
        catch { }

        try
        {
            var hand = NCombatRoom.Instance?.Ui.Hand;
            if (IsLiveHand(hand)) return hand;
        }
        catch { }

        try
        {
            if (Engine.GetMainLoop() is SceneTree tree)
            {
                return tree.Root.FindChildren("*", "NPlayerHand", true, false)
                    .OfType<NPlayerHand>()
                    .FirstOrDefault(IsLiveHand);
            }
        }
        catch { }

        return null;
    }

    private Control? FindActiveScreen()
    {
        // Scene-tree fallback first: in combat the pile screen can exist under the room
        // overlay while ActiveScreenContext still reports the normal hand.
        try
        {
            if (Engine.GetMainLoop() is SceneTree rootTree)
            {
                var named = rootTree.Root.FindChild("CombatPileCardSelectScreen", true, false) as Control
                    ?? rootTree.Root.FindChild("ChooseACardSelectionScreen", true, false) as Control;
                if (named != null) return named;
            }
        }
        catch { }

        try
        {
            var screen = ActiveScreenContext.Instance?.GetCurrentScreen();
            if (screen is Control room)
            {
                var pile = (room.FindChild("NCombatPileCardSelectScreen", true, false) ?? room.FindChild("CombatPileCardSelectScreen", true, false)) as Control;
                if (pile != null) return pile;
            }
            if (screen is NCardGridSelectionScreen or NChooseACardSelectionScreen
                && screen is Control grid && grid.IsInsideTree())
            {
                return grid;
            }
            if (screen is NPlayerHand currentHand && currentHand.IsInsideTree())
            {
                var confirm = currentHand.GetNodeOrNull("%SelectModeConfirmButton") as NConfirmButton;
                if (currentHand.IsInCardSelection || confirm is { IsEnabled: true })
                {
                    return currentHand;
                }
            }
        }
        catch { }

        try
        {
            if (NativeChoiceCapture.CombatPilePending &&
                NOverlayStack.Instance?.Peek() is NCombatPileCardSelectScreen pileScreen)
            {
                return pileScreen;
            }
        }
        catch { }

        var overlays = NOverlayStack.Instance;
        if (overlays != null)
        {
            var children = overlays.GetChildren();
            for (var i = children.Count - 1; i >= 0; i--)
            {
                if (children[i] is Control control &&
                    (control is ICardSelectionScreen || control is NCardGridSelectionScreen || control is NChooseACardSelectionScreen))
                {
                    return control;
                }
            }
        }

        try
        {
            if (Engine.GetMainLoop() is SceneTree tree)
            {
                var grid = tree.Root.FindChildren("*", "", true, false)
                    .OfType<NCardGridSelectionScreen>()
                    .LastOrDefault();
                if (grid != null) return grid;
            }
        }
        catch { }

        var hand = GetLiveHand();
        if (hand != null)
        {
            try
            {
                var confirm = hand.GetNodeOrNull("%SelectModeConfirmButton") as Control;
                if (hand.IsInCardSelection || confirm is NConfirmButton { IsEnabled: true }) return hand;
            }
            catch { }
        }
        return null;
    }

    private void TickHand(NPlayerHand hand, ulong id)
    {
        _handRef = hand;
        DumpHandState(hand);
        if (id != _handScreenId)
        {
            _handScreenId = id;
            _handLastClickMsec = 0;
            _handSelectedAt = 0;
            _handConfirmAt = 0;
            _handChecked = false;
            _handReadyAt = 0;
        }
        var confirmNode = hand.GetNodeOrNull("%SelectModeConfirmButton") ?? hand.GetNodeOrNull("SelectModeConfirmButton");
        if (!hand.IsInCardSelection && confirmNode == null)
        {
            _completedScreens.Add(id);
            _handScreenId = 0;
            _handRef = null;
            return;
        }

        if (!IsHandReady(hand, out var maxSelect, out var taskStatus))
        {
            return;
        }
        if (_handReadyAt == 0)
        {
            _handReadyAt = Time.GetTicksMsec();
            _handLastClickMsec = _handReadyAt + 150;
            Log.Info($"手牌就绪: max={maxSelect} task={taskStatus} 等待界面稳定");
        }

        var now = Time.GetTicksMsec();
        if (now - _handLastClickMsec < 120) return;

        if (_pending.Count > 0)
        {
            var options = hand.ActiveHolders
                .Select(h => h.CardModel)
                .Where(c => c != null)
                .Cast<CardModel>()
                .ToList();
            if (options.Count == 0) return;
            var card = FindOption(options, _pending.Peek());
            if (card == null)
            {
                SetError($"预选的「{_pending.Peek().Card}」不在当前手牌选择界面里。");
                return;
            }
            var holder = hand.ActiveHolders.FirstOrDefault(h => h.CardModel == card);
            if (holder is not NHandCardHolder handHolder)
            {
                Log.Warn($"手牌选择 holder 类型不对：{holder?.GetType().Name ?? "null"}");
                return;
            }

            // Replicate STS2 AI Agent: call the native selection method, then CheckIfSelectionComplete.
            var selectMethod = hand.CurrentMode == NPlayerHand.Mode.UpgradeSelect
                ? "SelectCardInUpgradeMode"
                : "SelectCardInSimpleMode";
            hand.Call(selectMethod, handHolder);
            hand.Call("CheckIfSelectionComplete");

            var selected = (typeof(NPlayerHand).GetField("_selectedCards",
                BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(hand)
                as System.Collections.ICollection)?.Count ?? -1;
            var source = typeof(NPlayerHand).GetField("_selectionCompletionSource", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(hand);
            var task = source?.GetType().GetProperty("Task")?.GetValue(source) as System.Threading.Tasks.Task;
            Log.Info($"手牌选择 {selectMethod} {card.Id.Entry} selected={selected} inSel={hand.IsInCardSelection} task={task?.Status.ToString() ?? "none"} confirm={confirmNode != null}");

            _pending.Dequeue();
            _handLastClickMsec = now;
            _handSelectedAt = now;
            return;
        }

        if (_handSelectedAt == 0 || now - _handSelectedAt < 200) return;

        // STS2MCP uses ForceClick on the real confirm button.
        if (_handConfirmAt == 0 &&
            confirmNode is NConfirmButton confirm &&
            confirm.IsVisibleInTree() &&
            confirm.IsEnabled)
        {
            _handConfirmAt = now;
            Log.Info("手牌预选：ForceClick 确认");
            confirm.ForceClick();
            return;
        }

        if (_handConfirmAt != 0 && now - _handConfirmAt > 3000)
        {
            SetError("手牌选择确认后仍未关闭界面。");
        }
    }
    private static bool IsHandReady(NPlayerHand hand, out int maxSelect, out string taskStatus)
    {
        maxSelect = 0;
        taskStatus = "none";
        try
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var prefs = typeof(NPlayerHand).GetField("_prefs", flags)?.GetValue(hand);
            var max = prefs?.GetType().GetProperty("MaxSelect")?.GetValue(prefs);
            maxSelect = max == null ? 0 : Convert.ToInt32(max);
            var source = typeof(NPlayerHand).GetField("_selectionCompletionSource", flags)?.GetValue(hand);
            var task = source?.GetType().GetProperty("Task")?.GetValue(source) as System.Threading.Tasks.Task;
            taskStatus = task?.Status.ToString() ?? "none";
            return maxSelect > 0 && source != null && hand.IsInCardSelection;
        }
        catch
        {
            return false;
        }
    }
    private void DumpHandState(NPlayerHand hand)
    {
        var now = Time.GetTicksMsec();
        if (now - _lastHandDumpMsec < 250) return;
        _lastHandDumpMsec = now;
        try
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var selected = (typeof(NPlayerHand).GetField("_selectedCards", flags)?.GetValue(hand)
                as System.Collections.ICollection)?.Count ?? -1;
            var prefs = typeof(NPlayerHand).GetField("_prefs", flags)?.GetValue(hand);
            var min = prefs?.GetType().GetProperty("MinSelect")?.GetValue(prefs) ?? "?";
            var max = prefs?.GetType().GetProperty("MaxSelect")?.GetValue(prefs) ?? "?";
            var source = typeof(NPlayerHand).GetField("_selectionCompletionSource", flags)?.GetValue(hand);
            var task = source?.GetType().GetProperty("Task")?.GetValue(source) as System.Threading.Tasks.Task;
            var status = task?.Status.ToString() ?? "none";
            var confirm = hand.GetNodeOrNull("%SelectModeConfirmButton") as NConfirmButton;
            var holders = string.Join(",", hand.ActiveHolders.Select(h => h.CardModel?.Id.Entry ?? "?"));
            var selectedNames = (typeof(NPlayerHand).GetField("_selectedCards", flags)?.GetValue(hand)
                as System.Collections.IEnumerable)?.Cast<CardModel>().Select(c => c.Id.Entry) ?? Enumerable.Empty<string>();
            var sig = $"sel={selected}/{min}-{max} inSel={hand.IsInCardSelection} status={status} confirm={(confirm == null ? "null" : $"{confirm.Visible}/{confirm.IsEnabled}")} pending={_pending.Count} selected=[{string.Join(",", selectedNames)}] holders=[{holders}]";
            if (sig == _lastHandDumpSig) return;
            _lastHandDumpSig = sig;
            Log.Info("手牌诊断: " + sig);
        }
        catch (Exception ex)
        {
            Log.Warn("手牌诊断失败: " + ex.Message);
        }
    }
    private static List<NGridCardHolder> FindHolders(Control screen)
    {
        return screen.FindChildren("*", "NGridCardHolder", true, false)
            .OfType<NGridCardHolder>()
            .ToList();
    }

    private bool MatchesSpec(CardModel card, ChoiceSpec spec)
    {
        if (string.Equals(Mode, "exact", StringComparison.OrdinalIgnoreCase))
        {
            if (spec.Uid.HasValue)
            {
                return CardResolver.GetUid(card) == spec.Uid.Value &&
                       card.CurrentUpgradeLevel == (spec.UpgradeLevel ?? 0);
            }
            if (card.CurrentUpgradeLevel != (spec.UpgradeLevel ?? 0)) return false;
            if (!string.IsNullOrWhiteSpace(spec.StateKey) && !SolverStateKey.Matches(card, spec.StateKey, out _)) return false;
            if (!string.IsNullOrWhiteSpace(spec.Card) && !Match(card, spec.Card!)) return false;
            return true;
        }
        if (spec.Uid.HasValue && CardResolver.GetUid(card) == spec.Uid.Value) return true;
        return !string.IsNullOrWhiteSpace(spec.Card) && Match(card, spec.Card!);
    }

    private List<NGridCardHolder> PickFromHolders(List<NGridCardHolder> holders)
    {
        var result = new List<NGridCardHolder>();
        var copy = holders.ToList();

        foreach (var pending in _pending.ToList())
        {
            var holder = copy.FirstOrDefault(h => h.CardModel != null && MatchesSpec(h.CardModel, pending));
            if (holder == null) continue;
            result.Add(holder);
            copy.Remove(holder);
        }

        return result;
    }
}



































































