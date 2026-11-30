using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Adds a subtle, weight-driven vertical spring response to a stationary
/// platform. The platform's Rigidbody2D, colliders and renderers move together.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class SuspendedPlatformReaction : MonoBehaviour
{
    private struct SupportContact
    {
        public Collider2D PlayerCollider;
        public Collider2D PlatformCollider;

        public SupportContact(Collider2D playerCollider, Collider2D platformCollider)
        {
            PlayerCollider = playerCollider;
            PlatformCollider = platformCollider;
        }
    }

    [Header("Visual Response")]
    [SerializeField, Min(0f)]
    [Tooltip("Maximum downward displacement while the player is supported, in vertical screen pixels.")]
    private float sinkDepthScreenPixels = 3f;

    [SerializeField, Min(0f)]
    [Tooltip("Maximum spring travel beyond its current resting target, in vertical screen pixels.")]
    private float overshootScreenPixels = 1f;

    [SerializeField, Min(0.01f)]
    [Tooltip("Spring frequency. Higher values respond and settle faster.")]
    private float springFrequencyHz = 3f;

    [SerializeField, Min(0f)]
    [Tooltip("Spring damping ratio. 1 is critically damped; values below 1 allow restrained oscillation.")]
    private float dampingRatio = 0.5f;

    [Header("Player Contact")]
    [SerializeField]
    [Tooltip("Optional output Camera used to convert screen pixels to world units. Camera.main is used when empty.")]
    private Camera referenceCamera;

    [SerializeField, Min(0.000001f)]
    [Tooltip("World units per screen pixel used if the output camera is unavailable or its projection cannot be measured.")]
    private float fallbackWorldUnitsPerScreenPixel = 0.023f;

    [SerializeField, Min(0f)]
    [Tooltip("Contact points must be this close to the platform collider's upper edge, in world units.")]
    private float topContactTolerance = 0.1f;

    [SerializeField, Range(0f, 1f)]
    [Tooltip("Minimum upward component of a contact normal to count as standing on the platform.")]
    private float minimumTopNormalY = 0.65f;

    private readonly HashSet<SupportContact> _supportContacts = new HashSet<SupportContact>();
    private readonly List<SupportContact> _staleContacts = new List<SupportContact>();

    private Rigidbody2D _rb;
    private RigidbodyType2D _originalBodyType;
    private RigidbodyInterpolation2D _originalInterpolation;
    private Vector2 _originalLinearVelocity;
    private float _originalAngularVelocity;
    private Vector2 _restPosition;
    private float _verticalOffset;
    private float _verticalVelocity;
    private bool _hasRestPosition;
    private bool _hasConfiguredBody;
    private bool _warnedAboutCamera;

    private bool IsLoaded => _supportContacts.Count > 0;

    private void OnEnable()
    {
        _rb = GetComponent<Rigidbody2D>();

        if (_rb == null)
        {
            Debug.LogError("SuspendedPlatformReaction requires a Rigidbody2D.", this);
            enabled = false;
            return;
        }

        if (GetComponentsInChildren<Collider2D>(true).Length == 0)
        {
            Debug.LogError(
                "SuspendedPlatformReaction requires at least one Collider2D on this object or a child.",
                this);
            enabled = false;
            return;
        }

        if (!_hasRestPosition)
        {
            _restPosition = _rb.position;
            _hasRestPosition = true;
        }

        _originalBodyType = _rb.bodyType;
        _originalInterpolation = _rb.interpolation;
        _originalLinearVelocity = _rb.linearVelocity;
        _originalAngularVelocity = _rb.angularVelocity;
        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        _rb.linearVelocity = Vector2.zero;
        _rb.angularVelocity = 0f;
        _hasConfiguredBody = true;

        _verticalOffset = 0f;
        _verticalVelocity = 0f;
        _supportContacts.Clear();
        _staleContacts.Clear();
    }

    private void OnDisable()
    {
        _supportContacts.Clear();
        _staleContacts.Clear();

        if (!_hasConfiguredBody || _rb == null)
            return;

        _rb.position = _restPosition;
        _rb.bodyType = _originalBodyType;
        _rb.interpolation = _originalInterpolation;
        if (_originalBodyType != RigidbodyType2D.Static)
        {
            _rb.linearVelocity = _originalLinearVelocity;
            _rb.angularVelocity = _originalAngularVelocity;
        }
        _hasConfiguredBody = false;
    }

    private void FixedUpdate()
    {
        if (_rb == null || !_hasConfiguredBody)
            return;

        RemoveStaleContacts();

        float worldUnitsPerScreenPixel = GetWorldUnitsPerScreenPixel();
        float targetOffset = IsLoaded
            ? sinkDepthScreenPixels * worldUnitsPerScreenPixel
            : 0f;
        float maxOvershoot = overshootScreenPixels * worldUnitsPerScreenPixel;

        // Semi-implicit integration of a damped spring, evaluated on the same
        // fixed clock as Rigidbody2D and PlayerFeet's support-velocity sampling.
        float omega = 2f * Mathf.PI * Mathf.Max(0.01f, springFrequencyHz);
        float acceleration =
            -omega * omega * (_verticalOffset - targetOffset) -
            2f * dampingRatio * omega * _verticalVelocity;

        _verticalVelocity += acceleration * Time.fixedDeltaTime;
        float unconstrainedOffset =
            _verticalOffset + _verticalVelocity * Time.fixedDeltaTime;
        float maxDownwardOffset =
            sinkDepthScreenPixels * worldUnitsPerScreenPixel + maxOvershoot;
        float nextOffset = Mathf.Clamp(
            unconstrainedOffset,
            -maxOvershoot,
            maxDownwardOffset);

        // Keep the whole response inside the configured visual envelope. The
        // envelope includes the loaded displacement, so releasing the player
        // never clamps/snap-resets a platform that is still on its way down.
        if (!Mathf.Approximately(nextOffset, unconstrainedOffset))
            _verticalVelocity = 0f;

        _verticalOffset = nextOffset;

        if (Mathf.Abs(_verticalOffset - targetOffset) < worldUnitsPerScreenPixel * 0.005f &&
            Mathf.Abs(_verticalVelocity) < worldUnitsPerScreenPixel * 0.02f)
        {
            _verticalOffset = targetOffset;
            _verticalVelocity = 0f;
        }

        Vector2 targetPosition = _restPosition + Vector2.down * _verticalOffset;
        _rb.MovePosition(targetPosition);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        UpdateSupportContact(collision);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        UpdateSupportContact(collision);
    }

    private void OnCollisionExit2D(Collision2D collision)
    {
        if (collision == null)
            return;

        _supportContacts.Remove(
            new SupportContact(collision.collider, collision.otherCollider));
    }

    private void UpdateSupportContact(Collision2D collision)
    {
        if (collision == null || collision.collider == null || collision.otherCollider == null)
            return;

        Collider2D playerCollider = collision.collider;
        Collider2D platformCollider = collision.otherCollider;

        if (playerCollider.GetComponentInParent<Player>() == null ||
            !HasTopContact(collision, playerCollider, platformCollider))
        {
            _supportContacts.Remove(new SupportContact(playerCollider, platformCollider));
            return;
        }

        // The set stores collider pairs, so two player colliders and multiple
        // platform colliders cannot create multiple spring loads.
        _supportContacts.Add(new SupportContact(playerCollider, platformCollider));
    }

    private bool HasTopContact(
        Collision2D collision,
        Collider2D playerCollider,
        Collider2D platformCollider)
    {
        Vector2 towardPlayer =
            playerCollider.bounds.center - platformCollider.bounds.center;
        if (towardPlayer.sqrMagnitude < 0.000001f)
            return false;

        float topY = platformCollider.bounds.max.y;

        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint2D contact = collision.GetContact(i);
            Vector2 normalTowardPlayer = contact.normal;

            // ContactPoint2D normal orientation depends on which collider owns
            // the callback. Normalize it to always point from platform to player.
            if (Vector2.Dot(normalTowardPlayer, towardPlayer) < 0f)
                normalTowardPlayer = -normalTowardPlayer;

            if (normalTowardPlayer.y < minimumTopNormalY)
                continue;

            if (contact.point.y < topY - topContactTolerance)
                continue;

            return true;
        }

        return false;
    }

    private void RemoveStaleContacts()
    {
        _staleContacts.Clear();

        foreach (SupportContact contact in _supportContacts)
        {
            if (contact.PlayerCollider == null ||
                contact.PlatformCollider == null ||
                !contact.PlayerCollider.enabled ||
                !contact.PlatformCollider.enabled ||
                !contact.PlayerCollider.gameObject.activeInHierarchy ||
                !contact.PlatformCollider.gameObject.activeInHierarchy ||
                contact.PlayerCollider.GetComponentInParent<Player>() == null)
            {
                _staleContacts.Add(contact);
            }
        }

        for (int i = 0; i < _staleContacts.Count; i++)
            _supportContacts.Remove(_staleContacts[i]);
    }

    private float GetWorldUnitsPerScreenPixel()
    {
        Camera cameraForScale = referenceCamera != null ? referenceCamera : Camera.main;
        if (TryGetWorldUnitsPerScreenPixel(cameraForScale, out float worldUnitsPerPixel))
            return worldUnitsPerPixel;

        if (!_warnedAboutCamera)
        {
            _warnedAboutCamera = true;
            Debug.LogWarning(
                "SuspendedPlatformReaction could not measure the output camera projection. " +
                "Using Fallback World Units Per Screen Pixel.",
                this);
        }

        return IsFinite(fallbackWorldUnitsPerScreenPixel) &&
               fallbackWorldUnitsPerScreenPixel > 0f
            ? fallbackWorldUnitsPerScreenPixel
            : 0.023f;
    }

    private bool TryGetWorldUnitsPerScreenPixel(Camera cameraForScale, out float worldUnitsPerPixel)
    {
        worldUnitsPerPixel = 0f;

        if (cameraForScale == null ||
            !cameraForScale.isActiveAndEnabled ||
            cameraForScale.pixelHeight <= 0 ||
            _rb == null)
        {
            return false;
        }

        Vector3 platformPosition = new Vector3(
            _rb.position.x,
            _rb.position.y,
            transform.position.z);
        Vector3 screenPosition = cameraForScale.WorldToScreenPoint(platformPosition);

        // WorldToScreenPoint.z is the point's depth in camera space.
        if (!IsFinite(screenPosition.x) ||
            !IsFinite(screenPosition.y) ||
            !IsFinite(screenPosition.z) ||
            screenPosition.z <= cameraForScale.nearClipPlane)
        {
            return false;
        }

        // Probe along the same world-down direction used by MovePosition. A
        // depth-relative step keeps the perspective estimate numerically stable
        // without making it depend on a particular camera distance.
        float probeDistance = cameraForScale.orthographic
            ? 1f
            : Mathf.Clamp(screenPosition.z * 0.01f, 0.01f, 1f);
        Vector3 probeScreenPosition = cameraForScale.WorldToScreenPoint(
            platformPosition + Vector3.down * probeDistance);

        if (!IsFinite(probeScreenPosition.y) ||
            !IsFinite(probeScreenPosition.z) ||
            probeScreenPosition.z <= cameraForScale.nearClipPlane)
            return false;

        float pixelsPerWorldUnit =
            Mathf.Abs(probeScreenPosition.y - screenPosition.y) / probeDistance;

        if (!IsFinite(pixelsPerWorldUnit) || pixelsPerWorldUnit <= 0.000001f)
            return false;

        worldUnitsPerPixel = 1f / pixelsPerWorldUnit;
        return IsFinite(worldUnitsPerPixel) && worldUnitsPerPixel > 0f;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private void OnValidate()
    {
        sinkDepthScreenPixels = Mathf.Max(0f, sinkDepthScreenPixels);
        overshootScreenPixels = Mathf.Max(0f, overshootScreenPixels);
        springFrequencyHz = Mathf.Max(0.01f, springFrequencyHz);
        dampingRatio = Mathf.Max(0f, dampingRatio);
        if (!IsFinite(fallbackWorldUnitsPerScreenPixel) ||
            fallbackWorldUnitsPerScreenPixel <= 0f)
        {
            fallbackWorldUnitsPerScreenPixel = 0.023f;
        }
        topContactTolerance = Mathf.Max(0f, topContactTolerance);
    }

    private void OnDrawGizmosSelected()
    {
        Rigidbody2D body = _rb != null ? _rb : GetComponent<Rigidbody2D>();
        if (body == null)
            return;

        Gizmos.color = Color.cyan;
        Vector3 restPosition = _hasRestPosition
            ? new Vector3(_restPosition.x, _restPosition.y, transform.position.z)
            : transform.position;
        Gizmos.DrawLine(restPosition, restPosition + Vector3.down * 0.2f);
        Gizmos.DrawWireSphere(restPosition, 0.04f);
    }
}
