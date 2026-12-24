using UnityEngine;

namespace AstroCore.Mining
{
    public enum VeinDepletionStage
    {
        Full = 0,          // %100 - %51
        HalfDepleted = 1,  // %50  - %1
        Depleted = 2       // %0
    }

    /// <summary>
    /// Maden damarlarının tükenme aşamalarını (%100 Tam -> %50 Kazılmış -> %0 Tükenmiş),
    /// görsel model değişimini, kazı vuruş titreşimini ve damar yenilenmesini yönetir.
    /// </summary>
    public sealed class OreVeinDepletion : MonoBehaviour
    {
        [Header("Damar Dayanıklılığı ve Kademeli Yenilenme")]
        [SerializeField, Min(10f)] private float maxIntegrity = 120f;
        [SerializeField, Min(1f)] private float regenerationDelaySeconds = 6f;
        [SerializeField, Range(0.005f, 0.25f)] private float regenPercentPerSecond = 0.025f;
        [SerializeField, Range(0.05f, 0.50f)] private float minMineableRecoveryRatio = 0.10f;

        [Header("Aşama Modelleri (Opsiyonel / Placeholder Uyumlu)")]
        [SerializeField] private GameObject fullVisual;
        [SerializeField] private GameObject halfDepletedVisual;
        [SerializeField] private GameObject depletedVisual;

        [Header("Kazı Vuruş Geri Bildirimi")]
        [SerializeField] private Transform feedbackTransform;
        [SerializeField] private float hitPunchScale = 0.08f;

        private float currentIntegrity;
        private float timeSinceLastHit;
        private bool isLockedInRecovery;
        private Vector3 initialLocalScale = Vector3.one;
        private Vector3 baseLocalScale = Vector3.one;
        private float punchTimer;

        public float MaxIntegrity => maxIntegrity;
        public float CurrentIntegrity => currentIntegrity;
        public float IntegrityRatio => maxIntegrity > 0f ? Mathf.Clamp01(currentIntegrity / maxIntegrity) : 0f;
        public bool IsDepleted => currentIntegrity <= 0.001f || isLockedInRecovery;
        public bool IsRegenerating => currentIntegrity < maxIntegrity - 0.01f && timeSinceLastHit >= regenerationDelaySeconds;
        public float RegenerationRemainingSeconds
        {
            get
            {
                if (!IsDepleted) return 0f;
                float delayLeft = Mathf.Max(0f, regenerationDelaySeconds - timeSinceLastHit);
                float targetIntegrity = maxIntegrity * minMineableRecoveryRatio;
                float missing = Mathf.Max(0f, targetIntegrity - currentIntegrity);
                float regenMult = Progression.ResearchManager.Instance != null ? Progression.ResearchManager.Instance.VeinRegenSpeedMultiplier : 1f;
                float rate = Mathf.Max(0.1f, maxIntegrity * regenPercentPerSecond * regenMult);
                return delayLeft + (missing / rate);
            }
        }

        public void ConfigureDepletion(float integrity, float regenDelay = 6f, float percentPerSec = 0.025f)
        {
            maxIntegrity = Mathf.Max(10f, integrity);
            regenerationDelaySeconds = Mathf.Max(2f, regenDelay);
            regenPercentPerSecond = Mathf.Clamp(percentPerSec, 0.005f, 0.25f);
            currentIntegrity = maxIntegrity;
            timeSinceLastHit = 0f;
            isLockedInRecovery = false;
            RefreshVisualStage();
        }

        public void ResetFullIntegrity()
        {
            currentIntegrity = maxIntegrity;
            timeSinceLastHit = 0f;
            isLockedInRecovery = false;
            RefreshVisualStage();
        }

        public VeinDepletionStage CurrentStage
        {
            get
            {
                float ratio = IntegrityRatio;
                if (ratio <= 0.001f || isLockedInRecovery) return VeinDepletionStage.Depleted;
                if (ratio <= 0.50f) return VeinDepletionStage.HalfDepleted;
                return VeinDepletionStage.Full;
            }
        }

        private void Awake()
        {
            currentIntegrity = maxIntegrity;
            timeSinceLastHit = 0f;
            isLockedInRecovery = false;
            if (feedbackTransform == null) feedbackTransform = transform;
            if (feedbackTransform.localScale.sqrMagnitude > 0.001f)
            {
                initialLocalScale = feedbackTransform.localScale;
            }
            baseLocalScale = initialLocalScale;
            RefreshVisualStage();
        }

