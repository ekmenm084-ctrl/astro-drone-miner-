using System;
using System.Linq;
using System.Reflection;
using AstroCore.Buildings;
using AstroCore.Core;
using AstroCore.Economy;
using AstroCore.SaveSystem;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace AstroCore.EditorTools
{
    /// <summary>
    /// SADECE Unity Editor içinde çalışan (oyun build'lerine asla dahil edilmeyen) geliştirici test araçları.
    /// Üst Unity 6 Araç Çubuğunda (Unity VCS yanında) doğrudan görünür "∞ Sınırsız Kaynak" butonu olarak yer alır.
    /// F9: Tüm kaynakları (Kredi, Kristal, Yakıt, Altın) anında sınırsız (999M) yapar.
    /// F10: İlk 3 madeni + 2 otomatik kazıcıyı açarak Drone teknolojisini hemen test edilebilir hale getirir.
    /// F11: Tüm kaynakları ve ilerlemeyi temiz sıfırlar.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorResourceCheats
    {
        private const string PendingGrantKey = "AstroCore_PendingUnlimitedGrant";
        private const string ToolbarBtnName = "AstroCore_UnlimitedResourcesBtn";
        private static readonly BigNumber UnlimitedAmount = new BigNumber(999_999_999d);
        private static bool toolbarInjected;

        static EditorResourceCheats()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update -= TryInjectMainToolbarButton;
            EditorApplication.update += TryInjectMainToolbarButton;
        }

        private static void TryInjectMainToolbarButton()
        {
            if (toolbarInjected)
            {
                EditorApplication.update -= TryInjectMainToolbarButton;
                return;
            }

            Type tbType = typeof(Editor).Assembly.GetType("UnityEditor.Toolbar");
            Type guiViewType = typeof(Editor).Assembly.GetType("UnityEditor.GUIView");
            if (tbType == null || guiViewType == null) return;

            UnityEngine.Object[] toolbars = Resources.FindObjectsOfTypeAll(tbType);
            if (toolbars == null || toolbars.Length == 0) return;

            PropertyInfo vtProp = guiViewType.GetProperty("visualTree", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            VisualElement root = vtProp?.GetValue(toolbars[0]) as VisualElement;
            if (root == null) return;

            VisualElement targetZone = null;
            VisualElement overlayTop = root.Q("overlay-toolbar__top");
            if (overlayTop != null && overlayTop.childCount > 0)
            {
                // Unity 6.6 gerçek üst araç çubuğunun sol bölümü (Unity 6 | ME | Asset Store | AI | Unity VCS yanı)
                targetZone = overlayTop[0];
            }
            if (targetZone == null)
            {
                targetZone = root.Q("ToolbarZoneLeftAlign");
            }
            if (targetZone == null) return;

            VisualElement existing = root.Q(ToolbarBtnName);
            if (existing != null) existing.RemoveFromHierarchy();

            var btn = new Button(OnToolbarUnlimitedClicked)
            {
                name = ToolbarBtnName,
                text = "∞ Sınırsız Kaynak",
                tooltip = "Tüm kaynakları (Kredi, Kristal, Yakıt, Altın) anında sınırsız (999M) yapar (Kısayol: F9)."
            };

            btn.style.height = 22f;
            btn.style.marginLeft = 10f;
            btn.style.marginRight = 4f;
            btn.style.paddingLeft = 10f;
            btn.style.paddingRight = 10f;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.fontSize = 11.5f;
            btn.style.color = new Color(0.84f, 1.00f, 0.92f, 1f);
            btn.style.backgroundColor = new Color(0.10f, 0.36f, 0.24f, 1f);
            btn.style.borderTopWidth = 1f;
            btn.style.borderBottomWidth = 1f;
            btn.style.borderLeftWidth = 1f;
            btn.style.borderRightWidth = 1f;
            Color borderCol = new Color(0.24f, 0.82f, 0.56f, 0.95f);
            btn.style.borderTopColor = borderCol;
            btn.style.borderBottomColor = borderCol;
            btn.style.borderLeftColor = borderCol;
            btn.style.borderRightColor = borderCol;
            btn.style.borderTopLeftRadius = 4f;
            btn.style.borderTopRightRadius = 4f;
            btn.style.borderBottomLeftRadius = 4f;
            btn.style.borderBottomRightRadius = 4f;
            btn.style.alignSelf = Align.Center;
            btn.style.flexShrink = 0f;

            btn.RegisterCallback<MouseEnterEvent>(_ => btn.style.backgroundColor = new Color(0.14f, 0.48f, 0.32f, 1f));
            btn.RegisterCallback<MouseLeaveEvent>(_ => btn.style.backgroundColor = new Color(0.10f, 0.36f, 0.24f, 1f));

            targetZone.Add(btn);
            toolbarInjected = true;
            EditorApplication.update -= TryInjectMainToolbarButton;
        }

        [MainToolbarElement("AstroCore/Sınırsız Kaynak", defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 100)]
        public static MainToolbarElement CreateUnlimitedResourcesToolbarButton()
        {
            Texture2D icon = EditorGUIUtility.IconContent("d_Favorite").image as Texture2D;
            var content = new MainToolbarContent(
                "∞ Sınırsız Kaynak",
                icon,
                "Tüm kaynakları (Kredi, Kristal, Yakıt, Altın) anında sınırsız (999M) yapar (Kısayol: F9).");
            return new MainToolbarButton(content, OnToolbarUnlimitedClicked);
        }

        private static void OnToolbarUnlimitedClicked()
        {
            if (EditorApplication.isPlaying)
            {
                GrantUnlimitedResources();
                return;
            }

            // Play Mode kapalıysa tek tıkla başlatıp açıldığı anda sınırsız kaynakları uygula
            SessionState.SetBool(PendingGrantKey, true);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingGrantKey, false))
            {
                SessionState.SetBool(PendingGrantKey, false);
                EditorApplication.delayCall += () =>
                {
                    if (EditorApplication.isPlaying)
                    {
                        GrantUnlimitedResources();
                    }
                };
            }
        }

        [MenuItem("AstroCore/Editor Debug/Sınırsız Kaynak Ver (Play Mode) _F9", false, 10)]
        public static void GrantUnlimitedResources()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[EditorDebug] Sınırsız kaynak kısayolu (F9) yalnızca Play Mode açıkken çalışır!");
                return;
            }

            if (EconomyManager.Instance == null)
            {
                Debug.LogWarning("[EditorDebug] Sahnede EconomyManager bulunamadı.");
                return;
            }

            EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GalacticCredits, UnlimitedAmount);
            EconomyManager.Instance.SetBalanceForRestore(CurrencyType.CrystalShards, UnlimitedAmount);
            EconomyManager.Instance.SetBalanceForRestore(CurrencyType.PlasmaFuel, UnlimitedAmount);
            EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GoldIngots, UnlimitedAmount);

            ColonyBaseController.Instance?.ShowToast(
                "EDITOR DEBUG [F9]: Tüm kaynaklar sınırsız (999M) erişime açıldı!",
                new Color(0.28f, 1.00f, 0.72f));
            SaveManager.Instance?.SaveNow();
            Debug.Log("[EditorDebug] [F9] Tüm kaynaklar 999.999.999 olarak ayarlandı (Yalnızca Editor).");
        }

        [MenuItem("AstroCore/Editor Debug/Drone Teknolojisini Hemen Aç (3 Maden + 2 Kazıcı) _F10", false, 11)]
        public static void UnlockDroneTechForTesting()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[EditorDebug] Drone test kısayolu (F10) yalnızca Play Mode açıkken çalışır!");
                return;
            }

            MiningStation[] ordered = UnityEngine.Object.FindObjectsByType<MiningStation>()
                .OrderBy(m => m.MineOrderIndex)
                .ToArray();

            for (int i = 0; i < Mathf.Min(3, ordered.Length); i++)
            {
                ordered[i].Unlock();
                if (i < 2) ordered[i].SetAutomatedRigForRestore(true);
            }

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.SetBalanceForRestore(CurrencyType.GalacticCredits, UnlimitedAmount);
            }

            ColonyBaseController.Instance?.ShowToast(
                "EDITOR DEBUG [F10]: İlk 3 maden + 2 otomatik kazıcı açıldı! Artık Drone Deposundan drone alabilirsin!",
                new Color(0.32f, 0.94f, 1.00f));
            SaveManager.Instance?.SaveNow();
            Debug.Log("[EditorDebug] [F10] İlk 3 maden ve 2 otomatik kazıcı açıldı (Yalnızca Editor).");
        }

        [MenuItem("AstroCore/Editor Debug/Tüm İlerlemeyi Sıfırla _F11", false, 12)]
        public static void ResetAllProgressInEditor()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogWarning("[EditorDebug] Sıfırlama kısayolu (F11) yalnızca Play Mode açıkken çalışır!");
                return;
            }

            SaveManager.Instance?.ResetAllProgress();
            ColonyBaseController.Instance?.ShowToast(
                "EDITOR DEBUG [F11]: Tüm kaynaklar ve ilerleme sıfırlandı.",
                new Color(1.00f, 0.72f, 0.24f));
            Debug.Log("[EditorDebug] [F11] Tüm ilerleme sıfırlandı.");
        }
    }
}
