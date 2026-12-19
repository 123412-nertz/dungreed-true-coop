using HarmonyLib;

namespace DungreedTrueCoop
{
    [HarmonyPatch(typeof(DungeonNPC_Food), "GenerateFood")]
    internal static class CoopFoodGeneratePatch
    {
        [HarmonyPostfix]
        private static void Postfix(
            DungeonNPC_Food __instance,
            ref MyFood[] __result)
        {
            if (TrueCoopSession.IsActive)
            {
                MyFood[] doubled = CoopNpcState.DuplicateFoodStock(__instance);
                if (doubled != null)
                {
                    __result = doubled;
                }
            }
        }
    }
}

