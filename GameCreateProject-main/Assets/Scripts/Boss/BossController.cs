using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 보스 한 마리 (임시). BossDirector가 생성합니다.
//
// 체력: 팀의 EnemyHealth를 붙여서 공격에 맞게 하되, 아주 큰 "보호 체력(Guard)"을 깔아서
//       EnemyHealth가 스스로 죽이지 않게 하고, 매 프레임 깎인 만큼을 읽어 보스 체력에서 빼고 되돌립니다.
//       → 페이즈/무적/사망을 보스가 직접 관리
//
// 판정 (다른 파일 수정 없이 큰 몸 전체에 맞게 하기)
//   - 보스 본체: 콜라이더가 있어서 팀의 평타 등 물리 공격에 맞음 (적 목록에는 넣지 않음)
//   - 보이지 않는 판정점 1개: 적 목록(EnemySpawner)에 들어 있어서 스킬 화살·범위 공격에 맞음
//     평소엔 보스 중심에 있고, 보스 몸 안으로 들어온 스킬 화살이 있으면 그 화살 위치로 이동
//     → 화살은 같은 대상을 한 번만 맞히므로, 관통 화살도 보스에게는 딱 한 번만 피해
//
// 패턴 (모두 빨간 예고 표시 후 발동, 발동 순간 HP바 아래에 기술 이름 표시)
//   Slam    : 플레이어 위치에 원형 예고 → 내려찍기
//   Charge  : 플레이어 방향 직선 예고 → 돌진
//   Radial  : 사방으로 탄 발사
//   Barrage : 원형 예고 3개를 연속으로 (마지막 페이즈 전용)
//   ── 보스별 전용 ──
//   Whirl       : (오크 족장) 도끼를 휘두르며 회전하면서 쫓아옴
//   Summon      : (오크 족장 / 고목왕) 부하 몹 소환
//   RootLine    : (고목왕) 플레이어 쪽으로 뿌리 가시가 줄지어 솟음 (3갈래)
//   RootPrison  : (고목왕) 플레이어 둘레에 뿌리 울타리 (한 칸만 빈틈) → 가운데 내려찍기
//   Lance       : (망령 기마대장) 길게 창 찌르기
//   GhostRiders : (망령 기마대장, 2페이즈~) 유령 기병 3줄이 화면을 가로지름
//   Sweep       : (고목왕, 일반 공격) 덩굴로 부채꼴 쓸기 - 큰 기술 사이마다 한 번씩
//   SlamCombo   : (고목왕) 쿵 찍고 → 부채꼴로 쓸고 → 사방 탄막
//   XStrike     : (고목왕) 보스 기준 X자로 뿌리 내려찍기
//   SwingSlam   : (오크 족장, 일반 공격) 앞으로 도끼 휘두르고 → 앞을 찍기
//   Crescendo   : (오크 족장) 앞을 찍고 → 양옆으로 점점 크게 퍼지는 충격
//   GhostSword  : (망령 기마대장) 유령검 소환 - 잡을 때까지 남아서 나를 따라다니며 찌름 (최대 3개)
//   LanceRush   : (망령 기마대장) 나를 노리고 달려옴 - 이때만 창 범위가 길어짐
//   WhirlDonut  : (오크 족장) 주변을 휘두르고 → 도넛 모양으로 바깥이 터짐 (가운데는 안전)
public enum BossTheme { Default, Orc, Root, Rider }

[DefaultExecutionOrder(-100)] // 스킬 화살이 움직이기 전에 판정점을 옮겨둠
public class BossController : MonoBehaviour
{
    public enum Pattern { Slam, Charge, Radial, Barrage, Whirl, Summon, RootLine, RootPrison, Lance, GhostRiders, Sweep, SlamCombo, XStrike, SwingSlam, Crescendo, WhirlDonut, LanceRush, GhostSword }

    private const int Guard = 1000000;

    public string DisplayName { get; private set; }
    public int MaxHp { get; private set; }
    public int CurrentHp { get; private set; }
    public int Phase { get; private set; } = 1;
    public int PhaseCount { get; private set; } = 1;
    public float HitRadius { get; private set; } = 1f;
    public bool IsDead { get; private set; }
    public bool IsTransitioning { get; private set; }
    public bool Busy => busy; // 공격 중 (그림이 공격 동작을 고를 때 씀)
    public int TierIndex => tier != null ? tier.tierIndex : -1;

    public event Action<string> SkillAnnounced;
    public event Action<int, string> PhaseChanged;
    public event Action<BossController> Died;

    private BossDirector.BossTier tier;
    private EnemyHealth health;
    private SpriteRenderer body;
    private PlayerHealth player;
    private float attackTimer;
    private bool busy;
    private Pattern lastPattern = (Pattern)(-1);
    private Coroutine attackRoutine;

    private EnemyHealth hitPoint;
    private readonly HashSet<SkillProjectile> served = new HashSet<SkillProjectile>();

    private BossTheme Theme => tier != null ? tier.theme : BossTheme.Default;

    private float SpeedScale => 1f + 0.15f * (Phase - 1);
    private float TempoScale => 1f - 0.2f * (Phase - 1);
    private int AttackDamage => tier.attackDamage + (Phase >= 3 ? 1 : 0);

    public void Init(BossDirector.BossTier config, Sprite sprite, int layer, Transform enemyContainer)
    {
        tier = config;
        DisplayName = config.displayName;
        MaxHp = Mathf.Max(1, config.maxHealth);
        CurrentHp = MaxHp;
        PhaseCount = Mathf.Max(1, config.phases);
        HitRadius = 0.5f * config.scale;
        gameObject.layer = layer;
        transform.localScale = Vector3.one * config.scale;

        body = gameObject.AddComponent<SpriteRenderer>();
        body.sprite = sprite != null ? sprite : SkillUtil.CircleSprite();
        body.color = sprite != null ? Color.white : config.color;
        body.sortingOrder = 40;

        // 플레이어 공격이 맞을 수 있도록 콜라이더 + 물리 몸체 (돌/나무는 통과)
        Rigidbody2D rb = gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        CircleCollider2D col = gameObject.AddComponent<CircleCollider2D>();
        col.radius = 0.5f;

        health = gameObject.AddComponent<EnemyHealth>();
        BossUtil.SetHp(health, Guard, Guard);

        // 보이지 않는 판정점 (적 목록 안에 둠)
        GameObject proxy = new GameObject("BossHitPoint");
        proxy.layer = layer;
        proxy.transform.position = transform.position;
        if (enemyContainer != null)
            proxy.transform.SetParent(enemyContainer, true);
        proxy.AddComponent<BossHitProxy>().Owner = this;
        hitPoint = proxy.AddComponent<EnemyHealth>();
        BossUtil.SetHp(hitPoint, Guard, Guard);

        player = BossUtil.Player();
        attackTimer = 1.5f;
    }

    private void Update()
    {
        if (IsDead || tier == null)
            return;
        if (player == null) player = BossUtil.Player();

        ReadHealth();
        if (IsDead)
            return;
        PlaceHitPoint();

        if (player != null && !player.IsDead)
        {
            // 몸통 접촉 피해
            if (Vector2.Distance(transform.position, player.transform.position) <= HitRadius + 0.3f)
                BossUtil.DamagePlayer(player, tier.contactDamage);

            if (!busy && !IsTransitioning)
            {
                ChasePlayer();
                attackTimer -= Time.deltaTime;
                if (attackTimer <= 0f)
                    attackRoutine = StartCoroutine(Attack());
            }
        }
    }

    private void ChasePlayer()
    {
        Vector2 to = (Vector2)player.transform.position - (Vector2)transform.position;
        if (to.magnitude <= HitRadius + 0.6f)
            return;
        transform.position = (Vector2)transform.position + to.normalized * tier.moveSpeed * SpeedScale * Time.deltaTime;
    }

    // ───────── 체력 / 페이즈 / 사망 ─────────

    // 지난 프레임에 본체 + 판정점이 받은 피해를 합쳐서 반영
    private int TakeLoss(EnemyHealth target)
    {
        if (target == null || !BossUtil.TryGetHp(target, out int raw, out _))
            return 0;
        int loss = Guard - raw;
        if (loss != 0)
            BossUtil.SetHp(target, Guard, Guard);
        return Mathf.Max(0, loss);
    }

