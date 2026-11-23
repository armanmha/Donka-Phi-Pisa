using UnityEngine;

public class SimplePlayer : MonoBehaviour
{
    public float speed = 5f;
    public float gravity = -9.81f;
    public float sensitivity = 100f;
    public Transform cam;

    CharacterController cc;
    float yVel;
    float xRot;

    void Start()
    {
        cc = GetComponent<CharacterController>();
        Cursor.lockState = CursorLockMode.Locked;
    }

    void Update()
    {
        // Mouse look
        float mx = Input.GetAxis("Mouse X") * sensitivity;
        float my = Input.GetAxis("Mouse Y") * sensitivity;
        xRot = Mathf.Clamp(xRot - my, -80f, 80f);
        cam.localRotation = Quaternion.Euler(xRot, 0f, 0f);
        transform.Rotate(Vector3.up * mx);

        // Movement
        Vector3 move = transform.right * Input.GetAxis("Horizontal")
                     + transform.forward * Input.GetAxis("Vertical");
        yVel += gravity * Time.deltaTime;
        if (cc.isGrounded && yVel < 0) yVel = -2f;
        cc.Move((move * speed + Vector3.up * yVel) * Time.deltaTime);
    }
}