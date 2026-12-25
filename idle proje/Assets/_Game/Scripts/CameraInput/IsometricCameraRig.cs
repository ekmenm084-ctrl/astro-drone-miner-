using System;
using AstroCore.Planets;
using AstroCore.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace AstroCore.CameraInput
{
    /// <summary>
    /// 360° Tam Küresel Gezegen üzerinde paralel taşınan (parallel-transported)
    /// 3D İzometrik (Orthographic) ve 1. Şahıs (Perspective FPS) çift modlu kamera ve güneş takip sistemi.
    /// </summary>
    [ExecuteAlways]
    public sealed class IsometricCameraRig : MonoBehaviour
    {
        [Header("İzometrik Açı ve Kadraj")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light directionalSunLight;
        [SerializeField] private Vector3 isometricEulerAngles = new Vector3(38f, 45f, 0f);
        [SerializeField] private float cameraDistance = 260f;
        [SerializeField, Range(8f, 300f)] private float defaultOrthoSize = 48f;
        [SerializeField] private Vector2 orthoSizeLimits = new Vector2(10f, 280f);

        [Header("Yumuşatma (Küresel Takip)")]
        [SerializeField] private Vector2 panBoundsX = new Vector2(-360f, 360f);
        [SerializeField] private Vector2 panBoundsZ = new Vector2(-360f, 360f);
        [SerializeField, Range(0.05f, 0.5f)] private float panSmoothTime = 0.12f;
        [SerializeField, Range(0.05f, 0.5f)] private float zoomSmoothTime = 0.12f;

        [Header("3. Şahıs (Arkadan Kilitli Takip) Kamera Ayarları")]
        [SerializeField] private float thirdPersonFov = 58f;
        [SerializeField] private float thirdPersonDistance = 15.5f;
        [SerializeField] private float thirdPersonHeight = 7.4f;
        [SerializeField] private float thirdPersonLookAhead = 6.5f;
        [SerializeField] private float thirdPersonLookHeight = 2.6f;
        [SerializeField] private Vector2 thirdPersonDistanceLimits = new Vector2(8.5f, 28f);
        [SerializeField] private float thirdPersonFollowSharpness = 14f;

        [Header("1. Şahıs (FPS) Bakış Ayarları (2x Karakter Boyutu)")]
        [SerializeField] private float firstPersonFov = 68f;
        [SerializeField] private float firstPersonEyeHeight = 2.96f;
        [SerializeField] private float freeLookSensitivity = 0.18f;

        private static readonly Vector3 DefaultSunEuler = new Vector3(42f, -35f, 0f);

        private Vector3 desiredPivotPosition;
        private Vector3 pivotVelocity;
        private float desiredOrthoSize;
        private float zoomVelocity;
        private float desiredThirdPersonDistance;
        private Vector3 thirdPersonSmoothedForward = Vector3.back;
        private bool thirdPersonForwardInitialized;

        private Vector3 pivotUp = Vector3.up;
        private Quaternion tangentFrameRotation = Quaternion.identity;

        private Transform firstPersonHeroRoot;
        private bool isFirstPerson;
        private bool hasEnteredFirstPersonOnce;
        private Vector3 fpsUp = Vector3.up;
        private Quaternion fpsFrameRotation = Quaternion.identity;
        private float fpYaw;
        private float fpPitch = 4f;
        private float fpBobPhase;
        private float fpBobBlend;
        private bool isFreeLookDragging;
        private Vector2 lastFreeLookPos;
        private bool cursorTempUnlocked;

        public Camera TargetCamera => targetCamera;
        public float CurrentOrthoSize => targetCamera != null ? targetCamera.orthographicSize : defaultOrthoSize;
        public bool IsFirstPerson => isFirstPerson;
        public bool IsFirstPersonCursorLocked => Application.isPlaying && isFirstPerson && Cursor.lockState == CursorLockMode.Locked;
        public float FirstPersonYaw => fpYaw;
        public Vector3 PivotUp => pivotUp;
        public Quaternion TangentFrameRotation => tangentFrameRotation;

        public Vector3 IsometricTangentForward
        {
            get
            {
                if (Application.isPlaying && !isFirstPerson && firstPersonHeroRoot != null)
                {
                    Vector3 up = SphericalPlanetMath.GetSurfaceNormal(firstPersonHeroRoot.position);
                    Vector3 fwd = Vector3.ProjectOnPlane(-firstPersonHeroRoot.forward, up);
                    if (fwd.sqrMagnitude > 1e-5f) return fwd.normalized;
                }
                return tangentFrameRotation * (Quaternion.Euler(0f, isometricEulerAngles.y, 0f) * Vector3.forward);
            }
        }

        public Vector3 IsometricTangentRight
        {
            get
            {
                if (Application.isPlaying && !isFirstPerson && firstPersonHeroRoot != null)
                {
                    Vector3 up = SphericalPlanetMath.GetSurfaceNormal(firstPersonHeroRoot.position);
                    Vector3 fwd = IsometricTangentForward;
                    Vector3 right = Vector3.Cross(up, fwd);
                    if (right.sqrMagnitude > 1e-5f) return right.normalized;
                }
                return tangentFrameRotation * (Quaternion.Euler(0f, isometricEulerAngles.y, 0f) * Vector3.right);
            }
        }

        public Quaternion FirstPersonWorldYawRotation =>
            fpsFrameRotation * Quaternion.Euler(0f, fpYaw, 0f);

        public Vector3 FirstPersonPlanarForward =>
            FirstPersonWorldYawRotation * Vector3.forward;

        public event Action<bool> OnViewModeChanged;

        private void Awake()
        {
            EnsureCameraReference();
            desiredPivotPosition = ProjectPivotToSphere(transform.position);
            desiredOrthoSize = Mathf.Clamp(defaultOrthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
            desiredThirdPersonDistance = Mathf.Clamp(thirdPersonDistance, thirdPersonDistanceLimits.x, thirdPersonDistanceLimits.y);
            ResetSphericalFrameAt(desiredPivotPosition);
            ApplyImmediate();
        }

        private void OnValidate()
        {
            EnsureCameraReference();
            desiredPivotPosition = ProjectPivotToSphere(transform.position);
            desiredOrthoSize = Mathf.Clamp(defaultOrthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
            if (!Application.isPlaying)
            {
                ResetSphericalFrameAt(desiredPivotPosition);
                ApplyImmediate();
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (isFirstPerson)
                {
                    ApplyHeroShadowOnlyMode(false);
                }
            }
        }

        private void LateUpdate()
        {
            if (targetCamera == null) return;

            if (!Application.isPlaying)
            {
                ApplyImmediate();
                return;
            }

            EnsureSunLightReference();
            HandleViewModeShortcutKeys();

            if (isFirstPerson)
            {
                EnsureFirstPersonHeroRoot();
                ApplyHeroShadowOnlyMode(true);
                UpdateFirstPersonCursorState();
                HandleFirstPersonFreeLook();
                PositionFirstPersonCamera();
                return;
            }

            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            EnsureFirstPersonHeroRoot();
            ApplyHeroShadowOnlyMode(false);

            HandleThirdPersonScrollZoom();
            PositionThirdPersonLockedCamera(Time.deltaTime);
        }

        public void SetFirstPersonHeroRoot(Transform heroRoot)
        {
            firstPersonHeroRoot = heroRoot;
        }

        public void ToggleViewMode()
        {
            SetFirstPerson(!isFirstPerson);
        }

        public void SetFirstPerson(bool enable)
        {
            EnsureCameraReference();
            EnsureSunLightReference();
            EnsureFirstPersonHeroRoot();
            if (targetCamera == null) return;

            isFirstPerson = enable;
            isFreeLookDragging = false;
            cursorTempUnlocked = false;

            if (isFirstPerson)
            {
                Vector3 heroPos = firstPersonHeroRoot != null ? firstPersonHeroRoot.position : transform.position;
                fpsUp = SphericalPlanetMath.GetSurfaceNormal(heroPos);
                fpsFrameRotation = ParallelTransport(tangentFrameRotation, pivotUp, fpsUp);

                Vector3 worldFwd = fpsFrameRotation * Vector3.forward;
                if (firstPersonHeroRoot != null)
                {
                    // Karakter mesh'inin ön yüzü -Z olduğu için dünya üzerindeki bakış yönü -forward'dır
                    Vector3 heroFwd = Vector3.ProjectOnPlane(-firstPersonHeroRoot.forward, fpsUp);
                    if (heroFwd.sqrMagnitude > 1e-4f)
                    {
                        worldFwd = heroFwd.normalized;
                    }

                    if (!hasEnteredFirstPersonOnce && heroPos.y > -10f)
                    {
                        hasEnteredFirstPersonOnce = true;
                    }
                }

                Vector3 localFwd = Quaternion.Inverse(fpsFrameRotation) * worldFwd;
                fpYaw = Mathf.Atan2(localFwd.x, localFwd.z) * Mathf.Rad2Deg;
                fpPitch = 4f;
                fpBobBlend = 0f;

                targetCamera.orthographic = false;
                targetCamera.fieldOfView = firstPersonFov;
                targetCamera.nearClipPlane = 0.08f;
                targetCamera.farClipPlane = 2200f;

                ApplyHeroShadowOnlyMode(true);
                UpdateFirstPersonCursorState();
                PositionFirstPersonCamera();
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ApplyHeroShadowOnlyMode(false);

                pivotUp = fpsUp;
                tangentFrameRotation = fpsFrameRotation;

                var baseCtrl = AstroCore.Buildings.ColonyBaseController.Instance;
                if (baseCtrl != null)
                {
                    desiredOrthoSize = Mathf.Clamp(baseCtrl.IsHeroInsideBase ? 32f : defaultOrthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
                    desiredThirdPersonDistance = baseCtrl.IsHeroInsideBase ? 11.5f : 15.5f;
                }

                targetCamera.orthographic = false;
                targetCamera.fieldOfView = thirdPersonFov;
                targetCamera.nearClipPlane = 0.25f;
                targetCamera.farClipPlane = 2200f;
                zoomVelocity = 0f;

                if (firstPersonHeroRoot != null)
                {
                    FocusOn(firstPersonHeroRoot.position);
                    transform.position = desiredPivotPosition;
                    TransportPivotFrameTo(transform.position);
                    pivotVelocity = Vector3.zero;
                    Vector3 up = SphericalPlanetMath.GetSurfaceNormal(firstPersonHeroRoot.position);
                    Vector3 heroFwd = Vector3.ProjectOnPlane(-firstPersonHeroRoot.forward, up);
                    if (heroFwd.sqrMagnitude > 1e-5f)
                    {
                        thirdPersonSmoothedForward = heroFwd.normalized;
                        thirdPersonForwardInitialized = true;
                    }
                }

                PositionThirdPersonLockedCamera(1f);
            }

            OnViewModeChanged?.Invoke(isFirstPerson);
        }

        public void SyncFirstPersonFrameToHero()
        {
            if (firstPersonHeroRoot == null) return;
            Vector3 newUp = SphericalPlanetMath.GetSurfaceNormal(firstPersonHeroRoot.position);
            fpsFrameRotation = ParallelTransport(fpsFrameRotation, fpsUp, newUp);
            fpsUp = newUp;
        }

        /// <summary>
        /// Kapıdan üsse girerken veya çıkarken 1. Şahıs kamerasını anında karakterin baktığı yöne hizalar.
        /// </summary>
        public void AlignFirstPersonToHeroForward(float pitchDegrees = 2f)
        {
            EnsureFirstPersonHeroRoot();
            if (firstPersonHeroRoot == null) return;

            SyncFirstPersonFrameToHero();
            Vector3 worldFwd = Vector3.ProjectOnPlane(-firstPersonHeroRoot.forward, fpsUp);
            if (worldFwd.sqrMagnitude > 1e-4f)
            {
                Vector3 localFwd = Quaternion.Inverse(fpsFrameRotation) * worldFwd.normalized;
                fpYaw = Mathf.Atan2(localFwd.x, localFwd.z) * Mathf.Rad2Deg;
            }
            fpPitch = Mathf.Clamp(pitchDegrees, -35f, 40f);
            if (isFirstPerson && targetCamera != null)
            {
                PositionFirstPersonCamera();
            }
        }

        public void AddFirstPersonYaw(float deltaDegrees)
        {
            fpYaw = Mathf.Repeat(fpYaw + deltaDegrees + 180f, 360f) - 180f;
        }

        public void NotifyFirstPersonMotion(float speedFactor)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool moving = speedFactor > 0.05f;
            float targetBlend = moving ? Mathf.Clamp01(speedFactor) : 0f;
            fpBobBlend = Mathf.MoveTowards(fpBobBlend, targetBlend, dt * 6f);
            if (moving)
            {
                fpBobPhase += dt * Mathf.Lerp(7.5f, 12.5f, Mathf.Clamp01(speedFactor));
            }
        }

        public void PanByWorldDelta(Vector3 worldDelta)
        {
            desiredPivotPosition = ProjectPivotToSphere(desiredPivotPosition + worldDelta);
        }

        public void FocusOn(Vector3 worldPoint)
        {
            desiredPivotPosition = ProjectPivotToSphere(worldPoint);
        }

        public void SetDesiredZoom(float orthoSize)
        {
            desiredOrthoSize = Mathf.Clamp(orthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
            // İç mekanda (orthoSize <= 35) kamerayı karaktere hafifçe yaklaştır, dışarıda normal 3. şahıs mesafesine aç
            desiredThirdPersonDistance = Mathf.Clamp(
                orthoSize <= 36f ? 11.5f : 15.5f,
                thirdPersonDistanceLimits.x,
                thirdPersonDistanceLimits.y);
        }

        public void ConfigureWorldScale(
            float camDist,
            float defOrtho,
            Vector2 orthoLimits,
            Vector2 boundsX,
            Vector2 boundsZ,
            float fpEyeHeight = 2.96f)
        {
            cameraDistance = camDist;
            defaultOrthoSize = defOrtho;
            orthoSizeLimits = orthoLimits;
            panBoundsX = boundsX;
            panBoundsZ = boundsZ;
            firstPersonEyeHeight = fpEyeHeight;
            desiredOrthoSize = Mathf.Clamp(defaultOrthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
            desiredPivotPosition = ProjectPivotToSphere(desiredPivotPosition);
            ResetSphericalFrameAt(desiredPivotPosition);
            ApplyImmediate();
        }

        public void ApplyImmediate()
        {
            EnsureCameraReference();
            transform.position = ProjectPivotToSphere(desiredPivotPosition);
            TransportPivotFrameTo(transform.position);
            if (targetCamera != null)
            {
                targetCamera.orthographic = true;
                targetCamera.orthographicSize = Mathf.Clamp(defaultOrthoSize, orthoSizeLimits.x, orthoSizeLimits.y);
                targetCamera.nearClipPlane = 0.3f;
                targetCamera.farClipPlane = 2200f;
                PositionCameraTransform();
            }
        }

        private void ResetSphericalFrameAt(Vector3 worldPos)
        {
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(worldPos);
            pivotUp = up;
            tangentFrameRotation = Quaternion.FromToRotation(Vector3.up, up);
            fpsUp = up;
            fpsFrameRotation = tangentFrameRotation;
        }

        private void TransportPivotFrameTo(Vector3 worldPos)
        {
            Vector3 newUp = SphericalPlanetMath.GetSurfaceNormal(worldPos);
            tangentFrameRotation = ParallelTransport(tangentFrameRotation, pivotUp, newUp);
            pivotUp = newUp;
        }

        private static Quaternion ParallelTransport(Quaternion currentFrame, Vector3 fromUp, Vector3 toUp)
        {
            if ((fromUp - toUp).sqrMagnitude < 1e-10f)
            {
                return currentFrame;
            }

            if (Vector3.Dot(fromUp, toUp) < -0.999f)
            {
                Vector3 fallbackAxis = Vector3.Cross(fromUp, currentFrame * Vector3.right);
                if (fallbackAxis.sqrMagnitude < 1e-5f) fallbackAxis = Vector3.forward;
                return (Quaternion.AngleAxis(180f, fallbackAxis.normalized) * currentFrame).normalized;
            }

            return (Quaternion.FromToRotation(fromUp, toUp) * currentFrame).normalized;
        }

        private void HandleThirdPersonScrollZoom()
        {
            if (Time.timeScale <= 0f) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float delta = scrollY > 0f ? -1.8f : 1.8f;
                    desiredThirdPersonDistance = Mathf.Clamp(
                        desiredThirdPersonDistance + delta,
                        thirdPersonDistanceLimits.x,
                        thirdPersonDistanceLimits.y);
                }
            }
        }

        /// <summary>
        /// Normal (3. Şahıs) kamera: Her zaman karakterin tam arkasına kilitlenir;
        /// karakter sola/sağa döndüğünde kamera da karakterle birlikte arkasından döner!
        /// </summary>
        private void PositionThirdPersonLockedCamera(float dt)
        {
            if (targetCamera == null) return;

            if (targetCamera.orthographic)
            {
                targetCamera.orthographic = false;
                targetCamera.fieldOfView = thirdPersonFov;
                targetCamera.nearClipPlane = 0.25f;
                targetCamera.farClipPlane = 2200f;
            }

            Vector3 heroPos = firstPersonHeroRoot != null ? firstPersonHeroRoot.position : desiredPivotPosition;
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(heroPos);

            // Karakter mesh'inin ön yüzü -Z olduğundan dünya ileri yönü -forward'dır
            Vector3 targetForward = firstPersonHeroRoot != null
                ? Vector3.ProjectOnPlane(-firstPersonHeroRoot.forward, up)
                : Vector3.ProjectOnPlane(tangentFrameRotation * Vector3.forward, up);

            if (targetForward.sqrMagnitude < 1e-5f)
            {
                targetForward = Vector3.ProjectOnPlane(tangentFrameRotation * Vector3.forward, up);
            }
            targetForward.Normalize();

            if (!thirdPersonForwardInitialized || dt >= 0.99f)
            {
                thirdPersonSmoothedForward = targetForward;
                thirdPersonForwardInitialized = true;
            }
            else
            {
                Vector3 projectedCur = Vector3.ProjectOnPlane(thirdPersonSmoothedForward, up);
                if (projectedCur.sqrMagnitude < 1e-5f) projectedCur = targetForward;
                projectedCur.Normalize();

                float blend = 1f - Mathf.Exp(-thirdPersonFollowSharpness * Mathf.Max(dt, 0.001f));
                thirdPersonSmoothedForward = Vector3.Slerp(projectedCur, targetForward, blend).normalized;
            }

            thirdPersonDistance = Mathf.SmoothDamp(
                thirdPersonDistance,
                desiredThirdPersonDistance,
                ref zoomVelocity,
                zoomSmoothTime);

            float heightRatio = thirdPersonDistance / 15.5f;
            float camHeight = thirdPersonHeight * Mathf.Clamp(heightRatio, 0.68f, 1.45f);

            transform.position = heroPos;
            TransportPivotFrameTo(heroPos);

            Vector3 desiredCamPos = heroPos - thirdPersonSmoothedForward * thirdPersonDistance + up * camHeight;
            Vector3 lookTarget = heroPos + up * thirdPersonLookHeight + thirdPersonSmoothedForward * thirdPersonLookAhead;

            targetCamera.transform.position = desiredCamPos;
            targetCamera.transform.rotation = Quaternion.LookRotation((lookTarget - desiredCamPos).normalized, up);
            UpdateSunLightRotation(tangentFrameRotation);
        }

        private void HandleIsometricScrollZoom()
        {
            if (Time.timeScale <= 0f) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float factor = scrollY > 0f ? 0.88f : 1.14f;
                    SetDesiredZoom(desiredOrthoSize * factor);
                }
            }
        }

        private void EnsureCameraReference()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponentInChildren<Camera>();
            }
        }

        private void EnsureSunLightReference()
        {
            if (directionalSunLight != null) return;
            GameObject sunGo = GameObject.Find("Directional Key Light");
            if (sunGo != null)
            {
                directionalSunLight = sunGo.GetComponent<Light>();
            }
        }

        private void UpdateSunLightRotation(Quaternion activeSurfaceFrame)
        {
            if (!Application.isPlaying || directionalSunLight == null) return;
            directionalSunLight.transform.rotation = activeSurfaceFrame * Quaternion.Euler(DefaultSunEuler);
        }

        private void EnsureFirstPersonHeroRoot()
        {
            if (firstPersonHeroRoot == null)
            {
                GameObject spawnGo = GameObject.Find("ColonyHeroSpawnPoint");
                if (spawnGo == null) spawnGo = GameObject.Find("ColonyHeroSpawn");
                if (spawnGo != null) firstPersonHeroRoot = spawnGo.transform;
            }
        }

        private void HandleViewModeShortcutKeys()
        {
            if (Time.timeScale <= 0f) return;
            if (UIManager.Instance != null && UIManager.Instance.CurrentScreen != UIScreenType.GameplayHUD) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // V tuşu ile tek dokunuşta 1. Şahıs <-> İzometrik geçişi
            if (kb.vKey.wasPressedThisFrame)
            {
                ToggleViewMode();
                return;
            }

            // Tab tuşu ile 1. Şahıs modunda imleci geçici olarak aç/kapat
            if (isFirstPerson && kb.tabKey.wasPressedThisFrame)
            {
                cursorTempUnlocked = !cursorTempUnlocked;
                UpdateFirstPersonCursorState();
            }
        }

        private bool ShouldLockFirstPersonCursor()
        {
            if (!Application.isPlaying || !isFirstPerson || Time.timeScale <= 0f) return false;
            if (cursorTempUnlocked) return false;
            if (UIManager.Instance != null && UIManager.Instance.CurrentScreen != UIScreenType.GameplayHUD) return false;
            if (BackpackInventoryModalUI.Instance != null && BackpackInventoryModalUI.Instance.IsOpen) return false;
            if (TechTreeModalUI.Instance != null && TechTreeModalUI.Instance.IsOpen) return false;
            if (BuildingInteractionSheetView.Instance != null && BuildingInteractionSheetView.Instance.IsCardVisible) return false;
            return true;
        }

        private void UpdateFirstPersonCursorState()
        {
            bool shouldLock = ShouldLockFirstPersonCursor();
            if (shouldLock)
            {
                if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.visible) Cursor.visible = false;
            }
            else
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }
        }

        private void HandleFirstPersonFreeLook()
        {
            if (Time.timeScale <= 0f)
            {
                isFreeLookDragging = false;
                return;
            }

            // 1. Şahıs modunda imleç gizli ve kilitliyken doğrudan fare hareketiyle (crosshair ile) yönlendirme!
            Mouse mouse = Mouse.current;
            if (Cursor.lockState == CursorLockMode.Locked && mouse != null)
            {
                isFreeLookDragging = false;
                Vector2 delta = mouse.delta.ReadValue();
                if (delta.sqrMagnitude > 0.0001f)
                {
                    AddFirstPersonYaw(delta.x * freeLookSensitivity);
                    fpPitch = Mathf.Clamp(fpPitch - delta.y * freeLookSensitivity, -58f, 58f);
                }
                return;
            }

            // Eğer kullanıcı Tab ile geçici serbest bıraktıysa, oyun dünyasına tıkladığında tekrar crosshair moduna kilitle
            if (cursorTempUnlocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!overUi)
                {
                    cursorTempUnlocked = false;
                    UpdateFirstPersonCursorState();
                    return;
                }
            }

            // Dokunmatik veya serbest imleç fallback sürükleme
            if (ShouldLockFirstPersonCursor()) return;

            Pointer ptr = Pointer.current;
            if (ptr == null) return;

            if (ptr.press.wasPressedThisFrame)
            {
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!overUi)
                {
                    isFreeLookDragging = true;
                    lastFreeLookPos = ptr.position.ReadValue();
                }
            }
            else if (ptr.press.isPressed && isFreeLookDragging)
            {
                Vector2 cur = ptr.position.ReadValue();
                Vector2 delta = cur - lastFreeLookPos;
                lastFreeLookPos = cur;

                AddFirstPersonYaw(delta.x * freeLookSensitivity);
                fpPitch = Mathf.Clamp(fpPitch - delta.y * freeLookSensitivity, -58f, 58f);
            }
            else if (!ptr.press.isPressed)
            {
                isFreeLookDragging = false;
            }
        }

        private void PositionFirstPersonCamera()
        {
            SyncFirstPersonFrameToHero();

            Vector3 basePos = firstPersonHeroRoot != null ? firstPersonHeroRoot.position : transform.position;
            float bobY = Mathf.Sin(fpBobPhase) * 0.090f * fpBobBlend;
            float bobX = Mathf.Cos(fpBobPhase * 0.5f) * 0.044f * fpBobBlend;

            Quaternion lookRot = FirstPersonWorldYawRotation * Quaternion.Euler(fpPitch, 0f, 0f);
            Vector3 eyePos = basePos + fpsUp * (firstPersonEyeHeight + bobY) + (lookRot * Vector3.right * bobX);

            targetCamera.transform.SetPositionAndRotation(eyePos, lookRot);
            UpdateSunLightRotation(fpsFrameRotation);
        }

        private void ApplyHeroShadowOnlyMode(bool shadowsOnly)
        {
            if (firstPersonHeroRoot == null) return;
            ShadowCastingMode targetMode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            Renderer[] renderers = firstPersonHeroRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].shadowCastingMode != targetMode)
                {
                    renderers[i].shadowCastingMode = targetMode;
                }
            }
        }

        private void PositionCameraTransform()
        {
            Quaternion rot = tangentFrameRotation * Quaternion.Euler(isometricEulerAngles);
            targetCamera.transform.rotation = rot;
            targetCamera.transform.position = transform.position - (rot * Vector3.forward * cameraDistance);
        }

        private static Vector3 ProjectPivotToSphere(Vector3 candidate)
        {
            return SphericalPlanetMath.ProjectToSurface(candidate, 0f);
        }
    }
}
