using System.Collections.Generic;
using AstroCore.Buildings;
using AstroCore.Characters;
using AstroCore.Data;
using AstroCore.Drones;
using AstroCore.Planets;
using AstroCore.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AstroCore.EditorTools
{
    /// <summary>
    /// Referans görsellerle (Resim 1, 2, 3) birebir aynı modern & renkli içine girilebilir Koloni Üssünü
    /// (Kubbeli Sol Kanat, X-Kirişli Şimşek Enerji Kapısı, Çatı Drone İniş Pisti, 4 Şeffaf Cam Cevher Silosu,
    /// Konveyör Bantlar ve Kavisli Hologram Konsol) inşa eder.
    /// </summary>
    public static class ColonyWorldVisualBuilder
    {
        private const string MatDir = "Assets/_Game/Art/Materials/Colony3D";
        private const string TexDir = "Assets/_Game/Art/Textures/ColonyBase";

        // Ölçek Çarpanları: Yapılar, Üs İçeriği ve Öğeler 5x | Harita 20x (Geniş Yürünebilir Mars Alanı)
        public const float StructureScale = 5f;
        public const float MapScale = 20f;

        // Ana Üs Dünya Konumu ve Boyutları (Kuzey Kutbu düz platosunun tam merkezinde — 4 köşe de sıfır sarkma!)
        public static readonly Vector3 BaseWorldOrigin = new Vector3(0f, 0f, 1.5f);
        private const string BlenderBaseFbxPath = "Assets/_Game/Art/Models/ColonyBase/ColonyBase_Blender.fbx";
        private const string BlenderMatDir = "Assets/_Game/Art/Materials/Colony3D/BlenderBase";
        private const float BlenderBaseChildScale = 0.90f; // 5.0 * 0.90 = 4.50x dünya ölçeği!

        // Küre üzerindeki tüm dağlar, kanyonlar, kraterler ve madenlerin çakışmaması için 3D (x, y, z, yarıçap) kayıt listesi
        private static readonly List<Vector4> OccupiedSphereFeatures = new List<Vector4>(220);

        public static Dictionary<string, Material> EnsureColonyMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder(MatDir);
            AssetDatabase.Refresh();

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = lit;
            Shader skyPano = Shader.Find("Skybox/Panoramic");

            Texture2D skyTex = ImportTexture($"{TexDir}/Tex_CosmicNebulaSky.png", srgb: true, clamp: false);
            Texture2D gateTex = ImportTexture($"{TexDir}/Tex_ForcefieldHexBolt.png", srgb: true, clamp: true);
            Texture2D holoTex = ImportTexture($"{TexDir}/Tex_HoloConsoleScreen.png", srgb: true, clamp: true);
            Texture2D softDiscTex = EnsureSoftParticleDiscTexture($"{TexDir}/Tex_SoftParticleDisc.asset");
            Shader spriteDefault = Shader.Find("Sprites/Default");
            if (spriteDefault == null) spriteDefault = unlit;

            var m = new Dictionary<string, Material>
            {
                // Mars Zemin & Kanyon Kaya Tonları (Resim 1, 2, 3 birebir sıcak terakota tonları)
                ["MarsPlateau"]     = MakeOpaque("Mat_Col_MarsPlateau",     lit, new Color(0.84f, 0.43f, 0.24f), 0.16f, 0.00f),
                ["MarsSand"]        = MakeOpaque("Mat_Col_MarsSand",        lit, new Color(0.88f, 0.48f, 0.28f), 0.14f, 0.00f),
                ["CanyonRock"]      = MakeOpaque("Mat_Col_CanyonRock",      lit, new Color(0.66f, 0.32f, 0.20f), 0.18f, 0.02f),
                ["CanyonShadow"]    = MakeOpaque("Mat_Col_CanyonShadow",    lit, new Color(0.45f, 0.22f, 0.17f), 0.15f, 0.04f),
                ["DarkBasalt"]      = MakeOpaque("Mat_Col_DarkBasalt",      lit, new Color(0.22f, 0.24f, 0.32f), 0.30f, 0.15f),
                ["CraterDeep"]      = MakeOpaque("Mat_Col_CraterDeep",      lit, new Color(0.68f, 0.33f, 0.19f), 0.12f, 0.00f),

                // Referans Üs Gövde Renkleri (İnci Beyazı, Kobalt-Periwinkle Mavi, Mandalina Turuncu, Arduvaz Gri-Mavi)
                ["CeramicWhite"]    = MakeOpaque("Mat_Col_CeramicWhite",    lit, new Color(0.91f, 0.94f, 0.99f), 0.62f, 0.08f),
                ["HabitatCobalt"]   = MakeOpaque("Mat_Col_HabitatCobalt",   lit, new Color(0.30f, 0.47f, 0.80f), 0.58f, 0.16f),
                ["HabitatOrange"]   = MakeOpaque("Mat_Col_HabitatOrange",   lit, new Color(0.94f, 0.50f, 0.22f), 0.56f, 0.12f),
                ["SlateTrim"]       = MakeOpaque("Mat_Col_SlateTrim",       lit, new Color(0.38f, 0.45f, 0.58f), 0.50f, 0.28f),
                ["HelipadDeck"]     = MakeOpaque("Mat_Col_HelipadDeck",     lit, new Color(0.47f, 0.51f, 0.64f), 0.56f, 0.25f),
                ["FloorTile"]       = MakeOpaque("Mat_Col_FloorTile",       lit, new Color(0.54f, 0.60f, 0.71f), 0.60f, 0.18f),
                ["WallInterior"]    = MakeOpaque("Mat_Col_WallInterior",    lit, new Color(0.46f, 0.54f, 0.66f), 0.52f, 0.22f),
                ["ConveyorBelt"]    = MakeOpaque("Mat_Col_ConveyorBelt",    lit, new Color(0.16f, 0.19f, 0.25f), 0.35f, 0.20f),
                ["AlloySilver"]     = MakeOpaque("Mat_Col_AlloySilver",     lit, new Color(0.68f, 0.74f, 0.84f), 0.66f, 0.42f),
                ["SlateNavy"]       = MakeOpaque("Mat_Col_SlateNavy",       lit, new Color(0.18f, 0.22f, 0.32f), 0.50f, 0.32f),
                ["RocketCrimson"]   = MakeOpaque("Mat_Col_RocketCrimson",   lit, new Color(0.92f, 0.28f, 0.22f), 0.64f, 0.18f),
                ["OreCopperRaw"]    = MakeOpaque("Mat_Col_OreCopperRaw",    lit, new Color(0.84f, 0.44f, 0.26f), 0.52f, 0.25f, new Color(0.55f, 0.20f, 0.06f)),

                // Parlayan Neon Işık & Kristal Materyalleri (Camgöbeği, Macenta-Pembe, Altın, Zümrüt, Ametist)
                ["GlowCyan"]        = MakeOpaque("Mat_Col_GlowCyan",        lit, new Color(0.22f, 0.96f, 1.00f), 0.90f, 0.08f, new Color(0.16f, 0.92f, 1.00f) * 2.5f),
                ["GlowMagenta"]     = MakeOpaque("Mat_Col_GlowMagenta",     lit, new Color(0.92f, 0.36f, 1.00f), 0.88f, 0.08f, new Color(0.88f, 0.28f, 1.00f) * 2.4f),
                ["GlowOrange"]      = MakeOpaque("Mat_Col_GlowOrange",      lit, new Color(1.00f, 0.56f, 0.16f), 0.86f, 0.08f, new Color(1.00f, 0.48f, 0.12f) * 2.3f),
                ["GlowGold"]        = MakeOpaque("Mat_Col_GlowGold",        lit, new Color(1.00f, 0.86f, 0.22f), 0.88f, 0.12f, new Color(1.00f, 0.80f, 0.15f) * 2.1f),
                ["GlowEmerald"]     = MakeOpaque("Mat_Col_GlowEmerald",     lit, new Color(0.20f, 0.98f, 0.62f), 0.88f, 0.08f, new Color(0.15f, 0.92f, 0.55f) * 2.1f),
                ["GlowViolet"]      = MakeOpaque("Mat_Col_GlowViolet",      lit, new Color(0.76f, 0.32f, 1.00f), 0.88f, 0.10f, new Color(0.70f, 0.24f, 0.98f) * 2.2f),

                // Şeffaf Cam Silo, Enerji Kapısı, Hologram Ekran ve Karakter VFX Materyalleri
                ["SiloGlass"]       = MakeTransparent("Mat_Col_SiloGlass",       lit,   new Color(0.32f, 0.90f, 0.98f, 0.28f), 0.95f, null, new Color(0.08f, 0.48f, 0.58f)),
                ["ForcefieldGate"]  = MakeTransparent("Mat_Col_ForcefieldGate",  unlit, new Color(0.55f, 0.96f, 1.00f, 0.62f), 0.90f, gateTex, new Color(0.25f, 0.88f, 1.00f)),
                ["HoloScreen"]      = MakeTransparent("Mat_Col_HoloScreen",      unlit, new Color(0.52f, 0.96f, 1.00f, 0.72f), 0.92f, holoTex, new Color(0.30f, 0.92f, 1.00f)),
                ["VfxParticleSoft"] = MakeSpriteParticleMat("Mat_Col_VfxParticleSoft", spriteDefault, softDiscTex),
                ["VfxPlasmaBeam"]   = MakeTransparent("Mat_Col_VfxPlasmaBeam",   unlit, new Color(0.45f, 0.98f, 1.00f, 0.94f), 0.95f, null, new Color(0.30f, 0.95f, 1.00f) * 2.8f),
            };

            if (skyPano != null && skyTex != null)
            {
                string skyPath = $"{MatDir}/Mat_Sky_CosmicNebulaPano.mat";
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
                if (skyMat == null)
                {
                    skyMat = new Material(skyPano);
                    AssetDatabase.CreateAsset(skyMat, skyPath);
                }
                skyMat.shader = skyPano;
                if (skyMat.HasProperty("_MainTex")) skyMat.SetTexture("_MainTex", skyTex);
                if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.55f, 0.58f, 0.65f, 1f));
                if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 1.05f);
                EditorUtility.SetDirty(skyMat);
                m["CosmicSky"] = skyMat;
            }

            return m;
        }

        public static void BuildRichColonyEnvironment(Scene scene, Dictionary<string, Material> m)
        {
            Dictionary<string, Mesh> meshes = ColonyHabitatMeshBuilder.BuildOrLoadAllMeshes();

            // Gökyüzü ve Kamera Arka Planını Yıldızlı Kozmik Bulutsuya (Nebula) Bağla (Resim 1, 2, 3)
            if (m.TryGetValue("CosmicSky", out Material skyMat) && skyMat != null)
            {
                RenderSettings.skybox = skyMat;
                RenderSettings.fog = false;
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    mainCam.clearFlags = CameraClearFlags.Skybox;
                }
            }

            GameObject envRoot = null;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name.StartsWith("--- ENVIRONMENT"))
                {
                    envRoot = go;
                    break;
                }
            }
            if (envRoot == null)
            {
                envRoot = new GameObject("--- ENVIRONMENT (PLANET 01: RED DUST) ---");
            }

            for (int i = envRoot.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(envRoot.transform.GetChild(i).gameObject);
            }

            // 1. TAM KÜRE 3D MARS GEZEGENİ (Merkez: (0, -210, 0), Kuzey Kutbu: (0, 0, 0))
            // Referans görseldeki sıcak iki tonlu low-poly terakota yüzey tüm 360° küre boyunca kesintisiz devam eder!
            var globeGo = new GameObject("Planet_SphericalGlobe");
            globeGo.transform.SetParent(envRoot.transform, false);
            globeGo.transform.position = SphericalPlanetMath.PlanetCenter;
            globeGo.transform.rotation = Quaternion.identity;
            globeGo.transform.localScale = Vector3.one;

            var globeMf = globeGo.AddComponent<MeshFilter>();
            globeMf.sharedMesh = meshes["Planet_Sphere"];
            var globeMr = globeGo.AddComponent<MeshRenderer>();
            globeMr.sharedMaterials = new[] { m["MarsSand"], m["MarsPlateau"] };
            var globeMc = globeGo.AddComponent<MeshCollider>();
            globeMc.sharedMesh = meshes["Planet_Sphere"];

            OccupiedSphereFeatures.Clear();
            // Kuzey Kutbu Ana Üssü (Yeni Blender Üs ~49x45m), Ön Avlu, Roket Rampası ve 2 Başlangıç Madeni için açıklık rezervasyonu
            OccupiedSphereFeatures.Add(new Vector4(BaseWorldOrigin.x, BaseWorldOrigin.y, BaseWorldOrigin.z, 43f));
            OccupiedSphereFeatures.Add(new Vector4(0f, 0f, -25f, 24f));
            Vector3 reservedPad = SphericalPlanetMath.ProjectToSurface(new Vector3(-44f, 0f, 18f));
            Vector3 reservedMine1 = SphericalPlanetMath.ProjectToSurface(new Vector3(-38f, 0f, -29f));
            Vector3 reservedMine2 = SphericalPlanetMath.ProjectToSurface(new Vector3( 37f, 0f, -30f));
            Vector3 reservedDroneDepot = SphericalPlanetMath.ProjectToSurface(new Vector3(33.5f, 0f, -2.5f));
            OccupiedSphereFeatures.Add(new Vector4(reservedPad.x, reservedPad.y, reservedPad.z, 21f));
            OccupiedSphereFeatures.Add(new Vector4(reservedMine1.x, reservedMine1.y, reservedMine1.z, 21f));
            OccupiedSphereFeatures.Add(new Vector4(reservedMine2.x, reservedMine2.y, reservedMine2.z, 21f));
            OccupiedSphereFeatures.Add(new Vector4(reservedDroneDepot.x, reservedDroneDepot.y, reservedDroneDepot.z, 17f));

            // 2. KÜRE YÜZEYİ KAYALIK KANYONLAR, SİVRİ DAĞLAR VE ÇARPMA KRATERLERİ (Referans Görsel Birebir Stili!)
            var landmarksRoot = new GameObject("SphericalPlanetLandmarks");
            landmarksRoot.transform.SetParent(envRoot.transform, false);

            Material[] mesaAndSpireMats = { m["CanyonRock"], m["CanyonShadow"] };
            Material[] craterMats = { m["CanyonRock"], m["CraterDeep"] };

            // 2a. Kuzey Kutbu Üs Çevresi Kadraj Kayalıkları ve Kraterleri (Başlangıç ekranında görselle 1:1 kompozisyon!)
            PlaceSphericalLandmark("CuratedMesa_NW",    meshes["Rock_SteppedMesa"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3(-66f, 0f,  56f)),  26f, 7.2f, mesaAndSpireMats, obstacleRadiusFactor: 2.05f, reserveFactor: 2.35f);
            PlaceSphericalLandmark("CuratedMesa_NE",    meshes["Rock_SteppedMesa"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3( 62f, 0f,  68f)), -32f, 7.5f, mesaAndSpireMats, obstacleRadiusFactor: 2.05f, reserveFactor: 2.35f);
            PlaceSphericalLandmark("CuratedSpire_NNW",  meshes["Rock_JaggedSpire"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3(-24f, 0f,  58f)),  18f, 5.8f, mesaAndSpireMats, obstacleRadiusFactor: 1.55f, reserveFactor: 1.95f);
            PlaceSphericalLandmark("CuratedSpire_E",    meshes["Rock_JaggedSpire"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3( 52f, 0f,  16f)), -42f, 5.4f, mesaAndSpireMats, obstacleRadiusFactor: 1.55f, reserveFactor: 1.95f);
            PlaceSphericalLandmark("CuratedMesa_SE",    meshes["Rock_SteppedMesa"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3( 60f, 0f, -34f)), -18f, 6.6f, mesaAndSpireMats, obstacleRadiusFactor: 2.05f, reserveFactor: 2.35f);
            PlaceSphericalLandmark("CuratedSpire_S",    meshes["Rock_JaggedSpire"],  landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3( -8f, 0f, -58f)),  12f, 5.5f, mesaAndSpireMats, obstacleRadiusFactor: 1.55f, reserveFactor: 1.95f);
            PlaceSphericalLandmark("CuratedCrater_W",   meshes["Rock_ImpactCrater"], landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3(-62f, 0f,   2f)),  15f, 5.2f, craterMats,       obstacleRadiusFactor: 0f,    reserveFactor: 2.15f);
            PlaceSphericalLandmark("CuratedCrater_ENE", meshes["Rock_ImpactCrater"], landmarksRoot.transform, SphericalPlanetMath.GetSurfaceNormal(new Vector3( 82f, 0f,  -6f)), -25f, 5.0f, craterMats,       obstacleRadiusFactor: 0f,    reserveFactor: 2.15f);

            // 2b. TÜM 360° KÜRE YÜZEYİ BOYUNCA RASTGELE KANYON KAYALARI, SİVRİ DAĞLAR VE KRATERLER (Kuzey -> Ekvator -> Güney Kutbu!)
            var envRng = new System.Random(System.Environment.TickCount ^ 0x5A3C91);

            for (int i = 0; i < 38; i++)
            {
                float scale = Mathf.Lerp(5.4f, 8.6f, (float)envRng.NextDouble());
                float reserveRadius = scale * 2.40f + 10f;
                if (TrySampleClearSphereDirection(envRng, reserveRadius, out Vector3 dir))
                {
                    PlaceSphericalLandmark($"SphereMesa_{i:00}", meshes["Rock_SteppedMesa"], landmarksRoot.transform, dir, (float)(envRng.NextDouble() * 360.0), scale, mesaAndSpireMats, obstacleRadiusFactor: 2.05f, reserveFactor: 2.40f);
                }
            }

            for (int i = 0; i < 44; i++)
            {
                float scale = Mathf.Lerp(4.8f, 7.8f, (float)envRng.NextDouble());
                float reserveRadius = scale * 1.95f + 9f;
                if (TrySampleClearSphereDirection(envRng, reserveRadius, out Vector3 dir))
                {
                    PlaceSphericalLandmark($"SphereSpire_{i:00}", meshes["Rock_JaggedSpire"], landmarksRoot.transform, dir, (float)(envRng.NextDouble() * 360.0), scale, mesaAndSpireMats, obstacleRadiusFactor: 1.55f, reserveFactor: 1.95f);
                }
            }

            for (int i = 0; i < 40; i++)
            {
                float scale = Mathf.Lerp(4.4f, 7.5f, (float)envRng.NextDouble());
                float reserveRadius = scale * 2.15f + 6f;
                if (TrySampleClearSphereDirection(envRng, reserveRadius, out Vector3 dir))
                {
                    PlaceSphericalLandmark($"SphereCrater_{i:00}", meshes["Rock_ImpactCrater"], landmarksRoot.transform, dir, (float)(envRng.NextDouble() * 360.0), scale, craterMats, obstacleRadiusFactor: 0f, reserveFactor: 2.15f);
                }
            }

            // 3. TÜM KÜRE YÜZEYİNDE ÇÖL ÇAKIL KÜMELERİ, KÖŞELİ TAŞLAR VE PARLAYAN KRİSTAL ÖBEKLERİ
            var propsRoot = new GameObject("SphericalDesertDetails");
            propsRoot.transform.SetParent(envRoot.transform, false);

            // Üs avlusu yakınındaki parlayan kristal öbekleri ve çakıl taşları (Yeni geniş üs platformunun dışına konumlandırıldı!)
            BuildSphericalCrystalPatch(propsRoot.transform, meshes["CrystalChunk"], SphericalPlanetMath.GetSurfaceNormal(new Vector3(-28.5f, 0f, -18.5f)), 1.00f * StructureScale, m["GlowGold"], m["GlowOrange"]);
            BuildSphericalCrystalPatch(propsRoot.transform, meshes["CrystalChunk"], SphericalPlanetMath.GetSurfaceNormal(new Vector3( 29.0f, 0f, -14.5f)), 0.95f * StructureScale, m["GlowGold"], m["GlowMagenta"]);
            BuildSphericalCrystalPatch(propsRoot.transform, meshes["CrystalChunk"], SphericalPlanetMath.GetSurfaceNormal(new Vector3(-32.0f, 0f,  10.0f)), 0.85f * StructureScale, m["GlowViolet"], m["GlowOrange"]);

            BuildSphericalGravelCluster(propsRoot.transform, "CourtyardGravel_A", meshes["Rock_AngularBoulder"], SphericalPlanetMath.GetSurfaceNormal(new Vector3(-20f, 0f, -31f)), envRng, m["CanyonRock"], m["CanyonShadow"]);
            BuildSphericalGravelCluster(propsRoot.transform, "CourtyardGravel_B", meshes["Rock_AngularBoulder"], SphericalPlanetMath.GetSurfaceNormal(new Vector3( 22f, 0f, -33f)), envRng, m["CanyonRock"], m["CanyonShadow"]);
            BuildSphericalGravelCluster(propsRoot.transform, "CourtyardGravel_C", meshes["Rock_AngularBoulder"], SphericalPlanetMath.GetSurfaceNormal(new Vector3(-31f, 0f,  31f)), envRng, m["CanyonRock"], m["CanyonShadow"]);

            Material[] patchPrimaries = { m["GlowCyan"], m["GlowGold"], m["GlowViolet"], m["GlowEmerald"] };
            Material[] patchAccents = { m["GlowOrange"], m["GlowMagenta"], m["GlowCyan"] };

            for (int k = 0; k < 96; k++)
            {
                Vector3 dir = SampleRandomUnitSphere(envRng);
                Vector3 surfPos = SphericalPlanetMath.GetSurfacePointFromNormal(dir, 0f);
                // Yeni geniş Ana Koloni Üssü platformu ve ön avlusundan uzak tut
                if (Vector3.Distance(surfPos, BaseWorldOrigin) < 42f) continue;

                if (k % 4 == 0)
                {
                    BuildSphericalCrystalPatch(
                        propsRoot.transform,
                        meshes["CrystalChunk"],
                        dir,
                        Mathf.Lerp(0.75f, 1.30f, (float)envRng.NextDouble()) * StructureScale,
                        patchPrimaries[k % patchPrimaries.Length],
                        patchAccents[k % patchAccents.Length]);
                }
                else
                {
                    BuildSphericalGravelCluster(
                        propsRoot.transform,
                        $"SphereGravel_{k:00}",
                        meshes["Rock_AngularBoulder"],
                        dir,
                        envRng,
                        m["CanyonRock"],
                        m["CanyonShadow"]);
                }
            }

            EditorUtility.SetDirty(globeGo);
        }

        public static void UpgradeColonyBuildingsInScene(Scene scene, Dictionary<string, Material> m)
        {
            cachedAutoMinerPrefab = null;
            cachedTransitRocketPrefab = null;
            cachedOrePrefabs[0] = null;
            cachedOrePrefabs[1] = null;
            cachedOrePrefabs[2] = null;
            Dictionary<string, Mesh> meshes = ColonyHabitatMeshBuilder.BuildOrLoadAllMeshes();

            DroneHub hub = Object.FindAnyObjectByType<DroneHub>();
            RefineryStation refinery = Object.FindAnyObjectByType<RefineryStation>();
            LaunchpadStation launchpad = Object.FindAnyObjectByType<LaunchpadStation>();
            MiningStation[] mines = Object.FindObjectsByType<MiningStation>();

            // 1. ANA İÇİNE GİRİLEBİLİR MODERN ÜS (Resim 1, 2 ve 3 ile Birebir!)
            BuildWalkInColonyBase(scene, m, meshes, hub, refinery);

            // 2. ÇÖL GEZEGENİ (DESERT-01): SADECE 3 MADEN KADEMESİ (Demir -> Kükürt -> Gümüş), Toplam 10 Maden Yatağı!
            // Değer arttıkça bulunma ve ulaşma mesafesi/maliyeti kademeli artar.
            Transform colonyRoot = hub != null && hub.transform.parent != null
                ? hub.transform.parent
                : GameObject.Find("--- COLONY BUILDINGS & DRONES ---")?.transform;

            // Eski tüm madenleri temizle; 10 adet 3-kademeli (4 Demir, 3 Kükürt, 3 Gümüş) maden yatağını temiz kur!
            foreach (MiningStation existingMine in mines)
            {
                if (existingMine != null)
                {
                    Object.DestroyImmediate(existingMine.gameObject);
                }
            }

            BuildingConfigSO miningCfg = AssetDatabase.LoadAssetAtPath<BuildingConfigSO>("Assets/_Game/Data/Buildings/Building_MiningStation.asset");
            ResourceDefinitionSO ironRes   = AssetDatabase.LoadAssetAtPath<ResourceDefinitionSO>("Assets/_Game/Data/Resources/Ore_Iron.asset");
            ResourceDefinitionSO sulfurRes = AssetDatabase.LoadAssetAtPath<ResourceDefinitionSO>("Assets/_Game/Data/Resources/Ore_Sulfur.asset");
            ResourceDefinitionSO silverRes = AssetDatabase.LoadAssetAtPath<ResourceDefinitionSO>("Assets/_Game/Data/Resources/Ore_Silver.asset");

            var mineRng = new System.Random(System.Environment.TickCount ^ 0x2F71D3);

            // 10 Maden Yatağı Spesifikasyonu: (Tier: 0=Demir, 1=Kükürt, 2=Gümüş | minDist, maxDist | unlockCost | rigCost | veinIntegrity)
            var mineSpecs = new (int tier, string suffix, ResourceDefinitionSO res, Vector3? fixedRawSpot, float minDist, float maxDist, double unlockCost, double rigCost, float integrity)[]
            {
                // Kademe 1: DEMİR (4 Yatak — Üsse en yakın, başlangıçta çok düşük gelir 2 Cr/adet)
                (0, "Iron",   ironRes,   new Vector3(-7.6f, 0f, -5.4f) * StructureScale,  0f,   0f,      0d,   300d, 120f),
                (0, "Iron",   ironRes,   new Vector3( 7.4f, 0f, -5.6f) * StructureScale,  0f,   0f,    160d,   450d, 140f),
                (0, "Iron",   ironRes,   null,                                            62f,  95f,   320d,   650d, 160f),
                (0, "Iron",   ironRes,   null,                                            82f, 118f,   550d,   900d, 180f),
                // Kademe 2: KÜKÜRT (3 Yatak — Orta mesafe, daha değerli 8 Cr/adet + Yakıt)
                (1, "Sulfur", sulfurRes, null,                                           130f, 172f,  1000d,  1500d, 220f),
                (1, "Sulfur", sulfurRes, null,                                           165f, 208f,  1800d,  2400d, 250f),
                (1, "Sulfur", sulfurRes, null,                                           198f, 245f,  3000d,  3600d, 280f),
                // Kademe 3: GÜMÜŞ (3 Yatak — En uzak ve en nadir, tüm otomasyon ve roket için 22 Cr/adet + Altın)
                (2, "Silver", silverRes, null,                                           255f, 315f,  5200d,  6000d, 320f),
                (2, "Silver", silverRes, null,                                           300f, 362f,  8500d,  9500d, 360f),
                (2, "Silver", silverRes, null,                                           342f, 412f, 14000d, 14000d, 400f),
            };

            var orderedMines = new List<MiningStation>(mineSpecs.Length);

            for (int k = 0; k < mineSpecs.Length; k++)
            {
                var spec = mineSpecs[k];
                Vector3 mineDir;
                float yaw;

                if (spec.fixedRawSpot.HasValue)
                {
                    mineDir = SphericalPlanetMath.GetSurfaceNormal(spec.fixedRawSpot.Value);
                    yaw = k == 0 ? 24f : -24f;
                }
                else if (TrySampleClearSphereDirectionInRange(mineRng, featureRadius: 24f, spec.minDist, spec.maxDist, out Vector3 bandDir))
                {
                    mineDir = bandDir;
                    yaw = (float)(mineRng.NextDouble() * 360.0);
                }
                else
                {
                    TrySampleClearSphereDirection(mineRng, featureRadius: 22f, out mineDir);
                    yaw = (float)(mineRng.NextDouble() * 360.0);
                }

                Vector3 spawnPos = SphericalPlanetMath.GetSurfacePointFromNormal(mineDir, -0.18f);
                OccupiedSphereFeatures.Add(new Vector4(spawnPos.x, spawnPos.y, spawnPos.z, 28f));

                var mineGo = new GameObject($"MiningStation_{k + 1:00}_{spec.suffix}");
                if (colonyRoot != null) mineGo.transform.SetParent(colonyRoot, false);
                mineGo.transform.position = spawnPos;
                mineGo.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(mineDir, yaw);
                mineGo.transform.localScale = Vector3.one * StructureScale;

                var ms = mineGo.AddComponent<MiningStation>();
                var dep = mineGo.AddComponent<Mining.OreVeinDepletion>();

                RebuildMiningStationVisuals(ms, m, meshes, spec.tier);

                bool startUnlocked = (k == 0);
                MiningStation prereq = k > 0 ? orderedMines[k - 1] : null;
                GameObject lockBarrier = ms.transform.Find("LockedBarrierVisual")?.gameObject;
                Transform oreVisualRoot = ms.transform.Find("OreDepositVisual");

                ms.ConfigureProgression(k, startUnlocked, spec.unlockCost, prereq, lockBarrier);

                dep.ConfigureDepletion(spec.integrity, regenDelay: 6f, percentPerSec: 0.025f);
                var depSo = new SerializedObject(dep);
                depSo.FindProperty("maxIntegrity").floatValue = spec.integrity;
                depSo.FindProperty("regenerationDelaySeconds").floatValue = 6f;
                depSo.FindProperty("regenPercentPerSecond").floatValue = 0.025f;
                if (oreVisualRoot != null)
                {
                    depSo.FindProperty("feedbackTransform").objectReferenceValue = oreVisualRoot;
                }
                depSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dep);

                var mSo = new SerializedObject(ms);
                mSo.FindProperty("config").objectReferenceValue = miningCfg;
                mSo.FindProperty("resourceDefinition").objectReferenceValue = spec.res;
                mSo.FindProperty("level").intValue = 1;
                mSo.FindProperty("isUnlocked").boolValue = startUnlocked;
                mSo.FindProperty("mineOrderIndex").intValue = k;
                mSo.FindProperty("unlockCostCredits").doubleValue = spec.unlockCost;
                mSo.FindProperty("prerequisiteMine").objectReferenceValue = prereq;
                mSo.FindProperty("lockedBarrierVisualRoot").objectReferenceValue = lockBarrier;
                mSo.FindProperty("rigBuildCostCredits").doubleValue = spec.rigCost;
                mSo.FindProperty("veinDepletion").objectReferenceValue = dep;
                mSo.FindProperty("droneHoverPoint").objectReferenceValue = mineGo.transform.Find("DroneHoverPoint");
                mSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(ms);

                orderedMines.Add(ms);
            }

            if (hub != null)
            {
                var hSo = new SerializedObject(hub);
                SerializedProperty listProp = hSo.FindProperty("miningStations");
                listProp.arraySize = orderedMines.Count;
                for (int i = 0; i < orderedMines.Count; i++)
                {
                    listProp.GetArrayElementAtIndex(i).objectReferenceValue = orderedMines[i];
                }
                hSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(hub);
            }

            if (launchpad != null)
            {
                Vector3 rawPad = new Vector3(-8.8f, 0f, 3.6f) * StructureScale;
                Vector3 padNormal = SphericalPlanetMath.GetSurfaceNormal(rawPad);
                launchpad.transform.position = SphericalPlanetMath.GetSurfacePointFromNormal(padNormal, -0.16f);
                launchpad.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(padNormal, 0f);
                launchpad.transform.localScale = Vector3.one * StructureScale;
                RebuildLaunchpadVisuals(launchpad, m, meshes);
            }

            // 2c. Geç Aşama Kazıcı Drone Prefab'ı + Ayrı Drone Maden Deposu (Basit Modüler Placeholder Modeller — İleride Özel Modellerle Tek Adımda Değişir!)
            MiningDroneUnit miningDronePrefab = EnsureMiningDronePlaceholderPrefab(m, meshes);
            BuildDroneStorageDepotInScene(colonyRoot, m, meshes, miningDronePrefab);

            // 3. Başlangıçta Otonom Dronelar Kaldırılır (Oyuncu ilerledikçe Drone Deposundan satın alır)
            DroneController[] drones = Object.FindObjectsByType<DroneController>();
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] != null)
                {
                    Object.DestroyImmediate(drones[i].gameObject);
                }
            }
            if (hub != null)
            {
                var hSo = new SerializedObject(hub);
                SerializedProperty dronesProp = hSo.FindProperty("activeDrones");
                if (dronesProp != null) dronesProp.arraySize = 0;
                hSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(hub);
            }
        }

        private static void BuildWalkInColonyBase(
            Scene scene,
            Dictionary<string, Material> m,
            Dictionary<string, Mesh> meshes,
            DroneHub hub,
            RefineryStation refinery)
        {
            GameObject colonyRoot = null;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == "--- COLONY BUILDINGS & DRONES ---")
                {
                    colonyRoot = go;
                    break;
                }
            }
            if (colonyRoot == null) colonyRoot = new GameObject("--- COLONY BUILDINGS & DRONES ---");

            Transform oldBase = colonyRoot.transform.Find("ColonyHabitatBase");
            if (oldBase != null) Object.DestroyImmediate(oldBase.gameObject);

            var baseGo = new GameObject("ColonyHabitatBase");
            baseGo.transform.SetParent(colonyRoot.transform, false);
            baseGo.transform.position = BaseWorldOrigin;
            baseGo.transform.localScale = Vector3.one * StructureScale;

            var baseCtrl = baseGo.AddComponent<ColonyBaseController>();

            // =========================================================================
            // YENİ BLENDER ANA ÜS MODELİ (ıdleüs.blend -> ColonyBase_Blender.fbx)
            // =========================================================================
            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderBaseFbxPath);
            if (fbxPrefab == null)
            {
                Debug.LogError($"[ColonyWorldVisualBuilder] Blender üs modeli bulunamadı: {BlenderBaseFbxPath}");
                return;
            }

            Dictionary<string, Material> bMats = EnsureBlenderBaseMaterials();

            var modelInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            modelInstance.name = "BlenderColonyBaseModel";
            modelInstance.transform.SetParent(baseGo.transform, false);
            // 180° Y dönüşü ile ön garaj girişi -Z (oyuncu avlusuna) bakar; X = -0.36 kaydırması garaj kapısını tam X = 0 eksenine hizalar!
            modelInstance.transform.localPosition = new Vector3(-0.36f, 0f, 0f);
            modelInstance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            modelInstance.transform.localScale = Vector3.one * BlenderBaseChildScale;

            // Tüm 365 mesh renderer'daki Blender materyallerini eksiksiz URP PBR / Şeffaf Cam / HDR Neon materyallere bağla!
            ApplyBlenderMaterialsRecursively(modelInstance.transform, bMats);

            Transform exteriorDomeGroup = FindDeepChild(modelInstance.transform, "ExteriorDomeCutaway");
            Transform interiorRoomRoot = FindDeepChild(modelInstance.transform, "InteriorRoomRoot");
            Transform doorLeftWing = FindDeepChild(modelInstance.transform, "DoorLeftWing");
            Transform doorRightWing = FindDeepChild(modelInstance.transform, "DoorRightWing");
            Transform sideDoorLeftWing = FindDeepChild(modelInstance.transform, "SideDoorLeftWing");
            Transform sideDoorRightWing = FindDeepChild(modelInstance.transform, "SideDoorRightWing");
            Transform cartInnerRoot = FindDeepChild(modelInstance.transform, "CartInnerRoot");
            Transform laserBotRig = FindDeepChild(modelInstance.transform, "InteriorLaserBotRig");
            Transform intConvBeltTf = FindDeepChild(modelInstance.transform, "Int_Conv_Belt");
            Transform extConvBeltTf = FindDeepChild(modelInstance.transform, "Conveyor_Belt");

            // İç garaj cevher arabasını yürüme koridorunun yan şeridine hafif kaydır ki FPS yürüyüş yolu geniş olsun
            if (cartInnerRoot != null)
            {
                cartInnerRoot.localPosition += new Vector3(-0.42f, 0f, 0.12f);
            }

            // 1. 4'LÜ İÇ CAM SİLO CEVHER YIĞINLARI — Taban Pivotlu Dinamik Yükselme!
            Transform siloPile2 = FindDeepChild(modelInstance.transform, "InteriorSiloPile_2");
            if (siloPile2 != null && interiorRoomRoot != null)
            {
                var silo2Ores = new List<Transform>();
                for (int i = 0; i < interiorRoomRoot.childCount; i++)
                {
                    Transform ch = interiorRoomRoot.GetChild(i);
                    if (ch.name.StartsWith("Int_Silo2_Ore_")) silo2Ores.Add(ch);
                }
                foreach (Transform oreCh in silo2Ores)
                {
                    oreCh.SetParent(siloPile2, true);
                }
            }

            var orePiles = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                Transform rawPile = FindDeepChild(modelInstance.transform, $"InteriorSiloPile_{i + 1}");
                if (rawPile == null) continue;
                orePiles[i] = WrapWithBottomPivot(rawPile, $"SiloPilePivot_{i + 1}", baseFloorLocalY: 0.58f);
            }

            // Lazer İşleme Robotunu taban eklem pivotuna bağla (İç maden rayını tarar!)
            Transform laserBotPivot = null;
            if (laserBotRig != null)
            {
                laserBotPivot = WrapWithCustomPivot(laserBotRig, "InteriorLaserBotPivot", new Vector3(2.20f, 0.63f, -0.73f));
            }

            // 2. HAREKETLİ İÇ & DIŞ MADEN TAŞIMA RAYLARI (Cevherler + Hareketli Ray Çıtaları + Kayan Bant UV!)
            Transform intOreGroup = FindDeepChild(modelInstance.transform, "InteriorConveyorOres");
            Transform extOreGroup = FindDeepChild(modelInstance.transform, "ExteriorConveyorOres");

            Transform[] convIn = CollectSortedChildren(intOreGroup, out Vector3[] inBakedCenters);
            Transform[] convOut = CollectSortedChildren(extOreGroup, out Vector3[] outBakedCenters);

            Material slatMat = bMats.TryGetValue("Mat_LightGrey", out Material lgMat) ? lgMat : m["AlloySilver"];
            Material slatAccentMat = bMats.TryGetValue("Mat_CyanSoft", out Material csMat) ? csMat : m["GlowCyan"];

            // İç mekan konveyör rayı üstünde kesintisiz kayan 8 adet taşıma çıtası
            var inSlatsRoot = new GameObject("InteriorRailSlats");
            inSlatsRoot.transform.SetParent(modelInstance.transform, false);
            var intakeSlats = new Transform[8];
            for (int i = 0; i < intakeSlats.Length; i++)
            {
                var slatGo = new GameObject($"IntRailSlat_{i}");
                slatGo.transform.SetParent(inSlatsRoot.transform, false);
                slatGo.transform.localPosition = new Vector3(Mathf.Lerp(2.88f, 1.62f, i / (float)intakeSlats.Length), 0.676f, -0.10f);
                MeshPart("Bar", meshes["BevelBox_Flat"], slatGo.transform, Vector3.zero, Vector3.zero, new Vector3(0.055f, 0.016f, 0.48f), slatMat);
                MeshPart("Glow", meshes["BevelBox_Flat"], slatGo.transform, new Vector3(0f, 0.008f, 0f), Vector3.zero, new Vector3(0.022f, 0.008f, 0.32f), slatAccentMat);
                intakeSlats[i] = slatGo.transform;
            }

            // Dış mekan konveyör rayı üstünde kesintisiz kayan 12 adet taşıma çıtası
            var outSlatsRoot = new GameObject("ExteriorRailSlats");
            outSlatsRoot.transform.SetParent(modelInstance.transform, false);
            var outputSlats = new Transform[12];
            for (int i = 0; i < outputSlats.Length; i++)
            {
                var slatGo = new GameObject($"ExtRailSlat_{i}");
                slatGo.transform.SetParent(outSlatsRoot.transform, false);
                slatGo.transform.localPosition = new Vector3(4.15f, 0.856f, Mathf.Lerp(-1.68f, 1.38f, i / (float)outputSlats.Length));
                MeshPart("Bar", meshes["BevelBox_Flat"], slatGo.transform, Vector3.zero, Vector3.zero, new Vector3(0.64f, 0.018f, 0.065f), slatMat);
                MeshPart("Glow", meshes["BevelBox_Flat"], slatGo.transform, new Vector3(0f, 0.009f, 0f), Vector3.zero, new Vector3(0.42f, 0.008f, 0.024f), slatAccentMat);
                outputSlats[i] = slatGo.transform;
            }

            var beltRenderersList = new List<Renderer>(2);
            if (intConvBeltTf != null && intConvBeltTf.TryGetComponent<Renderer>(out Renderer inBeltR)) beltRenderersList.Add(inBeltR);
            if (extConvBeltTf != null && extConvBeltTf.TryGetComponent<Renderer>(out Renderer outBeltR)) beltRenderersList.Add(outBeltR);

            // 3. ÖN GARAJ ENERJİ-ZIRH KAYAR KAPILARI (İç & Dış Görünür, Yaklaşınca veya [E] ile İki Yana Akıcı Açılır!)
            Material hullWhite = bMats.TryGetValue("Mat_WhiteHull", out Material wh) ? wh : m["CeramicWhite"];
            Material hullSlate = bMats.TryGetValue("Mat_DarkSlate", out Material ds) ? ds : m["SlateTrim"];
            Material energyMat = bMats.TryGetValue("Mat_EnergyShield", out Material es) ? es : m["ForcefieldGate"];
            Material cyanNeon  = bMats.TryGetValue("Mat_CyanGlow", out Material cg) ? cg : m["GlowCyan"];

            var portalGo = new GameObject("FrontEnergyAirlockPortal");
            portalGo.transform.SetParent(baseGo.transform, false);
            portalGo.transform.localPosition = new Vector3(0f, 0f, -3.06f);
            EnsureBoxCollider(portalGo, new Vector3(0f, 1.00f, 0f), new Vector3(2.20f, 1.65f, 0.90f));

            Transform frontSlideL = BuildBlenderGarageDoorLeaf(portalGo.transform, "FrontSlidingDoor_L", isLeft: true, meshes, hullWhite, hullSlate, energyMat, cyanNeon);
            Transform frontSlideR = BuildBlenderGarageDoorLeaf(portalGo.transform, "FrontSlidingDoor_R", isLeft: false, meshes, hullWhite, hullSlate, energyMat, cyanNeon);

            // 4. ETKİLEŞİM COLLIDER'LARI VE GİRİŞ / ÇIKIŞ / SİLO / KONSOL ÇAPALARI
            // 4a. Dış Garaj Giriş Platformu Tetikleyicisi (Garage_FloorPad üzerinde)
            var outsidePadGo = new GameObject("DoorEntryPadTrigger");
            outsidePadGo.transform.SetParent(baseGo.transform, false);
            outsidePadGo.transform.localPosition = new Vector3(0f, 0.34f, -3.82f);
            EnsureBoxCollider(outsidePadGo, new Vector3(0f, 0.20f, 0f), new Vector3(2.30f, 0.55f, 1.25f));

            // 4b. İç Mekan Ön Giriş Doğma Noktası & Çıkış Paspası (Garaj girişinin hemen içi, 4 Cam Silo + Hareketli Ray engelsiz tam karşında!)
            var insideFoyerSpot = new GameObject("DoorwayInsideSpawn");
            insideFoyerSpot.transform.SetParent(baseGo.transform, false);
            insideFoyerSpot.transform.localPosition = new Vector3(-0.48f, 0.34f, -1.55f);

            var exitPadGo = new GameObject("InteriorExitPadTrigger");
            exitPadGo.transform.SetParent(baseGo.transform, false);
            exitPadGo.transform.localPosition = new Vector3(0f, 0.36f, -2.38f);
            EnsureBoxCollider(exitPadGo, new Vector3(0f, 0.25f, 0f), new Vector3(1.85f, 0.60f, 0.80f));

            // 4c. 4 Cam Silo Kümesi Etkileşim Çapası ve Crosshair Collider'ı (Int_SiloPad üzerinde!)
            var siloClusterRoot = new GameObject("CentralGlassSilos");
            siloClusterRoot.transform.SetParent(baseGo.transform, false);
            siloClusterRoot.transform.localPosition = new Vector3(-1.04f, 0.37f, 0.72f);
            EnsureBoxCollider(siloClusterRoot, new Vector3(0f, 0.90f, 0f), new Vector3(2.35f, 1.90f, 2.35f));

            // 4d. Kavisli Hologram Konsolu Durma Noktası (Int_HoloDesk_0..4 önü)
            var consoleStandSpot = new GameObject("ConsoleStandAnchor");
            consoleStandSpot.transform.SetParent(baseGo.transform, false);
            consoleStandSpot.transform.localPosition = new Vector3(0.88f, 0.35f, 0.36f);

            // 4e. Çatı Drone İniş Noktası
            var helipadDropAnchor = new GameObject("RooftopHelipadDropPoint");
            helipadDropAnchor.transform.SetParent(baseGo.transform, false);
            helipadDropAnchor.transform.localPosition = new Vector3(-0.45f, 3.55f, 0.40f);

            // 4f. İç Mekan Aydınlatması (Kubbe içi + 4 Cam Silo + Hareketli Maden Rayı + Hologram Konsollar)
            AddPointLight(baseGo.transform, "SiloCyanInteriorLight", new Vector3(-1.00f, 2.25f, 0.70f), new Color(0.32f, 0.92f, 1.00f), 3.4f, 9.5f * StructureScale);
            AddPointLight(baseGo.transform, "ConveyorWorkLight",     new Vector3(-2.30f, 1.65f, 0.10f), new Color(0.98f, 0.84f, 0.56f), 2.4f, 6.5f * StructureScale);
            AddPointLight(baseGo.transform, "ConsoleHoloLight",      new Vector3( 1.05f, 1.75f, 0.35f), new Color(0.30f, 0.90f, 1.00f), 2.2f, 6.5f * StructureScale);
            AddPointLight(baseGo.transform, "GarageEntryGlowLight",  new Vector3( 0.00f, 1.60f, -2.95f), new Color(0.40f, 0.94f, 1.00f), 2.0f, 5.5f * StructureScale);

            // DroneHub ve RefineryStation'ı bu Ana Üsse bağla!
            if (refinery != null)
            {
                ClearChildren(refinery.transform);
                refinery.transform.position = BaseWorldOrigin;
                refinery.transform.localScale = Vector3.one * StructureScale;
                var rSo = new SerializedObject(refinery);
                rSo.FindProperty("droneDropPoint").objectReferenceValue = helipadDropAnchor.transform;
                rSo.ApplyModifiedPropertiesWithoutUndo();
                EnsureTriggerlessBounds(refinery.gameObject);
                EditorUtility.SetDirty(refinery);
            }

            if (hub != null)
            {
                Transform heroSpawn = hub.transform.Find("ColonyHeroSpawnPoint");
                if (heroSpawn != null) heroSpawn.SetParent(colonyRoot.transform, true);

                ClearChildren(hub.transform);
                hub.transform.position = BaseWorldOrigin + new Vector3(-0.45f, 1.05f, 0.40f) * StructureScale;
                hub.transform.localScale = Vector3.one * StructureScale;
                EnsureTriggerlessBounds(hub.gameObject);
                EditorUtility.SetDirty(hub);
            }

            baseCtrl.WireReferences(
                exteriorDomeGroup != null ? exteriorDomeGroup.gameObject : null,
                null,
                doorLeftWing,
                doorRightWing,
                outsidePadGo.transform,
                insideFoyerSpot.transform,
                consoleStandSpot.transform,
                siloClusterRoot.transform,
                helipadDropAnchor.transform,
                orePiles,
                convIn,
                convOut,
                refinery,
                frontSlideL,
                frontSlideR,
                sideDoorLeftWing,
                sideDoorRightWing,
                intakeSlats,
                outputSlats,
                beltRenderersList.ToArray(),
                cartInnerRoot,
                laserBotPivot,
                inBakedCenters,
                outBakedCenters,
                blenderLayout: true);

            EditorUtility.SetDirty(baseGo);
        }

        private static Transform BuildBlenderGarageDoorLeaf(
            Transform portalParent,
            string name,
            bool isLeft,
            Dictionary<string, Mesh> meshes,
            Material hullWhite,
            Material hullSlate,
            Material energyMat,
            Material cyanNeon)
        {
            var leaf = new GameObject(name);
            leaf.transform.SetParent(portalParent, false);
            float sign = isLeft ? -1f : 1f;
            // Garaj açıklığı (ColonyHabitatBase yerel): genişlik ~1.67 (-0.835 .. +0.835), taban Y = 0.39, tavan Y = 1.60
            leaf.transform.localPosition = new Vector3(sign * 0.42f, 0.99f, 0f);

            // Ana şeffaf mavi enerji-kalkan camı
            Prim("EnergyGlassPane", PrimitiveType.Cube, leaf.transform, Vector3.zero, Vector3.zero, new Vector3(0.82f, 1.18f, 0.045f), energyMat);
            // Üst / Alt / Dış kenar beyaz-arduvaz zırh çerçevesi
            MeshPart("TopFrame",   meshes["BevelBox_Flat"], leaf.transform, new Vector3(0f,  0.57f, 0f), Vector3.zero, new Vector3(0.84f, 0.11f, 0.10f), hullWhite);
            MeshPart("BotFrame",   meshes["BevelBox_Flat"], leaf.transform, new Vector3(0f, -0.57f, 0f), Vector3.zero, new Vector3(0.84f, 0.11f, 0.10f), hullSlate);
            MeshPart("OuterFrame", meshes["BevelBox_Flat"], leaf.transform, new Vector3(sign * 0.38f, 0f, 0f), Vector3.zero, new Vector3(0.11f, 1.22f, 0.10f), hullWhite);
            // Orta dikey parlayan camgöbeği kilit şeridi & çapraz destek kirişi
            MeshPart("SeamNeon",   meshes["BevelBox_Flat"], leaf.transform, new Vector3(-sign * 0.39f, 0f, 0f), Vector3.zero, new Vector3(0.045f, 1.08f, 0.08f), cyanNeon);
            MeshPart("DiagBrace",  meshes["BevelBox_Flat"], leaf.transform, new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, sign * 32f), new Vector3(0.74f, 0.055f, 0.065f), hullSlate);
            return leaf.transform;
        }

        private static Dictionary<string, Material> EnsureBlenderBaseMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder(MatDir);
            EnsureFolder(BlenderMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Texture2D beltTreadTex = EnsureConveyorBeltTreadTexture($"{TexDir}/Tex_ConveyorBeltTread.asset");

            var specs = new (string name, Color baseCol, float metallic, float roughness, float alpha, Color emission, float emissionStrength, bool transparent)[]
            {
                ("Mat_WhiteHull",    new Color(0.80f, 0.84f, 0.90f, 1f), 0.15f, 0.38f, 1.00f, Color.black, 0.0f, false),
                ("Mat_LightGrey",    new Color(0.56f, 0.61f, 0.69f, 1f), 0.25f, 0.42f, 1.00f, Color.black, 0.0f, false),
                ("Mat_DarkSlate",    new Color(0.18f, 0.23f, 0.31f, 1f), 0.35f, 0.45f, 1.00f, Color.black, 0.0f, false),
                ("Mat_DarkerMetal",  new Color(0.11f, 0.14f, 0.20f, 1f), 0.45f, 0.40f, 1.00f, Color.black, 0.0f, false),
                ("Mat_RibBlue",      new Color(0.18f, 0.38f, 0.72f, 1f), 0.25f, 0.35f, 1.00f, Color.black, 0.0f, false),
                ("Mat_AstroBlue",    new Color(0.14f, 0.40f, 0.86f, 1f), 0.20f, 0.35f, 1.00f, Color.black, 0.0f, false),
                ("Mat_OrangeAccent", new Color(0.86f, 0.45f, 0.18f, 1f), 0.12f, 0.40f, 1.00f, Color.black, 0.0f, false),
                ("Mat_HazardYellow", new Color(0.94f, 0.74f, 0.12f, 1f), 0.10f, 0.38f, 1.00f, Color.black, 0.0f, false),
                ("Mat_BeltRubber",   new Color(0.24f, 0.28f, 0.34f, 1f), 0.12f, 0.62f, 1.00f, Color.black, 0.0f, false),
                ("Mat_ScreenBG",     new Color(0.06f, 0.16f, 0.26f, 1f), 0.10f, 0.15f, 1.00f, new Color(0.06f, 0.24f, 0.38f), 1.3f, false),
                ("Mat_CyanGlow",     new Color(0.12f, 0.88f, 0.98f, 1f), 0.10f, 0.20f, 1.00f, new Color(0.15f, 0.92f, 1.00f), 2.8f, false),
                ("Mat_CyanSoft",     new Color(0.16f, 0.78f, 0.92f, 1f), 0.10f, 0.25f, 1.00f, new Color(0.16f, 0.86f, 0.96f), 1.8f, false),
                ("Mat_MagentaGlow",  new Color(0.88f, 0.22f, 0.78f, 1f), 0.10f, 0.25f, 1.00f, new Color(0.95f, 0.26f, 0.86f), 2.4f, false),
                ("Mat_LaserBeam",    new Color(0.28f, 0.96f, 1.00f, 1f), 0.10f, 0.10f, 1.00f, new Color(0.30f, 0.96f, 1.00f), 4.2f, false),
                ("Mat_OreCyan",      new Color(0.16f, 0.84f, 0.96f, 1f), 0.20f, 0.20f, 1.00f, new Color(0.20f, 0.88f, 1.00f), 2.1f, false),
                ("Mat_OreOrange",    new Color(0.90f, 0.42f, 0.16f, 1f), 0.25f, 0.30f, 1.00f, new Color(0.85f, 0.36f, 0.12f), 0.8f, false),
                ("Mat_OrePurple",    new Color(0.66f, 0.20f, 0.94f, 1f), 0.15f, 0.20f, 1.00f, new Color(0.70f, 0.24f, 1.00f), 2.0f, false),
                ("Mat_OreYellow",    new Color(0.96f, 0.76f, 0.16f, 1f), 0.30f, 0.25f, 1.00f, new Color(0.96f, 0.72f, 0.16f), 1.2f, false),
                ("Mat_GlassSilo",    new Color(0.62f, 0.92f, 1.00f, 0.26f), 0.05f, 0.08f, 0.26f, new Color(0.08f, 0.36f, 0.48f), 0.35f, true),
                ("Mat_EnergyShield", new Color(0.22f, 0.88f, 1.00f, 0.42f), 0.10f, 0.15f, 0.42f, new Color(0.20f, 0.88f, 1.00f), 1.6f, true),
                ("Mat_HoloScreen",   new Color(0.18f, 0.88f, 1.00f, 0.44f), 0.10f, 0.10f, 0.44f, new Color(0.18f, 0.90f, 1.00f), 2.0f, true),
            };

            var dict = new Dictionary<string, Material>(specs.Length);
            foreach (var s in specs)
            {
                string path = $"{BlenderMatDir}/{s.name}.mat";
                Material mat = LoadOrCreateMat(path, lit);
                float smoothness = Mathf.Clamp01(1f - s.roughness);

                if (s.transparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", s.baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", s.baseCol);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", s.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                if (s.name == "Mat_BeltRubber" && beltTreadTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", beltTreadTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", beltTreadTex);
                }

                if (s.emissionStrength > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", s.emission * s.emissionStrength);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[s.name] = mat;
            }
            return dict;
        }

        private static Texture2D EnsureConveyorBeltTreadTexture(string assetPath)
        {
            EnsureFolder("Assets/_Game/Art/Textures");
            EnsureFolder(TexDir);

            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null) return existing;

            const int w = 128;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Tex_ConveyorBeltTread",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool stripeX = (x % 32) < 6;
                    bool stripeY = (y % 32) < 6;
                    bool edge = x < 8 || x >= w - 8 || y < 8 || y >= h - 8;
                    if (edge)
                    {
                        pixels[y * w + x] = new Color32(45, 195, 225, 255);
                    }
                    else if (stripeX || stripeY)
                    {
                        pixels[y * w + x] = new Color32(150, 170, 195, 255);
                    }
                    else
                    {
                        pixels[y * w + x] = new Color32(42, 48, 58, 255);
                    }
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            AssetDatabase.CreateAsset(tex, assetPath);
            EditorUtility.SetDirty(tex);
            return tex;
        }

        private static void ApplyBlenderMaterialsRecursively(Transform root, Dictionary<string, Material> bMats)
        {
            Material fallback = null;
            if (!bMats.TryGetValue("Mat_WhiteHull", out fallback) && !bMats.TryGetValue("Armor_Gray", out fallback))
            {
                foreach (var kv in bMats) { fallback = kv.Value; break; }
            }
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] src = r.sharedMaterials;
                if (src == null || src.Length == 0)
                {
                    r.sharedMaterial = fallback;
                    continue;
                }
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string key = src[i] != null ? src[i].name.Replace(" (Instance)", "").Trim() : "";
                    int dot = key.IndexOf('.');
                    if (dot > 0 && !bMats.ContainsKey(key)) key = key.Substring(0, dot);
                    dst[i] = bMats.TryGetValue(key, out Material mapped) ? mapped : fallback;
                }
                r.sharedMaterials = dst;
            }
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent == null) return null;
            foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }

        private static Transform WrapWithBottomPivot(Transform target, string pivotName, float baseFloorLocalY)
        {
            Transform parent = target.parent;
            Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
            Vector3 pivotLocal = new Vector3(0f, baseFloorLocalY, 0f);
            if (rends.Length > 0 && parent != null)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                Vector3 localCenter = parent.InverseTransformPoint(b.center);
                pivotLocal = new Vector3(localCenter.x, baseFloorLocalY, localCenter.z);
            }
            return WrapWithCustomPivot(target, pivotName, pivotLocal);
        }

        private static Transform WrapWithCustomPivot(Transform target, string pivotName, Vector3 pivotLocalPos)
        {
            Transform parent = target.parent;
            var pivot = new GameObject(pivotName);
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pivotLocalPos;
            pivot.transform.localRotation = Quaternion.identity;
            pivot.transform.localScale = Vector3.one;
            target.SetParent(pivot.transform, true);
            return pivot.transform;
        }

        private static Transform[] CollectSortedChildren(Transform group, out Vector3[] bakedLocalCenters)
        {
            if (group == null || group.childCount == 0)
            {
                bakedLocalCenters = System.Array.Empty<Vector3>();
                return System.Array.Empty<Transform>();
            }
            var list = new List<Transform>(group.childCount);
            for (int i = 0; i < group.childCount; i++) list.Add(group.GetChild(i));
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            bakedLocalCenters = new Vector3[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                Renderer r = list[i].GetComponentInChildren<Renderer>(true);
                if (r != null)
                {
                    bakedLocalCenters[i] = group.InverseTransformPoint(r.bounds.center);
                }
            }
            return list.ToArray();
        }

        private static void BuildExteriorDomedHabitatAndHelipad(Transform parent, Dictionary<string, Mesh> meshes, Dictionary<string, Material> m)
        {
            // 1. SOL KANAT: Yuvarlatılmış İnci-Beyaz Alt Gövde + Kobalt Kaburgalar + Turuncu Kapaklar + Kubbe (Resim 1 & 2!)
            var domeWing = new GameObject("LeftDomedHabitatWing");
            domeWing.transform.SetParent(parent, false);
            domeWing.transform.localPosition = new Vector3(-1.35f, 0f, 0.45f);

            // Alt silindirik/sekizgen gövde
            Prim("LowerBaseCollar", PrimitiveType.Cylinder, domeWing.transform, new Vector3(0f, 0.22f, 0f), Vector3.zero, new Vector3(5.45f, 0.22f, 5.45f), m["SlateTrim"]);
            Prim("LowerWhiteWall", PrimitiveType.Cylinder, domeWing.transform, new Vector3(0f, 1.12f, 0f), Vector3.zero, new Vector3(5.18f, 0.92f, 5.18f), m["CeramicWhite"]);
            Prim("UpperCollarRing", PrimitiveType.Cylinder, domeWing.transform, new Vector3(0f, 2.02f, 0f), Vector3.zero, new Vector3(5.32f, 0.14f, 5.32f), m["CeramicWhite"]);

            // Sol-ön turuncu zırh kapağı + üzerindeki pembe-mor neon şerit (Resim 1 & 2 sol alt!)
            MeshPart("FrontOrangeHatch", meshes["BevelBox_Unit"], domeWing.transform, new Vector3(-1.32f, 0.88f, -2.26f), new Vector3(0f, 28f, 0f), new Vector3(1.12f, 0.95f, 0.28f), m["HabitatOrange"]);
            MeshPart("FrontMagentaStrip", meshes["BevelBox_Flat"], domeWing.transform, new Vector3(-1.32f, 1.52f, -2.28f), new Vector3(0f, 28f, 0f), new Vector3(1.06f, 0.11f, 0.22f), m["GlowMagenta"]);

            // Üst Jeodezik Yuvarlak Kubbe + 8 Kobalt Mavi Kaburga + Turuncu Plakalar + Neon Işıklar!
            var domeTop = new GameObject("GeodesicDomeRoof");
            domeTop.transform.SetParent(domeWing.transform, false);
            domeTop.transform.localPosition = new Vector3(0f, 2.08f, 0f);

            MeshPart("DomeWhiteShell", meshes["Dome_Shell"], domeTop.transform, Vector3.zero, Vector3.zero, Vector3.one, m["CeramicWhite"]);

            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f;
                MeshPart($"CobaltRib_{i}", meshes["Dome_Rib"], domeTop.transform, Vector3.zero, new Vector3(0f, ang, 0f), Vector3.one, m["HabitatCobalt"]);

                // Aralardaki turuncu kubbe plakaları ve camgöbeği + macenta neon ışık çizgileri (Resim 1 & 2!)
                if (i % 2 == 1)
                {
                    var sector = new GameObject($"DomeAccentSector_{i}");
                    sector.transform.SetParent(domeTop.transform, false);
                    sector.transform.localRotation = Quaternion.Euler(0f, ang + 22.5f, 0f);

                    MeshPart("OrangePad", meshes["BevelBox_Unit"], sector.transform, new Vector3(0f, 1.26f, -2.02f), new Vector3(36f, 0f, 0f), new Vector3(0.95f, 0.48f, 0.18f), m["HabitatOrange"]);
                    MeshPart("CyanSlot", meshes["BevelBox_Flat"], sector.transform, new Vector3(0f, 0.86f, -2.34f), new Vector3(24f, 0f, 0f), new Vector3(0.92f, 0.11f, 0.14f), m["GlowCyan"]);
                    MeshPart("MagentaSlot", meshes["BevelBox_Flat"], sector.transform, new Vector3(0f, 0.48f, -2.52f), new Vector3(14f, 0f, 0f), new Vector3(1.08f, 0.11f, 0.14f), m["GlowMagenta"]);
                }
                else
                {
                    var sector = new GameObject($"DomeWindowSector_{i}");
                    sector.transform.SetParent(domeTop.transform, false);
                    sector.transform.localRotation = Quaternion.Euler(0f, ang + 22.5f, 0f);

                    MeshPart("VertCyanWin", meshes["BevelBox_Flat"], sector.transform, new Vector3(0f, 0.88f, -2.34f), new Vector3(24f, 0f, 0f), new Vector3(0.32f, 0.52f, 0.14f), m["GlowCyan"]);
                    MeshPart("BotCyanStrip", meshes["BevelBox_Flat"], sector.transform, new Vector3(0f, 0.22f, -2.58f), Vector3.zero, new Vector3(0.98f, 0.10f, 0.14f), m["GlowCyan"]);
                }
            }

            // Kubbe Tepe Kare Camgöbeği Tavan Penceresi + 4 Turuncu Klips (Resim 1 & 2 tepe detayı!)
            MeshPart("SkylightFrame", meshes["BevelBox_Unit"], domeTop.transform, new Vector3(0f, 2.08f, 0f), new Vector3(0f, 45f, 0f), new Vector3(1.58f, 0.24f, 1.58f), m["SlateTrim"]);
            MeshPart("SkylightGlow", meshes["BevelBox_Flat"], domeTop.transform, new Vector3(0f, 2.16f, 0f), new Vector3(0f, 45f, 0f), new Vector3(1.18f, 0.14f, 1.18f), m["GlowCyan"]);
            for (int c = 0; c < 4; c++)
            {
                var clampPivot = new GameObject($"SkylightClamp_{c}");
                clampPivot.transform.SetParent(domeTop.transform, false);
                clampPivot.transform.localRotation = Quaternion.Euler(0f, c * 90f + 45f, 0f);
                MeshPart("OrangeClamp", meshes["BevelBox_Unit"], clampPivot.transform, new Vector3(0f, 1.98f, -1.02f), new Vector3(22f, 0f, 0f), new Vector3(0.62f, 0.22f, 0.42f), m["HabitatOrange"]);
            }

            // 2. SAĞ KANAT: Kobalt-Beyaz-Turuncu Kargo Modülü + Üst Dairesel Neon Drone İniş Pisti (Resim 1 & 2!)
            var rightWing = new GameObject("RightCargoAndHelipadWing");
            rightWing.transform.SetParent(parent, false);
            rightWing.transform.localPosition = new Vector3(1.92f, 0f, 0.62f);

            MeshPart("RightWingBase", meshes["BevelBox_Unit"], rightWing.transform, new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(3.85f, 0.42f, 5.75f), m["SlateNavy"]);
            MeshPart("RightWingHull", meshes["BevelBox_Soft"], rightWing.transform, new Vector3(0f, 1.28f, 0f), Vector3.zero, new Vector3(3.68f, 1.82f, 5.55f), m["CeramicWhite"]);
            MeshPart("RightCobaltBand", meshes["BevelBox_Unit"], rightWing.transform, new Vector3(0.45f, 1.24f, -0.35f), Vector3.zero, new Vector3(2.88f, 1.88f, 2.65f), m["HabitatCobalt"]);
            MeshPart("RightOrangeCargo", meshes["BevelBox_Unit"], rightWing.transform, new Vector3(1.42f, 1.15f, -0.35f), Vector3.zero, new Vector3(1.05f, 1.48f, 1.15f), m["HabitatOrange"]);
            MeshPart("RightUnderglow", meshes["BevelBox_Flat"], rightWing.transform, new Vector3(1.82f, 0.42f, -0.35f), Vector3.zero, new Vector3(0.16f, 0.10f, 1.85f), m["GlowMagenta"]);

            // Çatıdaki Geniş Yuvarlak Neon Drone İniş Pisti (Resim 1'deki konsol/helipad!)
            var helipad = new GameObject("RooftopDroneHelipad");
            helipad.transform.SetParent(rightWing.transform, false);
            helipad.transform.localPosition = new Vector3(0.0f, 2.38f, -0.08f);

            Prim("HelipadCollar", PrimitiveType.Cylinder, helipad.transform, new Vector3(0f, -0.08f, 0f), Vector3.zero, new Vector3(4.36f, 0.16f, 4.36f), m["SlateTrim"]);
            Prim("HelipadRimCyan", PrimitiveType.Cylinder, helipad.transform, new Vector3(0f, -0.06f, 0f), Vector3.zero, new Vector3(4.42f, 0.045f, 4.42f), m["GlowCyan"]);
            Prim("HelipadTopSurface", PrimitiveType.Cylinder, helipad.transform, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(4.24f, 0.08f, 4.24f), m["HelipadDeck"]);

            // Eşmerkezli Camgöbeği ve Pembe-Mor Işıklı İniş Halkaları (Resim 1 birebir!)
            MeshPart("HeliRing_OuterCyan", meshes["Torus_Outer"], helipad.transform, new Vector3(0f, 0.13f, 0f), Vector3.zero, Vector3.one, m["GlowCyan"]);
            MeshPart("HeliRing_MidMagenta", meshes["Torus_Mid"], helipad.transform, new Vector3(0f, 0.13f, 0f), Vector3.zero, Vector3.one, m["GlowMagenta"]);
            MeshPart("HeliRing_InnerCyan", meshes["Torus_Inner"], helipad.transform, new Vector3(0f, 0.13f, 0f), Vector3.zero, Vector3.one, m["GlowCyan"]);

            // Merkezde Drone Cevher Vakum / Teslimat Cam Tüpü (Resim 1'de drone'un altındaki ışıklı kristal kapsül!)
            Prim("IntakeBase", PrimitiveType.Cylinder, helipad.transform, new Vector3(0f, 0.16f, 0f), Vector3.zero, new Vector3(0.56f, 0.08f, 0.56f), m["SlateTrim"]);
            MeshPart("IntakeGlass", meshes["HollowSiloGlass"], helipad.transform, new Vector3(0f, 0.20f, 0f), Vector3.zero, new Vector3(0.38f, 0.24f, 0.38f), m["SiloGlass"]);
            MeshPart("IntakeGlowingCore", meshes["CrystalChunk"], helipad.transform, new Vector3(0f, 0.24f, 0f), new Vector3(12f, 30f, 0f), new Vector3(0.55f, 0.45f, 0.55f), m["GlowOrange"]);
        }

        private static void BuildFrontAirlockPortal(
            Transform baseTransform,
            Vector3 localPos,
            Dictionary<string, Mesh> meshes,
            Dictionary<string, Material> m,
            out Transform leftWing,
            out Transform rightWing,
            out Transform doorwayCenter)
        {
            var portal = new GameObject("FrontEnergyAirlockPortal");
            portal.transform.SetParent(baseTransform, false);
            portal.transform.localPosition = localPos;
            EnsureBoxCollider(portal, new Vector3(0f, 1.25f, 0f), new Vector3(3.4f, 2.5f, 1.1f));

            doorwayCenter = new GameObject("DoorwayCenterAnchor").transform;
            doorwayCenter.SetParent(portal.transform, false);
            doorwayCenter.localPosition = new Vector3(0f, 0.2f, 0f);

            // Kapı arkasında koyu iç koridor derinliği (Beyaz kubbe duvarının kapıyı kapalı göstermesini engeller!)
            MeshPart("VestibuleDarkTunnel", meshes["BevelBox_Flat"], portal.transform, new Vector3(0f, 1.12f, 0.34f), Vector3.zero, new Vector3(2.32f, 2.02f, 0.65f), m["SlateNavy"]);

            // Eşik rampası (yürüyerek takılmadan giriş!)
            MeshPart("ThresholdRamp", meshes["BevelBox_Flat"], portal.transform, new Vector3(0f, 0.08f, -0.32f), new Vector3(8f, 0f, 0f), new Vector3(2.85f, 0.14f, 0.85f), m["SlateTrim"]);

            // Dış Beyaz & Arduvaz Pahlı Kapı Kemeri + Turuncu Üst Klips + Dikey Neon Camgöbeği Çizgiler (Resim 1 & 2!)
            MeshPart("PillarLeft", meshes["BevelBox_Unit"], portal.transform, new Vector3(-1.42f, 1.18f, 0f), Vector3.zero, new Vector3(0.58f, 2.36f, 0.72f), m["CeramicWhite"]);
            MeshPart("PillarRight", meshes["BevelBox_Unit"], portal.transform, new Vector3( 1.42f, 1.18f, 0f), Vector3.zero, new Vector3(0.58f, 2.36f, 0.72f), m["CeramicWhite"]);
            MeshPart("HeaderBeam", meshes["BevelBox_Unit"], portal.transform, new Vector3(0f, 2.26f, 0f), Vector3.zero, new Vector3(3.42f, 0.46f, 0.76f), m["CeramicWhite"]);
            MeshPart("HeaderOrangeCap", meshes["BevelBox_Unit"], portal.transform, new Vector3(0f, 2.46f, -0.04f), Vector3.zero, new Vector3(1.36f, 0.22f, 0.78f), m["HabitatOrange"]);

            MeshPart("LeftCyanStrip", meshes["BevelBox_Flat"], portal.transform, new Vector3(-1.48f, 1.05f, -0.34f), Vector3.zero, new Vector3(0.11f, 1.62f, 0.10f), m["GlowCyan"]);
            MeshPart("RightCyanStrip", meshes["BevelBox_Flat"], portal.transform, new Vector3( 1.48f, 1.05f, -0.34f), Vector3.zero, new Vector3(0.11f, 1.62f, 0.10f), m["GlowCyan"]);
            MeshPart("TopCyanStrip", meshes["BevelBox_Flat"], portal.transform, new Vector3(0f, 2.22f, -0.35f), Vector3.zero, new Vector3(1.22f, 0.11f, 0.10f), m["GlowCyan"]);

            // İki Yana Açılan Şeffaf X-Kirişli Hologram Enerji Kapısı Kanatları!
            var lwGo = new GameObject("DoorWingLeft");
            lwGo.transform.SetParent(portal.transform, false);
            lwGo.transform.localPosition = new Vector3(-0.56f, 1.08f, 0f);
            leftWing = lwGo.transform;

            Prim("ForcefieldPaneL", PrimitiveType.Cube, leftWing, Vector3.zero, Vector3.zero, new Vector3(1.12f, 1.88f, 0.05f), m["ForcefieldGate"]);
            MeshPart("StrutDiagL1", meshes["BevelBox_Flat"], leftWing, new Vector3(0.02f, 0.42f, -0.04f), new Vector3(0f, 0f, -38f), new Vector3(1.32f, 0.14f, 0.08f), m["AlloySilver"]);
            MeshPart("StrutDiagL2", meshes["BevelBox_Flat"], leftWing, new Vector3(0.02f, -0.42f, -0.04f), new Vector3(0f, 0f, 38f), new Vector3(1.32f, 0.14f, 0.08f), m["AlloySilver"]);

            var rwGo = new GameObject("DoorWingRight");
            rwGo.transform.SetParent(portal.transform, false);
            rwGo.transform.localPosition = new Vector3(0.56f, 1.08f, 0f);
            rightWing = rwGo.transform;

            Prim("ForcefieldPaneR", PrimitiveType.Cube, rightWing, Vector3.zero, Vector3.zero, new Vector3(1.12f, 1.88f, 0.05f), m["ForcefieldGate"]);
            MeshPart("StrutDiagR1", meshes["BevelBox_Flat"], rightWing, new Vector3(-0.02f, 0.42f, -0.04f), new Vector3(0f, 0f, 38f), new Vector3(1.32f, 0.14f, 0.08f), m["AlloySilver"]);
            MeshPart("StrutDiagR2", meshes["BevelBox_Flat"], rightWing, new Vector3(-0.02f, -0.42f, -0.04f), new Vector3(0f, 0f, -38f), new Vector3(1.32f, 0.14f, 0.08f), m["AlloySilver"]);

            // Merkezde Yuvarlak Şimşek Rozeti (Sol kanatla birlikte kayar)
            Prim("CenterBoltDisc", PrimitiveType.Cylinder, leftWing, new Vector3(0.56f, 0f, -0.05f), new Vector3(90f, 0f, 0f), new Vector3(0.54f, 0.05f, 0.54f), m["SlateTrim"]);
            Prim("CenterBoltGlow", PrimitiveType.Cylinder, leftWing, new Vector3(0.56f, 0f, -0.07f), new Vector3(90f, 0f, 0f), new Vector3(0.36f, 0.04f, 0.36f), m["GlowCyan"]);
        }

        private static void BuildInteriorBackWalls(Transform parent, Dictionary<string, Mesh> meshes, Dictionary<string, Material> m)
        {
            var walls = new GameObject("CutawayBackWalls");
            walls.transform.SetParent(parent, false);

            // 1. Kuzey (+Z) Sol-Üst Arka Duvar (3 Modüler Bölme + Üst/Dikey Camgöbeği Işık Şeritleri — Resim 3!)
            MeshPart("WallNorth_Core", meshes["BevelBox_Unit"], walls.transform, new Vector3(0f, 1.24f, 3.62f), Vector3.zero, new Vector3(7.92f, 2.25f, 0.36f), m["WallInterior"]);
            MeshPart("WallNorth_TopCrown", meshes["BevelBox_Unit"], walls.transform, new Vector3(0f, 2.28f, 3.62f), Vector3.zero, new Vector3(7.98f, 0.32f, 0.44f), m["CeramicWhite"]);

            float[] bayX = { -2.45f, 0f, 2.45f };
            for (int i = 0; i < bayX.Length; i++)
            {
                MeshPart($"NorthTopLight_{i}", meshes["BevelBox_Flat"], walls.transform, new Vector3(bayX[i], 2.02f, 3.42f), Vector3.zero, new Vector3(1.42f, 0.11f, 0.08f), m["GlowCyan"]);
                MeshPart($"NorthBayPanel_{i}", meshes["BevelBox_Unit"], walls.transform, new Vector3(bayX[i], 1.08f, 3.45f), Vector3.zero, new Vector3(1.78f, 1.38f, 0.12f), m["SlateTrim"]);
            }
            float[] pillarX = { -1.25f, 1.25f };
            for (int i = 0; i < pillarX.Length; i++)
            {
                MeshPart($"NorthPillar_{i}", meshes["BevelBox_Unit"], walls.transform, new Vector3(pillarX[i], 1.20f, 3.40f), Vector3.zero, new Vector3(0.32f, 2.05f, 0.22f), m["CeramicWhite"]);
                MeshPart($"NorthVertNeon_{i}", meshes["BevelBox_Flat"], walls.transform, new Vector3(pillarX[i], 1.15f, 3.29f), Vector3.zero, new Vector3(0.08f, 1.45f, 0.06f), m["GlowCyan"]);
            }

            // 2. Doğu (+X) Sağ-Üst Arka Duvar + Turuncu Çerçeveli Endüstriyel Duvar Terminali (Resim 3 sağ duvar!)
            MeshPart("WallEast_Core", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.82f, 1.24f, 0.55f), Vector3.zero, new Vector3(0.36f, 2.25f, 6.38f), m["WallInterior"]);
            MeshPart("WallEast_TopCrown", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.82f, 2.28f, 0.55f), Vector3.zero, new Vector3(0.44f, 0.32f, 6.44f), m["CeramicWhite"]);

            float[] bayZ = { 2.15f, -0.65f };
            for (int i = 0; i < bayZ.Length; i++)
            {
                MeshPart($"EastTopLight_{i}", meshes["BevelBox_Flat"], walls.transform, new Vector3(3.62f, 2.02f, bayZ[i]), Vector3.zero, new Vector3(0.08f, 0.11f, 1.48f), m["GlowCyan"]);
            }
            MeshPart("EastMidPillar", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.60f, 1.20f, 0.78f), Vector3.zero, new Vector3(0.22f, 2.05f, 0.32f), m["CeramicWhite"]);
            MeshPart("EastVertNeon", meshes["BevelBox_Flat"], walls.transform, new Vector3(3.49f, 1.15f, 0.78f), Vector3.zero, new Vector3(0.06f, 1.45f, 0.08f), m["GlowCyan"]);

            // Sağ duvardaki ikonik turuncu çerçeveli havalandırma/işleme ünitesi (Resim 3!)
            MeshPart("EastOrangeFrame", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.58f, 1.12f, -0.78f), Vector3.zero, new Vector3(0.20f, 1.25f, 1.88f), m["HabitatOrange"]);
            MeshPart("EastVentRecess", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.52f, 1.12f, -0.78f), Vector3.zero, new Vector3(0.18f, 0.92f, 1.48f), m["SlateTrim"]);
            MeshPart("EastSubBench", meshes["BevelBox_Unit"], walls.transform, new Vector3(3.32f, 0.42f, -0.78f), Vector3.zero, new Vector3(0.55f, 0.45f, 1.25f), m["AlloySilver"]);
        }

        private static void BuildLeftSideBulkheadHatch(Transform parent, Dictionary<string, Mesh> meshes, Dictionary<string, Material> m, Vector3 localPos)
        {
            var bh = new GameObject("LeftSideBulkheadHatch");
            bh.transform.SetParent(parent, false);
            bh.transform.localPosition = localPos;

            MeshPart("BulkheadWall", meshes["BevelBox_Unit"], bh.transform, new Vector3(0f, 1.15f, 0f), Vector3.zero, new Vector3(0.42f, 2.10f, 2.25f), m["CeramicWhite"]);
            MeshPart("ArchFrame", meshes["BevelBox_Unit"], bh.transform, new Vector3(-0.14f, 0.96f, 0f), Vector3.zero, new Vector3(0.36f, 1.75f, 1.65f), m["SlateTrim"]);
            MeshPart("HatchDoor", meshes["BevelBox_Unit"], bh.transform, new Vector3(-0.22f, 0.86f, 0f), Vector3.zero, new Vector3(0.24f, 1.18f, 1.12f), m["CeramicWhite"]);
            MeshPart("HatchOrangeTop", meshes["BevelBox_Unit"], bh.transform, new Vector3(-0.24f, 1.28f, 0f), Vector3.zero, new Vector3(0.24f, 0.24f, 0.92f), m["HabitatOrange"]);
            MeshPart("HatchCyanBar", meshes["BevelBox_Flat"], bh.transform, new Vector3(-0.34f, 0.84f, 0f), Vector3.zero, new Vector3(0.06f, 0.10f, 0.56f), m["GlowCyan"]);
        }

        private static Transform BuildSingleGlassSilo(
            Transform parent,
            string name,
            Vector3 localPos,
            Dictionary<string, Mesh> meshes,
            Dictionary<string, Material> m,
            Material orePrimary,
            Material oreAccent)
        {
            var silo = new GameObject(name);
            silo.transform.SetParent(parent, false);
            silo.transform.localPosition = localPos;

            // Alt kaide + parlak camgöbeği halka
            MeshPart("BaseCollar", meshes["BevelBox_Unit"], silo.transform, new Vector3(0f, 0.14f, 0f), Vector3.zero, new Vector3(1.36f, 0.28f, 1.36f), m["SlateTrim"]);
            MeshPart("BaseNeon", meshes["BevelBox_Flat"], silo.transform, new Vector3(0f, 0.30f, 0f), Vector3.zero, new Vector3(1.24f, 0.06f, 1.24f), m["GlowCyan"]);

            // 4 Köşe Beyaz/Gri Taşıyıcı Kolon + Mor/Turuncu Durum Işıkları (Resim 3!)
            Vector2[] corners = { new Vector2(-0.54f, -0.54f), new Vector2(0.54f, -0.54f), new Vector2(-0.54f, 0.54f), new Vector2(0.54f, 0.54f) };
            for (int c = 0; c < 4; c++)
            {
                MeshPart($"CornerPost_{c}", meshes["BevelBox_Unit"], silo.transform, new Vector3(corners[c].x, 1.16f, corners[c].y), Vector3.zero, new Vector3(0.24f, 1.78f, 0.24f), m["CeramicWhite"]);
                MeshPart($"PostLed_{c}", meshes["BevelBox_Flat"], silo.transform, new Vector3(corners[c].x * 1.16f, 0.48f, corners[c].y * 1.16f), Vector3.zero, new Vector3(0.08f, 0.24f, 0.08f), c % 2 == 0 ? m["GlowViolet"] : m["GlowOrange"]);
            }

            // Üst Kapak + Camgöbeği Tavan Halkası
            MeshPart("TopNeon", meshes["BevelBox_Flat"], silo.transform, new Vector3(0f, 2.02f, 0f), Vector3.zero, new Vector3(1.24f, 0.06f, 1.24f), m["GlowCyan"]);
            MeshPart("TopCap", meshes["BevelBox_Unit"], silo.transform, new Vector3(0f, 2.16f, 0f), Vector3.zero, new Vector3(1.34f, 0.24f, 1.34f), m["AlloySilver"]);

            // İÇERİDEKİ DİNAMİK 3D KRİSTAL / CEVHER YIĞINI (Doluluk oranına göre yükselir!)
            var pilePivot = new GameObject("StoredOrePile");
            pilePivot.transform.SetParent(silo.transform, false);
            pilePivot.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            pilePivot.transform.localScale = new Vector3(1f, 0.45f, 1f);

            Vector3[] chunkPositions =
            {
                new Vector3( 0.00f, 0.02f,  0.00f),
                new Vector3(-0.24f, 0.02f, -0.20f),
                new Vector3( 0.24f, 0.02f, -0.18f),
                new Vector3(-0.20f, 0.02f,  0.24f),
                new Vector3( 0.22f, 0.02f,  0.22f),
                new Vector3( 0.04f, 0.42f, -0.06f),
                new Vector3(-0.12f, 0.38f,  0.10f),
            };
            for (int k = 0; k < chunkPositions.Length; k++)
            {
                float s = k == 0 ? 1.35f : 0.95f;
                MeshPart($"OreChunk_{k}", meshes["CrystalChunk"], pilePivot.transform, chunkPositions[k], new Vector3(k * 9f - 12f, k * 53f, (k % 3 - 1) * 14f), new Vector3(s, s * 1.35f, s), k % 3 == 0 ? oreAccent : orePrimary);
            }

            // ŞEFFAF CAM GÖVDE (En son eklenir ki içindeki cevherler net görünsün!)
            MeshPart("TransparentGlassChamber", meshes["HollowSiloGlass"], silo.transform, new Vector3(0f, 0.30f, 0f), Vector3.zero, Vector3.one, m["SiloGlass"]);

            return pilePivot.transform;
        }

        private static Transform[] BuildConveyorBelt(
            Transform parent,
            string name,
            Vector3 localPos,
            float yaw,
            Dictionary<string, Mesh> meshes,
            Dictionary<string, Material> m,
            Material matA,
            Material matB)
        {
            var conv = new GameObject(name);
            conv.transform.SetParent(parent, false);
            conv.transform.localPosition = localPos;
            conv.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            MeshPart("Leg1", meshes["BevelBox_Unit"], conv.transform, new Vector3(0f, 0.16f, -0.45f), Vector3.zero, new Vector3(0.46f, 0.32f, 0.14f), m["SlateTrim"]);
            MeshPart("Leg2", meshes["BevelBox_Unit"], conv.transform, new Vector3(0f, 0.16f,  0.45f), Vector3.zero, new Vector3(0.46f, 0.32f, 0.14f), m["SlateTrim"]);
            MeshPart("Frame", meshes["BevelBox_Unit"], conv.transform, new Vector3(0f, 0.34f, 0f), Vector3.zero, new Vector3(0.58f, 0.12f, 1.48f), m["AlloySilver"]);

            var beltSurface = new GameObject("BeltTrack");
            beltSurface.transform.SetParent(conv.transform, false);
            beltSurface.transform.localPosition = new Vector3(0f, 0.36f, 0f);
            MeshPart("RubberTrack", meshes["BevelBox_Flat"], beltSurface.transform, Vector3.zero, Vector3.zero, new Vector3(0.44f, 0.08f, 1.40f), m["ConveyorBelt"]);

            var items = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                var item = MeshPart($"MovingOre_{i}", meshes["CrystalChunk"], beltSurface.transform, new Vector3(0f, 0.18f, i == 0 ? -0.35f : 0.35f), new Vector3(10f, i * 70f, -8f), new Vector3(0.55f, 0.42f, 0.55f), i == 0 ? matA : matB);
                items[i] = item.transform;
            }
            return items;
        }

        private static void UpgradeDroneToDuctedQuadcopter(DroneController drone, Dictionary<string, Material> m, Dictionary<string, Mesh> meshes)
        {
            Transform vr = drone.transform.Find("VisualRoot");
            if (vr == null) return;

            SetMat(vr.Find("BodyShell"), m["CeramicWhite"]);
            SetMat(vr.Find("TopCap"), m["HabitatOrange"]);
            SetMat(vr.Find("FrontEye"), m["GlowCyan"]);
            SetMat(vr.Find("CargoCrystal"), m["GlowGold"]);
            SetMat(vr.Find("MiningLaser"), m["GlowCyan"]);

            // Resim 1 & 2'deki 4 Beyaz Dairesel Pervane Koruma Halkası (Ducted Shroud)
            Vector3[] armOffsets =
            {
                new Vector3( 0.48f, 0.05f,  0.48f),
                new Vector3(-0.48f, 0.05f,  0.48f),
                new Vector3( 0.48f, 0.05f, -0.48f),
                new Vector3(-0.48f, 0.05f, -0.48f)
            };
            for (int i = 0; i < armOffsets.Length; i++)
            {
                string shroudName = $"DuctShroud_{i}";
                Transform old = vr.Find(shroudName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
                MeshPart(shroudName, meshes["Torus_RotorDuct"], vr, armOffsets[i] + Vector3.up * 0.04f, Vector3.zero, Vector3.one, m["CeramicWhite"]);
            }
        }

        private static Vector3 SampleRandomUnitSphere(System.Random rng)
        {
            float u = (float)rng.NextDouble() * 2f - 1f; // cos(theta) in [-1, 1] -> tam küre üzerinde düzgün (uniform) dağılım!
            float phi = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float s = Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
            return new Vector3(s * Mathf.Cos(phi), u, s * Mathf.Sin(phi));
        }

        private static bool TrySampleClearSphereDirectionInRange(
            System.Random rng,
            float featureRadius,
            float minDistFromBase,
            float maxDistFromBase,
            out Vector3 clearDir)
        {
            for (int attempt = 0; attempt < 260; attempt++)
            {
                Vector3 dir = SampleRandomUnitSphere(rng);
                Vector3 candidatePos = SphericalPlanetMath.GetSurfacePointFromNormal(dir, 0f);
                float distBase = Vector3.Distance(candidatePos, BaseWorldOrigin);
                if (distBase < minDistFromBase || distBase > maxDistFromBase) continue;

                bool overlaps = false;
                for (int i = 0; i < OccupiedSphereFeatures.Count; i++)
                {
                    Vector4 occ = OccupiedSphereFeatures[i];
                    float dx = candidatePos.x - occ.x;
                    float dy = candidatePos.y - occ.y;
                    float dz = candidatePos.z - occ.z;
                    float minD = featureRadius + occ.w;
                    if (dx * dx + dy * dy + dz * dz < minD * minD)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                {
                    clearDir = dir;
                    return true;
                }
            }

            clearDir = Vector3.down;
            return false;
        }

        private static bool TrySampleClearSphereDirection(System.Random rng, float featureRadius, out Vector3 clearDir)
        {
            for (int attempt = 0; attempt < 90; attempt++)
            {
                Vector3 dir = SampleRandomUnitSphere(rng);
                Vector3 candidatePos = SphericalPlanetMath.GetSurfacePointFromNormal(dir, 0f);

                bool overlaps = false;
                for (int i = 0; i < OccupiedSphereFeatures.Count; i++)
                {
                    Vector4 occ = OccupiedSphereFeatures[i];
                    float dx = candidatePos.x - occ.x;
                    float dy = candidatePos.y - occ.y;
                    float dz = candidatePos.z - occ.z;
                    float minD = featureRadius + occ.w;
                    if (dx * dx + dy * dy + dz * dz < minD * minD)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                {
                    clearDir = dir;
                    return true;
                }
            }

            clearDir = Vector3.down;
            return false;
        }

        private static GameObject PlaceSphericalLandmark(
            string name,
            Mesh mesh,
            Transform parent,
            Vector3 unitNormal,
            float yawDegrees,
            float uniformScale,
            Material[] submeshMaterials,
            float obstacleRadiusFactor,
            float reserveFactor)
        {
            Vector3 n = unitNormal.normalized;
            // Küre eğriliği nedeniyle geniş tabanların havada kalmaması için hafifçe (-0.28m) yüzeye göm
            Vector3 worldPos = SphericalPlanetMath.GetSurfacePointFromNormal(n, -0.28f);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(n, yawDegrees);
            go.transform.localScale = Vector3.one * uniformScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = submeshMaterials;

            if (obstacleRadiusFactor > 0.01f)
            {
                var obs = go.AddComponent<SphericalSurfaceObstacle>();
                obs.Configure(uniformScale * obstacleRadiusFactor);
                EditorUtility.SetDirty(obs);
            }

            OccupiedSphereFeatures.Add(new Vector4(worldPos.x, worldPos.y, worldPos.z, uniformScale * reserveFactor));
            return go;
        }

        private static void BuildSphericalCrystalPatch(
            Transform parent,
            Mesh crystalMesh,
            Vector3 unitNormal,
            float scale,
            Material primaryGlow,
            Material secondaryGlow)
        {
            Vector3 n = unitNormal.normalized;
            var p = new GameObject("SurfaceCrystalPatch");
            p.transform.SetParent(parent, false);
            p.transform.position = SphericalPlanetMath.GetSurfacePointFromNormal(n, -0.04f);
            p.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(n, 0f);
            p.transform.localScale = Vector3.one * scale;

            MeshPart("MainCluster", crystalMesh, p.transform, Vector3.zero, new Vector3(8f, 20f, -6f), new Vector3(0.95f, 0.92f, 0.95f), primaryGlow);
            MeshPart("SubClusterA", crystalMesh, p.transform, new Vector3(0.32f, 0f, 0.14f), new Vector3(-12f, 65f, 14f), new Vector3(0.62f, 0.65f, 0.62f), primaryGlow);
            MeshPart("SubClusterB", crystalMesh, p.transform, new Vector3(-0.28f, 0f, -0.18f), new Vector3(14f, -35f, -12f), new Vector3(0.55f, 0.48f, 0.55f), secondaryGlow);
        }

        private static void BuildSphericalGravelCluster(
            Transform parent,
            string name,
            Mesh boulderMesh,
            Vector3 unitNormal,
            System.Random rng,
            Material rockMat,
            Material shadowMat)
        {
            Vector3 n = unitNormal.normalized;
            var cluster = new GameObject(name);
            cluster.transform.SetParent(parent, false);
            cluster.transform.position = SphericalPlanetMath.GetSurfacePointFromNormal(n, -0.05f);
            cluster.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(n, (float)(rng.NextDouble() * 360.0));

            // Referans görseldeki doğal çöl çakıl ve kaya kümesi (1-2 orta boy kaya + 6-9 ufak çakıl taşı)
            float mainScale = Mathf.Lerp(1.6f, 3.4f, (float)rng.NextDouble());
            MeshPart(
                "MainBoulder",
                boulderMesh,
                cluster.transform,
                Vector3.zero,
                new Vector3(0f, (float)(rng.NextDouble() * 360.0), 0f),
                new Vector3(mainScale, mainScale * Mathf.Lerp(0.55f, 0.85f, (float)rng.NextDouble()), mainScale * 0.88f),
                rockMat);

            int pebbleCount = 5 + rng.Next(5);
            for (int i = 0; i < pebbleCount; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = Mathf.Lerp(2.2f, 9.5f, (float)rng.NextDouble());
                float ps = Mathf.Lerp(0.55f, 1.45f, (float)rng.NextDouble());
                MeshPart(
                    $"Pebble_{i}",
                    boulderMesh,
                    cluster.transform,
                    new Vector3(Mathf.Cos(ang) * dist, -0.04f, Mathf.Sin(ang) * dist),
                    new Vector3(0f, (float)(rng.NextDouble() * 360.0), 0f),
                    new Vector3(ps, ps * 0.55f, ps * 0.82f),
                    (i % 3 == 0) ? shadowMat : rockMat);
            }
        }

        private static void RebuildMiningStationVisuals(MiningStation mine, Dictionary<string, Material> m, Dictionary<string, Mesh> meshes, int oreVariant)
        {
            Transform hover = mine.transform.Find("DroneHoverPoint");
            ClearChildren(mine.transform, hover != null ? new HashSet<string> { "DroneHoverPoint" } : null);
            if (hover == null)
            {
                var hp = new GameObject("DroneHoverPoint");
                hp.transform.SetParent(mine.transform, false);
                hp.transform.localPosition = new Vector3(0f, 2.75f, 0f);
            }
            else
            {
                hover.localPosition = new Vector3(0f, 2.75f, 0f);
            }

            // oreVariant: 0 = Demir (Iron), 1 = Kükürt (Sulfur), 2 = Gümüş (Silver)
            Material rimMat = oreVariant == 1 ? m["GlowGold"] : (oreVariant == 2 ? m["GlowCyan"] : m["AlloySilver"]);

            // 1. Doğal Zemin Halkası
            Prim("CraterRimOuter", PrimitiveType.Cylinder, mine.transform, new Vector3(0f, 0.04f, 0f), Vector3.zero, new Vector3(3.55f, 0.05f, 3.55f), m["CanyonShadow"]);
            Prim("PadNeonRim",     PrimitiveType.Cylinder, mine.transform, new Vector3(0f, 0.08f, 0f), Vector3.zero, new Vector3(3.15f, 0.03f, 3.15f), rimMat);

            // 2. YENİ 1:1 BLENDER MADEN MODELLERİ (demir.blend / kükürt.blend / gümüş.blend)
            GameObject orePrefab = EnsureBlenderOrePrefab(oreVariant);
            var oreVisualRoot = new GameObject("OreDepositVisual");
            oreVisualRoot.transform.SetParent(mine.transform, false);
            oreVisualRoot.transform.localPosition = new Vector3(-0.18f, 0.06f, 0.14f);
            oreVisualRoot.transform.localRotation = Quaternion.identity;
            oreVisualRoot.transform.localScale = Vector3.one;

            if (orePrefab != null)
            {
                var oreInst = (GameObject)PrefabUtility.InstantiatePrefab(orePrefab, oreVisualRoot.transform);
                oreInst.name = oreVariant == 1 ? "Ore_Kukurt_Model" : (oreVariant == 2 ? "Ore_Gumus_Model" : "Ore_Demir_Model");
                oreInst.transform.localPosition = Vector3.zero;
                oreInst.transform.localRotation = Quaternion.identity;
                oreInst.transform.localScale = Vector3.one;
            }
            else
            {
                Material fallbackMat = oreVariant == 1 ? m["GlowGold"] : (oreVariant == 2 ? m["GlowCyan"] : m["AlloySilver"]);
                MeshPart("Crystal_Fallback", meshes["CrystalChunk"], oreVisualRoot.transform, new Vector3(0f, 0.36f, 0f), new Vector3(8f, 20f, -6f), new Vector3(1.6f, 2.2f, 1.6f), fallbackMat);
            }

            // 3. YENİ BLENDER OTOMATİK KAZICI MODELİ (otomasyon_miner.blend -> AutoMiner_Blender.fbx, 259 parça 1:1!)
            GameObject autoMinerPrefab = EnsureBlenderAutoMinerPrefab();
            GameObject rigRoot;
            Transform drillHead = null;
            Transform drillArm = null;
            Transform beaconGlow = null;
            Transform pulleyLeft = null;
            Transform pulleyRight = null;
            bool useBlenderAxes = false;

            if (autoMinerPrefab != null)
            {
                rigRoot = (GameObject)PrefabUtility.InstantiatePrefab(autoMinerPrefab, mine.transform);
                rigRoot.name = "ExcavatorRig";
                rigRoot.transform.localPosition = new Vector3(0.62f, 0.15f, -0.44f);
                rigRoot.transform.localRotation = Quaternion.Euler(0f, -48f, 0f);
                rigRoot.transform.localScale = Vector3.one * 0.68f;

                drillArm    = FindDeepChild(rigRoot.transform, "DrillCarriagePivot");
                drillHead   = FindDeepChild(rigRoot.transform, "DrillAugerSpinPivot");
                beaconGlow  = FindDeepChild(rigRoot.transform, "TopBeaconPivot");
                pulleyLeft  = FindDeepChild(rigRoot.transform, "DrillPulleyLeftPivot");
                pulleyRight = FindDeepChild(rigRoot.transform, "DrillPulleyRightPivot");
                useBlenderAxes = true;
            }
            else
            {
                rigRoot = new GameObject("ExcavatorRig");
                rigRoot.transform.SetParent(mine.transform, false);
                rigRoot.transform.localPosition = new Vector3(0.68f, 0.16f, -0.44f);
                rigRoot.transform.localRotation = Quaternion.Euler(0f, -34f, 0f);
            }

            // 4. Kilitli Maden Enerji Bariyeri (Kilidi açılana kadar madenin kazılamayacağını 3D olarak gösterir!)
            var lockBarrierRoot = new GameObject("LockedBarrierVisual");
            lockBarrierRoot.transform.SetParent(mine.transform, false);
            lockBarrierRoot.transform.localPosition = Vector3.zero;
            Material lockGlassMat = m.TryGetValue("ForcefieldGate", out Material fgMat) ? fgMat : m["SiloGlass"];
            Material lockWarnMat = m.TryGetValue("GlowOrange", out Material goMat) ? goMat : m["GlowGold"];
            Prim("LockBaseRing", PrimitiveType.Cylinder, lockBarrierRoot.transform, new Vector3(0f, 0.17f, 0f), Vector3.zero, new Vector3(3.15f, 0.06f, 3.15f), lockWarnMat);
            Prim("LockEnergyDome", PrimitiveType.Sphere, lockBarrierRoot.transform, new Vector3(0f, 0.85f, 0f), Vector3.zero, new Vector3(2.95f, 2.25f, 2.95f), lockGlassMat);
            MeshPart("LockPylon_A", meshes["BevelBox_Flat"], lockBarrierRoot.transform, new Vector3( 1.35f, 0.72f,  0.00f), Vector3.zero, new Vector3(0.14f, 1.15f, 0.14f), lockWarnMat);
            MeshPart("LockPylon_B", meshes["BevelBox_Flat"], lockBarrierRoot.transform, new Vector3(-1.35f, 0.72f,  0.00f), Vector3.zero, new Vector3(0.14f, 1.15f, 0.14f), lockWarnMat);
            MeshPart("LockPylon_C", meshes["BevelBox_Flat"], lockBarrierRoot.transform, new Vector3( 0.00f, 0.72f,  1.35f), Vector3.zero, new Vector3(0.14f, 1.15f, 0.14f), lockWarnMat);
            MeshPart("LockPylon_D", meshes["BevelBox_Flat"], lockBarrierRoot.transform, new Vector3( 0.00f, 0.72f, -1.35f), Vector3.zero, new Vector3(0.14f, 1.15f, 0.14f), lockWarnMat);

            // Başlangıçta hazır otomatik kazıcı kapalıdır; oyuncu yapı olarak kurduğunda açılır ve dönmeye başlar!
            double rigBuildCost = oreVariant == 0 ? 500d : (oreVariant == 1 ? 950d : 1200d);
            rigRoot.SetActive(false);
            mine.ConfigureVisualAnimators(drillHead, drillArm, beaconGlow, rigRoot, startAutomated: false, buildCost: rigBuildCost, pulleyLeft: pulleyLeft, pulleyRight: pulleyRight, blenderAxes: useBlenderAxes);

            var mineSo = new SerializedObject(mine);
            mineSo.FindProperty("hasAutomatedRig").boolValue = false;
            mineSo.FindProperty("rigBuildCostCredits").doubleValue = rigBuildCost;
            mineSo.FindProperty("automatedRigVisualRoot").objectReferenceValue = rigRoot;
            mineSo.FindProperty("drillHeadTransform").objectReferenceValue = drillHead;
            mineSo.FindProperty("drillArmTransform").objectReferenceValue = drillArm;
            mineSo.FindProperty("beaconGlowTransform").objectReferenceValue = beaconGlow;
            mineSo.FindProperty("drillPulleyLeftTransform").objectReferenceValue = pulleyLeft;
            mineSo.FindProperty("drillPulleyRightTransform").objectReferenceValue = pulleyRight;
            mineSo.FindProperty("useBlenderAutoMinerAxes").boolValue = useBlenderAxes;
            mineSo.ApplyModifiedPropertiesWithoutUndo();

            EnsureBoxCollider(mine.gameObject, new Vector3(0f, 1.0f, 0f), new Vector3(3.3f, 2.2f, 3.3f));
            EditorUtility.SetDirty(mine.gameObject);
        }

        private static void RebuildLaunchpadVisuals(LaunchpadStation launchpad, Dictionary<string, Material> m, Dictionary<string, Mesh> meshes)
        {
            ClearChildren(launchpad.transform);

            GameObject rocketPrefab = EnsureBlenderTransitRocketPrefab();
            Transform rocketTransformRef = null;

            if (rocketPrefab != null)
            {
                var assembly = (GameObject)PrefabUtility.InstantiatePrefab(rocketPrefab);
                assembly.name = "TransitRocketAssembly";
                assembly.transform.SetParent(launchpad.transform, false);
                assembly.transform.localPosition = Vector3.zero;
                // Ön yüz ("GEÇİŞ 01 / TRANSIT" ve kokpit camı) oyuncunun çıkış yaptığı Ana Üs avlusuna bakar
                assembly.transform.localRotation = Quaternion.Euler(0f, 135f, 0f);
                assembly.transform.localScale = Vector3.one * 0.92f;

                rocketTransformRef = FindDeepChild(assembly.transform, "RocketVesselRoot");
                if (rocketTransformRef == null)
                {
                    rocketTransformRef = assembly.transform;
                }
            }
            else
            {
                // Güvenli yedek (FBX eksikse)
                Prim("PadBase", PrimitiveType.Cylinder, launchpad.transform, new Vector3(0f, 0.10f, 0f), Vector3.zero, new Vector3(4.05f, 0.10f, 4.05f), m["SlateTrim"]);
                var rocket = new GameObject("CargoRocket");
                rocket.transform.SetParent(launchpad.transform, false);
                rocket.transform.localPosition = new Vector3(0.20f, 0.32f, 0f);
                Prim("FuselageLower", PrimitiveType.Cylinder, rocket.transform, new Vector3(0f, 0.72f, 0f), Vector3.zero, new Vector3(1.04f, 0.68f, 1.04f), m["CeramicWhite"]);
                rocketTransformRef = rocket.transform;
            }

            var so = new SerializedObject(launchpad);
            so.FindProperty("rocketTransform").objectReferenceValue = rocketTransformRef;
            so.ApplyModifiedPropertiesWithoutUndo();

            EnsureBoxCollider(launchpad.gameObject, new Vector3(0f, 2.75f, 0f), new Vector3(4.1f, 5.6f, 4.1f));
            EditorUtility.SetDirty(launchpad.gameObject);
        }

        public static void AttachAllWorldStatusBars(Sprite worldBarBg)
        {
            MiningStation[] mines = Object.FindObjectsByType<MiningStation>();
            foreach (MiningStation mine in mines)
            {
                string label = mine.Resource != null ? mine.Resource.displayName : (mine.name.Contains("Silver") ? "Gümüş Madeni" : (mine.name.Contains("Sulfur") ? "Kükürt Madeni" : "Demir Madeni"));
                AttachSingleWorldBar(mine.transform, new Vector3(0f, 2.75f, 0f), worldBarBg, label);
            }

            LaunchpadStation padSt = Object.FindAnyObjectByType<LaunchpadStation>();
            if (padSt != null)
            {
                AttachSingleWorldBar(padSt.transform, new Vector3(0f, 6.45f, 0f), worldBarBg, "Geçiş Roketi");
            }

            ColonyBaseController baseCtrl = Object.FindAnyObjectByType<ColonyBaseController>();
            if (baseCtrl != null)
            {
                AttachSingleWorldBar(baseCtrl.transform, new Vector3(-1.35f, 4.95f, 0.45f), worldBarBg, "Ana Koloni Üssü & Depo");
            }

            DroneStorageDepot droneDepot = Object.FindAnyObjectByType<DroneStorageDepot>();
            if (droneDepot != null)
            {
                AttachSingleWorldBar(droneDepot.transform, new Vector3(0f, 3.15f, 0f), worldBarBg, "Drone Maden Deposu");
            }
        }

        private const string BlenderDroneFbxPath = "Assets/_Game/Art/Models/Drones/AstroDrone_Blender.fbx";
        private const string BlenderDroneMatDir = "Assets/_Game/Art/Materials/Drones/BlenderDrone";
        private const string BlenderAutoMinerFbxPath = "Assets/_Game/Art/Models/Buildings/AutoMiner_Blender.fbx";
        private const string BlenderAutoMinerMatDir = "Assets/_Game/Art/Materials/Buildings/AutoMiner";
        private const string BlenderAutoMinerPrefabPath = "Assets/_Game/Prefabs/Buildings/Prefab_AutoMinerRig.prefab";
        private static GameObject cachedAutoMinerPrefab;

        private const string BlenderTransitRocketFbxPath = "Assets/_Game/Art/Models/Buildings/TransitRocket_Blender.fbx";
        private const string BlenderTransitRocketMatDir = "Assets/_Game/Art/Materials/Buildings/TransitRocket";
        private const string BlenderTransitRocketPrefabPath = "Assets/_Game/Prefabs/Buildings/Prefab_TransitRocket.prefab";
        private static GameObject cachedTransitRocketPrefab;

        private const string BlenderOreMatDir = "Assets/_Game/Art/Materials/Ores";
        private static readonly string[] BlenderOreFbxPaths =
        {
            "Assets/_Game/Art/Models/Ores/Ore_Demir_Blender.fbx",
            "Assets/_Game/Art/Models/Ores/Ore_Kukurt_Blender.fbx",
            "Assets/_Game/Art/Models/Ores/Ore_Gumus_Blender.fbx"
        };
        private static readonly string[] BlenderOrePrefabPaths =
        {
            "Assets/_Game/Prefabs/Ores/Prefab_Ore_Demir.prefab",
            "Assets/_Game/Prefabs/Ores/Prefab_Ore_Kukurt.prefab",
            "Assets/_Game/Prefabs/Ores/Prefab_Ore_Gumus.prefab"
        };
        private static readonly GameObject[] cachedOrePrefabs = new GameObject[3];

        private static Dictionary<string, Material> EnsureBlenderOreMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder(BlenderOreMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // demir.blend, kükürt.blend ve gümüş.blend dosyalarındaki 8 orijinal Blender materyalinin 1:1 URP karşılıkları
            var specs = new (string name, Color baseCol, float metallic, float roughness, Color emission, float emissionStrength)[]
            {
                // Demir (demir.blend)
                ("Desert_Sandstone_Iron",      new Color(0.48f, 0.24f, 0.13f, 1f), 0.00f, 0.86f, Color.black, 0.00f),
                ("Raw_Iron_Ore_Rusty",         new Color(0.27f, 0.18f, 0.16f, 1f), 0.62f, 0.46f, Color.black, 0.00f),
                // Kükürt (kükürt.blend)
                ("Desert_Sandstone_Realistic", new Color(0.42f, 0.20f, 0.11f, 1f), 0.00f, 0.82f, Color.black, 0.00f),
                ("Sulfur_Crystal_Realistic",   new Color(1.00f, 0.66f, 0.02f, 1f), 0.06f, 0.10f, new Color(1.00f, 0.68f, 0.04f), 0.85f),
                ("Sulfur_Vein_Realistic",      new Color(1.00f, 0.70f, 0.04f, 1f), 0.00f, 0.22f, new Color(1.00f, 0.65f, 0.03f), 1.90f),
                // Gümüş (gümüş.blend)
                ("Desert_Sandstone_Silver",    new Color(0.52f, 0.27f, 0.15f, 1f), 0.00f, 0.85f, Color.black, 0.00f),
                ("Silver_Crystal_Realistic",   new Color(0.88f, 0.93f, 0.99f, 1f), 0.94f, 0.10f, new Color(0.78f, 0.88f, 1.00f), 0.30f),
                ("Silver_Vein_Realistic",      new Color(0.82f, 0.87f, 0.93f, 1f), 0.96f, 0.16f, new Color(0.75f, 0.85f, 0.98f), 0.22f),
            };

            var dict = new Dictionary<string, Material>(specs.Length);
            foreach (var s in specs)
            {
                string path = $"{BlenderOreMatDir}/{s.name}.mat";
                Material mat = LoadOrCreateMat(path, lit);
                float smoothness = Mathf.Clamp01(1f - s.roughness);

                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Geometry;

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", s.baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", s.baseCol);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", s.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                if (s.emissionStrength > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", s.emission * s.emissionStrength);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[s.name] = mat;
            }
            return dict;
        }

        private static GameObject EnsureBlenderOrePrefab(int oreVariant)
        {
            int idx = Mathf.Clamp(oreVariant, 0, 2);
            if (cachedOrePrefabs[idx] != null) return cachedOrePrefabs[idx];

            EnsureFolder("Assets/_Game/Prefabs");
            EnsureFolder("Assets/_Game/Prefabs/Ores");

            string fbxPath = BlenderOreFbxPaths[idx];
            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[ColonyWorldVisualBuilder] Blender maden modeli bulunamadı: {fbxPath}");
                return null;
            }

            Dictionary<string, Material> oreMats = EnsureBlenderOreMaterials();

            string prefabName = idx == 0 ? "Prefab_Ore_Demir" : (idx == 1 ? "Prefab_Ore_Kukurt" : "Prefab_Ore_Gumus");
            var root = new GameObject(prefabName);
            var modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            modelInst.name = "OreBlenderModel";
            modelInst.transform.SetParent(root.transform, false);
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            modelInst.transform.localScale = Vector3.one * 0.86f;

            ApplyBlenderMaterialsRecursively(modelInst.transform, oreMats);

            cachedOrePrefabs[idx] = PrefabUtility.SaveAsPrefabAsset(root, BlenderOrePrefabPaths[idx]);
            Object.DestroyImmediate(root);
            return cachedOrePrefabs[idx];
        }

        private static Dictionary<string, Material> EnsureBlenderAutoMinerMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder("Assets/_Game/Art/Materials/Buildings");
            EnsureFolder(BlenderAutoMinerMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // otomasyon_miner.blend dosyasındaki 12 orijinal Blender materyalinin 1:1 URP karşılıkları
            var specs = new (string name, Color baseCol, float metallic, float roughness, Color emission, float emissionStrength, bool transparent)[]
            {
                ("Armor_Gray",     new Color(0.24f, 0.27f, 0.32f, 1f), 0.76f, 0.46f, Color.black, 0.0f, false),
                ("Black_Metal",    new Color(0.045f, 0.052f, 0.062f, 1f), 0.90f, 0.46f, Color.black, 0.0f, false),
                ("Dark_Metal",     new Color(0.095f, 0.112f, 0.138f, 1f), 0.88f, 0.45f, Color.black, 0.0f, false),
                ("Light_Metal",    new Color(0.44f, 0.47f, 0.52f, 1f), 0.92f, 0.42f, Color.black, 0.0f, false),
                ("Chrome_Rod",     new Color(0.80f, 0.83f, 0.88f, 1f), 0.98f, 0.22f, Color.black, 0.0f, false),
                ("Orange_Warning", new Color(0.94f, 0.37f, 0.03f, 1f), 0.32f, 0.45f, Color.black, 0.0f, false),
                ("Red_Cable",      new Color(0.68f, 0.12f, 0.08f, 1f), 0.12f, 0.48f, Color.black, 0.0f, false),
                ("Rock_Mat",       new Color(0.34f, 0.22f, 0.15f, 1f), 0.05f, 0.72f, Color.black, 0.0f, false),
                ("Amber_Beacon",   new Color(1.00f, 0.56f, 0.06f, 1f), 0.05f, 0.12f, new Color(1.00f, 0.56f, 0.06f), 3.6f, false),
                ("Cyan_Light",     new Color(0.06f, 0.88f, 1.00f, 1f), 0.05f, 0.12f, new Color(0.06f, 0.88f, 1.00f), 3.4f, false),
                ("Thermal_Orange", new Color(1.00f, 0.42f, 0.04f, 1f), 0.05f, 0.12f, new Color(1.00f, 0.42f, 0.04f), 4.2f, false),
                ("Glass_Tube",     new Color(0.14f, 0.76f, 0.94f, 0.32f), 0.05f, 0.05f, new Color(0.06f, 0.34f, 0.44f), 0.5f, true),
            };

            var dict = new Dictionary<string, Material>(specs.Length);
            foreach (var s in specs)
            {
                string path = $"{BlenderAutoMinerMatDir}/{s.name}.mat";
                Material mat = LoadOrCreateMat(path, lit);
                float smoothness = Mathf.Clamp01(1f - s.roughness);

                if (s.transparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", s.baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", s.baseCol);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", s.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                if (s.emissionStrength > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", s.emission * s.emissionStrength);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[s.name] = mat;
            }
            return dict;
        }

        private static GameObject EnsureBlenderAutoMinerPrefab()
        {
            if (cachedAutoMinerPrefab != null) return cachedAutoMinerPrefab;

            EnsureFolder("Assets/_Game/Prefabs");
            EnsureFolder("Assets/_Game/Prefabs/Buildings");

            AssetDatabase.ImportAsset(BlenderAutoMinerFbxPath, ImportAssetOptions.ForceUpdate);
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderAutoMinerFbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[ColonyWorldVisualBuilder] Blender otomatik kazıcı modeli bulunamadı: {BlenderAutoMinerFbxPath}");
                return null;
            }

            Dictionary<string, Material> mMats = EnsureBlenderAutoMinerMaterials();

            var root = new GameObject("Prefab_AutoMinerRig");
            var modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            modelInst.name = "AutoMinerModel";
            modelInst.transform.SetParent(root.transform, false);
            // (-90, 0, 0) dönüşü Blender Z-yukarı / -Y-matkap eksenini Unity +Y-yukarı / +Z-ileri eksenine tam oturtur
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            modelInst.transform.localScale = Vector3.one;

            ApplyBlenderMaterialsRecursively(modelInst.transform, mMats);

            cachedAutoMinerPrefab = PrefabUtility.SaveAsPrefabAsset(root, BlenderAutoMinerPrefabPath);
            Object.DestroyImmediate(root);
            return cachedAutoMinerPrefab;
        }

        private static Dictionary<string, Material> EnsureBlenderTransitRocketMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder("Assets/_Game/Art/Materials/Buildings");
            EnsureFolder(BlenderTransitRocketMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // TRANSIT_01_Rocket_v2.blend dosyasındaki 11 orijinal Blender materyalinin 1:1 URP PBR / Cam / HDR Neon karşılıkları
            var specs = new (string name, Color baseCol, float metallic, float roughness, float clearCoat, Color emission, float emissionStrength, bool transparent)[]
            {
                ("Dark_Anthracite",      new Color(0.2039f, 0.2314f, 0.2627f, 1.00f), 0.86f, 0.42f, 0.12f, Color.black, 0.00f, false),
                ("Decal_Dark",           new Color(0.1451f, 0.1686f, 0.1922f, 1.00f), 0.25f, 0.45f, 0.10f, Color.black, 0.00f, false),
                ("Engine_Metal",         new Color(0.2667f, 0.2941f, 0.3137f, 1.00f), 0.92f, 0.34f, 0.15f, Color.black, 0.00f, false),
                ("Ivory_Hull",           new Color(0.8980f, 0.8824f, 0.8353f, 1.00f), 0.22f, 0.34f, 0.32f, Color.black, 0.00f, false),
                ("Light_Metal",          new Color(0.6824f, 0.7216f, 0.7529f, 1.00f), 0.82f, 0.30f, 0.25f, Color.black, 0.00f, false),
                ("Nozzle_Inner",         new Color(0.0706f, 0.0824f, 0.0941f, 1.00f), 0.88f, 0.58f, 0.00f, Color.black, 0.00f, false),
                ("Orange_Beacon_Glow",   new Color(1.0000f, 0.5490f, 0.1804f, 1.00f), 0.00f, 0.15f, 0.00f, new Color(1.0000f, 0.5490f, 0.1804f), 4.50f, false),
                ("Orange_Panel",         new Color(0.8471f, 0.4706f, 0.1961f, 1.00f), 0.28f, 0.32f, 0.38f, Color.black, 0.00f, false),
                ("Slate_Armor",          new Color(0.3922f, 0.4471f, 0.4941f, 1.00f), 0.78f, 0.36f, 0.18f, Color.black, 0.00f, false),
                ("Turquoise_Dome_Glass", new Color(0.2588f, 0.8471f, 0.9098f, 0.68f), 0.08f, 0.07f, 0.90f, new Color(0.2588f, 0.8471f, 0.9098f), 0.65f, true),
                ("Turquoise_Pipe",       new Color(0.2235f, 0.7882f, 0.8471f, 1.00f), 0.25f, 0.16f, 0.85f, new Color(0.2235f, 0.7882f, 0.8471f), 1.90f, false),
            };

            var dict = new Dictionary<string, Material>(specs.Length);
            foreach (var s in specs)
            {
                string path = $"{BlenderTransitRocketMatDir}/{s.name}.mat";
                Material mat = LoadOrCreateMat(path, lit);
                float smoothness = Mathf.Clamp01(1f - s.roughness);

                if (s.transparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", s.baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", s.baseCol);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", s.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                if (s.clearCoat > 0.05f && mat.HasProperty("_ClearCoatMask"))
                {
                    mat.SetFloat("_ClearCoat", 1f);
                    mat.SetFloat("_ClearCoatMask", s.clearCoat);
                    if (mat.HasProperty("_ClearCoatSmoothness")) mat.SetFloat("_ClearCoatSmoothness", Mathf.Clamp01(smoothness + 0.12f));
                    mat.EnableKeyword("_CLEARCOAT");
                }

                if (s.emissionStrength > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", s.emission * s.emissionStrength);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[s.name] = mat;
            }
            return dict;
        }

        private static GameObject EnsureBlenderTransitRocketPrefab()
        {
            if (cachedTransitRocketPrefab != null) return cachedTransitRocketPrefab;

            EnsureFolder("Assets/_Game/Prefabs");
            EnsureFolder("Assets/_Game/Prefabs/Buildings");

            AssetDatabase.ImportAsset(BlenderTransitRocketFbxPath, ImportAssetOptions.ForceUpdate);
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderTransitRocketFbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[ColonyWorldVisualBuilder] Blender geçiş roketi modeli bulunamadı: {BlenderTransitRocketFbxPath}");
                return null;
            }

            Dictionary<string, Material> rMats = EnsureBlenderTransitRocketMaterials();

            var root = new GameObject("Prefab_TransitRocket");
            var modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            modelInst.name = "TransitRocketModel";
            modelInst.transform.SetParent(root.transform, false);
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;

            ApplyBlenderMaterialsRecursively(modelInst.transform, rMats);

            cachedTransitRocketPrefab = PrefabUtility.SaveAsPrefabAsset(root, BlenderTransitRocketPrefabPath);
            Object.DestroyImmediate(root);
            return cachedTransitRocketPrefab;
        }

        private static Dictionary<string, Material> EnsureBlenderDroneMaterials()
        {
            EnsureFolder("Assets/_Game/Art/Materials");
            EnsureFolder("Assets/_Game/Art/Materials/Drones");
            EnsureFolder(BlenderDroneMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Astro_Drone_Mining_Robot.blend dosyasındaki 8 orijinal Blender materyalinin 1:1 URP karşılıkları
            var specs = new (string name, Color baseCol, float metallic, float roughness, Color emission, float emissionStrength, bool transparent)[]
            {
                ("Armor_Gray",       new Color(0.24f, 0.28f, 0.33f, 1f), 0.72f, 0.46f, Color.black, 0.0f, false),
                ("Black_Metal",      new Color(0.05f, 0.06f, 0.07f, 1f), 0.88f, 0.45f, Color.black, 0.0f, false),
                ("Dark_Metal",       new Color(0.10f, 0.12f, 0.16f, 1f), 0.88f, 0.44f, Color.black, 0.0f, false),
                ("Light_Gray_Metal", new Color(0.42f, 0.46f, 0.52f, 1f), 0.85f, 0.42f, Color.black, 0.0f, false),
                ("Orange_Warning",   new Color(0.95f, 0.36f, 0.03f, 1f), 0.38f, 0.44f, Color.black, 0.0f, false),
                ("Blue_Energy",      new Color(0.06f, 0.54f, 1.00f, 1f), 0.05f, 0.12f, new Color(0.06f, 0.54f, 1.00f), 4.0f, false),
                ("Cyan_Light",       new Color(0.08f, 0.90f, 1.00f, 1f), 0.05f, 0.12f, new Color(0.08f, 0.90f, 1.00f), 3.4f, false),
                ("Glass",            new Color(0.10f, 0.28f, 0.42f, 0.34f), 0.05f, 0.05f, new Color(0.04f, 0.18f, 0.28f), 0.4f, true),
            };

            var dict = new Dictionary<string, Material>(specs.Length);
            foreach (var s in specs)
            {
                string path = $"{BlenderDroneMatDir}/{s.name}.mat";
                Material mat = LoadOrCreateMat(path, lit);
                float smoothness = Mathf.Clamp01(1f - s.roughness);

                if (s.transparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", s.baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", s.baseCol);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", s.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

                if (s.emissionStrength > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", s.emission * s.emissionStrength);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[s.name] = mat;
            }
            return dict;
        }

        private static MiningDroneUnit EnsureMiningDronePlaceholderPrefab(Dictionary<string, Material> m, Dictionary<string, Mesh> meshes)
        {
            EnsureFolder("Assets/_Game/Prefabs");
            EnsureFolder("Assets/_Game/Prefabs/Drones");
            const string prefabPath = "Assets/_Game/Prefabs/Drones/Prefab_MiningDrone.prefab";

            AssetDatabase.ImportAsset(BlenderDroneFbxPath, ImportAssetOptions.ForceUpdate);
            GameObject droneFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderDroneFbxPath);
            if (droneFbx == null)
            {
                Debug.LogError($"[ColonyWorldVisualBuilder] Blender drone modeli bulunamadı: {BlenderDroneFbxPath}");
                return null;
            }

            Dictionary<string, Material> dMats = EnsureBlenderDroneMaterials();

            var root = new GameObject("Prefab_MiningDrone");
            root.transform.localScale = Vector3.one * 1.65f;

            // Blender Astro_Drone_Mining_Robot.blend modelini 1:1 entegre et!
            // (-90, 0, 0) dönüşü Blender Z-yukarı / -Y-ileri eksenini Unity +Y-yukarı / +Z-ileri eksenine hizalar
            var modelInst = (GameObject)PrefabUtility.InstantiatePrefab(droneFbx);
            modelInst.name = "DroneVisualModel";
            modelInst.transform.SetParent(root.transform, false);
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            modelInst.transform.localScale = Vector3.one;

            ApplyBlenderMaterialsRecursively(modelInst.transform, dMats);

            // Tüm 16 mekanik eklem pivotunu bul ve MiningDroneUnit animasyon sistemine bağla
            Transform[] pods =
            {
                FindDeepChild(modelInst.transform, "EnginePod_FL"),
                FindDeepChild(modelInst.transform, "EnginePod_FR"),
                FindDeepChild(modelInst.transform, "EnginePod_RL"),
                FindDeepChild(modelInst.transform, "EnginePod_RR"),
            };
            Transform[] rotors =
            {
                FindDeepChild(modelInst.transform, "TurbineRotor_FL"),
                FindDeepChild(modelInst.transform, "TurbineRotor_FR"),
                FindDeepChild(modelInst.transform, "TurbineRotor_RL"),
                FindDeepChild(modelInst.transform, "TurbineRotor_RR"),
            };
            Transform[] glows =
            {
                FindDeepChild(modelInst.transform, "ThrusterGlow_FL"),
                FindDeepChild(modelInst.transform, "ThrusterGlow_FR"),
                FindDeepChild(modelInst.transform, "ThrusterGlow_RL"),
                FindDeepChild(modelInst.transform, "ThrusterGlow_RR"),
            };

            // 4 motor nozulunun altına zarif ve gerçekçi parlayan plazma itici alev konileri ekle
            for (int i = 0; i < glows.Length; i++)
            {
                if (glows[i] == null) continue;
                Prim($"ThrusterPlume_{i}", PrimitiveType.Cylinder, glows[i], new Vector3(0f, 0f, -0.10f), new Vector3(90f, 0f, 0f), new Vector3(0.15f, 0.12f, 0.15f), m["VfxPlasmaBeam"]);
            }

            Transform drillShoulder = FindDeepChild(modelInst.transform, "DrillShoulderPivot");
            Transform drillElbow    = FindDeepChild(modelInst.transform, "DrillElbowPivot");
            Transform drillSpinHead = FindDeepChild(modelInst.transform, "DrillSpinHeadPivot");
            Transform clawShoulder  = FindDeepChild(modelInst.transform, "ClawShoulderPivot");
            Transform clawElbow     = FindDeepChild(modelInst.transform, "ClawElbowPivot");
            Transform jawUpper      = FindDeepChild(modelInst.transform, "ClawJawUpperPivot");
            Transform jawLower      = FindDeepChild(modelInst.transform, "ClawJawLowerPivot");
            Transform legL          = FindDeepChild(modelInst.transform, "LegHipPivot_L");
            Transform legR          = FindDeepChild(modelInst.transform, "LegHipPivot_R");

            // Matkap ucundan maden kristaline uzanan lazer/plazma kazı ışını + kıvılcım partikülleri
            Transform drillBeamParent = drillElbow != null ? drillElbow : modelInst.transform;
            GameObject beamObj = Prim("MiningLaserBeam", PrimitiveType.Cylinder, drillBeamParent, new Vector3(0f, -1.65f, -0.40f), new Vector3(12f, 0f, 0f), new Vector3(0.065f, 1.35f, 0.065f), m["VfxPlasmaBeam"]);

            var sparksGo = new GameObject("DrillMiningSparks");
            sparksGo.transform.SetParent(drillBeamParent, false);
            sparksGo.transform.localPosition = new Vector3(0f, -0.95f, -0.18f);
            var sparksPs = sparksGo.AddComponent<ParticleSystem>();
            var mainPs = sparksPs.main;
            mainPs.playOnAwake = false;
            mainPs.loop = false;
            mainPs.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
            mainPs.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
            mainPs.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            mainPs.startColor = new ParticleSystem.MinMaxGradient(new Color(0.28f, 0.96f, 1.00f), new Color(1.00f, 0.62f, 0.14f));
            mainPs.simulationSpace = ParticleSystemSimulationSpace.World;
            var emPs = sparksPs.emission;
            emPs.enabled = false;
            var shapePs = sparksPs.shape;
            shapePs.shapeType = ParticleSystemShapeType.Sphere;
            shapePs.radius = 0.16f;
            var psRend = sparksGo.GetComponent<ParticleSystemRenderer>();
            if (psRend != null && m.TryGetValue("VfxParticleSoft", out Material softMat))
            {
                psRend.sharedMaterial = softMat;
            }

            // Arka kargo kutusu üstünde cevher taşırken parlayan kristal göstergesi
            GameObject cargoPod = MeshPart("CargoOreIndicator", meshes["CrystalChunk"], modelInst.transform, new Vector3(0f, 0.56f, -0.18f), Vector3.zero, new Vector3(0.38f, 0.34f, 0.38f), m["GlowGold"]);

            var droneUnit = root.AddComponent<MiningDroneUnit>();
            droneUnit.WireBlenderRig(
                modelInst.transform,
                pods,
                rotors,
                glows,
                drillShoulder,
                drillElbow,
                drillSpinHead,
                clawShoulder,
                clawElbow,
                jawUpper,
                jawLower,
                legL,
                legR,
                beamObj,
                sparksPs,
                cargoPod);

            var prefabGo = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return prefabGo != null ? prefabGo.GetComponent<MiningDroneUnit>() : null;
        }

        private static void BuildDroneStorageDepotInScene(Transform colonyRoot, Dictionary<string, Material> m, Dictionary<string, Mesh> meshes, MiningDroneUnit dronePrefab)
        {
            if (colonyRoot == null) return;
            Transform oldDepot = colonyRoot.transform.Find("DroneStorageDepot");
            if (oldDepot != null) Object.DestroyImmediate(oldDepot.gameObject);

            Vector3 rawPos = new Vector3(33.5f, 0f, -2.5f);
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(rawPos);
            Vector3 surfPos = SphericalPlanetMath.GetSurfacePointFromNormal(up, -0.14f);

            var depotGo = new GameObject("DroneStorageDepot");
            depotGo.transform.SetParent(colonyRoot, false);
            depotGo.transform.position = surfPos;
            depotGo.transform.rotation = SphericalPlanetMath.CreateSurfaceRotation(up, -18f);
            depotGo.transform.localScale = Vector3.one * StructureScale;

            // Özel model değişimi için tek ebeveyn kök: "DroneDepotVisualModel"
            var visualRoot = new GameObject("DroneDepotVisualModel");
            visualRoot.transform.SetParent(depotGo.transform, false);

            // 1. İniş Platformu ve Neon Halka
            Prim("DepotBaseDeck", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(0f, 0.10f, 0f), Vector3.zero, new Vector3(3.35f, 0.10f, 3.35f), m["SlateTrim"]);
            Prim("DepotLandingPad", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(-0.48f, 0.17f, 0.10f), Vector3.zero, new Vector3(1.85f, 0.05f, 1.85f), m["SlateNavy"]);
            MeshPart("DepotLandingRing", meshes["Torus_Inner"], visualRoot.transform, new Vector3(-0.48f, 0.21f, 0.10f), Vector3.zero, new Vector3(0.95f, 0.65f, 0.95f), m["GlowCyan"]);

            var padAnchor = new GameObject("DepotLandingPadAnchor");
            padAnchor.transform.SetParent(depotGo.transform, false);
            padAnchor.transform.localPosition = new Vector3(-0.48f, 0.35f, 0.10f);

            // 2. Ayrı Şeffaf Drone Cevher Deposu Tankı (İçinde doldukça yükselen cevher yığını!)
            var tankRoot = new GameObject("DepotStorageTank");
            tankRoot.transform.SetParent(visualRoot.transform, false);
            tankRoot.transform.localPosition = new Vector3(0.76f, 0.16f, -0.15f);

            Prim("TankBase", PrimitiveType.Cylinder, tankRoot.transform, new Vector3(0f, 0.12f, 0f), Vector3.zero, new Vector3(1.24f, 0.12f, 1.24f), m["CeramicWhite"]);
            Prim("TankNeonBase", PrimitiveType.Cylinder, tankRoot.transform, new Vector3(0f, 0.24f, 0f), Vector3.zero, new Vector3(1.16f, 0.03f, 1.16f), m["GlowGold"]);
            MeshPart("TankGlassWall", meshes["HollowSiloGlass"], tankRoot.transform, new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(0.86f, 0.96f, 0.86f), m["SiloGlass"]);
            Prim("TankCap", PrimitiveType.Cylinder, tankRoot.transform, new Vector3(0f, 1.82f, 0f), Vector3.zero, new Vector3(1.28f, 0.14f, 1.28f), m["HabitatOrange"]);

            var pilePivot = new GameObject("DepotOreFillPile");
            pilePivot.transform.SetParent(tankRoot.transform, false);
            pilePivot.transform.localPosition = new Vector3(0f, 0.28f, 0f);
            MeshPart("OreChunkA", meshes["CrystalChunk"], pilePivot.transform, new Vector3(-0.16f, 0.36f,  0.12f), new Vector3(8f, 20f, 0f), new Vector3(0.54f, 0.88f, 0.54f), m["GlowCyan"]);
            MeshPart("OreChunkB", meshes["CrystalChunk"], pilePivot.transform, new Vector3( 0.18f, 0.42f, -0.10f), new Vector3(-10f, 55f, 6f), new Vector3(0.56f, 0.96f, 0.56f), m["GlowGold"]);
            MeshPart("OreChunkC", meshes["CrystalChunk"], pilePivot.transform, new Vector3( 0.02f, 0.30f, -0.22f), new Vector3(14f, -35f, -8f), new Vector3(0.48f, 0.72f, 0.48f), m["GlowOrange"]);

            // 3. Dönen Drone Sinyal Kulesi
            MeshPart("SignalMast", meshes["BevelBox_Unit"], visualRoot.transform, new Vector3(-0.98f, 0.88f, -0.82f), Vector3.zero, new Vector3(0.24f, 1.45f, 0.24f), m["CeramicWhite"]);
            var spinner = new GameObject("DepotBeaconSpinner");
            spinner.transform.SetParent(visualRoot.transform, false);
            spinner.transform.localPosition = new Vector3(-0.98f, 1.72f, -0.82f);
            MeshPart("DishBar", meshes["BevelBox_Flat"], spinner.transform, Vector3.zero, Vector3.zero, new Vector3(0.72f, 0.12f, 0.14f), m["HabitatCobalt"]);
            Prim("BeaconOrb", PrimitiveType.Sphere, spinner.transform, new Vector3(0f, 0.16f, 0f), Vector3.zero, new Vector3(0.22f, 0.22f, 0.22f), m["GlowCyan"]);

            EnsureBoxCollider(depotGo, new Vector3(0f, 1.05f, 0f), new Vector3(3.2f, 2.2f, 3.2f));

            var depotCtrl = depotGo.AddComponent<DroneStorageDepot>();
            depotCtrl.WireReferences(dronePrefab, padAnchor.transform, pilePivot.transform, spinner.transform);

            var dSo = new SerializedObject(depotCtrl);
            dSo.FindProperty("miningDronePrefab").objectReferenceValue = dronePrefab;
            dSo.FindProperty("landingPadAnchor").objectReferenceValue = padAnchor.transform;
            dSo.FindProperty("depotOreFillPile").objectReferenceValue = pilePivot.transform;
            dSo.FindProperty("beaconSpinner").objectReferenceValue = spinner.transform;
            dSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(depotGo);
        }

        private static void AttachSingleWorldBar(Transform stationRoot, Vector3 localOffset, Sprite bgSprite, string customTitle)
        {
            Transform existing = stationRoot.Find("WorldStatusBillboard");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var root = new GameObject("WorldStatusBillboard");
            root.transform.SetParent(stationRoot, false);
            root.transform.localPosition = localOffset;
            root.transform.localScale = Vector3.one * 0.0110f;

            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 5;

            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(340f, 94f);

            var bgImg = root.AddComponent<Image>();
            bgImg.sprite = bgSprite;
            bgImg.color = bgSprite != null ? Color.white : new Color(0.05f, 0.11f, 0.20f, 0.90f);
            bgImg.raycastTarget = false;

            var hdrGo = new GameObject("HeaderText");
            hdrGo.transform.SetParent(root.transform, false);
            var hRt = hdrGo.AddComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -10f);
            hRt.sizeDelta = new Vector2(-24f, 30f);
            var hdrTmp = hdrGo.AddComponent<TextMeshProUGUI>();
            hdrTmp.text = $"{customTitle} · Lv.1";
            hdrTmp.fontSize = 21f;
            hdrTmp.fontStyle = FontStyles.Bold;
            hdrTmp.color = Color.white;
            hdrTmp.alignment = TextAlignmentOptions.Center;
            hdrTmp.textWrappingMode = TextWrappingModes.NoWrap;
            hdrTmp.raycastTarget = false;

            var barTrack = new GameObject("BarTrack");
            barTrack.transform.SetParent(root.transform, false);
            var btRt = barTrack.AddComponent<RectTransform>();
            btRt.anchorMin = new Vector2(0f, 0.5f);
            btRt.anchorMax = new Vector2(1f, 0.5f);
            btRt.pivot = new Vector2(0.5f, 0.5f);
            btRt.anchoredPosition = new Vector2(0f, -3f);
            btRt.sizeDelta = new Vector2(-34f, 15f);
            var btImg = barTrack.AddComponent<Image>();
            btImg.color = new Color(0.03f, 0.07f, 0.14f, 0.95f);
            btImg.raycastTarget = false;

            var barFill = new GameObject("BarFill");
            barFill.transform.SetParent(barTrack.transform, false);
            var bfRt = barFill.AddComponent<RectTransform>();
            bfRt.anchorMin = Vector2.zero;
            bfRt.anchorMax = new Vector2(0.35f, 1f);
            bfRt.offsetMin = new Vector2(2f, 2f);
            bfRt.offsetMax = new Vector2(-2f, -2f);
            var bfImg = barFill.AddComponent<Image>();
            bfImg.color = new Color(0.18f, 0.88f, 1.00f, 1f);
            bfImg.raycastTarget = false;

            var stGo = new GameObject("StatusText");
            stGo.transform.SetParent(root.transform, false);
            var sRt = stGo.AddComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0f);
            sRt.pivot = new Vector2(0.5f, 0f);
            sRt.anchoredPosition = new Vector2(0f, 9f);
            sRt.sizeDelta = new Vector2(-20f, 24f);
            var stTmp = stGo.AddComponent<TextMeshProUGUI>();
            stTmp.text = "Hazır";
            stTmp.fontSize = 17f;
            stTmp.fontStyle = FontStyles.Bold;
            stTmp.color = new Color(0.72f, 0.94f, 1.00f, 1f);
            stTmp.alignment = TextAlignmentOptions.Center;
            stTmp.textWrappingMode = TextWrappingModes.NoWrap;
            stTmp.raycastTarget = false;

            var statusCtrl = root.AddComponent<BuildingWorldStatusUI>();
            statusCtrl.WireReferences(canvas, hdrTmp, stTmp, bfRt, bfImg, customTitle);
            EditorUtility.SetDirty(root);
        }

        private static void BuildMesaCliffGroup(Transform parent, Mesh softBox, Vector3 pos, float yaw, float scale, Material rockA, Material rockB)
        {
            var g = new GameObject("MesaCliffFormation");
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            g.transform.localScale = Vector3.one * scale;

            MeshPart("Tier1", softBox, g.transform, new Vector3(0f, 0.75f, 0f), Vector3.zero, new Vector3(3.8f, 1.55f, 2.8f), rockA);
            MeshPart("Tier2", softBox, g.transform, new Vector3(-0.35f, 1.75f, 0.25f), new Vector3(0f, 8f, 0f), new Vector3(2.8f, 1.45f, 2.2f), rockB);
            MeshPart("Tier3", softBox, g.transform, new Vector3(1.45f, 0.95f, -0.45f), new Vector3(0f, -14f, 0f), new Vector3(2.1f, 1.85f, 1.9f), rockB);
        }

        private static void BuildGlowingCrystalPatch(Transform parent, Mesh crystalMesh, Vector3 pos, float scale, Material primaryGlow, Material secondaryGlow)
        {
            var p = new GameObject("SurfaceCrystalPatch");
            p.transform.SetParent(parent, false);
            p.transform.position = pos;
            p.transform.localScale = Vector3.one * scale;

            MeshPart("MainCluster", crystalMesh, p.transform, Vector3.zero, new Vector3(8f, 20f, -6f), new Vector3(0.95f, 0.92f, 0.95f), primaryGlow);
            MeshPart("SubClusterA", crystalMesh, p.transform, new Vector3(0.32f, 0f, 0.14f), new Vector3(-12f, 65f, 14f), new Vector3(0.62f, 0.65f, 0.62f), primaryGlow);
            MeshPart("SubClusterB", crystalMesh, p.transform, new Vector3(-0.28f, 0f, -0.18f), new Vector3(14f, -35f, -12f), new Vector3(0.55f, 0.48f, 0.55f), secondaryGlow);
        }

        private static void BuildFlatCrater(Transform parent, Vector3 pos, float radius, Material rimMat, Material floorMat)
        {
            var cr = new GameObject("MarsCrater");
            cr.transform.SetParent(parent, false);
            cr.transform.position = pos;
            cr.transform.localScale = Vector3.one * StructureScale;

            Prim("Rim", PrimitiveType.Cylinder, cr.transform, Vector3.zero, Vector3.zero, new Vector3(radius * 2f, 0.04f, radius * 2f), rimMat);
            Prim("Pit", PrimitiveType.Cylinder, cr.transform, new Vector3(0f, 0.015f, 0f), Vector3.zero, new Vector3(radius * 1.45f, 0.035f, radius * 1.45f), floorMat);
        }

        private static void AddPointLight(Transform parent, string name, Vector3 localPos, Color col, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static GameObject MeshPart(string name, Mesh mesh, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static GameObject Prim(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            if (!keepCollider && go.TryGetComponent<Collider>(out var col)) Object.DestroyImmediate(col);
            return go;
        }

        private static void ClearChildren(Transform root, HashSet<string> keep = null)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform ch = root.GetChild(i);
                if (keep != null && keep.Contains(ch.name)) continue;
                Object.DestroyImmediate(ch.gameObject);
            }
        }

        private static void EnsureBoxCollider(GameObject go, Vector3 center, Vector3 size)
        {
            var col = go.GetComponent<BoxCollider>();
            if (col == null) col = go.AddComponent<BoxCollider>();
            col.center = center;
            col.size = size;
        }

        private static void EnsureTriggerlessBounds(GameObject go)
        {
            if (go.TryGetComponent<Collider>(out var col)) Object.DestroyImmediate(col);
        }

        private static void SetMat(Transform t, Material mat)
        {
            if (t == null || mat == null) return;
            var r = t.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static Texture2D ImportTexture(string path, bool srgb, bool clamp)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = srgb;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material MakeOpaque(string name, Shader shader, Color baseCol, float smoothness, float metallic, Color? hdrEmission = null)
        {
            string path = $"{MatDir}/{name}.mat";
            Material mat = LoadOrCreateMat(path, shader);
            mat.SetFloat("_Surface", 0f);
            mat.renderQueue = (int)RenderQueue.Geometry;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseCol);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (hdrEmission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", hdrEmission.Value);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeTransparent(string name, Shader shader, Color baseCol, float smoothness, Texture2D tex, Color? emission = null)
        {
            string path = $"{MatDir}/{name}.mat";
            Material mat = LoadOrCreateMat(path, shader);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);          // Double-sided glass & holo!
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseCol);
            if (mat.HasProperty("_BaseMap") && tex != null) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex") && tex != null) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D EnsureSoftParticleDiscTexture(string assetPath)
        {
            EnsureFolder("Assets/_Game/Art/Textures");
            EnsureFolder(TexDir);

            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null) return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_SoftParticleDisc",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float center = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / center;
                    float dy = (y - center) / center;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            AssetDatabase.CreateAsset(tex, assetPath);
            EditorUtility.SetDirty(tex);
            return tex;
        }

        private static Material MakeSpriteParticleMat(string name, Shader shader, Texture2D tex)
        {
            string path = $"{MatDir}/{name}.mat";
            Material mat = LoadOrCreateMat(path, shader);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_MainTex") && tex != null) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap") && tex != null) mat.SetTexture("_BaseMap", tex);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreateMat(string path, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int idx = folder.LastIndexOf('/');
            AssetDatabase.CreateFolder(folder.Substring(0, idx), folder.Substring(idx + 1));
        }
    }
}
