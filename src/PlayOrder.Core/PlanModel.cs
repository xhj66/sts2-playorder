using System.Text.Json.Serialization;

namespace PlayOrder.Core;

/// <summary>Root object of a play-order plan (schema sts2.playorder/v2).</summary>
public sealed class PlayOrderPlan
{
    public const string CurrentSchema = "sts2.playorder/v2";

    public string Schema { get; set; } = CurrentSchema;
    public string? Name { get; set; }
    public PlanOptions Options { get; set; } = new();
    /// <summary>Choices consumed before the first step (combat start / turn-1 start).</summary>
    public List<ChoiceSpec> StartChoices { get; set; } = new();

    public List<PlanStep> Steps { get; set; } = new();

    public PlayOrderPlan Clone()
    {
        return new PlayOrderPlan
        {
            Schema = Schema,
            Name = Name,
            Options = Options.Clone(),
            Steps = Steps.Select(s => s.Clone()).ToList(),
        StartChoices = StartChoices.Select(c => c.Clone()).ToList(),
        };
    }
}

public sealed class PlanOptions
{
    public string OnMissingCard { get; set; } = "stop";
    public string OnUnplayable { get; set; } = "stop";
    public string TargetFallback { get; set; } = "stop";
    public int StepDelayMs { get; set; } = 250;

    /// <summary>fuzzy | exact</summary>
    public string MatchMode { get; set; } = "fuzzy";

    public PlanOptions Clone() => new()
    {
        OnMissingCard = OnMissingCard,
        OnUnplayable = OnUnplayable,
        TargetFallback = TargetFallback,
        StepDelayMs = StepDelayMs,
        MatchMode = MatchMode,
    };
}

/// <summary>One step. Exactly one of the step type fields, or Loop, is set.</summary>
public sealed class PlanStep
{
    // ---- step types ----
    public string? Card { get; set; }
    public long? Uid { get; set; }
    public bool? Upgraded { get; set; }

    public string? Potion { get; set; }
    public int? Slot { get; set; }

    public bool? DiscardPotion { get; set; }
    public bool? EndTurn { get; set; }
    public string? ChooseCard { get; set; }

    // ---- shared ----
    public TargetSpec? Target { get; set; }
    public List<ChoiceSpec>? Choices { get; set; }

    /// <summary>inherit | exact | fuzzy</summary>
    public string? Match { get; set; }

    /// <summary>Exact upgrade level (0 = not upgraded).</summary>
    public int? UpgradeLevel { get; set; }

    /// <summary>Occurrence among same cardId + upgradeLevel copies in hand (0-based).</summary>
    public int? Occurrence { get; set; }

    /// <summary>CombatSolver CardStateKey (for diagnostics / state matching).</summary>
    public string? StateKey { get; set; }

    /// <summary>Standalone comment step (not executed).</summary>
    public string? Comment { get; set; }

    /// <summary>Trailing comment on an action step.</summary>
    public string? Note { get; set; }

    /// <summary>Optional exact identity fallback: hand/draw/discard/exhaust/play.</summary>
    public string? Pile { get; set; }

    /// <summary>Optional exact identity fallback: absolute index in that pile (0-based).</summary>
    public int? PileIndex { get; set; }

    // ---- loop / if containers ----
    public LoopSpec? Loop { get; set; }
    public IfSpec? If { get; set; }

    [JsonIgnore]
    public string Kind
    {
        get
        {
            if (Loop != null) return "loop";
            if (If != null) return "if";
            if (!string.IsNullOrWhiteSpace(Comment)) return "comment";
            if (DiscardPotion == true) return "discardPotion";
            if (EndTurn == true) return "endTurn";
            if (!string.IsNullOrWhiteSpace(ChooseCard)) return "chooseCard";
            if (!string.IsNullOrWhiteSpace(Card)) return "card";
            if (!string.IsNullOrWhiteSpace(Potion)) return "potion";
            return "unknown";
        }
    }

    public PlanStep Clone() => new()
    {
        Card = Card,
        Uid = Uid,
        Upgraded = Upgraded,
        Potion = Potion,
        Slot = Slot,
        DiscardPotion = DiscardPotion,
        EndTurn = EndTurn,
        ChooseCard = ChooseCard,
        Target = Target?.Clone(),
        Choices = Choices?.Select(c => c.Clone()).ToList(),
        Match = Match,
        UpgradeLevel = UpgradeLevel,
        Occurrence = Occurrence,
        StateKey = StateKey,
        Comment = Comment,
        Note = Note,
        Pile = Pile,
        PileIndex = PileIndex,
        Loop = Loop?.Clone(),
        If = If?.Clone(),
    };
}

public sealed class LoopSpec
{
    /// <summary>count | conditions</summary>
    public string Mode { get; set; } = "count";

