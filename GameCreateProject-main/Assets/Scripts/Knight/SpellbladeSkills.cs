using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 3차 마검사 (정령의 신전). 속성(불·얼음·번개)에 따라 모든 공격에 효과가 붙음.

// 마검사 전용 이펙트 그림 (Resources/SkillFx/sb_*). 그림이 없으면 KnightUtil.Fx가 알아서 빛 원으로 대신함
public static class SbFx
{
    public static string Id(string kind, KnightElement e) =>
        kind + (e == KnightElement.Fire ? "_fire" : e == KnightElement.Ice ? "_ice" : "_bolt");

    // 그림에 이미 색이 있으니 흰색(원래 색 그대로)으로 재생
    public static KnightFxAnim Play(string id, Vector2 pos, float height, float duration, float rotation = 0f, Transform follow = null, int order = 62)
        => KnightUtil.Fx(id, pos, height, duration, rotation, Color.white, false, follow, order);

    // 이펙트를 플레이어 몸 그림 바로 뒤(offset<0)·앞(offset>0)에 그림. 같은 그리기 층(sorting layer)으로 맞춤
    public static void Behind(KnightFxAnim fx, Transform player, int offset)
    {
        if (fx == null) return;
        BehindRenderer(fx.GetComponent<SpriteRenderer>(), player, offset);
    }

    // 그림 하나(발밑 오러 등)를 몸 그림 바로 뒤에. 몸 그림의 그리기 층이 바뀔 수 있어서 매 프레임 불러도 됨
    public static void BehindRenderer(SpriteRenderer sr, Transform player, int offset)
    {
        if (sr == null || player == null) return;
        SpriteRenderer body = null;
        KnightLook look = player.GetComponentInParent<KnightLook>();
        if (look == null) look = player.GetComponentInChildren<KnightLook>();
        if (look != null) body = look.BodyRenderer;
        if (body == null)
            foreach (SpriteRenderer r in player.GetComponentsInChildren<SpriteRenderer>())
                if (r != sr && r.gameObject != sr.gameObject) { body = r; break; }
        if (body == null) return;
        sr.sortingLayerID = body.sortingLayerID;
        sr.sortingOrder = body.sortingOrder + offset;
    }
}

// [패시브] 정령의 검 : 지금 속성의 효과
//   불 = 피해 +20%, 맞은 적이 잠깐 불탐 / 얼음 = 맞은 적을 잠깐 얼림 / 번개 = 근처 적에게 번개가 튐
public class SpellbladePassive : MonoBehaviour, IKnightSkill
{
    [SerializeField, Range(0f, 1f)] private float fireBonus = 0.2f;
    [SerializeField, Range(0f, 1f)] private float burnPercent = 0.15f;
    [SerializeField, Range(0f, 1f)] private float freezeChance = 0.35f;
    [SerializeField, Min(0.05f)] private float freezeSeconds = 0.6f;
    [SerializeField, Range(0f, 1f)] private float chainChance = 0.3f;
    [SerializeField, Range(0f, 2f)] private float chainPercent = 0.5f;
    [SerializeField, Min(0.5f)] private float chainRange = 3f;

    public int KnightTier => 3;
    public KnightBranch KnightBranch => KnightBranch.Spellblade;

    public static KnightElement Element { get; private set; } = KnightElement.Fire;
    // 4차 삼원소 각성 중이면 불·얼음·번개 효과가 한꺼번에 붙음
    public static bool AllElements;
    public static event System.Action<KnightElement> ElementChanged;

    private SpriteRenderer aura;
    private readonly Dictionary<EnemyHealth, float> burnUntil = new Dictionary<EnemyHealth, float>();

    public static void SetElement(KnightElement e)
    {
        Element = e;
        ElementChanged?.Invoke(e);
    }

    // 기본 공격을 휘두를 때 속성 색 반달 검기 (Resources/SkillFx/sb_slash_fire|ice|bolt)
    private Vector2 slashDir = Vector2.right;
    private Vector3 slashLast;
    private void OnSwingSlash()
    {
        if (this == null || !isActiveAndEnabled) return;
        Vector2 o = transform.position;
        EnemyHealth t = SkillUtil.Nearest(SkillUtil.EnemyContainer(null), o, 3.5f);
        Vector2 dir = t != null ? ((Vector2)t.transform.position - o).normalized : slashDir;
        string id = SbFx.Id("sb_slash", Element);
        if (SkillFx.Frames(id) == null) id = "sb_slash";
        if (SkillFx.Frames(id) == null) return;
        KnightUtil.Fx(id, o + dir * 0.75f + new Vector2(0f, 0.2f), 1.3f, 0.28f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, Color.white, dir.x < 0f, transform, 63);
    }

