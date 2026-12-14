using UnityEngine;
using System.Collections.Generic;

public partial class Spear : MonoBehaviour
{
    public enum HitClassificationType
    {
        None,
        Damage,
        ImpactReceiverConditional,
        Embed
    }

    public enum HitOutcome
    {
        None,
        Bounce,
        BounceIfAccepted,
        Embed
    }

    public readonly struct HitClassification
    {
        // Outcome for a direct route, or the accepted branch of a conditional receiver.
        public readonly HitClassificationType Type;
        public readonly HitOutcome Outcome;

        // Possible fallback only when a conditional receiver rejects the hit.
        public readonly HitOutcome RejectedReceiverOutcome;

        public HitClassification(
            HitClassificationType type,
            HitOutcome outcome,
            HitOutcome rejectedReceiverOutcome = HitOutcome.None)
        {
            Type = type;
            Outcome = outcome;
            RejectedReceiverOutcome = rejectedReceiverOutcome;
        }
    }

    private int _impactDamage;
    private int _recallDamage;

    // Spear travel direction captured immediately before the impact. The
    // Essence spray erupts opposite to this direction.
    private Vector2 _confirmedHitTravelDirection = Vector2.right;

    private List<IDamageable> _enemiesHitDuringReturn =
        new List<IDamageable>();

    private List<IDamageable> _enemiesHitDuringThrow =
        new List<IDamageable>();

    private readonly HashSet<ISpearFatigueReceiver> _fatigueReceiversHitDuringReturn =
        new HashSet<ISpearFatigueReceiver>();

    private readonly HashSet<ISpearFatigueReceiver> _fatigueReceiversHitDuringThrow =
        new HashSet<ISpearFatigueReceiver>();

    private readonly HashSet<ISpearImpactReceiver> _impactReceiversHitDuringThrow =
        new HashSet<ISpearImpactReceiver>();

    private void ClearHitLists()
    {
        _enemiesHitDuringThrow.Clear();
        _enemiesHitDuringReturn.Clear();
        _fatigueReceiversHitDuringThrow.Clear();
        _fatigueReceiversHitDuringReturn.Clear();
    }

    private void InitializeCombatState()
    {
        HasHitEnemy = false;
        ClearHitLists();

        _impactReceiversHitDuringThrow.Clear();
    }

    private bool TryRegisterImpactReceiver(
        ISpearImpactReceiver receiver)
    {
        return _impactReceiversHitDuringThrow.Add(receiver);
    }

    public void SetDamage(
        int impact,
        int recall)
    {
        _impactDamage = impact;
        _recallDamage = recall;
    }

