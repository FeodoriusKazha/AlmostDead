// FpsInput_InputSystem.cs
// Вариант для NEW Input System. Замените ваш FpsInput.cs на этот файл.
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class FpsInput : MonoBehaviour
{
    [Header("Mouse")]
    [SerializeField, Range(0.05f, 5f)] private float mouseSensitivity = 1.2f;
    [SerializeField] private bool lockCursorOnStart = true;

    [Header("Actions (Input System)")]
    [Tooltip("Vector2: WASD/Stick. Тип: Value/Vector2")]
    [SerializeField] private InputActionReference moveAction;
    [Tooltip("Vector2: Pointer delta/RightStick. Тип: Value/Vector2")]
    [SerializeField] private InputActionReference lookAction;
    [Tooltip("Button: LeftShift/Pad. Тип: Button")]
    [SerializeField] private InputActionReference sprintAction;
    [Tooltip("Button: LeftCtrl/Pad. Тип: Button")]
    [SerializeField] private InputActionReference slideAction;

    public Vector2 MoveAxes { get; private set; }   // X = A/D, Y = W/S
    public Vector2 LookDelta { get; private set; }  // X = Mouse X, Y = Mouse Y (уже инвертируем по Y)
    public bool IsSprintingHeld { get; private set; }

    private bool _slidePressedDown;

    private void Awake()
    {
        if (moveAction == null || lookAction == null || sprintAction == null || slideAction == null)
        {
            Debug.LogError("[FpsInput] Не назначены InputActionReference в инспекторе.");
        }
    }

    private void OnEnable()
    {
        moveAction?.action.Enable();
        lookAction?.action.Enable();
        sprintAction?.action.Enable();
        slideAction?.action.Enable();

        if (lockCursorOnStart)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        moveAction?.action.Disable();
        lookAction?.action.Disable();
        sprintAction?.action.Disable();
        slideAction?.action.Disable();
    }

    private void Update()
    {
        // Движение
        MoveAxes = moveAction != null ? moveAction.action.ReadValue<Vector2>() : Vector2.zero;
        if (MoveAxes.sqrMagnitude > 1f) MoveAxes.Normalize();

        // Взгляд (инвертируем Y как раньше)
        Vector2 rawLook = lookAction != null ? lookAction.action.ReadValue<Vector2>() : Vector2.zero;
        LookDelta = new Vector2(rawLook.x, -rawLook.y) * mouseSensitivity;

        // Бег/Подкат
        IsSprintingHeld = sprintAction != null && sprintAction.action.IsPressed();

        if (slideAction != null && slideAction.action.WasPressedThisFrame())
            _slidePressedDown = true;
    }

    /// <summary>Возвращает true один раз при нажатии клавиши подката.</summary>
    public bool ConsumeSlidePressed()
    {
        if (_slidePressedDown)
        {
            _slidePressedDown = false;
            return true;
        }
        return false;
    }
}

