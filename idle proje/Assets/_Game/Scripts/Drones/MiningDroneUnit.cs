using AstroCore.Buildings;
using AstroCore.Planets;
using UnityEngine;

namespace AstroCore.Drones
{
    /// <summary>
    /// Astro_Drone_Mining_Robot Blender modeliyle birebir entegre Kazıcı Drone kontrolcüsü.
    /// Gerçekçi uçuş (ileri yatış, dönüş bank açısı, 4 vektör itici motor podu eğimi, 4 yüksek devirli türbin,
    /// iniş bacağı katlanması, itici parlaması) ve gerçekçi kazı animasyonu (omuz/dirsek hidrolik darbe,
    /// ekseninde hızla dönen konik matkap, açılıp kapanan kıskaç çeneleri, lazer ışını ve kıvılcım) içerir.
    /// </summary>
    public sealed class MiningDroneUnit : MonoBehaviour
    {
        private enum DroneState
        {
            IdleAtDepot = 0,
            FlyToMine = 1,
            HarvestAtMine = 2,
            ReturnToDepot = 3
        }

        [Header("Hareket ve Kazı Ayarları")]
        [SerializeField] private float cruiseSpeed = 24f;
        [SerializeField] private float cruiseAltitude = 14f;
        [SerializeField] private float harvestDurationSeconds = 4.2f;
        [SerializeField] private double harvestBatchSize = 8d;

        [Header("Blender Drone Eklem ve Görsel Referansları")]
        [SerializeField] private Transform visualModelRoot;
        [SerializeField] private Transform[] enginePods;
        [SerializeField] private Transform[] rotorTransforms;
        [SerializeField] private Transform[] thrusterGlows;
        [SerializeField] private Transform drillShoulderPivot;
        [SerializeField] private Transform drillElbowPivot;
        [SerializeField] private Transform drillSpinHeadPivot;
        [SerializeField] private Transform clawShoulderPivot;
        [SerializeField] private Transform clawElbowPivot;
        [SerializeField] private Transform clawJawUpperPivot;
        [SerializeField] private Transform clawJawLowerPivot;
        [SerializeField] private Transform legHipLeft;
        [SerializeField] private Transform legHipRight;
        [SerializeField] private GameObject miningBeamVisual;
        [SerializeField] private ParticleSystem drillSparksPs;
        [SerializeField] private GameObject cargoPodVisual;

        // Blender FBX yerel koordinat ekseninde konik matkabın tam dönme ekseni (0, -0.978, -0.208)
        private static readonly Vector3 DrillConeLocalAxis = new Vector3(0f, -0.978f, -0.208f).normalized;

        private DroneStorageDepot ownerDepot;
        private MiningStation targetMine;
        private DroneState state = DroneState.IdleAtDepot;
        private float stateTimer;
        private double carriedOre;
        private float bobPhase;
        private float animClock;
        private float sparkEmitAccum;
        private int slotIndex;

        private Vector3 smoothedVelocity;
        private float currentBankRoll;
        private float currentFlightPitch;
        private float currentPodTilt;
        private float currentLegTuck;
        private float currentMiningBlend;
        private Vector3 visualBaseLocalPos;
        private Quaternion visualBaseLocalRot = Quaternion.Euler(-90f, 0f, 0f);
        private Quaternion[] enginePodBaseRots;
        private Quaternion drillShoulderBaseRot = Quaternion.identity;
        private Quaternion drillElbowBaseRot = Quaternion.identity;
        private Quaternion clawShoulderBaseRot = Quaternion.identity;
        private Quaternion clawElbowBaseRot = Quaternion.identity;
        private Quaternion jawUpperBaseRot = Quaternion.identity;
        private Quaternion jawLowerBaseRot = Quaternion.identity;
        private Quaternion legLeftBaseRot = Quaternion.identity;
        private Quaternion legRightBaseRot = Quaternion.identity;
        private Vector3[] thrusterBaseScales;
        private bool basePosesCached;

