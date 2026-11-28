using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 미전직(단검) 기본 공격에 검 이펙트와 공격 모션을 붙입니다. 공격할 때마다 찌르기 → 베기 → 내려찍기 순서.
//   찌르기·내려찍기 모션(8칸): Resources/SkillFx/novice_thrust_right, novice_slam_left … (방향별, 없는 방향은 팀장님 베기 모션)
//   베기 모션: 팀장님 것 그대로. 모션은 팀 PlayerAttackVisual이 재생하고, 여기서는 "공격에 쓸 그림"만 바꿔 끼워요.
//   모션의 타격 칸이 실제 피해 순간과 맞도록, 공격 직전에 모션을 미리 시작합니다.
//   Effects를 SlashOnly로 바꾸면 베기 이펙트만 나오고 모션도 팀장님 것만 씁니다.
//   피격 모션(8칸): Resources/SkillFx/novice_hurt_right … 가 있으면 미전직일 때 팀장님 피격 2칸 대신 사용합니다.
//   움직임(4방향 모션)은 팀장님 PlayerAttackVisual 그대로, 이 스크립트는 이펙트 그림만 얹어요. (팀 코드는 안 고침)
//   그림: Resources/SkillFx/sword_thrust, sword_slash, sword_down (없으면 아무것도 안 함)
//   Player에 붙임 (Tools > Game UI > ★ 합본 설정 한 번에 가 붙여 줌)
[DisallowMultipleComponent]
public class NoviceSwordFx : MonoBehaviour
{
    public enum Effects { SlashOnly, Cycle }
    [Tooltip("SlashOnly = 베기 이펙트만 / Cycle = 찌르기 → 베기 → 내려찍기 차례로")]
    [SerializeField] private Effects effects = Effects.Cycle;
    [Tooltip("찌르기 / 내려찍기 모션 한 번의 길이 (초)")]
    [SerializeField, Min(0.05f)] private float thrustSeconds = 0.3f;
    [SerializeField, Min(0.05f)] private float slamSeconds = 0.36f;
    [Tooltip("모션에서 실제로 때리는 칸 (0부터). 이 칸이 피해 순간에 오도록 미리 시작")]
    [SerializeField, Range(0, 7)] private int thrustHitFrame = 4;
    [SerializeField, Range(0, 7)] private int slamHitFrame = 5;
    [Tooltip("미전직 피격 모션(8칸)을 쓸지, 한 번의 길이 (초)")]
    [SerializeField] private bool useHurtMotion = true;
    [SerializeField, Min(0.05f)] private float hurtSeconds = 0.3f;
    [Tooltip("팀 기본 공격의 노란 부채꼴 선을 숨김 (검 이펙트가 대신 보임)")]
    [SerializeField] private bool hideAttackArc = true;
    [Tooltip("이펙트 크기 배율")]
    [SerializeField, Min(0.1f)] private float sizeScale = 1f;
    [Tooltip("캐릭터 키 (칸). 0이면 캐릭터 그림에서 자동으로 잼")]
    [SerializeField, Min(0f)] private float characterHeight = 0f;
    [SerializeField, Min(1f)] private float framesPerSecond = 24f;

    private static readonly string[] Ids = { "sword_thrust", "sword_slash", "sword_down" };
    // x = 앞쪽 거리, y = 발에서 높이, z = 이펙트 크기(긴 변) — 캐릭터 키 = 1 기준
    private static readonly Vector3[] Place = { new Vector3(0.62f, 0.47f, 1.17f), new Vector3(0.36f, 0.5f, 0.94f), new Vector3(0.2f, 0.03f, 1.02f) };

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo effectTimerField = typeof(AutoAttack).GetField("effectTimer", Any);
    private static readonly FieldInfo attackTimerField = typeof(AutoAttack).GetField("attackTimer", Any);
    private static readonly FieldInfo attackRangeField = typeof(AutoAttack).GetField("attackRange", Any);
    private static readonly FieldInfo enemyContainerField = typeof(AutoAttack).GetField("enemyContainer", Any);
    private static readonly FieldInfo poseDurationField = typeof(PlayerAttackVisual).GetField("attackPoseDuration", Any);
    private static readonly FieldInfo attackStartedField = typeof(PlayerAttackVisual).GetField("attackStarted", Any);
    private static readonly FieldInfo attackUntilField = typeof(PlayerAttackVisual).GetField("attackUntil", Any);
    private static readonly FieldInfo hurtDurationField = typeof(PlayerAttackVisual).GetField("hurtDuration", Any);
    private static readonly string[] Directions = { "Right", "Left", "Down", "Up" };
    private static readonly string[] MotionIds = { "thrust", null, "slam" }; // 1 = 베기(팀장님 모션)

