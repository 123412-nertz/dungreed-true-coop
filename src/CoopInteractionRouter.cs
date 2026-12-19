using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace DungreedTrueCoop
{
    internal static class CoopInteractionContext
    {
        private static MonoBehaviour activeTarget;
        private static bool sawOpenWindow;
        private static bool holdForTask;
        private static float startTime;
        private static float lastWindowCloseTime;

        internal static bool IsActive => activeTarget != null;

        internal static void ForceEnd()
        {
            if (IsActive)
            {
                End();
            }
        }

        internal static void BeginForSecond(MonoBehaviour target)
        {
            if (IsActive
                || TrueCoopSession.SecondaryPlayer == null
                || GameManager.Instance == null)
            {
                return;
            }

            activeTarget = target;
            sawOpenWindow = false;
            holdForTask = CoopTaskState.IsTaskTarget(target);
            startTime = Time.unscaledTime;
            lastWindowCloseTime = Time.unscaledTime;
            CoopNpcState.BeforeSecond(target);
            GameManager.Instance.currentPlayer = TrueCoopSession.SecondaryPlayer;
            CoopUiInputRouter.AcquireForNativeUi();
        }

        internal static void NotifyInteractionFinished()
        {
            if (!IsActive)
            {
                return;
            }

            if (IsAnyNativeWindowOpen())
            {
                sawOpenWindow = true;
                lastWindowCloseTime = Time.unscaledTime;
                return;
            }

            if (holdForTask)
            {
                return;
            }

            End();
        }

        internal static void Update()
        {
            if (!IsActive)
            {
                return;
            }

            bool open = IsAnyNativeWindowOpen();
            if (open)
            {
                sawOpenWindow = true;
                lastWindowCloseTime = Time.unscaledTime;
                return;
            }

            if (holdForTask)
            {
                if (CoopTaskState.IsTrialActive(activeTarget)
                    || (ScreenFader.Instance != null
                        && ScreenFader.Instance.Fading))
                {
                    return;
                }

                if (!sawOpenWindow
                    || Time.unscaledTime - lastWindowCloseTime < 1.0f)
                {
                    return;
                }
                End();
            }
            else if (sawOpenWindow || Time.unscaledTime - startTime > 0.25f)
            {
                End();
            }
        }

        private static void End()
        {
            MonoBehaviour target = activeTarget;
            activeTarget = null;
            sawOpenWindow = false;
            holdForTask = false;

            CoopNpcState.AfterSecond(target);
            CoopUiInputRouter.ReleaseToSecondPlayer();
            TrueCoopSession.RestorePrimaryPlayerContext();
        }

        private static bool IsAnyNativeWindowOpen()
        {
            UIManager ui = UIManager.Instance;
            if (ui == null)
            {
                return false;
            }

            return ui.GUIOpened
                || ui.inventoryPanel?.IsOpened() == true
                || ui.npcDialogue?.IsOpened() == true
                || ui.shopPanel?.IsOpened() == true
                || ui.foodBuffPanel?.IsOpened() == true
                || ui.abilityPanel?.IsOpened() == true
                || ui.buildPanel?.IsOpened() == true
                || ui.soulShopPanel?.IsOpened() == true
                || ui.optionPanel?.IsOpened() == true;
        }
    }

    internal static class CoopInteractiveRouterPatch
    {
        private static int interactionDepth;

        public static void Prefix(MonoBehaviour __instance, GameObject actor)
        {
            if (!TrueCoopSession.IsActive
                || actor != TrueCoopSession.SecondaryPlayer.gameObject)
            {
                return;
            }

            if (!CoopInteractionContext.IsActive)
            {
                CoopInteractionContext.BeginForSecond(__instance);
            }
            interactionDepth++;
        }

        public static void Postfix(MonoBehaviour __instance, GameObject actor)
        {
            if (interactionDepth <= 0
                || !TrueCoopSession.IsActive
                || actor != TrueCoopSession.SecondaryPlayer.gameObject)
            {
                return;
            }

            interactionDepth--;
            if (interactionDepth == 0 && CoopInteractionContext.IsActive)
            {
                CoopInteractionContext.NotifyInteractionFinished();
            }
        }
    }

    internal static class CoopNpcState
    {
        private sealed class ShopStock
        {
            internal ShopItemInfo[] Main;
            internal ShopItemInfo[] Second;
            internal string MainSaveFlag;
            internal string MainSavedList;
            internal string MainRerollCount;
        }

        private sealed class FoodStock
        {
            internal MyFood[] Main;
            internal MyFood[] Second;
            internal string MainSaveFlag;
            internal string MainSavedList;
            internal string MainRerollCount;
        }

        private sealed class RewardStock
        {
            internal bool MainTrigger;
            internal int MainId;
            internal bool SecondTrigger;
            internal int SecondId;
        }

        private static readonly Dictionary<int, ShopStock> shopStocks = new();
        private static readonly Dictionary<int, FoodStock> foodStocks = new();
        private static readonly Dictionary<int, RewardStock> rewardStocks = new();
        private static readonly Dictionary<int, bool> usedFlags = new();

        [Serializable]
        private sealed class PersistedShop
        {
            public PersistedShopItem[] items;
        }

        [Serializable]
        private sealed class PersistedShopItem
        {
            public int code;
            public bool soldOut;
            public int price;
            public float promotionPercent;
            public float discountPercent;
            public float power;
            public bool upgraded;
            public bool anvil;
            public bool vault;
            public bool cantUnequip;
            public int ownType;
            public string[] status;
        }

        [Serializable]
        private sealed class PersistedFoodStock
        {
            public PersistedFood[] items;
        }

        [Serializable]
        private sealed class PersistedFood
        {
            public int code;
            public bool soldOut;
            public bool ate;
            public int additionalPrice;
            public int additionalSatiety;
            public bool hasSoulCookie;
        }

        internal static void ResetScene()
        {
            shopStocks.Clear();
            foodStocks.Clear();
            rewardStocks.Clear();
            usedFlags.Clear();
            CoopTaskState.ResetScene();
        }

        internal static void BeforeSecond(MonoBehaviour target)
        {
            if (CoopTaskState.TryBefore(target))
            {
                return;
            }

            if (target is DungeonNPC_Shop shop)
            {
                ShopStock state = GetShopState(shop);
                ShopItemInfo[] current = Traverse.Create(shop)
                    .Field("infos")
                    .GetValue<ShopItemInfo[]>();
                state.Main = current;
                CaptureMainShopSave(shop, state);
                state.Second ??= LoadShopSnapshot(shop)
                    ?? CloneShop(current, resetSold: true);
                Traverse.Create(shop).Field("infos").SetValue(state.Second);
                return;
            }

            if (target is DungeonNPC_Food food)
            {
                FoodStock state = GetFoodState(food);
                MyFood[] current = Traverse.Create(food)
                    .Field("generatedFoods")
                    .GetValue<MyFood[]>();
                state.Main = current;
                CaptureMainFoodSave(food, state);
                state.Second ??= LoadFoodSnapshot(food)
                    ?? CloneFoods(current, resetSold: true);
                Traverse.Create(food).Field("generatedFoods").SetValue(state.Second);
                return;
            }

            if (target is NPC_Blacksmith || target is NPC_PistolMan)
            {
                RewardStock state = GetRewardState(target);
                Traverse traverse = Traverse.Create(target);
                state.MainTrigger = traverse.Field("makeItemTrigger").GetValue<bool>();
                state.MainId = traverse.Field("id").GetValue<int>();
                traverse.Field("makeItemTrigger").SetValue(state.SecondTrigger);
                traverse.Field("id").SetValue(state.SecondId);
                return;
            }

            if (target is NPC_Anvilsmith)
            {
                int key = target.GetInstanceID();
                bool current = Traverse.Create(target).Field("used").GetValue<bool>();
                if (!usedFlags.ContainsKey(key))
                {
                    usedFlags[key] = false;
                }
                else if (usedFlags[key] == current)
                {
                    usedFlags[key] = current;
                }
                Traverse.Create(target).Field("used").SetValue(usedFlags[key]);
            }
        }

        internal static void AfterSecond(MonoBehaviour target)
        {
            if (target == null)
            {
                return;
            }

            if (CoopTaskState.TryAfter(target))
            {
                return;
            }

            if (target is DungeonNPC_Shop shop && shopStocks.TryGetValue(
                    shop.GetInstanceID(),
                    out ShopStock shopStock))
            {
                Traverse traverse = Traverse.Create(shop);
                shopStock.Second = traverse.Field("infos").GetValue<ShopItemInfo[]>();
                SaveShopSnapshot(shop, shopStock.Second);
                RestoreMainShopSave(shop, shopStock);
                traverse.Field("infos").SetValue(shopStock.Main);
                return;
            }

            if (target is DungeonNPC_Food food && foodStocks.TryGetValue(
                    food.GetInstanceID(),
                    out FoodStock foodStock))
            {
                Traverse traverse = Traverse.Create(food);
                foodStock.Second =
                    traverse.Field("generatedFoods").GetValue<MyFood[]>();
                SaveFoodSnapshot(food, foodStock.Second);
                RestoreMainFoodSave(food, foodStock);
                traverse.Field("generatedFoods").SetValue(foodStock.Main);
                return;
            }

            if ((target is NPC_Blacksmith || target is NPC_PistolMan)
                && rewardStocks.TryGetValue(
                    target.GetInstanceID(),
                    out RewardStock reward))
            {
                Traverse traverse = Traverse.Create(target);
                reward.SecondTrigger =
                    traverse.Field("makeItemTrigger").GetValue<bool>();
                reward.SecondId = traverse.Field("id").GetValue<int>();
                traverse.Field("makeItemTrigger").SetValue(reward.MainTrigger);
                traverse.Field("id").SetValue(reward.MainId);
                return;
            }

            if (target is NPC_Anvilsmith)
            {
                usedFlags[target.GetInstanceID()] =
                    Traverse.Create(target).Field("used").GetValue<bool>();
            }
        }

        internal static MyFood[] DuplicateFoodStock(DungeonNPC_Food food)
        {
            Traverse traverse = Traverse.Create(food);
            MyFood[] current = traverse.Field("generatedFoods").GetValue<MyFood[]>();
            if (current == null || current.Length == 0)
            {
                return null;
            }

            MyFood[] doubled = new MyFood[current.Length * 2];
            current.CopyTo(doubled, 0);
            for (int i = 0; i < current.Length; i++)
            {
                doubled[current.Length + i] = CloneFood(current[i], resetSold: false);
            }

            traverse.Field("generatedFoods").SetValue(doubled);
            if (foodStocks.TryGetValue(food.GetInstanceID(), out FoodStock state)
                && ReferenceEquals(state.Main, current))
            {
                state.Main = doubled;
            }
            return doubled;
        }

        private static void CaptureMainShopSave(
            DungeonNPC_Shop shop,
            ShopStock state)
        {
            string saveKey = GetSaveKeyBase(shop);
            IProceduralDungeon dungeon = GetCurrentDungeon();
            state.MainSaveFlag = dungeon?.GetObjectData(saveKey + "_SaveItemList");
            state.MainSavedList = dungeon?.GetObjectData(saveKey + "_SavedItemList");
            state.MainRerollCount = dungeon?.GetObjectData(saveKey + "_RerollCount");
        }

        private static void RestoreMainShopSave(
            DungeonNPC_Shop shop,
            ShopStock state)
        {
            string saveKey = GetSaveKeyBase(shop);
            IProceduralDungeon dungeon = GetCurrentDungeon();
            if (dungeon == null)
            {
                return;
            }

            dungeon.AddObjectData(
                saveKey + "_SaveItemList",
                state.MainSaveFlag ?? string.Empty);
            dungeon.AddObjectData(
                saveKey + "_SavedItemList",
                state.MainSavedList ?? string.Empty);
            dungeon.AddObjectData(
                saveKey + "_RerollCount",
                state.MainRerollCount ?? string.Empty);
        }

        private static void CaptureMainFoodSave(
            DungeonNPC_Food food,
            FoodStock state)
        {
            string saveKey = GetSaveKeyBase(food);
            IProceduralDungeon dungeon = GetCurrentDungeon();
            state.MainSaveFlag = dungeon?.GetObjectData(saveKey + "_SaveList");
            state.MainSavedList = dungeon?.GetObjectData(saveKey + "_SavedItemList");
            state.MainRerollCount = dungeon?.GetObjectData(saveKey + "_RerollCount");
        }

        private static void RestoreMainFoodSave(
            DungeonNPC_Food food,
            FoodStock state)
        {
            string saveKey = GetSaveKeyBase(food);
            IProceduralDungeon dungeon = GetCurrentDungeon();
            if (dungeon == null)
            {
                return;
            }

            dungeon.AddObjectData(
                saveKey + "_SaveList",
                state.MainSaveFlag ?? string.Empty);
            dungeon.AddObjectData(
                saveKey + "_SavedItemList",
                state.MainSavedList ?? string.Empty);
            dungeon.AddObjectData(
                saveKey + "_RerollCount",
                state.MainRerollCount ?? string.Empty);
        }

        private static void SaveShopSnapshot(
            DungeonNPC_Shop shop,
            ShopItemInfo[] items)
        {
            if (items == null)
            {
                return;
            }

            var persisted = new PersistedShop
            {
                items = new PersistedShopItem[items.Length]
            };
            for (int i = 0; i < items.Length; i++)
            {
                ShopItemInfo item = items[i];
                ItemOwnInfo own = item.item;
                persisted.items[i] = new PersistedShopItem
                {
                    code = own.itemCode,
                    soldOut = item.soldOut,
                    price = item.price,
                    promotionPercent = item.promotionPercent,
                    discountPercent = item.discountPercent,
                    power = own.power,
                    upgraded = own.upgraded,
                    anvil = own.anvilsmithUpgraded,
                    vault = own.dementionVault,
                    cantUnequip = own.cantUnequip,
                    ownType = (int)own.ownType,
                    status = own.status?.ToArray()
                };
            }

            SaveManager.GetCurrent()["TrueCoop2P_Shop_" + GetSaveKeyBase(shop)] =
                JsonUtility.ToJson(persisted);
            SaveManager.Save();
        }

        private static ShopItemInfo[] LoadShopSnapshot(DungeonNPC_Shop shop)
        {
            string json = SaveManager.GetCurrent().GetValue(
                "TrueCoop2P_Shop_" + GetSaveKeyBase(shop),
                string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            PersistedShop persisted = JsonUtility.FromJson<PersistedShop>(json);
            if (persisted?.items == null)
            {
                return null;
            }

            var result = new ShopItemInfo[persisted.items.Length];
            for (int i = 0; i < persisted.items.Length; i++)
            {
                PersistedShopItem saved = persisted.items[i];
                MyItemData data = MyItemManager.Instance.GetItem(saved.code);
                if (data == null)
                {
                    continue;
                }

                var own = new ItemOwnInfo(
                    saved.code,
                    saved.status,
                    (ItemOwnInfo.OwnType)saved.ownType,
                    ItemOwnInfo.BitrhType.From_SavedData)
                {
                    power = saved.power,
                    upgraded = saved.upgraded,
                    anvilsmithUpgraded = saved.anvil,
                    dementionVault = saved.vault,
                    cantUnequip = saved.cantUnequip,
                    instanceGUID = -1
                };
                result[i] = new ShopItemInfo
                {
                    soldOut = saved.soldOut,
                    price = saved.price,
                    promotionPercent = saved.promotionPercent,
                    discountPercent = saved.discountPercent,
                    item = own
                };
            }

            return result;
        }

        private static void SaveFoodSnapshot(
            DungeonNPC_Food food,
            MyFood[] items)
        {
            if (items == null)
            {
                return;
            }

            var persisted = new PersistedFoodStock
            {
                items = new PersistedFood[items.Length]
            };
            for (int i = 0; i < items.Length; i++)
            {
                MyFood item = items[i];
                persisted.items[i] = new PersistedFood
                {
                    code = item.BaseData.id,
                    soldOut = item.soldOut,
                    ate = item.ate,
                    additionalPrice = item.additionalPrice,
                    additionalSatiety = item.additionalSatiety,
                    hasSoulCookie = item.hasSoulCookie
                };
            }

            SaveManager.GetCurrent()["TrueCoop2P_Food_" + GetSaveKeyBase(food)] =
                JsonUtility.ToJson(persisted);
            SaveManager.Save();
        }

        private static MyFood[] LoadFoodSnapshot(DungeonNPC_Food food)
        {
            string json = SaveManager.GetCurrent().GetValue(
                "TrueCoop2P_Food_" + GetSaveKeyBase(food),
                string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            PersistedFoodStock persisted =
                JsonUtility.FromJson<PersistedFoodStock>(json);
            if (persisted?.items == null)
            {
                return null;
            }

            var result = new MyFood[persisted.items.Length];
            for (int i = 0; i < persisted.items.Length; i++)
            {
                PersistedFood saved = persisted.items[i];
                MyFoodData data = MyFoodManager.Instance.GetFood(saved.code);
                if (data == null)
                {
                    continue;
                }

                result[i] = new MyFood(data)
                {
                    soldOut = saved.soldOut,
                    ate = saved.ate,
                    additionalPrice = saved.additionalPrice,
                    additionalSatiety = saved.additionalSatiety,
                    hasSoulCookie = saved.hasSoulCookie
                };
                result[i].AmplifyRandom();
            }

            return result;
        }

        private static string GetSaveKeyBase(MonoBehaviour target)
        {
            string key = Traverse.Create(target)
                .Field("saveKeyBase")
                .GetValue<string>();
            if (!string.IsNullOrEmpty(key))
            {
                return key;
            }

            Vector3 position = target.transform.position;
            return $"{target.GetType().Name}_{Mathf.RoundToInt(position.x)}_{Mathf.RoundToInt(position.y)}";
        }

        private static IProceduralDungeon GetCurrentDungeon()
        {
            return StageManager.Instance != null && StageManager.Instance.current != null
                ? StageManager.Instance.current.GetCurrent()
                : null;
        }

        private static ShopStock GetShopState(DungeonNPC_Shop shop)
        {
            int key = shop.GetInstanceID();
            if (!shopStocks.TryGetValue(key, out ShopStock state))
            {
                state = new ShopStock();
                shopStocks[key] = state;
            }
            return state;
        }

        private static FoodStock GetFoodState(DungeonNPC_Food food)
        {
            int key = food.GetInstanceID();
            if (!foodStocks.TryGetValue(key, out FoodStock state))
            {
                state = new FoodStock();
                foodStocks[key] = state;
            }
            return state;
        }

        private static RewardStock GetRewardState(MonoBehaviour target)
        {
            int key = target.GetInstanceID();
            if (!rewardStocks.TryGetValue(key, out RewardStock state))
            {
                state = new RewardStock { SecondId = -1 };
                rewardStocks[key] = state;
            }
            return state;
        }

        private static ShopItemInfo[] CloneShop(
            ShopItemInfo[] source,
            bool resetSold)
        {
            if (source == null)
            {
                return null;
            }

            ShopItemInfo[] result = new ShopItemInfo[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                ShopItemInfo item = source[i];
                result[i] = new ShopItemInfo
                {
                    price = item.price,
                    promotionPercent = item.promotionPercent,
                    discountPercent = item.discountPercent,
                    soldOut = resetSold ? false : item.soldOut,
                    item = CloneItem(item.item)
                };
            }

            return result;
        }

        private static ItemOwnInfo CloneItem(ItemOwnInfo item)
        {
            if (item == null)
            {
                return null;
            }

            var clone = (ItemOwnInfo)item.Clone();
            clone.instanceGUID = -1;
            clone.status = item.status == null
                ? new List<string>()
                : new List<string>(item.status);
            return clone;
        }

        private static MyFood[] CloneFoods(MyFood[] source, bool resetSold)
        {
            if (source == null)
            {
                return null;
            }

            MyFood[] result = new MyFood[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                result[i] = CloneFood(source[i], resetSold);
            }
            return result;
        }

        private static MyFood CloneFood(MyFood food, bool resetSold)
        {
            var clone = (MyFood)typeof(object)
                .GetMethod(
                    "MemberwiseClone",
                    System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic)
                .Invoke(food, null);
            if (resetSold)
            {
                clone.ate = false;
                clone.soldOut = false;
            }
            return clone;
        }
    }
}

