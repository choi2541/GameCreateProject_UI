using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 3·4차 버서커 (피의 신전). 검은 아델처럼: 등 뒤에 떠 있는 검들이 알아서 적을 베고, 스킬로 늘리고, 오리진으로 전부 날려 터뜨림.
//   패시브 피의 광기 · Z 피의 강타 · X 피의 칼날(검 3 → 6) · C 혈월 베기 · SHIFT 핏자국
//   4차 Ctrl+X 검의 연꽃 (검 12개를 뿜어 적을 하나씩, 남은 검은 머물며 사냥) · Ctrl+C 오리진: 천검 난무 (모든 검이 적에게 달려들어 회전하다 폭발)

// [패시브] 피의 광기
//   체력이 낮을수록 공격력 ↑, 처치할 때마다 체력 조금 회복
//   등 뒤에 검이 최대 3개 떠 있고 (검 게이지가 차면 하나씩 생김), 가만히 있는 검은 가까운 적을 알아서 벰
// 버서커 이펙트 그림 (Resources/SkillFx/bsk_*) : 있으면 그림, 없으면 예전 이펙트
public static class BskFx
{
    public static bool Has(string id) => SkillFx.Frames(id) != null;
    public static KnightFxAnim Play(string id, Vector2 pos, float height, float duration, float rotation = 0f, Transform follow = null, int order = 62)
        => Has(id) ? KnightUtil.Fx(id, pos, height, duration, rotation, Color.white, false, follow, order) : null;
}

public class BloodMoonPassive : MonoBehaviour, IKnightSkill
{
    [Tooltip("체력이 0에 가까울 때 피해 +이만큼 (0.8 = +80%)")]
    [SerializeField, Range(0f, 3f)] private float lowHealthBonus = 0.8f;
    [Tooltip("처치 몇 번마다 체력 1 회복")]
    [SerializeField, Min(1)] private int killsPerHeal = 4;
    [Tooltip("평소 최대 검 수")]
    [SerializeField, Range(1, 8)] private int baseBlades = 3;
    [Tooltip("검 하나가 다시 생기는 시간 (초)")]
    [SerializeField, Min(0.2f)] private float regenSeconds = 2.5f;
    [Tooltip("검 하나가 다시 베러 가는 간격 (초)")]
    [SerializeField, Min(0.2f)] private float strikeInterval = 1.2f;
    [SerializeField, Min(1)] private int strikeDamage = 8;
    [SerializeField, Min(1f)] private float strikeRange = 5.5f;

    public int KnightTier => 3;
    public KnightBranch KnightBranch => KnightBranch.Berserker;

    public static BloodMoonPassive Instance { get; private set; }

    private PlayerHealth health;
    private GameSession session;
    private int kills;
    private readonly List<FloatingBlade> live = new List<FloatingBlade>();
    private int bonusBlades;   // 피의 칼날 동안 추가 검
    private float regen, strikeTimer;
    private int strikeIndex;

    // 4차 검의 연꽃으로 뽑은 검: 몇 초 동안 주위를 돌며 다가오는 적을 사냥 → 오리진 때 같이 날아감
    private readonly List<FloatingBlade> summoned = new List<FloatingBlade>();
    private readonly List<float> summonedUntil = new List<float>();
    private float summonSpin;
    public int SummonedCount => summoned.Count;

    public int Count => live.Count;
    public int MaxBlades => baseBlades + bonusBlades;
    public float Gauge => live.Count >= MaxBlades ? 1f : Mathf.Clamp01(regen / regenSeconds); // (HUD에 쓸 수 있게)

    private void OnEnable()
    {
        Instance = this;
        health = GetComponentInParent<PlayerHealth>();
        session = GameSession.Instance;
        if (session != null) session.KillRegistered += OnKill;
    }

    private void OnDisable()
    {
        if (Instance == this) Instance = null;
        if (session != null) session.KillRegistered -= OnKill;
        KnightUtil.DamageMultiplier = 1f;
        if (aura3 != null) { Destroy(aura3); aura3 = null; }
        foreach (FloatingBlade b in live) if (b != null) Destroy(b.gameObject);
        live.Clear();
        foreach (FloatingBlade b in summoned) if (b != null) Destroy(b.gameObject);
        summoned.Clear(); summonedUntil.Clear();
        bonusBlades = 0;
    }