    private void OnEnable()
    {
        KnightUtil.Hit += OnHit;
        KnightUtil.BasicSwing += OnSwingSlash;
        slashLast = transform.position;
        if (aura == null)
        {
            var go = new GameObject("SpellbladeAura");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            go.transform.localScale = new Vector3(1.7f, 0.7f, 1f);
            aura = go.AddComponent<SpriteRenderer>();
            aura.sprite = SkillUtil.CircleSprite();
            aura.sortingOrder = -1;
        }
        aura.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        KnightUtil.Hit -= OnHit;
        KnightUtil.BasicSwing -= OnSwingSlash;
        if (aura != null) aura.gameObject.SetActive(false);
        KnightUtil.DamageMultiplier = 1f;
    }

    private void Update()
    {
        Vector2 mv = transform.position - slashLast; slashLast = transform.position;
        if (mv.sqrMagnitude > 0.00001f) slashDir = mv.normalized;
        KnightUtil.DamageMultiplier = (Element == KnightElement.Fire || AllElements || SpellbladeSpiritKing.Empowered) ? 1f + fireBonus : 1f;
        if (aura != null)
        {
            // 발밑 속성 마법진 그림 (Resources/SkillFx/sb_floor_fire|ice|bolt) 있으면 그림, 없으면 색 원
            Sprite art = SkillFx.LoopFrame(SbFx.Id("sb_floor", Element), Time.time, 8f);
            if (art != null)
            {
                aura.sprite = art;
                aura.color = Color.white;
                float w = Mathf.Max(0.01f, art.bounds.size.x);
                aura.transform.localScale = Vector3.one * (1.9f / w);
            }
            else
            {
                if (aura.sprite != SkillUtil.CircleSprite()) { aura.sprite = SkillUtil.CircleSprite(); aura.transform.localScale = new Vector3(1.7f, 0.7f, 1f); }
                Color c = KnightUtil.ElementColor(Element);
                c.a = 0.22f + 0.1f * Mathf.Sin(Time.time * 5f);
                aura.color = c;
            }
            SbFx.BehindRenderer(aura, transform, -3); // 발밑 속성 빛이 캐릭터를 덮지 않게 (몸 뒤에)
        }
    }

    private void OnHit(EnemyHealth e, int damage)
    {
        if (this == null || e == null) return;
        if (KnightUtil.ForceElement.HasValue && !SpellbladeSpiritKing.Empowered) { ApplyElement(KnightUtil.ForceElement.Value, e, damage); return; }
        if (AllElements || SpellbladeSpiritKing.Empowered) // 정령왕이 있으면 세 원소 효과 전부
        {
            ApplyElement(KnightElement.Fire, e, damage);
            ApplyElement(KnightElement.Ice, e, damage);
            ApplyElement(KnightElement.Lightning, e, damage);
            return;
        }
        ApplyElement(Element, e, damage);
    }

    private void ApplyElement(KnightElement element, EnemyHealth e, int damage)
    {
        switch (element)
        {
            case KnightElement.Fire:
                if (!burnUntil.TryGetValue(e, out float until) || Time.time > until)
                {
                    burnUntil[e] = Time.time + 1.6f * GearEffects.ElementDurationMul;
                    if (burnUntil.Count > 300) burnUntil.Clear();
                    StartCoroutine(Burn(e, Mathf.Max(1, Mathf.RoundToInt(damage * burnPercent))));
                }
                break;
            case KnightElement.Ice:
                if (Random.value < freezeChance * (SpellbladeSpiritKing.Empowered ? 2f : 1f)) SkillStun.Apply(e, freezeSeconds * GearEffects.ElementDurationMul, KnightUtil.Ice);
                break;
            case KnightElement.Lightning:
                if (Random.value < chainChance * (SpellbladeSpiritKing.Empowered ? 2.5f : 1f)) Chain(e, Mathf.Max(1, Mathf.RoundToInt(damage * chainPercent)));
                break;
        }
    }

    private IEnumerator Burn(EnemyHealth e, int tick)
    {
        int ticks = Mathf.Max(3, Mathf.RoundToInt(3 * GearEffects.ElementDurationMul));
        for (int i = 0; i < ticks; i++)
        {
            yield return new WaitForSeconds(0.5f);
            if (e == null || e.IsDead || !e.isActiveAndEnabled) yield break;
            SkillFx.Burst(e.transform.position, 0.2f, 0.7f, new Color(1f, 0.5f, 0.15f, 0.7f), 0.25f);
            KnightUtil.Strike(e, tick, false);
        }
    }

    private void Chain(EnemyHealth from, int damage)
    {
        EnemyHealth best = null;
        float bestD = chainRange;
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
        {
            if (e == null || e == from || e.IsDead || !e.isActiveAndEnabled) continue;
            float d = Vector2.Distance(e.transform.position, from.transform.position);
            if (d < bestD) { bestD = d; best = e; }
        }
        if (best == null) return;
        JobTierUtil.FlashLine(from.transform.position, best.transform.position, KnightUtil.Bolt, 0.12f, 0.15f, true, 0.3f);
        KnightUtil.Strike(best, damage, false);
    }
}