    private void ReadHealth()
    {
        int damage = TakeLoss(health) + TakeLoss(hitPoint);
        if (damage <= 0 || IsTransitioning)
            return; // 페이즈 전환 중에는 무적

        int hp = CurrentHp - damage;

        // 다음 페이즈 문턱 아래로 내려가면, 문턱에서 멈추고 페이즈 전환
        if (Phase < PhaseCount)
        {
            int threshold = Mathf.CeilToInt(MaxHp * (1f - (float)Phase / PhaseCount));
            if (hp <= threshold)
            {
                CurrentHp = Mathf.Max(1, threshold);
                StartPhaseTransition();
                return;
            }
        }

        CurrentHp = Mathf.Max(0, hp);
        if (CurrentHp <= 0)
            Die();
    }

    // 보스 몸 안에 들어온 스킬 화살 중 아직 판정점을 안 거친 것 위치로 판정점을 옮김. 없으면 중심.
    private void PlaceHitPoint()
    {
        if (hitPoint == null)
            return;

        Vector2 center = transform.position;
        Vector2 target = center;
        float reach = HitRadius + 0.3f;

        foreach (SkillProjectile p in FindObjectsByType<SkillProjectile>(FindObjectsSortMode.None))
        {
            if (served.Contains(p))
                continue;
            if (Vector2.Distance(center, p.transform.position) <= reach)
            {
                target = p.transform.position;
                served.Add(p);
                break; // 한 프레임에 하나씩
            }
        }
        served.RemoveWhere(p => p == null);
        hitPoint.transform.position = target;
    }

    private void OnDestroy()
    {
        if (activeRoot != null) Destroy(activeRoot.gameObject);
        if (activeLance != null) Destroy(activeLance.gameObject);
        if (hitPoint != null)
            Destroy(hitPoint.gameObject);
    }

    private void StartPhaseTransition()
    {
        if (attackRoutine != null) StopCoroutine(attackRoutine);
        StopAllCoroutines();
        busy = false;
        StartCoroutine(PhaseTransition());
    }

    private IEnumerator PhaseTransition()
    {
        IsTransitioning = true;
        Phase++;
        string title = tier.phaseNames != null && tier.phaseNames.Length >= Phase
            ? tier.phaseNames[Phase - 1] : $"{Phase}페이즈";
        PhaseChanged?.Invoke(Phase, title);

        Color from = body.color;
        Color to = Phase >= PhaseCount ? new Color(0.75f, 0.1f, 0.25f) : new Color(0.85f, 0.35f, 0.1f);
        for (int i = 0; i < 3; i++)
        {
            SkillFx.Burst(transform.position, HitRadius, HitRadius * 6f, new Color(1f, 0.3f, 0.2f, 0.6f), 0.5f, true);
            ScreenShake.Add(0.12f, 0.4f);
            yield return new WaitForSeconds(0.5f);
        }
        if (body.sprite == SkillUtil.CircleSprite())
            body.color = Color.Lerp(from, to, 0.8f);

        IsTransitioning = false;
        attackTimer = 0.8f;
    }

    private void Die()
    {
        if (IsDead) return;
        IsDead = true;
        StopAllCoroutines();

        SkillFx.Burst(transform.position, HitRadius, HitRadius * 8f, new Color(1f, 0.85f, 0.4f, 0.8f), 0.8f);
        SkillFx.Burst(transform.position, HitRadius, HitRadius * 10f, new Color(1f, 1f, 1f, 0.9f), 0.6f, true);
        ScreenShake.Add(0.35f, 0.6f);

        if (PlayerProgression.Instance != null && tier.expReward > 0)
            PlayerProgression.Instance.AddExperience(tier.expReward);
        GameSession.Instance?.RegisterKill();

        foreach (EnemyHealth s in ghostSwords)
            if (s != null) Destroy(s.gameObject); // 보스가 죽으면 유령검도 사라짐
        BossLook look = GetComponent<BossLook>();
        if (look != null) look.PlayDeath(); // 쓰러지는 그림 (따로 남아서 재생 후 사라짐)
        Died?.Invoke(this);
        AnyDied?.Invoke(this);
        Destroy(gameObject);
    }

    // 어떤 보스든 죽으면 알림 (방어구 보상 등)
    public static event Action<BossController> AnyDied;

    // ───────── 공격 패턴 ─────────

    private IEnumerator Attack()
    {
        busy = true;
        Pattern pattern = ChoosePattern();
        lastPattern = pattern;

        switch (pattern)
        {
            case Pattern.Slam: yield return Slam(); break;
            case Pattern.Charge: yield return Charge(); break;
            case Pattern.Radial: yield return Radial(); break;
            case Pattern.Barrage: yield return Barrage(); break;
            case Pattern.Whirl: yield return Whirl(); break;
            case Pattern.Summon: yield return Summon(); break;
            case Pattern.RootLine: yield return RootLine(); break;
            case Pattern.RootPrison: yield return RootPrison(); break;
            case Pattern.Lance: yield return Lance(); break;
            case Pattern.GhostRiders: yield return GhostRiders(); break;
            case Pattern.Sweep: yield return Sweep(); break;
            case Pattern.SlamCombo: yield return SlamCombo(); break;
            case Pattern.XStrike: yield return XStrike(); break;
            case Pattern.SwingSlam: yield return SwingSlam(); break;
            case Pattern.Crescendo: yield return Crescendo(); break;
            case Pattern.WhirlDonut: yield return WhirlDonut(); break;
            case Pattern.LanceRush: yield return LanceRush(); break;
            case Pattern.GhostSword: yield return GhostSwordSummon(); break;
        }

        attackTimer = tier.attackInterval * Mathf.Max(0.4f, TempoScale);
        busy = false;
    }

    private Pattern ChoosePattern()
    {
        List<Pattern> pool = new List<Pattern>(tier.patterns ?? new Pattern[0]);
        if (PhaseCount > 1)
        {
            if (Phase >= 2 && !pool.Contains(Pattern.Radial)) pool.Add(Pattern.Radial);
            if (Phase >= 3 && !pool.Contains(Pattern.Barrage)) pool.Add(Pattern.Barrage);
            if (Theme == BossTheme.Rider && Phase >= 2 && !pool.Contains(Pattern.GhostRiders)) pool.Add(Pattern.GhostRiders);
        }
        if (pool.Count == 0) pool.Add(Pattern.Slam);
        // 일반 공격이 있는 보스(오크 족장 · 뿌리 포식자): 일반 공격과 큰 기술을 번갈아
        Pattern basic = Theme == BossTheme.Root ? Pattern.Sweep : Theme == BossTheme.Orc ? Pattern.SwingSlam : (Pattern)(-1);
        if ((int)basic >= 0 && pool.Contains(basic) && pool.Count > 1)
        {
            if (lastPattern != basic) return basic;
            pool.Remove(basic);
        }
        if (pool.Count > 1) pool.Remove(lastPattern); // 같은 패턴 연속 방지
        return pool[UnityEngine.Random.Range(0, pool.Count)];
    }

    private float SlamRadius => 1.4f + 0.35f * tier.scale;

    private IEnumerator Slam()
    {
        SkillAnnounced?.Invoke(Theme == BossTheme.Orc ? "도끼 내려찍기" : Theme == BossTheme.Root ? "대지 짓누르기" : Theme == BossTheme.Rider ? "말발굽 짓밟기" : "대지 강타");
        yield return SlamAt(player.transform.position, 0.9f * TempoScale + 0.15f);
    }

    private IEnumerator SlamAt(Vector2 target, float warn)
    {
        BossFx.Circle(target, SlamRadius, warn);
        yield return new WaitForSeconds(warn);
        SkillFx.Burst(target, SlamRadius * 0.6f, SlamRadius * 2.2f, new Color(1f, 0.45f, 0.2f, 0.75f), 0.35f);
        ScreenShake.Add(0.22f, 0.3f);
        if (player != null && Vector2.Distance(target, player.transform.position) <= SlamRadius)
            BossUtil.DamagePlayer(player, AttackDamage);
    }

    private IEnumerator Charge()
    {
        SkillAnnounced?.Invoke(Theme == BossTheme.Orc ? "돌격" : Theme == BossTheme.Rider ? "죽음의 돌진" : "돌진");
        // 기마대장: 연속 돌진 (1페이즈 2번 · 2페이즈 3번 · 3페이즈 4번)
        //   돌진할수록 폭이 넓어지고, 마지막 돌진은 화면을 거의 덮을 만큼 넓어서 옆으로 피해도 맞음
        //   (넓은 돌진은 양옆에 유령 기병이 같이 달림)
        int times = Theme == BossTheme.Rider ? Phase + 1 : 1;
        float baseWidth = HitRadius * 2f;
        for (int n = 0; n < times; n++)
        {
            if (player == null) yield break;
            float width = baseWidth;
            if (times > 1)
            {
                float k = (float)n / (times - 1);                  // 0 → 1
                width = n == times - 1 ? FinalChargeWidth : Mathf.Lerp(baseWidth, FinalChargeWidth * 0.55f, k);
            }
            yield return ChargeOnce(width, n == times - 1 && times > 1);
            if (n < times - 1) yield return new WaitForSeconds(0.25f);
        }
    }

