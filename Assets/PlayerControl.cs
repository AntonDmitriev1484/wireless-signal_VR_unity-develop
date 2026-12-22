using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float mouseSensitivity = 0.1f;

    // Set by MenuManager while the menu is open: no walking or looking, the mouse drives the UI.
    public static bool InputLocked;

    private CharacterController controller;
    private Transform cameraTransform;

    private float verticalVelocity;
    private float cameraPitch;

    private void Start()
    {
        controller = GetComponent<CharacterController>();
        cameraTransform = GetComponentInChildren<Camera>().transform;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        Move();
        Look();
    }

    // Move the player so its camera ends up at `cameraPosition`, looking along `cameraRotation`:
    // the body takes the yaw, the camera the pitch (roll is dropped). Used when a cutscene hands the
    // view back where its last shot left it.
    public void PlaceCamera(Vector3 cameraPosition, Quaternion cameraRotation)
    {
        if (cameraTransform == null) cameraTransform = GetComponentInChildren<Camera>().transform;
        if (controller == null) controller = GetComponent<CharacterController>();

        Vector3 euler = cameraRotation.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, euler.x);
        cameraPitch = Mathf.Clamp(pitch, -90f, 90f);
        cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);

        Quaternion yaw = Quaternion.Euler(0f, euler.y, 0f);
        Vector3 offset = yaw * Vector3.Scale(cameraTransform.localPosition, transform.lossyScale);

        // A CharacterController overrides transform moves while it is enabled.
        bool ccWasEnabled = controller != null && controller.enabled;
        if (ccWasEnabled) controller.enabled = false;
        transform.SetPositionAndRotation(cameraPosition - offset, yaw);
        if (ccWasEnabled) controller.enabled = true;

        verticalVelocity = 0f;
    }

    private void Move()
    {
        Vector2 input = Vector2.zero;

        if (Keyboard.current != null && !InputLocked)
        {
            input = new Vector2(
                (Keyboard.current.dKey.isPressed ? 1f : 0f) -
                (Keyboard.current.aKey.isPressed ? 1f : 0f),

                (Keyboard.current.wKey.isPressed ? 1f : 0f) -
                (Keyboard.current.sKey.isPressed ? 1f : 0f)
            );
        }

        input = Vector2.ClampMagnitude(input, 1f);

        Vector3 movement =
            transform.right * input.x +
            transform.forward * input.y;

        movement *= moveSpeed;

        // Gravity
        if (controller.isGrounded && verticalVelocity < 0)
        {
            verticalVelocity = -2f;
        }

        verticalVelocity += Physics.gravity.y * Time.deltaTime;

        movement.y = verticalVelocity;

        controller.Move(movement * Time.deltaTime);
    }

    private void Look()
    {
        if (Mouse.current == null || InputLocked)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity;
        float mouseY = mouseDelta.y * mouseSensitivity;

        // Rotate player horizontally
        transform.Rotate(Vector3.up * mouseX);

        // Rotate camera vertically
        cameraPitch -= mouseY;
        cameraPitch = Mathf.Clamp(cameraPitch, -90f, 90f);

        cameraTransform.localRotation =
            Quaternion.Euler(cameraPitch, 0f, 0f);
    }
}