using System;
using System.Collections.Generic;
using AstroCore.Characters;
using AstroCore.Core;
using AstroCore.Data;
using AstroCore.Economy;
using AstroCore.Mining;
using AstroCore.Progression;
using UnityEngine;

namespace AstroCore.Buildings
{
    /// <summary>
    /// Gezegen yüzeyindeki maden kuyusu istasyonu (Issue #6).
    /// Belirlenen hızda ham kristal üretir; iç deposu dolduğunda veya damar tükendiğinde bekler.
    /// </summary>
    public sealed class MiningStation : MonoBehaviour
    {
        [Header("Yapılandırma")]
        [SerializeField] private BuildingConfigSO config;
        [SerializeField] private ResourceDefinitionSO resourceDefinition;
        [SerializeField, Min(1)] private int level = 1;
        [SerializeField] private bool isUnlocked = true;
        [SerializeField] private int mineOrderIndex;
        [SerializeField] private double unlockCostCredits;
        [SerializeField] private MiningStation prerequisiteMine;
        [SerializeField] private GameObject lockedBarrierVisualRoot;
        [SerializeField] private OreVeinDepletion veinDepletion;

        [Header("Otomasyon Yapısı (Oyuncu Tarafından İnşa Edilir)")]
        [SerializeField] private bool hasAutomatedRig;
        [SerializeField] private double rigBuildCostCredits = 500d;
        [SerializeField] private GameObject automatedRigVisualRoot;

        [Header("Drone Bağlantı Noktası ve Mekanik Animasyon")]
        [SerializeField] private Transform droneHoverPoint;
        [SerializeField] private Transform drillHeadTransform;
        [SerializeField] private Transform drillArmTransform;
        [SerializeField] private Transform beaconGlowTransform;
        [SerializeField] private Transform drillPulleyLeftTransform;
        [SerializeField] private Transform drillPulleyRightTransform;
        [SerializeField] private bool useBlenderAutoMinerAxes;

        private static readonly List<MiningStation> RegisteredStations = new List<MiningStation>(16);

        private BigNumber storedOre = BigNumber.Zero;
        private double fractionalAccumulator;
        private double manualHitFraction;
        private float overchargeRemaining;
        private float pulseTimer;
        private Vector3 restLocalScale = Vector3.one;
        private Vector3 drillArmBaseLocalPos;
        private bool drillArmBaseCaptured;
        private Vector3 beaconBaseLocalScale = Vector3.one;
        private bool beaconBaseCaptured;
        private float mechAnimPhase;

        public BuildingConfigSO Config => config;
        public ResourceDefinitionSO Resource => resourceDefinition;
        public int Level => level;
        public bool IsUnlocked => isUnlocked;
        public int MineOrderIndex => mineOrderIndex;
        public MiningStation PrerequisiteMine => prerequisiteMine;

        /// <summary>
        /// 0 = Demir (Tier 1), 1 = Kükürt (Tier 2), 2 = Gümüş (Tier 3)
        /// </summary>
        public int OreTier
        {
            get
            {
                if ((resourceDefinition != null && (resourceDefinition.resourceId == "silver" || resourceDefinition.name.Contains("Silver")))
                    || name.Contains("Silver") || name.Contains("Gumus"))
                    return 2;
                if ((resourceDefinition != null && (resourceDefinition.resourceId == "sulfur" || resourceDefinition.name.Contains("Sulfur")))
                    || name.Contains("Sulfur") || name.Contains("Kukurt"))
                    return 1;
                return 0;
            }
        }

        public static void GetTierUnlockCounts(int tier, out int unlockedCount, out int totalCount)
        {
            unlockedCount = 0;
            totalCount = 0;
            for (int i = 0; i < RegisteredStations.Count; i++)
            {
                MiningStation st = RegisteredStations[i];
                if (st == null || st.OreTier != tier) continue;
                totalCount++;
                if (st.IsUnlocked) unlockedCount++;
            }
        }

