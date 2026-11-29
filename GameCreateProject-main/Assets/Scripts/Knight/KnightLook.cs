using System.Collections.Generic;
using UnityEngine;

// 기사 모습: 팀 PlayerAttackVisual이 그림을 고른 뒤(LateUpdate) 기사 그림으로 바꿔 끼움
// 그림: Resources/KnightLook/knight_{idle|walk|attack|hurt}_{번호}.png (384x320, 초보자 프레임과 같은 크기·발 위치)
// 오른쪽을 보는 그림 한 장으로 만든 프레임이라 왼쪽은 좌우 뒤집기, 위·아래는 그대로 씀
// 방향 그림이 있으면 그걸 씀: {갈래}_{idle|walk|attack|attackb|hurt}_{down|up|right|left}_{번호}.png
//   (768x640 = 384x320 자리를 가운데에 두고 둘레를 넓힌 캔버스 → 큰 검 궤적도 안 잘림)
//   왼쪽 그림이 없으면 오른쪽을 뒤집어 씀 · attackb가 있으면 공격마다 attack ↔ attackb 번갈아
// 마검사·버서커 그림이 오면 knight_ 대신 spellblade_ / berserker_ 로 넣으면 자동으로 그걸 씀
// 순서 100: 팀 그림(0) 바로 뒤, 그림을 따라 그리는 다른 효과(레벨업 빛 300 등)보다 먼저 → 그 효과들도 기사 모습을 따라 그림
[DefaultExecutionOrder(100)]
public class KnightLook : MonoBehaviour
{
    [SerializeField, Min(1f)] private float walkFps = 8f;
    [SerializeField, Min(0.5f)] private float idleFps = 4f; // 서 있을 때 숨쉬기 (4장)

