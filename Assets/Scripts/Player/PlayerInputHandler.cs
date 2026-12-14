using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[DefaultExecutionOrder(-101)]
public class PlayerInputHandler : MonoBehaviour
{
    public Vector2 MoveInput { get; private set; }
    public Vector2 AimInput { get; private set; }
    public Vector2 NavigateInput { get; private set; }

    public bool IsGamepad { get; private set; }

    public bool InteractTriggered { get; private set; }
    public bool CancelTriggered { get; private set; }

    public bool JumpTriggered { get; private set; }
    public bool HealTriggered { get; private set; }
    public bool DashTriggered { get; private set; }
    public bool FireTriggered { get; private set; }
    public bool SpearModeSwitchTriggered { get; private set; }
    public bool MouseFirePressed { get; private set; }
    public bool MouseFireHeld { get; private set; }
    public bool MouseFireReleased { get; private set; }
    public bool RecallTriggered { get; private set; }
    public bool DownTriggered { get; private set; }

    public bool DownInputHeld => MoveInput.y < -0.5f;

    private PlayerInputActions _actions;
    private InputAction _spearModeSwitchAction;
    private ButtonControl _mouseFireHoldControl;
    private Player _player;

    private int _suppressInteractFrames;
    private bool _suppressHeldMovementUntilReleased;

    void Awake()
    {
        _actions = new PlayerInputActions();
        _spearModeSwitchAction = _actions.FindAction("SwitchSpearMode");
        _player = GetComponent<Player>();
    }

    private void OnEnable()
    {
        _actions.Player.Enable();
        _actions.UI.Disable();
    }

    private void OnDisable()
    {
        ClearMouseFireState();
        _actions.Disable();
    }

    private void OnDestroy()
    {
        _actions?.Dispose();
        _actions = null;
    }

    void Update()
    {
        // Reset UI input every frame.
        NavigateInput = Vector2.zero;
        CancelTriggered = false;

        // Reset gameplay input every frame.
        InteractTriggered = false;
        JumpTriggered = false;
        HealTriggered = false;
        DashTriggered = false;
        FireTriggered = false;
        SpearModeSwitchTriggered = false;
        MouseFirePressed = false;
        MouseFireHeld = false;
        MouseFireReleased = false;
        RecallTriggered = false;
        DownTriggered = false;

        if (_actions.Player.enabled)
        {
            UpdateMouseFireState();

            MoveInput =
                _actions.Player.Move.ReadValue<Vector2>();

            Vector2 stickInput =
                _actions.Player.AimWithController.ReadValue<Vector2>();

            // ---------------------------------------------------------
            // AIM INPUT
            // ---------------------------------------------------------

            if (stickInput.sqrMagnitude > _player.CombatStats.aimInputThreshold)
            {
                AimInput = stickInput;
                IsGamepad = true;
            }
            else
            {
                // Manteniamo il dispositivo precedentemente utilizzato.
                // Se il controller è ancora il dispositivo attivo,
                // AimInput rimane neutro invece di passare al mouse.
                if (!IsGamepad)
                {
                    AimInput =
                        _actions.Player.AimWithMouse.ReadValue<Vector2>();
                }
                else
                {
                    AimInput = Vector2.zero;
                }
            }

            // ---------------------------------------------------------
            // INPUT TRIGGERED
            // ---------------------------------------------------------

            if (_suppressInteractFrames > 0)
            {
                _suppressInteractFrames--;
            }
            else
            {
                InteractTriggered =
                    _actions.Player.Interact.WasPerformedThisFrame();
            }

            JumpTriggered =
                (_player.DialogueRunner == null || !_player.DialogueRunner.IsDialogueRunning) &&
                _actions.Player.Jump.WasPerformedThisFrame();

            DashTriggered =
                _actions.Player.Dash.WasPerformedThisFrame();

            FireTriggered =
                _actions.Player.Fire.WasPerformedThisFrame();

            // Detect the physical press immediately, independently of the
            // Gamepad binding's Hold interaction.
            RecallTriggered =
                _actions.Player.Recall.WasPressedThisFrame();

            DownTriggered =
                _actions.Player.Down.WasPerformedThisFrame();

            HealTriggered =
                _actions.Player.Heal.WasPerformedThisFrame();

            SpearModeSwitchTriggered =
                _spearModeSwitchAction != null &&
                _spearModeSwitchAction.WasPressedThisFrame();

            // ---------------------------------------------------------
            // FIRE DEVICE
            // ---------------------------------------------------------

            // Se il Fire è stato premuto in questo frame,
            // usiamo il dispositivo che ha effettivamente generato
            // l'input.
            if (FireTriggered)
            {
                InputControl fireControl =
                    _actions.Player.Fire.activeControl;

                if (fireControl != null)
                {
                    IsGamepad =
                        fireControl.device is Gamepad;
                }

                // Se il Fire arriva dal controller e lo stick
                // è neutro, la mira deve rimanere neutra.
                if (IsGamepad &&
                    stickInput.sqrMagnitude <= _player.CombatStats.aimInputThreshold)
                {
                    AimInput = Vector2.zero;
                }
                else if (!IsGamepad)
                {
                    AimInput =
                        _actions.Player.AimWithMouse.ReadValue<Vector2>();
                }
            }

            // Keep mouse aiming tied to the mouse that initiated the hold,
            // even if another device generates Fire while it is held.
            if (MouseFireHeld || MouseFireReleased)
            {
                IsGamepad = false;
                AimInput =
                    _actions.Player.AimWithMouse.ReadValue<Vector2>();
            }
        }
        else
        {
            ClearMouseFireState();
            MoveInput = Vector2.zero;
            AimInput = Vector2.zero;
            IsGamepad = false;
        }

        if (_actions.UI.enabled)
        {
            NavigateInput =
                _actions.UI.Navigate.ReadValue<Vector2>();

            CancelTriggered =
                _actions.UI.Cancel.WasPerformedThisFrame();
        }

        ApplyHealingActionLock();
        ProcessSpearModeSwitch();
    }