// [SHIFT] 원소 질주 : 팀 대쉬에 붙음. 지나간 길에 지금 속성이 남음
//   불 = 불길 (닿은 적 피해) / 얼음 = 서리 (닿은 적 얼림) / 번개 = 지나간 길 옆 적들에게 번개
//   정령왕이 있으면: 지나간 길에 빛의 기둥이 줄줄이 + 끝난 자리에 빛·원소 기둥이 둥글게 쫙 (오리진처럼)
public class SpellbladeElementDash : DashAddon, IKnightSkill
{
    [SerializeField, Min(0.2f)] private float spacing = 0.9f;
    [SerializeField, Min(1)] private int damage = 12;

    public int KnightTier => 3;
    public KnightBranch KnightBranch => KnightBranch.Spellblade;
    private float carried;
    private readonly HashSet<EnemyHealth> hit = new HashSet<EnemyHealth>();

    private Vector2 dashDir = Vector2.right;
    protected override void OnDashStart(Vector2 direction, Vector2 from)
    {
        carried = spacing; hit.Clear();
        if (direction.sqrMagnitude > 0.0001f) dashDir = direction.normalized;
    }

    protected override void OnDashTick(Vector2 from, Vector2 to)
    {
        float len = Vector2.Distance(from, to);
        if (len < 0.0001f) return;
        carried += len;
        while (carried >= spacing)
        {
            carried -= spacing;
            Vector2 p = Vector2.Lerp(to, from, Mathf.Clamp01(carried / len));
            Drop(p);
        }
    }

    // 정령왕 강화: 대쉬가 끝난 자리에 오리진처럼 빛·원소 기둥이 둥글게 쫙 + 가운데 큰 빛 기둥
    protected override void OnDashEnd(Vector2 at, Vector2 from)
    {
        if (!SpellbladeSpiritKing.Empowered) return;
        KnightPillar.Make(at, 10f, 2.2f, 0.7f, new Color(1f, 0.97f, 0.8f));
        KnightUtil.Circle(at, 1.6f, damage * 3, null, 2f);
        for (int i = 0; i < 8; i++)
        {
            Vector2 p = at + SkillUtil.Rotate(Vector2.right, i * 45f) * 2.6f;
            bool light = i % 2 == 0;
            KnightElement el = (KnightElement)((i / 2) % 3);
            KnightPillar.Make(p, 9f, 1.3f, 0.7f, light ? new Color(1f, 0.97f, 0.8f) : KnightUtil.ElementColor(el));
            KnightUtil.ForceElement = light ? (KnightElement?)null : el;
            KnightUtil.Circle(p, 1.3f, damage * 2);
            KnightUtil.ForceElement = null;
        }
        SkillFx.Burst(at, 0.5f, 7f, new Color(1f, 1f, 0.9f, 0.5f), 0.4f, true);
    }

    private IEnumerator Linger(Vector2 p, KnightElement el)
    {
        Color c = KnightUtil.ElementColor(el);
        for (int i = 0; i < 2; i++)
        {
            yield return new WaitForSeconds(0.5f);
            SkillFx.Burst(p, 0.3f, 1.2f, new Color(c.r, c.g, c.b, 0.4f), 0.5f);
            KnightUtil.ForceElement = el;
            KnightUtil.Circle(p, 0.9f, Mathf.Max(1, damage / 2));
            KnightUtil.ForceElement = null;
        }
    }

    private void Drop(Vector2 p)
    {
        KnightElement el = SpellbladePassive.Element;
        Color c = KnightUtil.ElementColor(el);
        if (SpellbladeSpiritKing.Empowered)
        {
            KnightPillar.Make(p, 8f, 1.2f, 0.5f, new Color(1f, 0.97f, 0.8f));
            KnightUtil.Circle(p, 1.3f, damage * 2, hit);
            return;
        }
        SkillFx.Burst(p, 0.3f, 1.4f, new Color(c.r, c.g, c.b, 0.55f), 0.5f);
        SbFx.Play(SbFx.Id("sb_dash", el), p, 0.9f, 0.45f, KnightUtil.Angle(-dashDir)); // 그림의 머리가 왼쪽 → 진행 방향 반대로 꼬리
        if (GearEffects.ElementTrailLinger) StartCoroutine(Linger(p, el)); // 원소의 서약 장화: 길이 1초 더 남음
        KnightUtil.ForceElement = el;
        var got = new HashSet<EnemyHealth>();
        KnightUtil.Circle(p, el == KnightElement.Lightning ? 2.2f : 1f, damage, got);
        KnightUtil.ForceElement = null;
        if (el == KnightElement.Ice) foreach (EnemyHealth e in got) SkillStun.Apply(e, 0.6f, KnightUtil.Ice);
        if (el == KnightElement.Lightning)
            foreach (EnemyHealth e in got) JobTierUtil.FlashLine(p, e.transform.position, KnightUtil.Bolt, 0.1f, 0.12f, true, 0.3f);
    }
}

