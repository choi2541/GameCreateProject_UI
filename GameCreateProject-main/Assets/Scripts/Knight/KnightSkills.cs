using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 기사 1차 · 2차 스킬 (KnightJobSystem이 붙이고 단계에 맞게 켬)
//   1차 (강철색) : Z 강타 · X 대지 내려찍기 · C 검기 · SHIFT 돌진
//   2차 (주황)   : Z 연속 베기 · X 전쟁 함성 · C 대검 투척 · SHIFT 도약 강타

// [Z 1차] 강타 : 앞으로 크게 베고 적을 밀쳐냄
public class KnightHeavySlash : KnightSkillBase
{
    [SerializeField, Min(0.5f)] private float radius = 2.6f;
    [SerializeField, Range(30f, 220f)] private float angle = 120f;
    [SerializeField, Min(1)] private int damage = 16;
    [SerializeField, Min(0f)] private float knock = 6f;

    public override string DisplayName => "강타";
    public override string Description => "앞으로 크게 베고 적을 밀쳐냅니다.";

    protected override bool Cast()
    {
        Vector2 aim = AimDirection();
        Pose(aim);
        KnightUtil.Fx("knight_arc", Origin + aim.normalized * 0.9f, radius * 1.5f, 0.22f, KnightUtil.Angle(aim), KnightUtil.Steel);
        KnightUtil.Cone(Origin, aim, radius, angle, damage, null, knock);
        return true;
    }
}

// [X 1차] 대지 내려찍기 : 뛰어올라 땅을 찍음. 주변 적이 잠깐 기절
public class KnightGroundSlam : KnightSkillBase
{
    [SerializeField, Min(0.5f)] private float radius = 2.3f;
    [SerializeField, Min(1)] private int damage = 15;
    [SerializeField, Min(0.1f)] private float stunSeconds = 1f;
    [SerializeField, Min(0f)] private float hangTime = 0.22f;

    public override string DisplayName => "대지 내려찍기";
    public override string Description => "뛰어올라 땅을 찍습니다. 주변 적이 잠깐 기절합니다.";

    protected override bool Cast()
    {
        StartCoroutine(Run());
        return true;
    }

    private IEnumerator Run()
    {
        Pose(AimDirection());
        KnightLook.PlayPose(transform, "slam", hangTime * 2f + 0.25f); // 뛰어올라 → 내려찍기 그림
        yield return KnightUtil.Hop(transform, hangTime, 0.7f);
        KnightUtil.Fx("knight_shock", Origin, radius * 1.7f, 0.4f, 0f, new Color(0.9f, 0.93f, 1f));
        var hit = new HashSet<EnemyHealth>();
        KnightUtil.Circle(Origin, radius, damage, hit, 1.5f);
        foreach (EnemyHealth e in hit) SkillStun.Apply(e, stunSeconds, new Color(1f, 1f, 0.6f));
    }
}

// [C 1차] 검기 : 적을 뚫고 가는 검기를 날림 (2차 연속 베기의 마지막 큰 검기로 이어짐)
public class KnightSwordWave : KnightSkillBase
{
    [SerializeField, Min(1)] private int damage = 14;
    [SerializeField, Min(1f)] private float speed = 13f;
    [SerializeField, Min(1f)] private float range = 9f;
    [SerializeField, Min(0.3f)] private float size = 1.7f;

    public override string DisplayName => "검기";
    public override string Description => "적을 뚫고 가는 검기를 날립니다.";

    protected override bool Cast()
    {
        Vector2 aim = AimDirection();
        Pose(aim);
        KnightWaveShot.Spawn(Origin, aim, speed, range, damage, size, KnightUtil.Steel);
        return true;
    }
}

// [SHIFT 1차] 돌진 : 팀 대쉬에 붙음. 대쉬 길에 부딪힌 적에게 피해 + 밀침
public class KnightChargeDash : DashAddon, IKnightSkill
{
    [SerializeField, Min(1)] private int damage = 11;
    [SerializeField, Min(0.1f)] private float width = 0.8f;
    [SerializeField] private int tier = 1;

    public int KnightTier => tier;
    public KnightBranch KnightBranch => KnightBranch.None;
    private readonly HashSet<EnemyHealth> hit = new HashSet<EnemyHealth>();