    /// <summary>0 means infinite.</summary>
    public int Count { get; set; } = 10;

    /// <summary>inherit/exact/fuzzy; null = inherit from plan.</summary>
    public string? MatchMode { get; set; }

    public List<LoopCondition> Conditions { get; set; } = new();
    /// <summary>Choices consumed before the first step (combat start / turn-1 start).</summary>
    public List<ChoiceSpec> StartChoices { get; set; } = new();

    public List<PlanStep> Steps { get; set; } = new();

    public LoopSpec Clone() => new()
    {
        Mode = Mode,
        Count = Count,
        MatchMode = MatchMode,
        Conditions = Conditions.Select(c => c.Clone()).ToList(),
        Steps = Steps.Select(s => s.Clone()).ToList(),
        StartChoices = StartChoices.Select(c => c.Clone()).ToList(),
    };
}

public sealed class IfSpec
{
    public List<LoopCondition> Conditions { get; set; } = new();
    public List<PlanStep> Then { get; set; } = new();
    public List<PlanStep> Else { get; set; } = new();

    public IfSpec Clone() => new()
    {
        Conditions = Conditions.Select(c => c.Clone()).ToList(),
        Then = Then.Select(s => s.Clone()).ToList(),
        Else = Else.Select(s => s.Clone()).ToList(),
    };
}

public sealed class LoopCondition
{
    public ConditionOperand Left { get; set; } = new();

    /// <summary>&gt; &gt;= &lt; &lt;= ==</summary>
    public string Op { get; set; } = ">=";

    public ConditionOperand Right { get; set; } = new();

    /// <summary>and | or. Ignored for the first condition.</summary>
    public string Connector { get; set; } = "and";

    public LoopCondition Clone() => new()
    {
        Left = Left.Clone(),
        Op = Op,
        Right = Right.Clone(),
        Connector = Connector,
    };
}

public sealed class ConditionOperand
{
    /// <summary>number | metric</summary>
    public string Kind { get; set; } = "number";

    public decimal? Number { get; set; }

    /// <summary>hp, maxHp, block, energy, stars, handCount, drawCount, discardCount, exhaustCount,
    /// handCardCount, power, cardDamage, cardHits, cardTotalDamage, incomingDamage, aliveEnemies,
    /// enemyAlive, enemyHittable, enemyDeathCount, enemyDiedThisTurn, enemyDeathCountThisTurn</summary>
    public string? Metric { get; set; }

    /// <summary>Required for metric=power.</summary>
    public string? PowerId { get; set; }

    /// <summary>Required for cardDamage / cardHits / cardTotalDamage / handCardCount.</summary>
    public string? CardId { get; set; }

    /// <summary>Optional exact card instance for card metrics.</summary>
    public long? Uid { get; set; }

    /// <summary>self | enemy (enemy means the condition target enemy).</summary>
    public string Scope { get; set; } = "self";

    /// <summary>0-based index among ALL enemies (including dead/untargetable).</summary>
    public int? EnemyIndex { get; set; }

    /// <summary>Preferred enemy identity for conditions.</summary>
    public uint? EnemyCombatId { get; set; }

    /// <summary>Fallback enemy identity: follow the same slot across respawns.</summary>
    public string? EnemySlot { get; set; }

    public ConditionOperand Clone() => new()
    {
        Kind = Kind,
        Number = Number,
        Metric = Metric,
        PowerId = PowerId,
        CardId = CardId,
        Uid = Uid,
        Scope = Scope,
        EnemyIndex = EnemyIndex,
        EnemyCombatId = EnemyCombatId,
        EnemySlot = EnemySlot,
    };
}

public sealed class TargetSpec
{
    public uint? CombatId { get; set; }
    public int? Index { get; set; }
    public string? Slot { get; set; }

    /// <summary>lowestHp | firstAlive</summary>
    public string? Policy { get; set; }

    public TargetSpec Clone() => new()
    {
        CombatId = CombatId,
        Index = Index,
        Slot = Slot,
        Policy = Policy,
    };
}

public sealed class ChoiceSpec
{
    public string? Card { get; set; }
    public long? Uid { get; set; }
    public int? UpgradeLevel { get; set; }

    /// <summary>Occurrence among same cardId + upgradeLevel options (0-based).</summary>
    public int? Occurrence { get; set; }

    /// <summary>CombatSolver CardStateKey for this option.</summary>
    public string? StateKey { get; set; }

    /// <summary>True for choices generated by solver import; may use a safe first-option fallback.</summary>
    public bool FromSolver { get; set; }

    public ChoiceSpec Clone() => new()
    {
        Card = Card,
        Uid = Uid,
        UpgradeLevel = UpgradeLevel,
        Occurrence = Occurrence,
        StateKey = StateKey,
        FromSolver = FromSolver,
    };
}