// [Z] 속성 바꾸기 : 불 → 얼음 → 번개 순서로 바꾸고, 그 속성으로 주변을 한 번 터뜨림
public class SpellbladeElementSwap : KnightSkillBase
{
    [SerializeField, Min(0.5f)] private float radius = 2.2f;
    [SerializeField, Min(1)] private int damage = 10;

    public override string DisplayName => "속성 변환";
    public override string Description => "불 → 얼음 → 번개 순서로 검의 속성을 바꾸고 주변을 터뜨립니다. (정령왕: 범위↑ + 원소 기둥 6개)";

    protected override bool Cast()
    {
        KnightElement next = (KnightElement)(((int)SpellbladePassive.Element + 1) % 3);
        SpellbladePassive.SetElement(next);
        Color c = KnightUtil.ElementColor(next);
        bool king = SpellbladeSpiritKing.Empowered;
        float r = king ? radius * 1.6f : radius;
        SkillFx.Burst(Origin, 0.4f, r * 2.2f, new Color(c.r, c.g, c.b, 0.55f), 0.3f, true);
        SbFx.Play(SbFx.Id("sb_boom", next), Origin, r * 2f, 0.4f, 0f, transform);
        SbFx.Play(SbFx.Id("sb_aura", next), Origin + new Vector2(0f, 0.2f), 1.6f, 0.5f, 0f, transform, 63); // 검에 속성이 깃듦
        KnightUtil.Circle(Origin, r, king ? damage * 2 : damage);
        if (king) // 정령왕 강화: 주위에 원소 기둥 6개
            for (int i = 0; i < 6; i++)
            {
                Vector2 p = Origin + SkillUtil.Rotate(Vector2.right, i * 60f) * (r + 0.6f);
                KnightPillar.Make(p, 7f, 1.1f, 0.6f, c);
                KnightUtil.ForceElement = next;
                KnightUtil.Circle(p, 1.1f, damage * 2);
                KnightUtil.ForceElement = null;
            }
        InventoryUI.ShowToast("속성: " + KnightUtil.ElementName(next), c);
        return true;
    }
}

// [X] 정령 참격 : 크게 한 바퀴 베고, Y자 세 방향으로 속성 검기를 날림
public class SpellbladeSlashY : KnightSkillBase
{
    [SerializeField, Min(0.5f)] private float radius = 3f;
    [SerializeField, Min(1)] private int spinDamage = 24;
    [SerializeField, Min(1)] private int waveDamage = 20;
    [Tooltip("켜면 Y자 대신 아무 세 방향")]
    [SerializeField] private bool randomDirections = false;

    public override string DisplayName => "정령 참격";
    public override string Description => "크게 한 바퀴 벤 뒤, Y자 세 방향으로 속성 검기를 날립니다. (정령왕: 6방향 + 원소 전부)";

    protected override bool Cast()
    {
        StartCoroutine(Run(AimDirection()));
        return true;
    }

    private IEnumerator Run(Vector2 aim)
    {
        Color c = KnightUtil.ElementColor(SpellbladePassive.Element);
        Pose(aim);
        SbFx.Play(SbFx.Id("sb_y", SpellbladePassive.Element), Origin, radius * 2.2f, 0.35f, KnightUtil.Angle(aim) - 90f, transform);
        SkillFx.Burst(Origin, 0.5f, radius * 2f, new Color(c.r, c.g, c.b, 0.35f), 0.3f);
        KnightUtil.Circle(Origin, radius, spinDamage, null, 3f);
        bool king = SpellbladeSpiritKing.Empowered;
        if (king) KnightPillar.Make(Origin, 9f, 2f, 0.6f, new Color(1f, 0.97f, 0.8f));
        yield return new WaitForSeconds(0.18f);
        int n = king ? 6 : 3; // 정령왕: Y자 3 → 육각 6방향, 원소도 제각각
        for (int i = 0; i < n; i++)
        {
            float a = randomDirections ? Random.Range(0f, 360f) : i * 360f / n;
            KnightElement el = king ? (KnightElement)(i % 3) : SpellbladePassive.Element;
            KnightWaveShot s = KnightWaveShot.Spawn(Origin, SkillUtil.Rotate(aim, a), 14f, king ? 11f : 9f, waveDamage, king ? 3f : 2.3f, KnightUtil.ElementColor(el));
            if (king) s.element = el;
        }
    }
}