    public int RecallDamage =>
        _recallDamage;

private void ProcessHit(
    Collider2D other,
    Vector2 hitPoint,
    Vector2 normal,
    bool hasValidSurfaceNormal = true,
    Vector2 travelDirection = default)
{
    if (other == null)
        return;

    if (currentState == SpearState.Embedded)
        return;

    // Query-based hit detection (tunneling sweep, tip raycast) does not
    // respect Physics2D.IgnoreCollision, so ignore pairs must be checked
    // here as well.
    if (IsCollisionIgnored(other))
        return;

    if (other.CompareTag(directionChangerTag))
        return;

    if (Mode == SpearMode.Soporific)
    {
        ISpearFatigueReceiver fatigueReceiver =
            other.GetComponentInParent<ISpearFatigueReceiver>();

        if (fatigueReceiver != null)
        {
            bool shouldBounce =
                ProcessSoporificFatigueHit(fatigueReceiver, hitPoint);

            if (shouldBounce &&
                (currentState == SpearState.Flying ||
                 currentState == SpearState.BouncedOff))
            {
                BounceOffEnemy();
            }

            return;
        }

        // A soporific impact must not fall through to health damage or generic
        // impact receivers. Unrelated solid surfaces can still embed the spear.
        if (other.GetComponentInParent<IDamageable>() != null ||
            ((currentState == SpearState.Flying ||
              currentState == SpearState.BouncedOff) &&
             other.GetComponentInParent<ISpearImpactReceiver>() != null))
        {
            return;
        }
    }

    IDamageable damageable = null;
    ISpearImpactReceiver impactReceiver = null;
    bool damageableAlreadyHit = false;
    bool receiverAlreadyRegistered = false;

    if (other.TryGetComponent(
        out damageable))
    {
        damageableAlreadyHit =
            currentState == SpearState.Returning
                ? _enemiesHitDuringReturn.Contains(damageable)
                : _enemiesHitDuringThrow.Contains(damageable);
    }
    else if (currentState == SpearState.Flying ||
             currentState == SpearState.BouncedOff)
    {
        impactReceiver =
            other.GetComponentInParent<ISpearImpactReceiver>();

        receiverAlreadyRegistered =
            impactReceiver != null &&
            _impactReceiversHitDuringThrow.Contains(impactReceiver);
    }

    HitClassification classification = ClassifyHitCore(
        other,
        currentState,
        damageable,
        impactReceiver,
        damageableAlreadyHit,
        receiverAlreadyRegistered);

    if (classification.Type == HitClassificationType.None)
        return;

    if (classification.Type == HitClassificationType.Damage)
    {
        _confirmedHitTravelDirection =
            ResolveTravelDirection(travelDirection, normal);

        if (!ProcessDamageableHit(damageable, hitPoint))
            return;

        // Keep the existing post-damage state check: damage callbacks may
        // change gameplay state before the spear decides whether to bounce.
        if (currentState == SpearState.Flying ||
            currentState == SpearState.BouncedOff)
        {
            BounceOffEnemy();
        }

        return;
    }

    if (classification.Type == HitClassificationType.ImpactReceiverConditional)
    {
        if (!TryRegisterImpactReceiver(impactReceiver))
            return;

        if (impactReceiver.TryReceiveSpearImpact(
            this,
            hitPoint,
            normal))
        {
            if (currentState == SpearState.Flying ||
                currentState == SpearState.BouncedOff)
            {
                BounceOffEnemy();
            }

            return;
        }

        // Reclassify the rejected receiver path against post-callback state.
        // This preserves the completed-counter/static-body fallback without
        // invoking receiver code during classification.
        classification = ClassifyHitCore(
            other,
            currentState,
            damageable,
            impactReceiver,
            damageableAlreadyHit,
            receiverAlreadyRegistered: true,
            receiverRejected: true);

        if (classification.Type != HitClassificationType.Embed)
            return;
    }

    IEmbeddable embeddable =
        other.GetComponentInParent<IEmbeddable>();

    Component embeddableComponent =
        embeddable as Component;

    StickToTarget(
        embeddableComponent != null
            ? embeddableComponent.transform
            : null,
        hitPoint,
        other,
        normal,
        hasValidSurfaceNormal
    );

    if (embeddableComponent != null)
        _currentEmbeddable = embeddable;

    CreateRope();

    if (embeddableComponent != null)
    {
        embeddable.OnSpearEmbedded(
            this,
            hitPoint,
            normal
        );
    }
}

    /// <summary>
    /// Classifies the interaction route for a collider without invoking any
    /// gameplay callbacks or changing spear or target state.
    /// </summary>
    public HitClassification ClassifyHit(
        Collider2D other,
        SpearState state,
        bool damageableAlreadyHit,
        bool receiverAlreadyRegistered)
    {
        if (other == null)
        {
            return new HitClassification(
                HitClassificationType.None,
                HitOutcome.None);
        }

        IDamageable damageable =
            other.GetComponent<IDamageable>();

        ISpearImpactReceiver impactReceiver = null;
        if (damageable == null &&
            (state == SpearState.Flying ||
             state == SpearState.BouncedOff))
        {
            impactReceiver =
                other.GetComponentInParent<ISpearImpactReceiver>();
        }

        return ClassifyHitCore(
            other,
            state,
            damageable,
            impactReceiver,
            damageableAlreadyHit,
            receiverAlreadyRegistered);
    }

