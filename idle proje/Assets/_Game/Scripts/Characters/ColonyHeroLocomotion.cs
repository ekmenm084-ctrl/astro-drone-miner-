using AstroCore.CameraInput;
using AstroCore.Planets;
using AstroCore.UI;
using UnityEngine;

namespace AstroCore.Characters
{
    /// <summary>
    /// Aktif 3D koloni karakterini tam küresel gezegen yüzeyinde 360° kesintisiz yürüten/koşturan,
    /// dümdüz koşulduğunda büyük çember (great circle) boyunca tüm gezegeni dolaşıp başlangıç noktasına
    /// geri getiren izometrik + 1. şahıs (FPS) küresel yerçekimi hareket kontrolcüsü.
    /// </summary>
    public sealed class ColonyHeroLocomotion : MonoBehaviour
    {
        private const float StructureScale = 5f;

        [Header("Küresel Hareket ve Dönüş Hızları")]
        [SerializeField] private float walkSpeed = 11f;
        [SerializeField] private float runSpeed = 24f;
        [SerializeField] private float rotationSharpness = 14f;
        [SerializeField] private float thirdPersonTurnSpeed = 135f;
        [SerializeField] private float firstPersonTurnSpeed = 112f;
        [SerializeField] private bool followWithCamera = true;

        [Header("Referanslar")]
        [SerializeField] private IsometricCameraRig cameraRig;

        // Kuzey Kutbu Yeni Blender Ana Üssü İç/Dış Sabit Engelleri (x, z, yarıçap):
        private static readonly Vector3[] NorthPoleBaseObstacles =
        {
            new Vector3(-5.18f,  5.10f, 4.95f), // İç Mekan 4'lü Cam Silo Kümesi (Int_SiloPad)
            new Vector3( 5.80f,  3.30f, 2.05f), // İç Mekan Kavisli Hologram Konsol Masaları (Int_HoloDesk)
            new Vector3(-11.9f,  2.00f, 2.15f), // İç Mekan Hareketli Maden Taşıma Rayı (Int_Conv_Body)
            new Vector3(13.80f, 13.50f, 4.20f), // Dış Sağ Büyük Rafineri Silosu 1
            new Vector3(15.20f,  5.30f, 3.60f), // Dış Sağ Büyük Rafineri Silosu 2
            new Vector3(-20.4f, 12.80f, 3.60f), // Dış Sol Cevher Besleme Haznesi (Hopper)
        };

        // Blender Ana Üs Kubbe Merkezi & Yarıçapı (Ön garaj kapısı X: -4.1..+4.1, Z < -6.5 tam açık!)
        private static readonly Vector2 BlenderDomeCenterXZ = new Vector2(-2.25f, 3.53f);
        private const float BlenderDomeWallRadius = 14.15f;
        private const float BlenderDomeWallHalfThickness = 0.72f;

        private CharacterRigController cachedRig;
        private Transform lastChild;
        private Buildings.MiningStation[] sceneMines;
        private Buildings.LaunchpadStation sceneLaunchpad;
        private Buildings.DroneStorageDepot sceneDroneDepot;
        private SphericalSurfaceObstacle[] sceneSurfaceObstacles;
        private Vector3 previousTangentForward = Vector3.back;
        private float previousSpeed;
        private bool hasFacingOverride;
        private Vector3 facingOverrideWorldTarget;

        public Vector3 CurrentVelocity { get; private set; }
        public bool IsMoving => CurrentVelocity.sqrMagnitude > 0.02f;
        public CharacterRigController ActiveRig => cachedRig;

        public void SetIdleFacingTarget(bool active, Vector3 worldTarget)
        {
            hasFacingOverride = active;
            facingOverrideWorldTarget = worldTarget;
        }

        private void Awake()
        {
            if (cameraRig == null)
            {
                cameraRig = FindAnyObjectByType<IsometricCameraRig>();
            }
            if (cameraRig != null)
            {
                cameraRig.SetFirstPersonHeroRoot(transform);
            }
            if (GetComponent<ColonyHeroActionController>() == null)
            {
                gameObject.AddComponent<ColonyHeroActionController>();
            }
            if (FindAnyObjectByType<Mining.NextMineGroundGuide>() == null)
            {
                var guideGo = new GameObject("NextMineGroundGuide");
                guideGo.AddComponent<Mining.NextMineGroundGuide>();
            }
            CacheWorldObstacles();
            SnapToSurface();
        }