    private void OnKill()
    {
        if (this == null) return;
        if (++kills % killsPerHeal == 0) DamageTracker.HealPlayer(1);
    }

    // 피의 칼날: 검을 바로 채우고 추가 검까지 꺼냄
    public void SetBonus(int extra, bool fillNow)
    {
        bonusBlades = Mathf.Max(0, extra);
        if (fillNow) while (live.Count < MaxBlades) Spawn();
        while (live.Count > MaxBlades) { Destroy(live[live.Count - 1].gameObject); live.RemoveAt(live.Count - 1); }
    }

    // 오리진: 떠 있는 검을 전부 가져감 (가져간 검은 이 패시브가 더는 관리하지 않음)
    public List<FloatingBlade> TakeAll()
    {
        var all = new List<FloatingBlade>(live);
        all.AddRange(summoned);
        live.Clear();
        summoned.Clear(); summonedUntil.Clear();
        regen = 0f;
        return all;
    }

    // 뽑은 검을 맡김: life초 동안 주위를 돌며 다가오는 적을 벰
    public void AddSummoned(FloatingBlade b, float life)
    {
        if (b == null) return;
        summoned.Add(b);
        summonedUntil.Add(Time.time + life);
    }

    [Tooltip("뽑은 검이 다시 베러 가는 간격 / 피해 / 사냥 거리")]
    [SerializeField, Min(0.1f)] private float summonInterval = 0.45f;
    [SerializeField, Min(1)] private int summonDamage = 12;
    [SerializeField, Min(1f)] private float summonRange = 7f;

    private void UpdateSummoned()
    {
        summonSpin += Time.deltaTime * 90f;
        for (int i = summoned.Count - 1; i >= 0; i--)
        {
            FloatingBlade b = summoned[i];
            if (b == null) { summoned.RemoveAt(i); summonedUntil.RemoveAt(i); continue; }
            if (Time.time >= summonedUntil[i] && !b.Busy)
            {
                SkillFx.Burst(b.transform.position, 0.1f, 0.8f, new Color(1f, 0.25f, 0.3f, 0.5f), 0.2f, true);
                Destroy(b.gameObject);
                summoned.RemoveAt(i); summonedUntil.RemoveAt(i);
            }
        }
        var taken = new HashSet<EnemyHealth>();
        for (int i = 0; i < summoned.Count; i++)
        {
            FloatingBlade b = summoned[i];
            float a = (summonSpin + i * 360f / Mathf.Max(1, summoned.Count)) * Mathf.Deg2Rad;
            b.home = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f) * 1.9f;
            b.faceAngle = a * Mathf.Rad2Deg;
            if (b.Busy || !b.ReadyToHunt(summonInterval)) continue;
            // 다른 검이 노리지 않는 가장 가까운 적
            EnemyHealth best = null; float bestD = summonRange;
            foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
            {
                if (e == null || e.IsDead || !e.isActiveAndEnabled || taken.Contains(e)) continue;
                float d = Vector2.Distance(e.transform.position, transform.position);
                if (d < bestD) { bestD = d; best = e; }
            }
            if (best != null) { taken.Add(best); b.Launch(best, summonDamage); }
        }
    }

    private void Spawn()
    {
        FloatingBlade b = FloatingBlade.Make(transform);
        live.Add(b);
        SkillFx.Burst(b.transform.position, 0.1f, 0.7f, new Color(1f, 0.25f, 0.3f, 0.6f), 0.2f, true);
    }

    // 3차 버서커: 몸 전체를 감싸는 붉은 오러 (Resources/SkillFx/bsk_aura)
    //   4차(천검 난무)를 배우면 이 오러는 꺼지고, 양옆에서 솟는 붉은 불꽃(bsk_aura3)으로 바뀜
    private GameObject aura3;
    private Vector2 Origin3 => transform.position;
    private void UpdateAura3()
    {
        BerserkerOrigin o = GetComponent<BerserkerOrigin>();
        bool fourth = o != null && o.isActiveAndEnabled;
        if (fourth) { if (aura3 != null) { Destroy(aura3); aura3 = null; } return; }
        if (aura3 != null || !BskFx.Has("bsk_aura")) return;
        KnightFxAnim a = BskFx.Play("bsk_aura", Origin3 + new Vector2(0f, 0.35f), 1.9f, 0.6f, 0f, transform, 59);
        if (a != null) { a.loop = true; aura3 = a.gameObject; SbFx.Behind(a, transform, -1); }
    }

    private void Update()
    {
        UpdateAura3();
        float hp = health != null && health.MaxHealth > 0 ? (float)health.CurrentHealth / health.MaxHealth : 1f;
        KnightUtil.DamageMultiplier = 1f + (1f - Mathf.Clamp01(hp)) * lowHealthBonus;

        for (int i = live.Count - 1; i >= 0; i--) if (live[i] == null) live.RemoveAt(i);
        UpdateSummoned();

        // 검 게이지: 차면 검 하나 생김
        if (live.Count < MaxBlades)
        {
            regen += Time.deltaTime;
            if (regen >= regenSeconds) { regen = 0f; Spawn(); }
        }
        else regen = 0f;

        // 등 뒤에 부채처럼
        for (int i = 0; i < live.Count; i++)
        {
            float k = live.Count == 1 ? 0f : i / (live.Count - 1f) - 0.5f;
            float wide = 0.9f + live.Count * 0.12f;
            live[i].home = new Vector2(k * wide, 1.0f - Mathf.Abs(k) * 0.45f);
            live[i].faceAngle = 90f - k * 50f;
        }

        // 가만히 있는 검이 돌아가며 가까운 적을 벰
        strikeTimer -= Time.deltaTime;
        if (strikeTimer <= 0f && live.Count > 0)
        {
            strikeTimer = strikeInterval / live.Count;
            for (int n = 0; n < live.Count; n++)
            {
                FloatingBlade b = live[(strikeIndex + n) % live.Count];
                if (b == null || b.Busy) continue;
                EnemyHealth t = SkillUtil.Nearest(SkillUtil.EnemyContainer(null), transform.position, strikeRange);
                if (t != null) b.Launch(t, strikeDamage);
                strikeIndex = (strikeIndex + n + 1) % Mathf.Max(1, live.Count);
                break;
            }
        }
    }
}

