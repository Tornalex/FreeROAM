using UnityEngine;

/// <summary>
/// Shared authoring statistics for every enemy archetype. The values are read
/// by the runtime components; gameplay never writes them back, so all enemies
/// using the same asset keep independent runtime state.
/// </summary>
[CreateAssetMenu(menuName = "Spear Wander/Enemy/Data")]
public class EnemyData : ScriptableObject
{
    [Header("Health")]
    [SerializeField, Min(1)]
    [Tooltip("Health assigned to a new enemy instance.")]
    public int maxHealth = 3;

    [Header("Fatigue")]
    [SerializeField, Min(1)]
    [Tooltip("Fatigue assigned to a new enemy instance.")]
    public int maxFatigue = 20;

    [SerializeField, Min(1)]
    [Tooltip("Fatigue removed by one soporific spear hit.")]
    public int fatiguePerSoporificHit = 1;

    [SerializeField, Min(0f)]
    [Tooltip("Time without a soporific hit before fatigue starts regenerating, in seconds.")]
    public float fatigueRegenDelay = 2f;

    [SerializeField, Min(0f)]
    [Tooltip("Fatigue restored per second after the regeneration delay.")]
    public float fatigueRegenPerSecond = 1f;

    [Header("Movement")]
    [SerializeField, Min(0f)]
    [Tooltip("Ground movement speed. Used by archetypes that move at a single constant speed.")]
    public float speed = 2f;

    [Header("Damage Reaction")]
    [SerializeField]
    [Tooltip("Horizontal and vertical impulse applied when the enemy is damaged.")]
    public Vector2 knockbackForce = new Vector2(10f, 5f);

    [SerializeField, Min(0f)]
    [Tooltip("Time the knockback velocity is applied.")]
    public float knockbackDuration = 0.2f;

    private void OnValidate()
    {
        maxHealth = Mathf.Max(1, maxHealth);
        maxFatigue = Mathf.Max(1, maxFatigue);
        fatiguePerSoporificHit = Mathf.Max(1, fatiguePerSoporificHit);
        fatigueRegenDelay = Mathf.Max(0f, fatigueRegenDelay);
        fatigueRegenPerSecond = Mathf.Max(0f, fatigueRegenPerSecond);
        speed = Mathf.Max(0f, speed);
        knockbackDuration = Mathf.Max(0f, knockbackDuration);
    }
}
