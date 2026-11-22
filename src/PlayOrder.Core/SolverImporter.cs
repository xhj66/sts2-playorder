using System.Text.Json;
using PlayOrder.Core;

namespace PlayOrder.Core;

public sealed record SolverCacheEntry(
    string Path,
    DateTime ModifiedAt,
    int StartTurn,
    int EndTurn,
    int ActionCount,
    double Score,
    bool AllEnemiesDead,
    int? CombatEndedTurn)
{
    public string Display =>
        $"{ModifiedAt:MM-dd HH:mm:ss}　第 {StartTurn}-{EndTurn} 回合　{ActionCount} 动作　评分 {Score:0}";
}

public sealed record SolverImportResult(
    PlayOrderPlan? Plan,
    List<string> Warnings,
    List<string> Errors);

/// <summary>Reads CombatSolver's route cache (<c>combat-solver-routes/*.json</c>) and converts
/// BestNode.Actions into a v2 plan. Read-only: never mutates the solver cache.</summary>
public static class SolverImporter
{
    public static string CacheDirectory => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SlayTheSpire2", "combat-solver-routes");

    public static IReadOnlyList<SolverCacheEntry> ListCaches()
    {
        var list = new List<SolverCacheEntry>();
        if (!Directory.Exists(CacheDirectory)) return list;

        foreach (var path in Directory.EnumerateFiles(CacheDirectory, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                var actions = root.TryGetProperty("BestNode", out var best)
                              && best.TryGetProperty("Actions", out var arr)
                    ? arr
                    : default;
                var count = actions.ValueKind == JsonValueKind.Array ? actions.GetArrayLength() : 0;
                var turns = new List<int>();
                if (count > 0)
                {
                    foreach (var action in actions.EnumerateArray())
                    {
                        if (action.TryGetProperty("Turn", out var t) && t.TryGetInt32(out var turn)) turns.Add(turn);
                    }
                }
                var start = root.TryGetProperty("StartTurnNumber", out var st) && st.TryGetInt32(out var startValue)
                    ? startValue
                    : (turns.Count > 0 ? turns.Min() : 1);
                var end = turns.Count > 0 ? turns.Max() : start;
                var score = 0d;
                if (root.TryGetProperty("ComparisonQuality", out var quality)
                    && quality.TryGetProperty("Score", out var scoreNode)
                    && scoreNode.TryGetDouble(out var scoreValue))
                {
                    score = scoreValue;
                }
                var allDead = root.TryGetProperty("Snapshot", out var snapshot)
                              && snapshot.TryGetProperty("AllEnemiesDead", out var dead)
                              && dead.ValueKind == JsonValueKind.True;
                int? combatEnded = null;
                if (root.TryGetProperty("CombatEndedTurn", out var ce) && ce.ValueKind == JsonValueKind.Number && ce.TryGetInt32(out var cev)) combatEnded = cev;

                list.Add(new SolverCacheEntry(path, File.GetLastWriteTime(path), start, end, count, score, allDead, combatEnded));
            }
            catch
            {
                // 坏缓存不阻塞列表；导入时再给具体错误。
            }
        }

        return list.OrderByDescending(x => x.ModifiedAt).ToList();
    }

    public static SolverImportResult Import(string path)
        => ImportText(File.ReadAllText(path), path);