        public void Configure(IsometricCameraRig camRig)
        {
            cameraRig = camRig;
            if (cameraRig != null)
            {
                cameraRig.SetFirstPersonHeroRoot(transform);
            }
        }

        private void Update()
        {
            RefreshActiveRigReference();

            bool hudInteractable = UIManager.Instance == null || UIManager.Instance.CurrentScreen == UIScreenType.GameplayHUD;
            Vector2 rawInput = Vector2.zero;
            bool sprint = false;

            if (hudInteractable && MovementJoystickControl.Instance != null)
            {
                rawInput = MovementJoystickControl.Instance.InputVector;
                sprint = MovementJoystickControl.Instance.IsSprinting;
            }

            float dt = Time.deltaTime;
            bool isFirstPerson = cameraRig != null && cameraRig.IsFirstPerson;

            if (isFirstPerson)
            {
                UpdateFirstPersonMovement(rawInput, sprint, dt);
                return;
            }

            float inputMag = Mathf.Clamp01(rawInput.magnitude);
            bool hasTurn = Mathf.Abs(rawInput.x) > 0.05f;
            bool hasForward = Mathf.Abs(rawInput.y) > 0.05f;

            if ((hasTurn || hasForward) && dt > 0f)
            {
                Vector3 prevPos = transform.position;
                Vector3 heroUp = SphericalPlanetMath.GetSurfaceNormal(prevPos);

                // Karakterin mevcut ileri yönü (-transform.forward çünkü mesh -Z'ye bakar)
                Vector3 curForward = Vector3.ProjectOnPlane(-transform.forward, heroUp);
                if (curForward.sqrMagnitude < 1e-5f)
                {
                    curForward = Vector3.ProjectOnPlane(Vector3.forward, heroUp);
                }
                curForward.Normalize();

                // Sola (A / Sol) veya Sağa (D / Sağ) basıldığında karakter kendi ekseninde döner;
                // Arkasına kilitli 3. şahıs kamera da anlık olarak karakterle birlikte döner!
                float signedTurnDeg = 0f;
                if (hasTurn)
                {
                    signedTurnDeg = rawInput.x * thirdPersonTurnSpeed * dt;
                    curForward = (Quaternion.AngleAxis(signedTurnDeg, heroUp) * curForward).normalized;
                }

                Vector3 nextPos = prevPos;
                bool useRun = false;
                float moveInputMag = 0f;

                if (hasForward)
                {
                    float absY = Mathf.Clamp01(Mathf.Abs(rawInput.y));
                    bool movingForward = rawInput.y > 0f;
                    useRun = movingForward && (sprint || absY > 0.68f);
                    moveInputMag = absY;

                    float moveSpeed = movingForward
                        ? (useRun ? Mathf.Lerp(walkSpeed, runSpeed, (absY - 0.05f) / 0.95f) : Mathf.Lerp(walkSpeed * 0.55f, walkSpeed, absY / 0.68f))
                        : (walkSpeed * 0.70f * absY);

                    Vector3 moveDir = curForward * Mathf.Sign(rawInput.y);
                    nextPos = ResolveSphericalSurfaceAndObstacles(prevPos + moveDir * (moveSpeed * dt));
                }

                Vector3 newUp = SphericalPlanetMath.GetSurfaceNormal(nextPos);
                Vector3 finalForward = Vector3.ProjectOnPlane(curForward, newUp);
                if (finalForward.sqrMagnitude < 1e-5f) finalForward = Vector3.ProjectOnPlane(-transform.forward, newUp);
                finalForward.Normalize();

                CurrentVelocity = (nextPos - prevPos) / Mathf.Max(dt, 0.0001f);
                transform.position = nextPos;
                transform.rotation = Quaternion.LookRotation(-finalForward, newUp);

                if (cachedRig != null)
                {
                    previousTangentForward = finalForward;
                    float yawRate = signedTurnDeg / Mathf.Max(dt, 0.001f);
                    float curSpeed = CurrentVelocity.magnitude;
                    float accel = (curSpeed - previousSpeed) / Mathf.Max(dt, 0.001f);
                    previousSpeed = curSpeed;

                    float animMag = hasForward ? moveInputMag : (Mathf.Abs(rawInput.x) * 0.35f);
                    cachedRig.SetMovementInputMagnitude(animMag, useRun);
                    cachedRig.SetDynamicMotion(
                        Mathf.Clamp(-yawRate / 220f, -1f, 1f),
                        Mathf.Clamp(accel / 28f, -1f, 1f));
                }

                if (followWithCamera && cameraRig != null)
                {
                    cameraRig.FocusOn(transform.position);
                }
            }
            else
            {
                float decel = -previousSpeed / Mathf.Max(dt, 0.016f);
                previousSpeed = 0f;
                CurrentVelocity = Vector3.zero;

                Vector3 heroUp = SphericalPlanetMath.GetSurfaceNormal(transform.position);
                Vector3 curFwd = Vector3.ProjectOnPlane(-transform.forward, heroUp);
                if (curFwd.sqrMagnitude > 1e-4f) previousTangentForward = curFwd.normalized;

                if (hasFacingOverride && dt > 0f)
                {
                    Vector3 toTarget = Vector3.ProjectOnPlane(facingOverrideWorldTarget - transform.position, heroUp);
                    if (toTarget.sqrMagnitude > 0.04f)
                    {
                        Quaternion faceRot = Quaternion.LookRotation(-toTarget.normalized, heroUp);
                        transform.rotation = Quaternion.Slerp(
                            transform.rotation,
                            faceRot,
                            1f - Mathf.Exp(-10f * dt));
                    }
                }
                else if (dt > 0f && curFwd.sqrMagnitude > 1e-4f)
                {
                    // Gezegenin herhangi bir noktasında karakterin yerel yerçekimi dikliğini koru
                    Quaternion uprightRot = Quaternion.LookRotation(-curFwd.normalized, heroUp);
                    transform.rotation = Quaternion.Slerp(transform.rotation, uprightRot, 1f - Mathf.Exp(-12f * dt));
                }

                if (cachedRig != null)
                {
                    cachedRig.SetMovementInputMagnitude(0f, false);
                    cachedRig.SetDynamicMotion(0f, Mathf.Clamp(decel / 35f, -0.6f, 0f));
                }
            }
        }

