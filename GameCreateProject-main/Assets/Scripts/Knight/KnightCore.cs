using System.Collections.Generic;
using UnityEngine;

// 기사(전사) 공용: 갈래 · 속성 · 피해 계산 · 범위 판정 · 이펙트 재생
public enum KnightBranch { None, Spellblade, Berserker }
public enum KnightElement { Fire, Ice, Lightning }

// 기사 스킬 표시. KnightJobSystem이 단계에 맞게 켜고 끔.
//   KnightTier 1 = 1차일 때만 / 2 = 2차일 때만 / 3 = 3차부터(갈래) / 4 = 4차부터(갈래)
public interface IKnightSkill
{
    int KnightTier { get; }
    KnightBranch KnightBranch { get; }
}

public static class KnightUtil
{
    public static readonly Color Steel = new Color(0.85f, 0.92f, 1f);
    public static readonly Color Blood = new Color(1f, 0.22f, 0.28f);
    public static readonly Color Fire = new Color(1f, 0.55f, 0.2f);
    public static readonly Color Ice = new Color(0.55f, 0.9f, 1f);
    public static readonly Color Bolt = new Color(1f, 0.92f, 0.35f);
    public static readonly Color Orange = new Color(1f, 0.62f, 0.25f);   // 2차
    public static readonly Color Crimson = new Color(0.9f, 0.08f, 0.18f); // 혈월

    // 힘 1포인트당 기사 스킬 피해 +%
    public static float StrDamagePerPoint = 2f;
    // 버서커 패시브 / 마검사 불 속성이 곱하는 값 (각 패시브가 바꿈)
    public static float DamageMultiplier = 1f;
    // 버프(전쟁 함성 등)가 곱하는 값
    public static float BuffMultiplier = 1f;
    // 피흡: 준 피해의 이만큼(0.04 = 4%)을 체력으로 (버서커 X 버프가 바꿈)
    public static float Lifesteal;
    private static float lifestealPool;

    // 값이 있으면 이번 타격은 이 속성 효과로 (각성 검기처럼 검기마다 속성이 다를 때)
    public static KnightElement? ForceElement;

    // 기본 공격(팀 AutoAttack)을 한 번 휘두를 때마다
    public static event System.Action BasicSwing;
    public static void RaiseSwing() => BasicSwing?.Invoke();

    // 기사 스킬이 적을 때릴 때마다 (속성 효과 등)
    public static event System.Action<EnemyHealth, int> Hit;

    public static Color ElementColor(KnightElement e) => e == KnightElement.Fire ? Fire : e == KnightElement.Ice ? Ice : Bolt;
    public static string ElementName(KnightElement e) => e == KnightElement.Fire ? "불" : e == KnightElement.Ice ? "얼음" : "번개";

    public static int Damage(int baseDamage, float ratio = 1f)
    {
        PlayerStats stats = PlayerStats.Instance;
        float str = stats != null ? stats.Get("STR") : 0f;
        float skl = stats != null ? stats.SkillDamageBonus : 0f;
        float v = baseDamage * SkillModifiers.DamageMultiplier * (1f + (str * StrDamagePerPoint / 100f + skl) * ratio) * DamageMultiplier * BuffMultiplier;
        return Mathf.Max(1, Mathf.RoundToInt(v));
    }

    public static void Strike(EnemyHealth e, int damage, bool raiseEvent = true)
    {
        if (e == null || e.IsDead || !e.isActiveAndEnabled) return;
        e.TakeDamage(damage);
        if (Lifesteal > 0f)
        {
            lifestealPool += damage * Lifesteal;
            if (lifestealPool >= 1f)
            {
                int heal = Mathf.FloorToInt(lifestealPool);
                lifestealPool -= heal;
                DamageTracker.HealPlayer(heal);
            }
        }
        if (raiseEvent) Hit?.Invoke(e, damage);
    }