    // 기마대장 마지막 돌진 폭 (월드 단위, 화면 높이 정도)
    private const float FinalChargeWidth = 11f;

    private IEnumerator ChargeOnce(float width, bool final)
    {
        Vector2 start = transform.position;
        Vector2 dir = ((Vector2)player.transform.position - start).normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        float length = final ? 14f : 8f + (width - HitRadius * 2f) * 0.4f;
        // 넓은 돌진은 플레이어 뒤에서부터 시작하도록 시작점을 조금 뒤로 (화면 밖에서 달려옴)
        if (final) start -= dir * 3f;
        float warn = (0.7f + (final ? 0.6f : 0.15f * (width / (HitRadius * 2f) - 1f))) * TempoScale + 0.15f;

        BossFx.Line(start, dir, length, width, warn);
        if (final) SkillAnnounced?.Invoke("망령의 대돌격");
        yield return new WaitForSeconds(warn);
        transform.position = start;

        // 폭이 넓으면 양옆에 유령 기병이 같이 달림 (보이는 범위 = 맞는 범위)
        if (width > HitRadius * 2.5f)
        {
            Vector2 side = new Vector2(-dir.y, dir.x);
            int riders = Mathf.Max(2, Mathf.RoundToInt(width / 1.8f));
            for (int i = 0; i < riders; i++)
            {
                float off = Mathf.Lerp(-width * 0.5f + 0.8f, width * 0.5f - 0.8f, riders == 1 ? 0.5f : (float)i / (riders - 1));
                if (Mathf.Abs(off) < HitRadius) continue; // 가운데는 보스 본인
                KnightFxAnim g = KnightUtil.Fx("ghost_rider", start + side * off, 2.2f, length / 16f, 0f, new Color(1f, 1f, 1f, 0.8f), false, null, 47);
                if (g != null)
                {
                    g.velocity = dir * 16f;
                    if (dir.x < 0f) g.transform.localScale = new Vector3(-g.transform.localScale.x, g.transform.localScale.y, 1f);
                }
            }
            if (final) ScreenShake.Add(0.3f, length / 16f);
        }

        const float speed = 16f;
        float moved = 0f;
        bool hit = false;
        while (moved < length)
        {
            float step = speed * Time.deltaTime;
            transform.position = (Vector2)transform.position + dir * step;
            moved += step;
            if (!hit && player != null && KnightUtil.DistanceToSegment(player.transform.position, start, transform.position) <= Mathf.Max(HitRadius, width * 0.5f) + 0.35f)
            {
                hit = BossUtil.DamagePlayer(player, AttackDamage);
                if (hit) ScreenShake.Add(0.25f, 0.22f);
            }
            if (moved % 0.6f < step)
                SkillFx.Burst(transform.position, HitRadius * 1.6f, HitRadius * 0.6f, new Color(1f, 0.4f, 0.3f, 0.3f), 0.25f);
            yield return null;
        }
    }

    private IEnumerator Radial()
    {
        SkillAnnounced?.Invoke(Theme == BossTheme.Root ? "씨앗 폭탄" : Theme == BossTheme.Rider ? "망령 화염" : Theme == BossTheme.Orc ? "돌 던지기" : "가시 폭발");
        Color bulletColor = Theme == BossTheme.Root ? new Color(0.6f, 0.85f, 0.3f) : Theme == BossTheme.Rider ? new Color(0.75f, 0.4f, 1f) : new Color(1f, 0.55f, 0.2f);
        // 짧게 부풀었다가 발사
        Vector3 baseScale = transform.localScale;
        float windup = 0.5f * TempoScale + 0.15f;
        for (float t = 0f; t < windup; t += Time.deltaTime)
        {
            transform.localScale = baseScale * (1f + 0.12f * Mathf.Sin(t / windup * Mathf.PI));
            yield return null;
        }
        transform.localScale = baseScale;
        yield return RandomBarrage(transform.position, bulletColor, 1f + 0.25f * (Phase - 1));
    }

    private IEnumerator Barrage()
    {
        SkillAnnounced?.Invoke(Theme == BossTheme.Rider ? "망령의 낙인" : "연속 강타");
        for (int i = 0; i < 3; i++)
        {
            Vector2 target = (Vector2)player.transform.position + UnityEngine.Random.insideUnitCircle * 1.2f;
            StartCoroutine(SlamAt(target, 0.8f));
            yield return new WaitForSeconds(0.3f);
        }
        yield return new WaitForSeconds(0.8f);
    }

    // ───────── 보스 전용 패턴 ─────────

    // (오크 족장) 회전 도끼: 예고 후 1.6초 동안 빙글빙글 돌며 쫓아옴
    private IEnumerator Whirl()
    {
        SkillAnnounced?.Invoke("회전 도끼");
        float radius = HitRadius + 1.5f;
        float warn = 0.6f * TempoScale + 0.15f;
        BossFx.Circle(transform.position, radius, warn);
        yield return new WaitForSeconds(warn);
        float spin = 1.6f, tick = 0f, fx = 0f;
        for (float t = 0f; t < spin; t += Time.deltaTime)
        {
            if (player == null) yield break;
            Vector2 to = (Vector2)player.transform.position - (Vector2)transform.position;
            if (to.magnitude > 0.3f)
                transform.position = (Vector2)transform.position + to.normalized * tier.moveSpeed * 1.4f * SpeedScale * Time.deltaTime;
            tick -= Time.deltaTime; fx -= Time.deltaTime;
            if (fx <= 0f)
            {
                fx = 0.22f;
                KnightUtil.Fx("knight_spin", transform.position, radius * 2.1f, 0.25f, UnityEngine.Random.Range(0f, 360f), new Color(1f, 0.75f, 0.45f), false, transform, 45);
            }
            if (tick <= 0f && Vector2.Distance(transform.position, player.transform.position) <= radius)
            {
                tick = 0.35f;
                if (BossUtil.DamagePlayer(player, AttackDamage)) ScreenShake.Add(0.15f, 0.2f);
            }
            yield return null;
        }
    }

