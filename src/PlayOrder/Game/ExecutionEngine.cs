using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using PlayOrder.Core;
using PlayOrder.Game;

namespace PlayOrder.Game;

public enum EngineState
{
    Idle,
    Running,
    WaitingPlay,
    WaitingChoice,
    WaitingTurn,
    Completed,
    Stopped,
    Failed,
}

public sealed class ExecutionEngine
{
    private readonly Node _host;
    private readonly PlayOrderConfig _config;
    private readonly ChoiceAutomation _choice;

    private CancellationTokenSource? _cts;
    private readonly HashSet<PlanStep> _preArmedSteps = new();

    public ExecutionEngine(Node host, PlayOrderConfig config, ChoiceAutomation choice)
    {
        _host = host;
        _config = config;
        _choice = choice;
    }

    public EngineState State { get; private set; } = EngineState.Idle;
    public int CurrentStep { get; private set; }
    public int TotalSteps { get; private set; }
    public int LoopRound { get; private set; }
    public int LoopTotal { get; private set; }
    public string LoopConditionText { get; private set; } = "";
    public string Status { get; private set; } = "空闲";
    public string? LastError { get; private set; }
    public bool IsRunning => State is EngineState.Running or EngineState.WaitingPlay or EngineState.WaitingChoice or EngineState.WaitingTurn;

    public event Action? Changed;

    public ChoiceAutomation Choice => _choice;

    public bool Start(PlayOrderPlan plan)
    {
        if (IsRunning) return false;
        var player = CombatAccess.LocalPlayer;
        if (!CombatAccess.InCombat || player?.PlayerCombatState == null)
        {
            Status = "不在战斗中，无法执行。";
            LastError = Status;
            State = EngineState.Failed;
            Changed?.Invoke();
            return false;
        }
        if (plan.Steps.Count == 0)
        {
            Status = "牌序为空。";
            LastError = Status;
            State = EngineState.Failed;
            Changed?.Invoke();
            return false;
        }

        _cts = new CancellationTokenSource();
        TotalSteps = CountSteps(plan.Steps);
        CurrentStep = 0;
        LoopRound = 0;
        LoopTotal = 0;
        LoopConditionText = "";
        LastError = null;
        State = EngineState.Running;
        Status = "开始执行…";
        Changed?.Invoke();
        _ = RunAsync(plan, _cts.Token);
        return true;
    }

    public void Stop()
    {
        if (!IsRunning) return;
        _cts?.Cancel();
    }

    public void OnFrame() => _choice.OnFrame();

