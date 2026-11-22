using System.Text.Json;

namespace PlayOrder.Core;

public static class PlanSerializer
{
    public static string Serialize(PlayOrderPlan plan) => JsonSerializer.Serialize(plan, PlanParser.JsonOptions);
}
