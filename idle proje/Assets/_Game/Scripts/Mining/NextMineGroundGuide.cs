using AstroCore.Buildings;
using AstroCore.Characters;
using AstroCore.Planets;
using AstroCore.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstroCore.Mining
{
    /// <summary>
    /// Gezegen üzerinde bir maden yatağı açılıp otomasyonu kurulduktan sonra,
    /// bir sonraki kilitli maden yatağına kadar küre yüzeyi boyunca uzanan
    /// dalga animasyonlu 3D yer okları (chevron) rehberi.
    /// </summary>
    public sealed class NextMineGroundGuide : MonoBehaviour
    {
        public static NextMineGroundGuide Instance { get; private set; }

        [Header("Yer Ok Dizilimi")]
        [SerializeField] private int maxArrows = 42;
        [SerializeField] private float arrowSpacingMeters = 7.2f;
        [SerializeField] private float startOffsetFromHero = 5.5f;
        [SerializeField] private float stopDistanceBeforeMine = 10.5f;
        [SerializeField] private float surfaceLiftMeters = 0.42f;
        [SerializeField] private float waveSpeed = 4.5f;

        private static readonly Color IronColor   = new Color(0.22f, 0.88f, 1.00f, 0.92f);
        private static readonly Color SulfurColor = new Color(1.00f, 0.78f, 0.14f, 0.95f);
        private static readonly Color SilverColor = new Color(0.86f, 0.95f, 1.00f, 0.95f);
        private static readonly Color RocketColor = new Color(0.20f, 1.00f, 0.56f, 0.95f);

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProp     = Shader.PropertyToID("_Color");

        private Transform heroTransform;
        private MiningStation[] cachedMines;
        private LaunchpadStation cachedLaunchpad;

        private GameObject arrowPoolRoot;
        private Transform[] arrowTransforms;
        private MeshRenderer[] arrowRenderers;
        private Transform destinationBeacon;
        private MeshRenderer destinationBeaconRenderer;
        private Mesh chevronMesh;
        private Material arrowMaterial;
        private MaterialPropertyBlock mpb;
        private float wavePhase;
        private float scanTimer;

        public MiningStation CurrentTargetMine { get; private set; }
        public bool IsGuideActive { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            mpb = new MaterialPropertyBlock();
            BuildArrowPool();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (chevronMesh != null) Destroy(chevronMesh);
            if (arrowMaterial != null) Destroy(arrowMaterial);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;

            bool hudActive = UIManager.Instance == null || UIManager.Instance.CurrentScreen == UIScreenType.GameplayHUD;
            bool insideBase = ColonyBaseController.Instance != null && ColonyBaseController.Instance.IsHeroInsideBase;

            if (!hudActive || insideBase)
            {
                HideAll();
                return;
            }

            EnsureReferences();
            if (heroTransform == null)
            {
                HideAll();
                return;
            }

            Transform targetTransform = ResolveGuideTarget(out Color guideColor);
            if (targetTransform == null)
            {
                HideAll();
                return;
            }

            IsGuideActive = true;
            wavePhase += Time.deltaTime * waveSpeed;
            UpdateSphericalArrowTrail(heroTransform.position, targetTransform.position, guideColor);
        }

        private void EnsureReferences()
        {
            if (heroTransform == null)
            {
                var loco = FindAnyObjectByType<ColonyHeroLocomotion>();
                if (loco != null) heroTransform = loco.transform;
            }

            scanTimer -= Time.deltaTime;
            if (cachedMines == null || cachedMines.Length == 0 || scanTimer <= 0f)
            {
                scanTimer = 2.0f;
                cachedMines = FindObjectsByType<MiningStation>();
                if (cachedLaunchpad == null) cachedLaunchpad = FindAnyObjectByType<LaunchpadStation>();
            }
        }

        private Transform ResolveGuideTarget(out Color color)
        {
            CurrentTargetMine = null;
            color = IronColor;

            if (cachedMines == null || cachedMines.Length == 0) return null;

            int unlockedCount = 0;
            int automatedCount = 0;
            int lockedCount = 0;

            for (int i = 0; i < cachedMines.Length; i++)
            {
                MiningStation m = cachedMines[i];
                if (m == null) continue;
                if (m.IsUnlocked)
                {
                    unlockedCount++;
                    if (m.HasAutomatedRig) automatedCount++;
                }
                else
                {
                    lockedCount++;
                }
            }

            // Tetikleme koşulu: En az bir maden yatağını açıp otomasyonu kurduktan sonra
            // (ve açık madenlerin tamamında otomasyon kurulduysa) sıradaki kilitli maden yatağını göster!
            if (automatedCount > 0 && automatedCount >= unlockedCount && lockedCount > 0)
            {
                MiningStation bestEligible = null;
                float bestEligibleDist = float.MaxValue;
                MiningStation bestFallback = null;
                float bestFallbackDist = float.MaxValue;
                Vector3 heroPos = heroTransform.position;

                for (int i = 0; i < cachedMines.Length; i++)
                {
                    MiningStation m = cachedMines[i];
                    if (m == null || m.IsUnlocked) continue;

                    float d = Vector3.Distance(heroPos, m.transform.position);
                    if (m.IsPrerequisiteMet)
                    {
                        if (d < bestEligibleDist)
                        {
                            bestEligibleDist = d;
                            bestEligible = m;
                        }
                    }
                    else if (d < bestFallbackDist)
                    {
                        bestFallbackDist = d;
                        bestFallback = m;
                    }
                }

                MiningStation chosen = bestEligible != null ? bestEligible : bestFallback;
                if (chosen != null)
                {
                    CurrentTargetMine = chosen;
                    color = chosen.OreTier == 2 ? SilverColor : (chosen.OreTier == 1 ? SulfurColor : IronColor);
                    return chosen.transform;
                }
            }

            // Tüm 10 maden açılıp otomasyona bağlandıysa ve harita %100 olduysa Geçiş Roketine yönlendir!
            if (lockedCount == 0 && cachedLaunchpad != null && cachedLaunchpad.IsPlanetCompleteForRocket)
            {
                color = RocketColor;
                return cachedLaunchpad.transform;
            }

            return null;
        }

        private void UpdateSphericalArrowTrail(Vector3 heroPos, Vector3 targetPos, Color baseCol)
        {
            Vector3 startDir = SphericalPlanetMath.GetSurfaceNormal(heroPos);
            Vector3 endDir = SphericalPlanetMath.GetSurfaceNormal(targetPos);

            float angleRad = Mathf.Acos(Mathf.Clamp(Vector3.Dot(startDir, endDir), -1f, 1f));
            float arcLength = angleRad * SphericalPlanetMath.PlanetRadius;

            float usableStart = startOffsetFromHero;
            float usableEnd = arcLength - stopDistanceBeforeMine;

            if (usableEnd <= usableStart + 1.5f)
            {
                // Oyuncu zaten hedef madenin hemen yanına geldi; yer oklarını kapat, sadece üst hedef işaretçisini tut
                SetPoolArrowsActiveCount(0);
            }
            else
            {
                float span = usableEnd - usableStart;
                int count = Mathf.Clamp(Mathf.FloorToInt(span / arrowSpacingMeters) + 1, 1, maxArrows);
                float actualStep = count > 1 ? span / (count - 1) : 0f;

                for (int i = 0; i < count; i++)
                {
                    float distAlongArc = usableStart + i * actualStep;
                    float t = Mathf.Clamp01(distAlongArc / Mathf.Max(0.01f, arcLength));
                    float tNext = Mathf.Clamp01((distAlongArc + 1.5f) / Mathf.Max(0.01f, arcLength));

                    Vector3 dirNow = Vector3.Slerp(startDir, endDir, t).normalized;
                    Vector3 dirAhead = Vector3.Slerp(startDir, endDir, tNext).normalized;

                    Vector3 worldPos = SphericalPlanetMath.GetSurfacePointFromNormal(dirNow, surfaceLiftMeters);
                    Vector3 tangentFwd = Vector3.ProjectOnPlane(dirAhead - dirNow, dirNow);
                    if (tangentFwd.sqrMagnitude < 1e-6f)
                    {
                        tangentFwd = Vector3.ProjectOnPlane(targetPos - worldPos, dirNow);
                    }
                    tangentFwd.Normalize();

                    Transform tf = arrowTransforms[i];
                    if (!tf.gameObject.activeSelf) tf.gameObject.SetActive(true);
                    tf.position = worldPos;
                    tf.rotation = Quaternion.LookRotation(tangentFwd, dirNow);

                    // Oyuncudan hedef madene doğru akan canlı ışık dalgası
                    float pulse = 0.5f + 0.5f * Mathf.Sin(i * 0.65f - wavePhase);
                    float scale = Mathf.Lerp(1.25f, 1.75f, pulse);
                    tf.localScale = new Vector3(scale, 1f, scale);

                    Color col = baseCol;
                    col.r = Mathf.Clamp01(baseCol.r * Mathf.Lerp(0.70f, 1.25f, pulse));
                    col.g = Mathf.Clamp01(baseCol.g * Mathf.Lerp(0.70f, 1.25f, pulse));
                    col.b = Mathf.Clamp01(baseCol.b * Mathf.Lerp(0.70f, 1.25f, pulse));
                    col.a = Mathf.Lerp(0.45f, 0.96f, pulse);

                    mpb.SetColor(BaseColorProp, col);
                    mpb.SetColor(ColorProp, col);
                    arrowRenderers[i].SetPropertyBlock(mpb);
                }

                SetPoolArrowsActiveCount(count);
            }

            // Hedef madenin tam üstünde aşağı bakan ve zıplayan hedef işaretçisi (uzaktan net görünür!)
            if (destinationBeacon != null)
            {
                if (!destinationBeacon.gameObject.activeSelf) destinationBeacon.gameObject.SetActive(true);
                float bob = Mathf.Sin(wavePhase * 0.9f) * 1.4f;
                destinationBeacon.position = SphericalPlanetMath.GetSurfacePointFromNormal(endDir, 19.5f + bob);
                // Okun ucu aşağıya (-endDir) bakacak ve kendi ekseninde yavaşça dönecek
                Quaternion spin = Quaternion.AngleAxis(wavePhase * 32f, endDir);
                Vector3 side = Vector3.ProjectOnPlane(heroPos - targetPos, endDir);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(endDir, Vector3.right);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(endDir, Vector3.forward);
                destinationBeacon.rotation = spin * Quaternion.LookRotation(-endDir, side.normalized);
                destinationBeacon.localScale = Vector3.one * 2.4f;

                mpb.SetColor(BaseColorProp, baseCol);
                mpb.SetColor(ColorProp, baseCol);
                destinationBeaconRenderer.SetPropertyBlock(mpb);
            }
        }

        private void HideAll()
        {
            IsGuideActive = false;
            CurrentTargetMine = null;
            SetPoolArrowsActiveCount(0);
            if (destinationBeacon != null && destinationBeacon.gameObject.activeSelf)
            {
                destinationBeacon.gameObject.SetActive(false);
            }
        }

        private void SetPoolArrowsActiveCount(int activeCount)
        {
            if (arrowTransforms == null) return;
            for (int i = activeCount; i < arrowTransforms.Length; i++)
            {
                if (arrowTransforms[i] != null && arrowTransforms[i].gameObject.activeSelf)
                {
                    arrowTransforms[i].gameObject.SetActive(false);
                }
            }
        }

        private void BuildArrowPool()
        {
            chevronMesh = CreateChevronArrowMesh();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            arrowMaterial = new Material(unlit) { name = "Mat_Runtime_GroundGuideArrow" };
            if (arrowMaterial.HasProperty("_Surface")) arrowMaterial.SetFloat("_Surface", 1f);
            if (arrowMaterial.HasProperty("_Blend")) arrowMaterial.SetFloat("_Blend", 0f);
            if (arrowMaterial.HasProperty("_SrcBlend")) arrowMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (arrowMaterial.HasProperty("_DstBlend")) arrowMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (arrowMaterial.HasProperty("_ZWrite")) arrowMaterial.SetInt("_ZWrite", 0);
            if (arrowMaterial.HasProperty("_Cull")) arrowMaterial.SetInt("_Cull", 0);
            arrowMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            arrowMaterial.renderQueue = (int)RenderQueue.Transparent;

            arrowPoolRoot = new GameObject("GroundGuideArrowPool");
            arrowPoolRoot.transform.SetParent(transform, false);

            arrowTransforms = new Transform[maxArrows];
            arrowRenderers = new MeshRenderer[maxArrows];

            for (int i = 0; i < maxArrows; i++)
            {
                var go = new GameObject($"GuideArrow_{i:00}");
                go.transform.SetParent(arrowPoolRoot.transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = chevronMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = arrowMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);

                arrowTransforms[i] = go.transform;
                arrowRenderers[i] = mr;
            }

            var beaconGo = new GameObject("TargetMineBeaconArrow");
            beaconGo.transform.SetParent(arrowPoolRoot.transform, false);
            var bMf = beaconGo.AddComponent<MeshFilter>();
            bMf.sharedMesh = chevronMesh;
            destinationBeaconRenderer = beaconGo.AddComponent<MeshRenderer>();
            destinationBeaconRenderer.sharedMaterial = arrowMaterial;
            destinationBeaconRenderer.shadowCastingMode = ShadowCastingMode.Off;
            destinationBeaconRenderer.receiveShadows = false;
            beaconGo.SetActive(false);
            destinationBeacon = beaconGo.transform;
        }

        /// <summary>
        /// +Z yönünü gösteren şık, keskin 3D yer oku (chevron) mesh'i oluşturur.
        /// </summary>
        private static Mesh CreateChevronArrowMesh()
        {
            var mesh = new Mesh { name = "Mesh_GroundGuideChevron" };
            // 6 köşeli kalın V-ok (chevron), +Z ileri, +Y yukarı
            Vector3[] verts =
            {
                new Vector3( 0.00f, 0.08f,  1.15f), // 0: Ön sivri uç
                new Vector3( 1.05f, 0.04f, -0.35f), // 1: Sağ dış kanat
                new Vector3( 0.72f, 0.04f, -0.78f), // 2: Sağ arka uç
                new Vector3( 0.00f, 0.06f,  0.18f), // 3: Orta iç girinti
                new Vector3(-0.72f, 0.04f, -0.78f), // 4: Sol arka uç
                new Vector3(-1.05f, 0.04f, -0.35f), // 5: Sol dış kanat
            };

            int[] tris =
            {
                // Sağ kanat (üst yüzey)
                0, 1, 3,
                1, 2, 3,
                // Sol kanat (üst yüzey)
                0, 3, 5,
                5, 3, 4
            };

            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