// [C] 원소 폭발 : 속성에 따라 다름
//   불 = 목표 주변 연쇄 폭발 / 얼음 = 3초 동안 얼음 지대 (계속 피해 + 얼림) / 번개 = 화면 안 적 여럿에게 낙뢰
public class SpellbladeBurst : KnightSkillBase
{
    [SerializeField, Min(1)] private int fireDamage = 22;
    [SerializeField, Min(1)] private int iceDamage = 7;
    [SerializeField, Min(1)] private int boltDamage = 24;
    [SerializeField, Range(1, 20)] private int boltCount = 7;

    public override string DisplayName => "원소 폭발";
    public override string Description => "불: 연쇄 폭발 / 얼음: 얼음 지대 / 번개: 낙뢰 여러 개 (정령왕: 세 가지 한꺼번에)";

    protected override bool Cast()
    {
        EnemyHealth t = SkillUtil.Nearest(Enemies, Origin, aimRange);
        Vector2 target = t != null ? (Vector2)t.transform.position : Origin + LastMoveDirection.normalized * 3.5f;
        Pose(target - Origin);
        if (SpellbladeSpiritKing.Empowered) // 정령왕: 세 원소 폭발이 한꺼번에
        {
            StartCoroutine(Fire(target)); StartCoroutine(Ice(target)); StartCoroutine(Bolts());
            return true;
        }
        switch (SpellbladePassive.Element)
        {
            case KnightElement.Fire: StartCoroutine(Fire(target)); break;
            case KnightElement.Ice: StartCoroutine(Ice(target)); break;
            default: StartCoroutine(Bolts()); break;
        }
        return true;
    }

    private IEnumerator Fire(Vector2 center)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 p = center + Random.insideUnitCircle * 2f;
            SkillFx.Burst(p, 0.3f, 3.2f, new Color(1f, 0.45f, 0.1f, 0.75f), 0.3f);
            SbFx.Play("sb_boom_fire", p, 2.8f, 0.4f);
            KnightUtil.Circle(p, 1.6f, fireDamage, null, 2f);
            yield return new WaitForSeconds(0.1f);
        }
    }

    private IEnumerator Ice(Vector2 center)
    {
        const float radius = 3f;
        SkillFx.Burst(center, radius * 2f, radius * 2f, new Color(0.55f, 0.9f, 1f, 0.25f), 3f);
        SbFx.Play("sb_boom_ice", center, radius * 2.2f, 0.6f);
        for (float t = 0f; t < 3f; t += 0.5f)
        {
            SkillFx.Burst(center, 0.5f, radius * 2f, new Color(0.7f, 0.95f, 1f, 0.5f), 0.4f, true);
            var hit = new HashSet<EnemyHealth>();
            KnightUtil.Circle(center, radius, iceDamage, hit);
            foreach (EnemyHealth e in hit) SkillStun.Apply(e, 0.6f, KnightUtil.Ice);
            yield return new WaitForSeconds(0.5f);
        }
    }

    private IEnumerator Bolts()
    {
        List<EnemyHealth> targets = JobTierUtil.OnScreen(Enemies, Origin);
        int n = Mathf.Min(boltCount, targets.Count);
        for (int i = 0; i < n; i++)
        {
            EnemyHealth e = targets[i];
            if (e == null || e.IsDead) continue;
            Vector2 p = e.transform.position;
            JobTierUtil.FlashLine(p + new Vector2(Random.Range(-0.6f, 0.6f), 7f), p, KnightUtil.Bolt, 0.2f, 0.18f, true, 0.4f);
            SkillFx.Burst(p, 0.3f, 1.8f, new Color(1f, 0.95f, 0.5f, 0.7f), 0.2f);
            SbFx.Play("sb_boom_bolt", p, 2f, 0.35f);
            KnightUtil.Circle(p, 1f, boltDamage);
            yield return new WaitForSeconds(0.06f);
        }
    }
}


// ───────── 4차 마검사 (Ctrl+X / Ctrl+C) ─────────

// [4차 패시브] 검기 기본 공격 : 기본 공격을 휘두를 때마다 앞으로 지금 속성의 검기가 날아감
public class SpellbladeWaveBasic : MonoBehaviour, IKnightSkill
{
    [SerializeField, Min(1)] private int damage = 16;
    [SerializeField, Min(1f)] private float speed = 15f;
    [SerializeField, Min(1f)] private float range = 8f;
    [SerializeField, Min(0.3f)] private float size = 1.7f;
    [SerializeField, Min(1f)] private float aimRange = 9f;

    public int KnightTier => 4;
    public KnightBranch KnightBranch => KnightBranch.Spellblade;

    private Vector2 lastDir = Vector2.right;
    private Vector3 lastPos;