    private PlayerAttackVisual visual;
    private SpriteRenderer sr;
    private float ppu = -1f;
    private Vector2 pivot = new Vector2(0.5f, 0.45f);
    private readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();
    private PlayerAttackVisual.Motion lastMotion;
    private float motionStart, attackStart;
    private int attackCount;
    // 스킬 동작 (땅 찍기 · 함성): 그림이 있으면 그동안 이 그림
    private string poseAnim;
    private float poseStart, poseSeconds, poseFrom;
    private PlayerMovement movement;
    private float lastAttackUntil;
    private static readonly System.Reflection.FieldInfo AttackUntilField =
        typeof(PlayerAttackVisual).GetField("attackUntil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private const float AttackSeconds = 0.42f; // 공격 그림 전체를 이 시간 안에 재생
    private const float BaseW = 384f, BaseH = 320f;

    // 플레이어 몸 그림 (이펙트를 캐릭터 뒤/앞에 놓을 때 기준)
    public SpriteRenderer BodyRenderer => sr;

    private void Awake()
    {
        visual = GetComponent<PlayerAttackVisual>();
        movement = GetComponent<PlayerMovement>();
        var f = typeof(PlayerAttackVisual).GetField("targetRenderer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (visual != null && f != null) sr = f.GetValue(visual) as SpriteRenderer;
        if (sr == null) sr = GetComponent<SpriteRenderer>();
    }

    private string Prefix
    {
        get
        {
            KnightJobSystem k = KnightJobSystem.Instance;
            if (k == null || k.Tier <= 0) return null;
            if (k.Tier >= 3)
            {
                string p = k.Branch == KnightBranch.Spellblade ? "spellblade" : "berserker";
                if (Has(p)) return p; // 갈래 그림이 아직 없으면 기사 그림
            }
            if (k.Tier == 1 && Has("knight1")) return "knight1"; // 1차 견습 기사
            return "knight";
        }
    }

    // 캐릭터 창 · 가방 창의 서 있는 그림 (기사가 아니면 null)
    private static readonly Dictionary<string, Sprite> standing = new Dictionary<string, Sprite>();
    public static Sprite Standing()
    {
        KnightJobSystem k = KnightJobSystem.Instance;
        if (k == null || k.Tier <= 0) return null;
        if (PlayerProgression.Instance == null || PlayerProgression.Instance.CurrentJob != PlayerJob.Warrior) return null;
        string[] tries = k.Tier >= 3 ? new[] { k.Branch == KnightBranch.Spellblade ? "spellblade" : "berserker", "knight" }
                       : k.Tier == 1 ? new[] { "knight1", "knight" } : new[] { "knight" };
        foreach (string p in tries)
        {
            Sprite s = StandingOf(p);
            if (s != null) return s;
        }
        return null;
    }

    // 정해진 모습의 서 있는 그림 (knight1 · knight · berserker · spellblade)
    public static Sprite StandingOf(string p)
    {
        {
            if (standing.TryGetValue(p, out Sprite s) && s != null) return s;
            Texture2D tex = Resources.Load<Texture2D>("KnightLook/" + p + "_idle_down_0");
            if (tex == null) tex = Resources.Load<Texture2D>("KnightLook/" + p + "_idle_0");
            if (tex == null) return null;
            tex.filterMode = FilterMode.Point;
            // 그림 안 캐릭터 부분만 (빈 여백 빼고) 잘라서 창에 꽉 차게 (넓힌 캔버스면 가운데 384x320 기준)
            float ox = (tex.width - BaseW) * 0.5f, oy = (tex.height - BaseH) * 0.5f;
            s = Sprite.Create(tex, new Rect(96 + ox, 16 + oy, 192, 296), new Vector2(0.5f, 0.5f), 100f);
            standing[p] = s;
            return s;
        }
    }

    private static bool Has(string prefix) => Resources.Load<Texture2D>("KnightLook/" + prefix + "_idle_0") != null;

    private Sprite[] Frames(string prefix, string anim)
    {
        if (ppu <= 0f) return null; // 크기 기준(PPU)을 아직 모르면 만들지 않음
        string key = prefix + "_" + anim;
        if (cache.TryGetValue(key, out Sprite[] got)) return got;
        var list = new List<Sprite>();
        for (int i = 0; i < 16; i++)
        {
            Texture2D tex = Resources.Load<Texture2D>("KnightLook/" + key + "_" + i);
            if (tex == null) break;
            tex.filterMode = FilterMode.Point;
            // 384x320보다 큰 캔버스는 둘레만 넓힌 것 → 기준점 픽셀 위치를 그대로 옮김
            Vector2 pv = pivot;
            if (tex.width != (int)BaseW || tex.height != (int)BaseH)
                pv = new Vector2((pivot.x * BaseW + (tex.width - BaseW) * 0.5f) / tex.width, (pivot.y * BaseH + (tex.height - BaseH) * 0.5f) / tex.height);
            list.Add(Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pv, ppu));
        }
        Sprite[] arr = list.Count > 0 ? list.ToArray() : null;
        cache[key] = arr;
        return arr;
    }

    // 스킬에서 부름: 예) KnightLook.PlayPose(transform, "slam", 0.6f)  · startFrac 0.5 = 뒤 절반(내려찍기)부터
    public static void PlayPose(Transform t, string anim, float seconds, float startFrac = 0f)
    {
        if (t == null) return;
        KnightLook k = t.GetComponent<KnightLook>();          // (유니티 오브젝트라 ?? 대신 직접 확인)
        if (k == null) k = t.GetComponentInParent<KnightLook>();
        if (k == null) k = t.GetComponentInChildren<KnightLook>();
        if (k == null) return;
        k.poseAnim = anim; k.poseStart = Time.time; k.poseSeconds = Mathf.Max(0.05f, seconds); k.poseFrom = Mathf.Clamp01(startFrac);
    }

    // 정확히 그 동작·방향 그림만 (다른 동작으로 대신하지 않음). 없으면 앞(down) 그림 → 그래도 없으면 null
    private Sprite[] Exact(string prefix, string anim, PlayerAttackVisual.Facing face, out bool flip)
    {
        flip = false;
        string dir = face == PlayerAttackVisual.Facing.Up ? "up" : face == PlayerAttackVisual.Facing.Down ? "down"
                   : face == PlayerAttackVisual.Facing.Left ? "left" : "right";
        Sprite[] f = Frames(prefix, anim + "_" + dir);
        if (f != null) return f;
        if (dir == "left") { f = Frames(prefix, anim + "_right"); if (f != null) { flip = true; return f; } }
        if (dir == "right") { f = Frames(prefix, anim + "_left"); if (f != null) { flip = true; return f; } }
        return Frames(prefix, anim + "_down");
    }

    private void LateUpdate()
    {
        if (visual == null || sr == null) return;
        if (PlayerProgression.Instance == null || PlayerProgression.Instance.CurrentJob != PlayerJob.Warrior) return;
        string prefix = Prefix;
        if (prefix == null) return;

        // 초보자 그림과 같은 크기로 보이게: 처음 한 번 현재 그림의 PPU·기준점을 따라감
        if (ppu <= 0f)
        {
            if (sr.sprite == null || sr.sprite.pixelsPerUnit <= 0f) return;
            ppu = sr.sprite.pixelsPerUnit;
            Rect r = sr.sprite.rect;
            pivot = new Vector2(sr.sprite.pivot.x / r.width, sr.sprite.pivot.y / r.height);
        }

        PlayerAttackVisual.Motion m = visual.CurrentMotion;
        if (m == PlayerAttackVisual.Motion.Dead) return;
        if (m != lastMotion) { motionStart = Time.time; if (m == PlayerAttackVisual.Motion.Attack) { attackStart = Time.time; attackCount++; } lastMotion = m; }
        // 기본 공격이 계속 이어지면(공격 동작이 안 끊김) 한 번 휘두를 때마다 처음부터
        if (m == PlayerAttackVisual.Motion.Attack && AttackUntilField != null)
        {
            float until = (float)AttackUntilField.GetValue(visual);
            if (until != lastAttackUntil && Time.time - attackStart > AttackSeconds) { attackStart = Time.time; attackCount++; }
            lastAttackUntil = until;
        }
        PlayerAttackVisual.Facing face = visual.CurrentFacing;
        // 휘두르기가 끝났는데 공격 동작이 남아 있으면 → 걷는 중이면 걷기(걷는 방향), 아니면 서 있기(숨쉬기)
        if (m == PlayerAttackVisual.Motion.Attack && Time.time - attackStart > AttackSeconds + 0.05f)
        {
            Vector2 input = movement != null ? movement.CurrentMoveInput : Vector2.zero;
            if (input.sqrMagnitude > 0.0001f) { m = PlayerAttackVisual.Motion.Walk; face = PlayerAttackVisual.DirectionToFacing(input, face); }
            else m = PlayerAttackVisual.Motion.Idle;
        }

        // 스킬 동작 중이면 그 그림 (맞는 중엔 맞기 우선)
        if (poseAnim != null && m != PlayerAttackVisual.Motion.Hurt && Time.time < poseStart + poseSeconds)
        {
            bool pf;
            Sprite[] pfr = Exact(prefix, poseAnim, face, out pf);
            if (pfr != null)
            {
                float u = poseFrom + (Time.time - poseStart) / poseSeconds * (1f - poseFrom);
                sr.sprite = pfr[Mathf.Clamp(Mathf.FloorToInt(u * pfr.Length), 0, pfr.Length - 1)];
                sr.flipX = pf;
                return;
            }
        }
        // 대쉬 그림이 있으면 대쉬 (없으면 걷기를 빠르게)
        if (m == PlayerAttackVisual.Motion.Dash)
        {
            bool df;
            Sprite[] dfr = Exact(prefix, "dash", face, out df);
            if (dfr != null && Frames(prefix, "dash_" + "down") != null)
            {
                sr.sprite = dfr[Mathf.FloorToInt((Time.time - motionStart) * 14f) % dfr.Length];
                sr.flipX = df;
                return;
            }
        }

        string anim; float frame;
        switch (m)
        {
            case PlayerAttackVisual.Motion.Walk:
            case PlayerAttackVisual.Motion.Dash: anim = "walk"; frame = (Time.time - motionStart) * walkFps * (m == PlayerAttackVisual.Motion.Dash ? 2f : 1f); break;
            case PlayerAttackVisual.Motion.Attack: anim = "attack"; frame = (Time.time - attackStart) / 0.08f; break;
            case PlayerAttackVisual.Motion.Hurt: anim = "hurt"; frame = 0f; break;
            default: anim = "idle"; frame = (Time.time - motionStart) * idleFps; break;
        }
        bool flip;
        Sprite[] f = Directional(prefix, anim, face, out flip);
        if (f == null)
        {
            f = Frames(prefix, anim) ?? Frames(prefix, "idle");
            flip = face == PlayerAttackVisual.Facing.Left;
        }
        if (f == null) return;
        int i;
        if (m == PlayerAttackVisual.Motion.Attack)
            i = f.Length > 3 ? Mathf.Min(f.Length - 1, Mathf.FloorToInt((Time.time - attackStart) / (AttackSeconds / f.Length)))
                             : Mathf.Min(f.Length - 1, Mathf.FloorToInt(frame));
        else if (m == PlayerAttackVisual.Motion.Hurt)
            i = Mathf.Min(f.Length - 1, Mathf.FloorToInt((Time.time - motionStart) * 10f));
        else i = Mathf.FloorToInt(frame) % f.Length;
        sr.sprite = f[Mathf.Max(0, i)];
        sr.flipX = flip;

        // 팀 기본 공격의 부채꼴 선(노랑 · 빨강 줄)은 기사일 때 안 보이게 (검 이펙트가 대신 보임)
        if (lines == null) lines = transform.root.GetComponentsInChildren<LineRenderer>(true);
        foreach (LineRenderer l in lines)
            if (l != null && l.enabled && (l.GetComponent<AutoAttack>() != null || l.GetComponent("AutoGunAttack") != null)) l.enabled = false;
    }

    private LineRenderer[] lines;

    // 방향 그림 (없으면 null → 예전 한 방향 그림)
    private Sprite[] Directional(string prefix, string anim, PlayerAttackVisual.Facing face, out bool flip)
    {
        flip = false;
        string dir = face == PlayerAttackVisual.Facing.Up ? "up" : face == PlayerAttackVisual.Facing.Down ? "down"
                   : face == PlayerAttackVisual.Facing.Left ? "left" : "right";
        if (anim == "attack" && attackCount % 2 == 0)
        {
            Sprite[] b = Frames(prefix, "attackb_" + dir);
            if (b != null) return b;
        }
        Sprite[] f = Frames(prefix, anim + "_" + dir);
        if (f != null) return f;
        // 왼쪽·오른쪽 중 하나만 있으면 뒤집어서
        if (dir == "left") { f = Frames(prefix, anim + "_right"); if (f != null) { flip = true; return f; } }
        if (dir == "right") { f = Frames(prefix, anim + "_left"); if (f != null) { flip = true; return f; } }
        // 이 동작만 그림이 없으면 같은 방향의 서 있는 그림
        if (anim != "idle" && Frames(prefix, "idle_" + dir) != null) return Frames(prefix, "idle_" + dir);
        return null;
    }
}
