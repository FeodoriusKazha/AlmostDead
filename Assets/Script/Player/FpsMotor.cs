// FpsMotor.cs
// Движение персонажа с CharacterController: ходьба, бег и подкат, улучшенные проверки земли/потолка и обработка стен.
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(FpsInput))]
[RequireComponent(typeof(FpsLook))]
[DisallowMultipleComponent]
public sealed class FpsMotor : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField, Min(0f)] private float walkSpeed = 4.3f;
    [SerializeField, Min(0f)] private float sprintSpeed = 7.6f;
    [SerializeField, Range(1f, 50f)] private float acceleration = 18f;
    [SerializeField, Range(1f, 50f)] private float deceleration = 16f;

    [Header("Gravity")]
    [SerializeField] private float gravity = -19.62f;
    [SerializeField] private float groundedStickForce = -5f;
    [SerializeField, Range(0f, 60f)] private float maxGroundAngle = 55f;

    [Header("Slide")]
    [SerializeField, Min(0.2f)] private float slideDuration = 0.9f;
    [SerializeField, Min(0f)] private float slideEnterBoost = 2.0f;
    [SerializeField, Min(0f)] private float slideFriction = 7.5f;
    [SerializeField, Min(0f)] private float minSlideSpeed = 3.0f;
    [SerializeField] private float standHeight = 1.8f;
    [SerializeField] private float slideHeight = 1.1f;
    [SerializeField] private float heightLerpSpeed = 18f;

    [Header("Ground Probe")]
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float groundCheckRadius = 0.2f;
    [SerializeField] private float groundCheckOffset = 0.03f;

    private CharacterController _cc;
    private FpsInput _input;
    private FpsLook _look;

    private float _verticalVel;
    private float _currentSpeed;

    // Slide state
    private bool _isSliding;
    private float _slideTimer;
    private Vector3 _slideVelocity; // только горизонтальная составляющая

    private float _targetHeight;
    private float _currentHeight;

    // Коллизии (для скольжения вдоль стен)
    private Vector3 _lastHitNormal = Vector3.zero;

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _input = GetComponent<FpsInput>();
        _look = GetComponent<FpsLook>();

        if (_cc != null)
        {
            _cc.height = Mathf.Max(slideHeight + 0.1f, standHeight); // защититься от неверных инспекторных значений
            standHeight = _cc.height; // синхронизировать
            _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);
            _currentHeight = _targetHeight = _cc.height;
        }
    }

    private void Update()
    {
        // LOOK
        _look.TickLook(_input.LookDelta);

        // HEIGHT SMOOTHING (для подката)
        SmoothHeight();

        // START SLIDE?
        if (!_isSliding && _input.ConsumeSlidePressed() && IsGrounded(out var groundNormal) && GetHorizontalSpeed() > minSlideSpeed && IsWalkable(groundNormal))
            StartSlide();

        // MOVEMENT
        if (_isSliding)
        {
            TickSlide();
        }
        else
        {
            TickLocomotion();
        }

        // APPLY GRAVITY & MOVE
        ApplyGravity();

        Vector3 finalVelocity = GetHorizontalVelocity() + Vector3.up * _verticalVel;

        _lastHitNormal = Vector3.zero; // обнуляем перед Move
        CollisionFlags flags = _cc.Move(finalVelocity * Time.deltaTime);

        // Если ударились о стену — проецируем горизонтальную скорость на плоскость стены
        if (_lastHitNormal != Vector3.zero && Vector3.Dot(_lastHitNormal, Vector3.up) < 0.5f)
        {
            Vector3 flat = new Vector3(_hVelocity.x, 0f, _hVelocity.z);
            Vector3 alongWall = Vector3.ProjectOnPlane(flat, _lastHitNormal);
            SetHorizontalVelocity(alongWall);
            _currentSpeed = GetHorizontalSpeed();
        }

        // STOP SLIDE IF TIME OUT OR SPEED TOO LOW (с проверкой «есть ли место встать»)
        if (_isSliding && (_slideTimer <= 0f || new Vector2(_slideVelocity.x, _slideVelocity.z).magnitude < 0.1f))
        {
            if (HasHeadroomForStand())
                StopSlide();
            else
                _slideTimer = 0.05f; // повторим попытку немного позже
        }
    }

    private void TickLocomotion()
    {
        float targetSpeed = _input.IsSprintingHeld ? sprintSpeed : walkSpeed;

        // Направление на плоскости XZ (в мировые относительно yaw)
        Vector3 inputDir = new Vector3(_input.MoveAxes.x, 0f, _input.MoveAxes.y);
        inputDir = Quaternion.Euler(0f, _look.Yaw, 0f) * inputDir;
        inputDir = Vector3.ProjectOnPlane(inputDir, Vector3.up).normalized;

        float desiredSpeed = targetSpeed * inputDir.magnitude;

        // Плавное изменение скалярной скорости
        float rate = desiredSpeed > _currentSpeed ? acceleration : deceleration;
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, desiredSpeed, rate * Time.deltaTime);

        // Горизонтальный вектор
        Vector3 horizVel = inputDir * _currentSpeed;

        // Проекция на плоскость поверхности, если стоим на ней (устойчивость на склонах)
        if (IsGrounded(out var groundNormal) && IsWalkable(groundNormal))
            horizVel = Vector3.ProjectOnPlane(horizVel, groundNormal);

        SetHorizontalVelocity(horizVel);

        // Поднимать высоту капсулы только если над головой есть место
        if (HasHeadroomForStand())
        {
            _targetHeight = standHeight;
            _look.SetCrouchVisual01(0f);
        }
    }

    private void StartSlide()
    {
        _isSliding = true;
        _slideTimer = slideDuration;

        // Направление подката — текущий forward на плоскости
        Vector3 slideDir = _look.ForwardOnPlane;
        float startSpeed = Mathf.Max(GetHorizontalSpeed(), sprintSpeed) + slideEnterBoost;
        _slideVelocity = slideDir * startSpeed;

        // Уменьшаем высоту капсулы
        _targetHeight = slideHeight;
        _look.SetCrouchVisual01(1f);
    }

    private void TickSlide()
    {
        // Лёгкая управляемость с камерой
        Vector3 desiredDir = _look.ForwardOnPlane;
        _slideVelocity = Vector3.RotateTowards(_slideVelocity, desiredDir * _slideVelocity.magnitude, 3f * Time.deltaTime, 999f);

        // Трение и «подкатывание»
        float speed = _slideVelocity.magnitude;
        speed = Mathf.MoveTowards(speed, 0f, slideFriction * Time.deltaTime);
        _slideVelocity = _slideVelocity.normalized * speed;

        // Проекция на плоскость земли, если она есть
        if (IsGrounded(out var groundNormal))
            _slideVelocity = Vector3.ProjectOnPlane(_slideVelocity, groundNormal);

        SetHorizontalVelocity(_slideVelocity);

        _slideTimer -= Time.deltaTime;

        // Авто-выход при низкой скорости и наличии места
        if (_slideTimer < slideDuration * 0.5f && speed < minSlideSpeed && HasHeadroomForStand())
            StopSlide();
    }

    private void StopSlide()
    {
        _isSliding = false;
        _slideTimer = 0f;

        _targetHeight = standHeight;
        _look.SetCrouchVisual01(0f);

        // Сохраняем оставшуюся горизонтальную скорость
        _currentSpeed = GetHorizontalSpeed();
    }

    private void ApplyGravity()
    {
        if (IsGrounded(out var groundNormal))
        {
            // Прижим к земле, но не на слишком крутых склонах
            if (IsWalkable(groundNormal))
                _verticalVel = groundedStickForce;
            else
                _verticalVel += gravity * Time.deltaTime; // если слишком круто — падаем
        }
        else
        {
            _verticalVel += gravity * Time.deltaTime;
        }
    }

    private void SmoothHeight()
    {
        if (Mathf.Approximately(_currentHeight, _targetHeight)) return;

        _currentHeight = Mathf.Lerp(_currentHeight, _targetHeight, 1f - Mathf.Exp(-heightLerpSpeed * Time.deltaTime));

        float prevBottom = _cc.center.y - _cc.height * 0.5f;
        _cc.height = Mathf.Max(_currentHeight, _cc.radius * 2f + 0.02f); // гарантировать валидную капсулу
        _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);

        // Сохраняем нижнюю точку капсулы, чтобы не «прыгать»
        float newBottom = _cc.center.y - _cc.height * 0.5f;
        Vector3 correction = Vector3.up * (prevBottom - newBottom);
        if (correction.sqrMagnitude > 0f)
            _cc.Move(correction);
    }

    private bool HasHeadroomForStand()
    {
        float radius = Mathf.Max(0.03f, _cc.radius - 0.005f);
        Vector3 worldCenter = transform.position + _cc.center;
        Vector3 bottom = worldCenter + Vector3.down * (_currentHeight * 0.5f - radius);
        Vector3 topStanding = worldCenter + Vector3.up * (standHeight * 0.5f - radius);

        // Игнорируем триггеры
        return !Physics.CheckCapsule(bottom, topStanding, radius, ~0, QueryTriggerInteraction.Ignore);
    }

    private bool IsGrounded(out Vector3 groundNormal)
    {
        groundNormal = Vector3.up;

        if (_cc.isGrounded)
            return true;

        // Точная сфера у низа капсулы
        float radius = Mathf.Max(0.03f, _cc.radius - 0.005f);
        Vector3 worldCenter = transform.position + _cc.center;
        Vector3 bottom = worldCenter + Vector3.down * (_cc.height * 0.5f - radius);
        Vector3 spherePos = bottom + Vector3.up * (groundCheckOffset + radius * 0.5f);

        bool grounded = Physics.CheckSphere(spherePos, groundCheckRadius, groundMask, QueryTriggerInteraction.Ignore);
        if (grounded)
        {
            // Луч вниз для получения нормали
            if (Physics.Raycast(worldCenter, Vector3.down, out var hit, _cc.height, groundMask, QueryTriggerInteraction.Ignore))
                groundNormal = hit.normal;
        }
        return grounded;
    }

    private bool IsWalkable(Vector3 normal)
    {
        float angle = Vector3.Angle(normal, Vector3.up);
        return angle <= maxGroundAngle;
    }

    // --------------------------------------------
    // Горизонтальная скорость (плоскость XZ)
    private Vector3 _hVelocity;
    private void SetHorizontalVelocity(Vector3 v)
    {
        _hVelocity = new Vector3(v.x, 0f, v.z);
    }

    private Vector3 GetHorizontalVelocity() => _hVelocity;
    private float GetHorizontalSpeed() => new Vector2(_hVelocity.x, _hVelocity.z).magnitude;

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // Сохраняем последнюю нормаль бокового удара (не пола)
        if (Vector3.Dot(hit.normal, Vector3.up) < 0.5f)
            _lastHitNormal = hit.normal;
    }
}
