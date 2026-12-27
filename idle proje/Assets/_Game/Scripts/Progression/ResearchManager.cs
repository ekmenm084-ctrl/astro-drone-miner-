using System;
using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Economy;
using UnityEngine;

namespace AstroCore.Progression
{
    public enum ResearchId
    {
        PlasmaPickaxe = 0,     // Kristal -> +%25 Kazım Verimi / sv.
        NanoBackpack = 1,      // Kristal -> +15 Çanta & +%20 Drone Deposu / sv.
        SmeltingRefinery = 2,  // Altın   -> +%20 Satış Geliri / sv.
        DeepVeinScan = 3,      // Altın   -> +%35 Rezerv Yenilenme & +%15 Yan Kaynak / sv.
        IonDroneThrusters = 4, // Yakıt   -> +%22 Drone Hızı & +2 Drone Hasat Paketi / sv.
        OrbitalWarpCore = 5    // Yakıt   -> +%25 Gezegen İlerlemesi (XP) / sv.
    }

    public readonly struct ResearchNodeInfo
    {
        public readonly ResearchId Id;
        public readonly string Title;
        public readonly string EffectSummary;
        public readonly CurrencyType Currency;
        public readonly double BaseCost;
        public readonly double CostGrowth;
        public readonly int MaxLevel;
        public readonly Color AccentColor;

        public ResearchNodeInfo(ResearchId id, string title, string summary, CurrencyType currency, double baseCost, double growth, int maxLvl, Color accent)
        {
            Id = id;
            Title = title;
            EffectSummary = summary;
            Currency = currency;
            BaseCost = baseCost;
            CostGrowth = growth;
            MaxLevel = maxLvl;
            AccentColor = accent;
        }
    }

    /// <summary>
    /// Kristal, Altın ve Yakıt yan para birimlerini kalıcı koloni çarpanlarına dönüştüren
    /// 6 düğümlü Teknoloji & Araştırma Ağacı (AR-GE) yöneticisi.
    /// </summary>
    public sealed class ResearchManager : MonoBehaviour
    {
        public static ResearchManager Instance { get; private set; }

        public const int NodeCount = 6;

        public static readonly ResearchNodeInfo[] Nodes =
        {
            new ResearchNodeInfo(
                ResearchId.PlasmaPickaxe, "Plazma Kazma Kalibrasyonu", "+%25 Kazım Verimi / sv.",
                CurrencyType.CrystalShards, 5d, 1.65d, 5, new Color(0.24f, 0.90f, 1.00f, 1f)),
            new ResearchNodeInfo(
                ResearchId.NanoBackpack, "Nano-Kompresyon Çanta", "+15 Çanta & +%20 Drone Deposu / sv.",
                CurrencyType.CrystalShards, 6d, 1.65d, 5, new Color(0.58f, 0.44f, 1.00f, 1f)),
            new ResearchNodeInfo(
                ResearchId.SmeltingRefinery, "Yüksek Saflıkta Ergitme", "+%20 Cevher Satış Geliri / sv.",
                CurrencyType.CrystalShards, 8d, 1.70d, 5, new Color(0.98f, 0.80f, 0.22f, 1f)),
            new ResearchNodeInfo(
                ResearchId.DeepVeinScan, "Derin Damar Rezonansı", "+%35 Rezerv Yenilenme & +%25 Parça Şansı",
                CurrencyType.CrystalShards, 10d, 1.70d, 5, new Color(0.32f, 0.96f, 0.62f, 1f)),
            new ResearchNodeInfo(
                ResearchId.IonDroneThrusters, "İyon Drone Türbinleri", "+%22 Drone Hızı & +2 Hasat / sv.",
                CurrencyType.CrystalShards, 14d, 1.75d, 5, new Color(1.00f, 0.56f, 0.16f, 1f)),
            new ResearchNodeInfo(
                ResearchId.OrbitalWarpCore, "Yörünge Warp Çekirdeği", "+%25 Gezegen İlerlemesi / sv.",
                CurrencyType.CrystalShards, 18d, 1.80d, 5, new Color(0.94f, 0.34f, 0.88f, 1f)),
        };

