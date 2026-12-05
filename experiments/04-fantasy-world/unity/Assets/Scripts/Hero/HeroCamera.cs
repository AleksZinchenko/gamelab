using UnityEngine;
using UnityEngine.InputSystem;

/// Камера від третьої особи: «на палиці» за героєм. Мишею (або правим стіком) крутимо палицю довкола героя,
/// колесом міняємо її довжину. Якщо між героєм і камерою стіна чи схил — камера підсувається ближче,
/// щоб не дивитись крізь землю (так роблять у всіх іграх від третьої особи; «spring arm» в Unreal).
public class HeroCamera : MonoBehaviour
{
    public Transform Target;                 // героїня
    public float PivotHeight = 1.45f;        // точка, довкола якої крутимось, — на рівні плечей
    public float Distance = 5f;
    public float MinDistance = 2f, MaxDistance = 10f;
    public float MouseSensitivity = 0.12f;   // градусів на піксель руху миші
    public float StickSpeed = 160f;          // градусів за секунду при повністю відхиленому правому стіку
    public float MinPitch = -35f, MaxPitch = 70f;   // не даємо перекинутись через голову або залізти під ноги
    public float CollisionRadius = 0.25f;

    private float yaw, pitch = 15f;
    private float shownDistance;             // фактична довжина «палиці» (коротша, якщо щось заважає)

    private void Start()
    {
        if (Target != null) yaw = Target.eulerAngles.y;
        shownDistance = Distance;
        LockCursor(true);
    }

    private void LateUpdate()   // LateUpdate — після того, як героїня вже зрушила в Update: камера не відстає на кадр
    {
        if (Target == null) return;
        float dt = Time.deltaTime;

        // Курсор: Esc — відпустити (щоб натиснути щось у редакторі), клік — знову захопити.
        Mouse m = Mouse.current;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) LockCursor(false);
        if (m != null && m.leftButton.wasPressedThisFrame) LockCursor(true);

        if (m != null && Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 d = m.delta.ReadValue();
            yaw += d.x * MouseSensitivity;
            pitch -= d.y * MouseSensitivity;
            float scroll = m.scroll.ReadValue().y;
            if (scroll != 0f) Distance = Mathf.Clamp(Distance - Mathf.Sign(scroll) * 0.8f, MinDistance, MaxDistance);
        }
        Gamepad g = Gamepad.current;
        if (g != null)
        {
            Vector2 s = g.rightStick.ReadValue();
            yaw += s.x * StickSpeed * dt;
            pitch -= s.y * StickSpeed * 0.6f * dt;
        }
        pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = Target.position + Vector3.up * PivotHeight;
        Vector3 back = rot * Vector3.back;

        // «Пружинна палиця»: кидаємо кулю від героя назад. Вдарилась — камера стає перед перешкодою.
        // Почато всередині капсули героя — її саму SphereCast не бачить, тому героїня камеру не «відштовхує».
        float want = Distance;
        if (Physics.SphereCast(pivot, CollisionRadius, back, out RaycastHit hit, Distance, ~0, QueryTriggerInteraction.Ignore))
            want = Mathf.Max(hit.distance, 0.5f);
        // Наблизитись — одразу (щоб не встигнути побачити крізь стіну), віддалитись — плавно.
        shownDistance = want < shownDistance ? want : Mathf.Lerp(shownDistance, want, 1f - Mathf.Exp(-4f * dt));

        Vector3 pos = pivot + back * shownDistance;
        // Під воду камера не пірнає: звідти не видно поверхні (вода — лише «плівка» згори), кадр ламається.
        if (WaterSurface.LevelAt(pos, out float level) && pos.y < level + 0.3f) pos.y = level + 0.3f;
        transform.SetPositionAndRotation(pos, rot);
        if (pos.y > pivot.y + back.y * shownDistance + 0.01f) transform.LookAt(pivot);   // підняли — дивимось на героїню
    }

    private static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
