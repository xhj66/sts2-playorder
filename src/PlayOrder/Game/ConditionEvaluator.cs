using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using PlayOrder.Core;

namespace PlayOrder.Game;

public sealed record ConditionSnapshot(int Index, string Description, bool Value);

public sealed class ConditionResult
{
    public bool Stop { get; init; }
    public string? Error { get; init; }
    public List<ConditionSnapshot> Snapshots { get; } = new();
}

public static class ConditionEvaluator
{
    public static ConditionResult Evaluate(LoopSpec loop)
        => Evaluate(loop.Conditions, string.IsNullOrWhiteSpace(loop.MatchMode) ? "fuzzy" : loop.MatchMode!);

    public static ConditionResult Evaluate(IReadOnlyList<LoopCondition> conditions, string mode)
    {
        var result = new ConditionResult();
        if (conditions.Count == 0)
        {
            return new ConditionResult { Error = "没有条件。" };
        }

        var combined = false;
        for (var i = 0; i < conditions.Count; i++)
        {
            var condition = conditions[i];
            var left = Resolve(condition.Left, condition, mode, out var leftError);
            if (leftError != null) return new ConditionResult { Error = $"条件 {i + 1} 左值：{leftError}" };

            var right = Resolve(condition.Right, condition, mode, out var rightError);
            if (rightError != null) return new ConditionResult { Error = $"条件 {i + 1} 右值：{rightError}" };

            var value = Compare(left.Value, condition.Op, right.Value);
            result.Snapshots.Add(new ConditionSnapshot(i + 1, $"条件 {i + 1}: {left.Text} {condition.Op} {right.Text} => {value}", value));

            if (i == 0) combined = value;
            else if (string.Equals(condition.Connector, "or", StringComparison.OrdinalIgnoreCase)) combined = combined || value;
            else combined = combined && value;
        }

        return new ConditionResult { Stop = combined };
    }

