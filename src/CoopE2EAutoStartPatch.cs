using System;
using HarmonyLib;

namespace DungreedTrueCoop
{
    /// <summary>
    /// Inert unless the process is explicitly launched with --coop-e2e-autostart.
    /// It lets automated tests enter Slot1 without sending synthetic menu clicks.
    /// </summary>
    [HarmonyPatch(typeof(LobbyManager), "Start")]
    internal static class CoopE2EAutoStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(LobbyManager __instance)
        {
            string[] args = Environment.GetCommandLineArgs();
            foreach (string arg in args)
            {
                if (string.Equals(
                        arg,
                        "--coop-e2e-autostart",
                        StringComparison.OrdinalIgnoreCase))
                {
                    CoopPlugin.Instance?.LogInfo(
                        "E2E auto-start requested; loading Slot1.");
                    __instance.LoadGameStage("Slot1");
                    return;
                }
            }
        }
    }
}
