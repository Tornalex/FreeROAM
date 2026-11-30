using UnityEngine;

public partial class Spear : MonoBehaviour
{
    private float _lastCameraImpulseTime =
        float.NegativeInfinity;

    private float ThrowImpactImpulse =>
        spearConfig != null
            ? spearConfig.ThrowImpactImpulse
            : 0.12f;

    private float ReturnImpactImpulse =>
        spearConfig != null
            ? spearConfig.ReturnImpactImpulse
            : 0.07f;

    private float BossDeflectImpulse =>
        spearConfig != null
            ? spearConfig.BossDeflectImpulse
            : 0.16f;

    private float CameraImpulseMinInterval =>
        spearConfig != null
            ? spearConfig.CameraImpulseMinInterval
            : 0.15f;

    private void ResetCameraImpulseCooldown()
    {
        _lastCameraImpulseTime = float.NegativeInfinity;
    }

    /// <summary>
    /// Feedback for damage the spear actually delivered to an enemy. The
    /// throw and return use different strengths, but share the same limiter
    /// so multiple contacts cannot stack into a continuous shake.
    /// </summary>
    private void GenerateEnemyHitCameraImpulse(
        Vector2 hitPoint,
        Vector2 travelDirection)
    {
        if (currentState == SpearState.Returning)
        {
            GenerateCameraImpulse(
                hitPoint,
                travelDirection,
                ReturnImpactImpulse);

            return;
        }

        // A dropped or embedded spear touching an enemy is not a combat
        // impact and must not shake the camera.
        if (currentState != SpearState.Flying &&
            currentState != SpearState.BouncedOff)
        {
            return;
        }

        GenerateCameraImpulse(
            hitPoint,
            travelDirection,
            ThrowImpactImpulse);
    }

    private void GenerateBossDeflectCameraImpulse(
        Vector2 hitPoint,
        Vector2 incomingVelocity)
    {
        GenerateCameraImpulse(
            hitPoint,
            incomingVelocity,
            BossDeflectImpulse);
    }

    /// <summary>
    /// Routes one positional impact through the central manager. The shared
    /// ImpulseDefinition is not modified.
    /// </summary>
    private void GenerateCameraImpulse(
        Vector2 hitPoint,
        Vector2 direction,
        float strength)
    {
        if (strength <= 0f)
        {
            return;
        }

        float minInterval =
            CameraImpulseMinInterval;

        if (minInterval > 0f &&
            Time.unscaledTime - _lastCameraImpulseTime < minInterval)
        {
            return;
        }

        if (CameraShakeManager.Instance == null ||
            !CameraShakeManager.Instance.ShakeAtPosition(
                hitPoint,
                direction,
                strength))
        {
            return;
        }

        _lastCameraImpulseTime = Time.unscaledTime;
    }
}
