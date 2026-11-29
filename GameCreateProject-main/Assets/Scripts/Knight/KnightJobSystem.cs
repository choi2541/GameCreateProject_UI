using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 기사(전사) 전직 관리. 1차 직업 선택에서 "기사"를 고르면 동작합니다.
//   1차 (Lv2, 직업 선택)  : Z 강타 · X 대지 내려찍기 · C 검기 · SHIFT 돌진
//   2차 (Lv30, 확인 창)   : Z 연속 베기 · X 전쟁 함성 · C 대검 투척 · SHIFT 도약 강타
//   3차 (5분, 신전)       : 정령의 신전 → 마검사 / 피의 신전 → 버서커 (아델처럼 떠다니는 검)
//   4차 (10분, 신전)      : 버서커 → Ctrl+X 검의 연꽃 · Ctrl+C 오리진 천검 난무 / 마검사 → Ctrl+X 각성 · Ctrl+C 오리진 정령왕 강림
// 기본 공격은 미전직 검 공격(팀 AutoAttack)을 그대로 쓰고, 단계마다 피해가 오름.
// 모습은 미전직(검) 모습을 그대로 씀. GameHUD가 시작할 때 Player에 자동으로 붙입니다.
[DisallowMultipleComponent]
public class KnightJobSystem : MonoBehaviour
{
    [SerializeField, Min(2)] private int secondLevel = 30;
    [Tooltip("단계별 기본 공격 피해 (1차, 2차, 3차, 4차)")]
    [SerializeField] private int[] basicDamage = { 6, 9, 13, 18 };

    public static KnightJobSystem Instance { get; private set; }

    public int Tier { get; private set; }            // 0 = 기사 아님 / 1~4
    public KnightBranch Branch { get; private set; }
    public bool HasFourth => Tier >= 3 && Branch != KnightBranch.None;
    public string FourthName => Branch == KnightBranch.Berserker ? "버서커 (4차)" : "마검사 (4차)";
    public string FourthDescription => Branch == KnightBranch.Spellblade
        ? "기본 공격: 휘두를 때마다 속성 검기\nCtrl+X 각성: 사방으로 속성 검기\nCtrl+C 정령왕 강림: 12초 동안 모든 스킬 강화"
        : "Ctrl+X 검의 연꽃: 검 12개가 적을 하나씩 처치\n  남은 검은 잠시 머물며 다가오는 적을 벰\nCtrl+C 천검 난무: 모든 검이 달려들어 폭발";

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo NoviceVisualField = typeof(PlayerAttackVisual).GetField("<IsNoviceVisual>k__BackingField", Any);
    private static readonly FieldInfo AutoDamageField = typeof(AutoAttack).GetField("damage", Any);

    private PlayerProgression progression;
    private PlayerHealth health;
    private PlayerAttackVisual visual;
    private readonly List<MonoBehaviour> skills = new List<MonoBehaviour>();
    private bool built, secondAsked;
    private int damageTier;

    public static void Ensure()
    {
        if (Instance != null) return;
        PlayerProgression p = PlayerProgression.Instance != null ? PlayerProgression.Instance : FindAnyObjectByType<PlayerProgression>();
        if (p == null) return;
        p.gameObject.AddComponent<KnightJobSystem>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        progression = GetComponent<PlayerProgression>();
        health = GetComponent<PlayerHealth>();
        visual = GetComponent<PlayerAttackVisual>();
    }

    private void OnEnable()
    {
        if (progression != null) { progression.JobChanged += OnJobChanged; progression.LeveledUp += OnLeveledUp; }
    }

    private void OnDisable()
    {
        if (progression != null) { progression.JobChanged -= OnJobChanged; progression.LeveledUp -= OnLeveledUp; }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        KnightUtil.DamageMultiplier = 1f;
        KnightUtil.Lifesteal = 0f;
        KnightUtil.BuffMultiplier = 1f;
    }

    private void Start() { if (progression != null && progression.CurrentJob == PlayerJob.Warrior && Tier == 0) Begin(); }

    private void OnJobChanged(PlayerJob job) { if (job == PlayerJob.Warrior && Tier == 0) Begin(); }
    private void OnLeveledUp(int levels) { secondAsked = false; } // [나중에] 뒤에는 다음 레벨업 때 다시 물어봄

    private void Begin()
    {
        Tier = 1;
        Branch = KnightBranch.None;
        Build();
        Apply();
        CharacterWindowUI.JobNameOverride = "기사";
    }