        private void UpdateFirstPersonMovement(Vector2 rawInput, bool sprint, float dt)
        {
            if (dt <= 0f || cameraRig == null) return;

            bool hasTurn = Mathf.Abs(rawInput.x) > 0.06f;
            bool hasForward = Mathf.Abs(rawInput.y) > 0.06f;

            if (hasTurn)
            {
                cameraRig.AddFirstPersonYaw(rawInput.x * firstPersonTurnSpeed * dt);
            }

            if (hasForward)
            {
                float absY = Mathf.Clamp01(Mathf.Abs(rawInput.y));
                bool movingForward = rawInput.y > 0f;
                bool useRun = movingForward && (sprint || absY > 0.68f);
                float moveSpeed = movingForward
                    ? (useRun ? Mathf.Lerp(walkSpeed, runSpeed, (absY - 0.06f) / 0.94f) : Mathf.Lerp(walkSpeed * 0.55f, walkSpeed, absY / 0.68f))
                    : (walkSpeed * 0.72f * absY);

                Vector3 prevPos = transform.position;
                Vector3 heroUp = SphericalPlanetMath.GetSurfaceNormal(prevPos);
                Vector3 moveDir = Vector3.ProjectOnPlane(cameraRig.FirstPersonPlanarForward, heroUp).normalized * Mathf.Sign(rawInput.y);
                Vector3 nextPos = ResolveSphericalSurfaceAndObstacles(prevPos + moveDir * (moveSpeed * dt));

                CurrentVelocity = (nextPos - prevPos) / Mathf.Max(dt, 0.0001f);
                transform.position = nextPos;

                if (cachedRig != null)
                {
                    cachedRig.SetMovementInputMagnitude(absY, useRun);
                }
                cameraRig.NotifyFirstPersonMotion(absY * (useRun ? 1.0f : 0.65f));
                cameraRig.FocusOn(transform.position);
            }
            else
            {
                CurrentVelocity = Vector3.zero;
                float turnStep = hasTurn ? Mathf.Abs(rawInput.x) * 0.32f : 0f;
                if (cachedRig != null)
                {
                    cachedRig.SetMovementInputMagnitude(turnStep, false);
                }
                cameraRig.NotifyFirstPersonMotion(0f);
            }

            // FPS çerçevesini karakterin yeni küresel konumuna taşı ve mesh'i (+180° -Z ön yüz) hizala
            cameraRig.SyncFirstPersonFrameToHero();
            transform.rotation = cameraRig.FirstPersonWorldYawRotation * Quaternion.Euler(0f, 180f, 0f);
        }

