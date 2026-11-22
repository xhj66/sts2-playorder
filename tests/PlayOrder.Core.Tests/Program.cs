using PlayOrder.Core;

var failed = 0;
var passed = 0;

void Check(string name, bool condition, string? detail = null)
{
    if (condition)
    {
        passed++;
        Console.WriteLine($"PASS  {name}");
    }
    else
    {
        failed++;
        Console.WriteLine($"FAIL  {name}{(detail == null ? "" : " :: " + detail)}");
    }
}

void ParseCase(string name, string text, Action<PlanParseResult> check)
{
    var result = PlanParser.Parse(text);
    check(result);
    Check(name, result.Ok && result.Errors.Count == 0, string.Join(" | ", result.Errors));
}

ParseCase("json full plan", """
{
  "schema": "sts2.playorder/v2",
  "name": "t1",
  "steps": [
    { "card": "Strike", "uid": 17, "target": { "combatId": 5 } },
    { "potion": "FirePotion", "slot": 0, "target": { "index": 0 } },
    { "discardPotion": true, "potion": "WeakPotion" },
    { "chooseCard": "Strike" },
    { "endTurn": true, "choices": [ { "card": "Strike" } ] },
    {
      "loop": {
        "mode": "conditions",
        "conditions": [
          { "left": { "kind": "metric", "metric": "hp", "scope": "self" }, "op": ">=",
            "right": { "kind": "metric", "metric": "maxHp", "scope": "self" } },
          { "connector": "and",
            "left": { "kind": "metric", "metric": "cardDamage", "cardId": "SovereignBlade", "scope": "enemy", "enemyIndex": 0 },
            "op": ">=", "right": { "kind": "number", "number": 30 } }
        ],
        "steps": [ { "card": "Strike" } ]
      }
    }
  ]
}
""", r =>
{
    var plan = r.Plan!;
    Check("json step count", plan.Steps.Count == 6, plan.Steps.Count.ToString());
    Check("json kinds", plan.Steps[0].Kind == "card" && plan.Steps[1].Kind == "potion" &&
                        plan.Steps[2].Kind == "discardPotion" && plan.Steps[3].Kind == "chooseCard" &&
                        plan.Steps[4].Kind == "endTurn" && plan.Steps[5].Kind == "loop", "");
    Check("loop conditions", plan.Steps[5].Loop!.Conditions.Count == 2);
    Check("loop body", plan.Steps[5].Loop!.Steps.Count == 1);
});

ParseCase("string array", """["打击", "防御@0", "END", "POTION:FirePotion"]""", r =>
{
    var plan = r.Plan!;
    Check("array steps", plan.Steps.Count == 4, plan.Steps.Count.ToString());
    Check("array end", plan.Steps[2].Kind == "endTurn");
    Check("array target", plan.Steps[1].Target?.Index == 0);
});

ParseCase("text lines", """
# comment
Strike
Bash > 1
END TURN
POTION:FirePotion @0
DISCARD POTION:WeakPotion
""", r =>
{
    var plan = r.Plan!;
    Check("text steps", plan.Steps.Count == 5, plan.Steps.Count.ToString());
    Check("text target", plan.Steps[1].Target?.Index == 1);
    Check("text potion", plan.Steps[3].Potion == "FirePotion" && plan.Steps[3].Target?.Index == 0);
    Check("text discard", plan.Steps[4].Kind == "discardPotion");
});

var v1 = PlanParser.Parse("""{"schema":"sts2.playorder/v1","steps":[{"card":"Strike"}]}""");
Check("v1 rejected", !v1.Ok && v1.Errors.Any(e => e.Contains("不支持")));

var empty = PlanParser.Parse("""{"steps":[]}""");
Check("empty rejected", !empty.Ok && empty.Errors.Any(e => e.Contains("为空")));

var duplicateType = PlanParser.Parse("""{"steps":[{"card":"Strike","endTurn":true}]}""");
Check("duplicate type rejected", !duplicateType.Ok && duplicateType.Errors.Any(e => e.Contains("多个类型")));

var badTarget = PlanParser.Parse("""{"steps":[{"card":"Strike","target":{"index":0,"combatId":2}}]}""");
Check("target conflict rejected", !badTarget.Ok && badTarget.Errors.Any(e => e.Contains("多个来源")));

var discardNoPotion = PlanParser.Parse("""{"steps":[{"discardPotion":true}]}""");
Check("discard without potion rejected", !discardNoPotion.Ok);

var basic = PlanParser.Parse("""{"steps":[{"card":"Strike"},{"endTurn":true}]}""");
Check("basic ok", basic.Ok, string.Join(" | ", basic.Errors));

var roundTrip = PlanParser.Parse(PlanSerializer.Serialize(basic.Plan!));
Check("round trip", roundTrip.Ok && roundTrip.Plan!.Steps.Count == 2);

var unknownType = PlanParser.Parse("""{"steps":[{"foo":"bar"}]}""");
Check("unknown step type rejected", !unknownType.Ok);

var badJson = PlanParser.Parse("""{"steps":[{"card":"Strike"}]""");
Check("broken json rejected", !badJson.Ok);

var nested = PlanParser.Parse("""
{"steps":[{"loop":{"mode":"count","count":2,"steps":[
  {"loop":{"mode":"count","count":2,"steps":[{"card":"Strike"}]}}
]}}]}
""");
Check("nested loop rejected", !nested.Ok && nested.Errors.Any(e => e.Contains("嵌套")));

var emptyLoop = PlanParser.Parse("""{"steps":[{"loop":{"mode":"count","count":2,"steps":[]}}]}""");
Check("empty loop body rejected", !emptyLoop.Ok && emptyLoop.Errors.Any(e => e.Contains("循环体为空")));

