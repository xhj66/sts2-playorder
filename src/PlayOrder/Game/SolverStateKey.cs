using System.Globalization;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace PlayOrder.Game;

/// <summary>
/// Conservative matcher for CombatSolver's CardStateKey. Only fields that affect whether a
/// physical card is the same playable card are compared; unknown fields are ignored.
/// </summary>
public static class SolverStateKey
{
    public static bool Matches(CardModel card, string? stateKey, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(stateKey))
        {
            reason = "没有 stateKey";
            return false;
        }

        var parts = stateKey.Split('|');
        var head = parts[0];
        var plus = head.LastIndexOf('+');
        if (plus <= 0 || !int.TryParse(head[(plus + 1)..], out var upgrade))
        {
            reason = $"无法解析卡牌头：{head}";
            return false;
        }
        var id = head[..plus];
        if (!string.Equals(id, card.Id.Entry, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"cardId 不同（期望 {id}，实际 {card.Id.Entry}）";
            return false;
        }
        if (upgrade != card.CurrentUpgradeLevel)
        {
            reason = $"升级等级不同（期望 +{upgrade}，实际 +{card.CurrentUpgradeLevel}）";
            return false;
        }

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in parts.Skip(1))
        {
            var eq = part.IndexOf('=');
            if (eq > 0) fields[part[..eq]] = part[(eq + 1)..];
        }

        if (fields.TryGetValue("energy", out var energy) && !MatchEnergy(energy, card.EnergyCost.CostsX, card.EnergyCost.Canonical, CardResolver.DisplayCost(card), out reason)) return false;
        if (fields.TryGetValue("stars", out var stars) && !MatchPair(stars, card.HasStarCostX, card.BaseStarCost, out reason)) return false;
        if (fields.TryGetValue("replay", out var replay) && !MatchIntPair(replay, card.BaseReplayCount, card.ExtraReplayThisTurn, out reason)) return false;

        // 求解器的 exhaust/sly/retain 布尔位是临时状态，和 keywords 里的固有词条并不一致
        // （例如计算下注：exhaust=False 但 keywords=Exhaust）。以 keywords 为准，忽略这三个布尔位。

        if (fields.TryGetValue("keywords", out var keywords) && !MatchKeywords(card, keywords, out reason)) return false;
        if (fields.TryGetValue("vars", out var vars) && !MatchVars(card, vars, out reason)) return false;

        return true;
    }

    private static bool MatchPair(string value, bool expectedFlag, int expectedValue, out string reason)
    {
        reason = "";
        var colon = value.IndexOf(':');
        if (colon < 0)
        {
            reason = $"无法解析成对字段：{value}";
            return false;
        }
        var flagText = value[..colon];
        if (!bool.TryParse(flagText, out var flag))
        {
            reason = $"无法解析布尔位：{flagText}";
            return false;
        }
        if (flag != expectedFlag)
        {
            reason = $"布尔位不同（期望 {flag}，实际 {expectedFlag}）";
            return false;
        }
        if (!int.TryParse(value[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            reason = $"无法解析数值：{value[(colon + 1)..]}";
            return false;
        }
        if (number != expectedValue)
        {
            reason = $"数值不同（期望 {number}，实际 {expectedValue}）";
            return false;
        }
        return true;
    }

    private static bool MatchEnergy(string value, bool expectedFlag, int canonical, int current, out string reason)
    {
        reason = "";
        var colon = value.IndexOf(':');
        if (colon < 0
            || !bool.TryParse(value[..colon], out var flag)
            || !int.TryParse(value[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            reason = $"无法解析费用字段：{value}";
            return false;
        }
        if (flag != expectedFlag)
        {
            reason = $"X 费标记不同（期望 {flag}，实际 {expectedFlag}）";
            return false;
        }
        // 求解器的 energy 有时记录基础费用，有时记录当前临时费用（带 cost-state）。
        // 两者任一相等都视为同一张可出牌；否则再报错。
        if (number != canonical && number != current)
        {
            reason = $"费用不同（期望 {number}，基础 {canonical} / 当前 {current}）";
            return false;
        }
        return true;
    }
    private static bool MatchIntPair(string value, int expectedA, int expectedB, out string reason)
    {
        reason = "";
        var parts = value.Split(':');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var a)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
        {
            reason = $"无法解析整数对：{value}";
            return false;
        }
        if (a != expectedA || b != expectedB)
        {
            reason = $"重放数不同（期望 {a}:{b}，实际 {expectedA}:{expectedB}）";
            return false;
        }
        return true;
    }
    private static bool MatchFlag(string value, bool actual, out string reason)
    {
        reason = "";
        if (!bool.TryParse(value, out var expected))
        {
            reason = $"无法解析布尔：{value}";
            return false;
        }
        if (expected != actual)
        {
            reason = $"标记不同（期望 {expected}，实际 {actual}）";
            return false;
        }
        return true;
    }

    private static bool MatchKeywords(CardModel card, string value, out string reason)
    {
        reason = "";
        var text = value.Trim();
        if (text.Length == 0) return true;
        foreach (var raw in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var keyword = raw.Trim();
            if (keyword.Length == 0) continue;
            if (!HasKeyword(card, keyword))
            {
                reason = $"缺少关键词 {keyword}";
                return false;
            }
        }
        return true;
    }

    private static bool MatchVars(CardModel card, string value, out string reason)
    {
        reason = "";
        foreach (var raw in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = raw.IndexOf('=');
            if (eq <= 0) continue;
            var key = raw[..eq].Trim();
            var number = raw[(eq + 1)..].Trim();
            if (!decimal.TryParse(number, NumberStyles.Number, CultureInfo.InvariantCulture, out var expected)) continue;
            if (!card.DynamicVars.TryGetValue(key, out var variable)) continue;
            if (variable.BaseValue != expected)
            {
                reason = $"动态变量 {key} 不同（期望 {expected}，实际 {variable.BaseValue}）";
                return false;
            }
        }
        return true;
    }

    private static bool HasKeyword(CardModel card, string keyword)
        => card.Keywords.Any(k => string.Equals(k.ToString(), keyword, StringComparison.OrdinalIgnoreCase));
}