    private static (decimal Value, string Text) Resolve(ConditionOperand operand, LoopCondition condition, string mode, out string? error)
    {
        error = null;
        if (string.Equals(operand.Kind, "number", StringComparison.OrdinalIgnoreCase))
        {
            var n = operand.Number ?? 0m;
            return (n, n.ToString("0.##"));
        }

        var metric = (operand.Metric ?? "").ToLowerInvariant();
        var player = CombatAccess.LocalPlayer;
        if (player == null)
        {
            error = "不在战斗中。";
            return (0, "0");
        }
        var pcs = player.PlayerCombatState;
        if (pcs == null)
        {
            error = "没有战斗状态。";
            return (0, "0");
        }

        // global metrics
        if (metric == "incomingdamage") return ResolveIncomingDamage(player, out error);
        if (metric == "aliveenemies")
        {
            var count = CombatAccess.AliveEnemies.Count;
            return (count, $"AliveEnemies={count}");
        }
        if (metric == "handcardcount") return ResolveHandCardCount(operand, pcs, mode, out error);

        var scope = (operand.Scope ?? "self").ToLowerInvariant();
        var isEnemyMetric = metric.StartsWith("enemy", StringComparison.OrdinalIgnoreCase);
        Creature? creature;
        string label;
        if (scope == "enemy" || isEnemyMetric)
        {
            creature = ResolveEnemy(operand, condition);
            if (creature == null)
            {
                error = "找不到条件指定的敌人（combatId/slot/index 都未命中，或没有敌人）。";
                return (0, "0");
            }
            label = creature.Name;
        }
        else
        {
            creature = player.Creature;
            label = "我方";
        }

        switch (metric)
        {
            case "hp": return (creature.CurrentHp, $"{label} HP={creature.CurrentHp}");
            case "maxhp": return (creature.MaxHp, $"{label} MaxHP={creature.MaxHp}");
            case "block": return (creature.Block, $"{label} Block={creature.Block}");
            case "turn": return (pcs.TurnNumber, $"Turn={pcs.TurnNumber}");
            case "energy": return (pcs.Energy, $"Energy={pcs.Energy}");
            case "stars": return (pcs.Stars, $"Stars={pcs.Stars}");
            case "handcount": return (pcs.Hand.Cards.Count, $"Hand={pcs.Hand.Cards.Count}");
            case "drawcount": return (pcs.DrawPile.Cards.Count, $"Draw={pcs.DrawPile.Cards.Count}");
            case "discardcount": return (pcs.DiscardPile.Cards.Count, $"Discard={pcs.DiscardPile.Cards.Count}");
            case "exhaustcount": return (pcs.ExhaustPile.Cards.Count, $"Exhaust={pcs.ExhaustPile.Cards.Count}");
            case "power":
                if (string.IsNullOrWhiteSpace(operand.PowerId))
                {
                    error = "power 指标缺少 powerId。";
                    return (0, "0");
                }
                var power = creature.Powers.FirstOrDefault(p => string.Equals(p.Id.Entry, operand.PowerId, StringComparison.OrdinalIgnoreCase));
                var amount = power?.Amount ?? 0;
                return (amount, $"{label} {operand.PowerId}={amount}");
            case "carddamage": return ResolveCardMetric(operand, condition, "damage", mode, out error);
            case "cardhits": return ResolveCardMetric(operand, condition, "hits", mode, out error);
            case "cardtotaldamage": return ResolveCardMetric(operand, condition, "total", mode, out error);
            case "enemyalive":
                return (creature.IsAlive ? 1 : 0, $"{label} Alive={(creature.IsAlive ? 1 : 0)}");
            case "enemyhittable":
                return (creature.IsHittable ? 1 : 0, $"{label} Hittable={(creature.IsHittable ? 1 : 0)}");
            case "enemydeathcount":
            {
                var record = DeathTracker.Get(creature.CombatId, creature.SlotName);
                var total = record?.TotalDeaths ?? 0;
                return (total, $"{label} DeathCount={total}");
            }
            case "enemydiedthisturn":
            {
                var record = DeathTracker.Get(creature.CombatId, creature.SlotName);
                var died = (record?.DeathsThisTurn ?? 0) > 0 ? 1 : 0;
                return (died, $"{label} DiedThisTurn={died}");
            }
            case "enemydeathcountthisturn":
            {
                var record = DeathTracker.Get(creature.CombatId, creature.SlotName);
                var count = record?.DeathsThisTurn ?? 0;
                return (count, $"{label} DeathCountThisTurn={count}");
            }
            default:
                error = $"不支持的指标：{operand.Metric}";
                return (0, "0");
        }
    }

    private static (decimal Value, string Text) ResolveHandCardCount(ConditionOperand operand, MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState pcs, string mode, out string? error)
    {
        error = null;
        if (operand.Uid.HasValue)
        {
            var count = pcs.Hand.Cards.Count(c => CardResolver.GetUid(c) == operand.Uid.Value);
            return (count, $"Hand uid={operand.Uid} count={count}");
        }
        if (string.IsNullOrWhiteSpace(operand.CardId))
        {
            error = "handCardCount 缺少 cardId 或 uid。";
            return (0, "0");
        }
        var matches = pcs.Hand.Cards.Count(c => string.Equals(c.Id.Entry, operand.CardId, StringComparison.OrdinalIgnoreCase));
        return (matches, $"Hand {operand.CardId} count={matches}");
    }

    private static (decimal Value, string Text) ResolveCardMetric(ConditionOperand operand, LoopCondition condition, string which, string mode, out string? error)
    {
        error = null;
        CardModel? card = null;
        if (operand.Uid.HasValue)
        {
            card = FindByUid(operand.Uid.Value);
        }
        if (card == null && !string.IsNullOrWhiteSpace(operand.CardId))
        {
            card = FindCard(operand.CardId);
        }
        if (card == null)
        {
            error = $"手牌/抽牌堆/弃牌堆里找不到「{operand.CardId ?? ("uid=" + operand.Uid)}」。";
            return (0, "0");
        }
        if (string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase) && !operand.Uid.HasValue)
        {
            error = "精准模式的条件卡牌指标必须写 uid。";
            return (0, "0");
        }

        var target = ResolveEnemy(operand, condition);
        if (target == null)
        {
            error = "卡牌指标需要绑定一个敌人目标（含死亡敌人）。";
            return (0, "0");
        }