        public void ConfigureVisuals(GameObject fullObj, GameObject halfObj, GameObject emptyObj, Transform punchTarget)
        {
            fullVisual = fullObj;
            halfDepletedVisual = halfObj;
            depletedVisual = emptyObj;
            feedbackTransform = punchTarget != null ? punchTarget : transform;
            if (feedbackTransform.localScale.sqrMagnitude > 0.001f)
            {
                initialLocalScale = feedbackTransform.localScale;
            }
            baseLocalScale = initialLocalScale;
            RefreshVisualStage();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (currentIntegrity < maxIntegrity)
            {
                timeSinceLastHit += dt;
                if (timeSinceLastHit >= regenerationDelaySeconds)
                {
                    VeinDepletionStage prevStage = CurrentStage;
                    // Rezerv asla bir anda %100 olmaz; kademe kademe yavaşça dolar!
                    float regenMult = Progression.ResearchManager.Instance != null ? Progression.ResearchManager.Instance.VeinRegenSpeedMultiplier : 1f;
                    float stepGain = maxIntegrity * regenPercentPerSecond * regenMult * dt;
                    currentIntegrity = Mathf.Min(maxIntegrity, currentIntegrity + stepGain);

                    if (isLockedInRecovery && IntegrityRatio >= minMineableRecoveryRatio)
                    {
                        isLockedInRecovery = false;
                    }

                    if (CurrentStage != prevStage)
                    {
                        RefreshVisualStage();
                    }
                    else if (fullVisual == null && halfDepletedVisual == null && depletedVisual == null && feedbackTransform != null)
                    {
                        // Kademeli dolarken kristal yatağı pürüzsüz büyür
                        float smoothScale = Mathf.Lerp(0.35f, 1.0f, IntegrityRatio);
                        baseLocalScale = initialLocalScale * smoothScale;
                        if (punchTimer <= 0f) feedbackTransform.localScale = baseLocalScale;
                    }
                }
            }

            if (punchTimer > 0f && feedbackTransform != null)
            {
                punchTimer = Mathf.Max(0f, punchTimer - dt * 6f);
                float scaleFactor = 1f + (Mathf.Sin(punchTimer * Mathf.PI) * hitPunchScale);
                feedbackTransform.localScale = baseLocalScale * scaleFactor;
            }
        }

        /// <summary>
        /// Maden kazıldığında veya drone cevher çektiğinde çağrılır.
        /// Tükenme aşamasına göre verimlilik katsayısı döner (Tam: 1.0, Yarı: 0.85, Tükenmiş: 0).
        /// </summary>
        public float ConsumeAndGetYieldMultiplier(float amount)
        {
            if (IsDepleted) return 0f;

            VeinDepletionStage previousStage = CurrentStage;
            float yieldMult = previousStage == VeinDepletionStage.Full ? 1f : 0.85f;

            currentIntegrity = Mathf.Max(0f, currentIntegrity - Mathf.Max(0f, amount));
            timeSinceLastHit = 0f;
            if (currentIntegrity <= 0.001f)
            {
                currentIntegrity = 0f;
                isLockedInRecovery = true;
            }
            punchTimer = 1f;

            if (CurrentStage != previousStage)
            {
                RefreshVisualStage();
            }
            else if (fullVisual == null && halfDepletedVisual == null && depletedVisual == null && feedbackTransform != null)
            {
                float smoothScale = Mathf.Lerp(0.35f, 1.0f, IntegrityRatio);
                baseLocalScale = initialLocalScale * smoothScale;
            }

            return yieldMult;
        }

        private void RefreshVisualStage()
        {
            VeinDepletionStage stage = CurrentStage;

            if (fullVisual != null) fullVisual.SetActive(stage == VeinDepletionStage.Full);
            if (halfDepletedVisual != null) halfDepletedVisual.SetActive(stage == VeinDepletionStage.HalfDepleted);
            if (depletedVisual != null) depletedVisual.SetActive(stage == VeinDepletionStage.Depleted);

            // Eğer ayrı aşama modelleri henüz atanmadıysa 5x başlangıç ölçeğini koruyarak geri bildirim ver
            if (fullVisual == null && halfDepletedVisual == null && depletedVisual == null && feedbackTransform != null)
            {
                float s = stage == VeinDepletionStage.Full ? 1f : (stage == VeinDepletionStage.HalfDepleted ? 0.72f : 0.35f);
                baseLocalScale = initialLocalScale * s;
                feedbackTransform.localScale = baseLocalScale;
            }
        }
    }
}
