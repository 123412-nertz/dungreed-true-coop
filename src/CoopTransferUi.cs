using System.Collections.Generic;
using UnityEngine;

namespace DungreedTrueCoop
{
    internal static class CoopTransferUi
    {
        private sealed class TransferEntry
        {
            internal string Label;
            internal ItemOwnInfo Item;
            internal EquipmentSlot Slot;
            internal int InventoryIndex;
            internal bool Equipped;
        }

        private static Vector2 scrollPosition;
        private static string lastMessage = string.Empty;
        private static float messageExpireTime;

        internal static bool IsOpen { get; private set; }

        internal static void Update(Player source)
        {
            bool inventoryOpen =
                UIManager.Instance?.inventoryPanel?.IsOpened() == true;
            if (!inventoryOpen || source == null)
            {
                IsOpen = false;
                return;
            }

            bool toggle = Input.GetKeyDown(KeyCode.K)
                || TrueCoopSession.GetGamepadButtonDown(4);
            if (toggle)
            {
                IsOpen = !IsOpen;
                scrollPosition = Vector2.zero;
            }
        }

        internal static void Close()
        {
            IsOpen = false;
            scrollPosition = Vector2.zero;
        }

        internal static void Draw(Player source)
        {
            if (!IsOpen || source == null)
            {
                return;
            }

            Player destination = TrueCoopSession.GetOtherPlayer(source);
            if (destination == null)
            {
                return;
            }

            float width = Mathf.Min(760f, Screen.width - 80f);
            float height = Mathf.Min(620f, Screen.height - 100f);
            var panel = new Rect(
                (Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f,
                width,
                height);
            GUI.Box(panel, "背包物品转移");

            GUI.Label(
                new Rect(panel.x + 24f, panel.y + 34f, panel.width - 48f, 28f),
                "选择一件物品交给另一位玩家 · K / 手柄 Button 4 关闭");
            if (Time.unscaledTime <= messageExpireTime)
            {
                GUI.Label(
                    new Rect(panel.x + 24f, panel.y + 62f, panel.width - 48f, 24f),
                    lastMessage);
            }

            List<TransferEntry> entries = BuildEntries(source);
            Rect view = new(
                panel.x + 18f,
                panel.y + 92f,
                panel.width - 36f,
                panel.height - 112f);
            int visibleRows = Mathf.Max(1, Mathf.CeilToInt(entries.Count / 2f));
            scrollPosition = GUI.BeginScrollView(
                view,
                scrollPosition,
                new Rect(0f, 0f, view.width - 20f, visibleRows * 42f + 8f));

            for (int i = 0; i < entries.Count; i++)
            {
                TransferEntry entry = entries[i];
                float x = (i % 2) * ((view.width - 28f) * 0.5f);
                float y = (i / 2) * 42f;
                if (GUI.Button(
                        new Rect(x, y, (view.width - 34f) * 0.5f, 36f),
                        entry.Label))
                {
                    Transfer(source, destination, entry);
                    break;
                }
            }

            GUI.EndScrollView();
        }

        private static List<TransferEntry> BuildEntries(Player source)
        {
            var entries = new List<TransferEntry>();
            for (int i = 0; i < source.inventory.Count; i++)
            {
                ItemOwnInfo item = source.inventory[i];
                if (item == null || item.itemCode <= 0)
                {
                    continue;
                }

                entries.Add(new TransferEntry
                {
                    Item = item,
                    InventoryIndex = i,
                    Label = $"{GetName(item)}  [背包 {i + 1}]"
                });
            }

            AddEquipped(entries, source.equippedMainWeapons, 0, EquipmentSlot.MAINWEAPON1);
            AddEquipped(entries, source.equippedMainWeapons, 1, EquipmentSlot.MAINWEAPON2);
            AddEquipped(entries, source.equippedOffWeapons, 0, EquipmentSlot.OFFWEAPON1);
            AddEquipped(entries, source.equippedOffWeapons, 1, EquipmentSlot.OFFWEAPON2);
            for (int i = 0; i < source.equippedAccessory.Count && i < 12; i++)
            {
                ItemOwnInfo item = source.equippedAccessory[i];
                if (item != null && item.itemCode > 0)
                {
                    entries.Add(new TransferEntry
                    {
                        Item = item,
                        Equipped = true,
                        Slot = (EquipmentSlot)((int)EquipmentSlot.ACCESSORY0 + i),
                        Label = $"{GetName(item)}  [饰品 {i + 1}]"
                    });
                }
            }

            return entries;
        }

        private static void AddEquipped(
            List<TransferEntry> entries,
            ItemOwnInfo[] items,
            int index,
            EquipmentSlot slot)
        {
            if (items == null || index >= items.Length)
            {
                return;
            }

            ItemOwnInfo item = items[index];
            if (item != null && item.itemCode > 0)
            {
                entries.Add(new TransferEntry
                {
                    Item = item,
                    Equipped = true,
                    Slot = slot,
                    Label = $"{GetName(item)}  [{slot}]"
                });
            }
        }

        private static void Transfer(Player source, Player destination, TransferEntry entry)
        {
            if (destination.CountOfEmptyInventory <= 0)
            {
                SetMessage("接收方背包已满，无法转移。");
                return;
            }

            ItemOwnInfo item = entry.Item;
            if (entry.Equipped)
            {
                source.UnequipItem(
                    entry.Slot,
                    ignoreBattleState: true,
                    ignoreLockEquipment: true);
                entry.InventoryIndex = FindInventoryIndex(source, item);
                if (entry.InventoryIndex < 0)
                {
                    SetMessage("物品无法卸下，请确认背包有空位。");
                    return;
                }
            }

            if (entry.InventoryIndex < 0 || entry.InventoryIndex >= source.inventory.Count)
            {
                SetMessage("找不到要转移的背包物品。");
                return;
            }

            source.SetInventory(entry.InventoryIndex, null);
            if (item.instanceGUID != -1)
            {
                source.ItemGUIDs.Remove(item.instanceGUID);
            }

            if (!destination.GetItem(item, popup: false, autoEquipment: true))
            {
                source.SetInventory(entry.InventoryIndex, item);
                if (item.instanceGUID != -1)
                {
                    source.ItemGUIDs[item.instanceGUID] = item;
                }
                SetMessage("转移失败，物品已放回原背包。");
                return;
            }

            source.InitializeSetEffect();
            source.ApplyAllEquipEffect();
            UIManager.Instance.inventoryPanel.UpdatePanel();
            CoopPlugin.Instance?.LogInfo(
                $"Transferred {GetName(item)} ({item.itemCode}) "
                + $"from {source.name} to {destination.name}.");
            SetMessage($"“{GetName(item)}”已交给另一位玩家。");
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

        private static string GetName(ItemOwnInfo item)
        {
            MyItemData data = MyItemManager.Instance.GetItem(item.itemCode);
            return data != null ? I._(data.aName) : item.itemCode.ToString();
        }

        private static void SetMessage(string text)
        {
            lastMessage = text;
            messageExpireTime = Time.unscaledTime + 2.5f;
        }
    }
}

