using System;
using System.Collections.Generic;
using System.IO;
using AstroCore.Buildings;
using AstroCore.Characters;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.Planets;
using AstroCore.Progression;
using AstroCore.Rewards;
using UnityEngine;

namespace AstroCore.SaveSystem
{
    [Serializable]
    public sealed class GameSettingsData
    {
        public float musicVolume = 0.7f;
        public float sfxVolume = 0.85f;
        public bool hapticsEnabled = true;
        public bool notificationsEnabled = true;
        public bool batterySaverEnabled = false;
        public int qualityLevel = 2; // 0: LOW, 1: MEDIUM, 2: HIGH (Varsayılan HIGH)
        public string languageCode = "EN";
    }

    [Serializable]
    public sealed class GameSaveData
    {
        public int saveVersion = 7;
        public long lastSaveUtcTicks;

        // Ekonomi
        public double creditsMantissa = 0d;
        public int creditsExponent = 0;
        public double shardsMantissa = 0d;
        public int shardsExponent = 0;
        public double fuelMantissa = 0d;
        public int fuelExponent = 0;
        public double goldMantissa = 0d;
        public int goldExponent = 0;

        // Yükseltmeler ve Bina Seviyeleri
        public int miningSpeedLevel = 1;
        public int cargoCapacityLevel = 1;
        public int droneHangarLevel = 0;
        public int flightThrustersLevel = 1;
        public int mine01Level = 1;
        public int mine02Level = 1;
        public int refineryLevel = 1;
        public int launchpadLevel = 1;
        public List<string> automatedMineNames = new List<string>();
        public List<string> unlockedMineNames = new List<string>();
        public List<string> mineLevelNames = new List<string>();
        public List<int> mineLevels = new List<int>();
        public int purchasedMiningDrones;
        public double depotIronOre;
        public double depotSulfurOre;
        public double depotSilverOre;
        public bool isWarpRocketUnlocked;
        public double carriedIronOre;
        public double carriedSulfurOre;
        public double carriedSilverOre;
        public double storedIronOre;
        public double storedSulfurOre;
        public double storedSilverOre;
        public int siloStorageLevel = 1;
        public int totalManualHits;
        public double totalPlayerDepositedOre;
        public double totalSoldAllOre;
        public double totalSoldSilverOre;
        public double totalSoldCredits;

        // AR-GE Araştırmaları ve Görev Zinciri
        public int[] researchLevels = new int[6];
        public int currentMissionIndex;

        // Gezegen İlerlemesi ve Seçili 3D Karakter
        public string activePlanetId = "DESERT-01";
        public string selectedCharacterId = "Commander";
        public List<PlanetRuntimeProgress> planetProgress = new List<PlanetRuntimeProgress>();

        // Günlük Ödül (DAY 1 & DAY 2 alınmış, DAY 3 TODAY hazır olarak başlar)
        public int dailyClaimedCount = 2;
        public string lastDailyClaimDateUtc = string.Empty;

        // Ayarlar
        public GameSettingsData settings = new GameSettingsData();
    }

    /// <summary>
    /// Yedekli JSON Save/Load ve Çevrimdışı Kazanç yöneticisi.
    /// </summary>
    public sealed class SaveManager : MonoBehaviour
    {
        public static SaveManager Instance { get; private set; }

        private const int CurrentSaveVersion = 7;
        private const string SaveFileName = "astrocore_save.json";
        private const float AutoSaveIntervalSeconds = 20f;

        private string SaveFilePath => Path.Combine(Application.persistentDataPath, SaveFileName);
        private float autoSaveTimer;

        public GameSettingsData Settings { get; private set; } = new GameSettingsData();
        public OfflineRewardResult PendingOfflineReward { get; private set; }
        public bool HasSaveFile => File.Exists(SaveFilePath);

        public event Action<OfflineRewardResult> OnOfflineRewardReady;

