using HarmonyLib;

namespace DungreedTrueCoop
{
    [HarmonyPatch(typeof(PlayerTracker), "LateUpdate")]
    internal static class CoopPrimaryCameraLockPatch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerTracker __instance)
        {
            TrueCoopSession.LockPrimaryCameraToCenter(__instance);
        }
    }
}
