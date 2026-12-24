using System;
using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.Planets;
using UnityEngine;

namespace AstroCore.Progression
{
    public readonly struct MissionDefinition
    {
        public readonly string StageTitle;
        public readonly string Description;
        public readonly double RewardCredits;
        public readonly double RewardShards;
        public readonly double RewardGold;
        public readonly double RewardFuel;

        public MissionDefinition(string stageTitle, string desc, double credits, double shards, double gold = 0d, double fuel = 0d)
        {
            StageTitle = stageTitle;
            Description = desc;
            RewardCredits = credits;
            RewardShards = shards;
            RewardGold = gold;
            RewardFuel = fuel;
        }
    }

    /// <summary>
    /// Aşama 1 -> Aşama 4 boyunca oyuncuyu yönlendiren 10 aşamalı kesintisiz Görev / Milestone zinciri.
    /// Her görev tamamlandığında Kredi + Kristal + Altın/Yakıt ödülü tek tuşla ([G] veya tıklama) alınabilir.
    /// </summary>
    public sealed class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        public static readonly MissionDefinition[] Missions =
        {
            new MissionDefinition("AŞAMA 1 (1/3) · İLK KAZI",          "Açık Bakır damarından 15 cevher kaz",                        40d,    2d,  0d,  0d),
            new MissionDefinition("AŞAMA 1 (2/3) · ÜSTE SATIŞ",        "Cevherleri üssün 4 Cam Silosunda sat (100 Kredi)",           60d,    3d,  0d,  0d),
            new MissionDefinition("AŞAMA 1 (3/3) · YENİ DAMAR",        "2. Maden Yatağını (Demir Cevheri) 300 Krediyle aç",         120d,    5d,  2d,  0d),
            new MissionDefinition("AŞAMA 2 (1/3) · İLK OTOMASYON",     "Bir madene ilk Otomatik Kazıcıyı kur (500 Kredi)",          200d,    8d,  3d,  0d),
            new MissionDefinition("AŞAMA 2 (2/3) · İLK AR-GE",         "AR-GE [T] menüsünden 1 teknoloji araştırması yap",          300d,   10d,  4d,  2d),
            new MissionDefinition("AŞAMA 2 (3/3) · DRONE HAZIRLIĞI",   "3 maden yatağı aç ve 2 otomatik kazıcı kur",                600d,   15d,  6d,  6d),
            new MissionDefinition("AŞAMA 3 (1/2) · İLK KAZICI DRONE",  "Drone Deposundan ilk Kazıcı Drone'u satın al (2.50K Cr)",  1200d,   20d,  8d,  8d),
            new MissionDefinition("AŞAMA 3 (2/2) · BÜYÜYEN KOLONİ",    "5 maden yatağı aç ve toplam 3 AR-GE seviyesi tamamla",     2500d,   35d, 12d, 12d),
            new MissionDefinition("AŞAMA 4 (1/2) · DRONE FİLOSU",      "2 Kazıcı Drone çalıştır ve gezegeni %50 tamamla",          5000d,   50d, 20d, 20d),
            new MissionDefinition("AŞAMA 4 (2/2) · GEZEGEN FETHİ",     "Kızıl Çölü %100 tamamlayıp Warp fırlatmasına hazırla",    15000d,  100d, 40d, 40d),
        };

        private int currentMissionIndex;
        private MiningStation[] cachedMines;

        public int CurrentMissionIndex => currentMissionIndex;
        public bool AllMissionsCompleted => currentMissionIndex >= Missions.Length;
        public MissionDefinition ActiveMission => Missions[Mathf.Clamp(currentMissionIndex, 0, Missions.Length - 1)];

        public event Action OnMissionStateChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void EvaluateCurrentMission(out float progressRatio, out string progressLabel, out bool isReadyToClaim)
        {
            if (AllMissionsCompleted)
            {
                progressRatio = 1f;
                progressLabel = "Tüm koloni görevleri tamamlandı! Galaksiyi keşfetmeye devam et!";
                isReadyToClaim = false;
                return;
            }

            GatherStats(out int unlockedMines, out int autoMines, out int drones, out int researchLvls, out int hits, out double soldCr, out float planetPct);

            switch (currentMissionIndex)
            {
                case 0:
                    progressRatio = Mathf.Clamp01(hits / 15f);
                    progressLabel = $"Bakır damarından cevher kaz ({Mathf.Min(hits, 15)}/15)";
                    isReadyToClaim = hits >= 15;
                    break;
                case 1:
                    progressRatio = Mathf.Clamp01((float)(soldCr / 100d));
                    progressLabel = $"Üssün 4 Cam Silosunda satış yap ({Math.Min(soldCr, 100d):0}/100 Cr)";
                    isReadyToClaim = soldCr >= 100d;
                    break;
                case 2:
                    progressRatio = Mathf.Clamp01((unlockedMines - 1f) / 1f);
                    progressLabel = $"Demir madenini 300 Krediyle aç ({unlockedMines}/2 damar)";
                    isReadyToClaim = unlockedMines >= 2;
                    break;
                case 3:
                    progressRatio = Mathf.Clamp01(autoMines / 1f);
                    progressLabel = $"İlk Otomatik Kazıcıyı kur ({autoMines}/1 kazıcı)";
                    isReadyToClaim = autoMines >= 1;
                    break;
                case 4:
                    progressRatio = Mathf.Clamp01(researchLvls / 1f);
                    progressLabel = $"AR-GE [T] menüsünden araştırma yap ({researchLvls}/1)";
                    isReadyToClaim = researchLvls >= 1;
                    break;
                case 5:
                    progressRatio = Mathf.Clamp01((Mathf.Min(unlockedMines, 3) / 3f + Mathf.Min(autoMines, 2) / 2f) * 0.5f);
                    progressLabel = $"Maden {Mathf.Min(unlockedMines, 3)}/3 · Otomatik Kazıcı {Mathf.Min(autoMines, 2)}/2";
                    isReadyToClaim = unlockedMines >= 3 && autoMines >= 2;
                    break;
                case 6:
                    progressRatio = Mathf.Clamp01(drones / 1f);
                    progressLabel = $"Drone Deposundan Kazıcı Drone al ({drones}/1 drone)";
                    isReadyToClaim = drones >= 1;
                    break;
                case 7:
                    progressRatio = Mathf.Clamp01((Mathf.Min(unlockedMines, 5) / 5f + Mathf.Min(researchLvls, 3) / 3f) * 0.5f);
                    progressLabel = $"Maden {Mathf.Min(unlockedMines, 5)}/5 · AR-GE {Mathf.Min(researchLvls, 3)}/3";
                    isReadyToClaim = unlockedMines >= 5 && researchLvls >= 3;
                    break;
                case 8:
                    progressRatio = Mathf.Clamp01((Mathf.Min(drones, 2) / 2f + Mathf.Min(planetPct, 50f) / 50f) * 0.5f);
                    progressLabel = $"Drone {Mathf.Min(drones, 2)}/2 · Gezegen %{Mathf.Min(planetPct, 50f):0}/50";
                    isReadyToClaim = drones >= 2 && planetPct >= 50f;
                    break;
                default:
                    progressRatio = Mathf.Clamp01(planetPct / 100f);
                    progressLabel = $"Gezegen tamamlama %{planetPct:0}/100";
                    isReadyToClaim = planetPct >= 99.5f;
                    break;
            }
        }

