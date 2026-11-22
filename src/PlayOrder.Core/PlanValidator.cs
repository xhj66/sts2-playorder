namespace PlayOrder.Core;

public static class PlanValidator
{
    public static readonly string[] Policies = { "stop", "skip" };
    public static readonly string[] Connectors = { "and", "or" };
    public static readonly string[] MatchModes = { "fuzzy", "exact" };
    public static readonly string[] StepModes = { "inherit", "fuzzy", "exact" };
    public static readonly string[] Piles = { "hand", "draw", "discard", "exhaust", "play" };

    public static void Normalize(PlayOrderPlan plan)
    {
        plan.Schema = string.IsNullOrWhiteSpace(plan.Schema) ? PlayOrderPlan.CurrentSchema : plan.Schema.Trim();
        plan.Steps ??= new List<PlanStep>();
        plan.Options ??= new PlanOptions();
        plan.Options.MatchMode = string.IsNullOrWhiteSpace(plan.Options.MatchMode) ? "fuzzy" : plan.Options.MatchMode.Trim().ToLowerInvariant();
        NormalizeSteps(plan.Steps);
    }

    private static void NormalizeSteps(List<PlanStep> steps)
    {
        foreach (var step in steps)
        {
            step.Card = step.Card?.Trim();
            step.Potion = step.Potion?.Trim();
            step.ChooseCard = step.ChooseCard?.Trim();
            step.Match = string.IsNullOrWhiteSpace(step.Match) ? null : step.Match.Trim().ToLowerInvariant();
            step.Pile = string.IsNullOrWhiteSpace(step.Pile) ? null : step.Pile.Trim().ToLowerInvariant();
            if (step.Choices != null)
            {
                foreach (var c in step.Choices) c.Card = c.Card?.Trim();
            }

            if (step.Loop != null)
            {
                step.Loop.Mode = step.Loop.Mode?.Trim().ToLowerInvariant() ?? "count";
                step.Loop.MatchMode = string.IsNullOrWhiteSpace(step.Loop.MatchMode) ? null : step.Loop.MatchMode.Trim().ToLowerInvariant();
                step.Loop.Conditions ??= new List<LoopCondition>();
                step.Loop.Steps ??= new List<PlanStep>();
                NormalizeConditions(step.Loop.Conditions);
                NormalizeSteps(step.Loop.Steps);
            }

            if (step.If != null)
            {
                step.If.Conditions ??= new List<LoopCondition>();
                step.If.Then ??= new List<PlanStep>();
                step.If.Else ??= new List<PlanStep>();
                NormalizeConditions(step.If.Conditions);
                NormalizeSteps(step.If.Then);
                NormalizeSteps(step.If.Else);
            }
        }
    }

    private static void NormalizeConditions(List<LoopCondition> conditions)
    {
        foreach (var condition in conditions)
        {
            condition.Op = condition.Op?.Trim() ?? ">=";
            condition.Connector = condition.Connector?.Trim().ToLowerInvariant() ?? "and";
            NormalizeOperand(condition.Left);
            NormalizeOperand(condition.Right);
        }
    }

    private static void NormalizeOperand(ConditionOperand operand)
    {
        operand.Kind = operand.Kind?.Trim().ToLowerInvariant() ?? "number";
        operand.Metric = operand.Metric?.Trim();
        operand.PowerId = operand.PowerId?.Trim();
        operand.CardId = operand.CardId?.Trim();
        operand.Scope = operand.Scope?.Trim().ToLowerInvariant() ?? "self";
        operand.EnemySlot = string.IsNullOrWhiteSpace(operand.EnemySlot) ? null : operand.EnemySlot.Trim();
    }

