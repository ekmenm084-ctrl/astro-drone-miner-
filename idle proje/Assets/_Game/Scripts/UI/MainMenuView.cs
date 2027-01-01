using System;
using System.Globalization;
using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.SaveSystem;
using TMPro;
using UnityEngine;

namespace AstroCore.UI
{
    /// <summary>
    /// Ana Menü Ekranı: DEVAM ET, YENİ OYUN, OYUN YÜKLE, AYARLAR, ÇIKIŞ YAP,
    /// KARAKTER SEÇ, GALAKSİ, HANGAR, MAĞAZA, GÜNLÜK ÖDÜL ve 2 canlı kaynak sayacı.
    /// </summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        [Header("Butonlar")]
        [SerializeField] private UnityEngine.UI.Button playButton;
        [SerializeField] private UnityEngine.UI.Button newGameButton;
        [SerializeField] private UnityEngine.UI.Button loadGameButton;
        [SerializeField] private UnityEngine.UI.Button quitButton;
        [SerializeField] private UnityEngine.UI.Button galaxyMapButton;
        [SerializeField] private UnityEngine.UI.Button quickGalaxyButton;
        [SerializeField] private UnityEngine.UI.Button hangarButton;
        [SerializeField] private UnityEngine.UI.Button shopButton;
        [SerializeField] private UnityEngine.UI.Button dailyRewardButton;
        [SerializeField] private UnityEngine.UI.Button quickDailyGoldButton;
        [SerializeField] private UnityEngine.UI.Button settingsButton;
        [SerializeField] private UnityEngine.UI.Button characterSelectButton;

        [Header("Kaynak Metinleri")]
        [SerializeField] private TMP_Text creditsText;
        [SerializeField] private TMP_Text shardsText;
        [SerializeField] private TMP_Text rightCreditsText;

        private void Awake()
        {
            if (playButton != null) playButton.onClick.AddListener(OnContinueClicked);
            if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
            if (loadGameButton != null) loadGameButton.onClick.AddListener(OnLoadGameClicked);
            if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
            if (galaxyMapButton != null) galaxyMapButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.GalaxyMap));
            if (quickGalaxyButton != null) quickGalaxyButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.GalaxyMap));
            if (hangarButton != null) hangarButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.Hangar));
            if (shopButton != null) shopButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.Shop));
            if (dailyRewardButton != null) dailyRewardButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.DailyReward));
            if (quickDailyGoldButton != null) quickDailyGoldButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.DailyReward));
            if (settingsButton != null) settingsButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.Settings));
            if (characterSelectButton != null) characterSelectButton.onClick.AddListener(() => UIManager.Instance?.ShowScreen(UIScreenType.CharacterSelect));
        }

        private void OnEnable()
        {
            EventBus.Subscribe<CurrencyChangedEvent>(OnCurrencyChanged);
            RefreshBalances();
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<CurrencyChangedEvent>(OnCurrencyChanged);
        }

        public void WireReferences(
            UnityEngine.UI.Button play,
            UnityEngine.UI.Button map,
            UnityEngine.UI.Button quickMap,
            UnityEngine.UI.Button hangar,
            UnityEngine.UI.Button shop,
            UnityEngine.UI.Button daily,
            UnityEngine.UI.Button quickDaily,
            UnityEngine.UI.Button settings,
            TMP_Text credits,
            TMP_Text shards,
            TMP_Text rightCredits,
            UnityEngine.UI.Button characterBtn = null,
            UnityEngine.UI.Button newGameBtn = null,
            UnityEngine.UI.Button loadGameBtn = null,
            UnityEngine.UI.Button quitBtn = null)
        {
            playButton = play;
            newGameButton = newGameBtn;
            loadGameButton = loadGameBtn;
            quitButton = quitBtn;
            galaxyMapButton = map;
            quickGalaxyButton = quickMap;
            hangarButton = hangar;
            shopButton = shop;
            dailyRewardButton = daily;
            quickDailyGoldButton = quickDaily;
            settingsButton = settings;
            characterSelectButton = characterBtn;
            creditsText = credits;
            shardsText = shards;
            rightCreditsText = rightCredits;
        }

        private static void OnContinueClicked()
        {
            UIManager.Instance?.ShowScreen(UIScreenType.GameplayHUD);
        }

        private void OnNewGameClicked()
        {
            if (SaveManager.Instance != null)
            {
                SaveManager.Instance.ResetAllProgress();
                SaveManager.Instance.SaveNow();
            }
            RefreshBalances();
            UIManager.Instance?.ShowScreen(UIScreenType.GameplayHUD);
            ColonyBaseController.Instance?.ShowToast("YENİ OYUN BAŞLADI! İlk Demir madenini kazmaya başla!", new Color(0.28f, 0.96f, 1.00f));
        }

        private void OnLoadGameClicked()
        {
            bool loaded = SaveManager.Instance != null && SaveManager.Instance.ReloadSavedGameFromDisk();
            RefreshBalances();
            UIManager.Instance?.ShowScreen(UIScreenType.GameplayHUD);
            if (loaded)
            {
                ColonyBaseController.Instance?.ShowToast("KAYITLI OYUN YÜKLENDİ! Kaldığın yerden devam ediyorsun.", new Color(0.26f, 1.00f, 0.62f));
            }
            else
            {
                ColonyBaseController.Instance?.ShowToast("Kayıtlı oyun bulunamadı — yeni kolonide başlıyorsun!", new Color(1.00f, 0.78f, 0.24f));
            }
        }

        private static void OnQuitClicked()
        {
            SaveManager.Instance?.SaveNow();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnCurrencyChanged(CurrencyChangedEvent evt) => RefreshBalances();

        private void RefreshBalances()
        {
            if (EconomyManager.Instance == null) return;
            if (creditsText != null) creditsText.text = FormatMenuBalance(EconomyManager.Instance.GetBalance(CurrencyType.GalacticCredits));
            if (shardsText != null) shardsText.text = FormatMenuBalance(EconomyManager.Instance.GetBalance(CurrencyType.CrystalShards));
            if (rightCreditsText != null && rightCreditsText.gameObject.activeSelf) rightCreditsText.gameObject.SetActive(false);
        }

        private static string FormatMenuBalance(BigNumber val)
        {
            if (val.IsZero) return "0";
            if (val.Exponent < 6)
            {
                double raw = Math.Round(val.ToDouble());
                return raw.ToString("#,##0", CultureInfo.InvariantCulture);
            }
            return val.ToShortString();
        }
    }
}
