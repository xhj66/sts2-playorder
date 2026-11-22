using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using PlayOrder.Core;

namespace PlayOrder.Game;

public sealed record CardMatchResult(CardModel? Card, string? Error, string Location);

public static class CardResolver
{
    public static bool Matches(CardModel card, string key, bool? upgraded)
    {
        if (upgraded.HasValue && card.IsUpgraded != upgraded.Value) return false;
        if (string.IsNullOrWhiteSpace(key)) return false;
        var k = key.Trim();
        return string.Equals(card.Id.Entry, k, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Id.ToString(), k, StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.Title, k, StringComparison.OrdinalIgnoreCase);
    }

    public static long? GetUid(CardModel card)
    {
        try
        {
            return NetCombatCard.FromModel(card).CombatCardIndex;
        }
        catch
        {
            return null;
        }
    }

    public static CardMatchResult FindInHand(PlanStep step, string mode)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return new CardMatchResult(null, "不在战斗中。", "无");

        return string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase)
            ? FindExact(step, pcs)
            : FindFuzzy(step, pcs);
    }

    private static CardMatchResult FindExact(PlanStep step, MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState pcs)
    {
        var expectedLevel = step.UpgradeLevel ?? (step.Upgraded == true ? 1 : 0);

        if (step.Uid.HasValue)
        {
            var located = FindByUid(step.Uid.Value);
            if (located.Card == null)
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：uid={step.Uid} 不在任何战斗牌堆里（可能已被打出、消耗或战斗已重置）。" + AvailableSameCard(step.Card),
                    "无");
            }

            if (!string.Equals(located.Pile, "hand", StringComparison.OrdinalIgnoreCase))
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：uid={step.Uid}（{located.Card.Id.Entry} +{located.Card.CurrentUpgradeLevel}）在{located.PileLabel}，不在手牌。" + AvailableSameCard(step.Card),
                    located.Pile);
            }

            if (located.Card.CurrentUpgradeLevel != expectedLevel)
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：uid={step.Uid} 的升级等级是 +{located.Card.CurrentUpgradeLevel}，牌序要求 +{expectedLevel}。" + AvailableSameCard(step.Card),
                    "手牌");
            }

            if (!string.IsNullOrWhiteSpace(step.Card) && !Matches(located.Card, step.Card, null))
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：uid={step.Uid} 实际是「{located.Card.Title}」({located.Card.Id.Entry})，牌序写的是「{step.Card}」。",
                    "手牌");
            }

            return new CardMatchResult(located.Card, null, "手牌");
        }

        if (!string.IsNullOrWhiteSpace(step.StateKey) || step.Occurrence.HasValue)
        {
            var hand = pcs.Hand.Cards;
            var candidates = new List<CardModel>();
            var reasons = new List<string>();
            foreach (var card in hand)
            {
                if (!string.IsNullOrWhiteSpace(step.Card) && !Matches(card, step.Card, null)) continue;
                if (card.CurrentUpgradeLevel != expectedLevel) continue;
                if (!string.IsNullOrWhiteSpace(step.StateKey))
                {
                    if (!SolverStateKey.Matches(card, step.StateKey, out var why))
                    {
                        reasons.Add($"uid={GetUid(card)}: {why}");
                        continue;
                    }
                }
                candidates.Add(card);
            }
            if (candidates.Count == 0)
            {
                var detail = reasons.Count == 0 ? "" : " 不匹配原因：" + string.Join("；", reasons.Take(4));
                return new CardMatchResult(null,
                    $"精准匹配失败：没有副本同时满足 cardId={step.Card ?? "?"}、+{expectedLevel}、stateKey。 " +
                    AvailableSameCard(step.Card) + detail, "手牌");
            }
            var occurrence = step.Occurrence ?? (candidates.Count == 1 ? 0 : (int?)null);
            if (occurrence == null)
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：有 {candidates.Count} 张同名同升级副本满足 stateKey，但牌序没写 occurrence，无法确定是哪一张。",
                    "手牌");
            }
            if (occurrence < 0 || occurrence >= candidates.Count)
            {
                if (candidates.Count == 1)
                {
                    Log.Warn($"occurrence={occurrence} 越界，但同签名只剩 1 张，按唯一候选执行。");
                    return new CardMatchResult(candidates[0], null, "手牌（唯一同签名）");
                }
                return new CardMatchResult(null,
                    $"精准匹配失败：occurrence={occurrence} 越界（同签名候选 {candidates.Count} 张）。",
                    "手牌");
            }
            return new CardMatchResult(candidates[occurrence.Value], null, "手牌（stateKey/occurrence）");
        }
        if (!string.IsNullOrWhiteSpace(step.Pile) && step.PileIndex.HasValue)
        {
            if (!string.Equals(step.Pile, "hand", StringComparison.OrdinalIgnoreCase))
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：出牌步骤只能用 pile=hand；写的是 {step.Pile}。",
                    step.Pile);
            }

            var hand = pcs.Hand.Cards;
            if (step.PileIndex.Value < 0 || step.PileIndex.Value >= hand.Count)
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：手牌位置 {step.PileIndex} 越界（当前手牌 {hand.Count} 张）。" + AvailableSameCard(step.Card),
                    "手牌");
            }

            var card = hand[step.PileIndex.Value];
            if (!string.IsNullOrWhiteSpace(step.Card) && !Matches(card, step.Card, null))
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：手牌位置 {step.PileIndex} 是「{card.Title}」({card.Id.Entry})，不是「{step.Card}」。",
                    "手牌");
            }
            if (card.CurrentUpgradeLevel != expectedLevel)
            {
                return new CardMatchResult(null,
                    $"精准匹配失败：手牌位置 {step.PileIndex} 的「{card.Title}」是 +{card.CurrentUpgradeLevel}，要求 +{expectedLevel}。",
                    "手牌");
            }
            return new CardMatchResult(card, null, "手牌（按位置）");
        }

        return new CardMatchResult(null,
            "精准匹配失败：该步骤既没有 uid，也没有 pile+pileIndex。请从快照复制 uid，或切换为模糊模式。",
            "无");
    }

    private static CardMatchResult FindFuzzy(PlanStep step, MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState pcs)
    {
        var hand = pcs.Hand.Cards;
        if (step.Uid.HasValue)
        {
            foreach (var card in hand)
            {
                if (GetUid(card) == step.Uid.Value && (string.IsNullOrWhiteSpace(step.Card) || Matches(card, step.Card, null)))
                {
                    return new CardMatchResult(card, null, "手牌（uid 命中）");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(step.Card))
        {
            foreach (var card in hand)
            {
                if (Matches(card, step.Card, null)) return new CardMatchResult(card, null, "手牌（模糊）");
            }
        }

        var location = DescribePiles(step);
        var id = step.Card ?? (step.Uid.HasValue ? $"uid={step.Uid}" : "?");
        return new CardMatchResult(null, $"模糊匹配失败：手牌里没有「{id}」（同名牌在：{location}）。", location);
    }

    private static (CardModel? Card, string Pile, string PileLabel) FindByUid(long uid)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return (null, "", "无");
        foreach (var entry in new[]
                 {
                     (pcs.Hand, "hand", "手牌"),
                     (pcs.DrawPile, "draw", "抽牌堆"),
                     (pcs.DiscardPile, "discard", "弃牌堆"),
                     (pcs.ExhaustPile, "exhaust", "消耗堆"),
                     (pcs.PlayPile, "play", "出牌区"),
                 })
        {
            var pile = entry.Item1;
            var key = entry.Item2;
            var label = entry.Item3;
            foreach (var card in pile.Cards)
            {
                if (GetUid(card) == uid) return (card, key, label);
            }
        }
        return (null, "", "无");
    }

    private static string AvailableSameCard(string? cardId)
    {
        if (string.IsNullOrWhiteSpace(cardId)) return "";
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return "";
        var copies = new List<string>();
        foreach (var (pile, label) in new[]
                 {
                     (pcs.Hand, "手牌"),
                     (pcs.DrawPile, "抽牌堆"),
                     (pcs.DiscardPile, "弃牌堆"),
                     (pcs.ExhaustPile, "消耗堆"),
                     (pcs.PlayPile, "出牌区"),
                 })
        {
            foreach (var card in pile.Cards)
            {
                if (Matches(card, cardId, null))
                {
                    copies.Add($"{label}：uid={GetUid(card)} +{card.CurrentUpgradeLevel}");
                }
            }
        }
        return copies.Count == 0 ? "（没有同名牌副本）" : " 同名牌副本：" + string.Join("；", copies);
    }

    private static string DescribePiles(PlanStep step)
    {
        var pcs = CombatAccess.Pcs;
        if (pcs == null) return "无";

        var found = new List<string>();
        void Check(CardPile pile, string name)
        {
            foreach (var card in pile.Cards)
            {
                var hit = step.Uid.HasValue && GetUid(card) == step.Uid.Value && string.IsNullOrWhiteSpace(step.Card);
                hit |= !string.IsNullOrWhiteSpace(step.Card) && Matches(card, step.Card!, step.Upgraded);
                if (hit && !found.Contains(name)) found.Add(name);
            }
        }

        Check(pcs.DrawPile, "抽牌堆");
        Check(pcs.DiscardPile, "弃牌堆");
        Check(pcs.ExhaustPile, "消耗堆");
        Check(pcs.PlayPile, "出牌区");
        return found.Count == 0 ? "不在战斗牌堆" : string.Join("、", found);
    }

    public static string Name(CardModel card) => card.Title;

    public static int DisplayCost(CardModel card)
    {
        try
        {
            return card.EnergyCost.GetWithModifiers(CostModifiers.All);
        }
        catch
        {
            return 0;
        }
    }

    public static bool TryCanPlay(CardModel card, out string reason)
    {
        try
        {
            if (card.CanPlay(out var why, out _))
            {
                reason = "";
                return true;
            }
            reason = Describe(why);
            return false;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return false;
        }
    }

    public static string Describe(UnplayableReason reason)
    {
        if (reason == UnplayableReason.None) return "可打出";
        var parts = new List<string>();
        if (reason.HasFlag(UnplayableReason.HasUnplayableKeyword)) parts.Add("不可打出");
        if (reason.HasFlag(UnplayableReason.BlockedByHook)) parts.Add("被效果禁止");
        if (reason.HasFlag(UnplayableReason.BlockedByCardLogic)) parts.Add("卡牌自身条件不满足");
        if (reason.HasFlag(UnplayableReason.EnergyCostTooHigh)) parts.Add("能量不足");
        if (reason.HasFlag(UnplayableReason.StarCostTooHigh)) parts.Add("星星不足");
        if (reason.HasFlag(UnplayableReason.NoLivingAllies)) parts.Add("没有可选的存活友军");
        return parts.Count == 0 ? reason.ToString() : string.Join("、", parts);
    }
}