    // ───────── 전직 ─────────
    public bool Advance2()
    {
        if (Tier != 1) return false;
        Tier = 2;
        Apply();
        CharacterWindowUI.JobNameOverride = "기사 (2차)";
        SkillFx.Burst(transform.position, 0.5f, 5f, new Color(0.85f, 0.92f, 1f, 0.6f), 0.5f, true);
        KnightUtil.Fx("job_promote", (Vector2)transform.position + Vector2.up * 1.4f, 4f, 1.0f, 0f, Color.white, false, transform, 66); // 전직 빛기둥
        return true;
    }

    public bool Advance3(KnightBranch b)
    {
        if (Tier != 2 || b == KnightBranch.None) return false;
        Tier = 3;
        Branch = b;
        Apply();
        CharacterWindowUI.JobNameOverride = b == KnightBranch.Spellblade ? "마검사" : "버서커";
        Color c = b == KnightBranch.Spellblade ? new Color(0.5f, 0.72f, 1f, 0.7f) : new Color(1f, 0.25f, 0.3f, 0.7f);
        SkillFx.Burst(transform.position, 0.5f, 6f, c, 0.6f, true);
        KnightUtil.Fx("job_promote", (Vector2)transform.position + Vector2.up * 1.4f, 4f, 1.0f, 0f, Color.white, false, transform, 66); // 전직 빛기둥
        return true;
    }

    public bool Advance4()
    {
        if (Tier != 3 || !HasFourth) return false;
        Tier = 4;
        Apply();
        CharacterWindowUI.JobNameOverride = FourthName;
        SkillFx.Burst(transform.position, 0.5f, 7f, new Color(1f, 0.25f, 0.3f, 0.7f), 0.7f, true);
        KnightUtil.Fx("job_promote", (Vector2)transform.position + Vector2.up * 1.4f, 4f, 1.0f, 0f, Color.white, false, transform, 66); // 전직 빛기둥
        return true;
    }

    // 저장 불러오기용: 단계를 한 번에 맞춤
    public void Restore(int tier, KnightBranch b)
    {
        if (progression == null || progression.CurrentJob != PlayerJob.Warrior) return;
        if (Tier == 0) Begin();
        if (tier >= 2) Advance2();
        if (tier >= 3) Advance3(b);
        if (tier >= 4) Advance4();
    }

    // ───────── 스킬 붙이기 · 켜고 끄기 ─────────
    private void Build()
    {
        if (built) return;
        built = true;
        if (GetComponent<KnightSwingWatcher>() == null) gameObject.AddComponent<KnightSwingWatcher>();
        PlayerAttackVisual pav = GetComponentInChildren<PlayerAttackVisual>();
        if (pav != null && pav.GetComponent<KnightLook>() == null) pav.gameObject.AddComponent<KnightLook>(); // 기사 그림
        Add<KnightHeavySlash>(1, KnightBranch.None, KeyCode.Z, 4f, "knight_arc");
        Add<KnightGroundSlam>(1, KnightBranch.None, KeyCode.X, 7f, "knight_shock");
        Add<KnightSwordWave>(1, KnightBranch.None, KeyCode.C, 5f, "knight_wave");
        AddPassive<KnightChargeDash>(); // SHIFT

        Add<KnightComboSlash>(2, KnightBranch.None, KeyCode.Z, 5f, "knight_arc");
        Add<KnightWarCry>(2, KnightBranch.None, KeyCode.X, 14f, "knight_spin");
        Add<KnightSwordThrow>(2, KnightBranch.None, KeyCode.C, 6f, "ghost_sword");
        AddPassive<KnightLeapDash>(); // SHIFT

        Add<SpellbladeElementSwap>(3, KnightBranch.Spellblade, KeyCode.Z, 2f, "knight_spin");
        Add<SpellbladeSlashY>(3, KnightBranch.Spellblade, KeyCode.X, 7f, "knight_arc");
        Add<SpellbladeBurst>(3, KnightBranch.Spellblade, KeyCode.C, 10f, "knight_shock");
        AddPassive<SpellbladeElementDash>(); // SHIFT
        AddPassive<SpellbladePassive>();
        AddPassive<SpellbladeWaveBasic>();  // 4차 패시브: 기본 공격이 검기
        AddPassive<SpellbladeAwakening>();  // 4차 Ctrl+X 각성
        AddPassive<SpellbladeSpiritKing>(); // 4차 Ctrl+C 오리진 정령왕 강림

        // 버서커 (떠다니는 검은 BloodMoonPassive가 관리)
        Add<BerserkerBloodSlam>(3, KnightBranch.Berserker, KeyCode.Z, 6f, "blood_spike");
        Add<BerserkerFrenzy>(3, KnightBranch.Berserker, KeyCode.X, 20f, "ghost_sword");
        Add<BloodMoonSlash>(3, KnightBranch.Berserker, KeyCode.C, 7f, "knight_wave");
        AddPassive<BloodTrailDash>(); // SHIFT
        AddPassive<BloodMoonPassive>();

        AddPassive<BerserkerDeathLotus>();
        AddPassive<BerserkerOrigin>();
    }

