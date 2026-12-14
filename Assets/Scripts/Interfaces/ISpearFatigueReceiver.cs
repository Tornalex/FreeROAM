using UnityEngine;

/// <summary>
/// Receives fatigue from the soporific spear mode independently of health damage.
/// </summary>
public interface ISpearFatigueReceiver
{
    /// <summary>
    /// Applies the requested number of soporific hits using the receiver's
    /// authored fatigue-per-hit value, without applying health damage.
    /// Returns true only when fatigue was accepted and applied.
    /// </summary>
    bool ApplySpearFatigue(
        int hitCount,
        Vector2 hitPoint,
        Vector2 damageSourcePosition);
}