    // 모션 바꿔 끼우기
    private PlayerAttackVisual visual;
    private readonly PlayerAttackVisual.DirectionFrames[] sets = new PlayerAttackVisual.DirectionFrames[4];
    private readonly Sprite[][] slashFrames = new Sprite[4][];
    private readonly Sprite[][][] motionFrames = new Sprite[3][][];
    private float slashSeconds = 0.15f, baseHurtSeconds = 0.16f;
    private readonly Sprite[][] baseHurt = new Sprite[4][], newHurt = new Sprite[4][];
    private bool hurtReady, hurtApplied;
    private int upcoming, applied = -1;
    private bool motionsReady, preSwung, advancePending;
    private float preSwingTime, motionEnd;

    private class Watch { public AutoAttack attack; public LineRenderer line; public float last; }
    private readonly List<Watch> watches = new List<Watch>();
    private SpriteRenderer body, fx;
    private Sprite[] frames;
    private float startTime = -1f, unitHeight;
    private int next;

    private void Awake()
    {
        body = GetComponent<SpriteRenderer>();
        if (body == null) body = GetComponentInChildren<SpriteRenderer>();
        foreach (AutoAttack a in GetComponentsInChildren<AutoAttack>(true))
            watches.Add(new Watch { attack = a, line = a.GetComponent<LineRenderer>() });
        visual = GetComponent<PlayerAttackVisual>();
    }

    private void Start() => LoadMotions();

    // 팀 PlayerAttackVisual의 미전직 그림 묶음을 찾아 두고, 찌르기·내려찍기 그림을 같은 크기·같은 발 위치로 만듦
    private void LoadMotions()
    {
        if (visual == null || poseDurationField == null) return;
        slashSeconds = (float)poseDurationField.GetValue(visual);
        for (int d = 0; d < 4; d++)
        {
            FieldInfo f = typeof(PlayerAttackVisual).GetField("novice" + Directions[d], Any);
            sets[d] = f != null ? f.GetValue(visual) as PlayerAttackVisual.DirectionFrames : null;
            if (sets[d] == null) return;
            slashFrames[d] = sets[d].attack;
        }
        // 피격 모션
        if (hurtDurationField != null)
        {
            baseHurtSeconds = (float)hurtDurationField.GetValue(visual);
            for (int d = 0; d < 4; d++)
            {
                baseHurt[d] = sets[d].hurt;
                newHurt[d] = LoadFrames("hurt", d);
                if (newHurt[d] != null) hurtReady = true;
            }
        }

        bool any = false;
        for (int m = 0; m < 3; m++)
        {
            motionFrames[m] = new Sprite[4][];
            if (MotionIds[m] == null) continue;
            for (int d = 0; d < 4; d++)
            {
                Sprite[] frames = LoadFrames(MotionIds[m], d);
                if (frames == null) continue;
                motionFrames[m][d] = frames;
                any = true;
            }
        }
        motionsReady = any;
        if (motionsReady) ApplyMotion(effects == Effects.Cycle ? upcoming : 1);
    }

