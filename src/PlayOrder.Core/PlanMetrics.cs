namespace PlayOrder.Core;

public static class PlanMetrics
{
    public static readonly Dictionary<string, string> DefaultOps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hp"] = ">=",
        ["maxHp"] = ">=",
        ["block"] = ">=",
        ["energy"] = ">=",
        ["stars"] = ">=",
        ["turn"] = "==",
        ["handCount"] = ">=",
        ["drawCount"] = ">=",
        ["discardCount"] = ">=",
        ["exhaustCount"] = ">=",
        ["handCardCount"] = ">=",
        ["power"] = ">=",
        ["cardDamage"] = ">=",
        ["cardHits"] = ">=",
        ["cardTotalDamage"] = ">=",
        ["incomingDamage"] = "<=",
        ["aliveEnemies"] = "<=",
        ["enemyAlive"] = "==",
        ["enemyHittable"] = "==",
        ["enemyDeathCount"] = ">=",
        ["enemyDiedThisTurn"] = "==",
        ["enemyDeathCountThisTurn"] = ">=",
    };

    public static readonly string[] All = DefaultOps.Keys.ToArray();

    public static readonly string[] CardMetrics = { "cardDamage", "cardHits", "cardTotalDamage" };

    public static readonly string[] Ops = { ">", ">=", "<", "<=", "==" };

    public static string DefaultOp(string? metric)
        => metric != null && DefaultOps.TryGetValue(metric, out var op) ? op : ">=";

    public static bool IsCardMetric(string? metric)
        => metric != null && CardMetrics.Contains(metric, StringComparer.OrdinalIgnoreCase);

    public static bool IsSelfOnly(string? metric)
        => string.Equals(metric, "energy", StringComparison.OrdinalIgnoreCase)
        || string.Equals(metric, "turn", StringComparison.OrdinalIgnoreCase)
        || string.Equals(metric, "stars", StringComparison.OrdinalIgnoreCase);

    public static string Label(string metric) => metric switch
    {
        "hp" => "生命",
        "maxHp" => "最大生命",
        "block" => "格挡",
        "energy" => "能量",
        "stars" => "星星",
        "turn" => "当前回合数",
        "handCount" => "手牌数",
        "drawCount" => "抽牌堆数",
        "discardCount" => "弃牌堆数",
        "exhaustCount" => "消耗堆数",
        "handCardCount" => "手牌中指定卡数量",
        "power" => "能力层数",
        "cardDamage" => "卡牌伤害",
        "cardHits" => "卡牌攻击次数",
        "cardTotalDamage" => "卡牌总伤害",
        "incomingDamage" => "即将受到伤害",
        "aliveEnemies" => "存活敌人数",
        "enemyAlive" => "目标敌人存活",
        "enemyHittable" => "目标敌人可选中",
        "enemyDeathCount" => "目标敌人累计死亡次数",
        "enemyDiedThisTurn" => "目标敌人本回合死亡",
        "enemyDeathCountThisTurn" => "目标敌人本回合死亡次数",
        _ => metric,
    };
}


