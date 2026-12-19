using UnityEngine;

namespace DungreedTrueCoop
{
    internal static class CoopPlayerPersistence
    {
        private const string Prefix = "TrueCoop2P_";

        internal static void CaptureAndSave(Player second)
        {
            if (second == null)
            {
                return;
            }

            SaveData save = SaveManager.GetCurrent();
            save[Prefix + "Initialized"] = true;
            save[Prefix + "Money"] = second.money;
            save[Prefix + "Satiety"] = second.satiety;
            save[Prefix + "ActivatedWeapon"] = second.activatedWeaponNum;
            save[Prefix + "HpRatio"] = second._creature != null
                ? second._creature.status.GetCurHPRatio()
                : 1f;

            for (int i = 0; i < second.inventory.Count; i++)
            {
                WriteItem(save, Prefix + "Inventory_" + i, second.inventory[i]);
            }

            WriteItem(save, Prefix + "MainWeapon_0", Get(second.equippedMainWeapons, 0));
            WriteItem(save, Prefix + "MainWeapon_1", Get(second.equippedMainWeapons, 1));
            WriteItem(save, Prefix + "OffWeapon_0", Get(second.equippedOffWeapons, 0));
            WriteItem(save, Prefix + "OffWeapon_1", Get(second.equippedOffWeapons, 1));
            save[Prefix + "AccessoryCount"] = second.equippedAccessory.Count;
            for (int i = 0; i < second.equippedAccessory.Count; i++)
            {
                WriteItem(save, Prefix + "Accessory_" + i, second.equippedAccessory[i]);
            }

            PlayerAbility ability = second._ability;
            if (ability != null)
            {
                save[Prefix + "Ability_HeroLevel"] = ability.heroLevel;
                save[Prefix + "Ability_HeroExp"] = ability.heroEXP;
                save[Prefix + "Ability_Points"] = ability.abilityPoint;
                foreach (var pair in ability.abilityInstances)
                {
                    if (pair.Value != null)
                    {
                        save[Prefix + "AbilityLevel_" + pair.Key] = pair.Value.level;
                    }
                }
            }

            SaveManager.Save();
            CoopPlugin.Instance?.LogInfo(
                $"Saved Player 2 state: money={second.money}, "
                + $"inventory={CountItems(second.inventory)}.");
        }

        internal static void LoadIfAvailable(Player second)
        {
            if (second == null)
            {
                return;
            }

            SaveData save = SaveManager.GetCurrent();
            if (!save.GetValue(Prefix + "Initialized", false))
            {
                return;
            }

            second.money = save.GetValue(Prefix + "Money", 0);
            second.lastMoney = second.money;
            second.satiety = save.GetValue(Prefix + "Satiety", 0);
            second.activatedWeaponNum = save.GetValue(Prefix + "ActivatedWeapon", 0);

            LoadEquipment(
                second,
                "MainWeapon_0",
                EquipmentSlot.MAINWEAPON1);
            LoadEquipment(
                second,
                "MainWeapon_1",
                EquipmentSlot.MAINWEAPON2);
            LoadEquipment(
                second,
                "OffWeapon_0",
                EquipmentSlot.OFFWEAPON1);
            LoadEquipment(
                second,
                "OffWeapon_1",
                EquipmentSlot.OFFWEAPON2);

            int accessoryCount = Mathf.Min(
                12,
                save.GetValue(Prefix + "AccessoryCount", 0));
            for (int i = 0; i < accessoryCount; i++)
            {
                EquipmentSlot slot = (EquipmentSlot)(
                    (int)EquipmentSlot.ACCESSORY0 + i);
                LoadEquipment(second, "Accessory_" + i, slot);
            }

            for (int i = 0; i < second.inventory.Count; i++)
            {
                ItemOwnInfo item = ReadItem(save, Prefix + "Inventory_" + i);
                if (item == null)
                {
                    continue;
                }

                second.SetInventory(i, item);
                if (!item.lorded
                    && item.instanceGUID != -1
                    && !second.ItemGUIDs.ContainsKey(item.instanceGUID))
                {
                    second.ItemGUIDs.Add(item.instanceGUID, item);
                }
            }

            PlayerAbility ability = second._ability;
            if (ability != null)
            {
                ability.heroLevel = save.GetValue(Prefix + "Ability_HeroLevel", 1);
                ability.heroEXP = save.GetValue(Prefix + "Ability_HeroExp", 0);
                ability.abilityPoint = save.GetValue(Prefix + "Ability_Points", 0);
                foreach (var pair in ability.abilityInstances)
                {
                    pair.Value.level = save.GetValue(Prefix + "AbilityLevel_" + pair.Key, 0);
                }
                ability.UpdateAbility();
            }

            float hpRatio = Mathf.Clamp01(save.GetValue(Prefix + "HpRatio", 1f));
            second._creature.status.hp =
                Mathf.Max(1f, second._creature.status.GetMAXHP() * hpRatio);
            second.UpdateActivatedWeapon();
            CoopPlugin.Instance?.LogInfo(
                $"Restored Player 2 state: money={second.money}, "
                + $"inventory={CountItems(second.inventory)}, "
                + $"abilityPoints={second._ability?.abilityPoint ?? 0}.");
        }

