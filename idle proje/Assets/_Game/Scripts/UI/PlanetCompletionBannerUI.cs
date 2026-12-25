using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Planets;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstroCore.UI
{
    /// <summary>
    /// Oyun ekranının üst kısmında yer alan canlı Harita Bitirme Barı.
    /// Her yeni maden açıldığında, otomatik kazıcı kurulduğunda ve Demir/Kükürt/Gümüş satıldığında
    /// kademeli dolar; %100 olduğunda oyuncuyu Geçiş Roketine yönlendirir.
    /// </summary>
    public sealed class PlanetCompletionBannerUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text percentText;
        [SerializeField] private TMP_Text detailText;
        [SerializeField] private RectTransform fillRect;
        [SerializeField] private Image fillImage;
        [SerializeField] private Image borderImage;

        private static readonly Color FillEarly = new Color(0.20f, 0.86f, 0.98f, 1f);
        private static readonly Color FillMid = new Color(0.98f, 0.78f, 0.22f, 1f);
        private static readonly Color FillComplete = new Color(0.24f, 0.98f, 0.58f, 1f);
        private static readonly Color BorderIdle = new Color(0.22f, 0.44f, 0.58f, 0.96f);
        private static readonly Color BorderComplete = new Color(0.28f, 0.98f, 0.62f, 1f);

        private float displayedRatio;
        private LaunchpadStation cachedLaunchpad;

        public void WireReferences(
            TMP_Text title,
            TMP_Text percent,
            TMP_Text detail,
            RectTransform fill,
            Image fillImg,
            Image borderImg)
        {
            titleText = title;
            percentText = percent;
            detailText = detail;
            fillRect = fill;
            fillImage = fillImg;
            borderImage = borderImg;
        }

        private void OnEnable()
        {
            EventBus.Subscribe<PlanetProgressChangedEvent>(OnPlanetProgressChanged);
            EventBus.Subscribe<PlanetChangedEvent>(OnPlanetChanged);
            RefreshImmediate();
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<PlanetProgressChangedEvent>(OnPlanetProgressChanged);
            EventBus.Unsubscribe<PlanetChangedEvent>(OnPlanetChanged);
        }

        private void OnPlanetProgressChanged(PlanetProgressChangedEvent _) => RefreshContent(Time.deltaTime);
        private void OnPlanetChanged(PlanetChangedEvent _) => RefreshImmediate();

        private void Update()
        {
            RefreshContent(Time.deltaTime);
        }

        private void RefreshImmediate()
        {
            if (PlanetManager.Instance != null)
            {
                displayedRatio = PlanetManager.Instance.GetCompletionRatio(PlanetManager.Instance.ActivePlanetId);
            }
            RefreshContent(1f);
        }

        private void RefreshContent(float dt)
        {
            var pm = PlanetManager.Instance;
            if (pm == null || pm.ActivePlanet == null) return;

            pm.GetActivePlanetCompletionBreakdown(
                out int unlockedMines,
                out int totalMines,
                out int automatedMines,
                out double silverMined,
                out double silverTarget,
                out _,
                out _,
                out float targetRatio);

            displayedRatio = Mathf.Lerp(displayedRatio, targetRatio, 1f - Mathf.Exp(-8f * Mathf.Max(0.01f, dt)));
            if (Mathf.Abs(displayedRatio - targetRatio) < 0.002f) displayedRatio = targetRatio;

            bool complete = targetRatio >= 0.999f;
            int pct = complete ? 100 : Mathf.FloorToInt(targetRatio * 100f);

            if (cachedLaunchpad == null)
            {
                cachedLaunchpad = FindAnyObjectByType<LaunchpadStation>();
            }
            bool rocketUnlocked = cachedLaunchpad != null && cachedLaunchpad.IsWarpRocketUnlocked;

            if (titleText != null)
            {
                titleText.text = complete
                    ? $"HARİTA TAMAMLANDI · {pm.ActivePlanet.displayName.ToUpperInvariant()}"
                    : $"HARİTA BİTİRME · {pm.ActivePlanet.displayName.ToUpperInvariant()}";
                titleText.color = complete ? FillComplete : new Color(0.84f, 0.95f, 1.00f, 1f);
            }

            if (percentText != null)
            {
                percentText.text = $"%{pct}";
                percentText.color = complete ? FillComplete : (pct >= 50 ? FillMid : FillEarly);
            }

            if (detailText != null)
            {
                if (complete)
                {
                    detailText.text = rocketUnlocked
                        ? "GEÇİŞ ROKETİ AÇIK! Rokete gidip sonraki gezegene uç!"
                        : $"GEÇİŞ ROKETİNE GİT! ({LaunchpadStation.DefaultWarpRocketUnlockCost / 1000d:0.0}K Krediyle aç ve sonraki gezegene uç!)";
                    detailText.color = new Color(0.55f, 1.00f, 0.76f, 1f);
                }
                else
                {
                    detailText.text = $"Maden: {unlockedMines}/{totalMines}  ·  Otomasyon: {automatedMines}/{totalMines}  ·  Gümüş: {System.Math.Min(silverMined, silverTarget):0}/{silverTarget:0}";
                    detailText.color = new Color(0.76f, 0.88f, 0.96f, 0.95f);
                }
            }

            if (fillRect != null)
            {
                fillRect.anchorMax = new Vector2(Mathf.Clamp01(displayedRatio), 1f);
            }

            if (fillImage != null)
            {
                fillImage.color = complete ? FillComplete : Color.Lerp(FillEarly, FillMid, Mathf.Clamp01(displayedRatio * 1.1f));
            }

            if (borderImage != null)
            {
                borderImage.color = complete ? BorderComplete : BorderIdle;
            }
        }
    }
}