        /// <summary>
        /// Kademe bazlı kilit kontrolü:
        /// - Tüm Demir madenleri herhangi bir sırayla açılabilir.
        /// - En az 3 Demir madeni açıldığında TÜM Kükürt madenleri herhangi bir sırayla açılabilir.
        /// - Tüm Kükürt madenleri açıldığında TÜM Gümüş madenleri herhangi bir sırayla açılabilir.
        /// </summary>
        public bool IsPrerequisiteMet
        {
            get
            {
                int tier = OreTier;
                if (tier <= 0) return true;
                if (tier == 1)
                {
                    GetTierUnlockCounts(0, out int unlockedIron, out int totalIron);
                    int requiredIron = totalIron > 0 ? Mathf.Min(3, totalIron) : 3;
                    return unlockedIron >= requiredIron;
                }
                GetTierUnlockCounts(1, out int unlockedSulfur, out int totalSulfur);
                int requiredSulfur = totalSulfur > 0 ? totalSulfur : 3;
                return unlockedSulfur >= requiredSulfur;
            }
        }

        public string GetPrerequisiteMissingMessage()
        {
            int tier = OreTier;
            if (tier == 1)
            {
                GetTierUnlockCounts(0, out int unlockedIron, out int totalIron);
                int requiredIron = totalIron > 0 ? Mathf.Min(3, totalIron) : 3;
                return $"Önce {requiredIron} Demir Madeni açmalısın ({unlockedIron}/{requiredIron})";
            }
            if (tier == 2)
            {
                GetTierUnlockCounts(1, out int unlockedSulfur, out int totalSulfur);
                int requiredSulfur = totalSulfur > 0 ? totalSulfur : 3;
                return $"Önce tüm Kükürt Madenlerini açmalısın ({unlockedSulfur}/{requiredSulfur})";
            }
            return string.Empty;
        }
        public BigNumber UnlockCost => new BigNumber(System.Math.Max(0d, unlockCostCredits));
        public bool HasAutomatedRig => hasAutomatedRig;
        public float VeinIntegrityRatio => veinDepletion != null ? veinDepletion.IntegrityRatio : 1f;
        public bool IsVeinDepleted => veinDepletion != null && veinDepletion.IsDepleted;
        public bool IsVeinRegenerating => veinDepletion != null && veinDepletion.IsRegenerating;
        public float VeinRegenRemainingSeconds => veinDepletion != null ? veinDepletion.RegenerationRemainingSeconds : 0f;
        public BigNumber RigBuildCost
        {
            get
            {
                double cost = rigBuildCostCredits;
                if (cost <= 100d)
                {
                    if (mineOrderIndex <= 0) cost = 500d;
                    else if (mineOrderIndex == 1) cost = 950d;
                    else cost = System.Math.Round(1200d * System.Math.Pow(1.32d, mineOrderIndex - 2) / 50d) * 50d;
                }
                return new BigNumber(System.Math.Max(250d, cost));
            }
        }
        public BigNumber StoredOre => storedOre;
        public bool IsOvercharged => overchargeRemaining > 0.01f;
        public float OverchargeRemainingSeconds => overchargeRemaining;
        public bool IsStorageFull => false;

        public double UnitCreditValue => OreTier == 2
            ? ColonyBaseController.SilverCreditValue
            : (OreTier == 1 ? ColonyBaseController.SulfurCreditValue : ColonyBaseController.IronCreditValue);

        public double AutoCreditsPerSecond
        {
            get
            {
                if (!hasAutomatedRig) return 0d;
                double sellMult = ColonyBaseController.Instance != null ? ColonyBaseController.Instance.EffectiveCreditSellMultiplier : 1d;
                return ProductionPerSecond * UnitCreditValue * sellMult;
            }
        }

        public BigNumber MaxCapacity => config != null ? config.GetCapacityAtLevel(level) : new BigNumber(25);