    private HitClassification ClassifyHitCore(
        Collider2D other,
        SpearState state,
        IDamageable damageable,
        ISpearImpactReceiver impactReceiver,
        bool damageableAlreadyHit,
        bool receiverAlreadyRegistered,
        bool receiverRejected = false)
    {
        if (receiverRejected)
        {
            // The original receiver callback has already rejected this hit.
            // Only a completed counter on a currently static attached body
            // falls through to embedding.
            if (ClassifyRejectedReceiverOutcome(
                    other,
                    state,
                    impactReceiver) == HitOutcome.Embed)
            {
                return new HitClassification(
                    HitClassificationType.Embed,
                    HitOutcome.Embed);
            }

            return new HitClassification(
                HitClassificationType.None,
                HitOutcome.None);
        }

        if (state == SpearState.Embedded ||
            other.CompareTag(directionChangerTag))
        {
            return new HitClassification(
                HitClassificationType.None,
                HitOutcome.None);
        }

        if (damageable != null)
        {
            if (damageableAlreadyHit)
            {
                return new HitClassification(
                    HitClassificationType.None,
                    HitOutcome.None);
            }

            bool willBounce =
                state == SpearState.Flying ||
                state == SpearState.BouncedOff;

            return new HitClassification(
                HitClassificationType.Damage,
                willBounce ? HitOutcome.Bounce : HitOutcome.None);
        }

        if ((state == SpearState.Flying ||
             state == SpearState.BouncedOff) &&
            impactReceiver != null)
        {
            if (receiverAlreadyRegistered)
            {
                return new HitClassification(
                    HitClassificationType.None,
                    HitOutcome.None);
            }

            return new HitClassification(
                HitClassificationType.ImpactReceiverConditional,
                HitOutcome.BounceIfAccepted,
                ClassifyRejectedReceiverOutcome(other, state, impactReceiver));
        }

        if (CanEmbedInState(state))
        {
            return new HitClassification(
                HitClassificationType.Embed,
                HitOutcome.Embed);
        }

        return new HitClassification(
            HitClassificationType.None,
            HitOutcome.None);
    }

    private static bool CanEmbedInState(SpearState state)
    {
        return state == SpearState.Flying ||
               state == SpearState.BouncedOff ||
               state == SpearState.Dropped;
    }

    private static HitOutcome ClassifyRejectedReceiverOutcome(
        Collider2D other,
        SpearState state,
        ISpearImpactReceiver impactReceiver)
    {
        SpearImpactCounter completedCounter =
            impactReceiver as SpearImpactCounter;

        if (completedCounter != null &&
            completedCounter.IsComplete &&
            other.attachedRigidbody != null &&
            other.attachedRigidbody.bodyType == RigidbodyType2D.Static &&
            CanEmbedInState(state))
        {
            return HitOutcome.Embed;
        }

        return HitOutcome.None;
    }

    private bool ProcessDamageableHit(
        IDamageable damageable,
        Vector2 hitPoint)
    {
        if (Mode == SpearMode.Soporific)
        {
            return ProcessSoporificFatigueHit(
                damageable as ISpearFatigueReceiver,
                hitPoint);
        }

        if (currentState == SpearState.Returning)
        {
            if (_enemiesHitDuringReturn.Contains(damageable))
                return false;

            _enemiesHitDuringReturn.Add(damageable);

            bool recallDamageApplied = damageable.TakeDamageFromPlayer(
                _recallDamage,
                hitPoint,
                transform.position
            );

            if (recallDamageApplied)
            {
                HasHitEnemy = true;
                NotifyConfirmedSpearDamage(hitPoint);
            }

            return false;
        }

        if (_enemiesHitDuringThrow.Contains(damageable))
            return false;

        _enemiesHitDuringThrow.Add(damageable);

        bool impactDamageApplied = damageable.TakeDamageFromPlayer(
            _impactDamage,
            hitPoint,
            transform.position
        );

        if (impactDamageApplied)
        {
            HasHitEnemy = true;
            NotifyConfirmedSpearDamage(hitPoint);
        }

        return true;
    }

