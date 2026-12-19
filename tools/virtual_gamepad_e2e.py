"""Controls a virtual Xbox controller for repeatable co-op integration tests.

Requires ViGEmBus and the `vgamepad` Python package. The controller is kept
alive for the full test so Rewired can enumerate it before Dungreed starts.
"""

import argparse
import time

import vgamepad as vg


def tap(gamepad, button, seconds=0.18):
    gamepad.press_button(button=button)
    gamepad.update()
    time.sleep(seconds)
    gamepad.release_button(button=button)
    gamepad.update()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--initial-delay", type=float, default=14.0)
    parser.add_argument("--hold-seconds", type=float, default=36.0)
    parser.add_argument(
        "--navigate-title",
        action="store_true",
        help="Use D-pad Down + A to select the first title menu entry.",
    )
    parser.add_argument(
        "--mode",
        choices=("inventory", "revive", "door"),
        default="inventory",
    )
    args = parser.parse_args()

    gamepad = vg.VX360Gamepad()
    print("VX360 controller connected", flush=True)
    if args.navigate_title:
        time.sleep(max(0.0, args.initial_delay - 1.5))
        tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_DOWN)
        time.sleep(0.3)
        tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_A)
        time.sleep(1.2)
    else:
        time.sleep(args.initial_delay)

    if args.mode == "revive":
        gamepad.press_button(button=vg.XUSB_BUTTON.XUSB_GAMEPAD_START)
        gamepad.update()
        time.sleep(6.2)
        gamepad.release_button(button=vg.XUSB_BUTTON.XUSB_GAMEPAD_START)
        gamepad.update()
        time.sleep(2.0)
        gamepad.reset()
        print("VX360 revive test complete", flush=True)
        return

    if args.mode == "door":
        for _ in range(12):
            tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_BACK, seconds=0.10)
            time.sleep(0.35)
        gamepad.reset()
        print("VX360 door test complete", flush=True)
        return

    # Drive the second full Player to the right for two seconds.
    gamepad.left_joystick(x_value=32767, y_value=0)
    gamepad.update()
    time.sleep(2.0)
    gamepad.reset()
    time.sleep(1.5)

    # Start / Menu is our dedicated inventory-open button for Player 2.
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_START)
    time.sleep(2.5)

    # Navigate the native inventory, then toggle the transfer overlay with LB.
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_DOWN)
    time.sleep(0.5)
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_RIGHT)
    time.sleep(0.5)
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_LEFT_SHOULDER)
    time.sleep(5.0)
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_LEFT_SHOULDER)
    time.sleep(1.0)

    # B is the native cancel/back input and closes the inventory.
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_B)
    time.sleep(1.0)
    tap(gamepad, vg.XUSB_BUTTON.XUSB_GAMEPAD_B)

    remaining = max(
        0.0,
        args.hold_seconds
        - args.initial_delay
        - 15.0,
    )
    time.sleep(remaining)
    gamepad.reset()
    print("VX360 test complete", flush=True)


if __name__ == "__main__":
    main()