        public double ProductionPerSecond
        {
            get
            {
                if (!hasAutomatedRig) return 0d;
                double baseRate = config != null ? config.GetRateAtLevel(level) : 2d;
                double speedMult = UpgradeManager.Instance != null ? UpgradeManager.Instance.MiningSpeedMultiplier : 1d;
                double charMult = CharacterManager.Instance != null ? CharacterManager.Instance.MiningYieldMultiplier : 1d;
                double researchMult = ResearchManager.Instance != null ? ResearchManager.Instance.MiningYieldMultiplier : 1d;
                double boostMult = IsOvercharged ? 2.0d : 1.0d;
                return baseRate * speedMult * charMult * researchMult * boostMult;
            }
        }

        public float FillRatio
        {
            get
            {
                double max = MaxCapacity.ToDouble();
                if (max <= 0d) return 0f;
                return Mathf.Clamp01((float)(storedOre.ToDouble() / max));
            }
        }

        public Vector3 HoverPosition => droneHoverPoint != null
            ? droneHoverPoint.position
            : transform.position + transform.up * 11.0f;

        public event Action<MiningStation> OnInventoryChanged;

        public void Initialize(BuildingConfigSO buildingConfig, ResourceDefinitionSO resource, int startLevel = 1, bool unlocked = true)
        {
            config = buildingConfig;
            resourceDefinition = resource;
            level = Mathf.Max(1, startLevel);
            isUnlocked = unlocked;
            storedOre = BigNumber.Zero;
            fractionalAccumulator = 0d;
            OnInventoryChanged?.Invoke(this);
        }

        private void OnEnable()
        {
            if (!RegisteredStations.Contains(this))
            {
                RegisteredStations.Add(this);
            }
        }

        private void OnDisable()
        {
            RegisteredStations.Remove(this);
        }

        private void Awake()
        {
            if (transform.localScale.sqrMagnitude > 0.001f)
            {
                restLocalScale = transform.localScale;
            }
            if (veinDepletion == null)
            {
                veinDepletion = GetComponent<OreVeinDepletion>();
            }
            if (drillArmTransform != null)
            {
                drillArmBaseLocalPos = drillArmTransform.localPosition;
                drillArmBaseCaptured = true;
            }
            SyncAutomatedRigVisual();
            SyncLockedBarrierVisual();
        }

        public void ConfigureProgression(int orderIdx, bool startUnlocked, double unlockCost, MiningStation prerequisite, GameObject lockedBarrierRoot = null)
        {
            mineOrderIndex = Mathf.Max(0, orderIdx);
            isUnlocked = startUnlocked;
            unlockCostCredits = System.Math.Max(0d, unlockCost);
            prerequisiteMine = prerequisite;
            if (lockedBarrierRoot != null) lockedBarrierVisualRoot = lockedBarrierRoot;
            SyncLockedBarrierVisual();
        }

        public bool CanUnlockWithCredits()
        {
            if (isUnlocked || !IsPrerequisiteMet || EconomyManager.Instance == null) return false;
            return EconomyManager.Instance.CanAfford(CurrencyType.GalacticCredits, UnlockCost);
        }

        public bool TryUnlockWithCredits()
        {
            if (isUnlocked || !IsPrerequisiteMet || EconomyManager.Instance == null) return false;
            BigNumber cost = UnlockCost;
            if (cost > BigNumber.Zero && !EconomyManager.Instance.TrySpend(CurrencyType.GalacticCredits, cost))
            {
                return false;
            }

            isUnlocked = true;
            SyncLockedBarrierVisual();
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
            Planets.PlanetManager.Instance?.NotifyPlanetDevelopmentChanged();
            return true;
        }

        public void SetUnlockedForRestore(bool unlocked)
        {
            isUnlocked = unlocked;
            if (!isUnlocked)
            {
                hasAutomatedRig = false;
                storedOre = BigNumber.Zero;
                fractionalAccumulator = 0d;
            }
            SyncAutomatedRigVisual();
            SyncLockedBarrierVisual();
            if (veinDepletion != null) veinDepletion.ResetFullIntegrity();
            OnInventoryChanged?.Invoke(this);
            Planets.PlanetManager.Instance?.NotifyPlanetDevelopmentChanged();
        }