        public bool ReloadSavedGameFromDisk()
        {
            if (!File.Exists(SaveFilePath)) return false;
            LoadOrInitialize();
            return true;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            LoadOrInitialize();
        }

        private void Update()
        {
            autoSaveTimer += Time.deltaTime;
            if (autoSaveTimer >= AutoSaveIntervalSeconds)
            {
                autoSaveTimer = 0f;
                SaveNow();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) SaveNow();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SaveNow();
        }

        private void OnApplicationQuit()
        {
            SaveNow();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public bool SaveNowWithToast()
        {
            bool ok = SaveNow();
            if (ok)
            {
                ColonyBaseController.Instance?.ShowToast(
                    "OYUN KAYDEDİLDİ! Tüm ilerlemen güvende.",
                    new Color(0.24f, 1.00f, 0.62f));
            }
            return ok;
        }

        public bool SaveNow()
        {
            var data = new GameSaveData
            {
                lastSaveUtcTicks = DateTime.UtcNow.Ticks,
                settings = Settings
            };

            if (EconomyManager.Instance != null)
            {
                BigNumber cr = EconomyManager.Instance.GetBalance(CurrencyType.GalacticCredits);
                BigNumber sh = EconomyManager.Instance.GetBalance(CurrencyType.CrystalShards);
                BigNumber fu = EconomyManager.Instance.GetBalance(CurrencyType.PlasmaFuel);
                BigNumber go = EconomyManager.Instance.GetBalance(CurrencyType.GoldIngots);

                data.creditsMantissa = cr.Mantissa; data.creditsExponent = cr.Exponent;
                data.shardsMantissa = sh.Mantissa; data.shardsExponent = sh.Exponent;
                data.fuelMantissa = fu.Mantissa; data.fuelExponent = fu.Exponent;
                data.goldMantissa = go.Mantissa; data.goldExponent = go.Exponent;
            }

            if (UpgradeManager.Instance != null)
            {
                data.miningSpeedLevel = UpgradeManager.Instance.GetLevel(UpgradeCategory.MiningSpeed);
                data.cargoCapacityLevel = UpgradeManager.Instance.GetLevel(UpgradeCategory.CargoCapacity);
                data.droneHangarLevel = UpgradeManager.Instance.GetLevel(UpgradeCategory.DroneHangar);
                data.flightThrustersLevel = UpgradeManager.Instance.GetLevel(UpgradeCategory.FlightThrusters);
            }

            CaptureBuildingLevels(data);

            if (PlanetManager.Instance != null)
            {
                data.activePlanetId = PlanetManager.Instance.ActivePlanetId;
                data.planetProgress = PlanetManager.Instance.ExportProgressSnapshot();
            }

            if (CharacterManager.Instance != null)
            {
                data.selectedCharacterId = CharacterManager.Instance.SelectedCharacterId;
            }

            if (RewardService.Instance != null)
            {
                data.dailyClaimedCount = RewardService.Instance.ClaimedDaysCount;
                data.lastDailyClaimDateUtc = RewardService.Instance.LastClaimDateUtc;
            }

            if (ResearchManager.Instance != null)
            {
                data.researchLevels = ResearchManager.Instance.ExportLevels();
            }

            if (MissionManager.Instance != null)
            {
                data.currentMissionIndex = MissionManager.Instance.CurrentMissionIndex;
            }

            if (ColonyBaseController.Instance != null)
            {
                var bc = ColonyBaseController.Instance;
                data.carriedIronOre = bc.CarriedIronOre;
                data.carriedSulfurOre = bc.CarriedSulfurOre;
                data.carriedSilverOre = bc.CarriedSilverOre;
                data.storedIronOre = bc.StoredIronOre;
                data.storedSulfurOre = bc.StoredSulfurOre;
                data.storedSilverOre = bc.StoredSilverOre;
                data.siloStorageLevel = bc.SiloStorageLevel;
                data.totalManualHits = bc.TotalManualHits;
                data.totalPlayerDepositedOre = bc.TotalPlayerDepositedOre;
                data.totalSoldAllOre = bc.TotalSoldAllOre;
                data.totalSoldSilverOre = bc.TotalSoldSilverOre;
                data.totalSoldCredits = bc.TotalPlayerSoldCredits;
            }

            try
            {
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(SaveFilePath, json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Kayıt yazılamadı: {ex.Message}");
                return false;
            }
        }

        public void LoadOrInitialize()
        {
            if (!File.Exists(SaveFilePath))
            {
                ApplySettings(Settings);
                return;
            }

            try
            {
                string json = File.ReadAllText(SaveFilePath);
                GameSaveData data = JsonUtility.FromJson<GameSaveData>(json);
                if (data == null || data.saveVersion < CurrentSaveVersion)
                {
                    // Eski sürümden kalan varlıkları/ilerlemeyi temiz sıfırlama ile yeni sürüme geçir
                    ResetAllProgress();
                    ApplySettings(Settings);
                    SaveNow();
                    return;
                }

                if (EconomyManager.Instance != null)
                {
                    EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GalacticCredits, new BigNumber(data.creditsMantissa, data.creditsExponent));
                    EconomyManager.Instance.SetBalanceForRestore(CurrencyType.CrystalShards, new BigNumber(data.shardsMantissa, data.shardsExponent));
                    EconomyManager.Instance.SetBalanceForRestore(CurrencyType.PlasmaFuel, new BigNumber(data.fuelMantissa, data.fuelExponent));
                    EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GoldIngots, new BigNumber(data.goldMantissa, data.goldExponent));
                }

                if (UpgradeManager.Instance != null)
                {
                    UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.MiningSpeed, data.miningSpeedLevel);
                    UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.CargoCapacity, data.cargoCapacityLevel);
                    UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.DroneHangar, Mathf.Max(0, data.droneHangarLevel));
                    UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.FlightThrusters, Mathf.Max(1, data.flightThrustersLevel));
                }

                RestoreBuildingLevels(data);

                if (PlanetManager.Instance != null)
                {
                    PlanetManager.Instance.RestoreProgress(data.activePlanetId, data.planetProgress);
                }

                if (CharacterManager.Instance != null && !string.IsNullOrEmpty(data.selectedCharacterId))
                {
                    CharacterManager.Instance.RestoreSelectedCharacter(data.selectedCharacterId);
                }

                if (RewardService.Instance != null)
                {
                    RewardService.Instance.RestoreDailyState(data.dailyClaimedCount, data.lastDailyClaimDateUtc);
                }

                if (ResearchManager.Instance != null)
                {
                    ResearchManager.Instance.RestoreLevels(data.researchLevels);
                }

                if (MissionManager.Instance != null)
                {
                    MissionManager.Instance.RestoreMissionIndex(data.currentMissionIndex);
                }

                if (ColonyBaseController.Instance != null)
                {
                    ColonyBaseController.Instance.RestoreFullBaseState(
                        data.carriedIronOre, data.carriedSulfurOre, data.carriedSilverOre,
                        data.storedIronOre, data.storedSulfurOre, data.storedSilverOre,
                        Mathf.Max(1, data.siloStorageLevel), data.totalManualHits, data.totalPlayerDepositedOre,
                        data.totalSoldAllOre, data.totalSoldSilverOre, data.totalSoldCredits);
                }

                if (data.settings != null)
                {
                    Settings = data.settings;
                    ApplySettings(Settings);
                }

                // Çevrimdışı kazanç yalnızca en az bir otomatik kazıcı kurulmuşsa hesaplanır
                int autoCount = data.automatedMineNames != null ? data.automatedMineNames.Count : 0;
                if (autoCount > 0)
                {
                    double estRate = autoCount * 2.5d * (UpgradeManager.Instance != null ? UpgradeManager.Instance.MiningSpeedMultiplier : 1d);
                    double mult = PlanetManager.Instance != null && PlanetManager.Instance.ActivePlanet != null
                        ? PlanetManager.Instance.ActivePlanet.incomeMultiplier
                        : 1d;

                    PendingOfflineReward = OfflineEarningsCalculator.Calculate(data.lastSaveUtcTicks, DateTime.UtcNow, estRate, mult);
                    if (PendingOfflineReward.ShouldShowPopup)
                    {
                        OnOfflineRewardReady?.Invoke(PendingOfflineReward);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Kayıt okunamadı: {ex.Message}");
            }
        }

        public void ClaimPendingOfflineReward()
        {
            if (!PendingOfflineReward.ShouldShowPopup || EconomyManager.Instance == null) return;

            EconomyManager.Instance.AddCurrency(CurrencyType.GalacticCredits, PendingOfflineReward.EarnedCredits);
            if (PendingOfflineReward.EarnedShards > BigNumber.Zero)
            {
                EconomyManager.Instance.AddCurrency(CurrencyType.CrystalShards, PendingOfflineReward.EarnedShards);
            }
            PendingOfflineReward = default;
            SaveNow();
        }

        public void ApplySettings(GameSettingsData s)
        {
            if (s == null) return;
            Settings = s;
            QualitySettings.SetQualityLevel(Mathf.Clamp(s.qualityLevel, 0, Mathf.Max(0, QualitySettings.names.Length - 1)), true);
            Application.targetFrameRate = s.batterySaverEnabled ? 30 : 60;
        }

        public void ResetAllProgress()
        {
            if (File.Exists(SaveFilePath))
            {
                File.Delete(SaveFilePath);
            }

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GalacticCredits, BigNumber.Zero);
                EconomyManager.Instance.SetBalanceForRestore(CurrencyType.CrystalShards, BigNumber.Zero);
                EconomyManager.Instance.SetBalanceForRestore(CurrencyType.PlasmaFuel, BigNumber.Zero);
                EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GoldIngots, BigNumber.Zero);
            }

            if (ColonyBaseController.Instance != null)
            {
                ColonyBaseController.Instance.ResetOres();
            }

            if (DroneStorageDepot.Instance != null)
            {
                DroneStorageDepot.Instance.ResetDepotProgress();
            }

            if (PlanetManager.Instance != null)
            {
                PlanetManager.Instance.ResetAllProgress();
            }

            if (ResearchManager.Instance != null)
            {
                ResearchManager.Instance.ResetAllResearch();
            }

            if (MissionManager.Instance != null)
            {
                MissionManager.Instance.ResetMissions();
            }

            if (UpgradeManager.Instance != null)
            {
                UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.MiningSpeed, 1);
                UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.CargoCapacity, 1);
                UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.DroneHangar, 0);
                UpgradeManager.Instance.SetLevelForRestore(UpgradeCategory.FlightThrusters, 1);
            }

            MiningStation[] mines = FindObjectsByType<MiningStation>(FindObjectsSortMode.None);
            for (int i = 0; i < mines.Length; i++)
            {
                if (mines[i] != null)
                {
                    bool isStarter = mines[i].MineOrderIndex == 0 || mines[i].name == "MiningStation_01_Iron";
                    mines[i].SetUnlockedForRestore(isStarter);
                    mines[i].SetAutomatedRigForRestore(false);
                    mines[i].SetLevel(1);
                }
            }

            LaunchpadStation padReset = FindAnyObjectByType<LaunchpadStation>();
            if (padReset != null) padReset.SetWarpRocketUnlockedForRestore(false);
        }

        private static void CaptureBuildingLevels(GameSaveData data)
        {
            data.automatedMineNames.Clear();
            data.unlockedMineNames.Clear();
            data.mineLevelNames.Clear();
            data.mineLevels.Clear();
            MiningStation[] mines = FindObjectsByType<MiningStation>(FindObjectsSortMode.None);
            for (int i = 0; i < mines.Length; i++)
            {
                if (mines[i].IsUnlocked)
                {
                    data.unlockedMineNames.Add(mines[i].name);
                }
                if (mines[i].HasAutomatedRig)
                {
                    data.automatedMineNames.Add(mines[i].name);
                }
                data.mineLevelNames.Add(mines[i].name);
                data.mineLevels.Add(mines[i].Level);

                if (mines[i].name.Contains("02") || mines[i].transform.position.x > 0f)
                    data.mine02Level = mines[i].Level;
                else
                    data.mine01Level = mines[i].Level;
            }

            RefineryStation refSt = FindAnyObjectByType<RefineryStation>();
            if (refSt != null) data.refineryLevel = refSt.Level;

            LaunchpadStation padSt = FindAnyObjectByType<LaunchpadStation>();
            if (padSt != null)
            {
                data.launchpadLevel = padSt.Level;
                data.isWarpRocketUnlocked = padSt.IsWarpRocketUnlocked;
            }

            DroneStorageDepot depot = DroneStorageDepot.Instance != null ? DroneStorageDepot.Instance : FindAnyObjectByType<DroneStorageDepot>();
            if (depot != null)
            {
                data.purchasedMiningDrones = depot.ActiveDroneCount;
                data.depotIronOre = depot.StoredIronOre;
                data.depotSulfurOre = depot.StoredSulfurOre;
                data.depotSilverOre = depot.StoredSilverOre;
            }
        }

        private static void RestoreBuildingLevels(GameSaveData data)
        {
            var autoSet = new HashSet<string>(data.automatedMineNames ?? new List<string>());
            var unlockSet = new HashSet<string>(data.unlockedMineNames ?? new List<string>());
            var levelMap = new Dictionary<string, int>();
            if (data.mineLevelNames != null && data.mineLevels != null)
            {
                int cnt = Math.Min(data.mineLevelNames.Count, data.mineLevels.Count);
                for (int i = 0; i < cnt; i++)
                {
                    if (!string.IsNullOrEmpty(data.mineLevelNames[i]))
                        levelMap[data.mineLevelNames[i]] = Mathf.Max(1, data.mineLevels[i]);
                }
            }
            MiningStation[] mines = FindObjectsByType<MiningStation>(FindObjectsSortMode.None);
            for (int i = 0; i < mines.Length; i++)
            {
                bool isStarter = mines[i].MineOrderIndex == 0 || mines[i].name == "MiningStation_01_Iron";
                bool unlocked = isStarter || unlockSet.Contains(mines[i].name);
                mines[i].SetUnlockedForRestore(unlocked);
                mines[i].SetAutomatedRigForRestore(unlocked && autoSet.Contains(mines[i].name));

                if (levelMap.TryGetValue(mines[i].name, out int savedLvl))
                    mines[i].SetLevel(savedLvl);
                else if (mines[i].name.Contains("02") || mines[i].transform.position.x > 0f)
                    mines[i].SetLevel(Mathf.Max(1, data.mine02Level));
                else
                    mines[i].SetLevel(Mathf.Max(1, data.mine01Level));
            }

            RefineryStation refSt = FindAnyObjectByType<RefineryStation>();
            if (refSt != null) refSt.SetLevel(Mathf.Max(1, data.refineryLevel));

            LaunchpadStation padSt = FindAnyObjectByType<LaunchpadStation>();
            if (padSt != null)
            {
                padSt.SetLevel(Mathf.Max(1, data.launchpadLevel));
                padSt.SetWarpRocketUnlockedForRestore(data.isWarpRocketUnlocked);
            }

            DroneStorageDepot depot = DroneStorageDepot.Instance != null ? DroneStorageDepot.Instance : FindAnyObjectByType<DroneStorageDepot>();
            if (depot != null)
            {
                depot.RestoreDronesAndStorage(data.purchasedMiningDrones, data.depotIronOre, data.depotSulfurOre, data.depotSilverOre);
            }
        }
    }
}
