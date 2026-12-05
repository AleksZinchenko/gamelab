using UnityEngine;
using UnityEngine.InputSystem;

/// Героїня від третьої особи: ходьба, біг, стрибок, плавання на поверхні.
///
/// Рух — через CharacterController: це «капсула», яку Unity сам штовхає по землі, не пускає крізь стіни
/// й переставляє через сходинки. Фізика тут «ігрова», не справжня: швидкість задаємо самі, гравітацію рахуємо самі.
/// Так роблять майже всі ігри від третьої особи — реальна фізика тіла робить керування «ватним».
///
/// Анімацію обирає Animator (параметри Speed, Grounded, Swimming, Jump) — код лише каже, що відбувається.
[RequireComponent(typeof(CharacterController))]
public class HeroController : MonoBehaviour
{
    [Header("Рух")]
    public float WalkSpeed = 2.2f;          // м/с — спокійна хода (Shift — біг)
    public float RunSpeed = 6.0f;           // м/с — біг
    public float SwimSpeed = 2.4f;
    public float Acceleration = 12f;        // як швидко набирає/скидає швидкість: менше — «ковзає», більше — «смикано»
    public float TurnTime = 0.12f;          // за скільки секунд розвертається в бік руху

    [Header("Стрибок")]
    public float JumpHeight = 1.3f;         // м — висота стрибка задаємо в метрах, швидкість відриву виводимо з неї
    public float Gravity = -20f;            // сильніша за земну (-9.8): стрибок швидкий і «щільний», як у більшості ігор
    public float CoyoteTime = 0.12f;        // можна стрибнути ще трохи після того, як зійшов з краю
    public float JumpBuffer = 0.15f;        // натиснув трохи раніше, ніж приземлився, — стрибок усе одно спрацює

    [Header("Вода")]
    public float SwimDepth = 1.25f;         // з якої глибини води починає плисти (мілкіше — бреде по дну)
    public float FloatDepth = 0.55f;        // на скільки точка опори (ступні) нижче поверхні, коли пливе вперед: рух плавання
                                            // кладе тіло горизонтально на висоті ~0.4–0.5 м — так голова й спина над водою
    public float TreadDepth = 1.1f;         // те саме, коли тримається на воді на місці: тіло вертикальне, голова на ~1.2 м (видно й плечі)

    [Header("Посилання")]
    public Transform CameraTransform;       // від неї беремо «вперед»: W — це «від камери», а не «на північ»
    public Animator Animator;               // може бути порожнім (поки замість моделі капсула)

    private CharacterController cc;
    private Vector3 spawn;
    private Vector3 velocity;               // горизонтальна швидкість (x, z) + вертикальна (y)
    private float turnVel;                  // службове для плавного розвороту (SmoothDampAngle)
    private float lastGrounded = -10f, lastJumpPress = -10f;
    private bool swimming;

    // Номери параметрів аніматора рахуємо раз — пошук за рядком щокадру дорожчий.
    private static readonly int PSpeed = Animator.StringToHash("Speed");
    private static readonly int PGrounded = Animator.StringToHash("Grounded");
    private static readonly int PSwimming = Animator.StringToHash("Swimming");
    private static readonly int PJump = Animator.StringToHash("Jump");

    private void Awake()
    {
        cc = GetComponent<CharacterController>();
        spawn = transform.position;
    }

    private void Update()
    {
        float dt = Time.deltaTime;   // delta time — скільки секунд минуло з минулого кадру; множимо на нього все, що «за секунду»
        Vector2 input = ReadMove(out bool run);
        if (Pressed()) lastJumpPress = Time.time;

        // 1. Куди хоче йти гравець — у координатах світу, відносно камери (лише її поворот довкола вертикалі).
        float yaw = CameraTransform != null ? CameraTransform.eulerAngles.y : transform.eulerAngles.y;
        Vector3 wish = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y);
        float amount = Mathf.Clamp01(wish.magnitude);   // стік геймпада натиснутий наполовину — йдемо повільніше

        // 2. Вода: міряємо глибину під героїнею (від поверхні до дна). Глибше SwimDepth — пливе.
        // Вийти з плавання — коли мілкіше на чверть метра: цей «зазор» (гістерезис) не дає їй смикатись
        // на межі «пливе / йде», коли глибина якраз біля порогу.
        bool hasWater = WaterSurface.LevelAt(transform.position, out float level);
        float depth = hasWater ? level - GroundBelow() : 0f;
        swimming = hasWater && (swimming ? depth > SwimDepth - 0.25f : depth > SwimDepth && transform.position.y < level);

