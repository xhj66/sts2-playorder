using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace PlayOrder.Game;

/// <summary>Thin wrapper over the game APIs we use. Keep every game-version dependency here.</summary>
public static class CombatAccess
{
    public static RunState? Run => RunManager.Instance.DebugOnlyGetState();

    public static CombatState? Combat => CombatManager.Instance.DebugOnlyGetState();

    public static Player? LocalPlayer
    {
        get
        {
            var combat = Combat;
            if (combat != null)
            {
                return LocalContext.GetMe(combat);
            }
            var run = Run;
            return run != null ? LocalContext.GetMe(run) : null;
        }
    }

    public static PlayerCombatState? Pcs => LocalPlayer?.PlayerCombatState;

    public static bool InCombat => CombatManager.Instance.IsInProgress && Combat != null;

    public static bool IsMultiplayer
    {
        get
        {
            var net = RunManager.Instance.NetService;
            return net != null && net.Type is NetGameType.Host or NetGameType.Client;
        }
    }

    public static string ModeLabel
    {
        get
        {
            var net = RunManager.Instance.NetService;
            if (net == null) return "未开始";
            return net.Type switch
            {
                NetGameType.Singleplayer => "单人",
                NetGameType.Host => "多人·主机",
                NetGameType.Client => "多人·客户端",
                NetGameType.Replay => "回放",
                _ => "未知",
            };
        }
    }

    public static bool IsLocalTurnPlayPhase =>
        InCombat && Pcs is { Phase: PlayerTurnPhase.Play };

    public static bool CanAct =>
        IsLocalTurnPlayPhase && !CombatManager.Instance.PlayerActionsDisabled;

    public static IReadOnlyList<Creature> AliveEnemies
    {
        get
        {
            var combat = Combat;
            if (combat == null) return Array.Empty<Creature>();
            return combat.Enemies.Where(e => e.IsAlive).ToList();
        }
    }

    public static IReadOnlyList<Creature> HittableEnemies
    {
        get
        {
            var combat = Combat;
            if (combat == null) return Array.Empty<Creature>();
            return combat.HittableEnemies;
        }
    }

    public static string DescribeCreature(Creature creature)
    {
        var name = creature.Name;
        return $"{name} ({creature.CurrentHp}/{creature.MaxHp})";
    }
}