    // 팀장님 그림과 같은 크기·같은 발 높이의 스프라이트로 만듦 (없으면 null)
    private Sprite[] LoadFrames(string motion, int d)
    {
        Sprite like = sets[d] != null && sets[d].idle != null && sets[d].idle.Length > 0 ? sets[d].idle[0] : null;
        Texture2D[] textures = Resources.LoadAll<Texture2D>("SkillFx/novice_" + motion + "_" + Directions[d].ToLowerInvariant());
        if (like == null || textures == null || textures.Length == 0) return null;
        System.Array.Sort(textures, (a, b) => string.CompareOrdinal(a.name, b.name));
        var frames = new Sprite[textures.Length];
        for (int i = 0; i < textures.Length; i++)
        {
            Texture2D t = textures[i];
            t.filterMode = FilterMode.Point;
            // 가로 가운데 = 캐릭터 기준점, 세로는 팀장님 그림과 같은 높이(발밑 여백이 같음)
            frames[i] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, like.pivot.y / t.height), like.pixelsPerUnit);
        }
        return frames;
    }

    // 미전직일 때만 8칸 피격 모션 + 긴 재생 시간, 전직하면 팀장님 값으로 되돌림
    private void ApplyHurt()
    {
        if (!hurtReady || visual == null) return;
        bool want = useHurtMotion && visual.IsNoviceVisual;
        if (want == hurtApplied) return;
        hurtApplied = want;
        for (int d = 0; d < 4; d++)
            sets[d].hurt = want && newHurt[d] != null ? newHurt[d] : baseHurt[d];
        hurtDurationField.SetValue(visual, want ? hurtSeconds : baseHurtSeconds);
    }

    private float SecondsOf(int type) => type == 0 ? thrustSeconds : type == 2 ? slamSeconds : slashSeconds;
    private float LeadOf(int type) => type == 0 ? thrustSeconds * thrustHitFrame / 8f : type == 2 ? slamSeconds * slamHitFrame / 8f : 0f;

    // 다음 공격에 쓸 그림과 길이를 끼움 (그 방향 그림이 없으면 베기 그림 그대로)
    private void ApplyMotion(int type)
    {
        if (!motionsReady || applied == type) return;
        applied = type;
        for (int d = 0; d < 4; d++)
        {
            Sprite[] frames = motionFrames[type] != null ? motionFrames[type][d] : null;
            sets[d].attack = frames != null ? frames : slashFrames[d];
        }
        poseDurationField.SetValue(visual, SecondsOf(type));
    }

    private void RestoreMotion()
    {
        if (!motionsReady || applied == 1) return;
        ApplyMotion(1);
        preSwung = advancePending = false;
    }

    // 공격 직전에 모션을 미리 시작 → 타격 칸이 피해 순간과 맞음
    private void Update()
    {
        ApplyHurt();
        if (!motionsReady || visual == null || Time.timeScale <= 0f) return;
        if (!visual.IsNoviceVisual || effects != Effects.Cycle) { RestoreMotion(); return; }
        float now = Time.time;
        if (advancePending && now >= motionEnd)
        {
            advancePending = false;
            upcoming = (upcoming + 1) % 3;
            ApplyMotion(upcoming);
        }
        if (preSwung && now - preSwingTime > LeadOf(upcoming) + 0.3f) preSwung = false; // 적이 사라져서 공격이 안 나감
        if (!preSwung && !advancePending && applied != upcoming) ApplyMotion(upcoming);
        if (preSwung || advancePending || attackTimerField == null) return;
        float lead = LeadOf(upcoming);
        if (lead <= 0f) return;
        foreach (Watch w in watches)
        {
            if (w.attack == null || !w.attack.isActiveAndEnabled) continue;
            float timer = (float)attackTimerField.GetValue(w.attack);
            if (timer > lead) continue;
            Transform container = enemyContainerField != null ? enemyContainerField.GetValue(w.attack) as Transform : null;
            float range = attackRangeField != null ? (float)attackRangeField.GetValue(w.attack) : 1.5f;
            EnemyHealth target = SkillUtil.Nearest(container, w.attack.transform.position, range);
            if (target == null) continue;
            visual.PlayAttack((Vector2)(target.transform.position - w.attack.transform.position));
            preSwung = true;
            preSwingTime = now;
            return;
        }
    }

    // 실제 공격이 나간 순간: 미리 시작한 모션이 끝까지만 재생되고 다시 처음으로 돌지 않게 맞춤
    private void OnFired()
    {
        if (!motionsReady || effects != Effects.Cycle || visual == null || !visual.IsNoviceVisual) return;
        float started = attackStartedField != null ? (float)attackStartedField.GetValue(visual) : Time.time;
        motionEnd = started + SecondsOf(applied);
        if (preSwung && attackUntilField != null) attackUntilField.SetValue(visual, Mathf.Max(Time.time + 0.02f, motionEnd));
        preSwung = false;
        advancePending = true;
    }

    private void OnDisable() { if (fx != null) fx.enabled = false; }

    private void LateUpdate()
    {
        foreach (Watch w in watches)
        {
            if (w.attack == null) continue;
            float timer = effectTimerField != null ? (float)effectTimerField.GetValue(w.attack) : 0f;
            bool fired = w.attack.isActiveAndEnabled && timer > w.last + 0.0001f; // 타이머가 다시 차오름 = 방금 공격함
            w.last = timer;
            if (fired) { Play(Direction(w.line)); OnFired(); }
            if (hideAttackArc && w.line != null && w.line.enabled) w.line.enabled = false;
        }
        Animate();
    }

    // 팀 기본 공격이 그린 부채꼴의 가운데 방향
    private Vector2 Direction(LineRenderer line)
    {
        if (line != null && line.positionCount >= 3)
        {
            Vector2 d = line.GetPosition(line.positionCount / 2) - line.GetPosition(0);
            if (d.sqrMagnitude > 0.0001f) return d.normalized;
        }
        return Vector2.right;
    }

    private void Play(Vector2 direction)
    {
        // 이펙트 종류 = 지금 재생 중인 모션과 같은 것 (모션 그림이 없으면 차례대로)
        int index = effects == Effects.SlashOnly ? 1 : motionsReady ? Mathf.Clamp(applied, 0, 2) : next % Ids.Length; // 1 = 베기
        next++;
        frames = SkillFx.Frames(Ids[index]);
        if (frames == null || frames.Length == 0) { startTime = -1f; return; }

        if (fx == null)
        {
            var go = new GameObject("NoviceSwordFx");
            go.transform.SetParent(transform, false);
            fx = go.AddComponent<SpriteRenderer>();
        }
        unitHeight = characterHeight > 0f ? characterHeight
            : body != null && body.sprite != null ? Mathf.Max(0.5f, body.bounds.size.y) : 1.5f;

        // 4방향: 오른쪽 = 그림 그대로 / 왼쪽 = 좌우 뒤집기 / 위·아래 = 90도 돌림
        bool horizontal = Mathf.Abs(direction.x) >= Mathf.Abs(direction.y);
        bool left = horizontal && direction.x < 0f;
        bool flat = index == 2; // 내려찍기는 바닥에 생기는 이펙트라 돌리지 않음
        float angle = horizontal || flat ? 0f : direction.y > 0f ? 90f : -90f;
        Vector3 place = Place[index];
        Vector2 offset = new Vector2(place.x, place.y - 0.5f) * unitHeight;
        if (left) offset.x = -offset.x;
        if (!horizontal) offset = direction.y > 0f ? new Vector2(-offset.y, offset.x) : new Vector2(offset.y, -offset.x);

        Sprite first = frames[0];
        float longSide = Mathf.Max(0.01f, Mathf.Max(first.bounds.size.x, first.bounds.size.y));
        float world = unitHeight * place.z * sizeScale / longSide;
        Vector3 s = transform.lossyScale;
        float sx = Mathf.Max(0.0001f, Mathf.Abs(s.x)), sy = Mathf.Max(0.0001f, Mathf.Abs(s.y));
        fx.transform.localPosition = new Vector3(offset.x / sx, offset.y / sy, 0f);
        fx.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        fx.transform.localScale = new Vector3(world / sx, world / sy, 1f);
        fx.flipX = left;
        if (body != null)
        {
            fx.sortingLayerID = body.sortingLayerID;
            fx.sortingOrder = body.sortingOrder + (!horizontal && direction.y > 0f ? -1 : 1); // 위로 벨 때는 캐릭터 뒤
        }
        startTime = Time.time;
        Animate();
    }

    private void Animate()
    {
        if (fx == null) return;
        if (startTime < 0f || frames == null) { fx.enabled = false; return; }
        int f = Mathf.FloorToInt((Time.time - startTime) * framesPerSecond);
        if (f >= frames.Length) { startTime = -1f; fx.enabled = false; return; }
        fx.sprite = frames[Mathf.Max(0, f)];
        fx.enabled = true;
    }
}
