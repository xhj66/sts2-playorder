using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Models;

namespace PlayOrder.Game;

public sealed record PotionMatchResult(PotionModel? Potion, int Slot, string? Error);

public static class PotionResolver
{
    public static bool Matches(PotionModel potion, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var k = key.Trim();
        return string.Equals(potion.Id.Entry, k, StringComparison.OrdinalIgnoreCase)
            || string.Equals(potion.Id.ToString(), k, StringComparison.OrdinalIgnoreCase)
            || string.Equals(potion.Title.GetFormattedText(), k, StringComparison.OrdinalIgnoreCase);
    }

    public static PotionMatchResult Find(PlayOrder.Core.PlanStep step)
    {
        var player = CombatAccess.LocalPlayer;
        if (player == null) return new PotionMatchResult(null, -1, "不在战斗中。");
        if (!player.CanUseOrRemovePotions) return new PotionMatchResult(null, -1, "当前无法使用或丢弃药水。");

        var slots = player.PotionSlots;
        if (step.Slot.HasValue)
        {
            var slot = step.Slot.Value;
            if (slot < 0 || slot >= slots.Count)
            {
                return new PotionMatchResult(null, slot, $"药水槽位 {slot} 不存在（共 {slots.Count} 格）。");
            }
            var potion = slots[slot];
            if (potion == null) return new PotionMatchResult(null, slot, $"药水槽位 {slot} 是空的。");
            if (step.Potion != null && !Matches(potion, step.Potion))
            {
                return new PotionMatchResult(null, slot, $"药水槽位 {slot} 上是「{potion.Title.GetFormattedText()}」，不是「{step.Potion}」。");
            }
            return CheckUsable(potion, slot);
        }

        if (string.IsNullOrWhiteSpace(step.Potion))
        {
            return new PotionMatchResult(null, -1, "药水步骤缺少药水 id。");
        }

        for (var i = 0; i < slots.Count; i++)
        {
            var potion = slots[i];
            if (potion != null && Matches(potion, step.Potion))
            {
                return CheckUsable(potion, i);
            }
        }

        return new PotionMatchResult(null, -1, $"背包里没有「{step.Potion}」。");
    }

    private static PotionMatchResult CheckUsable(PotionModel potion, int slot)
    {
        if (potion.IsQueued) return new PotionMatchResult(null, slot, "这瓶药水已经在使用队列中。");
        if (potion.Usage is PotionUsage.Automatic or PotionUsage.None)
        {
            return new PotionMatchResult(null, slot, "这瓶药水不能手动使用。");
        }
        return new PotionMatchResult(potion, slot, null);
    }
}