        public void ConfigureVisualAnimators(
            Transform drillHead,
            Transform drillArm,
            Transform beaconGlow,
            GameObject rigRoot = null,
            bool startAutomated = false,
            double buildCost = 100d,
            Transform pulleyLeft = null,
            Transform pulleyRight = null,
            bool blenderAxes = false)
        {
            drillHeadTransform = drillHead;
            drillArmTransform = drillArm;
            beaconGlowTransform = beaconGlow;
            drillPulleyLeftTransform = pulleyLeft;
            drillPulleyRightTransform = pulleyRight;
            useBlenderAutoMinerAxes = blenderAxes;
            automatedRigVisualRoot = rigRoot;
            hasAutomatedRig = startAutomated;
            rigBuildCostCredits = System.Math.Max(25d, buildCost);
            if (drillArmTransform != null)
            {
                drillArmBaseLocalPos = drillArmTransform.localPosition;
                drillArmBaseCaptured = true;
            }
            if (beaconGlowTransform != null)
            {
                beaconBaseLocalScale = beaconGlowTransform.localScale;
                beaconBaseCaptured = true;
            }
            SyncAutomatedRigVisual();
            SyncLockedBarrierVisual();
        }

        public bool CanAffordAutomatedRig()
        {
            return isUnlocked
                && !hasAutomatedRig
                && EconomyManager.Instance != null
                && EconomyManager.Instance.CanAfford(CurrencyType.GalacticCredits, RigBuildCost);
        }

        public bool TryBuildAutomatedRig()
        {
            if (!isUnlocked || hasAutomatedRig || EconomyManager.Instance == null) return false;
            if (!EconomyManager.Instance.TrySpend(CurrencyType.GalacticCredits, RigBuildCost)) return false;

            hasAutomatedRig = true;
            SyncAutomatedRigVisual();
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
            Planets.PlanetManager.Instance?.NotifyPlanetDevelopmentChanged();
            return true;
        }

        public void SetAutomatedRigForRestore(bool built)
        {
            hasAutomatedRig = built;
            if (!hasAutomatedRig)
            {
                storedOre = BigNumber.Zero;
                fractionalAccumulator = 0d;
            }
            SyncAutomatedRigVisual();
            OnInventoryChanged?.Invoke(this);
            Planets.PlanetManager.Instance?.NotifyPlanetDevelopmentChanged();
        }

        /// <summary>
        /// Oyuncunun elindeki kazmayla madene fiziksel vuruşu: maden kilitliyse veya tükendiyse cevher vermez.
        /// Dengeli ilerleme için vuruş başına 1 cevher (yükseltmelerle kademeli artış) koparılır.
        /// </summary>
        public double ManualPickaxeHit(float powerMultiplier = 1f)
        {
            if (!isUnlocked) return 0d;
            if (veinDepletion != null && veinDepletion.IsDepleted) return 0d;

            TriggerPulse();
            double speedMult = UpgradeManager.Instance != null ? UpgradeManager.Instance.MiningSpeedMultiplier : 1d;
            double charMult = CharacterManager.Instance != null ? CharacterManager.Instance.MiningYieldMultiplier : 1d;
            double researchMult = ResearchManager.Instance != null ? ResearchManager.Instance.MiningYieldMultiplier : 1d;
            double exactYield = (1.0d + System.Math.Max(0d, (speedMult - 1d) * 0.60d)) * charMult * researchMult * System.Math.Max(1f, powerMultiplier);
            manualHitFraction += exactYield;
            double yield = System.Math.Max(1.0d, System.Math.Floor(manualHitFraction));
            manualHitFraction = System.Math.Max(0d, manualHitFraction - yield);

            if (veinDepletion != null)
            {
                float remainingBefore = veinDepletion.CurrentIntegrity;
                if (remainingBefore <= 0.001f) return 0d;
                yield = System.Math.Min(yield, System.Math.Max(1d, System.Math.Ceiling(remainingBefore)));
                veinDepletion.ConsumeAndGetYieldMultiplier((float)yield);
            }

            OnInventoryChanged?.Invoke(this);
            return yield;
        }