    private void OnEnable() { KnightUtil.BasicSwing += OnSwing; lastPos = transform.position; }
    private void OnDisable() { KnightUtil.BasicSwing -= OnSwing; }

    private void Update()
    {
        Vector2 moved = transform.position - lastPos;
        if (moved.sqrMagnitude > 0.00001f) lastDir = moved.normalized;
        lastPos = transform.position;
    }

    private void OnSwing()
    {
        if (this == null || !isActiveAndEnabled) return;
        Vector2 o = transform.position;
        EnemyHealth t = SkillUtil.Nearest(SkillUtil.EnemyContainer(null), o, aimRange);
        Vector2 dir = t != null ? ((Vector2)t.transform.position - o).normalized : lastDir;
        if (SpellbladeSpiritKing.Empowered) // 정령왕: 불·얼음·번개 검기 3줄기 부채꼴
        {
            for (int i = 0; i < 3; i++)
            {
                KnightElement e3 = (KnightElement)i;
                KnightWaveShot w = KnightWaveShot.Spawn(o, SkillUtil.Rotate(dir, (i - 1) * 18f), speed, range * 1.2f, damage, size * 1.2f, KnightUtil.ElementColor(e3));
                w.element = e3;
            }
            return;
        }
        KnightElement el = SpellbladePassive.Element;
        KnightWaveShot s = KnightWaveShot.Spawn(o, dir, speed, range, damage, size, KnightUtil.ElementColor(el));
        s.element = el;
    }
}

// [Ctrl+X] 각성 : 12초 동안 모든 원소를 씀
//   기본 공격 범위 +50%, 기본 공격을 휘두를 때마다 사방(원형)으로 검기 8줄기
//   검기 하나하나의 원소는 무작위 (불·얼음·번개) → 맞은 적에게 그 원소 효과
public class SpellbladeAwakening : FourthJobSkill, IKnightSkill
{
    [SerializeField, Min(1f)] private float seconds = 12f;
    [SerializeField, Range(0f, 300f)] private float rangeBonusPercent = 50f;
    [SerializeField, Range(3, 16)] private int waves = 8;
    [SerializeField, Min(1)] private int waveDamage = 14;
    [SerializeField, Min(1f)] private float waveRange = 6.5f;

    public int KnightTier => 4;
    public KnightBranch KnightBranch => KnightBranch.Spellblade;
    public override ArcherBranch Branch => ArcherBranch.Storm; // (4차 칸 색깔용)
    public override string DisplayName => "각성";
    public override string Description => "모든 원소를 깨웁니다. 기본 공격 범위가 넓어지고, 휘두를 때마다 사방으로 무작위 원소 검기가 나갑니다.";

    public static bool Active { get; private set; }
    private bool rangeAdded;
    private SpriteRenderer aura;
    private float spin;
    private GameObject halo, ring;

    protected override void Awake()
    {
        base.Awake();
        key = KeyCode.X; maxCharges = 1; chargeSeconds = 35f; cutInId = KnightUtil.CutIn("spellblade_ascent"); // 그림(Resources/CutIn/spellblade_ascent/) 있으면 궁수처럼 컷인
        if (icon == null) icon = KnightUtil.Icon("knight_spin");
    }

    protected override IEnumerator Execute()
    {
        Active = true;
        StatEffects.ExtraRangePercent += rangeBonusPercent;
        rangeAdded = true;
        StatEffects.Refresh();
        KnightUtil.BasicSwing += OnSwing;
        SkillFx.Burst(Origin, 0.5f, 6f, new Color(1f, 1f, 1f, 0.6f), 0.45f, true);
        if (aura == null)
        {
            var go = new GameObject("AwakeningAura");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.3f, 0f);
            go.transform.localScale = new Vector3(2.4f, 1f, 1f);
            aura = go.AddComponent<SpriteRenderer>();
            aura.sprite = SkillUtil.CircleSprite();
            aura.sortingOrder = -1;
        }
        aura.gameObject.SetActive(true);
        SbFx.BehindRenderer(aura, transform, -3);
        KnightFxAnim h = SbFx.Play("sb_halo", Origin + new Vector2(0f, 0.55f), 1.1f, 0.6f, 0f, transform, 59); // 등 뒤(캐릭터 뒤쪽)
        if (h != null) { h.loop = true; halo = h.gameObject; aura.enabled = false; SbFx.Behind(h, transform, -1); }
        KnightFxAnim rg = SbFx.Play("sb_ring3", Origin + new Vector2(0f, -0.25f), 1.3f, 0.5f, 0f, transform, 58);
        if (rg != null) { rg.loop = true; ring = rg.gameObject; SbFx.Behind(rg, transform, -2); }
        float t = 0f;
        while (t < seconds && (Player == null || !Player.IsDead))
        {
            t += Time.deltaTime;
            // 불 → 얼음 → 번개 색이 계속 돎
            float k = (t * 0.8f) % 3f;
            Color a = KnightUtil.ElementColor((KnightElement)Mathf.FloorToInt(k));
            Color b = KnightUtil.ElementColor((KnightElement)((Mathf.FloorToInt(k) + 1) % 3));
            Color c = Color.Lerp(a, b, k - Mathf.Floor(k));
            c.a = 0.35f + 0.1f * Mathf.Sin(t * 6f);
            aura.color = c;
            yield return null;
        }
        Cleanup();
    }

    private void OnSwing()
    {
        if (this == null || !Active) return;
        spin += 360f / waves * 0.5f; // 휘두를 때마다 조금씩 돌려서 빈틈이 바뀌게
        for (int i = 0; i < waves; i++)
        {
            KnightElement el = (KnightElement)Random.Range(0, 3);
            Vector2 dir = SkillUtil.Rotate(Vector2.right, spin + i * 360f / waves);
            KnightWaveShot s = KnightWaveShot.Spawn(Origin, dir, 13f, waveRange, waveDamage, 1.5f, KnightUtil.ElementColor(el));
            s.element = el;
        }
    }

    private void Cleanup()
    {
        Active = false;
        KnightUtil.BasicSwing -= OnSwing;
        if (rangeAdded) { StatEffects.ExtraRangePercent -= rangeBonusPercent; rangeAdded = false; StatEffects.Refresh(); }
        if (aura != null) { aura.enabled = true; aura.gameObject.SetActive(false); }
        if (halo != null) { Destroy(halo); halo = null; }
        if (ring != null) { Destroy(ring); ring = null; }
    }

    protected override void OnDisable() { base.OnDisable(); Cleanup(); }
}

