using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Central entry point for all gameplay camera impulse requests.
/// </summary>
public sealed class CameraShakeManager : MonoBehaviour
{
    private const string ManagerObjectName = "Camera Shake Manager";

    public static CameraShakeManager Instance { get; private set; }

    [System.Serializable]
    public struct ShakePreset
    {
        public CameraShakeType type;
        [Range(0f, 5f)] public float amplitude;
        [Range(0f, 5f)] public float frequency;
        [Range(0f, 1f)] public float duration;
    }

    [Header("Riferimenti")]
    [SerializeField] private CinemachineImpulseSource impulseSource;

    [Header("Catalogo Shake Preset")]
    [SerializeField] private List<ShakePreset> shakePresets = new List<ShakePreset>();

    private readonly Dictionary<CameraShakeType, ShakePreset> _presetDict =
        new Dictionary<CameraShakeType, ShakePreset>();
    private readonly HashSet<CameraShakeType> _missingPresetWarnings =
        new HashSet<CameraShakeType>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    // Master is the normal entry scene and holds the Inspector-configured
    // manager. This fallback also supports starting another scene directly.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (Instance != null)
            return;

        CameraShakeManager manager =
            FindAnyObjectByType<CameraShakeManager>();

        if (manager == null)
        {
            GameObject managerObject = new GameObject(ManagerObjectName);
            manager = managerObject.AddComponent<CameraShakeManager>();
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        BuildPresetDictionary();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// Emits the source's authored default impulse without changing its
    /// definition. Used by events that historically called GenerateImpulse().
    /// </summary>
    public void Shake()
    {
        CinemachineImpulseSource source = GetImpulseSource();
        if (source != null)
            source.GenerateImpulse();
    }

    /// <summary>
    /// Emits a configured preset. The multiplier scales this request only.
    /// </summary>
    public void Shake(CameraShakeType type, float intensityMultiplier = 1f)
    {
        if (intensityMultiplier <= 0f)
            return;

        CinemachineImpulseSource source = GetImpulseSource();
        if (source == null)
            return;

        if (!_presetDict.TryGetValue(type, out ShakePreset preset))
        {
            if (_missingPresetWarnings.Add(type))
            {
                Debug.LogWarning(
                    $"[CameraShakeManager] Il preset '{type}' non è assegnato nell'Inspector. " +
                    "Verrà usato l'impulso predefinito della sorgente.",
                    this);
            }

            source.GenerateImpulseWithForce(intensityMultiplier);
            return;
        }

        CinemachineImpulseDefinition definition =
            CloneDefinition(source.ImpulseDefinition);

        if (definition == null)
        {
            source.GenerateImpulseWithForce(intensityMultiplier);
            return;
        }

        // Impulse signal sources retain their definition. Give every event its
        // own immutable copy so it cannot affect the shared source or old events.
        definition.AmplitudeGain = preset.amplitude;
        definition.FrequencyGain = preset.frequency;
        definition.ImpulseDuration = preset.duration;

        // The Player's configured impulse is Uniform, where Cinemachine uses
        // impact velocity for amplitude. Legacy definitions use AmplitudeGain.
        float velocityMultiplier = intensityMultiplier;
        if (definition.ImpulseType != CinemachineImpulseDefinition.ImpulseTypes.Legacy)
            velocityMultiplier *= preset.amplitude;

        Vector3 velocity = source.DefaultVelocity * velocityMultiplier;
        definition.CreateEvent(source.transform.position, velocity);
    }

    /// <summary>
    /// Compatibility overload for callers that provide the original
    /// amplitude/frequency/duration triplet.
    /// </summary>
    public void Shake(
        float amplitude,
        float frequency,
        float duration)
    {
        Shake(amplitude, frequency, duration, 1f);
    }

    /// <summary>
    /// Emits a custom impulse definition with a per-request intensity scale.
    /// </summary>
    public void Shake(
        float amplitude,
        float frequency,
        float duration,
        float intensityMultiplier)
    {
        if (intensityMultiplier <= 0f)
            return;

        CinemachineImpulseSource source = GetImpulseSource();
        if (source == null)
            return;

        CinemachineImpulseDefinition definition =
            CloneDefinition(source.ImpulseDefinition);

        if (definition == null)
        {
            source.GenerateImpulseWithForce(intensityMultiplier);
            return;
        }

        definition.AmplitudeGain = amplitude;
        definition.FrequencyGain = frequency;
        definition.ImpulseDuration = duration;

        float velocityMultiplier = intensityMultiplier;
        if (definition.ImpulseType != CinemachineImpulseDefinition.ImpulseTypes.Legacy)
            velocityMultiplier *= amplitude;

        definition.CreateEvent(
            source.transform.position,
            source.DefaultVelocity * velocityMultiplier);
    }

    /// <summary>
    /// Emits a position-based directional impulse. Direction is normalized,
    /// with the same downward fallback historically used by spear impacts.
    /// </summary>
    /// <returns>True when an impulse was emitted.</returns>
    public bool ShakeAtPosition(
        Vector2 worldPosition,
        Vector2 direction,
        float intensity)
    {
        if (intensity <= 0f)
            return false;

        CinemachineImpulseSource source = GetImpulseSource();
        if (source == null)
            return false;

        Vector2 impulseDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : Vector2.down;

        source.GenerateImpulseAtPositionWithVelocity(
            worldPosition,
            new Vector3(impulseDirection.x, impulseDirection.y, 0f) * intensity);

        return true;
    }

    private CinemachineImpulseSource GetImpulseSource()
    {
        if (impulseSource == null)
        {
            Player player = FindAnyObjectByType<Player>();
            if (player != null)
                impulseSource = player.GetComponent<CinemachineImpulseSource>();
        }

        if (impulseSource == null)
            impulseSource = FindAnyObjectByType<CinemachineImpulseSource>();

        if (impulseSource == null)
            Debug.LogWarning("[CameraShakeManager] CinemachineImpulseSource non trovato!", this);

        return impulseSource;
    }

    private void BuildPresetDictionary()
    {
        _presetDict.Clear();
        if (shakePresets == null)
            return;

        foreach (ShakePreset preset in shakePresets)
        {
            if (_presetDict.ContainsKey(preset.type))
            {
                Debug.LogWarning(
                    $"[CameraShakeManager] Il preset '{preset.type}' è duplicato; " +
                    "verrà usata la prima configurazione.",
                    this);
                continue;
            }

            _presetDict.Add(preset.type, preset);
        }
    }

    private static CinemachineImpulseDefinition CloneDefinition(
        CinemachineImpulseDefinition source)
    {
        if (source == null)
            return null;

        AnimationCurve customShape = source.CustomImpulseShape != null
            ? new AnimationCurve(source.CustomImpulseShape.keys)
            {
                preWrapMode = source.CustomImpulseShape.preWrapMode,
                postWrapMode = source.CustomImpulseShape.postWrapMode
            }
            : null;

        return new CinemachineImpulseDefinition
        {
            ImpulseChannel = source.ImpulseChannel,
            ImpulseShape = source.ImpulseShape,
            CustomImpulseShape = customShape,
            ImpulseDuration = source.ImpulseDuration,
            ImpulseType = source.ImpulseType,
            DissipationRate = source.DissipationRate,
            RawSignal = source.RawSignal,
            AmplitudeGain = source.AmplitudeGain,
            FrequencyGain = source.FrequencyGain,
            RepeatMode = source.RepeatMode,
            Randomize = source.Randomize,
            TimeEnvelope = source.TimeEnvelope,
            ImpactRadius = source.ImpactRadius,
            DirectionMode = source.DirectionMode,
            DissipationMode = source.DissipationMode,
            DissipationDistance = source.DissipationDistance,
            PropagationSpeed = source.PropagationSpeed
        };
    }
}
