using Rewired;
using UnityEngine;

namespace DungreedTrueCoop
{
    internal static class CoopUiInputRouter
    {
        private static Controller routedController;

        internal static bool GamepadRoutedToPrimary => routedController != null;

        internal static void AcquireForNativeUi()
        {
            if (routedController != null)
            {
                return;
            }

            Controller[] controllers = ReInput.controllers.GetControllers(ControllerType.Joystick);
            if (controllers == null)
            {
                return;
            }

            foreach (Controller controller in controllers)
            {
                if (controller is Joystick joystick && joystick.buttonCount >= 8)
                {
                    routedController = joystick;
                    ReInput.players.GetPlayer(0).controllers.AddController(
                        joystick,
                        removeFromOtherPlayers: true);
                    return;
                }
            }
        }

        internal static void ReleaseToSecondPlayer()
        {
            if (routedController == null)
            {
                return;
            }

            ReInput.players.GetPlayer(1).controllers.AddController(
                routedController,
                removeFromOtherPlayers: true);
            routedController = null;
        }
    }
}

