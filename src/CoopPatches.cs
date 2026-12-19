using HarmonyLib;
using Rewired;

namespace DungreedTrueCoop
{
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.CreatePlayer))]
    internal static class GameManagerCreatePlayerPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameManager __instance)
        {
            if (CoopPlugin.Instance != null
                && CoopPlugin.Instance.SplitScreenEnabled)
            {
                TrueCoopSession.Create(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.DestroyPlayer))]
    internal static class GameManagerDestroyPlayerPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            TrueCoopSession.Destroy();
        }
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.PlayerControllerUpdate))]
    internal static class PlayerControllerUpdatePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            if (!TrueCoopSession.IsActive
                || CoopUiInputRouter.GamepadRoutedToPrimary)
            {
                return;
            }

            Controller[] controllers = ReInput.controllers.GetControllers(ControllerType.Joystick);
            if (controllers == null || controllers.Length == 0)
            {
                return;
            }

            Rewired.Player playerOne = ReInput.players.GetPlayer(1);
            Controller gamepad = controllers[0];
            if (!playerOne.controllers.ContainsController(gamepad))
            {
                playerOne.controllers.AddController(gamepad, removeFromOtherPlayers: true);
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.SavePlayerInfo))]
    internal static class CoopPlayerSavePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Player __instance)
        {
            if (TrueCoopSession.IsActive
                && GameManager.Instance != null
                && __instance == GameManager.Instance.currentPlayer)
            {
                CoopPlayerPersistence.CaptureAndSave(
                    TrueCoopSession.SecondaryPlayer);
            }
        }
    }
}