// 떠다니는 검 하나
//   평소: 주인 등 뒤 제자리 / Launch: 적에게 날아가 베고 돌아옴 / Origin: 적에게 달려들어 주위를 돌다 폭발 후 사라짐
public class FloatingBlade : MonoBehaviour
{
    public Vector2 home;
    public float faceAngle = 90f;
    private Transform owner;
    private EnemyHealth target;
    private int damage;
    private bool flying, returning, origin;
    private SpriteRenderer sr;

    public bool Busy => flying || returning || origin;
    private float lastLaunch = -99f;
    public bool ReadyToHunt(float interval) => Time.time - lastLaunch >= interval;

    public static FloatingBlade Make(Transform owner)
    {
        var go = new GameObject("BerserkerBlade");
        FloatingBlade b = go.AddComponent<FloatingBlade>();
        b.owner = owner;
        b.sr = go.AddComponent<SpriteRenderer>();
        Sprite[] f = SkillFx.Frames("ghost_sword");
        b.sr.sprite = f != null ? f[0] : SkillUtil.ArrowSprite();
        b.sr.color = new Color(1f, 0.35f, 0.4f, 0.95f);
        b.sr.sortingOrder = 61;
        float h = 0.8f / Mathf.Max(0.01f, b.sr.sprite.bounds.size.y);
        go.transform.localScale = new Vector3(h, h, 1f);
        go.transform.position = owner.position + Vector3.up;
        return b;
    }

    public void Launch(EnemyHealth e, int dmg)
    {
        if (e == null || origin) return;
        target = e; damage = dmg; flying = true; returning = false;
        lastLaunch = Time.time;
    }

    // 오리진: 적에게 달려들어 spin초 동안 돌며 베다가 폭발
    public void Origin(EnemyHealth e, float delay, float spin, int tickDamage, int blastDamage, float blastRadius)
    {
        origin = true; flying = false; returning = false;
        StartCoroutine(OriginRun(e, delay, spin, tickDamage, blastDamage, blastRadius));
    }

