using AstroCore.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AstroCore.UI
{
    /// <summary>
    /// Oyun içi Duraklatma (Pause) menüsü kontrolcüsü.
    /// Resume, Settings, Galaxy Map, Main Menu ve manuel OYUNU KAYDET aksiyonlarını yönetir.
    /// Ana Menü'ye dönerken ilerlemeyi otomatik kaydeder.
    /// </summary>
    public sealed class PauseView : MonoBehaviour
    {
        [Header("Duraklatma Menü Butonları")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button galaxyMapButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private Button saveGameButton;
        [SerializeField] private TMP_Text saveGameLabel;
        [SerializeField] private Image saveGameBackground;

        private static readonly Color SaveIdleColor = new Color(0.11f, 0.44f, 0.28f, 1f);
        private static readonly Color SaveDoneColor = new Color(0.18f, 0.72f, 0.42f, 1f);
        private float saveFeedbackTimer;

        private void Awake()
        {
            if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
            if (galaxyMapButton != null) galaxyMapButton.onClick.AddListener(OnGalaxyMapClicked);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(OnMainMenuClicked);
            if (saveGameButton != null) saveGameButton.onClick.AddListener(OnSaveGameClicked);
        }

        private void OnEnable()
        {
            saveFeedbackTimer = 0f;
            ResetSaveButtonVisual();
        }

        private void Update()
        {
            if (saveFeedbackTimer > 0f)
            {
                saveFeedbackTimer -= Time.unscaledDeltaTime;
                if (saveFeedbackTimer <= 0f)
                {
                    ResetSaveButtonVisual();
                }
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                OnResumeClicked();
            }
        }

        public void WireReferences(
            Button resumeBtn,
            Button settingsBtn,
            Button galaxyMapBtn,
            Button mainMenuBtn,
            Button saveBtn = null,
            TMP_Text saveLbl = null,
            Image saveBg = null)
        {
            resumeButton = resumeBtn;
            settingsButton = settingsBtn;
            galaxyMapButton = galaxyMapBtn;
            mainMenuButton = mainMenuBtn;
            saveGameButton = saveBtn;
            saveGameLabel = saveLbl;
            saveGameBackground = saveBg;
        }

        private void OnSaveGameClicked()
        {
            bool saved = SaveManager.Instance != null && SaveManager.Instance.SaveNowWithToast();
            if (saved)
            {
                saveFeedbackTimer = 2.2f;
                if (saveGameLabel != null) saveGameLabel.text = "✓ KAYDEDİLDİ!";
                if (saveGameBackground != null) saveGameBackground.color = SaveDoneColor;
            }
        }

        private void ResetSaveButtonVisual()
        {
            if (saveGameLabel != null) saveGameLabel.text = "OYUNU KAYDET";
            if (saveGameBackground != null) saveGameBackground.color = SaveIdleColor;
        }

        private static void OnResumeClicked()
        {
            UIManager.Instance?.ResumeFromPause();
        }

        private static void OnSettingsClicked()
        {
            UIManager.Instance?.OpenSettingsFromPause();
        }

        private static void OnGalaxyMapClicked()
        {
            SaveManager.Instance?.SaveNow();
            UIManager.Instance?.ShowScreen(UIScreenType.GalaxyMap);
        }

        private static void OnMainMenuClicked()
        {
            SaveManager.Instance?.SaveNow();
            UIManager.Instance?.ShowScreen(UIScreenType.MainMenu);
        }
    }
}