        public bool TryClaimCurrentReward()
        {
            if (AllMissionsCompleted || EconomyManager.Instance == null) return false;
            EvaluateCurrentMission(out _, out _, out bool ready);
            if (!ready) return false;

            MissionDefinition m = ActiveMission;
            if (m.RewardCredits > 0d) EconomyManager.Instance.AddCurrency(CurrencyType.GalacticCredits, new BigNumber(m.RewardCredits));
            if (m.RewardShards > 0d) EconomyManager.Instance.AddCurrency(CurrencyType.CrystalShards, new BigNumber(m.RewardShards));
            if (m.RewardGold > 0d) EconomyManager.Instance.AddCurrency(CurrencyType.GoldIngots, new BigNumber(m.RewardGold));
            if (m.RewardFuel > 0d) EconomyManager.Instance.AddCurrency(CurrencyType.PlasmaFuel, new BigNumber(m.RewardFuel));

            currentMissionIndex++;

            string rewardSummary = $"+{new BigNumber(m.RewardCredits).ToShortString()} Cr · +{m.RewardShards:0} Kr";
            if (m.RewardGold > 0d) rewardSummary += $" · +{m.RewardGold:0} Altın";
            if (m.RewardFuel > 0d) rewardSummary += $" · +{m.RewardFuel:0} Yakıt";

            ColonyBaseController.Instance?.ShowToast($"GÖREV ÖDÜLÜ ALINDI: {rewardSummary}!", new Color(0.26f, 1.00f, 0.62f));
            OnMissionStateChanged?.Invoke();
            return true;
        }

        public string GetActiveRewardText()
        {
            if (AllMissionsCompleted) return "";
            MissionDefinition m = ActiveMission;
            string s = $"+{new BigNumber(m.RewardCredits).ToShortString()} Cr · +{m.RewardShards:0} Kr";
            if (m.RewardGold > 0d) s += $" · +{m.RewardGold:0} Altın";
            if (m.RewardFuel > 0d) s += $" · +{m.RewardFuel:0} Yakıt";
            return s;
        }

        public void RestoreMissionIndex(int savedIdx)
        {
            currentMissionIndex = Mathf.Clamp(savedIdx, 0, Missions.Length);
            OnMissionStateChanged?.Invoke();
        }

        public void ResetMissions()
        {
            currentMissionIndex = 0;
            OnMissionStateChanged?.Invoke();
        }

        private void GatherStats(
            out int unlockedMines,
            out int autoMines,
            out int drones,
            out int researchLvls,
            out int hits,
            out double soldCr,
            out float planetPct)
        {
            if (cachedMines == null || cachedMines.Length == 0)
            {
                cachedMines = FindObjectsByType<MiningStation>();
            }

            unlockedMines = 0;
            autoMines = 0;
            if (cachedMines != null)
            {
                for (int i = 0; i < cachedMines.Length; i++)
                {
                    if (cachedMines[i] == null) continue;
                    if (cachedMines[i].IsUnlocked) unlockedMines++;
                    if (cachedMines[i].HasAutomatedRig) autoMines++;
                }
            }

            drones = DroneStorageDepot.Instance != null ? DroneStorageDepot.Instance.ActiveDroneCount : 0;
            researchLvls = ResearchManager.Instance != null ? ResearchManager.Instance.TotalResearchLevels : 0;
            hits = ColonyBaseController.Instance != null ? ColonyBaseController.Instance.TotalManualHits : 0;
            soldCr = ColonyBaseController.Instance != null ? ColonyBaseController.Instance.TotalPlayerSoldCredits : 0d;
            planetPct = PlanetManager.Instance != null
                ? PlanetManager.Instance.GetCompletionRatio(PlanetManager.Instance.ActivePlanetId) * 100f
                : 0f;
        }
    }
}