    // 부하 소환 (몹 모습은 MobThemes가 지금 단계에 맞게 입힘)
    private IEnumerator Summon()
    {
        SkillAnnounced?.Invoke(Theme == BossTheme.Root ? "묘목 소환" : Theme == BossTheme.Rider ? "망자 소환" : "전투 함성");
        Vector3 baseScale = transform.localScale;
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            transform.localScale = baseScale * (1f + 0.15f * Mathf.Sin(t / 0.5f * Mathf.PI));
            yield return null;
        }
        transform.localScale = baseScale;
        SkillFx.Burst(transform.position, HitRadius, HitRadius * 5f, new Color(1f, 0.8f, 0.4f, 0.5f), 0.45f, true);
        ScreenShake.Add(0.15f, 0.3f);
        int count = 3 + tier.tierIndex + (Phase - 1);
        for (int i = 0; i < count; i++)
        {
            Vector2 pos = (Vector2)transform.position + SkillUtil.Rotate(Vector2.right, 360f / count * i + 20f) * (HitRadius + 1.6f);
            SpawnMinion(pos, Theme == BossTheme.Orc && i % 2 == 0);
            yield return new WaitForSeconds(0.08f);
        }
        yield return new WaitForSeconds(0.3f);
    }

    private static System.Reflection.FieldInfo enemyPrefabField, goblinPrefabField, spawnerPlayerField;

    private EnemyMovement SpawnMinion(Vector2 pos, bool ranged)
    {
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
        if (spawner == null) return null;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        if (enemyPrefabField == null) enemyPrefabField = typeof(EnemySpawner).GetField("enemyPrefab", flags);
        if (goblinPrefabField == null) goblinPrefabField = typeof(EnemySpawner).GetField("goblinPrefab", flags);
        if (spawnerPlayerField == null) spawnerPlayerField = typeof(EnemySpawner).GetField("player", flags);
        EnemyMovement prefab = null;
        if (ranged && goblinPrefabField != null) prefab = goblinPrefabField.GetValue(spawner) as EnemyMovement;
        if (prefab == null && enemyPrefabField != null) prefab = enemyPrefabField.GetValue(spawner) as EnemyMovement;
        if (prefab == null) return null;
        EnemyMovement e = Instantiate(prefab, pos, Quaternion.identity, spawner.transform);
        Transform target = spawnerPlayerField != null ? spawnerPlayerField.GetValue(spawner) as Transform : null;
        if (target == null && player != null) target = player.transform;
        if (target != null) e.SetPlayer(target);
        SkillFx.Burst(pos, 0.3f, 1.6f, new Color(1f, 0.9f, 0.6f, 0.6f), 0.35f);
        return e;
    }

    // (고목왕) 뿌리 가시: 뿌리가 땅속으로 들어가서 플레이어 쪽으로 줄지어 솟음 (럴커처럼). 2번, 매번 다시 조준
    private IEnumerator RootLine()
    {
        SkillAnnounced?.Invoke("땅속 뿌리");
        for (int wave = 0; wave < 2; wave++)
        {
            if (player == null) yield break;
            Vector2 origin = transform.position;
            // 뿌리가 땅으로 파고듦
            KnightUtil.Fx("root_spike", origin + Vector2.down * HitRadius * 0.6f, HitRadius * 1.6f, 0.35f, 0f, new Color(0.8f, 0.8f, 0.8f), true, null, 39);
            SkillFx.Burst(origin, HitRadius * 0.6f, HitRadius * 2f, new Color(0.45f, 0.32f, 0.18f, 0.6f), 0.3f);
            Vector2 dir = ((Vector2)player.transform.position - origin).normalized;
            if (dir == Vector2.zero) dir = Vector2.right;
            const int count = 12;
            const float gap = 0.95f, r = 0.65f;
            float warn = 0.35f * TempoScale + 0.12f;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = origin + dir * (HitRadius + 0.5f + gap * i);
                StartCoroutine(RootSpikeAt(p, r, warn));
                yield return new WaitForSeconds(0.06f);
            }
            yield return new WaitForSeconds(0.45f);
        }
        // 씨앗 탄막 (머리 나뭇잎에서)
        yield return SeedBarrage();
    }

    private IEnumerator RootSpikeAt(Vector2 p, float r, float warn)
    {
        BossFx.Circle(p, r, warn);
        yield return new WaitForSeconds(warn);
        KnightUtil.Fx("root_spike", p + Vector2.up * r * 0.6f, r * 2.6f, 0.45f, 0f, Color.white, false, null, 46);
        if (player != null && Vector2.Distance(p, player.transform.position) <= r)
            BossUtil.DamagePlayer(player, AttackDamage);
    }

    // (고목왕) 뿌리 감옥: 둘레에 뿌리 (한 곳만 빈틈) → 가운데 내려찍기
    private IEnumerator RootPrison()
    {
        SkillAnnounced?.Invoke("뿌리 감옥");
        Vector2 center = player.transform.position;
        int count = 12;
        float ring = 2.7f, r = 0.75f, warn = 0.9f * TempoScale + 0.2f;
        int hole = UnityEngine.Random.Range(0, count);
        for (int i = 0; i < count; i++)
        {
            if (i == hole) continue;
            Vector2 p = center + SkillUtil.Rotate(Vector2.right, 360f / count * i) * ring;
            StartCoroutine(RootSpikeAt(p, r, warn));
        }
        yield return new WaitForSeconds(warn * 0.5f);
        float slam = 1.9f;
        BossFx.Circle(center, slam, warn);
        yield return new WaitForSeconds(warn);
        for (int i = 0; i < 6; i++)
            KnightUtil.Fx("root_spike", center + SkillUtil.Rotate(Vector2.right, 60f * i) * 0.9f, 1.8f, 0.45f, 0f, Color.white, false, null, 46);
        SkillFx.Burst(center, slam * 0.6f, slam * 2.2f, new Color(0.55f, 0.4f, 0.2f, 0.7f), 0.35f);
        ScreenShake.Add(0.2f, 0.3f);
        if (player != null && Vector2.Distance(center, player.transform.position) <= slam)
            BossUtil.DamagePlayer(player, AttackDamage);
        yield return new WaitForSeconds(0.3f);
    }

    // (망령 기마대장) 창 찌르기: 가늘고 긴 직선
    private IEnumerator Lance()
    {
        SkillAnnounced?.Invoke("창 찌르기");
        Vector2 origin = transform.position;
        Vector2 dir = ((Vector2)player.transform.position - origin).normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        float length = 8.5f, width = 0.9f, warn = 0.5f * TempoScale + 0.2f;
        BossFx.Line(origin, dir, length, width, warn);
        yield return new WaitForSeconds(warn);
        Vector2 end = origin + dir * length;
        transform.position = origin + dir * 1.2f; // 살짝 앞으로 내지름
        for (int i = 0; i < 7; i++)
            SkillFx.Burst(origin + dir * (length * i / 6f), 0.2f, width * 2f, new Color(0.8f, 0.5f, 1f, 0.6f), 0.25f);
        ScreenShake.Add(0.18f, 0.2f);
        if (player != null && KnightUtil.DistanceToSegment(player.transform.position, origin, end) <= width * 0.5f + 0.25f)
            BossUtil.DamagePlayer(player, AttackDamage);
        yield return new WaitForSeconds(0.25f);
    }

    // (망령 기마대장, 2페이즈~) 유령 기병대: 3줄이 화면을 가로지름
    // (망령 기마대장, 2페이즈~) 유령 기병대
    //   유령 기병이 줄 끝에 나타나서 몇 초 기다림(예고 줄) → 줄을 따라 돌진
    //   기다리는 동안 잡으면(체력 0) 그 기병은 사라지고 그 줄은 안전
    private IEnumerator GhostRiders()
    {
        SkillAnnounced?.Invoke("유령 기병대");
        Vector2 center = player.transform.position;
        Vector2[] dirs = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
        Vector2 dir = dirs[UnityEngine.Random.Range(0, dirs.Length)];
        Vector2 side = new Vector2(-dir.y, dir.x);
        int lines = Phase >= 3 ? 4 : 3;
        float spacing = 2.3f, length = 15f, width = 1.3f, wait = 2.6f * TempoScale + 0.6f;
        var riders = new List<EnemyHealth>();
        var starts = new List<Vector2>();
        for (int i = 0; i < lines; i++)
        {
            float off = (i - (lines - 1) * 0.5f) * spacing;
            Vector2 s = center + side * off - dir * 7f;
            starts.Add(s);
            BossFx.Line(s, dir, length, width, wait);
            riders.Add(SpawnGhostRider(s, dir));
        }
        yield return new WaitForSeconds(wait);
        // 살아 있는 기병만 돌진
        const float speed = 15f;
        var hitDone = new bool[lines];
        float travelled = 0f;
        ScreenShake.Add(0.15f, 0.3f);
        while (travelled < length)
        {
            float step = speed * Time.deltaTime;
            travelled += step;
            bool any = false;
            for (int i = 0; i < lines; i++)
            {
                EnemyHealth r = riders[i];
                if (r == null || r.IsDead) continue;
                any = true;
                Vector2 p = starts[i] + dir * travelled;
                r.transform.position = p;
                if (!hitDone[i] && player != null && Vector2.Distance(p, player.transform.position) <= 1.0f)
                    hitDone[i] = BossUtil.DamagePlayer(player, AttackDamage);
            }
            if (!any) break;
            yield return null;
        }
        foreach (EnemyHealth r in riders)
            if (r != null && !r.IsDead) Destroy(r.gameObject);
        yield return new WaitForSeconds(0.2f);
    }

    // 잡을 수 있는 유령 기병 (팀 몹 프리팹을 빌려서 체력·피격은 그대로, 움직임·겉모습만 바꿈)
    private EnemyHealth SpawnGhostRider(Vector2 pos, Vector2 dir)
    {
        EnemyMovement m = SpawnMinion(pos, false);
        if (m == null) return null;
        m.gameObject.AddComponent<BossMinion>();
        m.enabled = false; // 쫓아가지 않음
        Rigidbody2D rb = m.GetComponent<Rigidbody2D>();
        if (rb != null) { rb.linearVelocity = Vector2.zero; rb.bodyType = RigidbodyType2D.Kinematic; }
        EnemyAppearance app = m.GetComponent<EnemyAppearance>();
        if (app != null) app.enabled = false;
        SpriteRenderer sr = m.GetComponent<SpriteRenderer>();
        Sprite[] f = SkillFx.Frames("ghost_rider");
        if (sr != null && f != null)
        {
            var frames = new Sprite[f.Length];
            for (int i = 0; i < f.Length; i++)
            {
                Texture2D tex = f[i].texture;
                frames[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.45f), tex.height / 2.2f);
            }
            sr.sprite = frames[0];
            sr.flipX = dir.x < 0f;
            sr.color = new Color(0.85f, 0.95f, 1f, 0.85f);
            m.gameObject.AddComponent<BossMinionAnim>().frames = frames;
        }
        SkillFx.Burst(pos, 0.4f, 2.4f, new Color(0.6f, 0.8f, 1f, 0.6f), 0.4f);
        StartCoroutine(SetMinionHp(m.GetComponent<EnemyHealth>(), Mathf.Max(20, Mathf.RoundToInt(MaxHp * 0.03f))));
        return m.GetComponent<EnemyHealth>();
    }

    // 시간 강화(EnemyLevelScaling)가 먼저 체력을 바꾼 뒤에 정해진 체력으로 맞춤
    private IEnumerator SetMinionHp(EnemyHealth e, int hp)
    {
        yield return null;
        yield return null;
        if (e != null && !e.IsDead) BossUtil.SetHp(e, hp, hp);
    }

    // ───────── 고목왕 (덩굴 괴물) ─────────

    private const float SweepAngle = 110f;
    private float SweepRadius => HitRadius + 2.6f;

    // 일반 공격: 나무뿌리가 솟아서 → 내 방향으로 내려찍고 → 한 방향으로 쓸어 넘김 (쓸린 자리가 부채꼴)
    private IEnumerator Sweep()
    {
        SkillAnnounced?.Invoke("뿌리 휩쓸기");
        yield return RootSweep(SweepAngle, 0.6f, 0.65f * TempoScale + 0.15f);
    }

    private IEnumerator RootSweep(float angle, float extraRadius, float warn)
    {
        Vector2 c = transform.position;
        Vector2 dir = ToPlayerDir();
        float radius = SweepRadius + extraRadius;
        float turn = (UnityEngine.Random.value < 0.5f ? 1f : -1f) * angle; // 쓸어 넘길 방향과 각도
        // ① 내려찍을 줄 예고 + 뿌리가 솟아오름
        BossFx.Line(c, dir, radius, 1.1f, warn);
        BossFx.Circle(c + dir * (radius - 0.6f), 0.9f, warn); // 뿌리 끝이 떨어질 자리
        Transform root = MakeRootWhip(c, radius);
        for (float t = 0f; t < warn; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / warn);
            // 뒤로 치켜들었다가(짧고 흐림) 점점 앞으로
            SetRoot(root, c, SkillUtil.Rotate(dir, -turn * 0.25f * (1f - k)), radius * (0.35f + 0.25f * k), 0.5f + 0.4f * k);
            yield return null;
        }
        // ② 쾅 내려찍기 (끝으로 찍는 느낌: 끝에서 흙먼지 + 화면 흔들림)
        for (float t = 0f; t < 0.06f; t += Time.deltaTime) { SetRoot(root, c, dir, radius * Mathf.Lerp(0.6f, 1.05f, t / 0.06f), 1f); yield return null; }
        SetRoot(root, c, dir, radius, 1f);
        Vector2 tip = c + dir * (radius - 0.6f);
        ScreenShake.Add(0.22f, 0.25f);
        SkillFx.Burst(tip, 0.5f, 2.4f, new Color(0.55f, 0.4f, 0.25f, 0.75f), 0.35f);
        KnightUtil.Fx("root_spike", tip + Vector2.up * 0.4f, 1.6f, 0.35f, 0f, Color.white, false, null, 42);
        bool hit = false;
        if (player != null && KnightUtil.DistanceToSegment(player.transform.position, c, c + dir * radius) <= 0.8f)
            hit = BossUtil.DamagePlayer(player, AttackDamage);
        // ③ 그다음에 어디로 쓸지 범위를 보여줌
        float sweepWarn = 0.4f * TempoScale + 0.12f;
        BossFx.Cone(c, SkillUtil.Rotate(dir, turn * 0.5f), radius, Mathf.Abs(turn), sweepWarn);
        yield return new WaitForSeconds(sweepWarn);
        // ④ 한 방향으로 쓸기
        const float sweepTime = 0.32f;
        float prev = 0f;
        for (float t = 0f; t < sweepTime; t += Time.deltaTime)
        {
            float a = Mathf.Lerp(0f, turn, t / sweepTime);
            Vector2 d = SkillUtil.Rotate(dir, a);
            SetRoot(root, c, d, radius, 1f);
            if (!hit && player != null)
            {
                Vector2 toP = (Vector2)player.transform.position - c;
                float pa = Vector2.SignedAngle(dir, toP);
                bool between = turn > 0f ? pa >= prev - 4f && pa <= a + 4f : pa <= prev + 4f && pa >= a - 4f;
                if (between && toP.magnitude <= radius + 0.3f)
                    hit = BossUtil.DamagePlayer(player, AttackDamage);
            }
            prev = a;
            yield return null;
        }
        SkillFx.Burst(c + SkillUtil.Rotate(dir, turn) * radius * 0.7f, 0.4f, 1.6f, new Color(0.55f, 0.4f, 0.25f, 0.6f), 0.3f);
        // ⑤ 뿌리가 땅으로 들어감
        for (float t = 0f; t < 0.2f; t += Time.deltaTime)
        {
            SetRoot(root, c, SkillUtil.Rotate(dir, turn), radius * (1f - t / 0.2f * 0.7f), 1f - t / 0.2f);
            yield return null;
        }
        if (root != null) Destroy(root.gameObject);
    }

    private Transform activeRoot;

    // 뿌리 채찍 그림 (Resources/SkillFx/root_whip, 오른쪽을 향한 긴 뿌리). 왼쪽 끝이 보스 쪽
    private Transform MakeRootWhip(Vector2 c, float length)
    {
        if (activeRoot != null) Destroy(activeRoot.gameObject);
        var go = new GameObject("BossRootWhip");
        go.transform.position = c;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 41;
        Sprite[] f = SkillFx.Frames("root_whip");
        if (f != null)
        {
            Texture2D tex = f[0].texture;
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 0.5f), tex.width);
        }
        else
        {
            sr.sprite = BossUtil.SquareLeft();
            sr.color = new Color(0.45f, 0.3f, 0.18f);
        }
        activeRoot = go.transform;
        return go.transform;
    }

    private void SetRoot(Transform root, Vector2 c, Vector2 dir, float length, float alpha)
    {
        if (root == null) return;
        root.position = c;
        root.rotation = SkillUtil.RotationFor(dir);
        SpriteRenderer sr = root.GetComponent<SpriteRenderer>();
        bool real = sr.sprite != BossUtil.SquareLeft();
        // 진짜 그림: 가로 1칸 = 길이, 세로는 그림 비율대로 (조금 두껍게)
        float thick = real ? length * sr.sprite.rect.height / sr.sprite.rect.width * 1.6f : 0.5f;
        root.localScale = new Vector3(length, thick, 1f);
        if (dir.x < 0f) root.localScale = new Vector3(length, -thick, 1f); // 뒤집혀도 가시가 위로
        Color col = sr.color; col.a = alpha; sr.color = col;
    }

    private IEnumerator SweepAt(Vector2 dir, float radius, float angle, float warn)
    {
        yield return SweepAt(dir, radius, angle, warn, new Color(0.55f, 0.9f, 0.35f));
    }

    private IEnumerator SweepAt(Vector2 dir, float radius, float angle, float warn, Color tint)
    {
        Vector2 c = transform.position;
        BossFx.Cone(c, dir, radius, angle, warn);
        yield return new WaitForSeconds(warn);
        // 한쪽 끝에서 반대쪽 끝까지 쓸어 넘김
        float from = -angle * 0.5f, to = angle * 0.5f;
        if (UnityEngine.Random.value < 0.5f) { float tmp = from; from = to; to = tmp; }
        const int steps = 5;
        for (int i = 0; i < steps; i++)
        {
            Vector2 d = SkillUtil.Rotate(dir, Mathf.Lerp(from, to, i / (steps - 1f)));
            KnightUtil.Fx("knight_arc", c + d * radius * 0.55f, radius * 0.9f, 0.18f, KnightUtil.Angle(d), tint, false, null, 46);
            yield return new WaitForSeconds(0.03f);
        }
        ScreenShake.Add(0.12f, 0.15f);
        if (player != null)
        {
            Vector2 to2 = (Vector2)player.transform.position - c;
            if (to2.magnitude <= radius + 0.2f && Vector2.Angle(dir, to2) <= angle * 0.5f + 5f)
                BossUtil.DamagePlayer(player, AttackDamage);
        }
    }

    // 쿵 찍고 → 부채꼴로 쓸고 → 탄막
    private IEnumerator SlamCombo()
    {
        SkillAnnounced?.Invoke("짓누르고 휩쓸기");
        // 1) 쿵: 보스 앞쪽(플레이어 위치)에 내려찍기
        yield return SlamAt(player.transform.position, 0.75f * TempoScale + 0.15f);
        if (player == null) yield break;
        // 2) 쓸기: 더 넓은 부채꼴
        Vector2 dir = ((Vector2)player.transform.position - (Vector2)transform.position).normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        yield return RootSweep(150f, 1.4f, 0.45f * TempoScale + 0.12f);
        // 3) 씨앗 탄막
        yield return SeedBarrage();
    }

    // 보스 기준 X자 내려찍기 (대각선 4줄)
    private IEnumerator XStrike()
    {
        // 나무뿌리 끝으로 쿵 찍으면 → 찍은 자리에서 X자로 뿌리가 퍼져 나옴
        SkillAnnounced?.Invoke("X자 뿌리 찍기");
        Vector2 c = transform.position;
        Vector2 dir = ToPlayerDir();
        float reach = Mathf.Clamp(Vector2.Distance(c, player.transform.position) + 0.6f, HitRadius + 2f, HitRadius + 5.5f);
        Vector2 tip = c + dir * (reach - 0.6f);
        float armLen = 4.5f, width = 1.2f, warn = 0.85f * TempoScale + 0.2f;
        var dirs = new List<Vector2>();
        for (int i = 0; i < 4; i++) dirs.Add(SkillUtil.Rotate(Vector2.right, 45f + 90f * i));
        // 예고: 뿌리가 찍을 줄 + 찍는 자리 + X자 4줄
        BossFx.Line(c, dir, reach, 1.1f, warn);
        BossFx.Circle(tip, 1.2f, warn);
        foreach (Vector2 d in dirs) BossFx.Line(tip, d, armLen, width, warn);
        Transform root = MakeRootWhip(c, reach);
        for (float t = 0f; t < warn; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / warn);
            SetRoot(root, c, SkillUtil.Rotate(dir, -30f * (1f - k)), reach * (0.35f + 0.25f * k), 0.5f + 0.4f * k);
            yield return null;
        }
        // 쿵 (끝으로 찍기)
        for (float t = 0f; t < 0.06f; t += Time.deltaTime) { SetRoot(root, c, dir, reach * Mathf.Lerp(0.6f, 1.05f, t / 0.06f), 1f); yield return null; }
        SetRoot(root, c, dir, reach, 1f);
        ScreenShake.Add(0.3f, 0.35f);
        SkillFx.Burst(tip, 0.6f, 3f, new Color(0.55f, 0.4f, 0.25f, 0.8f), 0.4f);
        bool hit = false;
        if (player != null && (Vector2.Distance(tip, player.transform.position) <= 1.2f
            || KnightUtil.DistanceToSegment(player.transform.position, c, tip) <= 0.7f))
            hit = BossUtil.DamagePlayer(player, AttackDamage);
        // X자로 뿌리가 안에서 밖으로 솟음
        for (float s = 0.6f; s <= armLen; s += 0.9f)
        {
            foreach (Vector2 d in dirs)
                KnightUtil.Fx("root_spike", tip + d * s + Vector2.up * 0.4f, 1.6f, 0.4f, 0f, Color.white, false, null, 46);
            yield return new WaitForSeconds(0.04f);
        }
        if (!hit && player != null)
            foreach (Vector2 d in dirs)
                if (!hit && KnightUtil.DistanceToSegment(player.transform.position, tip, tip + d * armLen) <= width * 0.5f + 0.25f)
                    hit = BossUtil.DamagePlayer(player, AttackDamage);
        yield return new WaitForSeconds(0.15f);
        for (float t = 0f; t < 0.2f; t += Time.deltaTime) { SetRoot(root, c, dir, reach * (1f - t / 0.2f * 0.7f), 1f - t / 0.2f); yield return null; }
        if (root != null) Destroy(root.gameObject);
        // 씨앗 탄막 (머리 나뭇잎에서)
        yield return SeedBarrage();
    }

    // ───────── 오크 족장 ─────────

    private Vector2 ToPlayerDir()
    {
        Vector2 d = player != null ? ((Vector2)player.transform.position - (Vector2)transform.position).normalized : Vector2.right;
        return d == Vector2.zero ? Vector2.right : d;
    }

    // 일반 공격: 휘두르고 → 찍고
    private IEnumerator SwingSlam()
    {
        // 일반 공격: 멀면 휘두르기(부채꼴), 가까이 붙으면 찍기
        Vector2 dir = ToPlayerDir();
        float dist = player != null ? Vector2.Distance(transform.position, player.transform.position) : 99f;
        if (dist <= HitRadius + 1.6f)
        {
            SkillAnnounced?.Invoke("도끼 찍기");
            Vector2 front = (Vector2)transform.position + dir * (HitRadius * 0.6f + 0.6f);
            yield return SlamAt(front, 0.5f * TempoScale + 0.12f);
        }
        else
        {
            SkillAnnounced?.Invoke("도끼 휘두르기");
            yield return SweepAt(dir, HitRadius + 2.4f, 120f, 0.5f * TempoScale + 0.15f, new Color(1f, 0.8f, 0.55f));
        }
    }

    // 앞을 찍고 → 양옆으로 점점 크게 퍼짐 (크레센도)
    private IEnumerator Crescendo()
    {
        // 도약 강타: 플레이어 쪽으로 뛰어올라 찍고 → 찍은 자리에서 도넛 고리가 5번 바깥으로 퍼짐, 점점 크게 (크레센도)
        SkillAnnounced?.Invoke("도약 강타");
        Vector2 from = transform.position;
        Vector2 target = player.transform.position;
        Vector2 dir = (target - from).sqrMagnitude > 0.01f ? (target - from).normalized : Vector2.right;
        Vector2 side = new Vector2(-dir.y, dir.x);
        float landR = 1.9f;
        float air = 0.8f * TempoScale + 0.2f;
        BossFx.Circle(target, landR, air);
        Vector3 baseScale = transform.localScale;
        for (float t = 0f; t < air; t += Time.deltaTime)
        {
            float k = t / air;
            transform.position = Vector2.Lerp(from, target, k);
            transform.localScale = baseScale * (1f + 0.3f * Mathf.Sin(k * Mathf.PI)); // 뛰어오른 느낌
            yield return null;
        }
        transform.position = target;
        transform.localScale = baseScale;
        SkillFx.Burst(target, landR * 0.6f, landR * 2.4f, new Color(1f, 0.6f, 0.25f, 0.8f), 0.4f);
        SkillFx.Burst(target, landR * 1.6f, landR * 2.6f, new Color(0.55f, 0.4f, 0.25f, 0.6f), 0.45f, true);
        ScreenShake.Add(0.3f, 0.35f);
        if (player != null && Vector2.Distance(target, player.transform.position) <= landR)
            BossUtil.DamagePlayer(player, AttackDamage);
        // 도넛 고리 5번: 안쪽부터 바깥으로, 고리가 점점 두껍고 커짐
        float warn = 0.45f * TempoScale + 0.12f;
        float inner = landR;
        for (int k = 1; k <= 5; k++)
        {
            float width = 0.8f + 0.25f * k;
            StartCoroutine(RingAt(target, inner, inner + width, warn));
            inner += width;
            yield return new WaitForSeconds(0.2f);
        }
        yield return new WaitForSeconds(warn + 0.2f);
    }

    private IEnumerator RingAt(Vector2 c, float inner, float outer, float warn)
    {
        BossFx.Donut(c, inner, outer, warn);
        yield return new WaitForSeconds(warn);
        SkillFx.Burst(c, inner * 2f, outer * 2.1f, new Color(1f, 0.6f, 0.25f, 0.65f), 0.3f, true);
        ScreenShake.Add(0.08f + 0.02f * outer, 0.15f);
        if (player != null)
        {
            float d = Vector2.Distance(c, player.transform.position);
            if (d >= inner - 0.15f && d <= outer + 0.15f)
                BossUtil.DamagePlayer(player, AttackDamage);
        }
    }

    private IEnumerator BoomAt(Vector2 p, float r, float warn)
    {
        BossFx.Circle(p, r, warn);
        yield return new WaitForSeconds(warn);
        SkillFx.Burst(p, r * 0.5f, r * 2.2f, new Color(1f, 0.6f, 0.25f, 0.75f), 0.35f);
        SkillFx.Burst(p, r * 1.6f, r * 2.4f, new Color(0.55f, 0.4f, 0.25f, 0.6f), 0.4f, true); // 흙먼지 고리
        ScreenShake.Add(0.1f + 0.03f * r, 0.18f);
        if (player != null && Vector2.Distance(p, player.transform.position) <= r)
            BossUtil.DamagePlayer(player, AttackDamage);
    }

    // 주변 휘두르기 → 도넛 모양으로 바깥 폭발 (가운데로 들어가야 안전)
    private IEnumerator WhirlDonut()
    {
        SkillAnnounced?.Invoke("회전 베기");
        float inner = HitRadius + 1.5f, outer = inner + 3.4f;
        float warn = 0.6f * TempoScale + 0.15f;
        BossFx.Circle(transform.position, inner, warn);
        yield return new WaitForSeconds(warn);
        for (int i = 0; i < 3; i++)
        {
            KnightUtil.Fx("knight_spin", transform.position, inner * 2.1f, 0.25f, i * 120f, new Color(1f, 0.75f, 0.45f), false, transform, 45);
            if (i == 0 && player != null && Vector2.Distance(transform.position, player.transform.position) <= inner)
                BossUtil.DamagePlayer(player, AttackDamage);
            yield return new WaitForSeconds(0.12f);
        }
        SkillAnnounced?.Invoke("분쇄의 고리");
        Vector2 c = transform.position;
        float warn2 = 0.85f * TempoScale + 0.2f;
        BossFx.Donut(c, inner, outer, warn2);
        yield return new WaitForSeconds(warn2);
        for (int i = 0; i < 12; i++)
        {
            Vector2 p = c + SkillUtil.Rotate(Vector2.right, 30f * i) * ((inner + outer) * 0.5f);
            SkillFx.Burst(p, 0.4f, (outer - inner) * 1.2f, new Color(1f, 0.55f, 0.2f, 0.7f), 0.35f);
        }
        SkillFx.Burst(c, inner * 2f, outer * 2.2f, new Color(1f, 0.6f, 0.3f, 0.55f), 0.45f, true);
        ScreenShake.Add(0.28f, 0.35f);
        if (player != null)
        {
            float d = Vector2.Distance(c, player.transform.position);
            if (d >= inner - 0.2f && d <= outer)
                BossUtil.DamagePlayer(player, AttackDamage);
        }
        yield return new WaitForSeconds(0.3f);
    }

    // (망령 기마대장) 창 돌격: 나를 노리고 달려옴. 이때만 창이 길게 앞으로 뻗음
    private IEnumerator LanceRush()
    {
        SkillAnnounced?.Invoke("창 돌격");
        float lanceLen = HitRadius + 3.6f, lanceWidth = 0.7f;
        Vector2 dir = ToPlayerDir();
        float warn = 0.7f * TempoScale + 0.15f;
        // 조준: 창 길이만큼 예고 줄이 나를 따라다님
        Transform lance = MakeLance();
        for (float t = 0f; t < warn; t += Time.deltaTime)
        {
            dir = ToPlayerDir();
            SetLance(lance, dir, lanceLen * Mathf.Lerp(0.4f, 1f, t / warn), 0.35f + 0.4f * Mathf.PingPong(t * 6f, 1f));
            yield return null;
        }
        BossFx.Line(transform.position, dir, lanceLen + 4f, lanceWidth * 1.6f, 0.2f);
        yield return new WaitForSeconds(0.2f);
        // 돌격: 방향을 조금씩 틀며 쫓아옴
        float rush = 1.8f, speed = tier.moveSpeed * 3.4f * SpeedScale, turnRate = 140f, trail = 0f;
        bool hit = false;
        for (float t = 0f; t < rush; t += Time.deltaTime)
        {
            if (player == null) break;
            Vector2 want = ToPlayerDir();
            float ang = Vector2.SignedAngle(dir, want);
            dir = SkillUtil.Rotate(dir, Mathf.Clamp(ang, -turnRate * Time.deltaTime, turnRate * Time.deltaTime));
            transform.position = (Vector2)transform.position + dir * speed * Time.deltaTime;
            SetLance(lance, dir, lanceLen, 1f);
            Vector2 a = transform.position, b = a + dir * lanceLen;
            if (!hit && KnightUtil.DistanceToSegment(player.transform.position, a, b) <= lanceWidth * 0.5f + 0.3f)
            {
                hit = BossUtil.DamagePlayer(player, AttackDamage);
                if (hit) ScreenShake.Add(0.22f, 0.2f);
            }
            trail -= Time.deltaTime;
            if (trail <= 0f) { trail = 0.08f; SkillFx.Burst(transform.position, HitRadius * 1.4f, HitRadius * 0.6f, new Color(0.7f, 0.45f, 1f, 0.3f), 0.25f); }
            yield return null;
        }
        if (lance != null) Destroy(lance.gameObject);
        yield return new WaitForSeconds(0.2f);
    }

    private Transform activeLance;

    private Transform MakeLance()
    {
        if (activeLance != null) Destroy(activeLance.gameObject);
        var go = new GameObject("BossLance");
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = BossUtil.SquareLeft();
        sr.color = new Color(0.8f, 0.6f, 1f, 0.8f);
        sr.sortingOrder = 43;
        activeLance = go.transform;
        return go.transform;
    }

    private void SetLance(Transform lance, Vector2 dir, float length, float alpha)
    {
        if (lance == null) return;
        lance.position = transform.position;
        lance.rotation = SkillUtil.RotationFor(dir);
        lance.localScale = new Vector3(length, 0.28f, 1f);
        SpriteRenderer sr = lance.GetComponent<SpriteRenderer>();
        Color c = sr.color; c.a = alpha; sr.color = c;
    }

    // (망령 기마대장) 유령검 소환: 잡을 때까지 남아 있음
    private readonly List<EnemyHealth> ghostSwords = new List<EnemyHealth>();

    private IEnumerator GhostSwordSummon()
    {
        ghostSwords.RemoveAll(s => s == null || s.IsDead);
        int want = Mathf.Min(Phase >= 2 ? 2 : 1, 3 - ghostSwords.Count);
        if (want <= 0) { yield return Lance(); yield break; } // 이미 3개면 다른 기술
        SkillAnnounced?.Invoke("유령검 소환");
        for (float t = 0f; t < 0.4f; t += Time.deltaTime) yield return null;
        for (int i = 0; i < want; i++)
        {
            Vector2 pos = (Vector2)player.transform.position + SkillUtil.Rotate(Vector2.right, UnityEngine.Random.Range(0f, 360f)) * 3.2f;
            EnemyMovement m = SpawnMinion(pos, false);
            if (m == null) break;
            m.gameObject.AddComponent<BossMinion>();
            m.enabled = false;
            Rigidbody2D rb = m.GetComponent<Rigidbody2D>();
            if (rb != null) { rb.linearVelocity = Vector2.zero; rb.bodyType = RigidbodyType2D.Kinematic; }
            EnemyAppearance app = m.GetComponent<EnemyAppearance>();
            if (app != null) app.enabled = false;
            GhostSwordAI ai = m.gameObject.AddComponent<GhostSwordAI>();
            ai.Init(this, AttackDamage);
            EnemyHealth h = m.GetComponent<EnemyHealth>();
            ghostSwords.Add(h);
            StartCoroutine(SetMinionHp(h, Mathf.Max(25, Mathf.RoundToInt(MaxHp * 0.035f))));
            SkillFx.Burst(pos, 0.4f, 2.2f, new Color(0.75f, 0.5f, 1f, 0.6f), 0.4f);
            yield return new WaitForSeconds(0.15f);
        }
        yield return new WaitForSeconds(0.3f);
    }

    // (뿌리 포식자) 모든 큰 기술 마지막: 씨앗 탄막 (사방으로 2번, 두 번째는 사이사이로)
    // 설정: 뿌리 포식자 머리의 나뭇잎 사이에는 씨앗 주머니가 있음.
    //       큰 기술로 온몸을 크게 쓰고 나면 나뭇잎이 흔들리면서 씨앗이 사방으로 쏟아짐.
    //   → 큰 기술 3개 모두 끝나면: 머리 나뭇잎이 부르르 떨림(예고) → 나뭇잎에서 씨앗 탄막
    private IEnumerator SeedBarrage()
    {
        Vector2 crown = (Vector2)transform.position + Vector2.up * HitRadius * 0.7f;
        // 예고: 나뭇잎이 부르르 떨면서 초록 빛이 모임
        Vector3 baseScale = transform.localScale;
        float shake = 0.45f * TempoScale + 0.15f;
        SkillFx.Burst(crown, HitRadius * 1.6f, HitRadius * 0.4f, new Color(0.6f, 0.9f, 0.3f, 0.5f), shake);
        for (float t = 0f; t < shake; t += Time.deltaTime)
        {
            float w = Mathf.Sin(t * 60f) * 0.04f;
            transform.localScale = new Vector3(baseScale.x * (1f + w), baseScale.y * (1f - w), 1f);
            yield return null;
        }
        transform.localScale = baseScale;
        SkillAnnounced?.Invoke("씨앗 탄막");
        crown = (Vector2)transform.position + Vector2.up * HitRadius * 0.7f;
        SkillFx.Burst(crown, 0.4f, HitRadius * 2.2f, new Color(0.6f, 0.9f, 0.3f, 0.65f), 0.3f);
        yield return RandomBarrage(crown, new Color(0.6f, 0.85f, 0.3f), 1f);
    }

    // 탄막 모양을 매번 랜덤으로 (5가지): 엇갈린 원 / 회전 나선 / 나를 노린 부채 연사 / 흩뿌리기 / 꽃잎(빠른 탄 + 느린 탄)
    // power: 1 = 기본, 높을수록 탄이 많아짐 (페이즈 등)
    private IEnumerator RandomBarrage(Vector2 from, Color color, float power)
    {
        int kind = UnityEngine.Random.Range(0, 5);
        float rot = UnityEngine.Random.Range(0f, 360f);
        switch (kind)
        {
            case 0: // 엇갈린 원 2~3번
            {
                int count = Mathf.RoundToInt(14 * power), waves = power > 1.2f ? 3 : 2;
                for (int w = 0; w < waves; w++)
                {
                    float off = rot + w * (180f / count);
                    for (int i = 0; i < count; i++)
                        BossBullet.Spawn(from, SkillUtil.Rotate(Vector2.right, off + 360f / count * i), 5f, 13f, 1, color);
                    yield return new WaitForSeconds(0.3f);
                }
                break;
            }
            case 1: // 회전 나선 (팔 3~4개)
            {
                int arms = power > 1.2f ? 4 : 3, shots = Mathf.RoundToInt(10 * power);
                float spin = UnityEngine.Random.value < 0.5f ? 14f : -14f;
                for (int s = 0; s < shots; s++)
                {
                    for (int a = 0; a < arms; a++)
                        BossBullet.Spawn(from, SkillUtil.Rotate(Vector2.right, rot + s * spin + 360f / arms * a), 4.6f, 13f, 1, color);
                    yield return new WaitForSeconds(0.08f);
                }
                break;
            }
            case 2: // 나를 노린 부채 연사 3번
            {
                for (int v = 0; v < 3; v++)
                {
                    Vector2 aim = player != null ? ((Vector2)player.transform.position - from).normalized : Vector2.right;
                    if (aim == Vector2.zero) aim = Vector2.right;
                    int n = Mathf.RoundToInt(7 * power);
                    for (int i = 0; i < n; i++)
                        BossBullet.Spawn(from, SkillUtil.Rotate(aim, Mathf.Lerp(-40f, 40f, n == 1 ? 0.5f : i / (n - 1f))), 6f, 13f, 1, color);
                    yield return new WaitForSeconds(0.35f);
                }
                break;
            }
            case 3: // 흩뿌리기 (방향·속도 랜덤)
            {
                int n = Mathf.RoundToInt(30 * power);
                for (int i = 0; i < n; i++)
                {
                    BossBullet.Spawn(from, SkillUtil.Rotate(Vector2.right, UnityEngine.Random.Range(0f, 360f)), UnityEngine.Random.Range(3.2f, 6.5f), 13f, 1, color);
                    if (i % 6 == 5) yield return new WaitForSeconds(0.06f);
                }
                yield return new WaitForSeconds(0.2f);
                break;
            }
            default: // 꽃잎: 빠른 탄과 느린 탄이 겹쳐서 나감
            {
                int count = Mathf.RoundToInt(12 * power);
                for (int i = 0; i < count; i++)
                {
                    Vector2 d = SkillUtil.Rotate(Vector2.right, rot + 360f / count * i);
                    BossBullet.Spawn(from, d, 6.5f, 13f, 1, color);
                    BossBullet.Spawn(from, SkillUtil.Rotate(d, 180f / count), 3.2f, 13f, 1, color, 0.45f);
                }
                yield return new WaitForSeconds(0.4f);
                break;
            }
        }
    }
}