        float speed = swimming ? SwimSpeed : (run ? RunSpeed : WalkSpeed);
        Vector3 target = wish.normalized * speed * amount;

        // 3. Горизонтальна швидкість наближається до бажаної плавно (розгін і гальмування, а не миттєво).
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        flat = Vector3.MoveTowards(flat, target, Acceleration * speed * dt);
        velocity.x = flat.x; velocity.z = flat.z;

        // 4. Розворот у бік руху — плавно, тільки коли справді рухаємось.
        if (wish.sqrMagnitude > 0.01f)
        {
            float targetYaw = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
            float y = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref turnVel, TurnTime);
            transform.rotation = Quaternion.Euler(0f, y, 0f);
        }

        // 5. Вертикаль: на воді тримаємось на поверхні, на суші — гравітація і стрибок.
        if (swimming)
        {
            // Глибина залежить від пози: стоїть у воді (вертикально) — глибше, пливе (горизонтально) — мілкіше.
            float swimAmount = Mathf.Clamp01(new Vector3(velocity.x, 0f, velocity.z).magnitude / SwimSpeed);
            float wantY = level - Mathf.Lerp(TreadDepth, FloatDepth, swimAmount);
            velocity.y = (wantY - transform.position.y) * 4f;   // м'яко «виштовхує» на рівень плавання
        }
        else
        {
            if (cc.isGrounded) lastGrounded = Time.time;
            bool canJump = Time.time - lastGrounded <= CoyoteTime;
            bool wantsJump = Time.time - lastJumpPress <= JumpBuffer;
            if (canJump && wantsJump)
            {
                // Яку швидкість дати вгору, щоб злетіти на JumpHeight: v = √(2·g·h) — формула з фізики падіння.
                velocity.y = Mathf.Sqrt(2f * -Gravity * JumpHeight);
                lastGrounded = -10f; lastJumpPress = -10f;   // щоб не спрацював двічі
                if (Animator != null) Animator.SetTrigger(PJump);
            }
            else if (cc.isGrounded && velocity.y < 0f)
            {
                velocity.y = -2f;   // легенько притискаємо до землі — інакше на спуску «підстрибує» і isGrounded мерехтить
            }
            velocity.y += Gravity * dt;
        }

        cc.Move(velocity * dt);

        // Впав за край світу (під острів) — повертаємо на старт.
        if (transform.position.y < -60f) Respawn();

        if (Animator != null)
        {
            Animator.SetFloat(PSpeed, new Vector3(velocity.x, 0f, velocity.z).magnitude);
            Animator.SetBool(PGrounded, cc.isGrounded || Time.time - lastGrounded < 0.1f);
            Animator.SetBool(PSwimming, swimming);
        }
    }

    /// Висота дна під героїнею: промінь донизу. Починаємо всередині її капсули — саму капсулу промінь не бачить.
    private float GroundBelow()
    {
        Vector3 from = transform.position + Vector3.up * 0.5f;
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return -1000f;   // дна не знайшли — дуже глибоко
    }

    private void Respawn()
    {
        cc.enabled = false;   // CharacterController не дає просто переставити позицію — вимикаємо на мить
        transform.position = spawn;
        cc.enabled = true;
        velocity = Vector3.zero;
    }

    // ---- Ввід: клавіатура (WASD/стрілки, Shift, пробіл) і геймпад (лівий стік, A/хрестик; стік до кінця — біг) ----

    private static Vector2 ReadMove(out bool run)
    {
        Vector2 v = Vector2.zero;
        run = false;
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1f;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1f;
            run = k.leftShiftKey.isPressed;
        }
        Gamepad g = Gamepad.current;
        if (g != null)
        {
            Vector2 s = g.leftStick.ReadValue();
            if (s.sqrMagnitude > v.sqrMagnitude) v = s;
            if (s.magnitude > 0.9f || g.leftStickButton.isPressed) run = true;
        }
        return Vector2.ClampMagnitude(v, 1f);   // по діагоналі (W+D) не швидше, ніж прямо
    }

    private static bool Pressed()
    {
        bool p = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) p = true;
        return p;
    }
}