    protected override void OnDashStart(Vector2 direction, Vector2 from) { hit.Clear(); }
    protected override void OnDashTick(Vector2 from, Vector2 to)
    {
        if (KnightUtil.Segment(from, to, width, damage, hit, 4f) > 0)
            SkillFx.Burst(to, 0.2f, 1.2f, new Color(0.85f, 0.92f, 1f, 0.5f), 0.15f, true);
    }
}

// [Z 2차] 연속 베기 : 앞으로 세 번 빠르게 베고, 마지막 타에 큰 검기가 날아감 (1차 검기의 강화판)
public class KnightComboSlash : KnightSkillBase
{
    [SerializeField, Range(1, 6)] private int slashes = 3;
    [SerializeField, Min(1)] private int slashDamage = 13;
    [SerializeField, Min(1)] private int waveDamage = 22;
    [SerializeField, Min(0.5f)] private float radius = 2.4f;
    [SerializeField, Min(0.02f)] private float interval = 0.11f;

    public override string DisplayName => "연속 베기";
    public override string Description => "앞으로 세 번 빠르게 베고, 마지막에 큰 검기를 날립니다.";

    protected override bool Cast()
    {
        StartCoroutine(Run(AimDirection()));
        return true;
    }

    private IEnumerator Run(Vector2 aim)
    {
        float a = KnightUtil.Angle(aim);
        for (int i = 0; i < slashes; i++)
        {
            Vector2 front = Origin + aim.normalized * 0.9f;
            Pose(aim);
            KnightUtil.Fx("knight_arc", front, radius * 1.5f, interval * 1.6f, a + (i % 2 == 0 ? 15f : -15f), KnightUtil.Orange, i % 2 == 1);
            KnightUtil.Cone(Origin, aim, radius, 110f, slashDamage, null, i == slashes - 1 ? 3f : 0.8f);
            yield return new WaitForSeconds(interval);
        }
        KnightWaveShot.Spawn(Origin, aim, 15f, 10f, waveDamage, 2.4f, KnightUtil.Orange);
    }
}

// [X 2차] 전쟁 함성 : 주변 적을 느리게 하고 4초 동안 공격력 +30%
public class KnightWarCry : KnightSkillBase
{
    [SerializeField, Min(0.5f)] private float radius = 4.5f;
    [SerializeField, Range(0.1f, 1f)] private float slowTo = 0.5f;
    [SerializeField, Min(0.1f)] private float slowSeconds = 3f;
    [SerializeField, Min(0.1f)] private float buffSeconds = 4f;
    [SerializeField, Range(0f, 2f)] private float buffDamage = 0.3f;

    public override string DisplayName => "전쟁 함성";
    public override string Description => "주변 적을 느리게 하고 4초 동안 공격력이 30% 오릅니다.";

    private Coroutine running;

    protected override bool Cast()
    {
        SkillFx.Burst(Origin, 0.5f, radius * 2f, new Color(1f, 0.6f, 0.2f, 0.55f), 0.4f, true);
        SkillFx.Burst(Origin, 0.3f, radius * 1.3f, new Color(1f, 0.8f, 0.4f, 0.4f), 0.3f, true);
        BskFx.Play("bsk_cry", Origin, radius * 1.4f, 0.5f, 0f, transform); // 함성 고리 (주황)
        KnightLook.PlayPose(transform, "cry", 0.7f); // 검을 들고 외치는 그림
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(Enemies))
            if (e != null && !e.IsDead && Vector2.Distance(e.transform.position, Origin) <= radius)
                KnightSlow.Apply(e, slowTo, slowSeconds);
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(Buff());
        return true;
    }

    private IEnumerator Buff()
    {
        KnightUtil.BuffMultiplier = 1f + buffDamage;
        yield return new WaitForSeconds(buffSeconds);
        KnightUtil.BuffMultiplier = 1f;
        running = null;
    }

    protected override void OnDisable() { base.OnDisable(); KnightUtil.BuffMultiplier = 1f; running = null; }
}