// 보스가 부른 특수 몹 표시 (MobThemes가 겉모습을 바꾸지 않게)
public class BossMinion : MonoBehaviour { }

public class BossMinionAnim : MonoBehaviour
{
    public Sprite[] frames;
    private SpriteRenderer sr;
    private float t;
    private void Awake() { sr = GetComponent<SpriteRenderer>(); }
    private void LateUpdate()
    {
        if (sr == null || frames == null || frames.Length == 0) return;
        t += Time.deltaTime * 6f;
        sr.sprite = frames[(int)t % frames.Length];
    }
}

// 유령검: 플레이어 주위를 맴돌다가 3초마다 예고 줄 → 찌르며 돌진. 잡으면(체력 0) 사라짐
public class GhostSwordAI : MonoBehaviour
{
    private BossController owner;
    private int damage;
    private EnemyHealth health;
    private Transform blade;
    private SpriteRenderer bladeSr;
    private float orbitAngle, timer;
    private bool attacking;

    public void Init(BossController boss, int dmg)
    {
        owner = boss; damage = dmg;
        health = GetComponent<EnemyHealth>();
        orbitAngle = UnityEngine.Random.Range(0f, 360f);
        timer = 1.5f + UnityEngine.Random.value;
        SpriteRenderer body = GetComponent<SpriteRenderer>();
        var go = new GameObject("GhostBlade");
        blade = go.transform;
        blade.SetParent(transform, false);
        bladeSr = go.AddComponent<SpriteRenderer>();
        Sprite[] f = SkillFx.Frames("ghost_sword");
        if (f != null)
        {
            Texture2D tex = f[0].texture;
            bladeSr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.height / 1.8f);
        }
        else bladeSr.sprite = BossUtil.Square();
        bladeSr.color = new Color(0.8f, 0.6f, 1f, 0.9f);
        if (body != null)
        {
            bladeSr.sortingLayerID = body.sortingLayerID;
            bladeSr.sortingOrder = body.sortingOrder + 1;
            body.color = new Color(1f, 1f, 1f, 0f); // 원래 몹 그림은 안 보이게 (피격 판정·체력바는 그대로)
        }
    }

    private void Update()
    {
        if (health != null && health.IsDead) return;
        PlayerHealth p = BossUtil.Player();
        if (p == null || attacking) return;
        Vector2 me = transform.position, pp = p.transform.position;
        // 맴돌기
        orbitAngle += 50f * Time.deltaTime;
        Vector2 want = pp + SkillUtil.Rotate(Vector2.right, orbitAngle) * 3.2f;
        transform.position = Vector2.MoveTowards(me, want, 4f * Time.deltaTime);
        Aim(pp - (Vector2)transform.position);
        blade.localPosition = new Vector3(0f, 0.08f * Mathf.Sin(Time.time * 4f), 0f);
        timer -= Time.deltaTime;
        if (timer <= 0f) StartCoroutine(Stab());
    }

    private void Aim(Vector2 dir)
    {
        if (dir.sqrMagnitude < 0.0001f) return;
        blade.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
    }

    private System.Collections.IEnumerator Stab()
    {
        attacking = true;
        PlayerHealth p = BossUtil.Player();
        Vector2 from = transform.position;
        Vector2 dir = p != null ? ((Vector2)p.transform.position - from).normalized : Vector2.right;
        if (dir == Vector2.zero) dir = Vector2.right;
        const float length = 6f, width = 0.8f, warn = 0.75f;
        BossFx.Line(from, dir, length, width, warn);
        for (float t = 0f; t < warn; t += Time.deltaTime)
        {
            if (health != null && health.IsDead) yield break;
            Aim(dir);
            blade.localPosition = (Vector3)(-dir * 0.3f * (t / warn)); // 뒤로 당겼다가
            yield return null;
        }
        blade.localPosition = Vector3.zero;
        bool hit = false;
        for (float t = 0f; t < 0.22f; t += Time.deltaTime)
        {
            if (health != null && health.IsDead) yield break;
            transform.position = Vector2.Lerp(from, from + dir * length, t / 0.22f);
            if (!hit && p != null && Vector2.Distance(transform.position, p.transform.position) <= 0.75f)
                hit = BossUtil.DamagePlayer(p, damage);
            yield return null;
        }
        transform.position = from + dir * length;
        timer = 3f;
        attacking = false;
    }
}