        if (!card.DynamicVars.TryGetValue("Damage", out var dv))
        {
            error = $"卡牌 {card.Id.Entry} 没有 Damage 动态变量。";
            return (0, "0");
        }
        var damage = dv.BaseValue;
        var hits = ReadHits(card, target, out var hitsError);
        if (hitsError != null)
        {
            error = hitsError;
            return (0, "0");
        }
        return operand.Metric!.ToLowerInvariant() switch
        {
            "carddamage" => (damage, $"{card.Id.Entry} Damage={damage}"),
            "cardhits" => (hits, $"{card.Id.Entry} Hits={hits}"),
            _ => (damage * hits, $"{card.Id.Entry} Damage={damage} × Hits={hits} = {damage * hits}"),
        };
    }

    private static decimal ReadHits(CardModel card, Creature target, out string? error)
    {
        error = null;
        try
        {
            if (card.DynamicVars.TryGetValue("CalculatedHits", out var calc) && calc is CalculatedVar cv) return cv.Calculate(target);
            if (card.DynamicVars.TryGetValue("HitCount", out var hit)) return hit.BaseValue;
            return 1m;
        }
        catch (Exception ex)
        {
            error = "计算卡牌攻击次数失败：" + ex.Message;
            return 0;
        }
    }

    private static (decimal Value, string Text) ResolveIncomingDamage(MegaCrit.Sts2.Core.Entities.Players.Player player, out string? error)
    {
        error = null;
        decimal total = 0;
        foreach (var enemy in CombatAccess.AliveEnemies)
        {
            if (enemy.Monster == null) continue;
            try
            {
                foreach (var intent in enemy.Monster.NextMove.Intents.OfType<AttackIntent>())
                {
                    total += intent.GetTotalDamage(new[] { player.Creature }, enemy);
                }
            }
            catch (Exception ex)
            {
                error = "计算敌人意图伤害失败：" + ex.Message;
                return (0, "0");
            }
        }
        return (total, $"IncomingDamage={total}");
    }

    private static CardModel? FindCard(string id)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return null;
        foreach (var pile in new[] { pcs.Hand, pcs.DrawPile, pcs.DiscardPile })
        {
            var card = pile.Cards.FirstOrDefault(c => string.Equals(c.Id.Entry, id, StringComparison.OrdinalIgnoreCase));
            if (card != null) return card;
        }
        return null;
    }

    private static CardModel? FindByUid(long uid)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return null;
        foreach (var pile in new[] { pcs.Hand, pcs.DrawPile, pcs.DiscardPile })
        {
            var card = pile.Cards.FirstOrDefault(c => CardResolver.GetUid(c) == uid);
            if (card != null) return card;
        }
        return null;
    }

    private static Creature? ResolveEnemy(ConditionOperand operand, LoopCondition condition)
    {
        var combat = CombatAccess.Combat;
        if (combat == null) return null;
        var enemies = combat.Creatures.Where(c => !c.IsPlayer).ToList();

        var combatId = operand.EnemyCombatId ?? condition.Left.EnemyCombatId ?? condition.Right.EnemyCombatId;
        if (combatId.HasValue)
        {
            var byId = enemies.FirstOrDefault(e => e.CombatId == combatId.Value);
            if (byId != null) return byId;
        }

        var slot = operand.EnemySlot ?? condition.Left.EnemySlot ?? condition.Right.EnemySlot;
        if (!string.IsNullOrWhiteSpace(slot))
        {
            var bySlot = enemies.FirstOrDefault(e => string.Equals(e.SlotName, slot, StringComparison.OrdinalIgnoreCase));
            if (bySlot != null) return bySlot;
        }

        var index = operand.EnemyIndex ?? condition.Left.EnemyIndex ?? condition.Right.EnemyIndex ?? 0;
        return index >= 0 && index < enemies.Count ? enemies[index] : null;
    }

    private static bool Compare(decimal left, string op, decimal right) => op switch
    {
        ">" => left > right,
        ">=" => left >= right,
        "<" => left < right,
        "<=" => left <= right,
        "==" => left == right,
        _ => false,
    };
}