// [C 2차] 대검 투척 : 큰 검을 던져 꿰뚫고 → 나를 중심으로 소용돌이치며(빙글빙글 좁아지며) 손으로 돌아옴
public class KnightSwordThrow : KnightSkillBase
{
    [SerializeField, Min(1)] private int damage = 18;
    [SerializeField, Min(1f)] private float distance = 7f;
    [SerializeField, Min(1f)] private float speed = 15f;
    [SerializeField, Min(0.2f)] private float size = 1.8f;
    [Tooltip("돌아올 때 소용돌이: 걸리는 시간 / 도는 바퀴 수 / 적을 끌어오는 힘")]
    [SerializeField, Min(0.2f)] private float spiralSeconds = 1.1f;
    [SerializeField, Range(0.5f, 5f)] private float spiralTurns = 2f;
    [SerializeField, Min(0f)] private float pullSpeed = 3f;

    public override string DisplayName => "대검 투척";
    public override string Description => "큰 검을 던져 꿰뚫고, 소용돌이치며 돌아옵니다. 돌아오는 길의 적을 끌어당기며 벱니다.";

    private GameObject thrown;
    protected override void OnDisable() { base.OnDisable(); if (thrown != null) Destroy(thrown); }

    protected override bool Cast()
    {
        Vector2 aim = AimDirection().normalized;
        Pose(aim);
        StartCoroutine(Run(aim));
        return true;
    }

    private IEnumerator Run(Vector2 aim)
    {
        var go = new GameObject("ThrownGreatsword");
        thrown = go;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        Sprite[] f = SkillFx.Frames("ghost_sword");
        sr.sprite = f != null ? f[0] : SkillUtil.ArrowSprite();
        sr.color = new Color(1f, 0.75f, 0.45f);
        sr.sortingOrder = 62;
        float s = size / Mathf.Max(0.01f, sr.sprite.bounds.size.y);
        go.transform.localScale = new Vector3(s, s, 1f);
        Vector2 pos = Origin, last = pos;
        var hit = new HashSet<EnemyHealth>();
        float gone = 0f;
        while (gone < distance) // 가기
        {
            float step = speed * Time.deltaTime;
            pos += aim * step; gone += step;
            go.transform.position = pos;
            go.transform.Rotate(0f, 0f, -1080f * Time.deltaTime);
            KnightUtil.Segment(last, pos, size * 0.45f, damage, hit, 2f);
            last = pos;
            yield return null;
        }
        // 소용돌이로 돌아오기: 끝난 자리에서 나를 중심으로 빙글빙글 돌며 반지름이 줄어 손으로 들어옴
        hit.Clear();
        Vector2 rel = pos - Origin;
        float startAngle = Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg;
        float r0 = Mathf.Max(0.5f, rel.magnitude);
        float t = 0f;
        float tick = 0f;
        while (t < spiralSeconds)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / spiralSeconds);
            float ang = (startAngle + 360f * spiralTurns * k) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(r0, 0f, k * k * 0.3f + k * 0.7f); // 처음엔 크게, 갈수록 빨리 좁아짐
            pos = Origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
            go.transform.position = pos;
            go.transform.Rotate(0f, 0f, -1080f * Time.deltaTime);
            KnightUtil.Segment(last, pos, size * 0.45f, damage, hit, 0f);
            tick -= Time.deltaTime;
            if (tick <= 0f) { tick = 0.35f; hit.Clear(); } // 소용돌이 안에 있는 적은 여러 번 맞음
            foreach (EnemyHealth e in SkillUtil.EnemiesNow(Enemies)) // 소용돌이 쪽으로 살짝 빨려 들어옴
                if (e != null && !e.IsDead && Vector2.Distance(e.transform.position, pos) < size)
                    JobTierUtil.Pull(e, Origin, pullSpeed);
            last = pos;
            yield return null;
        }
        Destroy(go);
    }
}

// [SHIFT 2차] 도약 강타 : 팀 대쉬로 적들 한가운데 뛰어들고, 끝난 자리를 내려찍음
public class KnightLeapDash : DashAddon, IKnightSkill
{
    [SerializeField, Min(0.5f)] private float radius = 2.2f;
    [SerializeField, Min(1)] private int damage = 17;

    public int KnightTier => 2;
    public KnightBranch KnightBranch => KnightBranch.None;

