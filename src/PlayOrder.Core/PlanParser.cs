using System.Text.Json;
using System.Text.Json.Nodes;

namespace PlayOrder.Core;

public sealed class PlanParseResult
{
    public PlayOrderPlan? Plan { get; init; }
    public List<string> Errors { get; init; } = new();
    public bool Ok => Plan != null && Errors.Count == 0;
}

/// <summary>
/// Parses the plan JSON, a JSON array of strings, a JSON array of step objects,
/// or a plain text line format:
///   Strike
///   Bash @0
///   Bash &gt; 0
///   END / END TURN
///   POTION:FirePotion @0
///   DISCARD POTION:WeakPotion
///   CHOOSE:Strike
///   # comment
/// </summary>
public static class PlanParser
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public static PlanParseResult Parse(string? text)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add("牌序内容为空。");
            return new PlanParseResult { Errors = errors };
        }

        var trimmed = text.Trim();
        PlayOrderPlan? plan;
        try
        {
            plan = trimmed.StartsWith('{') || trimmed.StartsWith('[')
                ? ParseJson(trimmed, errors)
                : ParseLines(trimmed, errors);
        }
        catch (JsonException ex)
        {
            errors.Add($"JSON 解析失败：{ex.Message}");
            return new PlanParseResult { Errors = errors };
        }

        if (plan == null) return new PlanParseResult { Errors = errors };

        PlanValidator.Normalize(plan);
        errors.AddRange(PlanValidator.Validate(plan));

        return new PlanParseResult
        {
            Plan = errors.Count == 0 ? plan : null,
            Errors = errors,
        };
    }

    private static PlayOrderPlan? ParseJson(string text, List<string> errors)
    {
        var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        if (node is JsonArray array)
        {
            var first = array.FirstOrDefault();
            if (first is JsonValue)
            {
                var plan = new PlayOrderPlan();
                foreach (var item in array)
                {
                    ParseLineInto(plan, item?.GetValue<string>() ?? "", errors);
                }
                return plan;
            }

            return new PlayOrderPlan
            {
                Steps = array.Select(n => n?.Deserialize<PlanStep>(JsonOptions) ?? new PlanStep()).ToList(),
            };
        }

        if (node is JsonObject obj)
        {
            return obj.Deserialize<PlayOrderPlan>(JsonOptions) ?? new PlayOrderPlan();
        }

        errors.Add("JSON 根节点必须是对象或数组。");
        return null;
    }

    private static PlayOrderPlan ParseLines(string text, List<string> errors)
    {
        var plan = new PlayOrderPlan();
        foreach (var raw in text.Split('\n'))
        {
            ParseLineInto(plan, raw, errors);
        }
        return plan;
    }

    private static void ParseLineInto(PlayOrderPlan plan, string raw, List<string> errors)
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#')) return;

        var upper = line.ToUpperInvariant();
        if (upper is "END" or "END TURN" or "ENDTURN" or "结束回合")
        {
            plan.Steps.Add(new PlanStep { EndTurn = true });
            return;
        }

        if (upper.StartsWith("DISCARD POTION:"))
        {
            plan.Steps.Add(new PlanStep
            {
                DiscardPotion = true,
                Potion = line["DISCARD POTION:".Length..].Trim(),
            });
            return;
        }

        if (upper.StartsWith("POTION:"))
        {
            var body = line["POTION:".Length..].Trim();
            var (name, target) = SplitTrailingTarget(body);
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"药水步骤缺少药水 id：{raw}");
                return;
            }
            plan.Steps.Add(new PlanStep { Potion = name, Target = target });
            return;
        }

        if (upper.StartsWith("CHOOSE:"))
        {
            plan.Steps.Add(new PlanStep { ChooseCard = line["CHOOSE:".Length..].Trim() });
            return;
        }

        var (card, cardTarget) = SplitTrailingTarget(line);
        if (string.IsNullOrWhiteSpace(card))
        {
            errors.Add($"卡牌步骤缺少卡名：{raw}");
            return;
        }
        plan.Steps.Add(new PlanStep { Card = card, Target = cardTarget });
    }

    private static (string Name, TargetSpec? Target) SplitTrailingTarget(string text)
    {
        var at = text.LastIndexOf('@');
        if (at > 0 && int.TryParse(text[(at + 1)..].Trim(), out var idx) && idx >= 0)
        {
            return (text[..at].Trim(), new TargetSpec { Index = idx });
        }

        var gt = text.LastIndexOf('>');
        if (gt > 0 && int.TryParse(text[(gt + 1)..].Trim(), out var idx2) && idx2 >= 0)
        {
            return (text[..gt].Trim(), new TargetSpec { Index = idx2 });
        }

        return (text.Trim(), null);
    }
}