    public static SolverImportResult ImportText(string text, string sourceLabel = "<memory>")
    {
        var warnings = new List<string>();
        var errors = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (!root.TryGetProperty("BestNode", out var best) || !best.TryGetProperty("Actions", out var actions)
                || actions.ValueKind != JsonValueKind.Array)
            {
                errors.Add("缓存里没有 BestNode.Actions，可能不是 CombatSolver 路线缓存。");
                return new SolverImportResult(null, warnings, errors);
            }

            var actionList = actions.EnumerateArray().ToList();
            if (actionList.Count == 0)
            {
                errors.Add("求解器路线是空的。");
                return new SolverImportResult(null, warnings, errors);
            }

            int startTurn = root.TryGetProperty("StartTurnNumber", out var st) && st.TryGetInt32(out var sv)
                ? sv
                : actionList.Min(a => ReadInt(a, "Turn", 1));
            bool allDead = root.TryGetProperty("Snapshot", out var snapshot)
                           && snapshot.TryGetProperty("AllEnemiesDead", out var dead)
                           && dead.ValueKind == JsonValueKind.True;
            int? combatEndedTurn = root.TryGetProperty("CombatEndedTurn", out var ce) && ce.ValueKind == JsonValueKind.Number && ce.TryGetInt32(out var cev)
                ? cev
                : null;

            var byTurn = actionList
                .GroupBy(a => ReadInt(a, "Turn", startTurn))
                .OrderBy(g => g.Key)
                .ToList();

            var plan = new PlayOrderPlan
            {
                Name = "solver",
                Options = new PlanOptions { MatchMode = "exact" },
            };

            var startChoices = new List<ChoiceSpec>();
            foreach (var action in actionList.Where(a => ReadInt(a, "Turn", startTurn) == startTurn && ReadInt(a, "Kind", 0) != 2))
            {
                if (action.TryGetProperty("TurnStartChoices", out var ts) && ts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var choice in ts.EnumerateArray())
                        if (ReadInt(choice, "Timing", 0) == 3) startChoices.AddRange(ReadChoice(choice));
                }
                if (action.TryGetProperty("Choice", out var primary) && primary.ValueKind == JsonValueKind.Object
                    && ReadInt(primary, "Timing", 0) == 3)
                {
                    startChoices.AddRange(ReadChoice(primary));
                }
            }
            if (startChoices.Count > 0) plan.StartChoices = startChoices;

            var lastTurn = byTurn.Count > 0 ? byTurn[^1].Key : startTurn;

            foreach (var group in byTurn)
            {
                var turn = group.Key;
                var body = new List<PlanStep>();
                var explicitEnd = false;
                var endTurnChoices = new List<ChoiceSpec>();
                var autoEnd = false;
                var hasAutoEndWithLaterAction = false;

                foreach (var action in group)
                {
                    var kind = ReadInt(action, "Kind", 0);
                    if (kind == 2)
                    {
                        explicitEnd = true;
                        endTurnChoices.AddRange(ReadChoices(action, "TurnStartChoices"));
                        continue;
                    }

                    if (autoEnd && kind != 2)
                    {
                        hasAutoEndWithLaterAction = true;
                    }

                    if (kind == 1)
                    {
                        var potion = new PlanStep
                        {
                            Potion = ReadString(action, "PotionId"),
                            Slot = ReadInt(action, "PotionSlot", -1) >= 0 ? ReadInt(action, "PotionSlot", -1) : null,
                            Choices = ReadActionChoices(action),
                        };
                        AddTarget(potion, action);
                        body.Add(potion);
                        continue;
                    }

                    var cardStep = new PlanStep
                    {
                        Card = ReadString(action, "CardId"),
                        UpgradeLevel = ReadInt(action, "CardUpgradeLevel", 0),
                        Occurrence = ReadInt(action, "CardOccurrence", 0),
                        StateKey = ReadString(action, "CardStateKey"),
                        Choices = ReadActionChoices(action),
                    };
                    AddTarget(cardStep, action);

                    var replay = ReadInt(action, "ReplayCount", 0);
                    if (replay > 0) cardStep.Note = $"求解器记录重放 {replay} 次";
                    var endsTurn = action.TryGetProperty("EndsPlayerTurn", out var ends) && ends.ValueKind == JsonValueKind.True;
                    if (endsTurn)
                    {
                        autoEnd = true;
                        cardStep.Note = string.IsNullOrWhiteSpace(cardStep.Note) ? "打出后结束回合" : cardStep.Note + "；打出后结束回合";
                    }
                    body.Add(cardStep);
                }

                if (hasAutoEndWithLaterAction)
                {
                    errors.Add($"第 {turn} 回合：有卡牌标记“打出后结束回合”，但求解器后面还有同回合动作，路线自相矛盾，拒绝导入。");
                    return new SolverImportResult(null, warnings, errors);
                }

                var shouldEnd = explicitEnd || autoEnd;
                // 最后一回合战斗已结束时，不再补 endTurn（否则执行器会等一个永远不会来的回合）。
                if (turn == lastTurn && (allDead || combatEndedTurn == turn))
                {
                    shouldEnd = false;
                } else if (autoEnd && !explicitEnd)
                {
                    shouldEnd = true;
                }

                if (shouldEnd)
                {
                    var end = new PlanStep { EndTurn = true };
                    if (endTurnChoices.Count > 0) end.Choices = endTurnChoices;
                    body.Add(end);
                }

                if (body.Count == 0) continue;

                plan.Steps.Add(new PlanStep { Comment = $"第 {turn} 回合" });
                plan.Steps.Add(new PlanStep
                {
                    If = new IfSpec
                    {
                        Conditions = new List<LoopCondition>
                        {
                            new()
                            {
                                Left = new ConditionOperand { Kind = "metric", Metric = "turn", Scope = "self" },
                                Op = "==",
                                Right = new ConditionOperand { Kind = "number", Number = turn },
                            },
                        },
                        Then = body,
                        Else = new List<PlanStep>(),
                    },
                });
            }

