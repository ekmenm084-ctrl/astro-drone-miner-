using System;
using System.Collections.Generic;
using AstroCore.Core;
using AstroCore.Drones;
using AstroCore.Economy;
using UnityEngine;

namespace AstroCore.Buildings
{
    /// <summary>
    /// Geç aşama parayla satın alınabilen Kazıcı Droneların (MiningDroneUnit) yönetildiği
    /// ve kazdıkları cevherleri oyuncunun tek tıkla çekebilmesi için ayrı depoladığı Drone Maden Deposu.
    /// </summary>
    public sealed class DroneStorageDepot : MonoBehaviour
    {
        public static DroneStorageDepot Instance { get; private set; }

        public const int RequiredUnlockedMines = 3;
        public const int RequiredAutomatedMines = 2;
        public const int MaxMiningDrones = 6;
        public const double FirstDroneCostCredits = 2500d;

        [Header("Referanslar ve Placeholder Model Bağlantıları")]
        [SerializeField] private MiningDroneUnit miningDronePrefab;
        [SerializeField] private Transform landingPadAnchor;
        [SerializeField] private Transform depotOreFillPile;
        [SerializeField] private Transform beaconSpinner;

        private readonly List<MiningDroneUnit> activeDrones = new List<MiningDroneUnit>(MaxMiningDrones);
        private MiningStation[] cachedMines;
        private double storedIronOre;
        private double storedSulfurOre;
        private double storedSilverOre;
        private float pulseTimer;
        private Vector3 restLocalScale = Vector3.one;
        private int rrMineCursor;

        public int ActiveDroneCount => activeDrones.Count;
        public double StoredIronOre => storedIronOre;
        public double StoredSulfurOre => storedSulfurOre;
        public double StoredSilverOre => storedSilverOre;
        public double TotalStoredOre => storedIronOre + storedSulfurOre + storedSilverOre;
        public double MaxStorageCapacity
        {
            get
            {
                double mult = Progression.ResearchManager.Instance != null
                    ? Progression.ResearchManager.Instance.DroneDepotCapacityMultiplier
                    : 1d;
                return Math.Round((160d + activeDrones.Count * 40d) * mult);
            }
        }
        public float FillRatio => Mathf.Clamp01((float)(TotalStoredOre / Math.Max(1d, MaxStorageCapacity)));
        public bool IsStorageFull => TotalStoredOre >= MaxStorageCapacity - 0.5d;

        public Vector3 LandingHoverWorldPosition => landingPadAnchor != null
            ? landingPadAnchor.position + transform.up * 5.5f
            : transform.position + transform.up * 8.5f;

        public BigNumber NextDroneCost
        {
            get
            {
                double cost = Math.Round(FirstDroneCostCredits * Math.Pow(2.15d, activeDrones.Count) / 100d) * 100d;
                return new BigNumber(Math.Max(FirstDroneCostCredits, cost));
            }
        }

        public event Action OnDepotStateChanged;