        public void BindDepot(DroneStorageDepot depot, int droneSlot)
        {
            ownerDepot = depot;
            slotIndex = droneSlot;
            bobPhase = droneSlot * 1.15f;
            state = DroneState.IdleAtDepot;
            stateTimer = 0.4f + droneSlot * 0.25f;
            carriedOre = 0d;
            CacheBasePoses();
            SetBeamActive(false);
            SetCargoActive(false);
        }

        public void WireVisuals(Transform[] rotors, GameObject beamObj, GameObject cargoObj)
        {
            rotorTransforms = rotors;
            miningBeamVisual = beamObj;
            cargoPodVisual = cargoObj;
            SetBeamActive(false);
            SetCargoActive(false);
        }

        public void WireBlenderRig(
            Transform modelRoot,
            Transform[] pods,
            Transform[] rotors,
            Transform[] glows,
            Transform drillShoulder,
            Transform drillElbow,
            Transform drillSpinHead,
            Transform clawShoulder,
            Transform clawElbow,
            Transform jawUpper,
            Transform jawLower,
            Transform legL,
            Transform legR,
            GameObject beamObj,
            ParticleSystem sparksPs,
            GameObject cargoObj)
        {
            visualModelRoot = modelRoot;
            enginePods = pods;
            rotorTransforms = rotors;
            thrusterGlows = glows;
            drillShoulderPivot = drillShoulder;
            drillElbowPivot = drillElbow;
            drillSpinHeadPivot = drillSpinHead;
            clawShoulderPivot = clawShoulder;
            clawElbowPivot = clawElbow;
            clawJawUpperPivot = jawUpper;
            clawJawLowerPivot = jawLower;
            legHipLeft = legL;
            legHipRight = legR;
            miningBeamVisual = beamObj;
            drillSparksPs = sparksPs;
            cargoPodVisual = cargoObj;
            basePosesCached = false;
            CacheBasePoses();
            SetBeamActive(false);
            SetCargoActive(false);
        }

        private float EffectiveDroneSpeedMultiplier
        {
            get
            {
                float charMult = Characters.CharacterManager.Instance != null ? Characters.CharacterManager.Instance.DroneSpeedMultiplier : 1f;
                float resMult = Progression.ResearchManager.Instance != null ? Progression.ResearchManager.Instance.DroneSpeedMultiplier : 1f;
                return charMult * resMult;
            }
        }

        private float EffectiveCruiseSpeed => cruiseSpeed * EffectiveDroneSpeedMultiplier;
        private float EffectiveHarvestDuration => Mathf.Max(1.1f, harvestDurationSeconds / Mathf.Max(0.5f, EffectiveDroneSpeedMultiplier));
        private double EffectiveHarvestBatchSize => harvestBatchSize + (Progression.ResearchManager.Instance != null ? Progression.ResearchManager.Instance.BonusDroneHarvestBatch : 0d);

        private void Awake()
        {
            CacheBasePoses();
        }

        private void CacheBasePoses()
        {
            if (basePosesCached) return;
            if (visualModelRoot != null)
            {
                visualBaseLocalPos = visualModelRoot.localPosition;
                visualBaseLocalRot = visualModelRoot.localRotation;
            }
            if (enginePods != null && enginePods.Length > 0)
            {
                enginePodBaseRots = new Quaternion[enginePods.Length];
                for (int i = 0; i < enginePods.Length; i++)
                {
                    enginePodBaseRots[i] = enginePods[i] != null ? enginePods[i].localRotation : Quaternion.identity;
                }
            }
            if (thrusterGlows != null && thrusterGlows.Length > 0)
            {
                thrusterBaseScales = new Vector3[thrusterGlows.Length];
                for (int i = 0; i < thrusterGlows.Length; i++)
                {
                    thrusterBaseScales[i] = thrusterGlows[i] != null ? thrusterGlows[i].localScale : Vector3.one;
                }
            }
            if (drillShoulderPivot != null) drillShoulderBaseRot = drillShoulderPivot.localRotation;
            if (drillElbowPivot != null) drillElbowBaseRot = drillElbowPivot.localRotation;
            if (clawShoulderPivot != null) clawShoulderBaseRot = clawShoulderPivot.localRotation;
            if (clawElbowPivot != null) clawElbowBaseRot = clawElbowPivot.localRotation;
            if (clawJawUpperPivot != null) jawUpperBaseRot = clawJawUpperPivot.localRotation;
            if (clawJawLowerPivot != null) jawLowerBaseRot = clawJawLowerPivot.localRotation;
            if (legHipLeft != null) legLeftBaseRot = legHipLeft.localRotation;
            if (legHipRight != null) legRightBaseRot = legHipRight.localRotation;
            basePosesCached = true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || ownerDepot == null) return;

