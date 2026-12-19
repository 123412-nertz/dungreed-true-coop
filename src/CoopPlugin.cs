using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungreedTrueCoop
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class CoopPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.github.123412-nertz.dungreed.truecoop";
        public const string PluginName = "Dungreed True Co-op";
        public const string PluginVersion = "0.6.0";

        internal static CoopPlugin Instance { get; private set; }
        internal static bool E2EDownMainRequested { get; private set; }
        internal static bool E2EDoorRequested { get; private set; }
        internal static bool E2EEntranceRequested { get; private set; }

        internal bool SplitScreenEnabled => splitScreenEnabled.Value;
        internal void LogInfo(string message) => Logger.LogInfo(message);

        private ConfigEntry<bool> splitScreenEnabled;
        private Harmony harmony;
        private GUIStyle titleButtonStyle;
        private GUIStyle hudStyle;

        private void Awake()
        {
            Instance = this;
            E2EDownMainRequested = Array.IndexOf(
                Environment.GetCommandLineArgs(),
                "--coop-e2e-down-main") >= 0;
            E2EDoorRequested = Array.IndexOf(
                Environment.GetCommandLineArgs(),
                "--coop-e2e-door") >= 0;
            E2EEntranceRequested = Array.IndexOf(
                Environment.GetCommandLineArgs(),
                "--coop-e2e-entrance") >= 0;
            splitScreenEnabled = Config.Bind(
                "Co-op",
                "SplitScreenEnabled",
                false,
                "Enable the experimental second full player and split-screen camera.");

            harmony = new Harmony(PluginGuid);
            harmony.PatchAll(typeof(GameManagerCreatePlayerPatch));
            harmony.PatchAll(typeof(GameManagerDestroyPlayerPatch));
            harmony.PatchAll(typeof(PlayerControllerUpdatePatch));
            harmony.PatchAll(typeof(CoopPlayerSavePatch));
            harmony.PatchAll(typeof(CoopCreatureDiePatch));
            harmony.PatchAll(typeof(CoopDoorInteractivePatch));
            harmony.PatchAll(typeof(CoopDungeonEntrancePatch));
            harmony.PatchAll(typeof(CoopFoodGeneratePatch));
            harmony.PatchAll(typeof(CoopE2EAutoStartPatch));
            harmony.PatchAll(typeof(CoopTaskObjectResetPatch));
            harmony.PatchAll(typeof(CoopTaskMiniResetPatch));
            harmony.PatchAll(typeof(CoopPrimaryCameraLockPatch));
            SceneManager.sceneLoaded += OnSceneLoaded;
            PatchNpcInteractionOverrides();
            Logger.LogInfo("True Co-op foundation 0.6.0 loaded.");
        }

        private void PatchNpcInteractionOverrides()
        {
            int patched = 0;
            foreach (System.Type type in typeof(InteractiveObject).Assembly.GetTypes())
            {
                if (!typeof(InteractiveObject).IsAssignableFrom(type)
                    || type == typeof(Door)
                    || !(type.Name.StartsWith("NPC_")
                        || type.Name.StartsWith("DungeonNPC_")
                        || type.Name.StartsWith("TownNPC_")
                        || type.Name.StartsWith("Task")))
                {
                    continue;
                }

                System.Reflection.MethodInfo method = type.GetMethod(
                    "Interactive",
                    System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.DeclaredOnly,
                    null,
                    new[] { typeof(GameObject) },
                    null);
                if (method == null || method.IsAbstract)
                {
                    continue;
                }

                try
                {
                    harmony.Patch(
                        method,
                        prefix: new HarmonyMethod(
                            typeof(CoopInteractiveRouterPatch),
                            nameof(CoopInteractiveRouterPatch.Prefix)),
                        postfix: new HarmonyMethod(
                            typeof(CoopInteractiveRouterPatch),
                            nameof(CoopInteractiveRouterPatch.Postfix)));
                    patched++;
                }
                catch (System.Exception exception)
                {
                    Logger.LogWarning(
                        $"Could not patch {type.Name}.Interactive: {exception.Message}");
                }
            }

            Logger.LogInfo($"Patched {patched} NPC interaction overrides for Player 2.");
        }

        private void Update()
        {
            if (!SplitScreenEnabled && TrueCoopSession.IsActive)
            {
                TrueCoopSession.Destroy();
            }
            else if (TrueCoopSession.IsActive)
            {
                TrueCoopSession.Update();
            }
        }

        private void OnGUI()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (sceneName == "Title")
            {
                DrawTitleOption();
                return;
            }

            if (TrueCoopSession.IsActive)
            {
                DrawCoopStatus();
                CoopTransferUi.Draw(GameManager.Instance != null
                    ? GameManager.Instance.currentPlayer
                    : null);
            }
        }

        private void DrawTitleOption()
        {
            titleButtonStyle ??= new GUIStyle(GUI.skin.button)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            var area = new Rect(Screen.width - 312f, 24f, 280f, 76f);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Dungreed True Co-op", titleButtonStyle);
            string buttonText = SplitScreenEnabled
                ? "本地双人分屏：已开启"
                : "本地双人分屏：未开启";
            if (GUILayout.Button(buttonText, titleButtonStyle, GUILayout.Height(34f)))
            {
                splitScreenEnabled.Value = !splitScreenEnabled.Value;
                Config.Save();
                if (!splitScreenEnabled.Value && TrueCoopSession.IsActive)
                {
                    TrueCoopSession.Destroy();
                }
            }

            GUILayout.EndArea();
        }

        private void DrawSecondPlayerHud()
        {
            Player second = TrueCoopSession.SecondaryPlayer;
            if (second == null || second._creature == null)
            {
                return;
            }

            hudStyle ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };

            float half = Screen.width * 0.5f;
            var area = new Rect(half + 18f, 18f, 250f, 70f);
            GUILayout.BeginArea(area, hudStyle);
            GUILayout.Label($"玩家 2   HP {Mathf.CeilToInt(second._creature.status.hp)} / "
                + $"{Mathf.CeilToInt(second._creature.status.GetMAXHP())}");
            GUILayout.Label($"金币 {second.Money}");
            GUILayout.EndArea();
        }

        private void DrawCoopStatus()
        {
            string text = TrueCoopSession.StatusText;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            hudStyle ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            var area = new Rect(Screen.width * 0.5f - 300f, Screen.height - 92f, 600f, 54f);
            GUILayout.BeginArea(area, hudStyle);
            GUILayout.Label(text, new GUIStyle(hudStyle)
            {
                alignment = TextAnchor.MiddleCenter
            });
            GUILayout.EndArea();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TrueCoopSession.HandleSceneLoaded(scene);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            TrueCoopSession.Destroy();
            harmony?.UnpatchSelf();
        }
    }
}

