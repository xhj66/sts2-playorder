using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace PlayOrder.Game;

public sealed record DeathRecord(uint CombatId, string Name, string? Slot, int TotalDeaths, int DeathsThisTurn);

/// <summary>
/// Latches enemy deaths so conditions can still see them after an instant revive.
/// Fed by CombatSetUp/TurnStarted/CreaturesChanged and Creature.Died.
/// </summary>
public static class DeathTracker
{
    private sealed class Entry
    {
        public uint CombatId;
        public string Name = "";
        public string? Slot;
        public int Total;
        public int ThisTurn;
    }

    private static readonly Dictionary<uint, Entry> Entries = new();
    private static readonly HashSet<uint> Subscribed = new();
    private static CombatState? _combat;

    public static void OnCombatSetup(CombatState combat)
    {
        Entries.Clear();
        Subscribed.Clear();
        _combat = combat;
        SubscribeAll();
        TryHookCreaturesChanged();
        Log.Info("DeathTracker: combat setup");
    }

    public static void OnTurnStarted(CombatState combat)
    {
        foreach (var entry in Entries.Values) entry.ThisTurn = 0;
    }

    public static void EnsureSubscribed()
    {
        var combat = CombatAccess.Combat;
        if (combat == null) return;
        if (!ReferenceEquals(combat, _combat))
        {
            _combat = combat;
            SubscribeAll();
        }
    }

    private static void TryHookCreaturesChanged()
    {
        // CombatManager.CreaturesChanged is subscribed by PlayOrderRoot if available.
    }

    public static void OnCreaturesChanged(CombatState combat)
    {
        _combat = combat;
        SubscribeAll();
    }

    private static void SubscribeAll()
    {
        var combat = _combat;
        if (combat == null) return;
        foreach (var creature in combat.Creatures)
        {
            var id = creature.CombatId;
            if (!id.HasValue || !Subscribed.Add(id.Value)) continue;
            creature.Died += OnDied;
            creature.Revived += OnRevived;
        }
    }

    private static void OnDied(Creature creature)
    {
        var id = creature.CombatId;
        if (!id.HasValue) return;
        if (!Entries.TryGetValue(id.Value, out var entry))
        {
            entry = new Entry { CombatId = id.Value };
            Entries[id.Value] = entry;
        }
        entry.Name = creature.Name;
        entry.Slot = creature.SlotName;
        entry.Total++;
        entry.ThisTurn++;
        Log.Info($"DeathTracker: {entry.Name} (combatId={entry.CombatId}) died; total={entry.Total}, thisTurn={entry.ThisTurn}");
    }

    private static void OnRevived(Creature creature)
    {
        var id = creature.CombatId;
        if (!id.HasValue) return;
        if (Entries.TryGetValue(id.Value, out var entry))
        {
            entry.Slot = creature.SlotName;
            entry.Name = creature.Name;
        }
        Log.Info($"DeathTracker: {creature.Name} (combatId={id}) revived");
    }

    public static DeathRecord? Get(uint? combatId, string? slot)
    {
        if (combatId.HasValue && Entries.TryGetValue(combatId.Value, out var byId)) return ToRecord(byId);
        if (!string.IsNullOrWhiteSpace(slot))
        {
            var bySlot = Entries.Values.LastOrDefault(e => string.Equals(e.Slot, slot, StringComparison.OrdinalIgnoreCase));
            if (bySlot != null) return ToRecord(bySlot);
        }
        return null;
    }

    private static DeathRecord ToRecord(Entry e) => new(e.CombatId, e.Name, e.Slot, e.Total, e.ThisTurn);
}