            CacheBasePoses();
            bobPhase += dt * 3.1f;
            animClock += dt;

            Vector3 prevPos = transform.position;
            bool isFlying = false;
            bool isMining = false;
            float turnBankTarget = 0f;

            switch (state)
            {
                case DroneState.IdleAtDepot:
                    HoverNear(ownerDepot.LandingHoverWorldPosition + GetSlotOffset(), dt, lookTarget: null);
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        if (ownerDepot.IsStorageFull)
                        {
                            stateTimer = 1.5f;
                            break;
                        }
                        targetMine = ownerDepot.SelectMineForDrone(this);
                        if (targetMine != null)
                        {
                            state = DroneState.FlyToMine;
                        }
                        else
                        {
                            stateTimer = 1.2f;
                        }
                    }
                    break;

                case DroneState.FlyToMine:
                    if (targetMine == null || !targetMine.IsUnlocked)
                    {
                        state = DroneState.IdleAtDepot;
                        stateTimer = 0.8f;
                        break;
                    }
                    isFlying = true;
                    Vector3 mineWorkPos = GetMineWorkHoverPosition(targetMine);
                    if (FlySphericalToward(mineWorkPos, dt, out turnBankTarget))
                    {
                        state = DroneState.HarvestAtMine;
                        stateTimer = EffectiveHarvestDuration;
                        SetBeamActive(true);
                    }
                    break;

                case DroneState.HarvestAtMine:
                    if (targetMine == null)
                    {
                        SetBeamActive(false);
                        state = DroneState.ReturnToDepot;
                        break;
                    }
                    isMining = true;
                    Vector3 crystalFocus = targetMine.transform.position + targetMine.transform.up * 2.4f;
                    HoverNear(GetMineWorkHoverPosition(targetMine), dt, lookTarget: crystalFocus);
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        SetBeamActive(false);
                        carriedOre = targetMine.HarvestForMiningDrone(EffectiveHarvestBatchSize);
                        SetCargoActive(carriedOre >= 1d);
                        state = DroneState.ReturnToDepot;
                    }
                    break;

