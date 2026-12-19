using HarmonyLib;
using UnityEngine;

namespace DungreedTrueCoop
{
    [HarmonyPatch(typeof(Creature), nameof(Creature.Die))]
    internal static class CoopCreatureDiePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Creature __instance, Creature hitter, string hitterName)
        {
            if (!TrueCoopSession.IsActive)
            {
                return true;
            }

            return !TrueCoopSession.TryEnterDownedState(__instance);
        }
    }

    [HarmonyPatch(typeof(Door), nameof(Door.Interactive))]
    internal static class CoopDoorInteractivePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameObject actor)
        {
            if (!TrueCoopSession.IsActive
                || !TrueCoopSession.IsCoopPlayer(actor)
                || TrueCoopSession.IsDoorBypassActive)
            {
                return true;
            }

            // Real player interaction is routed through the two-press state machine.
            return false;
        }
    }

    [HarmonyPatch(typeof(DungeonEntrance), "OnTriggerEnter2D")]
    internal static class CoopDungeonEntrancePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(DungeonEntrance __instance, Collider2D col)
        {
            if (!TrueCoopSession.IsActive)
            {
                return true;
            }

            return !TrueCoopSession.HandleEntranceTrigger(__instance, col);
        }
    }
}