    /// <summary>
    /// Dispatches one configured soporific hit and deduplicates it separately
    /// from health damage. The receiver owns fatigue-per-hit tuning, so the
    /// spear reports one hit rather than passing the lethal damage values.
    /// </summary>
    private bool ProcessSoporificFatigueHit(
        ISpearFatigueReceiver receiver,
        Vector2 hitPoint)
    {
        if (receiver == null)
            return false;

        bool isReturning = currentState == SpearState.Returning;
        HashSet<ISpearFatigueReceiver> hitSet =
            isReturning
                ? _fatigueReceiversHitDuringReturn
                : _fatigueReceiversHitDuringThrow;

        if (!hitSet.Add(receiver))
            return false;

        receiver.ApplySpearFatigue(
            1,
            hitPoint,
            transform.position);

        // Returning hits never bounce; flight impacts still bounce even if a
        // sleeping receiver correctly rejects additional fatigue.
        return !isReturning;
    }

    /// <summary>
    /// Dispatches feedback for damage the target actually accepted. Hit stop
    /// and the Essence spray are independent: either system can be absent or
    /// fail without preventing the other from running.
    /// </summary>
    private void NotifyConfirmedSpearDamage(Vector2 hitPoint)
    {
        try
        {
            HitStopManager.Instance?.RequestHitStop();
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
        }

        try
        {
            EssenceExtractionVFXManager.Instance?.Play(
                hitPoint,
                _confirmedHitTravelDirection);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
        }

        try
        {
            GenerateEnemyHitCameraImpulse(
                hitPoint,
                _confirmedHitTravelDirection);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    /// <summary>
    /// Resolves the spear's pre-impact travel direction. The caller supplies
    /// the velocity/direction captured before the collision; the cached
    /// last-step velocity and the inverted surface normal are fallbacks for
    /// callbacks without an explicit direction.
    /// </summary>
    private Vector2 ResolveTravelDirection(
        Vector2 travelDirection,
        Vector2 surfaceNormal)
    {
        if (travelDirection.sqrMagnitude > 0.0001f)
            return travelDirection.normalized;

        if (_lastVelocity.sqrMagnitude > 0.0001f)
            return _lastVelocity.normalized;

        if (surfaceNormal.sqrMagnitude > 0.0001f)
            return -surfaceNormal.normalized;

        return (Vector2)transform.right;
    }

    private void BounceOffEnemy()
    {
        // bounceAngle represents the TOTAL width of the bounce cone.
        // Example:
        // 90 degrees = -45 to +45 degrees from straight up.

        float halfAngle =
            BounceAngle * 0.5f;

        float randomAngle =
            UnityEngine.Random.Range(
                -halfAngle,
                halfAngle
            );

        float angleFromUp =
            randomAngle * Mathf.Deg2Rad;

        Vector2 randomDirection =
            new Vector2(
                Mathf.Sin(angleFromUp),
                Mathf.Cos(angleFromUp)
            ).normalized;

        _rb.bodyType =
            RigidbodyType2D.Dynamic;

        _rb.linearVelocity =
            randomDirection *
            EnemyBounceSpeed;

        currentState =
            SpearState.BouncedOff;

        _collider.isTrigger =
            true;

        transform.right =
            randomDirection;
    }

    public void OnEnemyDeath()
    {
        ClearRopeAndIgnoredWall();

        NotifyEmbeddableRemoved();

        transform.SetParent(null);

        currentState =
            SpearState.Dropped;

        _rb.bodyType =
            RigidbodyType2D.Dynamic;

        _rb.gravityScale =
            DroppedGravityScale;

        _rb.linearVelocity =
            Vector2.zero;

        _rb.AddForce(
            new Vector2(
                UnityEngine.Random.Range(
                    -EnemyDeathHorizontalImpulse,
                    EnemyDeathHorizontalImpulse
                ),
                EnemyDeathUpwardImpulse
            ),
            ForceMode2D.Impulse
        );

        _collider.isTrigger =
            false;

        RestoreFloorEmbeddedPlayerCollisionOverride();
    }
}
