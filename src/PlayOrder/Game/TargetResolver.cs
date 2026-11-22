using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using PlayOrder.Core;

namespace PlayOrder.Game;

public sealed record TargetResult(Creature? Target, string? Error);

public static class TargetResolver
{
    public static TargetResult ResolveCard(PlanStep step, CardModel card, PlanOptions options, string mode, int _ = 0)
    {
        var targetType = card.TargetType;
        var needsTarget = targetType is TargetType.AnyEnemy or TargetType.AnyAlly;

        if (step.Target != null)
        {
            var exact = string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase);
            var selectable = CombatAccess.AliveEnemies.Where(e => e.IsHittable).ToList();
            if (exact && selectable.Count > 1 && !step.Target.CombatId.HasValue)
            {
                return new TargetResult(null, $"精准模式：多敌人战斗必须用 combatId 指定目标（当前可选敌人 {selectable.Count} 个）。");
            }
            var resolved = ResolveExplicit(step.Target);
            if (resolved.Error != null) return resolved;
            if (!card.IsValidTarget(resolved.Target))
            {
                return new TargetResult(null, $"目标「{Describe(resolved.Target)}」不适用于这张牌。");
            }
            return resolved;
        }

        if (targetType == TargetType.AnyEnemy)
        {
            var enemies = CombatAccess.AliveEnemies;
            if (enemies.Count == 1) return new TargetResult(enemies[0], null);
            if (enemies.Count == 0) return new TargetResult(null, "没有存活的敌人。");
            if (string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase))
            {
                return new TargetResult(null, $"精准模式：当前有 {enemies.Count} 个可选敌人，必须写 combatId。");
            }

            var fallback = options.TargetFallback.ToLowerInvariant();
            if (fallback is "lowesthp" or "firstalive")
            {
                return new TargetResult(PickByPolicy(enemies, fallback), null);
            }

            return new TargetResult(null, $"这张牌需要指定目标，但当前有 {enemies.Count} 个存活敌人；请在牌序里写上 target。");
        }

        if (targetType == TargetType.AnyAlly)
        {
            var allies = (CombatAccess.Combat?.PlayerCreatures ?? Array.Empty<Creature>())
                .Where(c => c.IsAlive && c != CombatAccess.LocalPlayer?.Creature)
                .ToList();
            if (allies.Count == 0) return new TargetResult(null, "没有可选的存活友军。");
            return new TargetResult(allies[0], null);
        }

        return new TargetResult(null, null);
    }

    public static TargetResult ResolvePotion(PlanStep step, PotionModel potion, PlanOptions options, string mode, int _ = 0)
    {
        var owner = potion.Owner;
        if (owner == null) return new TargetResult(null, "药水没有归属玩家。");

        if (step.Target != null)
        {
            var exact = string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase);
            var selectable = CombatAccess.AliveEnemies.Where(e => e.IsHittable).ToList();
            if (exact && selectable.Count > 1 && !step.Target.CombatId.HasValue)
            {
                return new TargetResult(null, $"精准模式：多敌人战斗必须用 combatId 指定目标（当前可选敌人 {selectable.Count} 个）。");
            }
            var resolved = ResolveExplicit(step.Target);
            if (resolved.Error != null) return resolved;
            if (!potion.IsValidTarget(resolved.Target))
            {
                return new TargetResult(null, $"目标「{Describe(resolved.Target)}」不适用于这瓶药水。");
            }
            return resolved;
        }

        if (potion.TargetType == TargetType.AnyEnemy)
        {
            var enemies = CombatAccess.AliveEnemies;
            if (enemies.Count == 1) return new TargetResult(enemies[0], null);
            if (enemies.Count == 0) return new TargetResult(null, "没有存活的敌人。");
            if (string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase))
            {
                return new TargetResult(null, $"精准模式：当前有 {enemies.Count} 个可选敌人，必须写 combatId。");
            }

            var fallback = options.TargetFallback.ToLowerInvariant();
            if (fallback is "lowesthp" or "firstalive")
            {
                return new TargetResult(PickByPolicy(enemies, fallback), null);
            }
            return new TargetResult(null, "这瓶药水需要指定目标；请在牌序里写上 target。");
        }

        if (potion.TargetType == TargetType.Self || potion.TargetType == TargetType.AnyPlayer)
        {
            var self = owner.Creature;
            if (potion.IsValidTarget(self)) return new TargetResult(self, null);
        }

        if (potion.TargetType == TargetType.TargetedNoCreature)
        {
            return new TargetResult(null, null);
        }

        return new TargetResult(null, null);
    }

    private static TargetResult ResolveExplicit(TargetSpec spec)
    {
        var combat = CombatAccess.Combat;
        if (combat == null) return new TargetResult(null, "不在战斗中。");

        if (spec.CombatId.HasValue)
        {
            var creature = combat.GetCreature(spec.CombatId.Value);
            if (creature == null) return new TargetResult(null, $"找不到 combatId={spec.CombatId} 的生物。");
            if (!creature.IsAlive) return new TargetResult(null, $"目标「{Describe(creature)}」已死亡。");
            return new TargetResult(creature, null);
        }

        var enemies = CombatAccess.AliveEnemies;
        if (spec.Index.HasValue)
        {
            var index = spec.Index.Value;
            if (index < 0 || index >= enemies.Count)
            {
                return new TargetResult(null, $"敌人序号 {index} 无效（当前有 {enemies.Count} 个存活敌人）。");
            }
            return new TargetResult(enemies[index], null);
        }

        if (!string.IsNullOrWhiteSpace(spec.Slot))
        {
            var creature = enemies.FirstOrDefault(e =>
                string.Equals(e.SlotName, spec.Slot, StringComparison.OrdinalIgnoreCase));
            if (creature == null) return new TargetResult(null, $"找不到位置为「{spec.Slot}」的存活敌人。");
            return new TargetResult(creature, null);
        }

        if (!string.IsNullOrWhiteSpace(spec.Policy))
        {
            return new TargetResult(PickByPolicy(enemies, spec.Policy.ToLowerInvariant()), enemies.Count == 0 ? "没有存活敌人。" : null);
        }

        return new TargetResult(null, "target 是空的。");
    }

    private static Creature? PickByPolicy(IReadOnlyList<Creature> enemies, string policy)
    {
        if (enemies.Count == 0) return null;
        return policy switch
        {
            "lowesthp" => enemies.OrderBy(e => e.CurrentHp).ThenBy(e => e.CombatId ?? 0).First(),
            _ => enemies[0],
        };
    }

    private static string Describe(Creature? creature) =>
        creature == null ? "无" : CombatAccess.DescribeCreature(creature);
}