                case DroneState.ReturnToDepot:
                    isFlying = true;
                    Vector3 dropPos = ownerDepot.LandingHoverWorldPosition;
                    if (FlySphericalToward(dropPos, dt, out turnBankTarget))
                    {
                        if (carriedOre >= 1d)
                        {
                            ownerDepot.DepositFromDrone(targetMine, carriedOre);
                            carriedOre = 0d;
                        }
                        SetCargoActive(false);
                        state = DroneState.IdleAtDepot;
                        stateTimer = 0.85f;
                    }
                    break;
            }

            Vector3 instantVel = (transform.position - prevPos) / Mathf.Max(dt, 0.0001f);
            smoothedVelocity = Vector3.Lerp(smoothedVelocity, instantVel, 1f - Mathf.Exp(-7f * dt));
            float speedNorm = Mathf.Clamp01(smoothedVelocity.magnitude / Mathf.Max(1f, EffectiveCruiseSpeed));

            UpdateRealisticFlightAndMiningRig(dt, isFlying, isMining, speedNorm, turnBankTarget);
        }

        private Vector3 GetMineWorkHoverPosition(MiningStation mine)
        {
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(mine.transform.position);
            // Maden kristalinin hemen üstünde ve hafif önünde konumlanarak matkap + kıskacı kristale yöneltir
            Vector3 sideOffset = Vector3.ProjectOnPlane(ownerDepot.transform.position - mine.transform.position, up);
            if (sideOffset.sqrMagnitude < 0.01f) sideOffset = mine.transform.forward;
            else sideOffset.Normalize();
            return mine.transform.position + up * 6.8f + sideOffset * 2.6f;
        }

        private bool FlySphericalToward(Vector3 worldTarget, float dt, out float bankTargetDeg)
        {
            bankTargetDeg = 0f;
            Vector3 toTarget = worldTarget - transform.position;
            float dist = toTarget.magnitude;
            if (dist <= 1.7f)
            {
                return true;
            }

            Vector3 dir = toTarget / dist;
            // Hedefe yaklaşırken gerçekçi yumuşak frenleme
            float approachFactor = Mathf.Clamp01(dist / 10f);
            float effSpeed = EffectiveCruiseSpeed;
            float stepSpeed = Mathf.Lerp(effSpeed * 0.35f, effSpeed, approachFactor);
            Vector3 nextPos = transform.position + dir * Mathf.Min(dist, stepSpeed * dt);

            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(nextPos);
            float currentRadius = Vector3.Distance(nextPos, SphericalPlanetMath.PlanetCenter);
            float desiredAlt = Mathf.Lerp(7.2f, cruiseAltitude, Mathf.Clamp01(dist / 18f));
            float minRadius = SphericalPlanetMath.PlanetRadius + desiredAlt;
            if (currentRadius < minRadius)
            {
                nextPos = SphericalPlanetMath.PlanetCenter + up * minRadius;
            }

            transform.position = nextPos;

            Vector3 planarFwd = Vector3.ProjectOnPlane(dir, up);
            if (planarFwd.sqrMagnitude > 0.001f)
            {
                planarFwd.Normalize();
                Vector3 curPlanarFwd = Vector3.ProjectOnPlane(transform.forward, up);
                if (curPlanarFwd.sqrMagnitude > 0.001f)
                {
                    float signedYawDelta = Vector3.SignedAngle(curPlanarFwd.normalized, planarFwd, up);
                    bankTargetDeg = Mathf.Clamp(-signedYawDelta * 0.65f, -24f, 24f);
                }

                Quaternion targetRot = Quaternion.LookRotation(planarFwd, up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-6.5f * dt));
            }
            return false;
        }

        private void HoverNear(Vector3 anchorPos, float dt, Vector3? lookTarget)
        {
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(anchorPos);
            Vector3 sway = transform.right * (Mathf.Cos(bobPhase * 0.62f) * 0.24f)
                         + up * (Mathf.Sin(bobPhase) * 0.38f);
            transform.position = Vector3.Lerp(transform.position, anchorPos + sway, 1f - Mathf.Exp(-5.5f * dt));

            if (lookTarget.HasValue)
            {
                Vector3 toFocus = Vector3.ProjectOnPlane(lookTarget.Value - transform.position, up);
                if (toFocus.sqrMagnitude > 0.01f)
                {
                    Quaternion aimRot = Quaternion.LookRotation(toFocus.normalized, up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, 1f - Mathf.Exp(-7f * dt));
                    return;
                }
            }

            Quaternion upright = Quaternion.FromToRotation(transform.up, up) * transform.rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, upright, 1f - Mathf.Exp(-5f * dt));
        }

        private void UpdateRealisticFlightAndMiningRig(float dt, bool isFlying, bool isMining, float speedNorm, float bankTargetDeg)
        {
            float exp5 = 1f - Mathf.Exp(-5.5f * dt);
            float exp8 = 1f - Mathf.Exp(-8.5f * dt);

            currentMiningBlend = Mathf.MoveTowards(currentMiningBlend, isMining ? 1f : 0f, dt * 3.2f);

            // 1. Gerçekçi Gövde Uçuş Yatışı (Pitch & Bank Roll) + Kazı Geri Tepme Titreşimi
            float targetPitch = isFlying ? Mathf.Lerp(4f, 18f, speedNorm) : (isMining ? 12f : Mathf.Sin(bobPhase * 0.7f) * 2.2f);
            float targetRoll = isFlying ? bankTargetDeg : Mathf.Cos(bobPhase * 0.85f) * 2.5f;
            currentFlightPitch = Mathf.Lerp(currentFlightPitch, targetPitch, exp5);
            currentBankRoll = Mathf.Lerp(currentBankRoll, targetRoll, exp5);

            if (visualModelRoot != null)
            {
                Vector3 recoilOffset = Vector3.zero;
                if (currentMiningBlend > 0.05f)
                {
                    float vib = Mathf.Sin(animClock * 42f) * 0.025f * currentMiningBlend;
                    float pump = Mathf.Sin(animClock * 8.5f) * 0.04f * currentMiningBlend;
                    recoilOffset = new Vector3(vib * 0.5f, vib, -pump);
                }
                visualModelRoot.localPosition = visualBaseLocalPos + recoilOffset;
                // visualBaseLocalRot (-90, 0, 0) üzerine gövdenin ileri yatışı ve dönüş yatışı uygulanır
                visualModelRoot.localRotation = Quaternion.Euler(currentFlightPitch, 0f, currentBankRoll) * visualBaseLocalRot;
            }

            // 2. 4 Hover Türbin Motoru: Yüksek Devirli Kanat Dönüşü + İleri Vektör İtici Eğimi + İtici Alev Nabzı
            float rotorRpmDegPerSec = isFlying ? Mathf.Lerp(1400f, 2200f, speedNorm) : (isMining ? 1350f : 1050f);
            if (rotorTransforms != null)
            {
                for (int i = 0; i < rotorTransforms.Length; i++)
                {
                    if (rotorTransforms[i] == null) continue;
                    // Blender yerel +Z ekseni motor dikey eksenidir; çapraz motorlar zıt yönde döner!
                    float spinSign = (i == 0 || i == 3) ? 1f : -1f;
                    rotorTransforms[i].Rotate(Vector3.forward, spinSign * rotorRpmDegPerSec * dt, Space.Self);
                }
            }

            float targetPodTilt = isFlying ? Mathf.Lerp(6f, 24f, speedNorm) : (isMining ? -6f : 0f);
            currentPodTilt = Mathf.Lerp(currentPodTilt, targetPodTilt, exp5);
            if (enginePods != null && enginePodBaseRots != null)
            {
                for (int i = 0; i < enginePods.Length; i++)
                {
                    if (enginePods[i] == null) continue;
                    enginePods[i].localRotation = enginePodBaseRots[i] * Quaternion.Euler(currentPodTilt, 0f, 0f);
                }
            }

            if (thrusterGlows != null && thrusterBaseScales != null)
            {
                float thrustBoost = isFlying ? Mathf.Lerp(1.05f, 1.48f, speedNorm) : (isMining ? 1.18f : 0.92f);
                for (int i = 0; i < thrusterGlows.Length; i++)
                {
                    if (thrusterGlows[i] == null) continue;
                    float flicker = 1f + Mathf.Sin(animClock * 26f + i * 1.7f) * 0.12f;
                    Vector3 bs = thrusterBaseScales[i];
                    thrusterGlows[i].localScale = new Vector3(bs.x * (0.94f + flicker * 0.08f), bs.y * (0.94f + flicker * 0.08f), bs.z * thrustBoost * flicker);
                }
            }

            // 3. İniş Bacakları: Uçuşta aerodinamik olarak hafif geriye katlanır, iniş/kazıda yere doğru açılır
            float targetLegTuck = isFlying ? Mathf.Lerp(10f, 28f, speedNorm) : 0f;
            currentLegTuck = Mathf.Lerp(currentLegTuck, targetLegTuck, exp5);
            if (legHipLeft != null) legHipLeft.localRotation = legLeftBaseRot * Quaternion.Euler(-currentLegTuck, 0f, 0f);
            if (legHipRight != null) legHipRight.localRotation = legRightBaseRot * Quaternion.Euler(-currentLegTuck, 0f, 0f);

            // 4. Sağ Matkap Kolu & Hızla Dönen Konik Matkap + Kıvılcım (Gerçekçi Kazı Animasyonu!)
            float cruiseFold = isFlying ? -18f : -4f;
            float drillShPitch = Mathf.Lerp(cruiseFold, 24f + Mathf.Sin(animClock * 8.5f) * 5.5f, currentMiningBlend);
            float drillElPitch = Mathf.Lerp(-12f, 16f + Mathf.Cos(animClock * 8.5f) * 9.0f, currentMiningBlend);
            if (drillShoulderPivot != null)
            {
                drillShoulderPivot.localRotation = Quaternion.Slerp(
                    drillShoulderPivot.localRotation,
                    drillShoulderBaseRot * Quaternion.Euler(drillShPitch, 0f, 0f),
                    exp8);
            }
            if (drillElbowPivot != null)
            {
                drillElbowPivot.localRotation = Quaternion.Slerp(
                    drillElbowPivot.localRotation,
                    drillElbowBaseRot * Quaternion.Euler(drillElPitch, 0f, 0f),
                    exp8);
            }
            if (drillSpinHeadPivot != null)
            {
                float drillSpinSpeed = Mathf.Lerp(70f, 1750f, currentMiningBlend);
                drillSpinHeadPivot.Rotate(DrillConeLocalAxis, drillSpinSpeed * dt, Space.Self);
            }

            // Kazı sırasında matkap ucundan canlı kıvılcım partikülleri saç!
            if (isMining && drillSparksPs != null)
            {
                sparkEmitAccum += dt * 26f;
                while (sparkEmitAccum >= 1f)
                {
                    sparkEmitAccum -= 1f;
                    drillSparksPs.Emit(1);
                }
            }

            // 5. Sol Kıskaç Kolu & Açılıp Kapanan Kıskaç Çeneleri (Cevher Kavrama Animasyonu!)
            float clawWave = Mathf.Sin(animClock * 4.2f);
            float clawShPitch = Mathf.Lerp(cruiseFold, 20f + clawWave * 7f, currentMiningBlend);
            float clawElPitch = Mathf.Lerp(-10f, 14f - clawWave * 8f, currentMiningBlend);
            float jawOpenDeg = currentMiningBlend > 0.05f
                ? Mathf.Lerp(4f, 26f, Mathf.Sin(animClock * 5.4f) * 0.5f + 0.5f) * currentMiningBlend
                : (carriedOre >= 1d ? -4f : 5f);

            if (clawShoulderPivot != null)
            {
                clawShoulderPivot.localRotation = Quaternion.Slerp(
                    clawShoulderPivot.localRotation,
                    clawShoulderBaseRot * Quaternion.Euler(clawShPitch, 0f, 0f),
                    exp8);
            }
            if (clawElbowPivot != null)
            {
                clawElbowPivot.localRotation = Quaternion.Slerp(
                    clawElbowPivot.localRotation,
                    clawElbowBaseRot * Quaternion.Euler(clawElPitch, 0f, 0f),
                    exp8);
            }
            if (clawJawUpperPivot != null)
            {
                clawJawUpperPivot.localRotation = Quaternion.Slerp(
                    clawJawUpperPivot.localRotation,
                    jawUpperBaseRot * Quaternion.Euler(-jawOpenDeg, 0f, 0f),
                    exp8);
            }
            if (clawJawLowerPivot != null)
            {
                clawJawLowerPivot.localRotation = Quaternion.Slerp(
                    clawJawLowerPivot.localRotation,
                    jawLowerBaseRot * Quaternion.Euler(jawOpenDeg, 0f, 0f),
                    exp8);
            }
        }

        private Vector3 GetSlotOffset()
        {
            float ang = slotIndex * 60f * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(ang) * 3.0f, (slotIndex % 2) * 1.2f, Mathf.Sin(ang) * 3.0f);
        }

        private void SetBeamActive(bool active)
        {
            if (miningBeamVisual != null && miningBeamVisual.activeSelf != active)
            {
                miningBeamVisual.SetActive(active);
            }
        }

        private void SetCargoActive(bool active)
        {
            if (cargoPodVisual != null && cargoPodVisual.activeSelf != active)
            {
                cargoPodVisual.SetActive(active);
            }
        }
    }
}