    private IEnumerator OriginRun(EnemyHealth e, float delay, float spin, int tickDamage, int blastDamage, float blastRadius)
    {
        Vector2 spot = e != null ? (Vector2)e.transform.position : (Vector2)transform.position;
        // 잠깐 위로 솟았다가
        float t = 0f;
        Vector2 start = transform.position;
        while (t < delay)
        {
            t += Time.deltaTime;
            transform.position = start + Vector2.up * Mathf.Sin(Mathf.Clamp01(t / delay) * Mathf.PI * 0.5f) * 0.8f;
            yield return null;
        }
        // 달려듦
        while (true)
        {
            if (e != null && !e.IsDead && e.isActiveAndEnabled) spot = e.transform.position;
            Vector2 pos = Vector2.MoveTowards(transform.position, spot, 26f * Time.deltaTime);
            Face(spot - (Vector2)transform.position);
            transform.position = pos;
            if (Vector2.Distance(pos, spot) < 0.2f) break;
            yield return null;
        }
        // 주위를 돌며 벰
        t = 0f;
        float tick = 0f, ang = Random.Range(0f, 360f);
        while (t < spin)
        {
            t += Time.deltaTime;
            if (e != null && !e.IsDead && e.isActiveAndEnabled) spot = e.transform.position;
            ang += 900f * Time.deltaTime;
            Vector2 d = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
            transform.position = spot + d * 0.7f;
            transform.rotation = Quaternion.Euler(0f, 0f, ang); // 날이 바깥을 향해 돌게
            tick -= Time.deltaTime;
            if (tick <= 0f) { tick = 0.15f; KnightUtil.Circle(spot, 0.9f, tickDamage); }
            yield return null;
        }
        // 펑
        SkillFx.Burst(spot, 0.3f, blastRadius * 2f, new Color(0.95f, 0.1f, 0.2f, 0.65f), 0.3f, true);
        if (BskFx.Play("bsk_burst", spot, blastRadius * 1.6f, 0.5f) == null)
            KnightUtil.Fx("blood_spike", spot + new Vector2(0f, 0.4f), 1.4f, 0.4f, 0f, Color.white);
        KnightUtil.Circle(spot, blastRadius, blastDamage, null, 2.5f, 1.5f);
        Destroy(gameObject);
    }

    private void Update()
    {
        if (owner == null) { Destroy(gameObject); return; }
        if (origin) return;
        Vector2 rest = (Vector2)owner.position + home;
        Vector2 pos = transform.position;

        if (flying)
        {
            if (target == null || target.IsDead || !target.isActiveAndEnabled) { flying = false; returning = true; }
            else
            {
                Vector2 to = target.transform.position;
                pos = Vector2.MoveTowards(pos, to, 24f * Time.deltaTime);
                Face(to - (Vector2)transform.position);
                transform.position = pos;
                if (Vector2.Distance(pos, to) < 0.25f)
                {
                    KnightUtil.Strike(target, KnightUtil.Damage(damage));
                    SkillFx.Burst(to, 0.15f, 0.8f, new Color(1f, 0.3f, 0.35f, 0.7f), 0.15f, true);
                    flying = false; returning = true;
                }
            }
            return;
        }
        if (returning)
        {
            pos = Vector2.MoveTowards(pos, rest, 20f * Time.deltaTime);
            Face(rest - (Vector2)transform.position);
            transform.position = pos;
            if (Vector2.Distance(pos, rest) < 0.15f) returning = false;
            return;
        }

        transform.position = Vector2.Lerp(pos, rest, 14f * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, 0f, faceAngle - 90f); // 그림이 위를 향함
    }

    private void Face(Vector2 d)
    {
        if (d.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Euler(0f, 0f, KnightUtil.Angle(d) - 90f);
    }
}

// [Z] 피의 강타 : 땅을 내리찍고 주변에 핏빛 가시가 두 겹으로 솟음
public class BerserkerBloodSlam : KnightSkillBase
{
    [SerializeField, Min(1)] private int slamDamage = 20;
    [SerializeField, Min(1)] private int spikeDamage = 12;

    public override string DisplayName => "피의 강타";
    public override string Description => "땅을 내리찍어 주변에 핏빛 가시를 두 겹으로 솟구치게 합니다.";

    protected override bool Cast()
    {
        Pose(AimDirection());
        StartCoroutine(Run(Origin));
        return true;
    }

