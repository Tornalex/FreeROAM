using UnityEngine;
using UnityEngine.UI;
using TMPro;
using SpearWander.Boss;

/// <summary>
/// Boss HUD with two bars (health and fatigue). It lives in the UI scene and
/// finds the active boss at runtime through Boss.Current, so the boss and the
/// HUD can be in different scenes, loaded in any order.
/// The bars always show the exact boss values: no smoothing, no numbers.
/// </summary>
public class BossHUD : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private CanvasGroup root;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private Slider healthSlider;
    [SerializeField] private Slider fatigueSlider;

    [Header("Behaviour")]
    [SerializeField]
    [Tooltip("Bars stay hidden until the boss is hit for the first time (or Show() is called).")]
    private bool showOnFirstHit = true;

    [SerializeField, Min(0.01f)]
    private float fadeDuration = 0.4f;

    [SerializeField, Min(0f)]
    [Tooltip("Seconds between the boss defeat and the HUD fade out.")]
    private float hideDelayAfterDefeat = 2f;

    public static BossHUD Instance { get; private set; }

    private Boss boss;   // resolved at runtime, never assigned in the Inspector
    private float _alphaTarget;

    private void Awake()
    {
        Instance = this;
        _alphaTarget = 0f;
        SetAlphaImmediate(0f);
    }

    private void Start()
    {
        Boss.CurrentChanged += OnCurrentBossChanged;

        // The boss may already be in the scene before this HUD starts.
        if (Boss.Current != null)
            Bind(Boss.Current);
    }

    private void OnDestroy()
    {
        Boss.CurrentChanged -= OnCurrentBossChanged;
        Unsubscribe();
        CancelInvoke();

        if (Instance == this)
            Instance = null;
    }

    private void OnCurrentBossChanged(Boss newBoss)
    {
        if (newBoss != null)
        {
            Bind(newBoss);
        }
        else
        {
            // The bars keep their last (exact) values until they fade out.
            Unsubscribe();
            boss = null;
            CancelInvoke(nameof(Hide));
            Invoke(nameof(Hide), hideDelayAfterDefeat);
        }
    }

    public void Bind(Boss newBoss)
    {
        Unsubscribe();
        CancelInvoke(nameof(Hide));

        boss = newBoss;
        if (boss == null) return;

        boss.HealthChanged += OnHealthChanged;
        boss.FatigueChanged += OnFatigueChanged;
        boss.Defeated += OnDefeated;

        if (nameText != null)
            nameText.text = boss.DisplayName;

        SetBar(healthSlider, boss.CurrentHealth, boss.MaxHealth);
        SetBar(fatigueSlider, boss.CurrentFatigue, boss.MaxFatigue);

        float alpha = showOnFirstHit ? 0f : 1f;
        _alphaTarget = alpha;
        SetAlphaImmediate(alpha);
    }

    /// <summary>Shows the bars, e.g. from an arena trigger before the first hit.</summary>
    public void Show() => _alphaTarget = 1f;

    public void Hide() => _alphaTarget = 0f;

    private void Unsubscribe()
    {
        if (boss == null) return;

        boss.HealthChanged -= OnHealthChanged;
        boss.FatigueChanged -= OnFatigueChanged;
        boss.Defeated -= OnDefeated;
    }

    private void OnHealthChanged(int current, int max)
    {
        SetBar(healthSlider, current, max);
        if (showOnFirstHit) Show();
    }

    private void OnFatigueChanged(int current, int max)
    {
        SetBar(fatigueSlider, current, max);
        if (showOnFirstHit) Show();
    }

    private void OnDefeated(Boss defeatedBoss, BossDefeatType type)
    {
        CancelInvoke(nameof(Hide));
        Invoke(nameof(Hide), hideDelayAfterDefeat);
    }

    private void Update()
    {
        // Only the fade of the whole HUD is animated; the bars never are.
        if (root != null)
            root.alpha = Mathf.MoveTowards(root.alpha, _alphaTarget, Time.unscaledDeltaTime / fadeDuration);
    }

    /// <summary>Writes the exact ratio and hides the fill only when the value is really zero.</summary>
    private static void SetBar(Slider slider, int current, int max)
    {
        if (slider == null) return;

        float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        slider.value = ratio;

        // A sliced fill sprite still draws its borders at value 0.
        if (slider.fillRect != null)
            slider.fillRect.gameObject.SetActive(current > 0);
    }

    private void SetAlphaImmediate(float alpha)
    {
        if (root != null) root.alpha = alpha;
    }
}