    // ───────── 범위 판정 (맞은 수를 돌려줌, already에 든 적은 건너뜀) ─────────
    public static int Circle(Vector2 center, float radius, int baseDamage, HashSet<EnemyHealth> already = null, float knock = 0f, float ratio = 1f)
    {
        int n = 0;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null));
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || e.IsDead || !e.isActiveAndEnabled) continue;
            if (already != null && already.Contains(e)) continue;
            Vector2 d = (Vector2)e.transform.position - center;
            if (d.magnitude > radius + SkillUtil.EnemyRadius) continue;
            already?.Add(e);
            Strike(e, Damage(baseDamage, ratio));
            if (knock > 0f) JobTierUtil.Knockback(e, (d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.up) * knock);
            n++;
        }
        return n;
    }

    public static int Cone(Vector2 center, Vector2 dir, float radius, float angle, int baseDamage, HashSet<EnemyHealth> already = null, float knock = 0f)
    {
        int n = 0;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null));
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || e.IsDead || !e.isActiveAndEnabled) continue;
            if (already != null && already.Contains(e)) continue;
            Vector2 d = (Vector2)e.transform.position - center;
            float dist = d.magnitude;
            if (dist > radius + SkillUtil.EnemyRadius) continue;
            if (dist > 0.4f && Vector2.Angle(dir, d) > angle * 0.5f) continue;
            already?.Add(e);
            Strike(e, Damage(baseDamage));
            if (knock > 0f) JobTierUtil.Knockback(e, (dist > 0.01f ? d / dist : dir) * knock);
            n++;
        }
        return n;
    }

    public static int Segment(Vector2 a, Vector2 b, float width, int baseDamage, HashSet<EnemyHealth> already, float knock = 0f)
    {
        int n = 0;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null));
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || e.IsDead || !e.isActiveAndEnabled) continue;
            if (already != null && already.Contains(e)) continue;
            Vector2 p = e.transform.position;
            if (DistanceToSegment(p, a, b) > width + SkillUtil.EnemyRadius) continue;
            already?.Add(e);
            Strike(e, Damage(baseDamage));
            if (knock > 0f)
            {
                Vector2 dir = b - a;
                JobTierUtil.Knockback(e, (dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right) * knock);
            }
            n++;
        }
        return n;
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len = ab.sqrMagnitude;
        if (len < 0.0001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len);
        return Vector2.Distance(p, a + ab * t);
    }

    // 캐릭터 그림만 잠깐 위로 띄웠다 내림 (점프 느낌). 그림이 루트에 붙어 있으면 그냥 기다리기만 함
    public static System.Collections.IEnumerator Hop(Transform owner, float seconds, float height)
    {
        SpriteRenderer sr = owner != null ? owner.GetComponentInChildren<SpriteRenderer>() : null;
        Transform art = sr != null && sr.transform != owner ? sr.transform : null;
        Vector3 basePos = art != null ? art.localPosition : Vector3.zero;
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            if (art != null) art.localPosition = basePos + Vector3.up * Mathf.Sin(Mathf.Clamp01(t / seconds) * Mathf.PI) * height;
            yield return null;
        }
        if (art != null) art.localPosition = basePos;
    }

    public static float Angle(Vector2 dir) => Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

    // ───────── 이펙트 ─────────
    // Resources/SkillFx/<id> 프레임을 한 번 재생. height = 월드 높이, follow가 있으면 따라다님
    public static KnightFxAnim Fx(string id, Vector2 pos, float height, float duration, float rotation, Color color,
        bool flipY = false, Transform follow = null, int sortingOrder = 62)
    {
        Sprite[] frames = SkillFx.Frames(id);
        if (frames == null) { SkillFx.Burst(pos, height * 0.3f, height, new Color(color.r, color.g, color.b, 0.5f), duration, true); return null; }
        var go = new GameObject("KnightFx_" + id);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
        float scale = height / Mathf.Max(0.01f, frames[0].bounds.size.y);
        go.transform.localScale = new Vector3(scale, flipY ? -scale : scale, 1f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = frames[0];
        sr.color = color;
        sr.sortingOrder = sortingOrder;
        KnightFxAnim a = go.AddComponent<KnightFxAnim>();
        a.Begin(frames, duration, follow, color);
        return a;
    }

    // 4차 컷인 그림이 들어 있으면 그 이름, 없으면 "" (컷인 없이 바로 발동)
    public static string CutIn(string id)
    {
        return Resources.Load<Texture2D>("CutIn/" + id + "/" + id + "_00") != null ? id : "";
    }

    public static Sprite Icon(string id, int frame = -1)
    {
        Sprite[] f = SkillFx.Frames(id);
        if (f == null) return null;
        return f[frame < 0 ? f.Length / 2 : Mathf.Clamp(frame, 0, f.Length - 1)];
    }
}

// 프레임 한 번 재생 (따라다니기 · 날아가기 지원) → 끝나면 지워짐
public class KnightFxAnim : MonoBehaviour
{
    private Sprite[] frames;
    private float duration, t;
    private Transform follow;
    private Vector3 offset;
    private SpriteRenderer sr;
    private Color color;
    public Vector2 velocity;
    public float spin;
    public bool loop;
    public float life = -1f; // loop일 때 사라지는 시간

    public void Begin(Sprite[] f, float d, Transform followTarget, Color c)
    {
        frames = f;
        duration = Mathf.Max(0.02f, d);
        follow = followTarget;
        color = c;
        sr = GetComponent<SpriteRenderer>();
        if (follow != null) offset = transform.position - follow.position;
    }

