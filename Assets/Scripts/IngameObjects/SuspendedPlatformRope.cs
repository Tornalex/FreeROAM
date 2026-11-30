using UnityEngine;

/// <summary>
/// Stretches and aligns a decorative rope between a fixed upper anchor and a
/// platform attachment point. The rope sprite's long axis must be local X.
/// </summary>
[DisallowMultipleComponent]
public sealed class SuspendedPlatformRope : MonoBehaviour
{
    [SerializeField] private SpriteRenderer ropeRenderer;
    [SerializeField] private Transform upperAnchor;
    [SerializeField] private Transform lowerAttachment;

    [SerializeField]
    [Tooltip("Offset from the upper anchor, in that Transform's local space.")]
    private Vector2 upperAnchorOffset;

    [SerializeField]
    [Tooltip("Offset from the lower attachment, in that Transform's local space.")]
    private Vector2 lowerAttachmentOffset;

    private Transform _ropeTransform;
    private Vector3 _fixedUpperPosition;

    private void Reset()
    {
        ropeRenderer = GetComponent<SpriteRenderer>();
    }

    private void Awake()
    {
        if (ropeRenderer == null)
            ropeRenderer = GetComponent<SpriteRenderer>();

        if (ropeRenderer == null || ropeRenderer.sprite == null)
        {
            Debug.LogError(
                "SuspendedPlatformRope requires a SpriteRenderer with a sprite.",
                this);
            enabled = false;
            return;
        }

        if (upperAnchor == null || lowerAttachment == null)
        {
            Debug.LogError(
                "SuspendedPlatformRope requires both Upper Anchor and Lower Attachment Transforms.",
                this);
            enabled = false;
            return;
        }

        _ropeTransform = ropeRenderer.transform;
        _fixedUpperPosition = upperAnchor.TransformPoint(upperAnchorOffset);
    }

    private void LateUpdate()
    {
        if (_ropeTransform == null || lowerAttachment == null || ropeRenderer == null)
            return;

        Vector3 lowerPosition = lowerAttachment.TransformPoint(lowerAttachmentOffset);
        Vector3 direction = lowerPosition - _fixedUpperPosition;
        float length = direction.magnitude;
        if (length <= 0.0001f)
            return;

        _ropeTransform.position = (_fixedUpperPosition + lowerPosition) * 0.5f;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        _ropeTransform.rotation = Quaternion.Euler(0f, 0f, angle);

        float spriteLength = ropeRenderer.drawMode == SpriteDrawMode.Simple
            ? ropeRenderer.sprite.bounds.size.x
            : ropeRenderer.size.x;

        if (spriteLength <= 0.0001f)
            return;

        Transform parent = _ropeTransform.parent;
        Vector3 localXAxis = _ropeTransform.localRotation * Vector3.right;
        float parentScaleAlongAxis = parent != null
            ? parent.TransformVector(localXAxis).magnitude
            : 1f;

        if (parentScaleAlongAxis <= 0.0001f)
            return;

        Vector3 localScale = _ropeTransform.localScale;
        localScale.x = length / (spriteLength * parentScaleAlongAxis);
        _ropeTransform.localScale = localScale;
    }

    private void OnValidate()
    {
        if (ropeRenderer == null)
            ropeRenderer = GetComponent<SpriteRenderer>();
    }

    private void OnDrawGizmosSelected()
    {
        if (upperAnchor != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(upperAnchor.TransformPoint(upperAnchorOffset), 0.04f);
        }

        if (lowerAttachment != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(lowerAttachment.TransformPoint(lowerAttachmentOffset), 0.04f);
        }
    }
}
