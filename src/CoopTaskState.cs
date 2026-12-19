using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DungreedTrueCoop
{
    internal static class CoopTaskState
    {
        private sealed class State
        {
            internal string Key;
            internal bool HasUsed;
            internal bool HasCleared;
            internal bool MainUsed;
            internal bool MainCleared;
            internal bool SecondUsed;
            internal bool SecondCleared;
            internal string SaveFlagKey;
            internal string MainSaveFlag;
            internal int MainTaskCleared;
            internal bool HasTaskCleared;
        }

        private static readonly Dictionary<int, State> states = new();

        internal static void ResetScene()
        {
            states.Clear();
        }

        internal static bool TryBefore(MonoBehaviour target)
        {
            MonoBehaviour owner = FindOwner(target);
            if (owner == null)
            {
                return false;
            }

            State state = GetState(owner);
            Traverse ownerTraverse = Traverse.Create(owner);
            state.HasUsed = owner is TaskObject_Mini || owner is TaskEndObject;
            state.HasCleared = owner is TaskObject || owner is TaskObject_Mini;
            if (state.HasUsed)
            {
                state.MainUsed = ownerTraverse.Field("used").GetValue<bool>();
            }
            if (state.HasCleared)
            {
                state.MainCleared = ownerTraverse.Field("cleared").GetValue<bool>();
            }

            SaveData save = SaveManager.GetCurrent();
            bool persisted = save.GetValue(
                "TrueCoop2P_" + state.Key + "_Initialized",
                false);
            state.SecondUsed = persisted
                && save.GetValue("TrueCoop2P_" + state.Key + "_Used", false);
            state.SecondCleared = persisted
                && save.GetValue("TrueCoop2P_" + state.Key + "_Cleared", false);

            if (state.HasUsed)
            {
                ownerTraverse.Field("used").SetValue(state.SecondUsed);
            }
            if (state.HasCleared)
            {
                ownerTraverse.Field("cleared").SetValue(state.SecondCleared);
            }

            state.HasTaskCleared = save.HasKey("TaskCleared");
            state.MainTaskCleared = save.GetValue("TaskCleared", 0);
            save["TaskCleared"] =
                save.GetValue("TrueCoop2P_" + state.Key + "_TaskCleared", 0);

            state.SaveFlagKey = GetObjectFlagKey(owner, out string objectKey);
            if (!string.IsNullOrEmpty(state.SaveFlagKey))
            {
                state.MainSaveFlag = GetCurrentDungeon()?.GetObjectData(objectKey);
            }

            return true;
        }

        internal static bool TryAfter(MonoBehaviour target)
        {
            MonoBehaviour owner = FindOwner(target);
            if (owner == null)
            {
                return false;
            }

            int id = owner.GetInstanceID();
            if (!states.TryGetValue(id, out State state)
                || (state.SecondUsed == false
                    && state.SecondCleared == false
                    && !state.HasUsed
                    && !state.HasCleared))
            {
                return false;
            }

            Traverse traverse = Traverse.Create(owner);
            if (state.HasUsed)
            {
                state.SecondUsed = traverse.Field("used").GetValue<bool>();
            }
            if (state.HasCleared)
            {
                state.SecondCleared = traverse.Field("cleared").GetValue<bool>();
            }

            SaveData save = SaveManager.GetCurrent();
            save["TrueCoop2P_" + state.Key + "_Initialized"] = true;
            save["TrueCoop2P_" + state.Key + "_Used"] = state.SecondUsed;
            save["TrueCoop2P_" + state.Key + "_Cleared"] = state.SecondCleared;
            save["TrueCoop2P_" + state.Key + "_TaskCleared"] =
                save.GetValue("TaskCleared", 0);

            if (state.HasTaskCleared)
            {
                save["TaskCleared"] = state.MainTaskCleared;
            }
            else
            {
                save.Remove("TaskCleared");
            }

            if (state.HasUsed)
            {
                traverse.Field("used").SetValue(state.MainUsed);
            }
            if (state.HasCleared)
            {
                traverse.Field("cleared").SetValue(state.MainCleared);
            }

            if (!string.IsNullOrEmpty(state.SaveFlagKey))
            {
                GetCurrentDungeon()?.AddObjectData(
                    state.SaveFlagKey,
                    state.MainSaveFlag ?? string.Empty);
            }

            SaveManager.Save();
            CoopPlugin.Instance?.LogInfo(
                $"Saved independent task state for {state.Key}.");
            return true;
        }

        internal static bool IsTaskTarget(object target)
        {
            return FindOwner(target as MonoBehaviour) != null;
        }

        internal static bool IsTrialActive(MonoBehaviour target)
        {
            MonoBehaviour owner = FindOwner(target);
            if (owner is TaskObject task)
            {
                return task.instantiatedPlayer != null;
            }

            if (owner is TaskObject_Mini mini)
            {
                return mini.instantiatedPlayer != null;
            }

            return false;
        }

        private static MonoBehaviour FindOwner(MonoBehaviour target)
        {
            if (target is TaskObject
                || target is TaskObject_Mini
                || target is TaskEndObject)
            {
                return target;
            }

            if (target is TaskClearObject clear && clear.taskObject != null)
            {
                return clear.taskObject;
            }

            if (target is TaskClearObject_Mini clearMini
                && clearMini.taskObject != null)
            {
                return clearMini.taskObject;
            }

            return null;
        }

        private static State GetState(MonoBehaviour owner)
        {
            int id = owner.GetInstanceID();
            if (states.TryGetValue(id, out State state))
            {
                return state;
            }

            state = new State { Key = BuildKey(owner) };
            states[id] = state;
            return state;
        }

        private static string BuildKey(MonoBehaviour owner)
        {
            if (owner is TaskObject task)
            {
                return "TaskObject_" + task.taskName;
            }

            if (owner is TaskObject_Mini mini)
            {
                return "TaskObjectMini_" + mini.taskName;
            }

            if (owner is TaskEndObject end)
            {
                return "TaskEndObject_" + end.npcName;
            }

            Vector3 position = owner.transform.position;
            return $"{owner.GetType().Name}_{Mathf.RoundToInt(position.x)}_{Mathf.RoundToInt(position.y)}";
        }

        private static string GetObjectFlagKey(
            MonoBehaviour owner,
            out string objectKey)
        {
            if (owner is TaskObject task)
            {
                objectKey = "TaskObject_" + task.taskName + "_Cleard";
                return objectKey;
            }

            if (owner is TaskEndObject)
            {
                objectKey = "TaskEndObject_Use";
                return objectKey;
            }

            objectKey = null;
            return null;
        }

        private static IProceduralDungeon GetCurrentDungeon()
        {
            return StageManager.Instance != null && StageManager.Instance.current != null
                ? StageManager.Instance.current.GetCurrent()
                : null;
        }
    }
}

