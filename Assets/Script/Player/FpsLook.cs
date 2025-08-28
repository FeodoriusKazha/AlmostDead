// FpsLook.cs
// Управление камерой (yaw/pitch) с инициализацией из текущих углов и визуальной анимацией высоты.
using UnityEngine;

[DisallowMultipleComponent]
public sealed class FpsLook : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform cameraPivot; // Узел, к которому прикреплена Camera (вращаем по pitch)

    [Header("Limits")]
    [SerializeField, Range(1f, 89f)] private float pitchClamp = 85f;

    [Header("Crouch (visual)")]
    [SerializeField] private float standCameraLocalY = 0.9f;
    [SerializeField] private float slideCameraLocalY = 0.6f;
    [SerializeField, Range(1f, 20f)] private float cameraHeightLerpSpeed = 12f;

    private float _yaw;
    private float _pitch;
    private float _targetCamY;
    private float _currentCamY;

    public float Yaw => _yaw;
    public float Pitch => _pitch;
    public Vector3 ForwardOnPlane => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

    private void Awake()
    {
        if (cameraPivot == null)
        {
            var cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraPivot = cam.transform;
        }
        _currentCamY = _targetCamY = standCameraLocalY;

        // Инициализируем из текущих углов
        var euler = transform.rotation.eulerAngles;
        _yaw = euler.y;

        if (cameraPivot != null)
        {
            float px = cameraPivot.localRotation.eulerAngles.x;
            _pitch = (px > 180f) ? px - 360f : px; // в диапазон [-180;180]
            _pitch = Mathf.Clamp(_pitch, -pitchClamp, pitchClamp);
        }
    }

    public void TickLook(Vector2 lookDelta)
    {
        _yaw += lookDelta.x;
        _pitch += lookDelta.y;
        _pitch = Mathf.Clamp(_pitch, -pitchClamp, pitchClamp);

        transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            // Плавная анимация высоты камеры (подкат)
            _currentCamY = Mathf.Lerp(_currentCamY, _targetCamY, 1f - Mathf.Exp(-cameraHeightLerpSpeed * Time.deltaTime));
            var lp = cameraPivot.localPosition;
            lp.y = _currentCamY;
            cameraPivot.localPosition = lp;
        }
    }

    /// <summary> 0 = стоя, 1 = подкат (низко). </summary>
    public void SetCrouchVisual01(float t)
    {
        _targetCamY = Mathf.Lerp(standCameraLocalY, slideCameraLocalY, Mathf.Clamp01(t));
    }
}
