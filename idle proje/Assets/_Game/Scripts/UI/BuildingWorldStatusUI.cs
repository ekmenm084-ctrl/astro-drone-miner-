using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Drones;
using AstroCore.Economy;
using AstroCore.Planets;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstroCore.UI
{
    /// <summary>
    /// Binaların üzerinde kameraya dönük (Billboard) olarak duran 3D Dünya Üstü (World-Space)
    /// seviye, doluluk çubuğu ve durum ("DEPO DOLU!", "⚡ 2X HIZ!", "🚀 HAZIR!") göstergesi.
    /// </summary>
    public sealed class BuildingWorldStatusUI : MonoBehaviour
    {
        [SerializeField] private Canvas worldCanvas;
        [SerializeField] private TMP_Text headerText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private RectTransform fillBarRect;
        [SerializeField] private Image fillBarImage;

        [Header("Bağlı İstasyon ( Otomatik Algılanır )")]
        [SerializeField] private MiningStation miningStation;
        [SerializeField] private RefineryStation refineryStation;
        [SerializeField] private LaunchpadStation launchpadStation;
        [SerializeField] private DroneHub droneHub;
        [SerializeField] private DroneStorageDepot droneDepot;
        [SerializeField] private ColonyBaseController colonyBase;
        [SerializeField] private string customDisplayTitle;

        private Camera mainCam;

        private void Awake()
        {
            ResolveTargetComponents();
        }

        public void WireReferences(
            Canvas canvas,
            TMP_Text header,
            TMP_Text status,
            RectTransform fillRect,
            Image fillImg,
            string titleOverride = "")
        {
            worldCanvas = canvas;
            headerText = header;
            statusText = status;
            fillBarRect = fillRect;
            fillBarImage = fillImg;
            customDisplayTitle = titleOverride;
            ResolveTargetComponents();
        }

        private void LateUpdate()
        {
            bool visible = UIManager.Instance == null
                || UIManager.Instance.CurrentScreen == UIScreenType.GameplayHUD
                || UIManager.Instance.CurrentScreen == UIScreenType.Pause;

            // Oyuncu ana üssün içine girdiğinde üst çatı etiketi gizlenir ki Resim 3 kesit görüntüsü tertemiz kalsın
            if (visible && colonyBase != null && colonyBase.IsHeroInsideBase)
            {
                visible = false;
            }

            if (mainCam == null) mainCam = Camera.main;

            // Kürenin arka yarımküresinde (kameradan öteye bakan yüzeyde) kalan bina etiketlerini gizle
            if (visible && mainCam != null)
            {
                Vector3 stationUp = transform.parent != null
                    ? SphericalPlanetMath.GetSurfaceNormal(transform.parent.position)
                    : SphericalPlanetMath.GetSurfaceNormal(transform.position);

                if (Vector3.Dot(stationUp, mainCam.transform.forward) > 0.12f)
                {
                    visible = false;
                }
                else if (!mainCam.orthographic && Vector3.Distance(mainCam.transform.position, transform.position) > 195f)
                {
                    visible = false;
                }
            }

            if (worldCanvas != null && worldCanvas.enabled != visible)
            {
                worldCanvas.enabled = visible;
            }
            if (!visible) return;

            if (mainCam != null)
            {
                transform.rotation = mainCam.transform.rotation;
                float targetScale = mainCam.orthographic ? 0.0112f : 0.0074f;
                transform.localScale = Vector3.one * targetScale;
            }

            RefreshContent();
        }

        private void RefreshContent()
        {
            float fill = 0f;
            Color barCol = new Color(0.18f, 0.88f, 1.00f, 1f);

            if (miningStation != null)
            {
                string title = !string.IsNullOrEmpty(customDisplayTitle)
                    ? customDisplayTitle
                    : (miningStation.Resource != null ? miningStation.Resource.displayName : "Maden Kuyusu");

                if (!miningStation.IsUnlocked)
                {
                    if (headerText != null) headerText.text = $"[KİLİTLİ] {title}";
                    fill = 0f;
                    barCol = miningStation.CanUnlockWithCredits()
                        ? new Color(0.28f, 0.96f, 0.62f, 1f)
                        : new Color(0.95f, 0.42f, 0.24f, 1f);
                    if (statusText != null)
                    {
                        if (!miningStation.IsPrerequisiteMet)
                        {
                            statusText.text = miningStation.GetPrerequisiteMissingMessage();
                        }
                        else
                        {
                            statusText.text = $"Açmak için: {miningStation.UnlockCost.ToShortString()} Kredi";
                        }
                    }
                }
                else if (!miningStation.HasAutomatedRig)
                {
                    if (headerText != null) headerText.text = $"{title} · Ham Damar";
                    fill = miningStation.VeinIntegrityRatio;
                    barCol = miningStation.IsVeinDepleted
                        ? new Color(0.88f, 0.42f, 0.24f, 1f)
                        : (miningStation.IsVeinRegenerating ? new Color(0.32f, 0.90f, 1.00f, 1f) : new Color(1.00f, 0.70f, 0.24f, 1f));
                    if (statusText != null)
                    {
                        int pct = Mathf.RoundToInt(fill * 100f);
                        statusText.text = miningStation.IsVeinDepleted
                            ? $"Rezerv Yenileniyor %{pct} ↑ · Yeni Maden Aç!"
                            : (miningStation.IsVeinRegenerating
                                ? $"Damar %{pct} ↑ · Kazıcı: {miningStation.RigBuildCost.ToShortString()} Cr"
                                : $"Damar %{pct} · Kazıcı: {miningStation.RigBuildCost.ToShortString()} Cr");
                    }
                }
                else
                {
                    if (headerText != null) headerText.text = $"{title} · Lv.{miningStation.Level}";
                    fill = miningStation.FillRatio;

                    if (miningStation.IsOvercharged)
                    {
                        barCol = new Color(0.25f, 1.00f, 0.58f, 1f);
                        if (statusText != null) statusText.text = $">> 2X HIZ ({miningStation.OverchargeRemainingSeconds:0}s) · Sol Tık: Al ({miningStation.StoredOre.ToShortString()})";
                    }
                    else if (miningStation.IsStorageFull)
                    {
                        barCol = new Color(1.00f, 0.42f, 0.28f, 1f);
                        if (statusText != null) statusText.text = $"DEPO DOLU ({miningStation.StoredOre.ToShortString()}) · Sol Tıkla Hepsini Al!";
                    }
                    else if (miningStation.StoredOre.ToDouble() >= 1d)
                    {
                        barCol = new Color(0.26f, 0.96f, 0.64f, 1f);
                        if (statusText != null) statusText.text = $"Depo: {miningStation.StoredOre.ToShortString()}/{miningStation.MaxCapacity.ToShortString()} · Sol Tıkla Al!";
                    }
                    else
                    {
                        if (statusText != null) statusText.text = $"{miningStation.StoredOre.ToShortString()} / {miningStation.MaxCapacity.ToShortString()} ({miningStation.ProductionPerSecond:0.0}/sn)";
                    }
                }
            }
            else if (droneDepot != null)
            {
                if (headerText != null) headerText.text = $"Drone Maden Deposu · {droneDepot.ActiveDroneCount}/{DroneStorageDepot.MaxMiningDrones}";
                if (!droneDepot.IsDroneTechUnlocked())
                {
                    droneDepot.GetProgressionCounts(out int unl, out int aut);
                    fill = Mathf.Clamp01(((float)unl / DroneStorageDepot.RequiredUnlockedMines + (float)aut / DroneStorageDepot.RequiredAutomatedMines) * 0.5f);
                    barCol = new Color(0.96f, 0.56f, 0.22f, 1f);
                    if (statusText != null) statusText.text = $"İleri Aşama · Maden {unl}/3 · Kazıcı {aut}/2";
                }
                else
                {
                    fill = droneDepot.FillRatio;
                    barCol = droneDepot.TotalStoredOre >= 1d
                        ? new Color(0.26f, 0.98f, 0.66f, 1f)
                        : new Color(0.26f, 0.86f, 1.00f, 1f);
                    if (statusText != null)
                    {
                        statusText.text = droneDepot.TotalStoredOre >= 1d
                            ? $"Depo: {droneDepot.TotalStoredOre:0}/{droneDepot.MaxStorageCapacity:0} · Sol Tıkla Çek!"
                            : (droneDepot.ActiveDroneCount > 0
                                ? $"Dronelar Kazıyor · Depo: 0/{droneDepot.MaxStorageCapacity:0}"
                                : $"Drone Al: {droneDepot.NextDroneCost.ToShortString()} Cr ([F] / Tıkla)");
                    }
                }
            }
            else if (refineryStation != null)
            {
                if (headerText != null) headerText.text = $"Plazma Rafineri · Lv.{refineryStation.Level}";
                fill = refineryStation.BufferFillRatio;
                barCol = refineryStation.IsOvercharged
                    ? new Color(0.25f, 1.00f, 0.58f, 1f)
                    : new Color(1.00f, 0.62f, 0.20f, 1f);

                if (statusText != null)
                {
                    statusText.text = refineryStation.IsOvercharged
                        ? $">> 2X İŞLEME ({refineryStation.OverchargeRemainingSeconds:0}s)"
                        : $"İşleme: {refineryStation.ProcessRatePerSecond:0.0}/sn · Stok: {refineryStation.ProcessedValueBuffer.ToShortString()}";
                }
            }
            else if (launchpadStation != null)
            {
                float pRatio = PlanetManager.Instance != null ? PlanetManager.Instance.GetCompletionRatio(PlanetManager.Instance.ActivePlanetId) : 0f;
                int pPct = pRatio >= 0.999f ? 100 : Mathf.FloorToInt(pRatio * 100f);
                fill = pRatio;

                if (launchpadStation.CurrentState == LaunchpadStation.RocketState.Launching)
                {
                    if (headerText != null) headerText.text = "Geçiş Roketi · KALKIŞ!";
                    fill = 1f;
                    barCol = new Color(1.00f, 0.80f, 0.22f, 1f);
                    if (statusText != null) statusText.text = "▲ SONRAKİ GEZEGENE UÇULUYOR!";
                }
                else if (!launchpadStation.IsPlanetCompleteForRocket)
                {
                    if (headerText != null) headerText.text = $"Geçiş Roketi · Kilitli (%{pPct})";
                    barCol = new Color(0.96f, 0.56f, 0.22f, 1f);
                    if (statusText != null) statusText.text = $"Haritayı %100 bitir ({pPct}%) · Açılış: {launchpadStation.WarpRocketUnlockCost.ToShortString()} Cr";
                }
                else if (!launchpadStation.IsWarpRocketUnlocked)
                {
                    if (headerText != null) headerText.text = "Geçiş Roketi · %100 HAZIR!";
                    fill = 1f;
                    barCol = launchpadStation.CanUnlockWarpRocket()
                        ? new Color(0.24f, 1.00f, 0.60f, 1f)
                        : new Color(1.00f, 0.78f, 0.22f, 1f);
                    if (statusText != null) statusText.text = $"Açmak için: {launchpadStation.WarpRocketUnlockCost.ToShortString()} Kredi ([F] / Tıkla)";
                }
                else
                {
                    if (headerText != null) headerText.text = "Geçiş Roketi · UÇUŞA HAZIR!";
                    fill = 1f;
                    barCol = new Color(0.22f, 0.98f, 0.56f, 1f);
                    if (statusText != null) statusText.text = ">> Sonraki Gezegene Uç! ([F] / Sol Tık)";
                }
            }
            else if (colonyBase != null)
            {
                if (headerText != null) headerText.text = $"Ana Üs & Silolar · Lv.{colonyBase.SiloStorageLevel}";
                fill = colonyBase.SiloFillRatio;
                barCol = new Color(0.24f, 0.96f, 0.88f, 1f);
                if (statusText != null)
                {
                    statusText.text = colonyBase.CarriedPlayerOre >= 0.5d
                        ? $"Silo: {colonyBase.StoredBaseOre:0}/{colonyBase.MaxBaseSiloOre:0} · Çanta: {colonyBase.CarriedPlayerOre:0}"
                        : $"4 Cam Silo Deposu: {colonyBase.StoredBaseOre:0} / {colonyBase.MaxBaseSiloOre:0}";
                }
            }
            else if (droneHub != null)
            {
                int droneLvl = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetLevel(UpgradeCategory.DroneHangar) : 1;
                int targetDrones = UpgradeManager.Instance != null ? UpgradeManager.Instance.ActiveDroneTargetCount : 2;
                if (headerText != null) headerText.text = $"Komuta & Hangar · Lv.{droneLvl}";
                fill = Mathf.Clamp01(targetDrones / 6f);
                barCol = new Color(0.28f, 0.92f, 1.00f, 1f);
                if (statusText != null) statusText.text = $"Aktif Filo: {targetDrones} Otonom Drone";
            }

            if (fillBarRect != null)
            {
                fillBarRect.anchorMax = new Vector2(Mathf.Clamp01(fill), 1f);
            }
            if (fillBarImage != null)
            {
                fillBarImage.color = barCol;
            }
        }

        private void ResolveTargetComponents()
        {
            Transform p = transform.parent != null ? transform.parent : transform;
            if (miningStation == null) miningStation = p.GetComponent<MiningStation>();
            if (refineryStation == null) refineryStation = p.GetComponent<RefineryStation>();
            if (launchpadStation == null) launchpadStation = p.GetComponent<LaunchpadStation>();
            if (droneHub == null) droneHub = p.GetComponent<DroneHub>();
            if (droneDepot == null) droneDepot = p.GetComponent<DroneStorageDepot>();
            if (colonyBase == null) colonyBase = p.GetComponent<ColonyBaseController>();
        }
    }
}