        private void SyncLockedBarrierVisual()
        {
            if (lockedBarrierVisualRoot == null)
            {
                Transform found = transform.Find("LockedBarrierVisual");
                if (found != null) lockedBarrierVisualRoot = found.gameObject;
            }
            if (lockedBarrierVisualRoot != null && lockedBarrierVisualRoot.activeSelf != !isUnlocked)
            {
                lockedBarrierVisualRoot.SetActive(!isUnlocked);
            }
        }

        private void SyncAutomatedRigVisual()
        {
            if (automatedRigVisualRoot == null)
            {
                Transform found = transform.Find("ExcavatorRig");
                if (found != null) automatedRigVisualRoot = found.gameObject;
            }
            if (automatedRigVisualRoot != null && automatedRigVisualRoot.activeSelf != hasAutomatedRig)
            {
                automatedRigVisualRoot.SetActive(hasAutomatedRig);
            }
        }

        private void Update()
        {
            UpdateScalePulse();
            if (hasAutomatedRig)
            {
                UpdateMechanicalRigAnimation();
            }
            if (overchargeRemaining > 0f)
            {
                overchargeRemaining = Mathf.Max(0f, overchargeRemaining - Time.deltaTime);
            }

            if (!isUnlocked || !hasAutomatedRig || config == null) return;
            if (veinDepletion != null && veinDepletion.IsDepleted) return;

            fractionalAccumulator += ProductionPerSecond * Time.deltaTime;
            if (fractionalAccumulator >= 1d)
            {
                double whole = Math.Floor(fractionalAccumulator);
                fractionalAccumulator -= whole;

                AutoSellMinedOre(whole);
                OnInventoryChanged?.Invoke(this);
            }
        }

        private void AutoSellMinedOre(double oreUnits)
        {
            if (oreUnits < 1d || EconomyManager.Instance == null) return;

            double sellMult = ColonyBaseController.Instance != null
                ? ColonyBaseController.Instance.EffectiveCreditSellMultiplier
                : 1d;
            double creditEarned = Math.Max(1d, Math.Round(oreUnits * UnitCreditValue * sellMult));
            EconomyManager.Instance.AddCurrency(CurrencyType.GalacticCredits, new BigNumber(creditEarned));

            // Şansa bağlı Araştırma Parçası (CrystalShards) düşüşü de otomatik bakiyeye eklenir
            int tier = OreTier;
            float perOreChance = tier == 2 ? 0.28f : (tier == 1 ? 0.16f : 0.08f);
            double chanceMult = (CharacterManager.Instance != null ? CharacterManager.Instance.CrystalShardMultiplier : 1d)
                              * (ResearchManager.Instance != null ? ResearchManager.Instance.SideCurrencyBonusMultiplier : 1d);
            float effectiveChance = Mathf.Clamp01((float)(perOreChance * chanceMult));

            int rollCount = Mathf.Clamp((int)oreUnits, 1, 8);
            int droppedParts = 0;
            for (int r = 0; r < rollCount; r++)
            {
                if (UnityEngine.Random.value <= effectiveChance)
                {
                    droppedParts += (tier == 2 ? 2 : 1);
                }
            }
            if (droppedParts > 0)
            {
                EconomyManager.Instance.AddCurrency(CurrencyType.CrystalShards, new BigNumber(droppedParts));
            }

            double silverSold = tier == 2 ? oreUnits : 0d;
            ColonyBaseController.Instance?.RecordAutomatedSale(oreUnits, silverSold, creditEarned);
            Planets.PlanetManager.Instance?.RecordMinedProgress(oreUnits, silverSold);
        }