    private IEnumerator Run(Vector2 c)
    {
        yield return KnightUtil.Hop(transform, 0.18f, 0.5f);
        KnightUtil.Fx("knight_shock", c, 3.4f, 0.4f, 0f, new Color(1f, 0.55f, 0.55f));
        SkillFx.Burst(c, 0.4f, 3.6f, new Color(0.8f, 0.05f, 0.1f, 0.45f), 0.3f);
        KnightUtil.Circle(c, 1.7f, slamDamage, null, 3f);
        var hit = new HashSet<EnemyHealth>();
        int[] counts = { 8, 13 };
        float[] radii = { 1.9f, 3.3f };
        for (int ring = 0; ring < 2; ring++)
        {
            yield return new WaitForSeconds(0.12f);
            hit.Clear();
            for (int i = 0; i < counts[ring]; i++)
            {
                float a = (i + ring * 0.5f) * Mathf.PI * 2f / counts[ring];
                Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radii[ring];
                if (BskFx.Play("bsk_rise", p + new Vector2(0f, 0.45f), 1.3f, 0.45f) == null)
                    KnightUtil.Fx("blood_spike", p + new Vector2(0f, 0.35f), 1.2f, 0.4f, 0f, Color.white);
                KnightUtil.Circle(p, 0.75f, spikeDamage, hit);
            }
        }
    }
}

// [X] 피의 칼날 : 10초 동안 떠 있는 검이 3개 → 6개 (바로 채워짐) + 쿨타임 -30% + 준 피해의 4% 흡혈
public class BerserkerFrenzy : KnightSkillBase
{
    [SerializeField, Min(1f)] private float seconds = 10f;
    [SerializeField, Range(0, 8)] private int extraBlades = 3;
    [SerializeField, Range(0f, 0.9f)] private float cooldownCut = 0.3f;
    [SerializeField, Range(0f, 0.5f)] private float lifesteal = 0.04f;

    public override string DisplayName => "피의 칼날";
    public override string Description => "10초 동안 떠 있는 검이 6개로 늘어나고, 쿨타임이 줄고, 준 피해 일부를 흡혈합니다.";

    private bool active;
    private float appliedCut = 1f;
    private SpriteRenderer aura;

    protected override bool Cast()
    {
        if (active || BloodMoonPassive.Instance == null) return false;
        StartCoroutine(Run());
        return true;
    }

    private IEnumerator Run()
    {
        active = true;
        BloodMoonPassive.Instance.SetBonus(extraBlades, true);
        appliedCut = 1f - cooldownCut;
        SkillModifiers.CooldownMultiplier *= appliedCut;
        KnightUtil.Lifesteal = lifesteal;
        SkillFx.Burst(Origin, 0.5f, 4f, new Color(1f, 0.15f, 0.2f, 0.6f), 0.35f, true);
        BskFx.Play("bsk_drain", Origin, 2.6f, 0.55f, 0f, transform, 63); // 피를 빨아들이는 소용돌이
        KnightLook.PlayPose(transform, "cast", 0.55f); // 검을 높이 드는 그림 (지금은 뒷모습만 있음)
        if (aura == null)
        {
            var go = new GameObject("FrenzyAura");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            go.transform.localScale = new Vector3(2.2f, 2.6f, 1f);
            aura = go.AddComponent<SpriteRenderer>();
            aura.sprite = SkillUtil.CircleSprite();
            aura.sortingOrder = 59;
        }
        aura.gameObject.SetActive(true);
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            aura.color = new Color(1f, 0.1f, 0.15f, 0.12f + 0.08f * Mathf.Sin(t * 8f));
            SbFx.BehindRenderer(aura, transform, -2); // 붉은 빛이 캐릭터를 덮지 않게
            yield return null;
        }
        End();
    }

    private void End()
    {
        if (!active) return;
        active = false;
        if (BloodMoonPassive.Instance != null) BloodMoonPassive.Instance.SetBonus(0, false);
        if (appliedCut > 0f) SkillModifiers.CooldownMultiplier /= appliedCut;
        appliedCut = 1f;
        KnightUtil.Lifesteal = 0f;
        if (aura != null) aura.gameObject.SetActive(false);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        End();
    }
}

// [C] 혈월 베기 : 체력 10%를 쓰고 반달 모양 붉은 검기. 맞힌 만큼 체력 회복
public class BloodMoonSlash : KnightSkillBase
{
    [SerializeField, Range(0f, 0.5f)] private float healthCost = 0.1f;
    [SerializeField, Min(1)] private int damage = 32;
    [SerializeField, Min(0)] private int healPerHit = 2;

