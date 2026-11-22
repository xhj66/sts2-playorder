using System.Text.Json;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using PlayOrder.Game;

namespace PlayOrder.IO;

public static class SnapshotExporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string BuildJson()
    {
        var player = CombatAccess.LocalPlayer;
        var pcs = player?.PlayerCombatState;
        var combat = CombatAccess.Combat;

        var snapshot = new Snapshot
        {
            Schema = "sts2.handstate/v1",
            ExportedAt = DateTimeOffset.Now.ToString("O"),
            Mode = CombatAccess.ModeLabel,
            Combat = combat == null || pcs == null ? null : new CombatDto
            {
                Round = combat.RoundNumber,
                Turn = pcs.TurnNumber,
                Phase = pcs.Phase.ToString(),
                Energy = pcs.Energy,
                Stars = pcs.Stars,
                Player = player == null ? null : new PlayerDto
                {
                    NetId = player.NetId,
                    Character = player.Character.Id.Entry,
                    Hp = player.Creature.CurrentHp,
                    MaxHp = player.Creature.MaxHp,
                },
            },
            Enemies = combat == null
                ? new List<EnemyDto>()
                : combat.Enemies
                    .Where(e => e.IsAlive)
                    .Select((e, i) => new EnemyDto
                    {
                        CombatId = e.CombatId,
                        Index = i,
                        Name = e.Name,
                        Hp = e.CurrentHp,
                        MaxHp = e.MaxHp,
                        Hittable = e.IsHittable,
                        Slot = e.SlotName,
                    })
                    .ToList(),
            Hand = pcs == null ? new List<CardDto>() : pcs.Hand.Cards.Select(c => ToDto(c)).ToList(),
            Potions = player == null
                ? new List<PotionDto>()
                : player.PotionSlots
                    .Select((p, i) => p == null ? null : ToDto(p, i))
                    .Where(p => p != null)
                    .Select(p => p!)
                    .ToList(),
            Piles = new PilesDto
            {
                Draw = pcs == null ? new List<CardDto>() : pcs.DrawPile.Cards.Select(c => ToDto(c)).ToList(),
                Discard = pcs == null ? new List<CardDto>() : pcs.DiscardPile.Cards.Select(c => ToDto(c)).ToList(),
                Exhaust = pcs == null ? new List<CardDto>() : pcs.ExhaustPile.Cards.Select(c => ToDto(c)).ToList(),
            },
            Relics = player?.Relics.Select(r => r.Id.Entry).ToList() ?? new List<string>(),
            Powers = player?.Creature.Powers.Select(p => p.Id.Entry).ToList() ?? new List<string>(),
        };

        return JsonSerializer.Serialize(snapshot, Options);
    }

    public static string Export()
    {
        PlayOrderPaths.EnsureAll();
        var json = BuildJson();
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var file = Path.Combine(PlayOrderPaths.ExportsDir, $"handstate-{stamp}.json");
        File.WriteAllText(file, json);
        File.WriteAllText(Path.Combine(PlayOrderPaths.ExportsDir, "handstate-latest.json"), json);
        Log.Info($"导出局面快照：{file}");
        return file;
    }

    private static CardDto ToDto(CardModel card)
    {
        var canPlay = CardResolver.TryCanPlay(card, out var reason);
        return new CardDto
        {
            Uid = CardResolver.GetUid(card),
            CardId = card.Id.Entry,
            Name = card.Title,
            Cost = CardResolver.DisplayCost(card),
            Type = card.Type.ToString(),
            TargetType = card.TargetType.ToString(),
            Upgraded = card.IsUpgraded,
            CanPlay = canPlay,
            UnplayableReason = canPlay ? "None" : reason,
        };
    }

    private static PotionDto ToDto(PotionModel potion, int slot) => new()
    {
        Slot = slot,
        PotionId = potion.Id.Entry,
        Name = potion.Title.GetFormattedText(),
        TargetType = potion.TargetType.ToString(),
        Usage = potion.Usage.ToString(),
        CanUse = !potion.IsQueued,
    };

    private sealed class Snapshot
    {
        public string Schema { get; set; } = "";
        public string ExportedAt { get; set; } = "";
        public string Mode { get; set; } = "";
        public CombatDto? Combat { get; set; }
        public List<EnemyDto> Enemies { get; set; } = new();
        public List<CardDto> Hand { get; set; } = new();
        public List<PotionDto> Potions { get; set; } = new();
        public PilesDto Piles { get; set; } = new();
        public List<string> Relics { get; set; } = new();
        public List<string> Powers { get; set; } = new();
    }

    private sealed class CombatDto
    {
        public int Round { get; set; }
        public int Turn { get; set; }
        public string Phase { get; set; } = "";
        public int Energy { get; set; }
        public int Stars { get; set; }
        public PlayerDto? Player { get; set; }
    }

    private sealed class PlayerDto
    {
        public ulong NetId { get; set; }
        public string Character { get; set; } = "";
        public int Hp { get; set; }
        public int MaxHp { get; set; }
    }

    private sealed class EnemyDto
    {
        public uint? CombatId { get; set; }
        public int Index { get; set; }
        public string Name { get; set; } = "";
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public bool Hittable { get; set; }
        public string? Slot { get; set; }
    }

    private sealed class CardDto
    {
        public long? Uid { get; set; }
        public string CardId { get; set; } = "";
        public string Name { get; set; } = "";
        public int Cost { get; set; }
        public string Type { get; set; } = "";
        public string TargetType { get; set; } = "";
        public bool Upgraded { get; set; }
        public bool CanPlay { get; set; }
        public string UnplayableReason { get; set; } = "";
    }

    private sealed class PotionDto
    {
        public int Slot { get; set; }
        public string PotionId { get; set; } = "";
        public string Name { get; set; } = "";
        public string TargetType { get; set; } = "";
        public string Usage { get; set; } = "";
        public bool CanUse { get; set; }
    }

    private sealed class PilesDto
    {
        public List<CardDto> Draw { get; set; } = new();
        public List<CardDto> Discard { get; set; } = new();
        public List<CardDto> Exhaust { get; set; } = new();
    }
}
