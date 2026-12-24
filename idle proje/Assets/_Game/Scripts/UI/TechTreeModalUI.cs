using System;
using AstroCore.Characters;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.Progression;
using AstroCore.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AstroCore.UI
{
    /// <summary>
    /// HUD'daki "AR-GE [T]" butonu ve tıklandığında açılan 6 Düğümlü Teknoloji & Araştırma Ağacı modalı.
    /// Kristal, Altın ve Yakıt harcayarak tüm koloniye kalıcı çarpanlar kazandırır ve aktif karakter pasifini gösterir.
    /// </summary>
    public sealed class TechTreeModalUI : MonoBehaviour
    {
        [Serializable]
        public struct NodeCardSlot
        {
            public TMP_Text titleText;
            public TMP_Text levelText;
            public TMP_Text effectText;
            public Button actionButton;
            public Image actionButtonBg;
            public TMP_Text actionLabel;
            public Image accentBar;
        }

        public static TechTreeModalUI Instance { get; private set; }

        [Header("HUD AR-GE Butonu")]
        [SerializeField] private Button hudOpenButton;
        [SerializeField] private Image hudButtonBorder;
        [SerializeField] private TMP_Text hudBadgeText;

        [Header("AR-GE Modal Penceresi")]
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text characterPassiveText;
        [SerializeField] private TMP_Text currencyBalancesText;
        [SerializeField] private NodeCardSlot[] nodeSlots = Array.Empty<NodeCardSlot>();

        private static readonly Color BorderIdle = new Color(0.20f, 0.38f, 0.48f, 0.96f);
        private static readonly Color BorderReady = new Color(0.24f, 0.92f, 0.62f, 1.00f);
        private static readonly Color BtnAffordable = new Color(0.11f, 0.50f, 0.28f, 1.00f);
        private static readonly Color BtnLocked = new Color(0.11f, 0.17f, 0.24f, 0.96f);
        private static readonly Color BtnMaxed = new Color(0.10f, 0.34f, 0.48f, 0.96f);

        public bool IsOpen => modalRoot != null && modalRoot.activeSelf;

        private void Awake()
        {
            Instance = this;
            BindButtons();
            if (modalRoot != null) modalRoot.SetActive(false);
        }

        private void OnEnable()
        {
            Instance = this;
            BindButtons();
            RefreshUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void WireReferences(
            Button openBtn,
            Image openBorder,
            TMP_Text badgeTxt,
            GameObject modal,
            Button closeBtn,
            TMP_Text passiveTxt,
            TMP_Text balancesTxt,
            NodeCardSlot[] slots)
        {
            hudOpenButton = openBtn;
            hudButtonBorder = openBorder;
            hudBadgeText = badgeTxt;
            modalRoot = modal;
            closeButton = closeBtn;
            characterPassiveText = passiveTxt;
            currencyBalancesText = balancesTxt;
            nodeSlots = slots ?? Array.Empty<NodeCardSlot>();
            BindButtons();
            if (modalRoot != null) modalRoot.SetActive(false);
        }

        public void OpenModal()
        {
            if (BackpackInventoryModalUI.Instance != null && BackpackInventoryModalUI.Instance.IsOpen)
            {
                BackpackInventoryModalUI.Instance.CloseModal();
            }
            if (modalRoot != null)
            {
                modalRoot.SetActive(true);
                RefreshUI();
            }
        }

        public void CloseModal()
        {
            if (modalRoot != null && modalRoot.activeSelf)
            {
                modalRoot.SetActive(false);
            }
        }

        public void ToggleModal()
        {
            if (IsOpen) CloseModal();
            else OpenModal();
        }

        private void Update()
        {
            bool hudActive = UIManager.Instance == null || UIManager.Instance.CurrentScreen == UIScreenType.GameplayHUD;
            if (!hudActive)
            {
                if (IsOpen) CloseModal();
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.tKey.wasPressedThisFrame)
                {
                    ToggleModal();
                }
                else if (IsOpen && kb.escapeKey.wasPressedThisFrame)
                {
                    CloseModal();
                }
            }

            RefreshUI();
        }

        private void BindButtons()
        {
            if (hudOpenButton != null)
            {
                hudOpenButton.onClick.RemoveAllListeners();
                hudOpenButton.onClick.AddListener(ToggleModal);
            }
            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(CloseModal);
            }
            if (nodeSlots != null)
            {
                for (int i = 0; i < nodeSlots.Length; i++)
                {
                    Button btn = nodeSlots[i].actionButton;
                    if (btn == null) continue;
                    int capturedIndex = i;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnResearchButtonClicked(capturedIndex));
                }
            }
        }

        private void OnResearchButtonClicked(int nodeIndex)
        {
            if (ResearchManager.Instance == null) return;
            if (nodeIndex < 0 || nodeIndex >= ResearchManager.NodeCount) return;

            if (ResearchManager.Instance.TryResearch((ResearchId)nodeIndex))
            {
                SaveManager.Instance?.SaveNow();
                RefreshUI();
            }
        }

        private void RefreshUI()
        {
            var rm = ResearchManager.Instance;
            int totalLvls = rm != null ? rm.TotalResearchLevels : 0;
            bool anyAffordable = rm != null && rm.HasAnyAffordableResearch();

            if (hudBadgeText != null)
            {
                hudBadgeText.text = anyAffordable ? $"HAZIR!\n{totalLvls} / 30" : $"{totalLvls} / 30";
                hudBadgeText.color = anyAffordable
                    ? new Color(0.36f, 1.00f, 0.70f, 1f)
                    : new Color(0.80f, 0.96f, 1.00f, 1f);
            }
            if (hudButtonBorder != null)
            {
                hudButtonBorder.color = anyAffordable ? BorderReady : BorderIdle;
            }

            if (!IsOpen) return;

            if (characterPassiveText != null)
            {
                string passive = CharacterManager.Instance != null
                    ? CharacterManager.Instance.ActiveCharacterBonusText
                    : "Komutan: +%15 Kredi Geliri";
                characterPassiveText.text = $"AKTİF KARAKTER PASİFİ:  <color=#5DE28D>{passive}</color>";
            }

            if (currencyBalancesText != null)
            {
                var econ = EconomyManager.Instance;
                string shards = econ != null ? econ.GetBalance(CurrencyType.CrystalShards).ToShortString() : "0";
                string gold = econ != null ? econ.GetBalance(CurrencyType.GoldIngots).ToShortString() : "0";
                string fuel = econ != null ? econ.GetBalance(CurrencyType.PlasmaFuel).ToShortString() : "0";
                currencyBalancesText.text =
                    $"<color=#8BE6FF>KRİSTAL: {shards}</color>   <color=#70849A>|</color>   " +
                    $"<color=#F8D45C>ALTIN: {gold}</color>   <color=#70849A>|</color>   " +
                    $"<color=#FF9F4A>YAKIT: {fuel}</color>";
            }

            if (nodeSlots == null || rm == null) return;

            int count = Mathf.Min(nodeSlots.Length, ResearchManager.NodeCount);
            for (int i = 0; i < count; i++)
            {
                ResearchId id = (ResearchId)i;
                ResearchNodeInfo info = ResearchManager.Nodes[i];
                NodeCardSlot slot = nodeSlots[i];
                int lvl = rm.GetLevel(id);
                bool maxed = rm.IsMaxed(id);
                bool canAfford = rm.CanResearch(id);

                if (slot.titleText != null) slot.titleText.text = info.Title;
                if (slot.levelText != null)
                {
                    slot.levelText.text = $"SV. {lvl}/{info.MaxLevel}";
                    slot.levelText.color = maxed ? new Color(0.36f, 0.94f, 1.00f, 1f) : info.AccentColor;
                }
                if (slot.effectText != null) slot.effectText.text = info.EffectSummary;
                if (slot.accentBar != null) slot.accentBar.color = info.AccentColor;

                if (slot.actionButton != null) slot.actionButton.interactable = canAfford;
                if (slot.actionButtonBg != null)
                {
                    slot.actionButtonBg.color = maxed ? BtnMaxed : (canAfford ? BtnAffordable : BtnLocked);
                }
                if (slot.actionLabel != null)
                {
                    if (maxed)
                    {
                        slot.actionLabel.text = "MAKSİMUM SEVİYE";
                        slot.actionLabel.color = new Color(0.55f, 0.94f, 1.00f, 1f);
                    }
                    else
                    {
                        string curName = GetCurrencyName(info.Currency);
                        string costStr = rm.GetNextCost(id).ToShortString();
                        slot.actionLabel.text = $"ARAŞTIR  ({costStr} {curName})";
                        slot.actionLabel.color = canAfford ? Color.white : new Color(0.62f, 0.72f, 0.82f, 1f);
                    }
                }
            }
        }

        private static string GetCurrencyName(CurrencyType currency)
        {
            return currency switch
            {
                CurrencyType.CrystalShards => "Kristal",
                CurrencyType.GoldIngots => "Altın",
                CurrencyType.PlasmaFuel => "Yakıt",
                _ => "Kredi"
            };
        }
    }
}