    private void Update()
    {
        t += Time.deltaTime;
        if (follow != null) transform.position = follow.position + offset;
        else if (velocity != Vector2.zero) transform.position += (Vector3)(velocity * Time.deltaTime);
        if (spin != 0f) transform.Rotate(0f, 0f, spin * Time.deltaTime);

        float k = t / duration;
        if (loop)
        {
            int i = Mathf.FloorToInt(k * frames.Length) % frames.Length;
            sr.sprite = frames[i];
            if (life > 0f && t >= life) Destroy(gameObject);
            return;
        }
        if (k >= 1f) { Destroy(gameObject); return; }
        sr.sprite = frames[Mathf.Min(frames.Length - 1, Mathf.FloorToInt(k * frames.Length))];
        if (k > 0.7f) sr.color = new Color(color.r, color.g, color.b, color.a * (1f - (k - 0.7f) / 0.3f));
    }
}

// 기사 스킬 공통 (키 · 쿨타임 · 하단 칸 표시는 ArcherSkillBase 그대로)
public abstract class KnightSkillBase : ArcherSkillBase, IKnightSkill
{
    [Header("기사")]
    [SerializeField] protected int tier = 1;
    [SerializeField] protected KnightBranch branch = KnightBranch.None;

    public int KnightTier => tier;
    public KnightBranch KnightBranch => branch;
    public abstract string DisplayName { get; }
    public abstract string Description { get; }

    public void Configure(int newTier, KnightBranch newBranch, KeyCode newKey, float newCooldown, Sprite icon)
    {
        tier = newTier;
        branch = newBranch;
        Setup(newKey, newCooldown, null, icon);
        OnConfigured();
    }

    protected virtual void OnConfigured() { }

    protected PlayerAttackVisual Visual => GetComponentInParent<PlayerAttackVisual>();
    protected void Pose(Vector2 dir) { PlayerAttackVisual v = Visual; if (v != null) v.PlayAttack(dir); }
}

// 팀 AutoAttack이 휘두를 때를 알아냄 (휘두르면 effectTimer가 다시 채워짐) → KnightUtil.BasicSwing
public class KnightSwingWatcher : MonoBehaviour
{
    private static readonly System.Reflection.FieldInfo EffectTimer =
        typeof(AutoAttack).GetField("effectTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private AutoAttack[] attacks;
    private float[] last;

    private void LateUpdate()
    {
        if (EffectTimer == null) return;
        if (attacks == null || attacks.Length == 0) { attacks = GetComponentsInChildren<AutoAttack>(true); last = new float[attacks.Length]; }
        for (int i = 0; i < attacks.Length; i++)
        {
            AutoAttack a = attacks[i];
            if (a == null || !a.isActiveAndEnabled) continue;
            float v = (float)EffectTimer.GetValue(a);
            if (v > last[i] + 0.001f) KnightUtil.RaiseSwing();
            last[i] = v;
        }
    }
}

// 하늘에서 내리꽂는 기둥 (빛 / 속성). 바닥 기준으로 세워지고, 커졌다가 사라짐
public class KnightPillar : MonoBehaviour
{
    private SpriteRenderer sr;
    private Sprite[] frames;
    private float life, t, width;
    private Color color;

    public static KnightPillar Make(Vector2 ground, float height, float width, float life, Color color)
    {
        Sprite[] f = SkillFx.Frames("light_pillar");
        var go = new GameObject("Pillar");
        go.transform.position = ground;
        KnightPillar p = go.AddComponent<KnightPillar>();
        p.sr = go.AddComponent<SpriteRenderer>();
        p.frames = f;
        p.sr.sprite = f != null ? f[0] : SkillUtil.CircleSprite();
        p.sr.sortingOrder = 66;
        p.sr.color = color;
        p.color = color; p.life = life; p.width = width;
        Vector2 size = p.sr.sprite.bounds.size;
        go.transform.localScale = new Vector3(0.01f, height / Mathf.Max(0.01f, size.y), 1f);
        go.transform.position = ground + Vector2.up * height * 0.5f; // 바닥에 서게
        p.baseScaleX = width / Mathf.Max(0.01f, size.x);
        return p;
    }

    private float baseScaleX;

    private void Update()
    {
        t += Time.deltaTime;
        if (frames != null) sr.sprite = frames[Mathf.FloorToInt(t * 16f) % frames.Length];
        float grow = Mathf.Clamp01(t / 0.12f);
        float fade = Mathf.Clamp01((life - t) / 0.25f);
        Vector3 s = transform.localScale;
        s.x = baseScaleX * grow * (0.6f + 0.4f * fade);
        transform.localScale = s;
        sr.color = new Color(color.r, color.g, color.b, color.a * fade);
        if (t >= life) Destroy(gameObject);
    }
}
