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
            new MissionDefinition("AŞAMA 1 (1/3) · İLK DEMİR KAZISI",  "Açık Demir madeninden 15 cevher kaz (2 Cr/adet)",             30d,    2d,  0d,  0d),
            new MissionDefinition("AŞAMA 1 (2/3) · ÜSTE SATIŞ",        "Demir cevherlerini üssün 4 Cam Silosunda sat (80 Kredi)",     50d,    3d,  0d,  0d),
            new MissionDefinition("AŞAMA 1 (3/3) · 2. DEMİR YATAĞI",   "2. Demir Madenini 160 Krediyle aç",                          100d,    5d,  1d,  0d),
            new MissionDefinition("AŞAMA 2 (1/3) · İLK OTOMASYON",     "Bir madene ilk Otomatik Kazıcıyı kur (300 Kredi)",           180d,    8d,  2d,  0d),
            new MissionDefinition("AŞAMA 2 (2/3) · KÜKÜRT KEŞFİ",      "5. maden olan ilk Kükürt Madenini aç (8 Cr/adet)",           450d,   12d,  4d,  4d),
            new MissionDefinition("AŞAMA 2 (3/3) · AR-GE & OTOMASYON", "1 AR-GE yap ve 4 otomatik kazıcı kur",                       800d,   16d,  6d,  6d),
            new MissionDefinition("AŞAMA 3 (1/2) · GÜMÜŞ KEŞFİ",       "8. maden olan nadir Gümüş Madenini aç (22 Cr/adet)",        1800d,   25d, 10d,  8d),
            new MissionDefinition("AŞAMA 3 (2/2) · GÜMÜŞ KAZIMI",      "Tüm 10 madeni aç ve 150 Gümüş sat",                         3500d,   40d, 16d, 14d),
            new MissionDefinition("AŞAMA 4 (1/2) · TAM OTOMASYON",     "Tüm 10 madene otomasyon kur ve haritayı %100 bitir",        8000d,   60d, 25d, 25d),
            new MissionDefinition("AŞAMA 4 (2/2) · GEÇİŞ ROKETİ",      "Geçiş Roketini 25.0K Krediyle açıp sonraki gezegene uç",   20000d,  120d, 50d, 50d),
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

            GatherStats(out int unlockedMines, out int autoMines, out int drones, out int researchLvls, out int hits, out double soldCr, out double soldSilver, out float planetPct, out bool rocketUnlocked);

            switch (currentMissionIndex)
            {
                case 0:
                    progressRatio = Mathf.Clamp01(hits / 15f);
                    progressLabel = $"Demir madeninden cevher kaz ({Mathf.Min(hits, 15)}/15)";
                    isReadyToClaim = hits >= 15;
                    break;
                case 1:
                    progressRatio = Mathf.Clamp01((float)(soldCr / 80d));
                    progressLabel = $"Üssün 4 Cam Silosunda Demir sat ({Math.Min(soldCr, 80d):0}/80 Cr)";
                    isReadyToClaim = soldCr >= 80d;
                    break;
                case 2:
                    progressRatio = Mathf.Clamp01((unlockedMines - 1f) / 1f);
                    progressLabel = $"2. Demir Madenini 160 Krediyle aç ({unlockedMines}/2)";
                    isReadyToClaim = unlockedMines >= 2;
                    break;
                case 3:
                    progressRatio = Mathf.Clamp01(autoMines / 1f);
                    progressLabel = $"İlk Otomatik Kazıcıyı kur ({autoMines}/1)";
                    isReadyToClaim = autoMines >= 1;
                    break;
                case 4:
                    progressRatio = Mathf.Clamp01(unlockedMines / 5f);
                    progressLabel = $"İlk Kükürt Madenine ulaş ve aç ({Mathf.Min(unlockedMines, 5)}/5 maden)";
                    isReadyToClaim = unlockedMines >= 5;
                    break;
                case 5:
                    progressRatio = Mathf.Clamp01((Mathf.Min(researchLvls, 1) + Mathf.Min(autoMines, 4) / 4f) * 0.5f);
                    progressLabel = $"AR-GE {Mathf.Min(researchLvls, 1)}/1 · Otomasyon {Mathf.Min(autoMines, 4)}/4";
                    isReadyToClaim = researchLvls >= 1 && autoMines >= 4;
                    break;
                case 6:
                    progressRatio = Mathf.Clamp01(unlockedMines / 8f);
                    progressLabel = $"İlk Gümüş Madenine ulaş ve aç ({Mathf.Min(unlockedMines, 8)}/8 maden)";
                    isReadyToClaim = unlockedMines >= 8;
                    break;
                case 7:
                    progressRatio = Mathf.Clamp01((Mathf.Min(unlockedMines, 10) / 10f + Mathf.Min((float)soldSilver, 150f) / 150f) * 0.5f);
                    progressLabel = $"Maden {Mathf.Min(unlockedMines, 10)}/10 · Gümüş {Math.Min(soldSilver, 150d):0}/150";
                    isReadyToClaim = unlockedMines >= 10 && soldSilver >= 150d;
                    break;
                case 8:
                    progressRatio = Mathf.Clamp01((Mathf.Min(autoMines, 10) / 10f + Mathf.Min(planetPct, 100f) / 100f) * 0.5f);
                    progressLabel = $"Otomasyon {Mathf.Min(autoMines, 10)}/10 · Harita %{planetPct:0}/100";
                    isReadyToClaim = autoMines >= 10 && planetPct >= 99.5f;
                    break;
                default:
                    progressRatio = rocketUnlocked ? 1f : Mathf.Clamp01(planetPct / 100f);
                    progressLabel = rocketUnlocked ? "Geçiş Roketi açıldı!" : $"Harita %{planetPct:0} · Roketi 25.0K Cr ile aç";
                    isReadyToClaim = rocketUnlocked;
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
            out double soldSilver,
            out float planetPct,
            out bool rocketUnlocked)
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
            soldSilver = ColonyBaseController.Instance != null ? ColonyBaseController.Instance.TotalSoldSilverOre : 0d;
            planetPct = PlanetManager.Instance != null
                ? PlanetManager.Instance.GetCompletionRatio(PlanetManager.Instance.ActivePlanetId) * 100f
                : 0f;
            var pad = FindAnyObjectByType<LaunchpadStation>();
            rocketUnlocked = pad != null && pad.IsWarpRocketUnlocked;
        }
    }
}