    private async Task RunAsync(PlayOrderPlan plan, CancellationToken token)
    {
        try
        {
            if (CombatAccess.LocalPlayer == null) throw new InvalidOperationException("找不到本地玩家。");

            _choice.Start();
            _choice.Arm(plan.StartChoices);

            if (!await ExecuteSteps(plan.Steps, plan.Options, plan.Options.MatchMode, 0, token)) return;

            if (_choice.PendingCount > 0)
            {
                Fail($"牌序结束时还有 {_choice.PendingCount} 个预选没有被消费。");
                return;
            }

            State = EngineState.Completed;
            Status = "执行完成。";
            Log.Info("牌序执行完成");
            Changed?.Invoke();
        }
        catch (OperationCanceledException)
        {
            State = EngineState.Stopped;
            Status = "已停止。";
            Log.Info("牌序执行已停止");
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
            Log.Error($"牌序执行异常：{ex}");
        }
        finally
        {
            _choice.Stop();
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task<bool> ExecuteSteps(List<PlanStep> steps, PlanOptions options, string inheritedMode, int depth, CancellationToken token)
    {
        _preArmedSteps.Clear();
        CurrentStep = 0;

        for (var i = 0; i < steps.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            CurrentStep = i + 1;
            var step = steps[i];
            var stepMode = step.Match switch
            {
                "exact" => "exact",
                "fuzzy" => "fuzzy",
                _ => inheritedMode,
            };
            _choice.SetMode(stepMode);

            if (_preArmedSteps.Remove(step))
            {
                Status = $"第 {i + 1} 步的选牌已在上一动作前预装";
                Changed?.Invoke();
                continue;
            }

            if (!string.IsNullOrWhiteSpace(step.Comment))
            {
                Status = "注释：" + step.Comment;
                Changed?.Invoke();
                continue;
            }

            if (step.Loop != null)
            {
                if (!await ExecuteLoop(step.Loop, options, inheritedMode, token)) return false;
                continue;
            }

            if (step.If != null)
            {
                if (!await ExecuteIf(step.If, options, stepMode, token)) return false;
                continue;
            }

            ArmFollowingChoiceSteps(steps, i);

            if (!await WaitForPlayPhase(token)) return false;

            _choice.Arm(step.Choices);
            switch (step.Kind)
            {
                case "card":
                    if (!await DoCardStep(step, options, stepMode, token)) return false;
                    break;
                case "potion":
                    if (!await DoPotionStep(step, options, stepMode, token)) return false;
                    break;
                case "discardPotion":
                    if (!await DoDiscardPotionStep(step, token)) return false;
                    break;
                case "endTurn":
                    if (!await DoEndTurnStep(step, i, steps, token)) return false;
                    break;
                case "chooseCard":
                    _choice.Arm(new[] { new ChoiceSpec { Card = step.ChooseCard, Uid = step.Uid, UpgradeLevel = step.UpgradeLevel } });
                    Status = $"已预装选牌：{step.ChooseCard ?? ("uid=" + step.Uid)}";
                    Changed?.Invoke();
                    continue;
                default:
                    Fail($"第 {i + 1} 步类型未知。");
                    return false;
            }

            if (_choice.TryTakeError(out var choiceError))
            {
                Fail(choiceError);
                return false;
            }

            await Delay(_config.StepDelayMs, token);
        }

        return true;
    }

    private async Task<bool> ExecuteLoop(LoopSpec loop, PlanOptions options, string inheritedMode, CancellationToken token)
    {
        var mode = (loop.Mode ?? "count").ToLowerInvariant();
        var loopMode = loop.MatchMode switch
        {
            "exact" => "exact",
            "fuzzy" => "fuzzy",
            _ => inheritedMode,
        };
        var round = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            round++;
            LoopRound = round;
            LoopTotal = mode == "count" ? loop.Count : 0;
            State = EngineState.Running;
            Status = mode == "count"
                ? (loop.Count == 0 ? $"循环 第 {round} 轮 / ∞" : $"循环 第 {round} 轮 / {loop.Count}")
                : $"循环 第 {round} 轮 / 条件";
            Changed?.Invoke();
            Log.Info(Status);

            if (!await ExecuteSteps(loop.Steps, options, loopMode, 1, token)) return false;

            // If the body ended with ending the turn, evaluate after the next turn really started.
            if (loop.Steps.Count > 0 && loop.Steps[^1].Kind == "endTurn")
            {
                if (!await WaitForPlayPhase(token)) return false;
            }

            if (_choice.PendingCount > 0)
            {
                Fail($"循环第 {round} 轮结束时有 {_choice.PendingCount} 个预选没有被消费。");
                return false;
            }

            if (mode == "count")
            {
                if (loop.Count == 0 || round < loop.Count) continue;
                LoopRound = 0;
                LoopTotal = 0;
                return true;
            }

            var result = ConditionEvaluator.Evaluate(loop.Conditions, loopMode);
            LoopConditionText = string.Join("\n", result.Snapshots.Select(s => s.Description));
            if (result.Error != null)
            {
                Fail($"循环第 {round} 轮条件求值失败：{result.Error}");
                return false;
            }
            Log.Info("循环条件：\n" + LoopConditionText);
            Changed?.Invoke();

            if (result.Stop)
            {
                LoopRound = 0;
                LoopTotal = 0;
                Status = "循环条件满足，结束循环。";
                Changed?.Invoke();
                return true;
            }
        }
    }

    private async Task<bool> ExecuteIf(IfSpec ifSpec, PlanOptions options, string mode, CancellationToken token)
    {
        var result = ConditionEvaluator.Evaluate(ifSpec.Conditions, mode);
        if (result.Error != null)
        {
            Fail("IF 条件求值失败：" + result.Error);
            return false;
        }

        var text = string.Join("\n", result.Snapshots.Select(s => s.Description));
        Status = (result.Stop ? "IF 条件成立" : "IF 条件不成立") + "\n" + text;
        Changed?.Invoke();
        Log.Info("IF 条件：\n" + text);

        var branch = result.Stop ? ifSpec.Then : ifSpec.Else;
        if (branch.Count == 0) return true;

        if (!await ExecuteSteps(branch, options, mode, 2, token)) return false;

        if (_choice.PendingCount > 0)
        {
            // 求解器路线可能给出游戏本次没有请求的选牌（例如手里没有可弃的牌）。
            // 这属于陈旧预选，清掉并继续，避免把整条路线中断。
            Log.Warn($"IF 分支结束还有 {_choice.PendingCount} 个预选未被消耗，按陈旧预选清除。");
            _choice.ClearPending();
        }
        return true;
    }

    private void ArmFollowingChoiceSteps(List<PlanStep> steps, int index)
    {
        for (var j = index + 1; j < steps.Count && steps[j].Kind == "chooseCard"; j++)
        {
            var step = steps[j];
            _choice.Arm(new[] { new ChoiceSpec { Card = step.ChooseCard, Uid = step.Uid, UpgradeLevel = step.UpgradeLevel } });
            _preArmedSteps.Add(step);
            Log.Info($"预装选牌（下一步）：{step.ChooseCard ?? ("uid=" + step.Uid)}");
        }
    }

    private async Task<bool> DoCardStep(PlanStep step, PlanOptions options, string mode, CancellationToken token)
    {
        var match = CardResolver.FindInHand(step, mode);
        if (match.Card == null)
        {
            if (string.Equals(options.OnMissingCard, "skip", StringComparison.OrdinalIgnoreCase))
            {
                Status = $"跳过：{match.Error}";
                Log.Warn(Status);
                return true;
            }
            Fail(match.Error ?? "找不到卡牌。");
            return false;
        }

        var card = match.Card;
        var targetResult = TargetResolver.ResolveCard(step, card, options, mode, 0);
        if (targetResult.Error != null)
        {
            Fail(targetResult.Error);
            return false;
        }

        if (!CardResolver.TryCanPlay(card, out var reason))
        {
            if (string.Equals(options.OnUnplayable, "skip", StringComparison.OrdinalIgnoreCase))
            {
                Status = $"跳过「{card.Title}」：{reason}";
                Log.Warn(Status);
                return true;
            }
            Fail($"「{card.Title}」无法打出：{reason}");
            return false;
        }

        Status = targetResult.Target == null
            ? $"打出「{card.Title}」"
            : $"打出「{card.Title}」→ {CombatAccess.DescribeCreature(targetResult.Target)}";
        Changed?.Invoke();
        Log.Info($"打出 {card.Id.Entry} uid={CardResolver.GetUid(card)} phase={CombatAccess.Pcs?.Phase} sync={SafeSyncState()}");

        if (!card.TryManualPlay(targetResult.Target))
        {
            Fail($"「{card.Title}」入队失败（可能已不合法）。");
            return false;
        }

        await WaitForActions(token, card);
        return true;
    }

    private async Task<bool> DoPotionStep(PlanStep step, PlanOptions options, string mode, CancellationToken token)
    {
        var match = PotionResolver.Find(step);
        if (match.Potion == null)
        {
            if (string.Equals(options.OnMissingCard, "skip", StringComparison.OrdinalIgnoreCase))
            {
                Status = $"跳过药水：{match.Error}";
                Log.Warn(Status);
                return true;
            }
            Fail(match.Error ?? "找不到药水。");
            return false;
        }

        var targetResult = TargetResolver.ResolvePotion(step, match.Potion, options, mode, 0);
        if (targetResult.Error != null)
        {
            Fail(targetResult.Error);
            return false;
        }

        Status = $"使用药水「{match.Potion.Title.GetFormattedText()}」";
        Changed?.Invoke();
        match.Potion.EnqueueManualUse(targetResult.Target);
        await WaitForActions(token);
        return true;
    }

    private async Task<bool> DoDiscardPotionStep(PlanStep step, CancellationToken token)
    {
        var match = PotionResolver.Find(step);
        if (match.Potion == null)
        {
            Fail(match.Error ?? "找不到药水。");
            return false;
        }

        var player = CombatAccess.LocalPlayer;
        if (player == null) { Fail("找不到本地玩家。"); return false; }

        Status = $"丢弃药水「{match.Potion.Title.GetFormattedText()}」";
        Changed?.Invoke();
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(
            new DiscardPotionGameAction(player, (uint)match.Slot, CombatManager.Instance.IsInProgress));
        await WaitForActions(token);
        return true;
    }

    private async Task<bool> DoEndTurnStep(PlanStep step, int index, List<PlanStep> steps, CancellationToken token)
    {
        var player = CombatAccess.LocalPlayer;
        var pcs = player?.PlayerCombatState;
        if (player == null || pcs == null) { Fail("找不到本地玩家的战斗状态。"); return false; }

        State = EngineState.WaitingTurn;
        Status = "结束回合…";
        Changed?.Invoke();

        var turn = pcs.TurnNumber;
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, turn));