// [Ctrl+C] 오리진 · 정령왕 강림
//   1) 뒤에 정령왕이 나타남
//   2) 화면 전체에 빛의 기둥 → 3) 원소 기둥이 쫙 (화면 안 적 전부 피해)
//   4) 기둥이 사라지면 빛·원소 대폭발
//   5) 정령왕이 몇 초 남아서: 기본 공격·스킬을 쓸 때마다 강해지고(피해 +5%씩, 최대 +50%),
//      기본 공격 3번마다 빛 기둥 또는 원소 기둥이 근처 적에게 하나 내려옴
public class SpellbladeSpiritKing : FourthJobSkill, IKnightSkill
{
    [SerializeField, Min(1)] private int pillarDamage = 45;
    [SerializeField, Min(1)] private int blastDamage = 80;
    [SerializeField, Range(4, 40)] private int pillarsPerWave = 16;
    [SerializeField, Min(1f)] private float kingSeconds = 12f;
    [SerializeField, Range(0f, 0.3f)] private float stackDamage = 0.05f;
    [SerializeField, Range(1, 30)] private int maxStacks = 10;
    [SerializeField, Range(1, 10)] private int swingsPerPillar = 3;
    [SerializeField, Min(1)] private int followPillarDamage = 40;

    public int KnightTier => 4;
    public KnightBranch KnightBranch => KnightBranch.Spellblade;
    public override ArcherBranch Branch => ArcherBranch.Storm;
    public override string DisplayName => "정령왕 강림";
    public override string Description => "정령왕이 강림해 화면 전체에 빛·원소 기둥을 내리꽂고 터뜨린 뒤, 잠시 남아 공격을 강화합니다.";

    private string awakeCutIn = "";
    protected override string CurrentCutIn => SpellbladeAwakening.Active && !string.IsNullOrEmpty(awakeCutIn) ? awakeCutIn : cutInId;

    private GameObject king;
    private int stacks, swings;
    private bool kingActive;
    // 정령왕이 떠 있는 동안 true → 패시브·기본 공격·Z·X·C·SHIFT가 강화판으로
    public static bool Empowered { get; private set; }

    protected override void Awake()
    {
        base.Awake();
        key = KeyCode.C; maxCharges = 1; chargeSeconds = 50f; cutInId = KnightUtil.CutIn("spellblade_origin"); // 그림(Resources/CutIn/spellblade_origin/) 있으면 궁수처럼 컷인
        awakeCutIn = KnightUtil.CutIn("spellblade_origin_awake"); // 각성 중이면 각성 모습 컷인
        if (icon == null) icon = KnightUtil.Icon("spirit_king", 0);
    }