var bothModes = PlanParser.Parse("""
{"steps":[{"loop":{"mode":"count","count":2,"conditions":[
 {"left":{"kind":"metric","metric":"hp"},"op":">=","right":{"kind":"number","number":1}}
],"steps":[{"card":"Strike"}]}}]}
""");
Check("count + conditions rejected", !bothModes.Ok && bothModes.Errors.Any(e => e.Contains("次数模式")));

var noConditions = PlanParser.Parse("""{"steps":[{"loop":{"mode":"conditions","conditions":[],"steps":[{"card":"Strike"}]}}]}""");
Check("conditions mode without condition rejected", !noConditions.Ok && noConditions.Errors.Any(e => e.Contains("至少")));

var badMetric = PlanParser.Parse("""
{"steps":[{"loop":{"mode":"conditions","conditions":[
 {"left":{"kind":"metric","metric":"nope"},"op":">=","right":{"kind":"number","number":1}}
],"steps":[{"card":"Strike"}]}}]}
""");
Check("bad metric rejected", !badMetric.Ok && badMetric.Errors.Any(e => e.Contains("指标")));

var missingPowerId = PlanParser.Parse("""
{"steps":[{"loop":{"mode":"conditions","conditions":[
 {"left":{"kind":"metric","metric":"power","scope":"self"},"op":">=","right":{"kind":"number","number":1}}
],"steps":[{"card":"Strike"}]}}]}
""");
Check("power without powerId rejected", !missingPowerId.Ok && missingPowerId.Errors.Any(e => e.Contains("powerId")));

var missingCardId = PlanParser.Parse("""
{"steps":[{"loop":{"mode":"conditions","conditions":[
 {"left":{"kind":"metric","metric":"cardDamage","scope":"enemy","enemyIndex":0},"op":">=","right":{"kind":"number","number":1}}
],"steps":[{"card":"Strike"}]}}]}
""");
Check("card metric without cardId rejected", !missingCardId.Ok && missingCardId.Errors.Any(e => e.Contains("cardId")));

var choicesNoCard = PlanParser.Parse("""{"steps":[{"card":"Strike","choices":[{"policy":"first"}]}]}""");
Check("choices without card rejected", !choicesNoCard.Ok && choicesNoCard.Errors.Any(e => e.Contains("choices")));

var exactNoUid = PlanParser.Parse("""{"options":{"matchMode":"exact"},"steps":[{"card":"Strike"}]}""");
Check("exact card without uid rejected", !exactNoUid.Ok && exactNoUid.Errors.Any(e => e.Contains("精准")));

var exactOk = PlanParser.Parse("""{"options":{"matchMode":"exact"},"steps":[{"card":"Strike","uid":42,"upgradeLevel":1}]}""");
Check("exact card with uid ok", exactOk.Ok, string.Join(" | ", exactOk.Errors));

var ifOk = PlanParser.Parse("""{"steps":[{"if":{"conditions":[{"left":{"kind":"metric","metric":"handCardCount","cardId":"Wither"},"op":">=","right":{"kind":"number","number":1}}],"then":[{"card":"BurningPact"}],"else":[{"card":"Strike"}]}}]}""");
Check("if ok", ifOk.Ok, string.Join(" | ", ifOk.Errors));

var nestedIf = PlanParser.Parse("""{"steps":[{"if":{"conditions":[{"left":{"kind":"metric","metric":"hp"},"op":">=","right":{"kind":"number","number":1}}],"then":[{"if":{"conditions":[{"left":{"kind":"metric","metric":"hp"},"op":">=","right":{"kind":"number","number":1}}],"then":[{"card":"Strike"}]}}]}}]}""");
Check("nested if rejected", !nestedIf.Ok && nestedIf.Errors.Any(e => e.Contains("嵌套")));

var exactCondNoUid = PlanParser.Parse("""{"options":{"matchMode":"exact"},"steps":[{"if":{"conditions":[{"left":{"kind":"metric","metric":"handCardCount","cardId":"Wither"},"op":">=","right":{"kind":"number","number":1}}],"then":[{"card":"BurningPact","uid":7}]}}]}""");
Check("exact condition without uid rejected", !exactCondNoUid.Ok && exactCondNoUid.Errors.Any(e => e.Contains("uid")));
var tmp = Path.Combine(Path.GetTempPath(), "playorder-solver-" + Guid.NewGuid().ToString("N") + ".json");
File.WriteAllText(tmp, """
{
  "StartTurnNumber": 1,
  "Snapshot": { "AllEnemiesDead": false },
  "CombatEndedTurn": null,
  "ComparisonQuality": { "Score": 1234 },
  "BestNode": { "Actions": [
    { "Kind": 0, "Turn": 1, "CardId": "STRIKE_SILENT", "CardOccurrence": 0, "CardUpgradeLevel": 0, "CardStateKey": "STRIKE_SILENT+0|energy=False:1|stars=False:-1|replay=0:0|exhaust=False|sly=False|retain=False|deck=True|keywords=|vars=Damage=6|-|:0|baselib=-|keywordsAdded=|keywordsRemoved=|dupe=False", "TargetCombatId": 7, "TargetIndex": 0 },
    { "Kind": 2, "Turn": 1 },
    { "Kind": 0, "Turn": 2, "CardId": "STRIKE_SILENT", "CardOccurrence": 1, "CardUpgradeLevel": 0, "TargetCombatId": 7, "TargetIndex": 0 }
  ] }
}
""");
var solver = SolverImporter.Import(tmp);
Check("solver import ok", solver.Plan != null, string.Join(" | ", solver.Errors));
Check("solver import turn guards", solver.Plan?.Steps.Count == 4, $"steps={solver.Plan?.Steps.Count}");
File.Delete(tmp);
Console.WriteLine();
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;