        /// <summary>
        /// Otomatik kazıcı deposunda biriken tüm cevheri (en fazla maxAmount kadar) tek seferde çeker.
        /// </summary>
        public double CollectStoredOreDirect(double maxAmount)
        {
            if (!isUnlocked || !hasAutomatedRig || storedOre <= BigNumber.Zero || maxAmount <= 0.01d)
            {
                return 0d;
            }

            double available = Math.Floor(storedOre.ToDouble());
            if (available < 1d) return 0d;

            double taken = Math.Min(available, Math.Floor(maxAmount));
            if (taken < 1d) return 0d;

            storedOre = BigNumber.Max(BigNumber.Zero, storedOre - new BigNumber(taken));
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
            return taken;
        }

        /// <summary>
        /// Kazıcı drone'un bu açık madenden doğrudan bir parti cevher hasat etmesini sağlar.
        /// Önce otomatik kazıcı deposundan çeker, yetmezse damardan (rezerv uygunsa) hasat eder.
        /// </summary>
        public double HarvestForMiningDrone(double batchAmount)
        {
            if (!isUnlocked || batchAmount <= 0.01d) return 0d;

            double harvested = 0d;
            if (hasAutomatedRig && storedOre >= BigNumber.One)
            {
                harvested += CollectStoredOreDirect(batchAmount);
            }

            double remaining = batchAmount - harvested;
            if (remaining >= 1d && (veinDepletion == null || !veinDepletion.IsDepleted))
            {
                double fromVein = remaining;
                if (veinDepletion != null)
                {
                    float avail = veinDepletion.CurrentIntegrity;
                    fromVein = Math.Min(fromVein, Math.Max(0d, Math.Floor(avail)));
                    if (fromVein >= 1d)
                    {
                        veinDepletion.ConsumeAndGetYieldMultiplier((float)fromVein);
                    }
                }
                if (fromVein >= 1d)
                {
                    harvested += fromVein;
                    TriggerPulse();
                    OnInventoryChanged?.Invoke(this);
                }
            }

            return harvested;
        }

        /// <summary>
        /// Drone tarafından çağrılır; istasyondan en fazla maxAmount kadar ham cevher çeker.
        /// </summary>
        public BigNumber ExtractOre(BigNumber maxAmount)
        {
            if (!isUnlocked || storedOre <= BigNumber.Zero || maxAmount <= BigNumber.Zero)
            {
                return BigNumber.Zero;
            }

            BigNumber taken = BigNumber.Min(storedOre, maxAmount);
            storedOre -= taken;

            if (veinDepletion != null)
            {
                float yieldMult = veinDepletion.ConsumeAndGetYieldMultiplier((float)taken.ToDouble());
                if (yieldMult > 0f && yieldMult < 1f)
                {
                    taken = (taken * yieldMult).Floor();
                    if (taken <= BigNumber.Zero) taken = BigNumber.One;
                }
            }

            OnInventoryChanged?.Invoke(this);
            return taken;
        }

        public void SetLevel(int newLevel)
        {
            level = Mathf.Max(1, newLevel);
            OnInventoryChanged?.Invoke(this);
        }

        public void Unlock()
        {
            if (isUnlocked) return;
            isUnlocked = true;
            SyncLockedBarrierVisual();
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
        }

        public void ActivateOvercharge(float durationSeconds = 10f)
        {
            overchargeRemaining = Mathf.Max(overchargeRemaining, durationSeconds);
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
        }

        public (int count, BigNumber cost, bool canAfford) GetUpgradeQuote(int requestedCount)
        {
            double baseCost = config != null ? config.baseUpgradeCost : 25d;
            float growth = config != null ? config.costGrowthRate : 1.15f;
            BigNumber balance = EconomyManager.Instance != null
                ? EconomyManager.Instance.GetBalance(CurrencyType.GalacticCredits)
                : BigNumber.Zero;

            int count = requestedCount <= 0
                ? Mathf.Max(1, CostCalculator.GetMaxAffordableCount(baseCost, growth, level, balance))
                : requestedCount;

            BigNumber cost = CostCalculator.GetBulkCost(baseCost, growth, level, count);
            bool afford = balance >= cost;
            return (count, cost, afford);
        }