    protected override void OnDashEnd(Vector2 at, Vector2 from)
    {
        KnightUtil.Fx("knight_shock", at, radius * 1.7f, 0.4f, 0f, KnightUtil.Orange);
        KnightLook.PlayPose(transform, "slam", 0.3f, 0.5f); // 착지하며 내려찍는 그림
        SkillFx.Burst(at, 0.3f, radius * 2f, new Color(1f, 0.6f, 0.2f, 0.45f), 0.25f);
        KnightUtil.Circle(at, radius, damage, null, 3f);
    }
}

// ───────── 공용 ─────────

// 날아가는 검기 (뚫고 감, 적마다 한 번)
public class KnightWaveShot : MonoBehaviour
{
    private Vector2 dir, last;
    private float speed, left, width;
    private int damage;
    private readonly HashSet<EnemyHealth> hit = new HashSet<EnemyHealth>();
    public int healPerHit, healLeft; // 맞힌 적마다 체력 회복 (최대 healLeft)
    public KnightElement? element;    // 값이 있으면 이 검기에 맞은 적은 이 속성 효과

    public static KnightWaveShot Spawn(Vector2 from, Vector2 direction, float speed, float range, int damage, float size, Color color)
    {
        if (direction.sqrMagnitude < 0.0001f) direction = Vector2.right;
        direction.Normalize();
        KnightFxAnim fx = KnightUtil.Fx("knight_wave", from + direction * 0.5f, size, 0.25f, KnightUtil.Angle(direction), color);
        GameObject go = fx != null ? fx.gameObject : new GameObject("KnightWave");
        if (fx != null) fx.loop = true;
        else go.transform.position = from;
        KnightWaveShot s = go.AddComponent<KnightWaveShot>();
        s.dir = direction; s.speed = speed; s.left = range; s.damage = damage; s.width = size * 0.42f;
        s.last = go.transform.position;
        return s;
    }

    // 십자 모양: 같은 검기를 90도 돌려 하나 더 겹침
    public void AddCross(Color color)
    {
        SpriteRenderer src = GetComponent<SpriteRenderer>();
        if (src == null) return;
        var go = new GameObject("Cross");
        go.transform.SetParent(transform, false);
        go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        go.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = src.sprite;
        sr.color = color;
        sr.sortingOrder = src.sortingOrder;
        width *= 1.4f;
    }

    private void Update()
    {
        float step = speed * Time.deltaTime;
        Vector2 now = (Vector2)transform.position + dir * step;
        transform.position = now;
        KnightUtil.ForceElement = element;
        int n = KnightUtil.Segment(last, now, width, damage, hit, 1.5f);
        KnightUtil.ForceElement = null;
        if (n > 0 && healPerHit > 0 && healLeft > 0)
        {
            int heal = Mathf.Min(healLeft, n * healPerHit);
            healLeft -= heal;
            DamageTracker.HealPlayer(heal);
        }
        last = now;
        left -= step;
        if (left <= 0f) Destroy(gameObject);
    }
}

// 적 이동 느리게 (팀 EnemyMovement의 moveSpeed를 잠깐 낮췄다가 되돌림)
public class KnightSlow : MonoBehaviour
{
    private static readonly FieldInfo SpeedField =
        typeof(EnemyMovement).GetField("moveSpeed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private EnemyMovement move;
    private float original, until, factor = 1f;
    private SpriteRenderer tintTarget;

    public static void Apply(EnemyHealth e, float speedFactor, float seconds)
    {
        if (e == null || SpeedField == null) return;
        EnemyMovement m = e.GetComponent<EnemyMovement>();
        if (m == null) return;
        KnightSlow s = e.GetComponent<KnightSlow>();
        if (s == null)
        {
            s = e.gameObject.AddComponent<KnightSlow>();
            s.move = m;
            s.original = (float)SpeedField.GetValue(m);
            s.factor = 1f;
        }
        s.until = Mathf.Max(s.until, Time.time + seconds);
        if (speedFactor < s.factor)
        {
            s.factor = speedFactor;
            SpeedField.SetValue(m, s.original * speedFactor);
        }
    }

    private void Update()
    {
        if (Time.time >= until) Destroy(this);
    }

    private void OnDestroy()
    {
        if (move != null && SpeedField != null) SpeedField.SetValue(move, original);
    }
}