        private void RefreshActiveRigReference()
        {
            if (transform.childCount == 0)
            {
                cachedRig = null;
                lastChild = null;
                return;
            }

            Transform firstChild = transform.GetChild(0);
            if (firstChild != lastChild || cachedRig == null)
            {
                lastChild = firstChild;
                cachedRig = firstChild.GetComponentInChildren<CharacterRigController>(true);
            }
        }

        private void CacheWorldObstacles()
        {
            if (sceneMines == null || sceneMines.Length == 0)
            {
                sceneMines = FindObjectsByType<Buildings.MiningStation>();
            }
            if (sceneLaunchpad == null)
            {
                sceneLaunchpad = FindAnyObjectByType<Buildings.LaunchpadStation>();
            }
            if (sceneDroneDepot == null)
            {
                sceneDroneDepot = FindAnyObjectByType<Buildings.DroneStorageDepot>();
            }
            if (sceneSurfaceObstacles == null || sceneSurfaceObstacles.Length == 0)
            {
                sceneSurfaceObstacles = FindObjectsByType<SphericalSurfaceObstacle>();
            }
        }

        private Vector3 ResolveSphericalSurfaceAndObstacles(Vector3 candidate)
        {
            CacheWorldObstacles();

            float northPoleOffset = SampleNorthPoleBaseHeight(candidate);
            candidate = SphericalPlanetMath.ProjectToSurface(candidate, northPoleOffset);

            const float heroRadius = 0.38f * 2.0f;

            // 1. Kuzey Kutbu Yeni Blender Ana Koloni Üssü Kubbe Duvarı ve İç/Dış Engeller (Yalnızca Kuzey Kutbu üs bölgesindeyken aktif!)
            if (candidate.y > -12f && (candidate.x * candidate.x + candidate.z * candidate.z) < 55f * 55f)
            {
                Vector2 xz = new Vector2(candidate.x, candidate.z);

                // Dairesel Kubbe Duvarı (Ön garaj kapısı X: -3.9..+3.9, Z < -6.5 tamamen açık geçit!)
                bool inFrontDoorwayCorridor = xz.x >= -3.85f && xz.x <= 3.85f && xz.y <= -6.20f;
                if (!inFrontDoorwayCorridor)
                {
                    Vector2 toHero = xz - BlenderDomeCenterXZ;
                    float r = toHero.magnitude;
                    float innerLimit = BlenderDomeWallRadius - BlenderDomeWallHalfThickness - heroRadius;
                    float outerLimit = BlenderDomeWallRadius + BlenderDomeWallHalfThickness + heroRadius;
                    if (r > innerLimit && r < outerLimit)
                    {
                        Vector2 radialDir = r > 1e-4f ? (toHero / r) : Vector2.down;
                        xz = BlenderDomeCenterXZ + radialDir * (r < BlenderDomeWallRadius ? innerLimit : outerLimit);
                    }
                }

                for (int i = 0; i < NorthPoleBaseObstacles.Length; i++)
                {
                    Vector3 obs = NorthPoleBaseObstacles[i];
                    Vector2 obsCenter = new Vector2(obs.x, obs.y);
                    float minDist = obs.z + heroRadius;
                    Vector2 delta = xz - obsCenter;
                    float d = delta.magnitude;
                    if (d < minDist)
                    {
                        Vector2 pushDir = d > 1e-4f ? (delta / d) : Vector2.down;
                        xz = obsCenter + pushDir * minDist;
                    }
                }

                candidate.x = xz.x;
                candidate.z = xz.y;
            }

            // 2. Kargo Roketi Rampası ve Drone Maden Deposu (3D küresel teğet itme)
            if (sceneLaunchpad != null)
            {
                candidate = PushOutSphericalObstacle(candidate, sceneLaunchpad.transform.position, 1.95f * StructureScale + heroRadius);
            }
            if (sceneDroneDepot != null)
            {
                candidate = PushOutSphericalObstacle(candidate, sceneDroneDepot.transform.position, 1.65f * StructureScale + heroRadius);
            }

            // 3. Küre üzerindeki tüm maden istasyonları
            if (sceneMines != null)
            {
                float minMineDist = 1.65f * StructureScale + heroRadius;
                for (int i = 0; i < sceneMines.Length; i++)
                {
                    if (sceneMines[i] == null) continue;
                    candidate = PushOutSphericalObstacle(candidate, sceneMines[i].transform.position, minMineDist);
                }
            }

            // 4. Küre üzerindeki tüm kademeli kanyon kayaları ve sivri dağlar
            if (sceneSurfaceObstacles != null)
            {
                for (int i = 0; i < sceneSurfaceObstacles.Length; i++)
                {
                    SphericalSurfaceObstacle obs = sceneSurfaceObstacles[i];
                    if (obs == null || obs.Radius <= 0.05f) continue;
                    candidate = PushOutSphericalObstacle(candidate, obs.transform.position, obs.Radius + heroRadius);
                }
            }

            northPoleOffset = SampleNorthPoleBaseHeight(candidate);
            return SphericalPlanetMath.ProjectToSurface(candidate, northPoleOffset);
        }