        var waitSeconds = CombatAccess.IsMultiplayer ? _config.TurnTimeoutSec : _config.ActionTimeoutSec;
        var deadline = NowMs() + waitSeconds * 1000L;
        while (CombatManager.Instance.IsInProgress && pcs.Phase == PlayerTurnPhase.Play)
        {
            if (NowMs() > deadline) { Fail("结束回合超时。"); return false; }
            await Frame(token);
            if (_choice.TryTakeError(out var error))
            {
                Fail(error);
                return false;
            }
        }

        Status = "等待下一回合…";
        Changed?.Invoke();
        return await WaitForNextTurn(token);
    }

    private async Task<bool> WaitForPlayPhase(CancellationToken token)
    {
        var player = CombatAccess.LocalPlayer;
        if (player?.PlayerCombatState == null)
        {
            Fail("找不到本地玩家的战斗状态。");
            return false;
        }

        if (!CombatManager.Instance.IsInProgress)
        {
            Fail("战斗已结束。");
            return false;
        }

        if (player.PlayerCombatState.Phase == PlayerTurnPhase.Play && IsActionSyncPlayPhase()) return true;

        State = EngineState.WaitingPlay;
        Status = CombatAccess.IsMultiplayer ? "等待你的回合…" : "等待出牌阶段…";
        Changed?.Invoke();

        var deadline = NowMs() + _config.TurnTimeoutSec * 1000L;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!CombatManager.Instance.IsInProgress)
            {
                Fail("战斗已结束。");
                return false;
            }
            if (player.PlayerCombatState.Phase == PlayerTurnPhase.Play && IsActionSyncPlayPhase())
            {
                State = EngineState.Running;
                return true;
            }
            if (NowMs() > deadline)
            {
                Fail($"等待出牌阶段超时（phase={player.PlayerCombatState.Phase}, sync={SafeSyncState()}）。");
                return false;
            }
            await Frame(token);
        }
    }

    private async Task<bool> WaitForNextTurn(CancellationToken token)
    {
        var player = CombatAccess.LocalPlayer;
        if (player?.PlayerCombatState == null)
        {
            Fail("找不到本地玩家的战斗状态。");
            return false;
        }

        var deadline = NowMs() + _config.TurnTimeoutSec * 1000L;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!CombatManager.Instance.IsInProgress)
            {
                if (CombatAccess.AliveEnemies.Count == 0)
                {
                    Status = "战斗结束，路线完成。";
                    Changed?.Invoke();
                    return true;
                }
                Fail("战斗已结束，未能进入下一回合。");
                return false;
            }
            if (player.PlayerCombatState.Phase == PlayerTurnPhase.Play)
            {
                State = EngineState.Running;
                Status = "进入下一回合。";
                Changed?.Invoke();
                return true;
            }
            if (NowMs() > deadline)
            {
                Fail("等待下一回合超时。");
                return false;
            }
            await Frame(token);
        }
    }

    private async Task WaitForActions(CancellationToken token, CardModel? playedCard = null)
    {
        var executor = RunManager.Instance.ActionExecutor;
        await Frame(token);
        await Frame(token);

        if (!executor.IsRunning)
        {
            // Some cards resolve faster than two frames (instant / no animation). If the card
            // already left hand, the action completed before we could observe executor.IsRunning.
            if (playedCard != null && !IsStillInHand(playedCard) && !(_choice.IsSurfaceOpen || _choice.IsHandPending)) return;

            var startDeadline = NowMs() + 1500;
            while (!executor.IsRunning && NowMs() < startDeadline)
            {
                token.ThrowIfCancellationRequested();
                await Frame(token);
            }
            if (!executor.IsRunning && !(_choice.IsSurfaceOpen || _choice.IsHandPending))
            {
                throw new TimeoutException($"动作没有开始执行（sync={SafeSyncState()}）。");
            }
        }

        var deadline = NowMs() + _config.ActionTimeoutSec * 1000L;
        while (executor.IsRunning || (_choice.IsSurfaceOpen || _choice.IsHandPending))
        {
            token.ThrowIfCancellationRequested();
            if (!CombatManager.Instance.IsInProgress) return;
            if (NowMs() > deadline)
            {
                throw new TimeoutException("等待动作完成超时。");
            }
            if (State != EngineState.WaitingChoice) State = EngineState.Running;
            await Frame(token);
        }
    }

    private static bool IsStillInHand(CardModel card)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return false;
        var uid = CardResolver.GetUid(card);
        if (uid.HasValue)
        {
            return pcs.Hand.Cards.Any(c => CardResolver.GetUid(c) == uid.Value);
        }
        return pcs.Hand.Cards.Contains(card);
    }
    private async Task Delay(int ms, CancellationToken token)
    {
        var end = NowMs() + Math.Max(0, ms);
        while (NowMs() < end)
        {
            token.ThrowIfCancellationRequested();
            await Frame(token);
        }
    }

    private async Task Frame(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _choice.OnFrame();
        var tree = _host.GetTree();
        if (tree == null)
        {
            await Task.Delay(16, token);
            return;
        }
        await _host.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static long NowMs() => (long)Time.GetTicksMsec();

    private static bool IsActionSyncPlayPhase()
    {
        try
        {
            return RunManager.Instance.ActionQueueSynchronizer.CombatState == ActionSynchronizerCombatState.PlayPhase;
        }
        catch
        {
            return false;
        }
    }

    private static string SafeSyncState()
    {
        try
        {
            return RunManager.Instance.ActionQueueSynchronizer.CombatState.ToString();
        }
        catch
        {
            return "?";
        }
    }

    private static int CountSteps(IEnumerable<PlanStep> steps)
    {
        var total = 0;
        foreach (var step in steps)
        {
            total++;
            if (step.Loop != null) total += CountSteps(step.Loop.Steps);
        }
        return total;
    }

    private void Fail(string message)
    {
        State = EngineState.Failed;
        Status = message;
        LastError = message;
        Log.Warn($"牌序执行失败：{message}");
        Changed?.Invoke();
    }
}



















