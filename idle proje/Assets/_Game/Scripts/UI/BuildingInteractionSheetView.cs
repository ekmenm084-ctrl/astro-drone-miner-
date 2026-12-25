using AstroCore.Buildings;
using AstroCore.CameraInput;
using AstroCore.Characters;
using AstroCore.Core;
using AstroCore.Data;
using AstroCore.Drones;
using AstroCore.Economy;
using AstroCore.Planets;
using AstroCore.SaveSystem;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AstroCore.UI
{
    /// <summary>
    /// Karakter bir binaya yaklaştığında veya oyuncu binaya dokunduğunda açılan
    /// modern Bina Detay, x1/x10/MAX Yükseltme, Lv.10/25/50 Çarpan Eşiği ve 2x Hızlandırma / Kalkış çekmecesi.
    /// </summary>
    public sealed class BuildingInteractionSheetView : MonoBehaviour
    {
        public static BuildingInteractionSheetView Instance { get; private set; }

        [Header("Kart Görsel Referansları")]
        [SerializeField] private GameObject cardRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private TMP_Text milestoneLabel;
        [SerializeField] private RectTransform milestoneFillRect;
        [SerializeField] private Button closeButton;

        [Header("x1 / x10 / MAX Seçici Butonları")]
        [SerializeField] private Button buy1Button;
        [SerializeField] private Image buy1Bg;
        [SerializeField] private Button buy10Button;
        [SerializeField] private Image buy10Bg;
        [SerializeField] private Button buyMaxButton;
        [SerializeField] private Image buyMaxBg;

        [Header("Ana Yükseltme ve İkincil Aksiyon Butonları")]
        [SerializeField] private Button primaryUpgradeButton;
        [SerializeField] private TMP_Text primaryUpgradeLabel;
        [SerializeField] private Button secondaryActionButton;
        [SerializeField] private TMP_Text secondaryActionLabel;

        private Transform heroTransform;
        private MiningStation[] allMines;
        private RefineryStation refinery;
        private LaunchpadStation launchpad;
        private DroneHub droneHub;
        private DroneStorageDepot droneDepot;
        private ColonyBaseController colonyBase;
        private IsometricCameraRig cameraRig;

        private Component activeTarget;
        private bool openedByManualClick;
        private Component dismissedProximityTarget;
        private int buyMode = 1; // 1 = x1, 10 = x10, 0 = MAX
        private Vector2 pointerDownPos;
        private bool pointerStartedOutsideUi;

        private const float StructureScale = 5f;

        private static readonly Color ModeActiveCol = new Color(0.18f, 0.78f, 0.98f, 0.96f);
        private static readonly Color ModeIdleCol = new Color(0.10f, 0.20f, 0.34f, 0.90f);

        public Component ActiveTarget => activeTarget;
        public bool IsCardVisible => cardRoot != null && cardRoot.activeSelf;

        private void Awake()
        {
            Instance = this;
            if (closeButton != null) closeButton.onClick.AddListener(CloseManual);
            if (buy1Button != null) buy1Button.onClick.AddListener(() => SetBuyMode(1));
            if (buy10Button != null) buy10Button.onClick.AddListener(() => SetBuyMode(10));
            if (buyMaxButton != null) buyMaxButton.onClick.AddListener(() => SetBuyMode(0));

            if (primaryUpgradeButton != null) primaryUpgradeButton.onClick.AddListener(OnPrimaryClicked);
            if (secondaryActionButton != null) secondaryActionButton.onClick.AddListener(OnSecondaryClicked);

            RefreshBuyModeButtons();
            if (cardRoot != null) cardRoot.SetActive(false);
        }

        private void OnEnable()
        {
            Instance = this;
            CacheSceneBuildings();
            EventBus.Subscribe<CurrencyChangedEvent>(OnCurrencyChanged);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<CurrencyChangedEvent>(OnCurrencyChanged);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void WireReferences(
            GameObject root,
            TMP_Text title,
            TMP_Text stats,
            TMP_Text mileLbl,
            RectTransform mileFill,
            Button closeBtn,
            Button b1, Image b1Img,
            Button b10, Image b10Img,
            Button bMax, Image bMaxImg,
            Button primaryBtn, TMP_Text primaryLbl,
            Button secondaryBtn, TMP_Text secondaryLbl)
        {
            cardRoot = root;
            titleText = title;
            statsText = stats;
            milestoneLabel = mileLbl;
            milestoneFillRect = mileFill;
            closeButton = closeBtn;
            buy1Button = b1; buy1Bg = b1Img;
            buy10Button = b10; buy10Bg = b10Img;
            buyMaxButton = bMax; buyMaxBg = bMaxImg;
            primaryUpgradeButton = primaryBtn; primaryUpgradeLabel = primaryLbl;
            secondaryActionButton = secondaryBtn; secondaryActionLabel = secondaryLbl;
        }

        private void Update()
        {
            if (UIManager.Instance != null && UIManager.Instance.CurrentScreen != UIScreenType.GameplayHUD)
            {
                if (cardRoot != null && cardRoot.activeSelf) cardRoot.SetActive(false);
                return;
            }

            EnsureHeroAndBuildings();
            HandleWorldTapSelection();
            HandleProximitySelection();

            if (activeTarget != null && cardRoot != null && cardRoot.activeSelf)
            {
                RefreshCardUI();
            }
        }

        public void InspectBuilding(Component building, bool manualClick = true)
        {
            if (building == null) return;
            activeTarget = building;
            openedByManualClick = manualClick;
            if (cardRoot != null && !cardRoot.activeSelf)
            {
                cardRoot.SetActive(true);
            }
            RefreshBuyModeButtons();
            RefreshCardUI();
        }

        private void CloseManual()
        {
            if (activeTarget != null && !openedByManualClick)
            {
                dismissedProximityTarget = activeTarget;
            }
            activeTarget = null;
            openedByManualClick = false;
            if (cardRoot != null) cardRoot.SetActive(false);
        }

        private void SetBuyMode(int mode)
        {
            buyMode = mode;
            RefreshBuyModeButtons();
            RefreshCardUI();
        }

        private void RefreshBuyModeButtons()
        {
            if (buy1Bg != null) buy1Bg.color = buyMode == 1 ? ModeActiveCol : ModeIdleCol;
            if (buy10Bg != null) buy10Bg.color = buyMode == 10 ? ModeActiveCol : ModeIdleCol;
            if (buyMaxBg != null) buyMaxBg.color = buyMode == 0 ? ModeActiveCol : ModeIdleCol;
        }

        private void HandleWorldTapSelection()
        {
            // 1. Şahıs (FPS) modunda sol tık kazma vurma aksiyonu içindir; tıklamayla kartı zorla açma
            if (cameraRig != null && cameraRig.IsFirstPerson) return;

            Pointer ptr = Pointer.current;
            if (ptr == null) return;

            if (ptr.press.wasPressedThisFrame)
            {
                pointerStartedOutsideUi = EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject();
                pointerDownPos = ptr.position.ReadValue();
            }
            else if (ptr.press.wasReleasedThisFrame && pointerStartedOutsideUi)
            {
                Vector2 upPos = ptr.position.ReadValue();
                // Yalnızca kısa tıklamalarda (ekran sürükleme değilken) bina seç
                if ((upPos - pointerDownPos).sqrMagnitude <= 400f && Camera.main != null)
                {
                    Ray ray = Camera.main.ScreenPointToRay(upPos);
                    if (Physics.Raycast(ray, out RaycastHit hit, 1500f))
                    {
                        Component station = FindStationOnHit(hit.transform);
                        if (station != null)
                        {
                            dismissedProximityTarget = null;
                            InspectBuilding(station, manualClick: true);
                        }
                    }
                }
                pointerStartedOutsideUi = false;
            }
        }

        private void HandleProximitySelection()
        {
            if (heroTransform == null) return;

            // 1. Şahıs (FPS) modunda ekranı temiz tut: maden/bina kartı otomatik açılıp imleci bozmasın;
            // oyuncu madene bakıp [F] tuşuna bastığında kart açılır (ve imleç otomatik serbest kalır)!
            bool inFirstPerson = cameraRig != null && cameraRig.IsFirstPerson;
            if (inFirstPerson)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.fKey.wasPressedThisFrame)
                {
                    if (IsCardVisible)
                    {
                        CloseManual();
                    }
                    else
                    {
                        Component target = null;
                        if (FirstPersonCrosshairUI.Instance != null)
                        {
                            if (FirstPersonCrosshairUI.Instance.AimedLaunchpad != null) target = FirstPersonCrosshairUI.Instance.AimedLaunchpad;
                            else if (FirstPersonCrosshairUI.Instance.AimedDroneDepot != null) target = FirstPersonCrosshairUI.Instance.AimedDroneDepot;
                            else if (FirstPersonCrosshairUI.Instance.AimedMine != null) target = FirstPersonCrosshairUI.Instance.AimedMine;
                        }
                        if (target == null)
                        {
                            target = FindNearestBuildingInProximity(heroTransform.position, out _);
                        }
                        if (target != null)
                        {
                            InspectBuilding(target, manualClick: true);
                        }
                    }
                }
                return;
            }

            Component nearest = FindNearestBuildingInProximity(heroTransform.position, out float nearestDist);

            if (dismissedProximityTarget != null && nearest != dismissedProximityTarget)
            {
                dismissedProximityTarget = null;
            }

            if (nearest != null && nearest != dismissedProximityTarget)
            {
                if (activeTarget == null || !openedByManualClick)
                {
                    if (activeTarget != nearest)
                    {
                        InspectBuilding(nearest, manualClick: false);
                    }
                }
            }
            else if (activeTarget != null && !openedByManualClick)
            {
                // Yakınlıkla açılan kart, karakter binadan uzaklaşınca otomatik kapanır
                float exitDist = GetProximityRadius(activeTarget) + 0.65f * StructureScale;
                Vector3 refPos = activeTarget is ColonyBaseController cb ? cb.ConsoleWorldPosition : activeTarget.transform.position;
                float curDist = PlanarDistance(heroTransform.position, refPos);
                if (curDist > exitDist || (activeTarget is ColonyBaseController cbOut && !cbOut.IsHeroInsideBase))
                {
                    activeTarget = null;
                    if (cardRoot != null) cardRoot.SetActive(false);
                }
            }
        }

        private Component FindNearestBuildingInProximity(Vector3 heroPos, out float bestDist)
        {
            Component best = null;
            bestDist = float.MaxValue;

            if (allMines != null)
            {
                for (int i = 0; i < allMines.Length; i++)
                {
                    if (allMines[i] == null) continue;
                    float d = PlanarDistance(heroPos, allMines[i].transform.position);
                    if (d <= 3.45f * StructureScale && d < bestDist) { bestDist = d; best = allMines[i]; }
                }
            }

            if (colonyBase != null)
            {
                // Ana Üs konsolu yalnızca üssün içindeyken hologram konsola yaklaşıldığında açılır
                if (colonyBase.IsHeroInsideBase)
                {
                    float dCons = PlanarDistance(heroPos, colonyBase.ConsoleWorldPosition);
                    if (dCons <= 1.85f * StructureScale && dCons < bestDist) { bestDist = dCons; best = colonyBase; }
                }
            }
            else
            {
                if (refinery != null)
                {
                    float d = PlanarDistance(heroPos, refinery.transform.position);
                    if (d <= 3.65f * StructureScale && d < bestDist) { bestDist = d; best = refinery; }
                }

                if (droneHub != null)
                {
                    float d = PlanarDistance(heroPos, droneHub.transform.position);
                    if (d <= 2.15f * StructureScale && d < bestDist) { bestDist = d; best = droneHub; }
                }
            }

            if (droneDepot != null)
            {
                float d = PlanarDistance(heroPos, droneDepot.transform.position);
                if (d <= 3.55f * StructureScale && d < bestDist) { bestDist = d; best = droneDepot; }
            }

            if (launchpad != null)
            {
                float d = PlanarDistance(heroPos, launchpad.transform.position);
                if (d <= 3.65f * StructureScale && d < bestDist) { bestDist = d; best = launchpad; }
            }

            return best;
        }

        private float GetProximityRadius(Component c)
        {
            if (c is ColonyBaseController) return 1.85f * StructureScale;
            if (c is DroneHub) return 2.15f * StructureScale;
            if (c is DroneStorageDepot) return 3.55f * StructureScale;
            if (c is MiningStation) return 3.45f * StructureScale;
            return 3.65f * StructureScale;
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            return Vector3.Distance(a, b);
        }

        private static Component FindStationOnHit(Transform t)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (cur.name == "FrontEnergyAirlockPortal" || cur.name == "DoorEntryPadTrigger" || cur.name == "InteriorExitPadTrigger")
                {
                    return null; // Kapı ve giriş/çıkış platformu tıklamaları ColonyBaseController kapı geçişini tetikler
                }
                if (cur.TryGetComponent<ColonyBaseController>(out var cb))
                {
                    return cb.IsHeroInsideBase ? cb : null;
                }
                if (cur.TryGetComponent<MiningStation>(out var m)) return m;
                if (cur.TryGetComponent<DroneStorageDepot>(out var dDepot)) return dDepot;
                if (cur.TryGetComponent<RefineryStation>(out var r)) return r;
                if (cur.TryGetComponent<LaunchpadStation>(out var l)) return l;
                if (cur.TryGetComponent<DroneHub>(out var h)) return h;
                cur = cur.parent;
            }
            return null;
        }

        private void SetBuyModeButtonsVisible(bool visible)
        {
            if (buy1Button != null && buy1Button.gameObject.activeSelf != visible) buy1Button.gameObject.SetActive(visible);
            if (buy10Button != null && buy10Button.gameObject.activeSelf != visible) buy10Button.gameObject.SetActive(visible);
            if (buyMaxButton != null && buyMaxButton.gameObject.activeSelf != visible) buyMaxButton.gameObject.SetActive(visible);
        }

        private void RefreshCardUI()
        {
            if (activeTarget == null) return;

            bool showBuyModes = !(activeTarget is MiningStation rawMine && !rawMine.HasAutomatedRig)
                                && !(activeTarget is DroneHub)
                                && !(activeTarget is LaunchpadStation);
            SetBuyModeButtonsVisible(showBuyModes);

            if (activeTarget is ColonyBaseController baseCtrl)
            {
                if (titleText != null) titleText.text = $"ANA ÜS & 4 CAM SİLO DEPOSU  ·  LV.{baseCtrl.SiloStorageLevel}";
                if (statsText != null) statsText.text = $"Silo Deposu: <color=#58F5FF>{baseCtrl.StoredBaseOre:0} / {baseCtrl.MaxBaseSiloOre:0}</color>   |   Çantadaki Cevher: <color=#FFE066>{baseCtrl.CarriedPlayerOre:0} / {baseCtrl.MaxPlayerCarryOre:0}</color>";

                UpdateMilestoneBar(baseCtrl.SiloStorageLevel);
                var q = baseCtrl.GetSiloUpgradeQuote(buyMode);
                SetPrimaryButton($"▲ SİLO KAPASİTE (+{q.count})\n{q.cost.ToShortString()} Kredi", q.canAfford);

                if (baseCtrl.CarriedPlayerOre >= 1d)
                {
                    SetSecondaryButton($">> ÇANTAYI SİLOYA BOŞALT\n(+{baseCtrl.CarriedPlayerOre:0} Cevher)", true);
                }
                else if (baseCtrl.StoredBaseOre >= 1d)
                {
                    SetSecondaryButton($">> SİLOYU SAT & BAKİYEYE EKLE\n(+{baseCtrl.EstimatedSiloSellCredits:0} Kredi)", true);
                }
                else
                {
                    SetSecondaryButton(">> DRONE HANGARINI\nDETAYLI AÇ", true);
                }
            }
            else if (activeTarget is MiningStation mine)
            {
                string resName = mine.Resource != null ? mine.Resource.displayName : "Kristal Madeni";
                if (!mine.IsUnlocked)
                {
                    if (titleText != null) titleText.text = $"{resName.ToUpperInvariant()} - KİLİTLİ DAMAR";
                    if (!mine.IsPrerequisiteMet)
                    {
                        string prevName = mine.PrerequisiteMine != null && mine.PrerequisiteMine.Resource != null
                            ? mine.PrerequisiteMine.Resource.displayName
                            : "Önceki Damar";
                        if (statsText != null) statsText.text = $"Durum: <color=#FF6B57>Kilitli</color>  |  Gereksinim: <color=#FFB84D>Önce {prevName} Açılmalı</color>";
                        if (milestoneLabel != null) milestoneLabel.text = $"Önce {prevName} yatağını açıp işlemen gerekiyor.";
                    }
                    else
                    {
                        if (statsText != null) statsText.text = $"Durum: <color=#FF6B57>Kilitli (Kazılamaz)</color>  |  Açma Maliyeti: <color=#FFE066>{mine.UnlockCost.ToShortString()} Kredi</color>";
                        if (milestoneLabel != null) milestoneLabel.text = "Bu maden yatağını kazabilmek için açık olan madenden kazandığın krediyi ödeyerek kilidi aç.";
                    }
                    if (milestoneFillRect != null) milestoneFillRect.anchorMax = new Vector2(0f, 1f);

                    SetPrimaryButton($"MADEN YATAĞINI AÇ\n{mine.UnlockCost.ToShortString()} Kredi", mine.CanUnlockWithCredits());
                    SetSecondaryButton(">> KAPAT", true);
                }
                else if (!mine.HasAutomatedRig)
                {
                    int pct = Mathf.RoundToInt(mine.VeinIntegrityRatio * 100f);
                    if (titleText != null) titleText.text = $"{resName.ToUpperInvariant()} - HAM DAMAR";
                    if (statsText != null) statsText.text = mine.IsVeinDepleted
                        ? $"Durum: <color=#FF6B57>Damar Tükendi ({mine.VeinRegenRemainingSeconds:0}s)</color>  |  Otomasyon: <color=#8A99AA>Kurulmadı</color>"
                        : $"Damar Rezervi: <color=#58F5FF>%{pct}</color>  |  Otomasyon: <color=#8A99AA>Kurulmadı</color>";

                    if (milestoneLabel != null) milestoneLabel.text = "Otomatik Kazıcı kurulduğunda bu maden kendi kendine üretim yapmaya başlar.";
                    if (milestoneFillRect != null) milestoneFillRect.anchorMax = new Vector2(mine.VeinIntegrityRatio, 1f);

                    SetPrimaryButton($"+ OTOMATİK KAZICI KUR\n{mine.RigBuildCost.ToShortString()} Kredi", mine.CanAffordAutomatedRig());
                    bool inFps = cameraRig != null && cameraRig.IsFirstPerson;
                    SetSecondaryButton(inFps ? ">> KAZMAYA DEVAM\n(Sol Tık ile Vur)" : ">> 1. ŞAHIS KAZI\n(Crosshair Modu)", true);
                }
                else
                {
                    if (titleText != null) titleText.text = $"{resName.ToUpperInvariant()} - LV.{mine.Level}";
                    if (statsText != null) statsText.text = $"Otomatik Kazım: <color=#58F5FF>{mine.ProductionPerSecond:0.0}/sn</color>  |  Depo: <color=#D9A754>{mine.StoredOre.ToShortString()} / {mine.MaxCapacity.ToShortString()}</color>";

                    UpdateMilestoneBar(mine.Level);
                    var q = mine.GetUpgradeQuote(buyMode);
                    SetPrimaryButton($"▲ YÜKSELT (+{q.count})\n{q.cost.ToShortString()} Kredi", q.canAfford);
                    SetSecondaryButton(
                        mine.IsOvercharged ? $">> 2X AKTİF ({mine.OverchargeRemainingSeconds:0}s)" : ">> 2X HIZLANDIR\n(10 Saniye)",
                        true);
                }
            }
            else if (activeTarget is DroneStorageDepot depot)
            {
                SetBuyModeButtonsVisible(false);
                if (titleText != null) titleText.text = $"DRONE MADEN DEPOSU  ·  {depot.ActiveDroneCount} / {DroneStorageDepot.MaxMiningDrones} DRONE";
                if (!depot.IsDroneTechUnlocked())
                {
                    depot.GetProgressionCounts(out int unl, out int aut);
                    if (statsText != null) statsText.text = $"Durum: <color=#FFB84D>İleri Aşama Kilitli</color>  |  Gereksinim: <color=#FFE066>Maden {unl}/{DroneStorageDepot.RequiredUnlockedMines} · Kazıcı {aut}/{DroneStorageDepot.RequiredAutomatedMines}</color>";
                    if (milestoneLabel != null) milestoneLabel.text = "Kazıcı dronelar ileri aşamada açılır: önce 3 maden yatağı aç ve 2 otomatik kazıcı kur.";
                    float prog = Mathf.Clamp01(((float)unl / DroneStorageDepot.RequiredUnlockedMines + (float)aut / DroneStorageDepot.RequiredAutomatedMines) * 0.5f);
                    if (milestoneFillRect != null) milestoneFillRect.anchorMax = new Vector2(prog, 1f);
                }
                else
                {
                    if (statsText != null) statsText.text = $"Depo: <color=#58F5FF>{depot.TotalStoredOre:0} / {depot.MaxStorageCapacity:0}</color>  |  Demir:{depot.StoredIronOre:0} · Kükürt:{depot.StoredSulfurOre:0} · Gümüş:{depot.StoredSilverOre:0}";
                    if (milestoneLabel != null) milestoneLabel.text = "Kazıcı dronelar açık madenleri kazıp bu depoya biriktirir; tek tıkla çantana çekip üste sat!";
                    if (milestoneFillRect != null) milestoneFillRect.anchorMax = new Vector2(depot.FillRatio, 1f);
                }

                if (depot.ActiveDroneCount >= DroneStorageDepot.MaxMiningDrones)
                {
                    SetPrimaryButton($"MAKSİMUM DRONE ({DroneStorageDepot.MaxMiningDrones}/{DroneStorageDepot.MaxMiningDrones})", false);
                }
                else
                {
                    SetPrimaryButton($"+ KAZICI DRONE AL\n{depot.NextDroneCost.ToShortString()} Kredi", depot.CanBuyMiningDrone());
                }

                if (depot.TotalStoredOre >= 1d)
                {
                    SetSecondaryButton($">> DEPOYU ÇANTAYA ÇEK\n(+{depot.TotalStoredOre:0} Cevher)", true);
                }
                else
                {
                    SetSecondaryButton(">> KAPAT", true);
                }
            }
            else if (activeTarget is RefineryStation refSt)
            {
                if (titleText != null) titleText.text = $"PLAZMA RAFİNERİSİ  ·  LV.{refSt.Level}";
                if (statsText != null) statsText.text = $"İşleme Hızı: <color=#FFB84D>{refSt.ProcessRatePerSecond:0.0}/sn</color>   |   İşlenmiş Değer: <color=#64FF9B>{refSt.ProcessedValueBuffer.ToShortString()}</color>";

                UpdateMilestoneBar(refSt.Level);
                var q = refSt.GetUpgradeQuote(buyMode);
                SetPrimaryButton($"▲ YÜKSELT (+{q.count})\n{q.cost.ToShortString()} Kredi", q.canAfford);
                SetSecondaryButton(
                    refSt.IsOvercharged ? $">> 2X AKTİF ({refSt.OverchargeRemainingSeconds:0}s)" : ">> 2X HIZLANDIR\n(10 Saniye)",
                    true);
            }
            else if (activeTarget is LaunchpadStation padSt)
            {
                float planetRatio = PlanetManager.Instance != null ? PlanetManager.Instance.GetCompletionRatio(PlanetManager.Instance.ActivePlanetId) : 0f;
                int planetPct = planetRatio >= 0.999f ? 100 : Mathf.FloorToInt(planetRatio * 100f);

                if (milestoneFillRect != null) milestoneFillRect.anchorMax = new Vector2(Mathf.Clamp01(planetRatio), 1f);

                if (!padSt.IsPlanetCompleteForRocket)
                {
                    if (titleText != null) titleText.text = "GEÇİŞ ROKETİ  ·  HARİTA %100 GEREKLİ";
                    if (statsText != null) statsText.text = $"Harita Tamamlama: <color=#FFE066>%{planetPct}</color>  |  Açma Maliyeti: <color=#58F5FF>{padSt.WarpRocketUnlockCost.ToShortString()} Kredi</color>";
                    if (milestoneLabel != null) milestoneLabel.text = "Tüm Demir, Kükürt ve Gümüş madenlerini açıp otomasyonları kurduktan sonra bu roket açılabilir!";
                    SetPrimaryButton($"HARİTA %100 GEREKLİ\n(Şu an %{planetPct})", false);
                    SetSecondaryButton(">> KAPAT", true);
                }
                else if (!padSt.IsWarpRocketUnlocked)
                {
                    if (titleText != null) titleText.text = "GEÇİŞ ROKETİ  ·  HARİTA %100 TAMAMLANDI!";
                    if (statsText != null) statsText.text = $"Durum: <color=#64FF9B>Açılmaya Hazır</color>  |  Geçiş Ücreti: <color=#FFE066>{padSt.WarpRocketUnlockCost.ToShortString()} Kredi</color>";
                    if (milestoneLabel != null) milestoneLabel.text = "Haritayı %100 bitirdin! Büyük kredi karşılığında Geçiş Roketini aç ve sonraki gezegene uç!";
                    SetPrimaryButton($"+ GEÇİŞ ROKETİNİ AÇ\n{padSt.WarpRocketUnlockCost.ToShortString()} Kredi", padSt.CanUnlockWarpRocket());
                    SetSecondaryButton(">> KAPAT", true);
                }
                else
                {
                    if (titleText != null) titleText.text = "GEÇİŞ ROKETİ  ·  KALKIŞA HAZIR!";
                    if (statsText != null) statsText.text = "Durum: <color=#64FF9B>Roket Açık</color>  |  Sonraki Hedef: <color=#58F5FF>Buzul Uydu (ICE-02)</color>";
                    if (milestoneLabel != null) milestoneLabel.text = "Tüm sistemler hazır! Roketi ateşleyerek sonraki gezegene geçebilirsin!";
                    SetPrimaryButton("▲ SONRAKİ GEZEGENE\nROKETLE UÇ!", padSt.CurrentState == LaunchpadStation.RocketState.Loading);
                    SetSecondaryButton(">> GALAKSİ\nHARİTASINI AÇ", true);
                }
            }
            else if (activeTarget is DroneHub)
            {
                int lvl = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetLevel(UpgradeCategory.DroneHangar) : 1;
                int drones = UpgradeManager.Instance != null ? UpgradeManager.Instance.ActiveDroneTargetCount : 2;
                BigNumber cost = UpgradeManager.Instance != null ? UpgradeManager.Instance.GetNextCost(UpgradeCategory.DroneHangar, 1) : new BigNumber(120);
                bool canAfford = UpgradeManager.Instance != null && UpgradeManager.Instance.CanPurchase(UpgradeCategory.DroneHangar, 1);

                if (titleText != null) titleText.text = $"MERKEZ KOMUTA & HANGAR  ·  LV.{lvl}";
                if (statsText != null) statsText.text = $"Aktif Otonom Filo: <color=#58F5FF>{drones} Drone</color>   |   Kazım Çarpanı: <color=#64FF9B>x{(UpgradeManager.Instance != null ? UpgradeManager.Instance.MiningSpeedMultiplier : 1f):0.00}</color>";

                UpdateMilestoneBar(lvl);
                SetPrimaryButton($"+ YENİ DRONE ÜRET\n{cost.ToShortString()} Kredi", canAfford);
                SetSecondaryButton(">> DRONE HANGARINI\nDETAYLI AÇ", true);
            }
        }

        private void UpdateMilestoneBar(int level)
        {
            BuildingConfigSO.GetNextMilestoneInfo(level, out _, out int nextM, out float ratio);
            double curMult = BuildingConfigSO.GetMilestoneMultiplier(level);
            if (milestoneLabel != null)
            {
                milestoneLabel.text = $"Sonraki x2 Hız Eşiği: Lv.{level} / {nextM}  (Aktif Çarpan: x{curMult:0})";
            }
            if (milestoneFillRect != null)
            {
                milestoneFillRect.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            }
        }

        private void SetPrimaryButton(string text, bool interactable)
        {
            if (primaryUpgradeLabel != null) primaryUpgradeLabel.text = text;
            if (primaryUpgradeButton != null) primaryUpgradeButton.interactable = interactable;
        }

        private void SetSecondaryButton(string text, bool interactable)
        {
            if (secondaryActionLabel != null) secondaryActionLabel.text = text;
            if (secondaryActionButton != null) secondaryActionButton.interactable = interactable;
        }

        private void OnPrimaryClicked()
        {
            bool upgraded = false;
            if (activeTarget is ColonyBaseController baseCtrl)
            {
                upgraded = baseCtrl.TryUpgradeSilos(buyMode);
            }
            else if (activeTarget is MiningStation mine)
            {
                if (!mine.IsUnlocked)
                {
                    upgraded = mine.TryUnlockWithCredits();
                    if (upgraded && ColonyBaseController.Instance != null)
                    {
                        string resName = mine.Resource != null ? mine.Resource.displayName : "Yeni Maden";
                        ColonyBaseController.Instance.ShowToast($"YENİ MADEN YATAĞI AÇILDI: {resName}! Artık kazabilirsin!", new Color(0.26f, 1.00f, 0.62f));
                    }
                }
                else
                {
                    upgraded = mine.HasAutomatedRig ? mine.TryUpgrade(buyMode) : mine.TryBuildAutomatedRig();
                }
            }
            else if (activeTarget is DroneStorageDepot depot)
            {
                upgraded = depot.TryBuyMiningDrone();
            }
            else if (activeTarget is RefineryStation refSt)
            {
                upgraded = refSt.TryUpgrade(buyMode);
            }
            else if (activeTarget is LaunchpadStation padSt)
            {
                if (!padSt.IsWarpRocketUnlocked)
                {
                    upgraded = padSt.TryUnlockWarpRocket();
                }
                else
                {
                    upgraded = padSt.TryLaunchToNextPlanet();
                }
            }
            else if (activeTarget is DroneHub && UpgradeManager.Instance != null)
            {
                upgraded = UpgradeManager.Instance.TryPurchaseUpgrade(UpgradeCategory.DroneHangar, 1);
            }

            if (upgraded)
            {
                SaveManager.Instance?.SaveNow();
                RefreshCardUI();
            }
        }

        private void OnSecondaryClicked()
        {
            if (activeTarget is ColonyBaseController baseCtrl)
            {
                if (baseCtrl.CarriedPlayerOre >= 1d)
                {
                    baseCtrl.DepositAllCarriedOreNow();
                    RefreshCardUI();
                }
                else if (baseCtrl.StoredBaseOre >= 1d)
                {
                    baseCtrl.SellAndProcessStoredSiloOre();
                    RefreshCardUI();
                }
                else
                {
                    UIManager.Instance?.ShowScreen(UIScreenType.Hangar);
                }
            }
            else if (activeTarget is MiningStation mine)
            {
                if (!mine.IsUnlocked)
                {
                    CloseManual();
                }
                else if (!mine.HasAutomatedRig)
                {
                    if (cameraRig != null && !cameraRig.IsFirstPerson)
                    {
                        cameraRig.SetFirstPerson(true);
                    }
                    CloseManual();
                }
                else
                {
                    mine.ActivateOvercharge(10f);
                    RefreshCardUI();
                }
            }
            else if (activeTarget is DroneStorageDepot depot)
            {
                if (depot.TotalStoredOre >= 1d)
                {
                    depot.TryCollectIntoPlayerBackpack();
                    RefreshCardUI();
                }
                else
                {
                    CloseManual();
                }
            }
            else if (activeTarget is RefineryStation refSt)
            {
                refSt.ActivateOvercharge(10f);
                RefreshCardUI();
            }
            else if (activeTarget is LaunchpadStation padSt)
            {
                if (padSt.IsWarpRocketUnlocked && padSt.IsPlanetCompleteForRocket)
                {
                    UIManager.Instance?.ShowScreen(UIScreenType.GalaxyMap);
                }
                else
                {
                    CloseManual();
                }
            }
            else if (activeTarget is DroneHub)
            {
                UIManager.Instance?.ShowScreen(UIScreenType.Hangar);
            }
        }

        private void OnCurrencyChanged(CurrencyChangedEvent _)
        {
            if (IsCardVisible) RefreshCardUI();
        }

        private void EnsureHeroAndBuildings()
        {
            if (heroTransform == null)
            {
                var loco = FindAnyObjectByType<ColonyHeroLocomotion>();
                if (loco != null)
                {
                    heroTransform = loco.transform;
                }
                else
                {
                    GameObject spawn = GameObject.Find("ColonyHeroSpawnPoint");
                    if (spawn != null) heroTransform = spawn.transform;
                }
            }
            if (allMines == null || allMines.Length == 0 || refinery == null || launchpad == null)
            {
                CacheSceneBuildings();
            }
        }

        private void CacheSceneBuildings()
        {
            allMines = FindObjectsByType<MiningStation>();
            refinery = FindAnyObjectByType<RefineryStation>();
            launchpad = FindAnyObjectByType<LaunchpadStation>();
            droneHub = FindAnyObjectByType<DroneHub>();
            droneDepot = FindAnyObjectByType<DroneStorageDepot>();
            colonyBase = FindAnyObjectByType<ColonyBaseController>();
            cameraRig = FindAnyObjectByType<IsometricCameraRig>();
        }
    }
}