        private static Vector3 PushOutSphericalObstacle(Vector3 candidate, Vector3 obstacleWorldPos, float minDist)
        {
            Vector3 diff = candidate - obstacleWorldPos;
            if (diff.sqrMagnitude >= minDist * minDist)
            {
                return candidate;
            }

            Vector3 obsUp = SphericalPlanetMath.GetSurfaceNormal(obstacleWorldPos);
            Vector3 tangentDiff = Vector3.ProjectOnPlane(diff, obsUp);
            Vector3 pushDir = tangentDiff.sqrMagnitude > 1e-4f
                ? tangentDiff.normalized
                : (SphericalPlanetMath.CreateSurfaceRotation(obsUp, 0f) * Vector3.back);

            return obstacleWorldPos + pushDir * minDist;
        }

        private static float SampleNorthPoleBaseHeight(Vector3 worldPos)
        {
            if (worldPos.y < -10f)
            {
                return 0.02f;
            }

            float x = worldPos.x;
            float z = worldPos.z;
            const float platformDeckY = 1.66f; // Blender Platform_TopDeck / InnerFloor üst yüzeyi (0.37 * 4.5)
            const float garageFloorY  = 1.92f; // Garaj eşiği (0.43 * 4.5)

            // Ön garaj eşik alanı (X: -4.6..+4.6, Z: -15.2..-8.5)
            if (x >= -4.6f && x <= 4.6f && z >= -15.2f && z <= -8.5f)
            {
                return garageFloorY;
            }

            // Ana Blender üs platformu (X: -25.4..+23.6, Z: -19.5..+26.0) + çevresel yumuşak çıkış rampası (2.6m)
            const float minX = -25.4f;
            const float maxX =  23.6f;
            const float minZ = -20.5f;
            const float maxZ =  26.0f;
            const float rampMargin = 2.8f;

            float dx = Mathf.Max(0f, Mathf.Max(minX - x, x - maxX));
            float dz = Mathf.Max(0f, Mathf.Max(minZ - z, z - maxZ));
            float edgeDist = Mathf.Sqrt(dx * dx + dz * dz);

            if (edgeDist <= 0.001f)
            {
                return platformDeckY;
            }
            if (edgeDist < rampMargin)
            {
                float t = 1f - (edgeDist / rampMargin);
                return Mathf.Lerp(0.02f, platformDeckY, t * t * (3f - 2f * t));
            }

            return 0.02f;
        }

        private void SnapToSurface()
        {
            transform.position = ResolveSphericalSurfaceAndObstacles(transform.position);
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(transform.position);
            Vector3 fwd = Vector3.ProjectOnPlane(-transform.forward, up);
            if (fwd.sqrMagnitude > 1e-4f)
            {
                transform.rotation = Quaternion.LookRotation(-fwd.normalized, up);
            }
        }
    }
}