        private readonly int[] levels = new int[NodeCount];

        public event Action OnResearchChanged;

        // Oynanış sistemlerinin doğrudan okuduğu canlı AR-GE çarpanları
        public double MiningYieldMultiplier => 1d + GetLevel(ResearchId.PlasmaPickaxe) * 0.25d;
        public double BonusBackpackCapacity => GetLevel(ResearchId.NanoBackpack) * 15d;
        public double DroneDepotCapacityMultiplier => 1d + GetLevel(ResearchId.NanoBackpack) * 0.20d;
        public double CreditSellMultiplier => 1d + GetLevel(ResearchId.SmeltingRefinery) * 0.20d;
        public float VeinRegenSpeedMultiplier => 1f + GetLevel(ResearchId.DeepVeinScan) * 0.35f;
        public double SideCurrencyBonusMultiplier => 1d + GetLevel(ResearchId.DeepVeinScan) * 0.25d;
        public float DroneSpeedMultiplier => 1f + GetLevel(ResearchId.IonDroneThrusters) * 0.22f;
        public double BonusDroneHarvestBatch => GetLevel(ResearchId.IonDroneThrusters) * 2d;
        public double PlanetProgressMultiplier => 1d + GetLevel(ResearchId.OrbitalWarpCore) * 0.25d;

        public int TotalResearchLevels
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < levels.Length; i++) sum += levels[i];
                return sum;
            }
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

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public int GetLevel(ResearchId id)
        {
            int idx = (int)id;
            return idx >= 0 && idx < levels.Length ? levels[idx] : 0;
        }

        public BigNumber GetNextCost(ResearchId id)
        {
            ResearchNodeInfo node = Nodes[(int)id];
            int lvl = GetLevel(id);
            double cost = Math.Ceiling(node.BaseCost * Math.Pow(node.CostGrowth, lvl));
            return new BigNumber(Math.Max(1d, cost));
        }

        public bool IsMaxed(ResearchId id)
        {
            ResearchNodeInfo node = Nodes[(int)id];
            return GetLevel(id) >= node.MaxLevel;
        }

        public bool CanResearch(ResearchId id)
        {
            if (IsMaxed(id) || EconomyManager.Instance == null) return false;
            ResearchNodeInfo node = Nodes[(int)id];
            return EconomyManager.Instance.CanAfford(node.Currency, GetNextCost(id));
        }

        public bool HasAnyAffordableResearch()
        {
            for (int i = 0; i < NodeCount; i++)
            {
                if (CanResearch((ResearchId)i)) return true;
            }
            return false;
        }

        public bool TryResearch(ResearchId id)
        {
            if (!CanResearch(id)) return false;
            ResearchNodeInfo node = Nodes[(int)id];
            BigNumber cost = GetNextCost(id);

            if (!EconomyManager.Instance.TrySpend(node.Currency, cost)) return false;

            levels[(int)id]++;
            int newLvl = levels[(int)id];
            ColonyBaseController.Instance?.ShowToast(
                $"AR-GE TAMAMLANDI: {node.Title} Lv.{newLvl}/{node.MaxLevel}!",
                node.AccentColor);
            OnResearchChanged?.Invoke();
            return true;
        }

        public int[] ExportLevels()
        {
            var copy = new int[NodeCount];
            Array.Copy(levels, copy, NodeCount);
            return copy;
        }

        public void RestoreLevels(int[] saved)
        {
            for (int i = 0; i < NodeCount; i++)
            {
                int v = (saved != null && i < saved.Length) ? saved[i] : 0;
                levels[i] = Mathf.Clamp(v, 0, Nodes[i].MaxLevel);
            }
            OnResearchChanged?.Invoke();
        }

        public void ResetAllResearch()
        {
            for (int i = 0; i < NodeCount; i++) levels[i] = 0;
            OnResearchChanged?.Invoke();
        }
    }
}