    public static List<string> Validate(PlayOrderPlan plan)
    {
        var errors = new List<string>();
        if (!string.Equals(plan.Schema, PlayOrderPlan.CurrentSchema, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"不支持的牌序版本：{plan.Schema}（当前支持 {PlayOrderPlan.CurrentSchema}）。旧格式请手动迁移。");
            return errors;
        }

        if (plan.Steps.Count == 0)
        {
            errors.Add("牌序为空。");
            return errors;
        }

        ValidateOptions(plan.Options, errors);
        var mode = NormalizeMode(plan.Options.MatchMode);
        var seenUids = new HashSet<long>();
        ValidateSteps(plan.Steps, errors, "牌序", insideLoop: false, insideIf: false, inheritedMode: mode, seenUids);
        return errors;
    }

    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase) ? "exact" : "fuzzy";

    private static void ValidateSteps(
        List<PlanStep> steps,
        List<string> errors,
        string path,
        bool insideLoop,
        bool insideIf,
        string inheritedMode,
        HashSet<long> seenUids)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var no = $"{path}第 {i + 1} 步";

            var stepMode = step.Match switch
            {
                "exact" => "exact",
                "fuzzy" => "fuzzy",
                _ => inheritedMode,
            };

            if (step.Loop != null)
            {
                if (insideLoop) errors.Add($"{no}：不支持嵌套循环。");
                ValidateLoop(step.Loop, errors, no, insideIf, stepMode, seenUids);
                continue;
            }

            if (step.If != null)
            {
                if (insideIf) errors.Add($"{no}：不支持 IF 嵌套 IF。");
                ValidateIf(step.If, errors, no, insideLoop, stepMode, seenUids);
                continue;
            }

            var typeCount = 0;
            if (!string.IsNullOrWhiteSpace(step.Comment)) typeCount++;
            if (!string.IsNullOrWhiteSpace(step.Card)) typeCount++;
            if (!string.IsNullOrWhiteSpace(step.Potion) && step.DiscardPotion != true) typeCount++;
            if (step.DiscardPotion == true) typeCount++;
            if (step.EndTurn == true) typeCount++;
            if (!string.IsNullOrWhiteSpace(step.ChooseCard)) typeCount++;

            if (typeCount == 0)
            {
                errors.Add($"{no}没有指定类型（comment / card / potion / discardPotion / endTurn / chooseCard / loop / if）。");
                continue;
            }
            if (typeCount > 1)
            {
                errors.Add($"{no}同时指定了多个类型，只能保留一个。");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(step.Match) && !StepModes.Contains(step.Match))
            {
                errors.Add($"{no}的 match 不支持：{step.Match}（inherit/fuzzy/exact）。");
            }

            if (step.Uid.HasValue && string.IsNullOrWhiteSpace(step.Card) && string.IsNullOrWhiteSpace(step.ChooseCard))
            {
                errors.Add($"{no}的 uid 只能用于卡牌或预装选牌步骤。");
            }
            if (step.DiscardPotion == true && string.IsNullOrWhiteSpace(step.Potion))
            {
                errors.Add($"{no}是丢弃药水，必须写 potion。");
            }
            if (step.UpgradeLevel is < 0)
            {
                errors.Add($"{no}的 upgradeLevel 不能为负。");
            }
            if (step.Occurrence is < 0) errors.Add($"{no}的 occurrence 不能为负。");
            if (step.PileIndex is < 0)
            {
                errors.Add($"{no}的 pileIndex 不能为负。");
            }
            if (!string.IsNullOrWhiteSpace(step.Pile) && !Piles.Contains(step.Pile))
            {
                errors.Add($"{no}的 pile 不支持：{step.Pile}。");
            }
            if (!string.IsNullOrWhiteSpace(step.Pile) ^ step.PileIndex.HasValue)
            {
                errors.Add($"{no}：pile 和 pileIndex 必须同时写或同时省略。");
            }

            // exact identity checks for card steps
            if (string.Equals(stepMode, "exact", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(step.Card))
            {
                var hasUid = step.Uid.HasValue;
                var hasPile = !string.IsNullOrWhiteSpace(step.Pile) && step.PileIndex.HasValue;
                var hasState = !string.IsNullOrWhiteSpace(step.StateKey) || step.Occurrence.HasValue;
                if (!hasUid && !hasPile && !hasState)
                {
                    errors.Add($"{no}：精准模式必须写 uid、stateKey/occurrence，或同时写 pile+pileIndex。");
                }
                if (hasUid && !seenUids.Add(step.Uid!.Value))
                {
                    errors.Add($"{no}：uid={step.Uid} 在牌序中被重复引用（精准模式下第二次会找不到）。");
                }
            }

            if (step.Choices != null)
            {
                foreach (var choice in step.Choices)
                {
                    if (choice.Occurrence is < 0) errors.Add($"{no}的 choices occurrence 不能为负。");
                    if (string.IsNullOrWhiteSpace(choice.Card) && !choice.Uid.HasValue)
                    {
                        errors.Add($"{no}的 choices 里有一项既没有 card 也没有 uid。");
                    }
                    if (string.Equals(stepMode, "exact", StringComparison.OrdinalIgnoreCase)
                        && !choice.Uid.HasValue
                        && string.IsNullOrWhiteSpace(choice.StateKey)
                        && !choice.Occurrence.HasValue)
                    {
                        errors.Add($"{no}：精准模式的 choices 必须写 uid、stateKey 或 occurrence。");
                    }
                    if (choice.Uid.HasValue && !seenUids.Add(choice.Uid.Value))
                    {
                        errors.Add($"{no}：choices 的 uid={choice.Uid} 被重复引用。");
                    }
                }
            }

            if (step.Target != null)
            {
                var sources = 0;
                if (step.Target.CombatId.HasValue) sources++;
                if (step.Target.Index.HasValue) sources++;
                if (!string.IsNullOrWhiteSpace(step.Target.Slot)) sources++;
                if (!string.IsNullOrWhiteSpace(step.Target.Policy)) sources++;
                if (sources > 1) errors.Add($"{no}的 target 同时指定了多个来源。");
                if (sources == 0) errors.Add($"{no}的 target 是空的。");
                if (step.DiscardPotion == true || step.EndTurn == true || !string.IsNullOrWhiteSpace(step.ChooseCard))
                {
                    errors.Add($"{no}是 {step.Kind}，不能带 target。");
                }
            }
        }
    }

    private static void ValidateLoop(
        LoopSpec loop,
        List<string> errors,
        string path,
        bool insideIf,
        string inheritedMode,
        HashSet<long> seenUids)
    {
        var mode = (loop.Mode ?? "count").ToLowerInvariant();
        if (mode != "count" && mode != "conditions")
        {
            errors.Add($"{path}：循环模式不支持：{loop.Mode}。");
        }
        if (loop.Steps.Count == 0)
        {
            errors.Add($"{path}：循环体为空。");
        }

        if (!string.IsNullOrWhiteSpace(loop.MatchMode) && !MatchModes.Contains(loop.MatchMode))
        {
            errors.Add($"{path}：循环 matchMode 不支持：{loop.MatchMode}。");
        }
        var loopMode = string.IsNullOrWhiteSpace(loop.MatchMode) ? inheritedMode : NormalizeMode(loop.MatchMode);

        if (mode == "count")
        {
            if (loop.Count < 0 || loop.Count > 1_000_000)
            {
                errors.Add($"{path}：循环次数超出范围。");
            }
            if (loop.Conditions.Count > 0) errors.Add($"{path}：次数模式不能再填终止条件。");
        }
        else
        {
            if (loop.Conditions.Count == 0) errors.Add($"{path}：条件模式至少需要 1 个终止条件。");
            if (loop.Conditions.Count > 8) errors.Add($"{path}：条件最多 8 个。");
        }

        ValidateConditions(loop.Conditions, errors, path, loopMode, seenUids);
        ValidateSteps(loop.Steps, errors, path + " 循环内", insideLoop: true, insideIf: insideIf, inheritedMode: loopMode, seenUids);
    }

    private static void ValidateIf(
        IfSpec ifSpec,
        List<string> errors,
        string path,
        bool insideLoop,
        string inheritedMode,
        HashSet<long> seenUids)
    {
        if (ifSpec.Conditions.Count == 0) errors.Add($"{path}：IF 至少需要 1 个条件。");
        if (ifSpec.Conditions.Count > 8) errors.Add($"{path}：IF 条件最多 8 个。");
        if (ifSpec.Then.Count == 0) errors.Add($"{path}：IF 的 then 不能为空。");

        ValidateConditions(ifSpec.Conditions, errors, path, inheritedMode, seenUids);
        ValidateSteps(ifSpec.Then, errors, path + " THEN", insideLoop, insideIf: true, inheritedMode, seenUids);
        if (ifSpec.Else.Count > 0)
        {
            ValidateSteps(ifSpec.Else, errors, path + " ELSE", insideLoop, insideIf: true, inheritedMode, seenUids);
        }
    }

    private static void ValidateConditions(
        List<LoopCondition> conditions,
        List<string> errors,
        string path,
        string mode,
        HashSet<long> seenUids)
    {
        for (var i = 0; i < conditions.Count; i++)
        {
            var condition = conditions[i];
            var no = $"{path} 条件 {i + 1}";
            if (i > 0 && !Connectors.Contains((condition.Connector ?? "and").ToLowerInvariant()))
            {
                errors.Add($"{no}：连接符不支持：{condition.Connector}。");
            }
            if (!PlanMetrics.Ops.Contains(condition.Op)) errors.Add($"{no}：比较符不支持：{condition.Op}。");
            ValidateOperand(condition.Left, errors, no + " 左值", mode, seenUids);
            ValidateOperand(condition.Right, errors, no + " 右值", mode, seenUids);
        }
    }

    private static void ValidateOperand(
        ConditionOperand operand,
        List<string> errors,
        string path,
        string mode,
        HashSet<long> seenUids)
    {
        var kind = (operand.Kind ?? "number").ToLowerInvariant();
        if (kind == "number")
        {
            if (!operand.Number.HasValue) errors.Add($"{path}：常数没有填数字。");
            return;
        }
        if (kind != "metric")
        {
            errors.Add($"{path}：值类型不支持：{operand.Kind}。");
            return;
        }
        if (string.IsNullOrWhiteSpace(operand.Metric) || !PlanMetrics.All.Contains(operand.Metric, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"{path}：指标不支持：{operand.Metric}。");
            return;
        }

        var scope = (operand.Scope ?? "self").ToLowerInvariant();
        if (scope != "self" && scope != "enemy") errors.Add($"{path}：对象不支持：{operand.Scope}。");
        if (scope == "enemy" && PlanMetrics.IsSelfOnly(operand.Metric))
        {
            errors.Add($"{path}：指标 {operand.Metric} 只能用于我方。");
        }
        var enemyMetric = (operand.Metric ?? "").StartsWith("enemy", StringComparison.OrdinalIgnoreCase);
        if (enemyMetric && scope != "enemy")
        {
            errors.Add($"{path}：指标 {operand.Metric} 必须指定敌人对象。");
        }
        if (operand.EnemyIndex is < 0) errors.Add($"{path}：敌人序号不能为负。");

        if (string.Equals(operand.Metric, "power", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(operand.PowerId))
        {
            errors.Add($"{path}：power 指标必须填 powerId。");
        }
        var needsCard = PlanMetrics.IsCardMetric(operand.Metric)
                        || string.Equals(operand.Metric, "handCardCount", StringComparison.OrdinalIgnoreCase);
        if (needsCard && string.IsNullOrWhiteSpace(operand.CardId) && !operand.Uid.HasValue)
        {
            errors.Add($"{path}：{operand.Metric} 指标必须填 cardId（精准可填 uid）。");
        }
        if (string.Equals(mode, "exact", StringComparison.OrdinalIgnoreCase)
            && (PlanMetrics.IsCardMetric(operand.Metric) || string.Equals(operand.Metric, "handCardCount", StringComparison.OrdinalIgnoreCase))
            && !operand.Uid.HasValue)
        {
            errors.Add($"{path}：精准模式的条件卡牌指标必须写 uid。");
        }
        if (operand.Uid.HasValue && !seenUids.Add(operand.Uid.Value))
        {
            errors.Add($"{path}：uid={operand.Uid} 被重复引用。");
        }
    }

    private static void ValidateOptions(PlanOptions options, List<string> errors)
    {
        if (!Policies.Contains(options.OnMissingCard, StringComparer.OrdinalIgnoreCase))
            errors.Add($"options.onMissingCard 不支持：{options.OnMissingCard}。");
        if (!Policies.Contains(options.OnUnplayable, StringComparer.OrdinalIgnoreCase))
            errors.Add($"options.onUnplayable 不支持：{options.OnUnplayable}。");
        if (!new[] { "stop", "skip", "lowestHp", "firstAlive" }.Contains(options.TargetFallback, StringComparer.OrdinalIgnoreCase))
            errors.Add($"options.targetFallback 不支持：{options.TargetFallback}。");
        if (options.StepDelayMs < 0 || options.StepDelayMs > 10000)
            errors.Add($"options.stepDelayMs 超出范围。");
        if (!MatchModes.Contains(options.MatchMode, StringComparer.OrdinalIgnoreCase))
            errors.Add($"options.matchMode 不支持：{options.MatchMode}（fuzzy / exact）。");
    }
}



