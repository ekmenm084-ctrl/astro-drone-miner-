using System;
using AstroCore.CameraInput;
using AstroCore.Characters;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.Progression;
using AstroCore.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AstroCore.Buildings
{
    /// <summary>
    /// İçine girilebilen, kapısıyla etkileşime girildiğinde veya kapıdan yüründüğünde
    /// dış kabuğu kesit (cutaway) moduna açıp 4 şeffaf cam cevher silosunu, konveyör bantları
    /// ve kavisli hologram konsolu gösteren Ana Koloni Üssü kontrolcüsü.
    /// </summary>
    public sealed class ColonyBaseController : MonoBehaviour
    {
        public static ColonyBaseController Instance { get; private set; }

        [Header("Dış Kabuk (Kesit / Cutaway) ve Kapı Referansları")]
        [SerializeField] private GameObject exteriorCutawayGroup;
        [SerializeField] private GameObject interiorCutawayWallsGroup;
        [SerializeField] private Transform doorLeftWing;
        [SerializeField] private Transform doorRightWing;
        [SerializeField] private Transform frontSlideDoorLeft;
        [SerializeField] private Transform frontSlideDoorRight;
        [SerializeField] private Transform sideDoorLeftWing;
        [SerializeField] private Transform sideDoorRightWing;
        [SerializeField] private Transform doorwayOutsidePad;
        [SerializeField] private Transform doorwayInsideSpawn;
        [SerializeField] private Transform interiorConsoleAnchor;
        [SerializeField] private Transform siloClusterAnchor;
        [SerializeField] private Transform rooftopHelipadDropPoint;

        [Header("4 Cam Silo İçindeki Dinamik Cevher Yığınları")]
        [SerializeField] private Transform[] siloOrePiles = Array.Empty<Transform>();

        [Header("Hareketli Konveyör Cevher Parçaları ve Ray Şeritleri")]
        [SerializeField] private Transform[] intakeConveyorItems = Array.Empty<Transform>();
        [SerializeField] private Transform[] outputConveyorItems = Array.Empty<Transform>();
        [SerializeField] private Transform[] intakeRailSlats = Array.Empty<Transform>();
        [SerializeField] private Transform[] outputRailSlats = Array.Empty<Transform>();
        [SerializeField] private Renderer[] scrollingBeltRenderers = Array.Empty<Renderer>();
        [SerializeField] private Transform animatedCartInner;
        [SerializeField] private Transform animatedLaserBotPivot;
        [SerializeField] private Vector3[] intakeBakedCenters = Array.Empty<Vector3>();
        [SerializeField] private Vector3[] outputBakedCenters = Array.Empty<Vector3>();
        [SerializeField] private bool useBlenderBaseLayout = true;

        private const float StructureScale = 5f;

        [Header("İç Mekan Sınırları (Üs Yerel Koordinatı)")]
        [SerializeField] private Vector2 interiorMinXZ = new Vector2(-3.35f, -2.25f);
        [SerializeField] private Vector2 interiorMaxXZ = new Vector2( 2.55f,  3.35f);
        [SerializeField] private float exteriorCameraOrthoSize = 48f;
        [SerializeField] private float interiorCameraOrthoSize = 32f;

        private Transform heroTransform;
        private IsometricCameraRig cameraRig;
        private RefineryStation linkedRefinery;
        private MiningStation[] sceneMines;

        private float doorOpenRatio;
        private float sideDoorOpenRatio;
        private float forcedDoorHoldTimer;
        private Vector3 doorLeftClosedPos;
        private Vector3 doorRightClosedPos;
        private Vector3 frontSlideLeftClosedPos;
        private Vector3 frontSlideRightClosedPos;
        private Vector3 sideDoorLeftClosedPos;
        private Vector3 sideDoorRightClosedPos;
        private Vector3 cartInnerBasePos;
        private Quaternion laserBotBaseRot = Quaternion.identity;
        private bool doorPositionsInitialized;
        private MaterialPropertyBlock beltMpb;
        private static readonly int BaseMapStProp = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int MainTexStProp = Shader.PropertyToID("_MainTex_ST");

        private Vector2 pointerDownPos;
        private bool pointerOutsideUi;

        private double carriedIronOre;
        private double carriedSulfurOre;
        private double carriedSilverOre;
        private double storedIronOre;
        private double storedSulfurOre;
        private double storedSilverOre;
        private double totalPlayerDepositedOre = 0d;
        private double totalPlayerSoldCredits = 0d;
        private double totalSoldAllOre = 0d;
        private double totalSoldSilverOre = 0d;
        private int totalManualHits;
        private int siloStorageLevel = 1;
        private float depositTickTimer;
        private float conveyorPhase;
        private int siloCycleIndex;
        private MiningStation activePlayerMiningTarget;

        public bool IsHeroInsideBase { get; private set; }
        public bool IsHeroNearOutsideDoor { get; private set; }
        public MiningStation ActivePlayerMiningTarget => activePlayerMiningTarget;
        public float DoorOpenRatio => doorOpenRatio;
        public double CarriedIronOre => carriedIronOre;
        public double CarriedSulfurOre => carriedSulfurOre;
        public double CarriedSilverOre => carriedSilverOre;
        public double CarriedPlayerOre => carriedIronOre + carriedSulfurOre + carriedSilverOre;
        public double MaxPlayerCarryOre
        {
            get
            {
                double researchBonus = ResearchManager.Instance != null ? ResearchManager.Instance.BonusBackpackCapacity : 0d;
                double charMult = CharacterManager.Instance != null ? CharacterManager.Instance.BackpackCapacityMultiplier : 1d;
                return Math.Round((40d + (siloStorageLevel - 1) * 20d + researchBonus) * charMult);
            }
        }
        public double EffectiveCreditSellMultiplier
        {
            get
            {
                double charMult = CharacterManager.Instance != null ? CharacterManager.Instance.CreditIncomeMultiplier : 1d;
                double researchMult = ResearchManager.Instance != null ? ResearchManager.Instance.CreditSellMultiplier : 1d;
                return charMult * researchMult;
            }
        }
        public bool IsBackpackFull => CarriedPlayerOre >= MaxPlayerCarryOre - 0.01d;
        public float BackpackFillRatio => Mathf.Clamp01((float)(CarriedPlayerOre / Math.Max(1d, MaxPlayerCarryOre)));
        // Çöl Gezegeni 3 Maden Ekonomi Kademesi: Demir (en düşük) < Kükürt (orta) < Gümüş (en yüksek)
        public const double IronCreditValue = 2d;
        public const double SulfurCreditValue = 8d;
        public const double SilverCreditValue = 22d;

        public double StoredIronOre => storedIronOre;
        public double StoredSulfurOre => storedSulfurOre;
        public double StoredSilverOre => storedSilverOre;
        public double StoredBaseOre => storedIronOre + storedSulfurOre + storedSilverOre;
        public double EstimatedBackpackSellCredits => Math.Round((carriedIronOre * IronCreditValue + carriedSulfurOre * SulfurCreditValue + carriedSilverOre * SilverCreditValue) * EffectiveCreditSellMultiplier);
        public double EstimatedSiloSellCredits => Math.Round((storedIronOre * IronCreditValue + storedSulfurOre * SulfurCreditValue + storedSilverOre * SilverCreditValue) * EffectiveCreditSellMultiplier);
        public double TotalPlayerDepositedOre => totalPlayerDepositedOre;
        public double TotalPlayerSoldCredits => totalPlayerSoldCredits;
        public double TotalSoldAllOre => totalSoldAllOre;
        public double TotalSoldSilverOre => totalSoldSilverOre;
        public int TotalManualHits => totalManualHits;
        public double MaxBaseSiloOre => 250d * Math.Pow(1.22d, siloStorageLevel - 1);
        public int SiloStorageLevel => siloStorageLevel;
        public float SiloFillRatio => Mathf.Clamp01((float)(StoredBaseOre / Math.Max(1d, MaxBaseSiloOre)));

        public Vector3 OutsideDoorWorldPosition => doorwayOutsidePad != null
            ? doorwayOutsidePad.position
            : transform.TransformPoint(new Vector3(-0.20f, 0.02f, -3.25f));

        public Vector3 InsideFoyerWorldPosition => doorwayInsideSpawn != null
            ? doorwayInsideSpawn.position
            : transform.TransformPoint(new Vector3(-0.15f, 0.18f, -1.25f));

        public Vector3 ConsoleWorldPosition => interiorConsoleAnchor != null
            ? interiorConsoleAnchor.position
            : transform.TransformPoint(new Vector3(1.95f, 0.18f, -1.35f));

        public Vector3 HelipadDropWorldPosition => rooftopHelipadDropPoint != null
            ? rooftopHelipadDropPoint.position
            : transform.TransformPoint(new Vector3(1.92f, 3.28f, 0.55f));

        public event Action OnBaseStateChanged;
        public event Action<MiningStation, double> OnPlayerHarvestedOre;
        public event Action<Transform, double> OnPlayerDepositedOre;
        public event Action<string, Color> OnGameplayToast;

        private void Awake()
        {
            Instance = this;
            CacheInitialDoorPositions();
        }

        private void OnEnable()
        {
            Instance = this;
            EventBus.Subscribe<OreDeliveredEvent>(OnDroneOreDelivered);
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<OreDeliveredEvent>(OnDroneOreDelivered);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void WireReferences(
            GameObject cutawayRoofAndWalls,
            GameObject cutawayInteriorWalls,
            Transform leftDoor,
            Transform rightDoor,
            Transform outsidePad,
            Transform insideFoyer,
            Transform consoleSpot,
            Transform siloSpot,
            Transform helipadPoint,
            Transform[] orePiles,
            Transform[] convIn,
            Transform[] convOut,
            RefineryStation refinery,
            Transform frontSlideL = null,
            Transform frontSlideR = null,
            Transform sideDoorL = null,
            Transform sideDoorR = null,
            Transform[] inSlats = null,
            Transform[] outSlats = null,
            Renderer[] beltRenderers = null,
            Transform cartInner = null,
            Transform laserBotPivot = null,
            Vector3[] inBakedCenters = null,
            Vector3[] outBakedCenters = null,
            bool blenderLayout = true)
        {
            exteriorCutawayGroup = cutawayRoofAndWalls;
            interiorCutawayWallsGroup = cutawayInteriorWalls;
            doorLeftWing = leftDoor;
            doorRightWing = rightDoor;
            frontSlideDoorLeft = frontSlideL;
            frontSlideDoorRight = frontSlideR;
            sideDoorLeftWing = sideDoorL;
            sideDoorRightWing = sideDoorR;
            doorwayOutsidePad = outsidePad;
            doorwayInsideSpawn = insideFoyer;
            interiorConsoleAnchor = consoleSpot;
            siloClusterAnchor = siloSpot;
            rooftopHelipadDropPoint = helipadPoint;
            siloOrePiles = orePiles ?? Array.Empty<Transform>();
            intakeConveyorItems = convIn ?? Array.Empty<Transform>();
            outputConveyorItems = convOut ?? Array.Empty<Transform>();
            intakeRailSlats = inSlats ?? Array.Empty<Transform>();
            outputRailSlats = outSlats ?? Array.Empty<Transform>();
            scrollingBeltRenderers = beltRenderers ?? Array.Empty<Renderer>();
            animatedCartInner = cartInner;
            animatedLaserBotPivot = laserBotPivot;
            intakeBakedCenters = inBakedCenters ?? Array.Empty<Vector3>();
            outputBakedCenters = outBakedCenters ?? Array.Empty<Vector3>();
            useBlenderBaseLayout = blenderLayout;
            doorPositionsInitialized = false;
            CacheInitialDoorPositions();
        }

        private void Update()
        {
            EnsureReferences();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            HandleDirectDoorClick();
            UpdateDoorwayAndCutaway(dt);
            UpdatePlayerMiningAndSiloDeposit(dt);
            AnimateConveyorsAndSiloFill(dt);
        }

        /// <summary>
        /// Kapı butonu ("ÜSSE GİR"), E tuşu veya kapıya doğrudan tıklama ile karakteri kapıdan içeri sokar ve iç mekanı açar.
        /// </summary>
        public void EnterBaseThroughDoor()
        {
            EnsureReferences();
            if (heroTransform == null) return;

            forcedDoorHoldTimer = 1.4f;
            doorOpenRatio = 1f;
            ApplyDoorWingPositions();

            Vector3 targetInside = InsideFoyerWorldPosition;
            heroTransform.position = targetInside;
            // Karakter mesh'i -Z yönüne baktığı için +180° (yani +Z, 4 Cam Siloya doğru) baksın
            heroTransform.rotation = Quaternion.Euler(0f, 180f, 0f);

            SetInsideState(true, immediateCameraFocus: true);
            if (cameraRig != null && cameraRig.IsFirstPerson)
            {
                cameraRig.AlignFirstPersonToHeroForward(pitchDegrees: 4f);
            }
        }

        /// <summary>
        /// İçerideyken "<< ÜSTEN DIŞARI ÇIK" butonu veya E tuşu ile karakteri ön kapıdan dışarı çıkarır ve dış kubbeyi kapatır.
        /// </summary>
        public void ExitBaseThroughDoor()
        {
            EnsureReferences();
            if (heroTransform == null) return;

            forcedDoorHoldTimer = 1.25f;
            doorOpenRatio = 1f;
            ApplyDoorWingPositions();

            Vector3 targetOutside = OutsideDoorWorldPosition + new Vector3(0f, 0f, -5.2f);
            targetOutside.y = 0.02f;
            heroTransform.position = targetOutside;
            heroTransform.rotation = Quaternion.Euler(0f, 0f, 0f);

            SetInsideState(false, immediateCameraFocus: true);
            if (cameraRig != null && cameraRig.IsFirstPerson)
            {
                cameraRig.AlignFirstPersonToHeroForward(pitchDegrees: 2f);
            }
        }

        private void HandleDirectDoorClick()
        {
            if (UIManager.Instance != null && UIManager.Instance.CurrentScreen != UIScreenType.GameplayHUD)
                return;

            Pointer ptr = Pointer.current;
            if (ptr == null) return;

            if (ptr.press.wasPressedThisFrame)
            {
                pointerOutsideUi = EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject();
                pointerDownPos = ptr.position.ReadValue();
            }
            else if (ptr.press.wasReleasedThisFrame && pointerOutsideUi)
            {
                Vector2 upPos = ptr.position.ReadValue();
                if ((upPos - pointerDownPos).sqrMagnitude <= 400f && Camera.main != null)
                {
                    Ray ray = Camera.main.ScreenPointToRay(upPos);
                    if (Physics.Raycast(ray, out RaycastHit hit, 1500f))
                    {
                        Transform t = hit.transform;
                        while (t != null)
                        {
                            if (t.name == "FrontEnergyAirlockPortal" || t.name == "DoorEntryPadTrigger")
                            {
                                if (IsHeroInsideBase) ExitBaseThroughDoor();
                                else EnterBaseThroughDoor();
                                break;
                            }
                            if (t.name == "InteriorExitPadTrigger" && IsHeroInsideBase)
                            {
                                ExitBaseThroughDoor();
                                break;
                            }
                            t = t.parent;
                        }
                    }
                }
                pointerOutsideUi = false;
            }
        }

        private void UpdateDoorwayAndCutaway(float dt)
        {
            if (heroTransform == null) return;

            if (forcedDoorHoldTimer > 0f)
            {
                forcedDoorHoldTimer = Mathf.Max(0f, forcedDoorHoldTimer - dt);
            }

            Vector3 localHero = transform.InverseTransformPoint(heroTransform.position);

            // Histerezisli 3D iç mekan algılama (Güney Kutbu'nda y = -420 iken tetiklenmez!)
            bool insideNow;
            if (useBlenderBaseLayout)
            {
                // Kubbe merkezi üs yerel uzayında (-0.45, +0.405), iç yarıçap ~2.84 (dünya 14.2m)
                Vector2 domeCenterLocal = new Vector2(-0.45f, 0.405f);
                float distFromDomeCenter = Vector2.Distance(new Vector2(localHero.x, localHero.z), domeCenterLocal);
                float domeRadiusThreshold = IsHeroInsideBase ? 2.95f : 2.74f;
                insideNow = localHero.y >= -0.8f && localHero.y <= 3.6f && distFromDomeCenter <= domeRadiusThreshold;
            }
            else
            {
                float zEnterThreshold = IsHeroInsideBase ? (interiorMinXZ.y - 0.35f) : (interiorMinXZ.y + 0.12f);
                insideNow = localHero.y >= -1.2f && localHero.y <= 3.8f
                         && localHero.x >= interiorMinXZ.x && localHero.x <= interiorMaxXZ.x
                         && localHero.z >= zEnterThreshold && localHero.z <= interiorMaxXZ.y;
            }

            if (insideNow != IsHeroInsideBase)
            {
                SetInsideState(insideNow, immediateCameraFocus: false);
            }

            // Dış kapı 3D yakınlık kontrolü ("ÜSSE GİR" butonunu tetikler ve kapı kanatlarını aralar)
            Vector3 padWorld = OutsideDoorWorldPosition;
            float distToOutsidePad = Vector3.Distance(heroTransform.position, padWorld);

            IsHeroNearOutsideDoor = !IsHeroInsideBase && distToOutsidePad <= 3.85f * StructureScale;

            bool showFullExteriorShell = !IsHeroInsideBase || (cameraRig != null && cameraRig.IsFirstPerson);
            if (exteriorCutawayGroup != null && exteriorCutawayGroup.activeSelf != showFullExteriorShell)
            {
                exteriorCutawayGroup.SetActive(showFullExteriorShell);
            }
            if (interiorCutawayWallsGroup != null)
            {
                bool showInteriorWalls = !showFullExteriorShell || IsHeroInsideBase;
                if (interiorCutawayWallsGroup.activeSelf != showInteriorWalls)
                {
                    interiorCutawayWallsGroup.SetActive(showInteriorWalls);
                }
            }

            float insideDoorProxZ = useBlenderBaseLayout ? -0.95f : -1.10f;
            float targetOpen = (forcedDoorHoldTimer > 0f || distToOutsidePad <= 3.55f * StructureScale || (IsHeroInsideBase && localHero.z <= insideDoorProxZ)) ? 1f : 0f;
            doorOpenRatio = Mathf.MoveTowards(doorOpenRatio, targetOpen, dt * 3.4f);

            // Yan konveyör hava kilidi kapısı: oyuncu yaklaştığında veya maden geçişinde akıcı açılır
            Vector3 sideDoorWorld = transform.TransformPoint(new Vector3(-3.20f, 0.45f, 0.09f));
            float distToSideDoor = Vector3.Distance(heroTransform.position, sideDoorWorld);
            float orePassagePulse = Mathf.Clamp01(Mathf.Sin(conveyorPhase * Mathf.PI * 6f) * 0.5f + 0.5f) * 0.35f;
            float targetSideOpen = distToSideDoor <= 2.6f * StructureScale ? 1f : orePassagePulse;
            sideDoorOpenRatio = Mathf.MoveTowards(sideDoorOpenRatio, targetSideOpen, dt * 3.0f);

            ApplyDoorWingPositions();
        }

        private void SetInsideState(bool inside, bool immediateCameraFocus)
        {
            IsHeroInsideBase = inside;
            if (cameraRig != null && !cameraRig.IsFirstPerson)
            {
                cameraRig.SetDesiredZoom(inside ? interiorCameraOrthoSize : exteriorCameraOrthoSize);
                if (immediateCameraFocus)
                {
                    Vector3 focusTarget = inside ? transform.position + new Vector3(0f, 0f, 0.35f * StructureScale) : heroTransform.position;
                    cameraRig.FocusOn(focusTarget);
                }
            }

            bool showFullExteriorShell = !IsHeroInsideBase || (cameraRig != null && cameraRig.IsFirstPerson);
            if (exteriorCutawayGroup != null) exteriorCutawayGroup.SetActive(showFullExteriorShell);
            if (interiorCutawayWallsGroup != null) interiorCutawayWallsGroup.SetActive(!showFullExteriorShell || IsHeroInsideBase);

            OnBaseStateChanged?.Invoke();
        }

        private void ApplyDoorWingPositions()
        {
            CacheInitialDoorPositions();
            float eased = Mathf.SmoothStep(0f, 1f, doorOpenRatio);
            float sideEased = Mathf.SmoothStep(0f, 1f, sideDoorOpenRatio);

            if (useBlenderBaseLayout)
            {
                // Ana garaj kayar enerji-zırh kapı kanatları (iç & dış görünür, iki yana akıcı açılır!)
                if (frontSlideDoorLeft != null)
                {
                    frontSlideDoorLeft.localPosition = frontSlideLeftClosedPos + Vector3.left * (0.78f * eased);
                }
                if (frontSlideDoorRight != null)
                {
                    frontSlideDoorRight.localPosition = frontSlideRightClosedPos + Vector3.right * (0.78f * eased);
                }

                // Blender FBX yan enerji kalkanı kanatları (180° Y döndürülmüş ebeveyn yerel ekseninde dışa açılır!)
                if (doorLeftWing != null)
                {
                    doorLeftWing.localPosition = doorLeftClosedPos + Vector3.right * (0.28f * eased);
                }
                if (doorRightWing != null)
                {
                    doorRightWing.localPosition = doorRightClosedPos + Vector3.left * (0.28f * eased);
                }

                // Yan hava kilidi kapı kanatları (Z ekseninde iki yana akıcı kayar!)
                if (sideDoorLeftWing != null)
                {
                    sideDoorLeftWing.localPosition = sideDoorLeftClosedPos + Vector3.forward * (0.34f * sideEased);
                }
                if (sideDoorRightWing != null)
                {
                    sideDoorRightWing.localPosition = sideDoorRightClosedPos + Vector3.back * (0.34f * sideEased);
                }
            }
            else
            {
                if (doorLeftWing != null)
                {
                    doorLeftWing.localPosition = doorLeftClosedPos + Vector3.left * (1.12f * eased);
                }
                if (doorRightWing != null)
                {
                    doorRightWing.localPosition = doorRightClosedPos + Vector3.right * (1.12f * eased);
                }
            }
        }

        private void UpdatePlayerMiningAndSiloDeposit(float dt)
        {
            if (heroTransform == null)
            {
                activePlayerMiningTarget = null;
                return;
            }

            // Yalnızca yakındaki madeni bilgi amaçlı tespit et — mouse tıklanmadıkça ASLA otomatik kazım yapma!
            MiningStation foundMine = null;
            if (!IsHeroInsideBase && sceneMines != null)
            {
                float bestDist = float.MaxValue;
                for (int i = 0; i < sceneMines.Length; i++)
                {
                    MiningStation m = sceneMines[i];
                    if (m == null || !m.IsUnlocked) continue;
                    float d = Vector3.Distance(heroTransform.position, m.transform.position);

                    if (d <= 3.55f * StructureScale && d < bestDist)
                    {
                        bestDist = d;
                        foundMine = m;
                    }
                }
            }

            activePlayerMiningTarget = foundMine;

            if (IsHeroInsideBase && CarriedPlayerOre > 0.05d)
            {
                Vector3 siloPos = siloClusterAnchor != null ? siloClusterAnchor.position : transform.TransformPoint(new Vector3(-0.25f, 0.2f, 0.85f));
                Vector3 consPos = ConsoleWorldPosition;
                float dSilo = Vector3.Distance(heroTransform.position, siloPos);
                float dCons = Vector3.Distance(heroTransform.position, consPos);

                if (dSilo <= 3.60f * StructureScale || dCons <= 2.75f * StructureScale)
                {
                    depositTickTimer += dt;
                    if (depositTickTimer >= 0.16f)
                    {
                        depositTickTimer = 0f;
                        DepositCarriedOreBatch(Math.Min(CarriedPlayerOre, 12d));
                    }
                }
            }
        }

        public void ResetOres()
        {
            carriedIronOre = 0d;
            carriedSulfurOre = 0d;
            carriedSilverOre = 0d;
            storedIronOre = 0d;
            storedSulfurOre = 0d;
            storedSilverOre = 0d;
            totalPlayerDepositedOre = 0d;
            totalPlayerSoldCredits = 0d;
            totalSoldAllOre = 0d;
            totalSoldSilverOre = 0d;
            totalManualHits = 0;
            OnBaseStateChanged?.Invoke();
        }

        public void RestoreSoldTotals(double soldAll, double soldSilver, double soldCredits)
        {
            totalSoldAllOre = Math.Max(0d, soldAll);
            totalSoldSilverOre = Math.Max(0d, soldSilver);
            totalPlayerSoldCredits = Math.Max(0d, soldCredits);
            OnBaseStateChanged?.Invoke();
        }

        public void RecordAutomatedSale(double oreUnits, double silverUnits, double creditEarned)
        {
            if (oreUnits > 0d) totalSoldAllOre += oreUnits;
            if (silverUnits > 0d) totalSoldSilverOre += silverUnits;
            if (creditEarned > 0d) totalPlayerSoldCredits += creditEarned;
        }

        public void RestoreFullBaseState(
            double carryIron, double carrySulfur, double carrySilver,
            double storeIron, double storeSulfur, double storeSilver,
            int siloLvl, int manualHits, double depositedOre,
            double soldAll, double soldSilver, double soldCredits)
        {
            carriedIronOre = Math.Max(0d, carryIron);
            carriedSulfurOre = Math.Max(0d, carrySulfur);
            carriedSilverOre = Math.Max(0d, carrySilver);
            storedIronOre = Math.Max(0d, storeIron);
            storedSulfurOre = Math.Max(0d, storeSulfur);
            storedSilverOre = Math.Max(0d, storeSilver);
            siloStorageLevel = Mathf.Max(1, siloLvl);
            totalManualHits = Mathf.Max(0, manualHits);
            totalPlayerDepositedOre = Math.Max(0d, depositedOre);
            totalSoldAllOre = Math.Max(0d, soldAll);
            totalSoldSilverOre = Math.Max(0d, soldSilver);
            totalPlayerSoldCredits = Math.Max(0d, soldCredits);
            if (linkedRefinery != null)
            {
                linkedRefinery.SetLevel(siloStorageLevel);
            }
            OnBaseStateChanged?.Invoke();
        }

        public void ShowToast(string message, Color color)
        {
            OnGameplayToast?.Invoke(message, color);
        }

        /// <summary>
        /// Yalnızca oyuncu mouse ile tıkladığında çağrılır:
        /// Kazılan cevher DİREKT bakiyeye gelmez; sınır dolana kadar Sırt Çantası envanterine eklenir.
        /// Bakiyeye geçmesi için üsse götürülüp satılması gerekir!
        /// </summary>
        public double PerformManualPickaxeHit(MiningStation targetMine, float powerMultiplier = 1f)
        {
            if (targetMine == null) return 0d;

            if (!targetMine.IsUnlocked)
            {
                if (!targetMine.IsPrerequisiteMet)
                {
                    string reason = targetMine.GetPrerequisiteMissingMessage();
                    OnGameplayToast?.Invoke($"KİLİTLİ DAMAR! {reason}!", new Color(1.00f, 0.48f, 0.24f));
                }
                else
                {
                    OnGameplayToast?.Invoke($"KİLİTLİ DAMAR! Açmak için {targetMine.UnlockCost.ToShortString()} Kredi gerekiyor ([F] / Tıkla)!", new Color(1.00f, 0.62f, 0.22f));
                }
                return 0d;
            }

            if (IsBackpackFull)
            {
                OnGameplayToast?.Invoke($"ÇANTA DOLU ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})! Daha fazla malzeme alamazsın — Üsse götürüp sat!", new Color(1.00f, 0.68f, 0.18f));
                return 0d;
            }

            bool isSilver = (targetMine.Resource != null && (targetMine.Resource.resourceId == "silver" || targetMine.Resource.name.Contains("Silver"))) || targetMine.name.Contains("Silver") || targetMine.name.Contains("Gumus");
            bool isSulfur = !isSilver && ((targetMine.Resource != null && (targetMine.Resource.resourceId == "sulfur" || targetMine.Resource.name.Contains("Sulfur"))) || targetMine.name.Contains("Sulfur") || targetMine.name.Contains("Kukurt"));
            string resName = targetMine.Resource != null ? targetMine.Resource.displayName : (isSilver ? "Gümüş Madeni" : (isSulfur ? "Kükürt Madeni" : "Demir Madeni"));

            double room = Math.Max(0d, MaxPlayerCarryOre - CarriedPlayerOre);

            // Otomatik Kazıcı kurulmuşsa ve deposunda en az 1 cevher birikmişse TEK SOL TIKLA tamamını çantaya al!
            if (targetMine.HasAutomatedRig && targetMine.StoredOre.ToDouble() >= 1d)
            {
                double collected = targetMine.CollectStoredOreDirect(room);
                if (collected >= 1d)
                {
                    if (isSilver) carriedSilverOre += collected;
                    else if (isSulfur) carriedSulfurOre += collected;
                    else carriedIronOre += collected;

                    totalManualHits++;
                    if (IsBackpackFull)
                    {
                        OnGameplayToast?.Invoke($"+{collected:0} {resName} tek tıkla alındı — ÇANTA DOLU ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})! Üsse götürüp sat!", new Color(1.00f, 0.78f, 0.22f));
                    }
                    else
                    {
                        OnGameplayToast?.Invoke($"+{collected:0} {resName} kazıcı deposundan tek tıkla alındı ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})", new Color(0.26f, 1.00f, 0.68f));
                    }
                    OnPlayerHarvestedOre?.Invoke(targetMine, collected);
                    OnBaseStateChanged?.Invoke();
                    return collected;
                }
            }

            if (targetMine.IsVeinDepleted)
            {
                int pctRec = Mathf.RoundToInt(targetMine.VeinIntegrityRatio * 100f);
                OnGameplayToast?.Invoke($"DAMAR YENİLENİYOR (%{pctRec})! Kademeli doluyor — kazandığın krediyle sıradaki madeni aç!", new Color(1.00f, 0.72f, 0.24f));
                return 0d;
            }

            double rawYield = targetMine.ManualPickaxeHit(powerMultiplier);
            if (rawYield <= 0.01d) return 0d;

            double addedToPack = Math.Min(room, Math.Max(1d, Math.Round(rawYield)));
            if (addedToPack <= 0.01d) return 0d;

            if (isSilver) carriedSilverOre += addedToPack;
            else if (isSulfur) carriedSulfurOre += addedToPack;
            else carriedIronOre += addedToPack;

            totalManualHits++;

            // Şansa bağlı Araştırma Parçası düşürme (Demir %15 -> Kükürt %28 -> Gümüş %45)
            int droppedParts = RollResearchPieceDrop(targetMine.OreTier, isBulkCollect: false);

            if (droppedParts > 0)
            {
                OnGameplayToast?.Invoke($"+{addedToPack:0} {resName}  ·  +{droppedParts} ARAŞTIRMA PARÇASI DÜŞTÜ!", new Color(0.76f, 0.52f, 1.00f));
            }
            else if (targetMine.IsVeinDepleted)
            {
                OnGameplayToast?.Invoke($"{resName} DAMARI BİTTİ! Rezerv kademeli yenilenecek — cevherleri üste sat ve sıradaki madeni aç!", new Color(1.00f, 0.84f, 0.26f));
            }
            else if (IsBackpackFull)
            {
                OnGameplayToast?.Invoke($"ÇANTA DOLU ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})! Üsse girip 4 Cam Siloya boşalt ve SAT!", new Color(1.00f, 0.78f, 0.22f));
            }
            else
            {
                int pct = Mathf.RoundToInt(targetMine.VeinIntegrityRatio * 100f);
                OnGameplayToast?.Invoke($"+{addedToPack:0} {resName} ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0} · Damar %{pct})", new Color(0.32f, 0.96f, 1.00f));
            }

            OnPlayerHarvestedOre?.Invoke(targetMine, addedToPack);
            OnBaseStateChanged?.Invoke();
            return addedToPack;
        }

        private int RollResearchPieceDrop(int oreTier, bool isBulkCollect)
        {
            if (EconomyManager.Instance == null) return 0;

            float baseChance = oreTier == 2 ? 0.45f : (oreTier == 1 ? 0.28f : 0.15f);
            if (isBulkCollect) baseChance = Mathf.Min(0.85f, baseChance * 1.45f);

            double chanceMult = (CharacterManager.Instance != null ? CharacterManager.Instance.CrystalShardMultiplier : 1d)
                              * (ResearchManager.Instance != null ? ResearchManager.Instance.SideCurrencyBonusMultiplier : 1d);
            float finalChance = Mathf.Clamp01((float)(baseChance * chanceMult));

            if (UnityEngine.Random.value > finalChance) return 0;

            int minAmt = oreTier == 2 ? 2 : 1;
            int maxAmt = oreTier == 2 ? 3 : (oreTier == 1 ? 2 : 1);
            int amount = UnityEngine.Random.Range(minAmt, maxAmt + 1);
            EconomyManager.Instance.AddCurrency(CurrencyType.CrystalShards, new BigNumber(amount));
            return amount;
        }

        /// <summary>
        /// Drone Maden Deposu gibi harici depolardan çantaya kapasite sınırına kadar tek tıkla cevher çeker.
        /// </summary>
        public double CollectFromExternalDepot(double availIron, double availSulfur, double availSilver, out double takenIron, out double takenSulfur, out double takenSilver)
        {
            takenIron = 0d;
            takenSulfur = 0d;
            takenSilver = 0d;

            if (IsBackpackFull)
            {
                OnGameplayToast?.Invoke($"ÇANTA DOLU ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})! Önce üssün içindeki 4 Cam Siloya boşalt!", new Color(1.00f, 0.68f, 0.18f));
                return 0d;
            }

            double room = Math.Floor(Math.Max(0d, MaxPlayerCarryOre - CarriedPlayerOre));
            if (room < 1d) return 0d;

            // Önce en değerli madenden başlayarak çek (Gümüş -> Kükürt -> Demir)
            takenSilver = Math.Min(room, Math.Floor(Math.Max(0d, availSilver)));
            room -= takenSilver;

            takenSulfur = Math.Min(room, Math.Floor(Math.Max(0d, availSulfur)));
            room -= takenSulfur;

            takenIron = Math.Min(room, Math.Floor(Math.Max(0d, availIron)));
            room -= takenIron;

            double totalTaken = takenIron + takenSulfur + takenSilver;
            if (totalTaken < 1d) return 0d;

            carriedIronOre += takenIron;
            carriedSulfurOre += takenSulfur;
            carriedSilverOre += takenSilver;

            if (IsBackpackFull)
            {
                OnGameplayToast?.Invoke($"Drone Deposundan +{totalTaken:0} cevher çekildi — ÇANTA DOLU ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})! Üsse götürüp sat!", new Color(0.28f, 1.00f, 0.64f));
            }
            else
            {
                OnGameplayToast?.Invoke($"Drone Deposundan +{totalTaken:0} cevher tek tıkla çantaya alındı ({CarriedPlayerOre:0}/{MaxPlayerCarryOre:0})", new Color(0.28f, 1.00f, 0.64f));
            }
            OnBaseStateChanged?.Invoke();
            return totalTaken;
        }

        public int DepositAllCarriedOreNow()
        {
            if (CarriedPlayerOre <= 0.1d) return 0;
            int deposited = Mathf.Max(1, Mathf.RoundToInt((float)CarriedPlayerOre));
            DepositCarriedOreBatch(CarriedPlayerOre);
            return deposited;
        }

        public int DepositAndSellAllAtBase()
        {
            if (!IsHeroInsideBase) return 0;
            if (CarriedPlayerOre >= 0.1d)
            {
                DepositAllCarriedOreNow();
            }
            return SellAndProcessStoredSiloOre();
        }

        public int SellAndProcessStoredSiloOre()
        {
            double totalOre = StoredBaseOre;
            if (totalOre < 0.5d || EconomyManager.Instance == null) return 0;

            double iron = storedIronOre;
            double sulfur = storedSulfurOre;
            double silver = storedSilverOre;

            storedIronOre = 0d;
            storedSulfurOre = 0d;
            storedSilverOre = 0d;

            double creditValue = Math.Max(2d, Math.Round((iron * IronCreditValue + sulfur * SulfurCreditValue + silver * SilverCreditValue) * EffectiveCreditSellMultiplier));
            EconomyManager.Instance.AddCurrency(CurrencyType.GalacticCredits, new BigNumber(creditValue));

            // Büyük satışlarda şansa bağlı bonus Araştırma Parçası düşebilir
            int bonusParts = 0;
            if (totalOre >= 10d)
            {
                int tierHint = silver >= 5d ? 2 : (sulfur >= 5d ? 1 : 0);
                bonusParts = RollResearchPieceDrop(tierHint, isBulkCollect: true);
            }

            totalSoldAllOre += totalOre;
            totalSoldSilverOre += silver;
            totalPlayerSoldCredits += creditValue;

            if (Planets.PlanetManager.Instance != null)
            {
                Planets.PlanetManager.Instance.RecordMinedProgress(totalOre, silver);
            }

            string extraTxt = bonusParts > 0 ? $" · +{bonusParts} Araştırma Parçası!" : "";
            OnGameplayToast?.Invoke($"SATILDI! +{creditValue:0} Kredi{extraTxt}", new Color(0.26f, 1.00f, 0.62f));
            OnBaseStateChanged?.Invoke();
            return Mathf.RoundToInt((float)totalOre);
        }

        public (int count, BigNumber cost, bool canAfford) GetSiloUpgradeQuote(int requestedCount)
        {
            const double baseCost = 220d;
            const float growth = 1.24f;
            BigNumber bal = EconomyManager.Instance != null
                ? EconomyManager.Instance.GetBalance(CurrencyType.GalacticCredits)
                : BigNumber.Zero;

            int cnt = requestedCount <= 0
                ? Mathf.Max(1, CostCalculator.GetMaxAffordableCount(baseCost, growth, siloStorageLevel, bal))
                : requestedCount;

            BigNumber cost = CostCalculator.GetBulkCost(baseCost, growth, siloStorageLevel, cnt);
            return (cnt, cost, bal >= cost);
        }

        public bool TryUpgradeSilos(int requestedCount)
        {
            if (EconomyManager.Instance == null) return false;
            var q = GetSiloUpgradeQuote(requestedCount);
            if (!q.canAfford || q.count <= 0) return false;
            if (!EconomyManager.Instance.TrySpend(CurrencyType.GalacticCredits, q.cost)) return false;

            siloStorageLevel += q.count;
            if (linkedRefinery != null)
            {
                linkedRefinery.SetLevel(siloStorageLevel);
            }
            OnBaseStateChanged?.Invoke();
            return true;
        }

        private void DepositCarriedOreBatch(double amount)
        {
            double curTotal = CarriedPlayerOre;
            if (amount <= 0d || curTotal <= 0d) return;

            double siloRoom = Math.Max(0d, MaxBaseSiloOre - StoredBaseOre);
            double actualAmount = Math.Min(siloRoom, Math.Min(curTotal, amount));
            if (actualAmount <= 0.01d)
            {
                OnGameplayToast?.Invoke("4 Cam Silo Deposu DOLU! Önce silodaki cevherleri SAT!", new Color(1.00f, 0.68f, 0.18f));
                return;
            }

            double fraction = Mathf.Clamp01((float)(actualAmount / curTotal));
            double movedIron = carriedIronOre * fraction;
            double movedSulfur = carriedSulfurOre * fraction;
            double movedSilver = carriedSilverOre * fraction;

            carriedIronOre = Math.Max(0d, carriedIronOre - movedIron);
            carriedSulfurOre = Math.Max(0d, carriedSulfurOre - movedSulfur);
            carriedSilverOre = Math.Max(0d, carriedSilverOre - movedSilver);
            if (CarriedPlayerOre < 0.05d)
            {
                carriedIronOre = 0d;
                carriedSulfurOre = 0d;
                carriedSilverOre = 0d;
            }

            storedIronOre += movedIron;
            storedSulfurOre += movedSulfur;
            storedSilverOre += movedSilver;
            totalPlayerDepositedOre += actualAmount;

            Transform targetSilo = siloClusterAnchor;
            if (siloOrePiles != null && siloOrePiles.Length > 0)
            {
                Transform candidate = siloOrePiles[siloCycleIndex % siloOrePiles.Length];
                siloCycleIndex++;
                if (candidate != null) targetSilo = candidate;
            }

            // Cevherler 4 Cam Siloya depolanır; satıldığında bakiyeye eklenir!
            if (CarriedPlayerOre <= 0.05d)
            {
                OnGameplayToast?.Invoke($"4 Cam Siloya Boşaltıldı ({StoredBaseOre:0} Cevher)! Satmak için Siloya Sol Tıkla veya Çanta -> SAT", new Color(0.36f, 0.96f, 1.00f));
            }

            OnPlayerDepositedOre?.Invoke(targetSilo, actualAmount);
            OnBaseStateChanged?.Invoke();
        }

        private void OnDroneOreDelivered(OreDeliveredEvent evt)
        {
            double added = Math.Max(1d, evt.Amount.ToDouble() * 0.65d);
            double room = Math.Max(0d, MaxBaseSiloOre - StoredBaseOre);
            if (room > 0.01d)
            {
                storedIronOre += Math.Min(room, added);
            }
            OnBaseStateChanged?.Invoke();
        }

        private void AnimateConveyorsAndSiloFill(float dt)
        {
            conveyorPhase = Mathf.Repeat(conveyorPhase + dt * 0.42f, 1f);

            float baseFill = Mathf.Lerp(0.32f, 1.08f, SiloFillRatio);
            for (int i = 0; i < siloOrePiles.Length; i++)
            {
                if (siloOrePiles[i] == null) continue;
                float offset = (i % 2 == 0) ? 0.05f : -0.04f;
                float targetY = Mathf.Clamp(baseFill + offset, 0.28f, 1.12f);
                Vector3 cur = siloOrePiles[i].localScale;
                siloOrePiles[i].localScale = new Vector3(cur.x, Mathf.Lerp(cur.y, targetY, dt * 5f), cur.z);
            }

            if (useBlenderBaseLayout)
            {
                // 1. İç ve dış konveyör bant lastiği UV kaydırması (MaterialPropertyBlock ile asset kirletmeden!)
                if (scrollingBeltRenderers != null && scrollingBeltRenderers.Length > 0)
                {
                    beltMpb ??= new MaterialPropertyBlock();
                    for (int r = 0; r < scrollingBeltRenderers.Length; r++)
                    {
                        Renderer rend = scrollingBeltRenderers[r];
                        if (rend == null) continue;
                        rend.GetPropertyBlock(beltMpb);
                        // İç bant X yönünde, dış bant Z yönünde akar
                        Vector4 st = r == 0
                            ? new Vector4(6f, 2f, conveyorPhase * 6f, 0f)
                            : new Vector4(2f, 10f, 0f, -conveyorPhase * 10f);
                        beltMpb.SetVector(BaseMapStProp, st);
                        beltMpb.SetVector(MainTexStProp, st);
                        rend.SetPropertyBlock(beltMpb);
                    }
                }

                // 2. İç Mekan Maden Taşıma Rayı: Cevher parçaları yan hava kilidinden 4 Cam Siloya doğru kesintisiz akar!
                // (FBX 180° Y döndürülmüş ebeveynde: yerel X = +2.88 yan kapı girişi -> +1.58 cam silo haznesi!)
                const float inStartX = 2.86f;
                const float inEndX = 1.60f;
                for (int i = 0; i < intakeConveyorItems.Length; i++)
                {
                    if (intakeConveyorItems[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase + i * (1f / Mathf.Max(1, intakeConveyorItems.Length)), 1f);
                    float bakedX = (intakeBakedCenters != null && i < intakeBakedCenters.Length) ? intakeBakedCenters[i].x : (2.65f - i * 0.40f);
                    float targetX = Mathf.Lerp(inStartX, inEndX, t);
                    float dipY = 0f;
                    if (t < 0.08f) dipY = Mathf.Lerp(-0.10f, 0f, t / 0.08f);
                    else if (t > 0.90f) dipY = Mathf.Lerp(0f, -0.11f, (t - 0.90f) / 0.10f);
                    float bobY = Mathf.Sin(t * Mathf.PI * 8f + i) * 0.008f;
                    intakeConveyorItems[i].localPosition = new Vector3(targetX - bakedX, dipY + bobY, 0f);
                }

                // İç Mekan Ray Şeritleri (bant üstünde senkron kayan metal taşıma çıtaları)
                for (int i = 0; i < intakeRailSlats.Length; i++)
                {
                    if (intakeRailSlats[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase + i * (1f / Mathf.Max(1, intakeRailSlats.Length)), 1f);
                    float localX = Mathf.Lerp(2.88f, 1.62f, t);
                    intakeRailSlats[i].localPosition = new Vector3(localX, 0.676f, -0.10f);
                }

                // 3. Dış Mekan Maden Taşıma Rayı: Cevherler dış hazneden (Hopper) yan girişe doğru akar!
                // (FBX yerel Z = -1.62 Hopper -> +1.34 ön/yan giriş)
                const float outStartZ = -1.58f;
                const float outEndZ = 1.32f;
                for (int i = 0; i < outputConveyorItems.Length; i++)
                {
                    if (outputConveyorItems[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase * 0.85f + i * (1f / Mathf.Max(1, outputConveyorItems.Length)), 1f);
                    float bakedZ = (outputBakedCenters != null && i < outputBakedCenters.Length) ? outputBakedCenters[i].z : (-1.22f + i * 0.68f);
                    float targetZ = Mathf.Lerp(outStartZ, outEndZ, t);
                    float dipY = 0f;
                    if (t < 0.08f) dipY = Mathf.Lerp(-0.12f, 0f, t / 0.08f);
                    else if (t > 0.92f) dipY = Mathf.Lerp(0f, -0.12f, (t - 0.92f) / 0.08f);
                    outputConveyorItems[i].localPosition = new Vector3(0f, dipY, targetZ - bakedZ);
                }

                // Dış Mekan Ray Şeritleri
                for (int i = 0; i < outputRailSlats.Length; i++)
                {
                    if (outputRailSlats[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase * 0.85f + i * (1f / Mathf.Max(1, outputRailSlats.Length)), 1f);
                    float localZ = Mathf.Lerp(-1.68f, 1.38f, t);
                    outputRailSlats[i].localPosition = new Vector3(4.15f, 0.856f, localZ);
                }

                // 4. İç Garaj Cevher Arabası & Lazer İşleme Robotu Canlı Animasyonu
                if (animatedCartInner != null)
                {
                    float sway = Mathf.Sin(Time.time * 0.85f) * 0.32f;
                    animatedCartInner.localPosition = cartInnerBasePos + new Vector3(0f, 0f, sway);
                }
                if (animatedLaserBotPivot != null)
                {
                    float scanYaw = Mathf.Sin(Time.time * 1.65f) * 18f;
                    float scanPitch = Mathf.Sin(Time.time * 3.1f) * 4.5f;
                    animatedLaserBotPivot.localRotation = laserBotBaseRot * Quaternion.Euler(scanPitch, scanYaw, 0f);
                }
            }
            else
            {
                for (int i = 0; i < intakeConveyorItems.Length; i++)
                {
                    if (intakeConveyorItems[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase + i * (1f / Mathf.Max(1, intakeConveyorItems.Length)), 1f);
                    intakeConveyorItems[i].localPosition = new Vector3(0f, 0.19f, Mathf.Lerp(-0.62f, 0.62f, t));
                }

                for (int i = 0; i < outputConveyorItems.Length; i++)
                {
                    if (outputConveyorItems[i] == null) continue;
                    float t = Mathf.Repeat(conveyorPhase + i * (1f / Mathf.Max(1, outputConveyorItems.Length)), 1f);
                    outputConveyorItems[i].localPosition = new Vector3(0f, 0.19f, Mathf.Lerp(-0.58f, 0.58f, t));
                }
            }
        }

        private void CacheInitialDoorPositions()
        {
            if (doorPositionsInitialized) return;
            if (doorLeftWing != null) doorLeftClosedPos = doorLeftWing.localPosition;
            if (doorRightWing != null) doorRightClosedPos = doorRightWing.localPosition;
            if (frontSlideDoorLeft != null) frontSlideLeftClosedPos = frontSlideDoorLeft.localPosition;
            if (frontSlideDoorRight != null) frontSlideRightClosedPos = frontSlideDoorRight.localPosition;
            if (sideDoorLeftWing != null) sideDoorLeftClosedPos = sideDoorLeftWing.localPosition;
            if (sideDoorRightWing != null) sideDoorRightClosedPos = sideDoorRightWing.localPosition;
            if (animatedCartInner != null) cartInnerBasePos = animatedCartInner.localPosition;
            if (animatedLaserBotPivot != null) laserBotBaseRot = animatedLaserBotPivot.localRotation;
            if (doorLeftWing != null || doorRightWing != null || frontSlideDoorLeft != null) doorPositionsInitialized = true;
        }

        private void EnsureReferences()
        {
            if (heroTransform == null)
            {
                var loco = FindAnyObjectByType<ColonyHeroLocomotion>();
                if (loco != null) heroTransform = loco.transform;
            }
            if (cameraRig == null)
            {
                cameraRig = FindAnyObjectByType<IsometricCameraRig>();
            }
            if (linkedRefinery == null)
            {
                linkedRefinery = FindAnyObjectByType<RefineryStation>();
            }
            if (sceneMines == null || sceneMines.Length == 0)
            {
                sceneMines = FindObjectsByType<MiningStation>();
            }
        }
    }
}
