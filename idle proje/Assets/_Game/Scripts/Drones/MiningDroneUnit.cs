using AstroCore.Buildings;
using AstroCore.Planets;
using UnityEngine;

namespace AstroCore.Drones
{
    /// <summary>
    /// Geç aşamada parayla satın alınan basit, modüler Kazıcı Drone.
    /// Açık madenlere küresel yay çizerek uçar, lazerle cevher kazıp DroneStorageDepot deposuna bırakır.
    /// (İleride kullanıcı özel 3D model attığında altındaki "DroneVisualModel" kolayca değiştirilebilir.)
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

        [Header("Basit Hareket ve Kazı Ayarları")]
        [SerializeField] private float cruiseSpeed = 24f;
        [SerializeField] private float cruiseAltitude = 14f;
        [SerializeField] private float harvestDurationSeconds = 3.8f;
        [SerializeField] private double harvestBatchSize = 8d;

        [Header("Görsel Referanslar (Özel Model Değişimine Hazır)")]
        [SerializeField] private Transform[] rotorTransforms;
        [SerializeField] private GameObject miningBeamVisual;
        [SerializeField] private GameObject cargoPodVisual;

        private DroneStorageDepot ownerDepot;
        private MiningStation targetMine;
        private DroneState state = DroneState.IdleAtDepot;
        private float stateTimer;
        private double carriedOre;
        private float bobPhase;
        private int slotIndex;

        public void BindDepot(DroneStorageDepot depot, int droneSlot)
        {
            ownerDepot = depot;
            slotIndex = droneSlot;
            bobPhase = droneSlot * 1.15f;
            state = DroneState.IdleAtDepot;
            stateTimer = 0.4f + droneSlot * 0.25f;
            carriedOre = 0d;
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

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || ownerDepot == null) return;

            bobPhase += dt * 3.2f;
            AnimateRotors(dt);

            switch (state)
            {
                case DroneState.IdleAtDepot:
                    HoverNear(ownerDepot.LandingHoverWorldPosition + GetSlotOffset(), dt);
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
                    Vector3 mineHover = targetMine.HoverPosition + targetMine.transform.up * 2.5f;
                    if (FlySphericalToward(mineHover, dt))
                    {
                        state = DroneState.HarvestAtMine;
                        stateTimer = harvestDurationSeconds;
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
                    HoverNear(targetMine.HoverPosition + targetMine.transform.up * 2.5f, dt);
                    stateTimer -= dt;
                    if (stateTimer <= 0f)
                    {
                        SetBeamActive(false);
                        carriedOre = targetMine.HarvestForMiningDrone(harvestBatchSize);
                        SetCargoActive(carriedOre >= 1d);
                        state = DroneState.ReturnToDepot;
                    }
                    break;

                case DroneState.ReturnToDepot:
                    Vector3 dropPos = ownerDepot.LandingHoverWorldPosition;
                    if (FlySphericalToward(dropPos, dt))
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
        }

        private bool FlySphericalToward(Vector3 worldTarget, float dt)
        {
            Vector3 toTarget = worldTarget - transform.position;
            float dist = toTarget.magnitude;
            if (dist <= 1.6f)
            {
                return true;
            }

            Vector3 dir = toTarget / dist;
            Vector3 nextPos = transform.position + dir * Mathf.Min(dist, cruiseSpeed * dt);

            // Küresel gezegen yüzeyine çarpmadan güvenli uçuş yüksekliğinde tut
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(nextPos);
            float currentRadius = Vector3.Distance(nextPos, SphericalPlanetMath.PlanetCenter);
            float minRadius = SphericalPlanetMath.PlanetRadius + Mathf.Min(cruiseAltitude, Mathf.Max(6f, dist * 0.45f));
            if (currentRadius < minRadius)
            {
                nextPos = SphericalPlanetMath.PlanetCenter + up * minRadius;
            }

            transform.position = nextPos;

            Vector3 planarFwd = Vector3.ProjectOnPlane(dir, up);
            if (planarFwd.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(planarFwd.normalized, up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-7f * dt));
            }
            return false;
        }

        private void HoverNear(Vector3 anchorPos, float dt)
        {
            Vector3 up = SphericalPlanetMath.GetSurfaceNormal(anchorPos);
            Vector3 bobbed = anchorPos + up * (Mathf.Sin(bobPhase) * 0.45f);
            transform.position = Vector3.Lerp(transform.position, bobbed, 1f - Mathf.Exp(-6f * dt));
            Quaternion upright = Quaternion.FromToRotation(transform.up, up) * transform.rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, upright, 1f - Mathf.Exp(-5f * dt));
        }

        private Vector3 GetSlotOffset()
        {
            float ang = slotIndex * 60f * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(ang) * 2.4f, (slotIndex % 2) * 1.1f, Mathf.Sin(ang) * 2.4f);
        }

        private void AnimateRotors(float dt)
        {
            if (rotorTransforms == null) return;
            for (int i = 0; i < rotorTransforms.Length; i++)
            {
                if (rotorTransforms[i] != null)
                {
                    rotorTransforms[i].Rotate(Vector3.up, (i % 2 == 0 ? 1150f : -1150f) * dt, Space.Self);
                }
            }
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
