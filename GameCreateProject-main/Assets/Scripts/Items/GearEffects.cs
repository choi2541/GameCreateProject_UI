using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 장비 세트 능력 + 무기 효과. PlayerEquipment가 Player에 자동으로 붙여 줍니다.
// 팀 코드(PlayerHealth, AutoAttack, EnemyHealth 등)는 고치지 않고, 값만 읽고 바꿉니다(리플렉션).
//   수치는 전부 Inspector(플레이 중 Player 선택)에서 바꿀 수 있어요. 설명 글은 ItemInfo.SetText.
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public class GearEffects : MonoBehaviour
{
    public static GearEffects Instance { get; private set; }

    [Header("사냥꾼 (에픽)")]
    [SerializeField] private float hunterBossHelm = 3f;
    [SerializeField] private float hunterFirstHit = 5f;
    [SerializeField] private float hunterRange = 5f;
    [SerializeField] private float hunterCrowd = 3f;
    [SerializeField, Min(1)] private int hunterCrowdCount = 5;
    [SerializeField] private float hunterCrowdRadius = 3f;
    [SerializeField] private float hunterBoss2 = 3f;
    [SerializeField] private float hunterLowHp4 = 10f;
    [SerializeField, Range(0f, 1f)] private float hunterLowHpRatio = 0.2f;

    [Header("수확 (에픽)")]
    [SerializeField] private float harvestOrbHelm = 20f;
    [SerializeField, Min(1)] private int harvestLevelStep = 5;
    [SerializeField] private float harvestOrbSpeed = 5f;
    [SerializeField] private float harvestOrbSpeedSeconds = 1f;
    [Tooltip("수확 신발: 몬스터가 장비를 떨어뜨릴 확률 배수")]
    [SerializeField, Min(1f)] private float harvestMobDrop = 2f;
    [SerializeField] private float harvestPushRadius = 3f, harvestPushDistance = 1.2f;
    [SerializeField] private float harvestOrb4 = 30f;

    [Header("철벽 (에픽)")]
    [SerializeField] private int bulwarkDefHelm = 2;
    [SerializeField] private float bulwarkInvincible = 0.1f;
    [SerializeField] private int bulwarkHealth = 1;
    [SerializeField] private int bulwarkLowDef = 5;
    [SerializeField] private int bulwarkDef2 = 3;
    [SerializeField] private float bulwarkPen4 = 5f;

    [Header("피의 서약 (레전드)")]
    [SerializeField, Range(0f, 1f)] private float bloodHealChance = 0.02f;
    [Tooltip("피의 서약 갑옷: 입고 있는 동안 레벨업마다 최대 체력 +이만큼 (벗으면 빠짐)")]
    [SerializeField] private int bloodHealth = 2;
    private int bloodLevels; // 피의 서약 갑옷을 입고 오른 레벨 수
    [SerializeField] private float bloodRetaliateRadius = 2f, bloodRetaliatePercent = 50f;
    [SerializeField] private float bloodLowSpeed = 15f;
    [SerializeField] private float bloodLowDamage2 = 10f;
    [SerializeField, Range(0f, 1f)] private float bloodReviveHp = 0.3f;

    [Header("질풍 (레전드)")]
    [SerializeField] private float galeKillSpeed = 3f;
    [SerializeField, Min(1)] private int galeKillStacks = 5;
    [SerializeField] private float galeKillSeconds = 3f;
    [SerializeField] private float galeComboSpeed = 2f;
    [SerializeField, Min(1)] private int galeComboStacks = 5;
    [SerializeField] private float galeMoveSpeed = 5f;
    [SerializeField, Min(1)] private int galeEveryNth = 5;
    [SerializeField] private float galeSpeed2 = 5f;

    [Header("수호 (레전드)")]
    [SerializeField] private float guardianShieldSeconds = 30f;
    [SerializeField] private float guardianRingRadius = 2.5f;
    [SerializeField] private float guardianRingPercent = 30f;
    [SerializeField] private float guardianReflectPercent = 50f, guardianReflectRadius = 1f;
    [SerializeField] private float guardianRing2 = 20f, guardianShield2 = 5f;
    [SerializeField] private float guardianBurstPercent = 300f;

    [Header("심판의 그림자 (레전드 · 그림자 궁수)")]
    [SerializeField] private float shadowLowHpDamage = 8f;
    [SerializeField] private float shadowCritGuard = 0.5f;
    [SerializeField] private float shadowKillNext = 15f;
    [SerializeField] private float shadowDashSpeed = 15f, shadowDashSeconds = 1f;
    [SerializeField] private float shadowBoss2 = 5f;
    [SerializeField] private float shadowBurstPercent = 100f, shadowBurstRadius = 1.6f;

    [Header("원소의 서약 (레전드 · 마검사)")]
    [SerializeField] private float elementDuration = 20f;
    [SerializeField] private float elementSwapSpeed = 10f, elementSwapSeconds = 2f;
    [SerializeField] private float elementDashDistance = 20f;
    [SerializeField] private float elementDamage2 = 10f;
    [SerializeField, Min(1)] private int elementEveryNth = 5;
    [SerializeField] private float elementBurstPercent = 150f, elementBurstRadius = 1.8f;

    // 다른 코드가 읽는 값
    public static float ElementDurationMul => Instance != null && Instance.elemHelm ? 1f + Instance.elementDuration / 100f : 1f;
    public static bool ElementTrailLinger => Instance != null && Instance.elemBoots;

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo dashSpeedField = typeof(PlayerMovement).GetField("dashSpeed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo hpField = typeof(PlayerHealth).GetField("currentHealth", Any);
    private static readonly FieldInfo deadField = typeof(PlayerHealth).GetField("isDead", Any);
    private static readonly FieldInfo invincibleField = typeof(PlayerHealth).GetField("invincibleTime", Any);
    private static readonly FieldInfo orbField = typeof(ExperienceDropManager).GetField("attractionRadius", Any);
    private static readonly FieldInfo meleeTimer = typeof(AutoAttack).GetField("attackTimer", Any);
    private static readonly FieldInfo shotTime = typeof(AutoProjectileAttack).GetField("nextShotTime", Any);

    private PlayerHealth health;
    private PlayerMovement movement;
    private PlayerEquipment eq;
    private PlayerProgression progression;
    private Rigidbody2D body;
    private AutoAttack melee;
    private AutoProjectileAttack shooter;

    // 입고 있는 효과 (장비가 바뀔 때 다시 계산)
    private bool hunterHelm, hunterTop, hunterBottom, hunterBoots, hunter2, hunter4;
    private bool harvestHelm, harvestTop, harvestBottom, harvestBoots, harvest2, harvest4;
    private bool bulwarkHelm, bulwarkTop, bulwarkBottom, bulwarkBoots, bulwark2, bulwark4;
    private bool bloodHelm, bloodTop, bloodBottom, bloodBoots, blood2, blood4;
    private bool galeHelm, galeTop, galeBottom, galeBoots, gale2, gale4;
    private bool guardHelm, guardTop, guardBottom, guardBoots, guard2, guard4;
    private bool shadowHelm, shadowTop, shadowBottom, shadowBoots, shadow2, shadow4;
    private bool elemHelm, elemTop, elemBottom, elemBoots, elem2, elem4;
    private float shadowGuardUntil, shadowDashUntil, elemSwapUntil;
    private bool shadowNextBonus, shadowBursting;
    private int elemSwings;
    private float dashSpeedBase = -1f, dashSpeedWritten = -1f;

    private int lastHp = -1;
    private float lastTimeScale = 1f;
    private bool meleeWasEnabled;
    private bool reviveUsed;
    private bool shieldReady = true;
    private float shieldTimer;
    private readonly List<float> killStacks = new List<float>();
    private int combo;
    private float comboUntil, nextComboAt;
    private float orbSpeedUntil;
    private int levelCounter;
    private int attackCounter;
    private float lastMelee, lastShot;
    private float ringTimer;
    private float crowdCheckAt;
    private int crowdNearby;
    private float damageCarry;
    private float nextRecalc;

    // 값 되돌리기용 (다른 코드가 바꾸면 그 값을 새 기준으로)
    private float invBase = -1f, invWritten = -1f;
    private float orbBase = -1f, orbWritten = -1f;
    private float massBase = -1f;
    private float appliedMove = float.NaN, appliedSpeed = float.NaN;
    private int appliedLowDef = -1;

    private SpriteRenderer ringView, ringFill, shieldView;

    public static float MobDropMultiplier => Instance != null && Instance.harvestBoots ? Instance.harvestMobDrop : 1f;
    public bool ShieldReady => guardHelm && shieldReady;
    public bool ReviveUsed { get => reviveUsed; set => reviveUsed = value; } // 저장용

    private void Awake() { Instance = this; }

    private void Start()
    {
        health = GetComponent<PlayerHealth>();
        movement = GetComponent<PlayerMovement>();
        body = GetComponent<Rigidbody2D>();
        melee = GetComponentInChildren<AutoAttack>(true);
        shooter = GetComponentInChildren<AutoProjectileAttack>(true);
        eq = PlayerEquipment.Ensure();
        progression = PlayerProgression.Instance;
        if (eq != null) eq.Changed += Recalc;
        if (health != null) health.Damaged += OnContactHit;
        if (progression != null) { progression.LeveledUp += OnLeveledUp; progression.Changed += OnProgress; }
        if (GameSession.Instance != null) GameSession.Instance.KillRegistered += OnKill;
        DamageTracker.EnemyDamaged += OnEnemyDamaged;
        ArcherBranchUtilHook(true);
        if (health != null) lastHp = health.CurrentHealth;
        Recalc();
    }

    private void OnDestroy()
    {
        if (eq != null) eq.Changed -= Recalc;
        if (health != null) health.Damaged -= OnContactHit;
        if (progression != null) { progression.LeveledUp -= OnLeveledUp; progression.Changed -= OnProgress; }
        if (GameSession.Instance != null) GameSession.Instance.KillRegistered -= OnKill;
        DamageTracker.EnemyDamaged -= OnEnemyDamaged;
        ArcherBranchUtilHook(false);
        if (Instance == this) Instance = null;
    }

    // ───────── 장비가 바뀔 때 ─────────

    private bool W(GearSet s, ArmorSlot slot) => eq != null && eq.Wears(s, slot);
    private int N(GearSet s) => eq != null ? eq.SetCount(s) : 0;

    private void Recalc()
    {
        if (this == null || eq == null) return; // 지워진 뒤에 불리면 무시
        hunterHelm = W(GearSet.Hunter, ArmorSlot.Helmet); hunterTop = W(GearSet.Hunter, ArmorSlot.Top);
        hunterBottom = W(GearSet.Hunter, ArmorSlot.Bottom); hunterBoots = W(GearSet.Hunter, ArmorSlot.Boots);
        hunter2 = N(GearSet.Hunter) >= 2; hunter4 = N(GearSet.Hunter) >= 4;
        harvestHelm = W(GearSet.Harvest, ArmorSlot.Helmet); harvestTop = W(GearSet.Harvest, ArmorSlot.Top);
        harvestBottom = W(GearSet.Harvest, ArmorSlot.Bottom); harvestBoots = W(GearSet.Harvest, ArmorSlot.Boots);
        harvest2 = N(GearSet.Harvest) >= 2; harvest4 = N(GearSet.Harvest) >= 4;
        bulwarkHelm = W(GearSet.Bulwark, ArmorSlot.Helmet); bulwarkTop = W(GearSet.Bulwark, ArmorSlot.Top);
        bulwarkBottom = W(GearSet.Bulwark, ArmorSlot.Bottom); bulwarkBoots = W(GearSet.Bulwark, ArmorSlot.Boots);
        bulwark2 = N(GearSet.Bulwark) >= 2; bulwark4 = N(GearSet.Bulwark) >= 4;
        bloodHelm = W(GearSet.BloodOath, ArmorSlot.Helmet); bloodTop = W(GearSet.BloodOath, ArmorSlot.Top);
        bloodBottom = W(GearSet.BloodOath, ArmorSlot.Bottom); bloodBoots = W(GearSet.BloodOath, ArmorSlot.Boots);
        blood2 = N(GearSet.BloodOath) >= 2; blood4 = N(GearSet.BloodOath) >= 4;
        galeHelm = W(GearSet.Gale, ArmorSlot.Helmet); galeTop = W(GearSet.Gale, ArmorSlot.Top);
        galeBottom = W(GearSet.Gale, ArmorSlot.Bottom); galeBoots = W(GearSet.Gale, ArmorSlot.Boots);
        gale2 = N(GearSet.Gale) >= 2; gale4 = N(GearSet.Gale) >= 4;
        guardHelm = W(GearSet.Guardian, ArmorSlot.Helmet); guardTop = W(GearSet.Guardian, ArmorSlot.Top);
        guardBottom = W(GearSet.Guardian, ArmorSlot.Bottom); guardBoots = W(GearSet.Guardian, ArmorSlot.Boots);
        guard2 = N(GearSet.Guardian) >= 2; guard4 = N(GearSet.Guardian) >= 4;
        shadowHelm = W(GearSet.Shadow, ArmorSlot.Helmet); shadowTop = W(GearSet.Shadow, ArmorSlot.Top);
        shadowBottom = W(GearSet.Shadow, ArmorSlot.Bottom); shadowBoots = W(GearSet.Shadow, ArmorSlot.Boots);
        shadow2 = N(GearSet.Shadow) >= 2; shadow4 = N(GearSet.Shadow) >= 4;
        elemHelm = W(GearSet.Element, ArmorSlot.Helmet); elemTop = W(GearSet.Element, ArmorSlot.Top);
        elemBottom = W(GearSet.Element, ArmorSlot.Bottom); elemBoots = W(GearSet.Element, ArmorSlot.Boots);
        elem2 = N(GearSet.Element) >= 2; elem4 = N(GearSet.Element) >= 4;
        ApplyDashDistance();

        PlayerDefense defense = PlayerDefense.Ensure();
        if (defense != null)
        {
            defense.SetBonus("set", (bulwarkHelm ? bulwarkDefHelm : 0) + (bulwark2 ? bulwarkDef2 : 0));
            defense.PenetrationReduction = bulwark4 ? bulwarkPen4 : 0f;
        }

        StatEffects.ExtraHealth = (bulwarkBottom ? bulwarkHealth : 0) + (bloodTop ? bloodHealth * bloodLevels : 0);
        StatEffects.ExtraRangePercent = hunterBottom ? hunterRange : 0f;
        StatEffects.ExtraDamagePercent = eq.WeaponDamagePercent;
        appliedSpeed = float.NaN; // 공격 속도도 다시 계산
        UpdateDynamic();
        StatEffects.Refresh();

        ApplyInvincible();
        ApplyOrbRadius();
        ApplyMass();
        UpdateViews();
    }

    private void ApplyInvincible()
    {
        if (health == null || invincibleField == null) return;
        float now = (float)invincibleField.GetValue(health);
        if (invBase < 0f || Mathf.Abs(now - invWritten) > 0.0001f) invBase = now;
        invWritten = invBase + (bulwarkTop ? bulwarkInvincible : 0f);
        invincibleField.SetValue(health, invWritten);
    }

    private void ApplyOrbRadius()
    {
        ExperienceDropManager orbs = ExperienceDropManager.Instance;
        if (orbs == null || orbField == null) return;
        float now = (float)orbField.GetValue(orbs);
        if (orbBase < 0f || Mathf.Abs(now - orbWritten) > 0.0001f) orbBase = now;
        orbWritten = orbBase * (1f + ((harvestHelm ? harvestOrbHelm : 0f) + (harvest4 ? harvestOrb4 : 0f)) / 100f);
        orbField.SetValue(orbs, orbWritten);
    }

    // 원소의 서약 하의: 대쉬 속도(=거리) +20%. 다른 코드가 바꾸면 그 값을 새 기준으로
    private void ApplyDashDistance()
    {
        if (movement == null || dashSpeedField == null || dashSpeedField.FieldType != typeof(float)) return;
        float now = (float)dashSpeedField.GetValue(movement);
        if (dashSpeedBase < 0f || Mathf.Abs(now - dashSpeedWritten) > 0.0001f) dashSpeedBase = now;
        dashSpeedWritten = dashSpeedBase * (elemBottom ? 1f + elementDashDistance / 100f : 1f);
        dashSpeedField.SetValue(movement, dashSpeedWritten);
    }

    private void ApplyMass()
    {
        if (body == null || body.bodyType != RigidbodyType2D.Dynamic) return;
        if (massBase < 0f) massBase = body.mass;
        body.mass = guardBoots ? massBase * 1000f : massBase; // 밀려나지 않음
    }

    // ───────── 매 프레임 ─────────

    private void Update()
    {
        if (eq == null || health == null) return;
        if (Time.unscaledTime >= nextRecalc)
        {
            nextRecalc = Time.unscaledTime + 0.5f;
            Recalc(); // 3차 전직 등으로 무기 맞춤이 바뀌는 경우
        }
        if (health.IsDead) return;

        UpdateDynamic();
        UpdateShield();
        UpdateRing();
        DetectAttacks();
        UpdateViews();
    }

    private void LateUpdate()
    {
        if (health == null) return;
        if (!health.IsDead) lastHp = health.CurrentHealth;
        if (Time.timeScale > 0f) lastTimeScale = Time.timeScale;
        if (melee != null && !health.IsDead) meleeWasEnabled = melee.enabled;
    }

    private float HpRatio => health != null && health.MaxHealth > 0 ? (float)health.CurrentHealth / health.MaxHealth : 1f;

    private void UpdateDynamic()
    {
        float now = Time.time;
        killStacks.RemoveAll(t => t <= now);
        if (now > comboUntil) combo = 0;

        float move = (harvestBottom && now < orbSpeedUntil ? harvestOrbSpeed : 0f)
                   + (bloodBoots && HpRatio <= 0.3f ? bloodLowSpeed : 0f)
                   + (shadowBoots && now < shadowDashUntil ? shadowDashSpeed : 0f);
        bool moving = movement != null && movement.CurrentMoveInput.sqrMagnitude > 0.01f;
        float speed = (eq != null ? eq.WeaponAttackSpeed : 0f)
                    + (gale2 ? galeSpeed2 : 0f)
                    + (galeHelm ? galeKillSpeed * killStacks.Count : 0f)
                    + (galeTop ? galeComboSpeed * combo : 0f)
                    + (galeBottom && moving ? galeMoveSpeed : 0f)
                    + (elemTop && now < elemSwapUntil ? elementSwapSpeed : 0f);

        if (move != appliedMove || speed != appliedSpeed)
        {
            appliedMove = move;
            appliedSpeed = speed;
            StatEffects.ExtraMovePercent = move;
            StatEffects.ExtraAttackSpeedPercent = speed;
            StatEffects.Refresh();
        }

        int lowDef = bulwarkBoots && HpRatio <= 0.3f ? bulwarkLowDef : 0;
        if (lowDef != appliedLowDef)
        {
            appliedLowDef = lowDef;
            PlayerDefense.Ensure()?.SetBonus("set_low", lowDef);
        }
    }

    // ───────── 보호막 (수호 투구) ─────────

    private float ShieldCooldown => Mathf.Max(1f, guardianShieldSeconds - (guard2 ? guardianShield2 : 0f));

    private void UpdateShield()
    {
        if (!guardHelm) { shieldReady = true; shieldTimer = 0f; return; }
        if (shieldReady) return;
        shieldTimer -= Time.deltaTime;
        if (shieldTimer <= 0f) shieldReady = true;
    }

    private bool TryShield()
    {
        if (!guardHelm || !shieldReady) return false;
        shieldReady = false;
        shieldTimer = ShieldCooldown;
        Vector2 at = transform.position;
        SkillFx.Burst(at, 0.8f, 2.2f, new Color(0.5f, 0.85f, 1f, 0.9f), 0.3f, true, 66);
        KnightUtil.Fx("gear_shield", at + Vector2.up * 0.5f, 2.6f, 0.5f, 0f, Color.white, false, transform, 66); // 금빛 보호막이 깨짐
        if (guard4) RingBurst();
        return true;
    }

    // ───────── 에너지 고리 (수호 상의) ─────────

    private float RingRadius => guardianRingRadius * (1f + (guard2 ? guardianRing2 : 0f) / 100f);

    private void UpdateRing()
    {
        if (!guardTop) return;
        ringTimer -= Time.deltaTime;
        if (ringTimer > 0f) return;
        ringTimer = 1f;
        int dmg = Mathf.Max(1, Mathf.RoundToInt(AttackPower() * guardianRingPercent / 100f));
        int hit = SkillUtil.DamageInRadius(Container, transform.position, RingRadius, dmg);
        if (hit > 0 && ringView != null) ringView.color = new Color(0.55f, 0.9f, 1f, 0.9f);
    }

    private void RingBurst()
    {
        int dmg = Mathf.Max(1, Mathf.RoundToInt(AttackPower() * guardianBurstPercent / 100f));
        SkillUtil.DamageInRadius(Container, transform.position, RingRadius, dmg);
        SkillFx.Burst(transform.position, 0.5f, RingRadius * 2f, new Color(0.55f, 0.9f, 1f, 0.95f), 0.35f, true, 66);
        ScreenShake.Add(0.12f, 0.2f);
    }

    // ───────── 공격 감지 (질풍 신발: 5번째 공격마다 화살 추가) ─────────

    private void DetectAttacks()
    {
        bool fired = false;
        if (melee != null && melee.isActiveAndEnabled && meleeTimer != null)
        {
            float t = (float)meleeTimer.GetValue(melee);
            if (t > lastMelee + 0.05f && t > 0.12f) fired = true;
            lastMelee = t;
        }
        if (shooter != null && shooter.isActiveAndEnabled && shotTime != null)
        {
            float t = (float)shotTime.GetValue(shooter);
            if (t > lastShot + 0.05f && t - Time.time > 0.12f) fired = true;
            lastShot = t;
        }
        if (!fired || !galeBoots) return;

        attackCounter++;
        bool full = gale4 && galeHelm && killStacks.Count >= galeKillStacks;
        if (full) ExtraArrow(true);
        else if (attackCounter % galeEveryNth == 0) ExtraArrow(false);
    }

    private void ExtraArrow(bool pierce)
    {
        Vector2 from = transform.position;
        EnemyHealth target = SkillUtil.Nearest(Container, from, 9f);
        if (target == null) return;
        Vector2 dir = ((Vector2)target.transform.position - from).normalized;
        SkillProjectile.Spawn(SkillUtil.ArrowSprite(), new Color(0.65f, 1f, 0.92f), from, dir, 17f, 9f,
            Mathf.Max(1, AttackPower()), 0.28f, pierce, false, Container, 1f);
    }

    // ───────── 이벤트 ─────────

    private void OnKill()
    {
        if (this == null || health == null || health.IsDead) return;
        if (bloodHelm && Random.value < bloodHealChance) DamageTracker.HealPlayer(1);
        if (shadowBottom) shadowNextBonus = true;
        if (shadow4 && !shadowBursting) ShadowBurst();
        if (galeHelm)
        {
            if (killStacks.Count >= galeKillStacks) killStacks.RemoveAt(0);
            killStacks.Add(Time.time + galeKillSeconds);
        }
    }

    private int lastExp = -1, lastLevel = -1;
    private void OnProgress()
    {
        if (this == null || progression == null) return;
        bool gained = lastLevel >= 0 && (progression.Level > lastLevel || progression.Experience > lastExp);
        lastLevel = progression.Level;
        lastExp = progression.Experience;
        if (gained) orbSpeedUntil = Time.time + harvestOrbSpeedSeconds;
    }

    private void OnLeveledUp(int levels)
    {
        if (this == null) return;
        if (bloodTop) { bloodLevels += levels; Recalc(); }
        if (!harvestTop && !harvest2) return;
        levelCounter += levels;
        int times = 0;
        while (levelCounter >= harvestLevelStep) { levelCounter -= harvestLevelStep; times++; }
        if (times <= 0) return;
        if (harvestTop) DamageTracker.HealPlayer(times);
        if (harvest2) PushEnemies();
    }

    private void PushEnemies()
    {
        Vector2 center = transform.position;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(Container);
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || e.IsDead) continue;
            Vector2 d = (Vector2)e.transform.position - center;
            float dist = d.magnitude;
            if (dist > harvestPushRadius || dist < 0.001f) continue;
            e.transform.position = (Vector2)e.transform.position + d / dist * harvestPushDistance;
        }
        SkillFx.Burst(center, 0.5f, harvestPushRadius * 2f, new Color(0.6f, 0.95f, 0.5f, 0.7f), 0.3f, true, 66);
    }

    // 적이 맞았을 때: 세트 조건에 맞으면 피해를 조금 더 줌 (팀 EnemyHealth를 고치지 않고 추가 피해로)
    private void OnEnemyDamaged(EnemyHealth enemy, int amount, Vector3 position)
    {
        if (this == null || enemy == null || amount <= 0) return;
        if (galeTop && Time.time >= nextComboAt)
        {
            nextComboAt = Time.time + 0.3f;
            combo = Mathf.Min(galeComboStacks, combo + 1);
        }
        comboUntil = Time.time + 1.5f;

        float pct = 0f;
        bool boss = enemy.GetComponent<BossController>() != null;
        if (boss && hunterHelm) pct += hunterBossHelm;
        if (boss && hunter2) pct += hunterBoss2;
        if ((hunterTop || hunter4) && BossUtil.TryGetHp(enemy, out int cur, out int max) && max > 0)
        {
            if (hunterTop && cur + amount >= max) pct += hunterFirstHit;
            if (hunter4 && cur <= max * hunterLowHpRatio) pct += hunterLowHp4;
        }
        if (hunterBoots)
        {
            if (Time.time >= crowdCheckAt) { crowdCheckAt = Time.time + 0.25f; crowdNearby = CountNearby(hunterCrowdRadius); }
            if (crowdNearby >= hunterCrowdCount) pct += hunterCrowd;
        }
        if (blood2 && HpRatio <= 0.5f) pct += bloodLowDamage2;
        if (boss && shadow2) pct += shadowBoss2;
        if (shadowHelm && BossUtil.TryGetHp(enemy, out int sc, out int sm) && sm > 0 && sc <= sm * 0.5f) pct += shadowLowHpDamage;
        if (shadowBottom && shadowNextBonus) { shadowNextBonus = false; pct += shadowKillNext; }
        if (elem2 && KnightJobSystem.Instance != null && KnightJobSystem.Instance.Branch == KnightBranch.Spellblade) pct += elementDamage2;
        if (pct <= 0f) return;

        damageCarry += amount * pct / 100f;
        int extra = Mathf.FloorToInt(damageCarry);
        if (extra <= 0 || enemy.IsDead) return;
        damageCarry -= extra;
        enemy.TakeDamage(extra);
        DamageProbe probe = enemy.GetComponent<DamageProbe>(); // 추가 피해가 다시 감지되지 않게
        if (probe != null && DamageTracker.TryReadHp(enemy, out int hp)) probe.LastHp = hp;
    }

    private int CountNearby(float radius)
    {
        int n = 0;
        Vector2 c = transform.position;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(Container);
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && !list[i].IsDead && Vector2.Distance(c, list[i].transform.position) <= radius) n++;
        return n;
    }

    // ───────── 맞았을 때 (팀 PlayerHealth 접촉 피해: 이미 체력이 깎인 뒤 알려 줌) ─────────

    private void OnContactHit()
    {
        if (this == null || health == null) return;
        bool died = health.IsDead;
        if (Time.time < shadowGuardUntil) { Restore(Mathf.Max(1, lastHp), died); return; }
        if (TryShield())
        {
            Restore(Mathf.Max(1, lastHp), died);
            return;
        }
        if (died)
        {
            if (TryRevive()) return;
            return;
        }
        AfterHit();
    }

    private bool TryRevive()
    {
        if (!blood4 || reviveUsed || health == null) return false;
        reviveUsed = true;
        int hp = Mathf.Max(1, Mathf.CeilToInt(health.MaxHealth * bloodReviveHp));
        Restore(hp, health.IsDead);
        SkillFx.Burst(transform.position, 0.6f, 3f, new Color(1f, 0.25f, 0.3f, 0.95f), 0.45f, true, 66);
        KnightUtil.Fx("gear_revive", (Vector2)transform.position + Vector2.up * 0.9f, 3f, 0.7f, 0f, Color.white, false, transform, 66); // 붉은 심장 (버팀)
        return true;
    }

    // 체력을 되돌리고, 죽었으면 살려 냄 (팀 PlayerHealth.Die가 끈 것들을 다시 켬)
    private void Restore(int hp, bool wasDead)
    {
        if (hpField != null) hpField.SetValue(health, Mathf.Clamp(hp, 1, health.MaxHealth));
        if (wasDead)
        {
            if (deadField != null) deadField.SetValue(health, false);
            if (movement != null) movement.enabled = true;
            if (melee != null && meleeWasEnabled) melee.enabled = true;
            Time.timeScale = lastTimeScale > 0f ? lastTimeScale : 1f;
        }
        BossUtil.GiveInvincibility(health);
        lastHp = health.CurrentHealth;
    }

    private void AfterHit()
    {
        int atk = AttackPower();
        if (bloodBottom)
            SkillUtil.DamageInRadius(Container, transform.position, bloodRetaliateRadius, Mathf.Max(1, Mathf.RoundToInt(atk * bloodRetaliatePercent / 100f)));
        if (guardBottom)
            SkillUtil.DamageInRadius(Container, transform.position, guardianReflectRadius, Mathf.Max(1, Mathf.RoundToInt(atk * guardianReflectPercent / 100f)));
    }

    // ───────── 보스 공격용 (BossUtil이 부름: 피해를 넣기 전에 확인) ─────────

    public static bool BlockBossHit() => Instance != null && (Time.time < Instance.shadowGuardUntil || Instance.TryShield());

    // 죽을 피해일 때: 버티면 true (체력은 여기서 정함)
    public static bool SurviveLethal()
    {
        GearEffects g = Instance;
        if (g == null || !g.blood4 || g.reviveUsed || g.health == null) return false;
        g.reviveUsed = true;
        int hp = Mathf.Max(1, Mathf.CeilToInt(g.health.MaxHealth * g.bloodReviveHp));
        if (hpField != null) hpField.SetValue(g.health, hp);
        SkillFx.Burst(g.transform.position, 0.6f, 3f, new Color(1f, 0.25f, 0.3f, 0.95f), 0.45f, true, 66);
        KnightUtil.Fx("gear_revive", (Vector2)g.transform.position + Vector2.up * 0.9f, 3f, 0.7f, 0f, Color.white, false, g.transform, 66);
        return true;
    }

    public static void AfterBossHit() { if (Instance != null) Instance.AfterHit(); }

    // ───────── 심판의 그림자 · 원소의 서약 ─────────

    private PlayerMovement hookedMove;
    private void ArcherBranchUtilHook(bool on)
    {
        if (on)
        {
            ArcherBranchCrit.Hook(OnCrit, true);
            SpellbladePassive.ElementChanged += OnElementChanged;
            KnightUtil.BasicSwing += OnBasicSwing;
            hookedMove = movement != null ? movement : GetComponent<PlayerMovement>();
            if (hookedMove != null) hookedMove.DashStarted += OnDash;
        }
        else
        {
            ArcherBranchCrit.Hook(OnCrit, false);
            SpellbladePassive.ElementChanged -= OnElementChanged;
            KnightUtil.BasicSwing -= OnBasicSwing;
            if (hookedMove != null) hookedMove.DashStarted -= OnDash;
        }
    }

    private void OnCrit() { if (this != null && shadowTop) shadowGuardUntil = Time.time + shadowCritGuard; }
    private void OnDash(Vector2 a, Vector2 b) { if (this != null && shadowBoots) shadowDashUntil = Time.time + shadowDashSeconds; }
    private void OnElementChanged(KnightElement e) { if (this != null && elemTop) elemSwapUntil = Time.time + elementSwapSeconds; }

    // 원소의 서약 4세트: 5번째 기본 공격마다 가까운 적 자리에서 지금 속성 폭발
    private void OnBasicSwing()
    {
        if (this == null || !elem4) return;
        if (++elemSwings % elementEveryNth != 0) return;
        EnemyHealth t = SkillUtil.Nearest(Container, transform.position, 6f);
        Vector2 at = t != null ? (Vector2)t.transform.position : (Vector2)transform.position;
        KnightElement el = SpellbladePassive.Element;
        if (KnightUtil.Fx("gear_element", at + Vector2.up * elementBurstRadius * 0.4f, elementBurstRadius * 2.4f, 0.45f, 0f, Color.white, false, null, 66) == null) // 3속성 폭발
            SbFx.Play(SbFx.Id("sb_boom", el), at, elementBurstRadius * 2f, 0.4f);
        KnightUtil.ForceElement = el;
        KnightUtil.Circle(at, elementBurstRadius, Mathf.Max(1, Mathf.RoundToInt(AttackPower() * elementBurstPercent / 100f)));
        KnightUtil.ForceElement = null;
    }

    // 심판의 그림자 4세트: 방금 죽은 적 자리에서 그림자 폭발 (폭발로 죽은 적은 다시 터지지 않음)
    private void ShadowBurst()
    {
        Vector2? at = null;
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(Container))
            if (e != null && e.IsDead) { at = e.transform.position; break; }
        if (!at.HasValue) return;
        shadowBursting = true;
        SkillFx.Burst(at.Value, 0.4f, shadowBurstRadius * 2f, new Color(0.6f, 0.3f, 1f, 0.85f), 0.35f, true, 66);
        KnightUtil.Fx("gear_shadow", at.Value + Vector2.up * shadowBurstRadius * 0.45f, shadowBurstRadius * 2.2f, 0.5f, 0f, Color.white, false, null, 66); // 보라 그림자 폭발
        SkillUtil.DamageInRadius(Container, at.Value, shadowBurstRadius, Mathf.Max(1, Mathf.RoundToInt(AttackPower() * shadowBurstPercent / 100f)));
        shadowBursting = false;
    }

    // ───────── 공용 ─────────

    private static Transform Container => SkillUtil.EnemyContainer(null);

    private static readonly Dictionary<System.Type, FieldInfo> damageFields = new Dictionary<System.Type, FieldInfo>();

    // "공격력" = 지금 쓰는 기본 공격의 피해 (스탯 반영된 값)
    public int AttackPower()
    {
        int best = 0;
        foreach (MonoBehaviour b in GetComponentsInChildren<MonoBehaviour>())
        {
            if (b == null || !b.enabled) continue;
            System.Type t = b.GetType();
            if (t != typeof(AutoAttack) && t != typeof(AutoProjectileAttack) && t.Name != "AutoGunAttack") continue;
            if (!damageFields.TryGetValue(t, out FieldInfo f)) damageFields[t] = f = t.GetField("damage", Any);
            if (f != null && f.FieldType == typeof(int)) best = Mathf.Max(best, (int)f.GetValue(b));
        }
        return Mathf.Max(1, best);
    }

    // 고리·보호막 그림
    private void UpdateViews()
    {
        if (guardTop)
        {
            if (ringView == null)
            {
                ringFill = MakeView("EnergyRingFill", SkillUtil.CircleSprite(), -4);
                ringView = MakeView("EnergyRing", SkillUtil.RingSprite(), -3);
            }
            float d = RingRadius * 2f;
            ringView.transform.localScale = ringFill.transform.localScale = new Vector3(d, d * 0.75f, 1f); // 바닥에 깔린 느낌으로 살짝 납작
            Color c = ringView.color;
            float pulse = 0.45f + 0.1f * Mathf.Sin(Time.time * 4f);
            ringView.color = new Color(0.45f, 0.8f, 1f, Mathf.MoveTowards(c.a, pulse, Time.deltaTime * 2f));
            ringFill.color = new Color(0.45f, 0.8f, 1f, 0.07f);
        }
        if (ringView != null) { ringView.enabled = guardTop; ringFill.enabled = guardTop; }

        bool shield = guardHelm && shieldReady && health != null && !health.IsDead;
        if (shield && shieldView == null) shieldView = MakeView("ShieldBubble", SkillUtil.CircleSprite(), 65);
        if (shieldView != null)
        {
            shieldView.enabled = shield;
            shieldView.transform.localScale = Vector3.one * (1.5f + 0.04f * Mathf.Sin(Time.time * 3f));
            shieldView.color = new Color(0.55f, 0.85f, 1f, 0.2f);
        }
    }

    private SpriteRenderer MakeView(string name, Sprite sprite, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.15f, 0f);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = order;
        return sr;
    }
}

// 그림자 궁수 치명타 알림 연결 (JobTierUtil.Crit)
public static class ArcherBranchCrit
{
    public static void Hook(System.Action a, bool on)
    {
        if (on) JobTierUtil.Crit += a; else JobTierUtil.Crit -= a;
    }
}