        private static void LoadEquipment(Player player, string key, EquipmentSlot slot)
        {
            ItemOwnInfo item = ReadItem(SaveManager.GetCurrent(), Prefix + key);
            if (item == null)
            {
                return;
            }

            if (!player.GetItem(item, popup: false, autoEquipment: false))
            {
                return;
            }

            int index = FindInventoryIndex(player, item);
            if (index >= 0)
            {
                player.EquipItemInInventory(index, slot, autoRequest: true);
            }
        }

        private static int FindInventoryIndex(Player player, ItemOwnInfo item)
        {
            for (int i = 0; i < player.inventory.Count; i++)
            {
                if (ReferenceEquals(player.inventory[i], item))
                {
                    return i;
                }
            }

            return -1;
        }

        private static ItemOwnInfo Get(ItemOwnInfo[] items, int index)
        {
            return items != null && index < items.Length ? items[index] : null;
        }

        private static int CountItems(System.Collections.Generic.List<ItemOwnInfo> items)
        {
            int count = 0;
            if (items == null)
            {
                return count;
            }

            foreach (ItemOwnInfo item in items)
            {
                if (item != null && item.itemCode > 0)
                {
                    count++;
                }
            }

            return count;
        }

        private static void WriteItem(SaveData save, string prefix, ItemOwnInfo item)
        {
            bool exists = item != null && item.itemCode > 0;
            save[prefix + "_Exists"] = exists;
            if (!exists)
            {
                return;
            }

            save[prefix + "_Code"] = item.itemCode;
            save[prefix + "_Guid"] = item.instanceGUID;
            save[prefix + "_Lorded"] = item.lorded;
            save[prefix + "_Power"] = item.power;
            save[prefix + "_Tags"] = item.tags ?? string.Empty;
            save[prefix + "_Upgraded"] = item.upgraded;
            save[prefix + "_Anvil"] = item.anvilsmithUpgraded;
            save[prefix + "_Vault"] = item.dementionVault;
            save[prefix + "_CantUnequip"] = item.cantUnequip;
            save[prefix + "_OwnType"] = (int)item.ownType;
            save[prefix + "_StatusCount"] = item.status?.Count ?? 0;
            if (item.status == null)
            {
                return;
            }

            for (int i = 0; i < item.status.Count; i++)
            {
                save[prefix + "_Status_" + i] = item.status[i];
            }
        }

        private static ItemOwnInfo ReadItem(SaveData save, string prefix)
        {
            if (!save.GetValue(prefix + "_Exists", false))
            {
                return null;
            }

            int code = save.GetValue(prefix + "_Code", -1);
            if (code <= 0)
            {
                return null;
            }

            ItemOwnInfo.OwnType ownType = (ItemOwnInfo.OwnType)save.GetValue(
                prefix + "_OwnType",
                (int)ItemOwnInfo.OwnType.NORMAL);
            var item = new ItemOwnInfo(
                code,
                ownType,
                ItemOwnInfo.BitrhType.From_SavedData)
            {
                instanceGUID = save.GetValue(prefix + "_Guid", -1),
                lorded = save.GetValue(prefix + "_Lorded", false),
                power = save.GetValue(prefix + "_Power", 1f),
                tags = save.GetValue(prefix + "_Tags", string.Empty),
                upgraded = save.GetValue(prefix + "_Upgraded", false),
                anvilsmithUpgraded = save.GetValue(prefix + "_Anvil", false),
                dementionVault = save.GetValue(prefix + "_Vault", false),
                cantUnequip = save.GetValue(prefix + "_CantUnequip", false)
            };

            item.status.Clear();
            int statusCount = save.GetValue(prefix + "_StatusCount", 0);
            for (int i = 0; i < statusCount; i++)
            {
                item.status.Add(save.GetValue(prefix + "_Status_" + i, string.Empty));
            }

            return item;
        }
    }
}