            var validation = PlanValidator.Validate(plan);
            if (validation.Count > 0)
            {
                errors.AddRange(validation);
                return new SolverImportResult(null, warnings, errors);
            }

            return new SolverImportResult(plan, warnings, errors);
        }
        catch (Exception ex)
        {
            errors.Add($"读取求解器路线失败（{sourceLabel}）：" + ex.Message);
            return new SolverImportResult(null, warnings, errors);
        }
    }

    private static void AddTarget(PlanStep step, JsonElement action)
    {
        var combatId = action.TryGetProperty("TargetCombatId", out var cid) && cid.ValueKind == JsonValueKind.Number && cid.TryGetUInt32(out var id) ? id : (uint?)null;
        var index = ReadInt(action, "TargetIndex", -1);
        if (combatId.HasValue) step.Target = new TargetSpec { CombatId = combatId.Value };
        else if (index >= 0) step.Target = new TargetSpec { Index = index };
    }

    private static List<ChoiceSpec> ReadActionChoices(JsonElement action)
    {
        var result = new List<ChoiceSpec>();
        var nested = action.TryGetProperty("NestedChoices", out var nestedNode) && nestedNode.ValueKind == JsonValueKind.Array
            ? nestedNode.EnumerateArray().ToList()
            : new List<JsonElement>();
        var before = ReadInt(action, "NestedChoicesBeforePrimary", 0);
        before = Math.Clamp(before, 0, nested.Count);

        for (var i = 0; i < before; i++) result.AddRange(ReadChoice(nested[i]));
        if (action.TryGetProperty("Choice", out var primary) && primary.ValueKind == JsonValueKind.Object)
            result.AddRange(ReadChoice(primary));
        for (var i = before; i < nested.Count; i++) result.AddRange(ReadChoice(nested[i]));
        return result;
    }

    private static List<ChoiceSpec> ReadChoices(JsonElement action, string property)
    {
        var result = new List<ChoiceSpec>();
        if (!action.TryGetProperty(property, out var node) || node.ValueKind != JsonValueKind.Array) return result;
        foreach (var choice in node.EnumerateArray()) result.AddRange(ReadChoice(choice));
        return result;
    }

    private static IEnumerable<ChoiceSpec> ReadChoice(JsonElement choice)
    {
        if (choice.ValueKind != JsonValueKind.Object
            || !choice.TryGetProperty("Cards", out var cards)
            || cards.ValueKind != JsonValueKind.Array) yield break;

        foreach (var card in cards.EnumerateArray())
        {
            yield return new ChoiceSpec
            {
                Card = ReadString(card, "CardId"),
                UpgradeLevel = ReadInt(card, "UpgradeLevel", 0),
                Occurrence = ReadInt(card, "OptionOccurrence", 0),
                StateKey = ReadString(card, "StateKey"),
                FromSolver = true,
            };
        }
    }

    private static string? ReadString(JsonElement element, string name)
        => element.TryGetProperty(name, out var node) && node.ValueKind == JsonValueKind.String ? node.GetString() : null;

    private static int ReadInt(JsonElement element, string name, int fallback)
        => element.TryGetProperty(name, out var node) && node.ValueKind == JsonValueKind.Number && node.TryGetInt32(out var value) ? value : fallback;
}













