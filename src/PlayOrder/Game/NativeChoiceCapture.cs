using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace PlayOrder.Game;

/// <summary>
/// Captures CardSelectCmd requests at their source, like CombatSolver's
/// CombatPileObservationPatch. A resident mod must do this before the screen
/// appears; polling ProcessFrame afterwards is too late/too indirect.
/// </summary>
internal static class NativeChoiceCapture
{
    private static bool _installed;

    public static bool CombatPilePending { get; private set; }
    public static IReadOnlyList<CardModel> CombatPileOptions { get; private set; } = Array.Empty<CardModel>();
    public static int CombatPileMin { get; private set; }
    public static int CombatPileMax { get; private set; }

    /// <summary>Returns the exact cards to use, or null to let the native UI continue.</summary>
    public static Func<IReadOnlyList<CardModel>, int, int, IReadOnlyList<CardModel>?>? SelectionProvider;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        try
        {
            var method = AccessTools.GetDeclaredMethods(typeof(CardSelectCmd))
                .FirstOrDefault(m => m.Name == "FromCombatPile" && m.GetParameters().Length == 5);
            if (method == null)
            {
                Log.Warn("NativeChoiceCapture: FromCombatPile(5) not found");
                return;
            }

            var harmony = new Harmony("playorder.nativechoice");
            var prefix = new HarmonyMethod(typeof(NativeChoiceCapture)
                .GetMethod(nameof(PrefixCombatPile), BindingFlags.Static | BindingFlags.NonPublic)!);
            harmony.Patch(method, prefix: prefix);
            Log.Info($"NativeChoiceCapture installed: {method}");
        }
        catch (Exception ex)
        {
            Log.Warn("NativeChoiceCapture install failed: " + ex);
        }
    }

    private static bool PrefixCombatPile(
        CardPile pile,
        CardSelectorPrefs prefs,
        Func<CardModel, bool>? filter,
        ref Task<IEnumerable<CardModel>> __result)
    {
        CombatPilePending = true;
        CombatPileMin = prefs.MinSelect;
        CombatPileMax = prefs.MaxSelect;
        CombatPileOptions = (filter == null ? pile.Cards : pile.Cards.Where(filter)).ToArray();
        Log.Info($"NativeChoiceCapture: CombatPile min={CombatPileMin} max={CombatPileMax} options=[{string.Join(",", CombatPileOptions.Select(c => c.Id.Entry))}]");

        if (!CombatAccess.IsMultiplayer && SelectionProvider != null)
        {
            var selected = SelectionProvider(CombatPileOptions, CombatPileMin, CombatPileMax);
            if (selected != null)
            {
                Log.Info($"NativeChoiceCapture: bypassing native UI with [{string.Join(",", selected.Select(c => c.Id.Entry))}]");
                __result = Task.FromResult<IEnumerable<CardModel>>(selected);
                return false;
            }
        }
        return true;
    }

    public static void ClearCombatPile()
    {
        CombatPilePending = false;
        CombatPileOptions = Array.Empty<CardModel>();
    }
}