        public bool TryUpgrade(int requestedCount)
        {
            if (EconomyManager.Instance == null) return false;
            var quote = GetUpgradeQuote(requestedCount);
            if (!quote.canAfford || quote.count <= 0) return false;
            if (!EconomyManager.Instance.TrySpend(CurrencyType.GalacticCredits, quote.cost)) return false;

            level += quote.count;
            TriggerPulse();
            OnInventoryChanged?.Invoke(this);
            return true;
        }

        private void TriggerPulse()
        {
            pulseTimer = 0.22f;
        }

        private void UpdateScalePulse()
        {
            if (pulseTimer <= 0f) return;
            pulseTimer = Mathf.Max(0f, pulseTimer - Time.deltaTime);
            float t = 1f - (pulseTimer / 0.22f);
            float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.09f;
            float sy = 1f + Mathf.Sin(t * Mathf.PI) * 0.13f;
            transform.localScale = new Vector3(restLocalScale.x * s, restLocalScale.y * sy, restLocalScale.z * s);
            if (pulseTimer <= 0f) transform.localScale = restLocalScale;
        }

        private void UpdateMechanicalRigAnimation()
        {
            if (!isUnlocked) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool depleted = veinDepletion != null && veinDepletion.IsDepleted;
            float speedMult = IsOvercharged ? 2.2f : (depleted || IsStorageFull ? 0.25f : 1.0f);
            mechAnimPhase += dt * speedMult;

            if (drillHeadTransform != null)
            {
                if (useBlenderAutoMinerAxes)
                {
                    // Blender FBX yerel +Z ekseni dikey matkap burgusu eksenidir
                    drillHeadTransform.Rotate(Vector3.forward, 680f * speedMult * dt, Space.Self);
                }
                else
                {
                    drillHeadTransform.Rotate(Vector3.up, 420f * speedMult * dt, Space.Self);
                }
            }

            if (drillArmTransform != null)
            {
                if (!drillArmBaseCaptured)
                {
                    drillArmBaseLocalPos = drillArmTransform.localPosition;
                    drillArmBaseCaptured = true;
                }
                if (useBlenderAutoMinerAxes)
                {
                    // Matkap taşıyıcı araba ray üzerinde dikey (yerel +Z) inip çıkar + hafif darbe titreşimi
                    float stroke = Mathf.Sin(mechAnimPhase * 4.4f) * 0.13f;
                    float jackhammer = Mathf.Sin(mechAnimPhase * 32f) * 0.008f * speedMult;
                    drillArmTransform.localPosition = drillArmBaseLocalPos + new Vector3(0f, 0f, stroke + jackhammer);
                }
                else
                {
                    float plunge = Mathf.Sin(mechAnimPhase * 6.5f) * 0.06f;
                    drillArmTransform.localPosition = drillArmBaseLocalPos + new Vector3(0f, plunge, 0f);
                }
            }

            if (useBlenderAutoMinerAxes)
            {
                float pulleyVel = Mathf.Cos(mechAnimPhase * 4.4f) * 210f * speedMult * dt;
                if (drillPulleyLeftTransform != null) drillPulleyLeftTransform.Rotate(Vector3.right, pulleyVel, Space.Self);
                if (drillPulleyRightTransform != null) drillPulleyRightTransform.Rotate(Vector3.right, pulleyVel, Space.Self);
            }

            if (beaconGlowTransform != null)
            {
                if (!beaconBaseCaptured)
                {
                    beaconBaseLocalScale = beaconGlowTransform.localScale;
                    beaconBaseCaptured = true;
                }
                float s = 1f + Mathf.Sin(mechAnimPhase * 4.8f) * 0.14f;
                beaconGlowTransform.localScale = beaconBaseLocalScale * s;
            }
        }
    }
}