    private void Add<T>(int tier, KnightBranch branch, KeyCode key, float cooldown, string iconId) where T : KnightSkillBase
    {
        T s = gameObject.AddComponent<T>();
        s.enabled = false;
        Sprite own = SkillIcons.ForType(typeof(T).Name);
        s.Configure(tier, branch, key, cooldown, own != null ? own : KnightUtil.Icon(iconId));
        skills.Add(s);
    }

    private void AddPassive<T>() where T : MonoBehaviour
    {
        T s = gameObject.AddComponent<T>();
        s.enabled = false;
        skills.Add(s);
    }

    private bool Wanted(IKnightSkill s)
    {
        if (Tier <= 0) return false;
        if (s.KnightTier <= 2) return Tier == s.KnightTier;
        return Tier >= s.KnightTier && s.KnightBranch == Branch;
    }

    private void Apply()
    {
        bool dead = health != null && health.IsDead;
        foreach (MonoBehaviour m in skills)
        {
            if (m == null) continue;
            bool on = !dead && m is IKnightSkill k && Wanted(k);
            if (m.enabled != on) m.enabled = on;
        }
    }

    private const float knightRange = 2.2f;

    private static Sprite JobArt(string id)
    {
        Texture2D tex = Resources.Load<Texture2D>("JobArt/" + id);
        return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
    }

    private void Update()
    {
        if (Tier <= 0) return;
        if (progression != null && progression.CurrentJob != PlayerJob.Warrior) return;
        if (health != null && health.IsDead) { Apply(); return; }

        Apply(); // 다른 코드가 꺼도 다시 켬 (값싼 비교뿐)

        // 기사 모습 = 미전직 검 모습
        if (visual != null && NoviceVisualField != null && !visual.IsNoviceVisual) NoviceVisualField.SetValue(visual, true);
        // 기본 공격 = 미전직 검 공격 (팀 직업 공격 설정에 기사가 없어서 여기서 켬)
        foreach (AutoAttack a in GetComponentsInChildren<AutoAttack>(true))
        {
            if (!a.enabled) { a.enabled = true; a.SetAttackRange(knightRange); } // 팀 직업 설정에 기사가 없어서 기본 5칸 → 검 길이로
            if (AutoDamageField != null && damageTier != Tier && AutoDamageField.FieldType == typeof(int))
                AutoDamageField.SetValue(a, basicDamage[Mathf.Clamp(Tier - 1, 0, basicDamage.Length - 1)]); // 스탯 효과가 이 값을 새 기준으로 삼음
        }
        if (damageTier != Tier) { damageTier = Tier; StatEffects.Refresh(); }

        // 2차 전직 확인 창
        if (Tier == 1 && !secondAsked && progression != null && progression.Level >= secondLevel && Time.timeScale > 0f)
        {
            Sprite art2 = JobArt("knight_second"); // 2차 전직 그림 (Resources/JobArt/knight_second)
            if (art2 == null) art2 = KnightLook.StandingOf("knight"); // 없으면 2차 기사 모습
            if (art2 == null) art2 = SkillIcons.Load("knight_05");
            if (ShrineSystem.Prompt("2차 전직", new Color(0.85f, 0.92f, 1f), art2,
                "기사 2차 전직", "Z 연속 베기 · X 전쟁 함성 · C 대검 투척\nSHIFT 도약 강타 · 기본 공격 피해도 올라가요.", "2차 전직",
                () => { if (Advance2()) { InventoryUI.ShowToast("기사 2차 전직!", new Color(0.85f, 0.92f, 1f)); SaveSystem.SaveNow(); } }))
                secondAsked = true;
        }
    }
}
