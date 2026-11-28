using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 방어력: 받는 피해를 줄여 줍니다. (팀 PlayerHealth는 고치지 않고, 접촉 피해 숫자만 조절)
//   방어력 1 = 피해 1% 감소. 방어력 100이면 다 막음. (방어구 4부위 전부 레전드 = 100)
//   단, 시간이 갈수록 몬스터의 "방어 관통"이 올라가서 그만큼 방어력이 깎임. 예) 방어력 100, 관통 40 → 피해 60% 감소
//   체력이 정수라서 "피해 1을 30% 줄이기"는 → 10번 중 3번은 아예 막는 식으로 계산해요 (운이 아니라 차례대로).
//   방어력은 나중에 방어구가 SetBonus("이름", 숫자)로 올려 줍니다. 지금은 Base Defense 칸이나 DEV 창으로 확인.
[DisallowMultipleComponent]
public class PlayerDefense : MonoBehaviour
{
    public static PlayerDefense Instance { get; private set; }

    [Tooltip("기본 방어력 (방어구 없이)")]
    [SerializeField, Min(0)] private int baseDefense = 0;
    [Header("몬스터 방어 관통 (시간이 갈수록 올라감)")]
    [Tooltip("1분마다 올라가는 관통. 0이면 관통 없음")]
    [SerializeField, Min(0f)] private float penetrationPerMinute = 4f;
    [Tooltip("관통 최대치")]
    [SerializeField, Min(0f)] private float maxPenetration = 60f;
    [SerializeField] private Color blockColor = new Color(0.6f, 0.85f, 1f, 0.85f);

    private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo contactField = typeof(PlayerHealth).GetField("contactDamage", Any);
    private static readonly FieldInfo nextDamageField = typeof(PlayerHealth).GetField("nextDamageTime", Any);

    private readonly Dictionary<string, int> bonuses = new Dictionary<string, int>();
    private PlayerHealth health;
    private PlayerMovement movement;
    private int baseContact = 1, written = -1;
    private float carry; // 줄이고 남은 소수점 피해 (다음 공격에 이어짐)

    public event System.Action Changed;

    // 시간이 지나 세지는 적의 추가 접촉 피해 (EnemyLevelScaling이 넣어 줌)
    public int ContactBonus { get; set; }
    public int RawContactDamage => baseContact + ContactBonus;

    public int Defense
    {
        get
        {
            int total = baseDefense;
            foreach (int v in bonuses.Values) total += v;
            return Mathf.Max(0, total);
        }
    }

    // 0 ~ 1 (0.3 = 피해 30% 감소)
    public float Reduction => Mathf.Clamp01((Defense - Penetration) / 100f);

    // 장비(철벽 4세트 등)가 몬스터 관통을 줄여 줌
    public float PenetrationReduction { get; set; }

    // 지금 몬스터의 방어 관통 (생존 시간에 따라)
    public float Penetration
    {
        get
        {
            GameSession session = GameSession.Instance;
            if (session == null || penetrationPerMinute <= 0f) return 0f;
            return Mathf.Max(0f, Mathf.Min(maxPenetration, session.SurvivalTime / 60f * penetrationPerMinute) - PenetrationReduction);
        }
    }

    // 방어구·버프가 방어력을 올림. 같은 이름으로 다시 부르면 바꿔 넣음, 0이면 지움
    public void SetBonus(string source, int amount)
    {
        if (string.IsNullOrEmpty(source)) return;
        if (amount == 0) bonuses.Remove(source); else bonuses[source] = amount;
        Changed?.Invoke();
    }

    public int GetBonus(string source) => source != null && bonuses.TryGetValue(source, out int v) ? v : 0;

    public static PlayerDefense Ensure()
    {
        if (Instance != null) return Instance;
        PlayerHealth player = GameSession.Instance != null ? GameSession.Instance.Player : null;
        if (player == null) player = FindAnyObjectByType<PlayerHealth>();
        if (player == null) return null;
        PlayerDefense found = player.GetComponent<PlayerDefense>();
        return found != null ? found : player.gameObject.AddComponent<PlayerDefense>();
    }

    private void Awake()
    {
        Instance = this;
        health = GetComponent<PlayerHealth>();
        movement = GetComponent<PlayerMovement>();
        if (health != null && contactField != null) baseContact = (int)contactField.GetValue(health);
    }

    private void OnEnable() { if (health != null) health.Damaged += OnDamaged; }

    private void OnDisable()
    {
        if (health != null) health.Damaged -= OnDamaged;
        Write(RawContactDamage); // 꺼지면 원래 피해로
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void LateUpdate() => Write(Planned(RawContactDamage));

    // 이번에 실제로 받을 피해 (정수)
    private int Planned(int raw)
    {
        if (raw <= 0) return 0;
        float r = Reduction;
        return r <= 0f ? raw : Mathf.Clamp(Mathf.FloorToInt(raw * (1f - r) + carry + 0.0001f), 0, raw);
    }

    private void Consume(int raw, int taken)
    {
        float r = Reduction;
        carry = r <= 0f ? 0f : Mathf.Clamp(raw * (1f - r) + carry - taken, 0f, 0.999f);
    }

    private void Write(int value)
    {
        if (health == null || contactField == null || written == value) return;
        contactField.SetValue(health, value);
        written = value;
    }

    // 적 접촉 피해가 들어간 뒤 (팀 PlayerHealth가 알려 줌)
    private void OnDamaged()
    {
        if (Reduction <= 0f) return;
        int raw = RawContactDamage;
        Consume(raw, Mathf.Clamp(written, 0, raw));
        Write(Planned(raw));
    }

    // 이번 차례가 "완전히 막기"일 때: 팀 PlayerHealth는 피해 0이라 그냥 지나가므로, 여기서 막은 것으로 처리 (무적 시간 + 표시)
    private void OnTriggerStay2D(Collider2D other)
    {
        if (health == null || Reduction <= 0f || Time.timeScale <= 0f || health.IsDead) return;
        if (movement != null && movement.IsDashing) return;
        if (nextDamageField == null || Time.time < (float)nextDamageField.GetValue(health)) return;
        int raw = RawContactDamage;
        if (raw <= 0 || Planned(raw) > 0 || other.GetComponent<EnemyMovement>() == null) return;
        Consume(raw, 0);
        Write(Planned(raw));
        BossUtil.GiveInvincibility(health);
        ShowBlock();
    }

    // 보스 공격 등 다른 피해에 방어력 적용. 돌려준 값이 0이면 완전히 막은 것
    public int Reduce(int raw)
    {
        if (raw <= 0 || Reduction <= 0f) return raw;
        int taken = Planned(raw);
        Consume(raw, taken);
        Write(Planned(RawContactDamage));
        if (taken <= 0) ShowBlock();
        return taken;
    }

    public void ShowBlock()
    {
        Vector2 at = transform.position;
        SkillFx.Burst(at, 0.6f, 1.7f, blockColor, 0.25f, true, 61);
        SkillFx.Burst(at, 0.4f, 1.1f, new Color(blockColor.r, blockColor.g, blockColor.b, 0.35f), 0.18f, false, 60);
    }
}
