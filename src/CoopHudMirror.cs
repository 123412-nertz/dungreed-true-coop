using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DungreedTrueCoop
{
    internal static class CoopHudMirror
    {
        private static readonly List<GameObject> clones = new();
        private static UI_CurrentWeapon secondaryWeapon;
        private static UI_GoldIndicator originalGold;
        private static UI_SatietyBar originalSatiety;
        private static UI_MiniMap originalMiniMap;
        private static UI_MiniMap clonedMiniMap;
        private static RectTransform clonedMiniMapRect;
        private static RectTransform originalWeaponRect;
        private static RectTransform originalMiniMapRect;
        private static Vector2 originalWeaponPosition;
        private static Vector2 originalMiniMapPosition;
        private static Player boundPlayer;
        private static bool active;
        private static int lastWidth;
        private static int lastHeight;
        private static float lastScale = -1f;

        internal static void Setup(Player player)
        {
            Teardown();
            UIManager ui = UIManager.Instance;
            if (ui == null || ui.rootWrapper == null || player == null)
            {
                return;
            }

            boundPlayer = player;
            active = true;
            lastWidth = 0;
            lastHeight = 0;
            lastScale = -1f;

            CloneHealthGroup(ui, player);
            CloneWeapon(ui, player);
            CloneIndicators(player);
            PrepareMiniMap(ui);
            CoopPlugin.Instance?.LogInfo(
                "Cloned native HUD groups for the second player.");
            Update();
        }

        internal static void Update()
        {
            if (!active || UIManager.Instance == null || UIManager.Instance._canvas == null)
            {
                return;
            }

            if (Screen.width == lastWidth
                && Screen.height == lastHeight
                && Mathf.Approximately(lastScale, UIManager.Instance._canvas.scaleFactor))
            {
                return;
            }

            lastWidth = Screen.width;
            lastHeight = Screen.height;
            lastScale = UIManager.Instance._canvas.scaleFactor;
            float halfWidth = Screen.width * 0.5f / Mathf.Max(0.01f, lastScale);
            if (originalWeaponRect != null)
            {
                originalWeaponRect.anchoredPosition =
                    originalWeaponPosition + new Vector2(-halfWidth, 0f);
            }
            if (originalMiniMapRect != null)
            {
                originalMiniMapRect.anchoredPosition =
                    originalMiniMapPosition + new Vector2(-halfWidth, 0f);
            }
        }

        internal static void Teardown()
        {
            if (!active)
            {
                return;
            }

            active = false;
            if (boundPlayer != null && secondaryWeapon != null)
            {
                boundPlayer.swapDelegate -= secondaryWeapon.OnSwapWeapon;
                boundPlayer.updateWeaponDelegate -= secondaryWeapon.OnUpdateWeapon;
            }

            if (originalWeaponRect != null)
            {
                originalWeaponRect.anchoredPosition = originalWeaponPosition;
            }
            if (originalMiniMapRect != null)
            {
                originalMiniMapRect.anchoredPosition = originalMiniMapPosition;
            }
            if (originalMiniMap != null)
            {
                originalMiniMap.enabled = true;
            }
            if (originalGold != null)
            {
                originalGold.enabled = true;
            }
            if (originalSatiety != null)
            {
                originalSatiety.enabled = true;
            }

            foreach (GameObject clone in clones)
            {
                if (clone != null)
                {
                    Object.Destroy(clone);
                }
            }
            clones.Clear();
            secondaryWeapon = null;
            originalWeaponRect = null;
            originalMiniMapRect = null;
            originalMiniMap = null;
            clonedMiniMap = null;
            clonedMiniMapRect = null;
            originalGold = null;
            originalSatiety = null;
            boundPlayer = null;
        }

        private static void CloneHealthGroup(UIManager ui, Player player)
        {
            if (ui.hpGroup == null)
            {
                return;
            }

            GameObject clone = Object.Instantiate(
                ui.hpGroup.gameObject,
                ui.hpGroup.transform.parent,
                worldPositionStays: false);
            clones.Add(clone);
            clone.name = "[True-co-op] Player 2 HP Group";
            foreach (UI_CreatureHPBar bar in clone
                         .GetComponentsInChildren<UI_CreatureHPBar>(includeInactive: true))
            {
                bar.Initialize(player._creature);
            }

            UI_CreatureShieldBar shield =
                clone.GetComponentInChildren<UI_CreatureShieldBar>(includeInactive: true);
            if (shield != null)
            {
                shield.target = player._creature;
                shield.gameObject.SetActive(player._creature.status.maxShield > 0f);
            }

            UI_ControllerDashBar dash =
                clone.GetComponentInChildren<UI_ControllerDashBar>(includeInactive: true);
            dash?.ReBuild(player._characterController2D);
            PositionRelativeToSource(
                clone.transform as RectTransform,
                ui.hpGroup.transform as RectTransform,
                positiveOffset: true);
        }

        private static void CloneWeapon(UIManager ui, Player player)
        {
            if (ui.currentWeapon == null)
            {
                return;
            }

            originalWeaponRect = ui.currentWeapon.transform as RectTransform;
            if (originalWeaponRect != null)
            {
                originalWeaponPosition = originalWeaponRect.anchoredPosition;
            }

            GameObject clone = Object.Instantiate(
                ui.currentWeapon.gameObject,
                ui.currentWeapon.transform.parent,
                worldPositionStays: false);
            clones.Add(clone);
            clone.name = "[True-co-op] Player 2 Weapon HUD";
            if (originalWeaponRect != null)
            {
                (clone.transform as RectTransform).anchoredPosition =
                    originalWeaponPosition;
            }

            secondaryWeapon = clone.GetComponent<UI_CurrentWeapon>();
            secondaryWeapon.OnSwapWeapon(player.activatedWeaponNum);
            secondaryWeapon.OnUpdateWeapon(player.mainHands, player.offHands);
            player.swapDelegate += secondaryWeapon.OnSwapWeapon;
            player.updateWeaponDelegate += secondaryWeapon.OnUpdateWeapon;
        }

        private static void CloneIndicators(Player player)
        {
            originalGold = Object.FindObjectOfType<UI_GoldIndicator>();
            if (originalGold != null)
            {
                GameObject clone = Object.Instantiate(
                    originalGold.gameObject,
                    originalGold.transform.parent,
                    worldPositionStays: false);
                clones.Add(clone);
                clone.name = "[True-co-op] Player 2 Gold";
                UI_GoldIndicator clonedIndicator = clone.GetComponent<UI_GoldIndicator>();
                clonedIndicator.enabled = false;
                originalGold.enabled = true;
                var binding = clone.AddComponent<CoopGoldIndicatorBinding>();
                binding.Initialize(clonedIndicator.valueText, player);
                PositionRelativeToSource(
                    clone.transform as RectTransform,
                    originalGold.transform as RectTransform,
                    positiveOffset: true);
                LockRectAfterLayout(clone.transform as RectTransform);
            }

            originalSatiety = Object.FindObjectOfType<UI_SatietyBar>();
            if (originalSatiety != null)
            {
                GameObject clone = Object.Instantiate(
                    originalSatiety.gameObject,
                    originalSatiety.transform.parent,
                    worldPositionStays: false);
                clones.Add(clone);
                clone.name = "[True-co-op] Player 2 Satiety";
                UI_SatietyBar clonedIndicator = clone.GetComponent<UI_SatietyBar>();
                clonedIndicator.enabled = false;
                originalSatiety.enabled = true;
                var binding = clone.AddComponent<CoopSatietyBinding>();
                binding.Initialize(
                    clonedIndicator.valueImage,
                    clonedIndicator.valueText,
                    player);
                PositionRelativeToSource(
                    clone.transform as RectTransform,
                    originalSatiety.transform as RectTransform,
                    positiveOffset: true);
                LockRectAfterLayout(clone.transform as RectTransform);
            }
        }

        private static void PrepareMiniMap(UIManager ui)
        {
            if (ui.miniMap == null)
            {
                return;
            }

            originalMiniMap = ui.miniMap;
            originalMiniMapRect = ui.miniMap.transform as RectTransform;
            originalMiniMapPosition = originalMiniMapRect.anchoredPosition;
            GameObject clone = Object.Instantiate(
                ui.miniMap.gameObject,
                ui.miniMap.transform.parent,
                worldPositionStays: false);
            clones.Add(clone);
            clone.name = "[True-co-op] Player 2 MiniMap";
            clonedMiniMap = clone.GetComponent<UI_MiniMap>();
            if (clonedMiniMap != null)
            {
                clonedMiniMap.enabled = false;
            }
            clonedMiniMapRect = clone.transform as RectTransform;
            clonedMiniMapRect.anchoredPosition = originalMiniMapPosition;
            LockRectAfterLayout(clonedMiniMapRect);
            CoopMiniMapCloneBinding binding =
                clone.AddComponent<CoopMiniMapCloneBinding>();
            binding.Initialize(originalMiniMap, clonedMiniMap);
            originalMiniMap.enabled = false;
        }

        private static void LockRectAfterLayout(RectTransform rect)
        {
            if (rect == null)
            {
                return;
            }

            CoopRectPositionLock positionLock =
                rect.gameObject.AddComponent<CoopRectPositionLock>();
            positionLock.Initialize(rect, rect.anchoredPosition);
        }

        private static void PositionRelativeToSource(
            RectTransform target,
            RectTransform source,
            bool positiveOffset)
        {
            if (target == null || source == null)
            {
                return;
            }

            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            float half = Screen.width * 0.5f
                / Mathf.Max(0.01f, UIManager.Instance._canvas.scaleFactor);
            target.anchoredPosition = source.anchoredPosition
                + new Vector2(positiveOffset ? half : -half, 0f);
        }
    }

    internal sealed class CoopGoldIndicatorBinding : MonoBehaviour
    {
        private Text valueText;
        private Player player;

        internal void Initialize(Text text, Player target)
        {
            valueText = text;
            player = target;
        }

        private void Update()
        {
            if (valueText != null && player != null)
            {
                valueText.text = player.Money.ToString();
            }
        }
    }

    internal sealed class CoopSatietyBinding : MonoBehaviour
    {
        private Image valueImage;
        private Text valueText;
        private Player player;

        internal void Initialize(Image image, Text text, Player target)
        {
            valueImage = image;
            valueText = text;
            player = target;
        }

        private void Update()
        {
            if (player == null)
            {
                return;
            }

            if (valueImage != null)
            {
                valueImage.fillAmount = player.maxSatiety > 0
                    ? (float)player.satiety / player.maxSatiety
                    : 0f;
            }
            if (valueText != null)
            {
                string current = player.satiety > player.maxSatiety
                    ? $"<color=red>{player.satiety}</color>"
                    : player.satiety.ToString();
                valueText.text = current + " / " + player.maxSatiety;
            }
        }
    }

    internal sealed class CoopRectPositionLock : MonoBehaviour
    {
        private RectTransform rect;
        private Vector2 position;

        internal void Initialize(RectTransform target, Vector2 anchoredPosition)
        {
            rect = target;
            position = anchoredPosition;
        }

        private void LateUpdate()
        {
            if (rect != null)
            {
                rect.anchoredPosition = position;
            }
        }
    }

    internal sealed class CoopMiniMapCloneBinding : MonoBehaviour
    {
        private UI_MiniMap source;
        private UI_MiniMap clone;

        internal void Initialize(UI_MiniMap sourceMap, UI_MiniMap cloneMap)
        {
            source = sourceMap;
            clone = cloneMap;
        }

        private void LateUpdate()
        {
            if (source == null || clone == null || source.mapImage == null || clone.mapImage == null)
            {
                return;
            }

            Sprite sprite = source.mapImage.sprite;
            bool valid = source.mapImage.enabled && sprite != null;
            if (clone.mapImage.enabled != valid)
            {
                clone.mapImage.enabled = valid;
            }
            if (!valid)
            {
                return;
            }

            if (clone.mapImage.sprite != sprite)
            {
                clone.mapImage.sprite = sprite;
            }
            clone.mapImage.material = source.mapImage.material;
            clone.mapImage.color = source.mapImage.color;
            clone.mapImage.rectTransform.sizeDelta =
                source.mapImage.rectTransform.sizeDelta;
        }
    }
}