    public override string DisplayName => "혈월 베기";
    public override string Description => "체력 10%를 쓰고 반달 모양 붉은 검기를 날립니다. 맞힌 만큼 체력을 회복합니다.";

    protected override bool Cast()
    {
        PlayerHealth h = GetComponentInParent<PlayerHealth>();
        int cost = 0;
        if (h != null && h.MaxHealth > 0)
        {
            cost = Mathf.Max(1, Mathf.RoundToInt(h.MaxHealth * healthCost));
            cost = Mathf.Min(cost, h.CurrentHealth - 1); // 이걸로 죽지는 않음
            if (cost > 0) KnightHealth.Spend(h, cost);
        }
        Vector2 aim = AimDirection();
        Pose(aim);
        SkillFx.Burst(Origin, 0.3f, 2.2f, new Color(0.9f, 0.05f, 0.15f, 0.5f), 0.25f, true);
        BskFx.Play("bsk_crescent", Origin + aim.normalized * 1.1f, 2.6f, 0.35f, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg); // 반달 검기 (그림은 오른쪽으로 휘어 있음)
        KnightWaveShot s = KnightWaveShot.Spawn(Origin, aim, 13f, 10f, damage, 3.2f, new Color(1f, 0.35f, 0.4f, 0.9f)); // 밝은 혈색 (흰 그림에 색을 입힘)
        s.healPerHit = healPerHit;
        s.healLeft = Mathf.Max(4, Mathf.RoundToInt(cost * 1.5f));
        return true;
    }
}


// [SHIFT] 핏자국 : 대쉬한 길에 피 웅덩이 → 위를 지나는 적이 느려지고 피해
public class BloodTrailDash : DashAddon, IKnightSkill
{
    [SerializeField, Min(0.2f)] private float spacing = 0.9f;
    [SerializeField, Min(0.2f)] private float radius = 0.85f;
    [SerializeField, Min(0.5f)] private float seconds = 3f;
    [SerializeField, Min(1)] private int damage = 4;

    public int KnightTier => 3;
    public KnightBranch KnightBranch => KnightBranch.Berserker;
    private float carried;

    protected override void OnDashStart(Vector2 direction, Vector2 from) { carried = spacing; }

    protected override void OnDashTick(Vector2 from, Vector2 to)
    {
        float len = Vector2.Distance(from, to);
        if (len < 0.0001f) return;
        carried += len;
        while (carried >= spacing)
        {
            carried -= spacing;
            Vector2 p = Vector2.Lerp(to, from, Mathf.Clamp01(carried / len));
            BloodPool.Make(p, radius, seconds, damage);
        }
    }
}

// 피 웅덩이: 잠깐 남아서 닿은 적을 느리게 하고 조금씩 피해
public class BloodPool : MonoBehaviour
{
    private float radius, life, tick, age, total;
    private int damage;
    private SpriteRenderer sr;
    private Sprite[] art; // bsk_pool 그림 (있으면)

    public static void Make(Vector2 at, float radius, float seconds, int damage)
    {
        var go = new GameObject("BloodPool");
        go.transform.position = at;
        go.transform.localScale = new Vector3(radius * 2f, radius * 1.2f, 1f);
        BloodPool p = go.AddComponent<BloodPool>();
        p.radius = radius; p.life = seconds; p.damage = damage;
        p.sr = go.AddComponent<SpriteRenderer>();
        p.sr.sprite = SkillUtil.CircleSprite();
        p.sr.sortingOrder = -1;
        p.sr.color = new Color(0.55f, 0.02f, 0.08f, 0.6f);
        p.total = seconds;
        p.art = SkillFx.Frames("bsk_pool");
        if (p.art != null)
        {
            p.sr.sprite = p.art[0];
            p.sr.color = Color.white;
            float w = Mathf.Max(0.01f, p.art[0].bounds.size.x);
            go.transform.localScale = Vector3.one * (radius * 2.6f / w);
        }
    }

