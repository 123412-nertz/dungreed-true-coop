using HarmonyLib;

namespace DungreedTrueCoop
{
    [HarmonyPatch(typeof(TaskObject), nameof(TaskObject.ResetControl))]
    internal static class CoopTaskObjectResetPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            CoopInteractionContext.ForceEnd();
        }
    }

    [HarmonyPatch(typeof(TaskObject_Mini), nameof(TaskObject_Mini.ResetControl))]
    internal static class CoopTaskMiniResetPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            CoopInteractionContext.ForceEnd();
        }
    }
}