    private void ProcessSpearModeSwitch()
    {
        if (!SpearModeSwitchTriggered ||
            _player == null ||
            _player.Combat == null ||
            !_player.Combat.isActiveAndEnabled ||
            !_player.Combat.TryToggleEquippedSpearMode())
        {
            return;
        }

        // The switch is an atomic action. Consume same-frame attack inputs so
        // a simultaneous press cannot start a throw, dash or pogo attack.
        FireTriggered = false;
        DashTriggered = false;
        DownTriggered = false;
        MouseFirePressed = false;
        MouseFireHeld = false;
        MouseFireReleased = false;
        MoveInput = new Vector2(MoveInput.x, 0f);
    }

    private void ApplyHealingActionLock()
    {
        if (_player == null)
            return;

        if (_player.IsHealing)
        {
            // Healing has priority over every gameplay input.
            _suppressHeldMovementUntilReleased = true;
            ClearGameplayInput();
            return;
        }

        if (!_suppressHeldMovementUntilReleased)
            return;

        if (IsVerticalMovementNeutral())
        {
            _suppressHeldMovementUntilReleased = false;
            return;
        }

        // A vertical direction or the plunge button held during healing must
        // not immediately start a rope climb or a pogo plunge. Horizontal
        // movement and new action presses resume normally.
        MoveInput = new Vector2(MoveInput.x, 0f);
        DownTriggered = false;
    }

    private void ClearGameplayInput()
    {
        MoveInput = Vector2.zero;

        InteractTriggered = false;
        JumpTriggered = false;
        HealTriggered = false;
        DashTriggered = false;
        FireTriggered = false;
        SpearModeSwitchTriggered = false;
        RecallTriggered = false;
        DownTriggered = false;
        MouseFirePressed = false;
        MouseFireHeld = false;
        MouseFireReleased = false;
    }

    private bool IsVerticalMovementNeutral()
    {
        Vector2 move = _actions.Player.Move.ReadValue<Vector2>();

        return Mathf.Abs(move.y) <= _player.PlayerStats.moveInputThreshold &&
               !_actions.Player.Down.IsPressed();
    }

    public void SwitchToUI()
    {
        ClearMouseFireState();
        _actions.Player.Disable();
        _actions.UI.Enable();
    }

    public void SwitchToPlayer()
    {
        _actions.UI.Disable();
        _actions.Player.Enable();

        // Prevent the same E press used to close the textbox
        // from immediately opening it again.
        _suppressInteractFrames = 1;
    }

    public bool IsRecallHeld() =>
        _actions.Player.Recall.IsPressed();

    public bool IsJumpHeld() =>
        _actions.Player.Jump.IsPressed();

    public bool IsDashHeld() =>
        _actions.Player.Dash.IsPressed();
    public bool IsFireHeld() =>
    _actions.Player.Fire.IsPressed();

    public bool IsHealHeld() =>
        _actions.Player.Heal.IsPressed();

    public void SuppressHeldMovementUntilReleased()
    {
        _suppressHeldMovementUntilReleased = true;
    }

    private void UpdateMouseFireState()
    {
        if (_mouseFireHoldControl == null)
        {
            foreach (InputControl control in _actions.Player.Fire.controls)
            {
                if (control.device is Mouse &&
                    control is ButtonControl button &&
                    button.wasPressedThisFrame)
                {
                    _mouseFireHoldControl = button;
                    break;
                }
            }
        }

        if (_mouseFireHoldControl == null)
            return;

        MouseFirePressed =
            _mouseFireHoldControl.wasPressedThisFrame;
        MouseFireHeld = _mouseFireHoldControl.isPressed;
        MouseFireReleased =
            _mouseFireHoldControl.wasReleasedThisFrame;

        if (MouseFireReleased ||
            (!MouseFireHeld && !MouseFirePressed))
        {
            _mouseFireHoldControl = null;
        }
    }

    private void ClearMouseFireState()
    {
        _mouseFireHoldControl = null;
        MouseFirePressed = false;
        MouseFireHeld = false;
        MouseFireReleased = false;
    }
}