    private void Update()
    {
        life -= Time.deltaTime;
        age += Time.deltaTime;
        if (life <= 0f) { Destroy(gameObject); return; }
        if (art != null)
        {
            // 0: 번지기 → 1·2·3 반복(부글부글) → 마지막 0.4초 4번 그림으로 사라짐
            int i = age < 0.15f ? 0 : life < 0.4f ? 4 : 1 + Mathf.FloorToInt(age * 6f) % 3;
            sr.sprite = art[Mathf.Min(i, art.Length - 1)];
            if (life < 0.4f) sr.color = new Color(1f, 1f, 1f, life / 0.4f);
        }
        else if (life < 0.5f) sr.color = new Color(0.55f, 0.02f, 0.08f, 0.6f * life / 0.5f);
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.4f;
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
        {
            if (e == null || e.IsDead || !e.isActiveAndEnabled) continue;
            if (Vector2.Distance(e.transform.position, transform.position) > radius + SkillUtil.EnemyRadius) continue;
            KnightSlow.Apply(e, 0.55f, 0.6f);
            KnightUtil.Strike(e, KnightUtil.Damage(damage));
        }
    }
}

// 체력을 비용으로 쓰기 (팀 PlayerHealth의 현재 체력을 직접 줄임. 피격 판정·무적·방어력은 안 거침)
public static class KnightHealth
{
    private static readonly System.Reflection.FieldInfo CurrentField =
        typeof(PlayerHealth).GetField("currentHealth", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

    public static void Spend(PlayerHealth h, int amount)
    {
        if (h == null || amount <= 0 || CurrentField == null) return;
        int now = (int)CurrentField.GetValue(h);
        CurrentField.SetValue(h, Mathf.Max(1, now - amount));
        // 체력바가 이벤트로 갱신되는 경우 대비: 0 회복을 한 번 시도 (TryHeal이 변경 알림을 냄)
        h.TryHeal(0);
    }
}


// ───────── 4차 버서커 (Ctrl+X / Ctrl+C) ─────────

// [Ctrl+X] 검의 연꽃 : 검 12개를 사방으로 뿜어냄 → 검마다 다른 적에게 달려들어 처치
//   남은 검은 8초 동안 주위를 돌며 다가오는 적을 계속 벰. 그동안 Ctrl+C 오리진을 쓰면 이 검들도 전부 같이 날아감
public class BerserkerDeathLotus : FourthJobSkill, IKnightSkill
{
    [SerializeField, Range(3, 30)] private int blades = 12;
    [SerializeField, Min(1)] private int damage = 16;
    [SerializeField, Min(1f)] private float stay = 8f;
    [SerializeField, Min(1f)] private float range = 9f;

    public int KnightTier => 4;
    public KnightBranch KnightBranch => KnightBranch.Berserker;
    public override ArcherBranch Branch => ArcherBranch.Shadow; // (4차 칸 색깔용)
    public override string DisplayName => "검의 연꽃";
    public override string Description => "검 12개를 사방으로 뿜어 적을 하나씩 베고, 남은 검은 8초 동안 머물며 다가오는 적을 벱니다. 오리진 때 같이 날아갑니다.";

    protected override void Awake()
    {
        base.Awake();
        key = KeyCode.X; maxCharges = 2; chargeSeconds = 25f; cutInId = KnightUtil.CutIn("berserker_ascent"); // 그림(Resources/CutIn/berserker_ascent/) 있으면 궁수처럼 컷인
        if (icon == null) icon = KnightUtil.Icon("ghost_sword", 0);
    }

    protected override IEnumerator Execute()
    {
        BloodMoonPassive p = BloodMoonPassive.Instance;
        var list = new List<EnemyHealth>();
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(Enemies))
            if (e != null && !e.IsDead && e.isActiveAndEnabled && Vector2.Distance(e.transform.position, Origin) <= range) list.Add(e);
        Vector2 o = Origin;
        list.Sort((x, y) => Vector2.Distance(x.transform.position, o).CompareTo(Vector2.Distance(y.transform.position, o)));

        SkillFx.Burst(o, 0.4f, 4.5f, new Color(0.95f, 0.1f, 0.2f, 0.55f), 0.35f, true);
        BskFx.Play("bsk_burst", o, 4f, 0.6f); // 검이 둥글게 모였다가 터짐
        for (int i = 0; i < blades; i++)
        {
            FloatingBlade b = FloatingBlade.Make(transform);
            // 연꽃잎처럼 사방으로 퍼져 나옴
            float a = i * 360f / blades * Mathf.Deg2Rad;
            b.transform.position = o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.6f;
            if (i < list.Count) b.Launch(list[i], damage); // 검마다 다른 적
            if (p != null) p.AddSummoned(b, stay);
            else Destroy(b.gameObject, stay);
            if (i % 3 == 2) yield return null;
        }
        PlayImpact();
    }
}