    protected override IEnumerator Execute()
    {
        Camera cam = Camera.main;
        // 1) 정령왕 등장 (뒤쪽 위)
        KnightFxAnim k = KnightUtil.Fx("spirit_king", Origin + new Vector2(0f, 1.9f), 5.5f, 0.6f, 0f, new Color(1f, 1f, 1f, 0.7f), false, transform, 1); // 반투명
        if (k != null) { k.loop = true; king = k.gameObject; SbFx.Behind(k, transform, -5); } // 캐릭터 등 뒤에 (캐릭터가 가려지지 않게)
        SkillFx.Burst(Origin, 0.5f, 6f, new Color(1f, 1f, 0.9f, 0.6f), 0.5f, true);
        yield return new WaitForSeconds(0.45f);

        // 2) 빛의 기둥 → 3) 원소 기둥
        for (int wave = 0; wave < 2; wave++)
        {
            bool light = wave == 0;
            var targets = JobTierUtil.OnScreen(Enemies, Origin);
            var spots = new List<Vector2>();
            foreach (EnemyHealth e in targets) if (e != null && !e.IsDead) spots.Add(e.transform.position);
            while (spots.Count < pillarsPerWave) spots.Add(ScreenPoint(cam));
            for (int i = 0; i < spots.Count; i++)
            {
                KnightElement el = (KnightElement)Random.Range(0, 3);
                Color c = light ? new Color(1f, 0.97f, 0.8f) : KnightUtil.ElementColor(el);
                KnightPillar.Make(spots[i], 9f, light ? 1.3f : 1.1f, 0.9f, c);
                KnightUtil.ForceElement = light ? (KnightElement?)null : el;
                KnightUtil.Circle(spots[i], 1.1f, pillarDamage, null, 0f, 1.5f);
                KnightUtil.ForceElement = null;
                if (i % 4 == 3) yield return null;
            }
            PlayImpact();
            yield return new WaitForSeconds(0.55f);
        }

        // 4) 빛 + 원소 대폭발 (화면 전체)
        yield return new WaitForSeconds(0.35f);
        SkillFx.Burst(Origin, 1f, 22f, new Color(1f, 1f, 0.9f, 0.7f), 0.5f, true);
        SkillFx.Burst(Origin, 1f, 16f, new Color(1f, 0.5f, 0.2f, 0.45f), 0.45f, true);
        SkillFx.Burst(Origin, 1f, 11f, new Color(0.5f, 0.9f, 1f, 0.45f), 0.4f, true);
        foreach (EnemyHealth e in JobTierUtil.OnScreen(Enemies, Origin))
            if (e != null && !e.IsDead) KnightUtil.Strike(e, KnightUtil.Damage(blastDamage, 1.5f));
        PlayImpact();

        // 5) 정령왕이 남아서 강화
        stacks = 0; swings = 0; kingActive = true; Empowered = true;
        KnightUtil.BasicSwing += OnSwing;
        ArcherSkillBase.SkillCast += OnSkill;
        float t = 0f;
        while (t < kingSeconds && (Player == null || !Player.IsDead))
        {
            t += Time.deltaTime;
            KnightUtil.BuffMultiplier = 1f + stacks * stackDamage;
            yield return null;
        }
        EndKing();
    }

    private static Vector2 ScreenPoint(Camera cam)
    {
        if (cam == null) return Random.insideUnitCircle * 8f;
        Vector3 v = cam.ViewportToWorldPoint(new Vector3(Random.Range(0.05f, 0.95f), Random.Range(0.08f, 0.85f), 10f));
        return new Vector2(v.x, v.y);
    }

    private void AddStack()
    {
        if (stacks < maxStacks)
        {
            stacks++;
            SkillFx.Burst(Origin + new Vector2(0f, 1.6f), 0.2f, 1.2f, new Color(1f, 1f, 0.8f, 0.5f), 0.2f, true);
        }
    }

    private void OnSkill(MonoBehaviour skill) { if (this != null && kingActive) AddStack(); }

    private void OnSwing()
    {
        if (this == null || !kingActive) return;
        AddStack();
        if (++swings % swingsPerPillar != 0) return;
        EnemyHealth e = SkillUtil.Nearest(Enemies, Origin, 9f);
        Vector2 at = e != null ? (Vector2)e.transform.position : Origin + Random.insideUnitCircle * 3f;
        bool light = Random.value < 0.4f;
        KnightElement el = (KnightElement)Random.Range(0, 3);
        Color c = light ? new Color(1f, 0.97f, 0.8f) : KnightUtil.ElementColor(el);
        KnightPillar.Make(at, 8f, 1.2f, 0.6f, c);
        KnightUtil.ForceElement = light ? (KnightElement?)null : el;
        KnightUtil.Circle(at, 1.3f, followPillarDamage, null, 0f, 1.5f);
        KnightUtil.ForceElement = null;
    }

    private void EndKing()
    {
        if (kingActive)
        {
            KnightUtil.BasicSwing -= OnSwing;
            ArcherSkillBase.SkillCast -= OnSkill;
            KnightUtil.BuffMultiplier = 1f;
        }
        kingActive = false; Empowered = false;
        if (king != null) Destroy(king);
    }

    protected override void OnDisable() { base.OnDisable(); EndKing(); }
}
