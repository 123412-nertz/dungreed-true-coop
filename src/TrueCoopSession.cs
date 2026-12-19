using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungreedTrueCoop
{
    internal static class TrueCoopSession
    {
        private static readonly List<RectState> cameraRectStates = new();
        private static readonly MethodInfo entranceCoroutineMethod =
            AccessTools.Method(typeof(DungeonEntrance), "EatCoroutine");
        private static GameObject rightCameraObject;
        private static Camera pixelOutputCamera;
        private static bool pixelOutputWasEnabled;
        private static DungeonEntrance activeEntrance;
        private static bool mainInsideEntrance;
        private static bool secondInsideEntrance;
        private static bool entranceStarted;
        private static Door pendingDoor;
        private static bool mainDoorPressed;
        private static bool secondDoorPressed;
        private static float mainDoorPressTime;
        private static float secondDoorPressTime;
        private static bool mainDowned;
        private static bool secondDowned;
        private static bool failureTriggered;
        private static float reviveProgress;
        private static float statusExpireTime;
        private static string statusText = string.Empty;
        private static bool secondInventoryContext;
        private static Player primaryPlayer;
        private static bool e2eDownInjected;
        private static bool e2eDoorSetup;
        private static float e2eNextDoorPress;
        private static bool e2eEntranceSetup;

        internal static Player SecondaryPlayer { get; private set; }
        internal static bool IsActive => SecondaryPlayer != null;
        internal static bool IsDoorBypassActive { get; private set; }
        internal static string StatusText => Time.unscaledTime <= statusExpireTime
            ? statusText
            : string.Empty;

        internal static Player GetOtherPlayer(Player source)
        {
            if (source == null)
            {
                return null;
            }

            return ReferenceEquals(source, primaryPlayer)
                ? SecondaryPlayer
                : primaryPlayer;
        }

        private const float DoorProximity = 3.2f;
        private const float ReviveProximity = 2.2f;
        private const float ReviveDuration = 5f;
        private const int GamepadDoorButton = 6;
        private const int GamepadReviveButton = 7;

        internal static void Create(GameManager manager)
        {
            if (SecondaryPlayer != null || manager == null || manager.currentPlayer == null)
            {
                return;
            }

            Vector3 spawnPosition =
                manager.currentPlayer.transform.position + new Vector3(1.5f, 0f, 0f);
            Player second = Object.Instantiate(
                manager.playerPrefab,
                spawnPosition,
                Quaternion.identity);
            primaryPlayer = manager.currentPlayer;
            second.name = "[TrueCo-op] Player 2";
            second.rewiredPlayerID = 1;
            second.player2P = null;

            BootstrapIndependentPlayer(second);
            SecondaryPlayer = second;
            ConfigureSplitScreen();
            CoopPlugin.Instance.LogInfo(
                "Created the second full Player on Rewired player 1.");
        }

        internal static void Destroy()
        {
            if (SecondaryPlayer != null)
            {
                CoopPlayerPersistence.CaptureAndSave(SecondaryPlayer);
            }

            CoopInteractionContext.ForceEnd();
            EndSecondInventoryContext();
            CoopTransferUi.Close();
            CoopHudMirror.Teardown();
            RestoreCameras();
            if (SecondaryPlayer != null)
            {
                if (mainDowned && GameManager.Instance?.currentPlayer != null)
                {
                    GameManager.Instance.currentPlayer._creature?.MakeInvincible(false);
                }

                if (secondDowned && SecondaryPlayer._creature != null)
                {
                    SecondaryPlayer._creature.MakeInvincible(false);
                }

                Object.Destroy(SecondaryPlayer.gameObject);
                SecondaryPlayer = null;
            }
            primaryPlayer = null;

            ResetTransientState();
        }

        internal static void HandleSceneLoaded(Scene scene)
        {
            if (!IsActive || !scene.name.StartsWith("[World]"))
            {
                return;
            }

            CoopInteractionContext.ForceEnd();
            EndSecondInventoryContext();
            CoopUiInputRouter.ReleaseToSecondPlayer();
            CoopNpcState.ResetScene();
            Player main = GameManager.Instance != null
                ? GameManager.Instance.currentPlayer
                : null;
            if (main == null)
            {
                return;
            }

            SecondaryPlayer.transform.position =
                main.transform.position + new Vector3(1.5f, 0f, 0f);
            SecondaryPlayer._characterController2D.velocity = Vector2.zero;
            SecondaryPlayer.Activate(follow2P: false);
            SecondaryPlayer.canControl = true;
            ResetTransientState();
            CoopPlayerPersistence.CaptureAndSave(SecondaryPlayer);
        }

        internal static void Update()
        {
            if (!IsActive || GameManager.Instance == null)
            {
                return;
            }

            CoopInteractionContext.Update();
            if (CoopInteractionContext.IsActive)
            {
                return;
            }

            Player main = GameManager.Instance.currentPlayer;
            if (main == null)
            {
                return;
            }

            HandleSecondInventoryContext(main);
            CoopHudMirror.Update();
            HandleDoorPresses(main);
            HandleReviveTimers(main);

            if (CoopPlugin.E2EDownMainRequested
                && !e2eDownInjected
                && !mainDowned)
            {
                e2eDownInjected = true;
                TryEnterDownedState(main._creature);
                CoopPlugin.Instance?.LogInfo(
                    "E2E injected single-player downed state for the main player.");
            }

            if (CoopPlugin.E2EDoorRequested)
            {
                RunE2EDoorScenario(main);
            }

            if (CoopPlugin.E2EEntranceRequested)
            {
                RunE2EEntranceScenario(main);
            }
        }

        internal static bool IsCoopPlayer(GameObject actor)
        {
            if (!IsActive || actor == null || primaryPlayer == null)
            {
                return false;
            }

            return actor == primaryPlayer.gameObject
                || actor == SecondaryPlayer.gameObject;
        }

        internal static bool HandleEntranceTrigger(DungeonEntrance entrance, Collider2D collider)
        {
            Player main = GameManager.Instance?.currentPlayer;
            if (main == null || collider == null)
            {
                return false;
            }

            bool isMain = collider.gameObject == main.gameObject;
            bool isSecond = collider.gameObject == SecondaryPlayer.gameObject;
            if (!isMain && !isSecond)
            {
                return false;
            }

            if (activeEntrance != entrance)
            {
                activeEntrance = entrance;
                mainInsideEntrance = false;
                secondInsideEntrance = false;
                entranceStarted = false;
            }

            if (isMain)
            {
                mainInsideEntrance = true;
            }
            else
            {
                secondInsideEntrance = true;
            }

            if (!entranceStarted
                && mainInsideEntrance
                && secondInsideEntrance
                && BothNear(entrance.transform.position, DoorProximity))
            {
                entranceStarted = true;
                Traverse.Create(entrance).Field("triggered").SetValue(true);
                SecondaryPlayer.canControl = false;
                SecondaryPlayer.Pause();
                if (entranceCoroutineMethod != null)
                {
                    entrance.StartCoroutine(
                        (IEnumerator)entranceCoroutineMethod.Invoke(entrance, null));
                    SetStatus("两名玩家已同时进入，正在进入地牢。", 2.5f);
                }
            }
            else if (!entranceStarted)
            {
                SetStatus("等待两位玩家同时站到地牢入口区域。", 1.2f);
            }

            return true;
        }

        internal static bool TryEnterDownedState(Creature creature)
        {
            Player main = GameManager.Instance?.currentPlayer;
            if (main == null || !IsActive)
            {
                return false;
            }

            if (creature == main._creature)
            {
                if (mainDowned)
                {
                    return true;
                }

                mainDowned = true;
                EnterDownedVisualState(main);
            }
            else if (creature == SecondaryPlayer._creature)
            {
                if (secondDowned)
                {
                    return true;
                }

                secondDowned = true;
                EnterDownedVisualState(SecondaryPlayer);
            }
            else
            {
                return false;
            }

            reviveProgress = 0f;
            if (mainDowned && secondDowned)
            {
                TriggerPartyFailure();
            }
            else
            {
                SetStatus("一名玩家已倒地，请队友靠近并持续救援 5 秒。", 2.5f);
            }

            return true;
        }

        private static void EnterDownedVisualState(Player player)
        {
            player.canControl = false;
            player.Pause();
            player._creature.status.hp = 1f;
            player._creature.MakeInvincible(true);
            if (player._characterController2D != null)
            {
                player._characterController2D.inputVelocity = Vector2.zero;
            }
        }

        private static void HandleDoorPresses(Player main)
        {
            bool mainPressed = Input.GetKeyDown(KeyCode.F);
            bool secondPressed = GetGamepadButtonDown(GamepadDoorButton);

            if (mainPressed)
            {
                TryQueueDoor(main, true);
            }

            if (secondPressed)
            {
                TryQueueDoor(SecondaryPlayer, false);
            }

            if (mainDoorPressed && Time.unscaledTime - mainDoorPressTime > 1.5f)
            {
                mainDoorPressed = false;
            }

            if (secondDoorPressed && Time.unscaledTime - secondDoorPressTime > 1.5f)
            {
                secondDoorPressed = false;
            }
        }

        private static void TryQueueDoor(Player player, bool isMain)
        {
            InteractiveObject current = player?._interactiveObjectChecker?.Current;
            if (current is not Door door || mainDowned || secondDowned)
            {
                return;
            }

            if (!BothNear(door.transform.position, DoorProximity))
            {
                SetStatus("下一层大门需要两位玩家都站在门前。", 1.8f);
                return;
            }

            if (pendingDoor != door)
            {
                pendingDoor = door;
                mainDoorPressed = false;
                secondDoorPressed = false;
            }

            if (isMain)
            {
                mainDoorPressed = true;
                mainDoorPressTime = Time.unscaledTime;
            }
            else
            {
                secondDoorPressed = true;
                secondDoorPressTime = Time.unscaledTime;
            }

            if (!mainDoorPressed || !secondDoorPressed)
            {
                SetStatus(isMain
                    ? "玩家 2 也需要在门前按手柄交互键（选择/返回键）。"
                    : "主玩家也需要在门前按 F。", 1.8f);
                return;
            }

            pendingDoor = null;
            mainDoorPressed = false;
            secondDoorPressed = false;
            IsDoorBypassActive = true;
            try
            {
                CoopPlugin.Instance?.LogInfo(
                    "Coop door opened after both players confirmed interaction.");
                door.Interactive(GameManager.Instance.currentPlayer.gameObject);
            }
            finally
            {
                IsDoorBypassActive = false;
            }
        }

        private static void HandleReviveTimers(Player main)
        {
            if (failureTriggered || (!mainDowned && !secondDowned))
            {
                reviveProgress = 0f;
                return;
            }

            if (mainDowned && secondDowned)
            {
                return;
            }

            Player target = mainDowned ? main : SecondaryPlayer;
            Player rescuer = mainDowned ? SecondaryPlayer : main;
            bool holdingRevive = mainDowned
                ? GetGamepadButton(GamepadReviveButton)
                : Input.GetKey(KeyCode.E);
            bool inRange = Vector2.Distance(
                target.transform.position,
                rescuer.transform.position) <= ReviveProximity;

            if (!holdingRevive || !inRange)
            {
                reviveProgress = 0f;
                if (inRange)
                {
                    SetStatus(mainDowned
                        ? "玩家 2 持续按住手柄菜单键救援。"
                        : "主玩家持续按住 E 救援。", 0.8f);
                }

                return;
            }

            reviveProgress += Time.deltaTime;
            SetStatus($"救援中 {reviveProgress:0.0} / {ReviveDuration:0.0} 秒", 0.5f);
            if (reviveProgress >= ReviveDuration)
            {
                RevivePlayer(target, mainDowned);
                reviveProgress = 0f;
            }
        }

        private static void RevivePlayer(Player player, bool isMain)
        {
            player._creature.MakeInvincible(false);
            player._creature.status.hp =
                Mathf.Max(1f, player._creature.status.GetMAXHP() * 0.5f);
            player.canControl = true;
            if (isMain)
            {
                mainDowned = false;
            }
            else
            {
                secondDowned = false;
            }

            SetStatus(isMain ? "主玩家已重新起身。" : "玩家 2 已重新起身。", 2f);
            CoopPlugin.Instance?.LogInfo(
                isMain
                    ? "E2E/revive: main player revived after 5 seconds."
                    : "Player 2 revived after 5 seconds.");
        }

        private static void TriggerPartyFailure()
        {
            if (failureTriggered)
            {
                return;
            }

            failureTriggered = true;
            SetStatus("两位玩家都已倒地，本次探索失败。", 4f);
            GameManager.Instance?.Run("Co-op party defeated");
        }

        private static bool BothNear(Vector3 position, float distance)
        {
            Player main = primaryPlayer;
            if (main == null || SecondaryPlayer == null)
            {
                return false;
            }

            return Vector2.Distance(main.transform.position, position) <= distance
                && Vector2.Distance(SecondaryPlayer.transform.position, position) <= distance;
        }

        private static Joystick GetGamepad()
        {
            Controller[] controllers = ReInput.controllers.GetControllers(ControllerType.Joystick);
            if (controllers == null)
            {
                return null;
            }

            foreach (Controller controller in controllers)
            {
                if (controller is Joystick joystick && joystick.buttonCount > GamepadReviveButton)
                {
                    return joystick;
                }
            }

            return null;
        }

        private static bool GetGamepadButton(int buttonIndex)
        {
            Joystick gamepad = GetGamepad();
            return gamepad != null && gamepad.GetButton(buttonIndex);
        }

        internal static bool GetGamepadButtonDown(int buttonIndex)
        {
            Joystick gamepad = GetGamepad();
            return gamepad != null && gamepad.GetButtonDown(buttonIndex);
        }

        private static void SetStatus(string text, float seconds)
        {
            statusText = text;
            statusExpireTime = Time.unscaledTime + seconds;
        }

        private static void BootstrapIndependentPlayer(Player second)
        {
            second.EquipBasicMainWeapon(0);
            second.EquipBasicMainWeapon(1);
            second.EquipBasicOffWeapon(0);
            second.EquipBasicOffWeapon(1);
            InitializeIndependentAbility(second);

            MyCostumeData costume = MyCostumesManager.Instance.GetCostume(0uL);
            if (costume != null)
            {
                second.EquipCostume(costume);
            }

            second.money = 0;
            second.lastMoney = 0;
            second.satiety = 0;
            second.canControl = true;
            second.Activate(follow2P: false);
            CoopPlayerPersistence.LoadIfAvailable(second);
            CoopHudMirror.Setup(second);
        }

        private static void InitializeIndependentAbility(Player player)
        {
            PlayerAbility ability = player._ability;
            if (ability == null)
            {
                return;
            }

            ability.heroLevel = 1;
            ability.heroEXP = 0;
            ability.abilityPoint = 0;
            ability.expGainRatio = 1f;
            ability.abilityInstances.Clear();
            foreach (var pair in MyAbilityManager.Instance.GetAllAbilities())
            {
                MyAbilityData data = pair.Value;
                var instance = new PlayerAbility.AbilityInstance
                {
                    connected = data,
                    level = 0,
                    status = new StatusModule[data.effects.Length]
                };
                for (int i = 0; i < data.effects.Length; i++)
                {
                    instance.status[i] = StatusUtility.Find(data.effects[i]);
                    instance.status[i].Initialize(player._creature);
                }
                ability.abilityInstances[data.id] = instance;
            }
        }

        private static void ConfigureSplitScreen()
        {
            if (GameCamera.Instance == null || GameCamera.Instance._camera == null)
            {
                return;
            }

            RestoreCameras();
            LogCameraHierarchy();
            Camera source = GameCamera.Instance._camera;
            CoopPlugin.Instance?.LogInfo(
                $"Camera aliases: bgIsMain={ReferenceEquals(GameCamera.Instance.bgCamera, source)}, "
                + $"lightIsMain={ReferenceEquals(GameCamera.Instance.lightCamera, source)}, "
                + $"bg={GameCamera.Instance.bgCamera?.name ?? "<null>"}, "
                + $"light={GameCamera.Instance.lightCamera?.name ?? "<null>"}.");
            Transform pixelRendererTransform =
                GameCamera.Instance.transform.Find("PixelCameraRenderer");
            pixelOutputCamera = pixelRendererTransform != null
                ? pixelRendererTransform.GetComponent<Camera>()
                : source;
            pixelOutputWasEnabled = pixelOutputCamera.enabled;
            pixelOutputCamera.enabled = false;
            source.targetTexture = null;
            SetCameraRect(source, new Rect(0f, 0f, 0.5f, 1f));

            rightCameraObject = new GameObject("[True-co-op] Player 2 Camera");
            Object.DontDestroyOnLoad(rightCameraObject);
            Camera right = rightCameraObject.AddComponent<Camera>();
            right.orthographic = source.orthographic;
            right.orthographicSize = source.orthographicSize;
            right.nearClipPlane = source.nearClipPlane;
            right.farClipPlane = source.farClipPlane;
            right.clearFlags = source.clearFlags;
            right.backgroundColor = source.backgroundColor;
            right.cullingMask = source.cullingMask & ~(1 << 5);
            right.depth = source.depth + 1f;
            right.allowHDR = source.allowHDR;
            right.allowMSAA = source.allowMSAA;
            right.rect = new Rect(0.5f, 0f, 0.5f, 1f);

            CoopCameraFollower follower =
                rightCameraObject.AddComponent<CoopCameraFollower>();
            follower.target = SecondaryPlayer.transform;
        }

        private static void LogCameraHierarchy()
        {
            Camera[] cameras = GameCamera.Instance.GetComponentsInChildren<Camera>(true);
            foreach (Camera camera in cameras)
            {
                CoopPlugin.Instance?.LogInfo(
                    $"Split camera hierarchy: {camera.name}, "
                    + $"parent={camera.transform.parent?.name ?? "<root>"}, "
                    + $"targetTexture={(camera.targetTexture != null ? "yes" : "no")}, "
                    + $"rect={camera.rect}, depth={camera.depth}, "
                    + $"enabled={camera.enabled}.");
            }
        }

        private static void SetCameraRect(Camera camera, Rect rect)
        {
            if (camera == null)
            {
                return;
            }

            cameraRectStates.Add(new RectState(camera, camera.rect));
            camera.rect = rect;
        }

        private static void RestoreCameras()
        {
            foreach (RectState state in cameraRectStates)
            {
                if (state.Camera != null)
                {
                    state.Camera.rect = state.Rect;
                }
            }

            cameraRectStates.Clear();
            if (rightCameraObject != null)
            {
                Object.Destroy(rightCameraObject);
                rightCameraObject = null;
            }
            if (pixelOutputCamera != null)
            {
                pixelOutputCamera.enabled = pixelOutputWasEnabled;
                pixelOutputCamera = null;
            }
        }

        private static void HandleSecondInventoryContext(Player main)
        {
            UIManager ui = UIManager.Instance;
            if (ui == null || ui.inventoryPanel == null)
            {
                return;
            }

            if (secondInventoryContext)
            {
                if (!ui.inventoryPanel.IsOpened())
                {
                    EndSecondInventoryContext();
                    return;
                }

                CoopTransferUi.Update(SecondaryPlayer);
                return;
            }

            bool wantsInventory = !ui.GUIOpened
                && !mainDowned
                && !secondDowned
                && (ReInput.players.GetPlayer(1).GetButtonDown("Inventory")
                    || GetGamepadButtonDown(GamepadReviveButton));
            if (wantsInventory)
            {
                GameManager.Instance.currentPlayer = SecondaryPlayer;
                CoopUiInputRouter.AcquireForNativeUi();
                ui.inventoryPanel.OpenPanel();
                secondInventoryContext = true;
                CoopPlugin.Instance?.LogInfo(
                    "Opened the native inventory for Player 2.");
                return;
            }

            CoopTransferUi.Update(main);
        }

        private static void EndSecondInventoryContext()
        {
            if (!secondInventoryContext)
            {
                return;
            }

            secondInventoryContext = false;
            UIManager ui = UIManager.Instance;
            if (ui?.inventoryPanel?.IsOpened() == true)
            {
                ui.inventoryPanel.ClosePanel();
            }

            CoopUiInputRouter.ReleaseToSecondPlayer();
            RestorePrimaryPlayerContext();
        }

        internal static void RestorePrimaryPlayerContext()
        {
            if (GameManager.Instance != null && primaryPlayer != null)
            {
                GameManager.Instance.currentPlayer = primaryPlayer;
            }
        }

        internal static void LockPrimaryCameraToCenter(PlayerTracker tracker)
        {
            if (!IsActive || tracker == null || primaryPlayer == null)
            {
                return;
            }

            tracker.transform.position = primaryPlayer.transform.position
                + new Vector3(0f, 1.1f, -10f);
        }

        private static void ResetTransientState()
        {
            activeEntrance = null;
            mainInsideEntrance = false;
            secondInsideEntrance = false;
            entranceStarted = false;
            pendingDoor = null;
            mainDoorPressed = false;
            secondDoorPressed = false;
            mainDowned = false;
            secondDowned = false;
            failureTriggered = false;
            reviveProgress = 0f;
            statusText = string.Empty;
            statusExpireTime = 0f;
            secondInventoryContext = false;
            e2eDownInjected = false;
            e2eDoorSetup = false;
            e2eEntranceSetup = false;
        }

        private static void RunE2EEntranceScenario(Player main)
        {
            if (e2eEntranceSetup)
            {
                return;
            }

            DungeonEntrance entrance = Object.FindObjectOfType<DungeonEntrance>();
            if (entrance == null)
            {
                return;
            }

            e2eEntranceSetup = true;
            Vector3 position = entrance.transform.position;
            main.transform.position = position + new Vector3(-0.45f, 0f, 0f);
            SecondaryPlayer.transform.position =
                position + new Vector3(0.45f, 0f, 0f);
            CoopPlugin.Instance?.LogInfo(
                $"E2E placed both players at dungeon entrance '{entrance.name}'.");
            HandleEntranceTrigger(
                entrance,
                main.GetComponent<Collider2D>());
            HandleEntranceTrigger(
                entrance,
                SecondaryPlayer.GetComponent<Collider2D>());
        }

        private static void RunE2EDoorScenario(Player main)
        {
            if (!e2eDoorSetup)
            {
                Door door = Object.FindObjectOfType<Door>();
                if (door == null)
                {
                    return;
                }

                e2eDoorSetup = true;
                e2eNextDoorPress = Time.unscaledTime + 1f;
                Vector3 position = door.transform.position;
                main.transform.position = position + new Vector3(-0.5f, 0f, 0f);
                SecondaryPlayer.transform.position =
                    position + new Vector3(0.5f, 0f, 0f);
                SetForcedInteractiveTarget(main, door);
                SetForcedInteractiveTarget(SecondaryPlayer, door);
                CoopPlugin.Instance?.LogInfo(
                    $"E2E placed both players at door '{door.name}'.");
            }

            if (Time.unscaledTime >= e2eNextDoorPress)
            {
                e2eNextDoorPress = Time.unscaledTime + 0.7f;
                TryQueueDoor(main, true);
            }
        }

        private static void SetForcedInteractiveTarget(
            Player player,
            InteractiveObject target)
        {
            InteractiveObjectChecker checker = player._interactiveObjectChecker;
            if (checker == null)
            {
                return;
            }

            Traverse traverse = Traverse.Create(checker);
            traverse.Field("current").SetValue(target);
            traverse.Field("preObject").SetValue(target);
            var objects = new List<InteractiveObject> { target };
            traverse.Field("objects").SetValue(objects);
        }

        private readonly struct RectState
        {
            internal RectState(Camera camera, Rect rect)
            {
                Camera = camera;
                Rect = rect;
            }

            internal Camera Camera { get; }
            internal Rect Rect { get; }
        }
    }
}