// [Ctrl+C] 오리진 · 천검 난무 : 떠 있는 검 + 검의 연꽃으로 뽑아 둔 검이 전부(최소 6개) 적들에게 하나씩 달려들어 회전하며 베다가 펑 터짐.
//   검은 다 써서 사라지고, 패시브 게이지가 차면 다시 하나씩 생김
public class BerserkerOrigin : FourthJobSkill, IKnightSkill
{
    [SerializeField, Range(1, 16)] private int minBlades = 6;
    [SerializeField, Min(0.2f)] private float spinSeconds = 1.2f;
    [SerializeField, Min(1)] private int tickDamage = 10;
    [SerializeField, Min(1)] private int blastDamage = 60;
    [SerializeField, Min(0.5f)] private float blastRadius = 2f;
    [SerializeField, Min(1f)] private float range = 10f;

    public int KnightTier => 4;
    public KnightBranch KnightBranch => KnightBranch.Berserker;
    public override ArcherBranch Branch => ArcherBranch.Shadow;
    public override string DisplayName => "천검 난무";

    // 4차 버서커: 등 뒤 양옆에서 붉은 불꽃이 솟음 (Resources/SkillFx/bsk_aura3)
    private GameObject auraFx;
    protected override void Update()
    {
        base.Update();
        if (auraFx == null && BskFx.Has("bsk_aura3"))
        {
            KnightFxAnim a = BskFx.Play("bsk_aura3", (Vector2)transform.position + new Vector2(0f, 0.45f), 1.1f, 0.6f, 0f, transform, 59);
            if (a != null) { a.loop = true; auraFx = a.gameObject; SbFx.Behind(a, transform, -1); }
        }
    }
    protected override void OnDisable() { base.OnDisable(); if (auraFx != null) { Destroy(auraFx); auraFx = null; } }
    public override string Description => "모든 검이 적에게 하나씩 달려들어 회전하며 베다가 터집니다. 검은 다 쓰고, 패시브로 다시 생깁니다.";

    protected override void Awake()
    {
        base.Awake();
        key = KeyCode.C; maxCharges = 1; chargeSeconds = 45f; cutInId = KnightUtil.CutIn("berserker_origin"); // 그림(Resources/CutIn/berserker_origin/) 있으면 궁수처럼 컷인
        if (icon == null) icon = KnightUtil.Icon("ghost_sword", 0);
    }

    protected override IEnumerator Execute()
    {
        BloodMoonPassive p = BloodMoonPassive.Instance;
        List<FloatingBlade> blades = p != null ? p.TakeAll() : new List<FloatingBlade>();
        while (blades.Count < minBlades) blades.Add(FloatingBlade.Make(transform)); // 모자라면 새로 뽑아서

        // 적을 가까운 순으로, 검마다 다른 적 (적이 적으면 돌아가며)
        var list = new List<EnemyHealth>();
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(Enemies))
            if (e != null && !e.IsDead && e.isActiveAndEnabled && Vector2.Distance(e.transform.position, Origin) <= range) list.Add(e);
        Vector2 o = Origin;
        list.Sort((a, b) => Vector2.Distance(a.transform.position, o).CompareTo(Vector2.Distance(b.transform.position, o)));

        SkillFx.Burst(o, 0.5f, 5f, new Color(0.95f, 0.1f, 0.2f, 0.5f), 0.4f, true);
        for (int i = 0; i < blades.Count; i++)
        {
            FloatingBlade b = blades[i];
            if (b == null) continue;
            EnemyHealth e = list.Count > 0 ? list[i % list.Count] : null;
            if (e == null) // 적이 없으면 주변 아무 데나
            {
                Vector2 spot = o + Random.insideUnitCircle.normalized * 3f;
                b.transform.position = spot;
            }
            b.Origin(e, 0.15f + i * 0.04f, spinSeconds, tickDamage, blastDamage, blastRadius);
        }
        yield return new WaitForSeconds(0.3f + spinSeconds);
        PlayImpact();
    }
}