        private void Awake()
        {
            Instance = this;
            if (transform.localScale.sqrMagnitude > 0.001f)
            {
                restLocalScale = transform.localScale;
            }
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void WireReferences(MiningDroneUnit dronePrefab, Transform padAnchor, Transform orePile, Transform spinner)
        {
            miningDronePrefab = dronePrefab;
            landingPadAnchor = padAnchor;
            depotOreFillPile = orePile;
            beaconSpinner = spinner;
        }

        public void GetProgressionCounts(out int unlockedMines, out int automatedMines)
        {
            EnsureMinesCached();
            unlockedMines = 0;
            automatedMines = 0;
            if (cachedMines == null) return;

            for (int i = 0; i < cachedMines.Length; i++)
            {
                MiningStation m = cachedMines[i];
                if (m == null) continue;
                if (m.IsUnlocked) unlockedMines++;
                if (m.HasAutomatedRig) automatedMines++;
            }
        }

        public bool IsDroneTechUnlocked()
        {
            GetProgressionCounts(out int unlocked, out int automated);
            return unlocked >= RequiredUnlockedMines && automated >= RequiredAutomatedMines;
        }

        public bool CanBuyMiningDrone()
        {
            if (activeDrones.Count >= MaxMiningDrones) return false;
            if (!IsDroneTechUnlocked()) return false;
            if (EconomyManager.Instance == null) return false;
            return EconomyManager.Instance.CanAfford(CurrencyType.GalacticCredits, NextDroneCost);
        }

        public bool TryBuyMiningDrone()
        {
            if (!CanBuyMiningDrone()) return false;
            if (!EconomyManager.Instance.TrySpend(CurrencyType.GalacticCredits, NextDroneCost)) return false;

            SpawnMiningDrone();
            TriggerPulse();
            ColonyBaseController.Instance?.ShowToast(
                $"KAZICI DRONE #{activeDrones.Count} AKTİF! Kazdığı madenleri Drone Deposunda biriktirecek!",
                new Color(0.28f, 0.96f, 1.00f));
            OnDepotStateChanged?.Invoke();
            return true;
        }

        public void DepositFromDrone(MiningStation sourceMine, double amount)
        {
            if (amount <= 0.01d) return;
            double room = Math.Max(0d, MaxStorageCapacity - TotalStoredOre);
            double added = Math.Min(room, Math.Floor(amount));
            if (added < 1d) return;

            bool isSilver = sourceMine != null && ((sourceMine.Resource != null && (sourceMine.Resource.resourceId == "silver" || sourceMine.Resource.name.Contains("Silver"))) || sourceMine.name.Contains("Silver") || sourceMine.name.Contains("Gumus"));
            bool isSulfur = !isSilver && sourceMine != null && ((sourceMine.Resource != null && (sourceMine.Resource.resourceId == "sulfur" || sourceMine.Resource.name.Contains("Sulfur"))) || sourceMine.name.Contains("Sulfur") || sourceMine.name.Contains("Kukurt"));

            if (isSilver) storedSilverOre += added;
            else if (isSulfur) storedSulfurOre += added;
            else storedIronOre += added;

            TriggerPulse();
            OnDepotStateChanged?.Invoke();
        }

        /// <summary>
        /// Oyuncu Drone Deposuna tek tıkla bastığında biriken tüm cevheri çantasına (kapasite kadar) çeker.
        /// </summary>
        public double TryCollectIntoPlayerBackpack()
        {
            var baseCtrl = ColonyBaseController.Instance;
            if (baseCtrl == null) return 0d;

            if (TotalStoredOre < 1d)
            {
                if (activeDrones.Count == 0)
                {
                    GetProgressionCounts(out int unlocked, out int automated);
                    if (!IsDroneTechUnlocked())
                    {
                        baseCtrl.ShowToast(
                            $"DRONE DEPOSU KİLİTLİ! Önce {RequiredUnlockedMines} maden aç ({unlocked}/{RequiredUnlockedMines}) ve {RequiredAutomatedMines} otomatik kazıcı kur ({automated}/{RequiredAutomatedMines})!",
                            new Color(1.00f, 0.68f, 0.22f));
                    }
                    else
                    {
                        baseCtrl.ShowToast(
                            $"Henüz kazıcı drone yok — [F] veya karta tıklayıp {NextDroneCost.ToShortString()} Kredi ile drone satın al!",
                            new Color(0.32f, 0.92f, 1.00f));
                    }
                }
                else
                {
                    baseCtrl.ShowToast("Drone Deposu şu an boş — Kazıcı dronelar cevher getiriyor!", new Color(0.70f, 0.85f, 0.96f));
                }
                return 0d;
            }

            double taken = baseCtrl.CollectFromExternalDepot(
                storedIronOre,
                storedSulfurOre,
                storedSilverOre,
                out double tIron,
                out double tSulfur,
                out double tSilver);

            if (taken >= 1d)
            {
                storedIronOre = Math.Max(0d, storedIronOre - tIron);
                storedSulfurOre = Math.Max(0d, storedSulfurOre - tSulfur);
                storedSilverOre = Math.Max(0d, storedSilverOre - tSilver);
                TriggerPulse();
                OnDepotStateChanged?.Invoke();
            }
            return taken;
        }

        public MiningStation SelectMineForDrone(MiningDroneUnit requester)
        {
            EnsureMinesCached();
            if (cachedMines == null || cachedMines.Length == 0) return null;

            int len = cachedMines.Length;
            MiningStation fallback = null;
            for (int step = 0; step < len; step++)
            {
                int idx = (rrMineCursor + step) % len;
                MiningStation m = cachedMines[idx];
                if (m == null || !m.IsUnlocked) continue;

                bool hasWork = (m.HasAutomatedRig && m.StoredOre.ToDouble() >= 1d) || !m.IsVeinDepleted;
                if (hasWork)
                {
                    rrMineCursor = (idx + 1) % len;
                    return m;
                }
                if (fallback == null) fallback = m;
            }
            return fallback;
        }

        public void RestoreDronesAndStorage(int droneCount, double iron, double sulfur, double silver)
        {
            for (int i = activeDrones.Count - 1; i >= 0; i--)
            {
                if (activeDrones[i] != null) Destroy(activeDrones[i].gameObject);
            }
            activeDrones.Clear();

            storedIronOre = Math.Max(0d, iron);
            storedSulfurOre = Math.Max(0d, sulfur);
            storedSilverOre = Math.Max(0d, silver);

            int clamped = Mathf.Clamp(droneCount, 0, MaxMiningDrones);
            for (int i = 0; i < clamped; i++)
            {
                SpawnMiningDrone();
            }
            OnDepotStateChanged?.Invoke();
        }

        public void ResetDepotProgress()
        {
            RestoreDronesAndStorage(0, 0d, 0d, 0d);
        }

        private void SpawnMiningDrone()
        {
            if (miningDronePrefab == null) return;

            float angle = activeDrones.Count * 60f * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.8f;
            Vector3 spawnPos = LandingHoverWorldPosition + offset;

            MiningDroneUnit drone = Instantiate(miningDronePrefab, spawnPos, Quaternion.identity, transform.parent);
            drone.name = $"MiningDrone_{activeDrones.Count + 1:00}";
            drone.BindDepot(this, activeDrones.Count);
            activeDrones.Add(drone);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (beaconSpinner != null)
            {
                float speed = activeDrones.Count > 0 ? 110f : 25f;
                beaconSpinner.Rotate(Vector3.up, speed * dt, Space.Self);
            }

            if (depotOreFillPile != null)
            {
                bool hasOre = TotalStoredOre >= 0.5d;
                if (depotOreFillPile.gameObject.activeSelf != hasOre)
                {
                    depotOreFillPile.gameObject.SetActive(hasOre);
                }
                if (hasOre)
                {
                    float targetY = Mathf.Lerp(0.18f, 1.05f, FillRatio);
                    Vector3 cur = depotOreFillPile.localScale;
                    depotOreFillPile.localScale = new Vector3(cur.x, Mathf.Lerp(cur.y, targetY, dt * 6f), cur.z);
                }
            }

            if (pulseTimer > 0f)
            {
                pulseTimer = Mathf.Max(0f, pulseTimer - dt);
                float t = 1f - (pulseTimer / 0.22f);
                float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.06f;
                transform.localScale = new Vector3(restLocalScale.x * s, restLocalScale.y * (1f + Mathf.Sin(t * Mathf.PI) * 0.09f), restLocalScale.z * s);
                if (pulseTimer <= 0f) transform.localScale = restLocalScale;
            }
        }

        private void TriggerPulse()
        {
            pulseTimer = 0.22f;
        }

        private void EnsureMinesCached()
        {
            if (cachedMines == null || cachedMines.Length == 0)
            {
                cachedMines = FindObjectsByType<MiningStation>();
            }
        }
    }
}
