using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// 보스를 잡을 때마다 나오는 몹이 바뀜 (팀원 코드는 고치지 않고 겉모습·능력치만 바꿈)
//   1단계 (처음 ~ 1번째 보스): 슬라임 · 버섯 · 고블린 (팀장님 원래 몹 그대로)
//   2단계 (오크 족장 처치 후): 나무 정령 · 묘목 · 숲 늑대 · 가시 덩굴(원거리, 고블린 자리)
//   3단계 (뿌리 포식자 처치 후):   좀비 · 스켈레톤 병사 · 구울 · 해골 궁수(원거리, 고블린 자리)
//
// 그림: Resources/SkillFx/mob_<이름>/ (걷기 4칸), 원거리는 mob_<이름>_atk/ (쏘기 2칸)
//       지금은 임시 그림. 같은 이름으로 그림만 바꾸면 그대로 적용됨.
// 게임 씬에 플레이어 성장(PlayerProgression)이 있으면 자동으로 생김.
[DefaultExecutionOrder(200)] // EnemyLevelScaling(시간 강화) 다음에 실행
public class MobThemes : MonoBehaviour
{
    public static MobThemes Instance { get; private set; }

    // 0 = 처음, 1 = 첫 보스 처치 후, 2 = 두 번째 보스 처치 후
    public static int Stage { get; private set; }

    public class Kind
    {
        public string id, name;
        public float hp = 1f, speed = 1f, size = 1f, fps = 8f;
        public bool ranged;
        public Kind(string id, string name, float hp, float speed, float size, bool ranged = false)
        { this.id = id; this.name = name; this.hp = hp; this.speed = speed; this.size = size; this.ranged = ranged; }
    }

    private static readonly Kind[][] Melee =
    {
        null,
        new[] { new Kind("treant", "나무 정령", 1.6f, 0.8f, 1.35f), new Kind("sapling", "묘목", 0.7f, 1.25f, 1.0f), new Kind("wolf", "숲 늑대", 0.9f, 1.35f, 1.3f) },
        new[] { new Kind("zombie", "좀비", 1.5f, 0.8f, 1.25f), new Kind("skeleton", "스켈레톤 병사", 1.0f, 1.0f, 1.25f), new Kind("ghoul", "구울", 0.8f, 1.4f, 1.2f) },
    };
    private static readonly Kind[] Ranged = { null, new Kind("sprout", "가시 덩굴", 1f, 1f, 1.2f, true), new Kind("skarcher", "해골 궁수", 1f, 1f, 1.25f, true) };

    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private FieldInfo maxHp, curHp, moveSpeed, goblinWalk, goblinAttack;
    private readonly HashSet<EnemyHealth> seen = new HashSet<EnemyHealth>();
    private readonly List<EnemyHealth> drop = new List<EnemyHealth>();
    private float nextCleanup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Create();
    }

    private static void OnSceneLoaded(Scene s, LoadSceneMode m) { Stage = 0; Create(); }

    private static void Create()
    {
        if (Instance != null) return;
        if (FindAnyObjectByType<PlayerProgression>() == null) return; // 게임 씬에서만
        new GameObject("MobThemes").AddComponent<MobThemes>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        maxHp = typeof(EnemyHealth).GetField("maxHealth", Flags);
        curHp = typeof(EnemyHealth).GetField("currentHealth", Flags);
        moveSpeed = typeof(EnemyMovement).GetField("moveSpeed", Flags);
        goblinWalk = typeof(SlingshotGoblin).GetField("walk", Flags);
        goblinAttack = typeof(SlingshotGoblin).GetField("attack", Flags);
        BossController.AnyDied += OnBossDied;
    }

    private void OnDestroy()
    {
        BossController.AnyDied -= OnBossDied;
        if (Instance == this) Instance = null;
    }

    private void OnBossDied(BossController boss)
    {
        if (boss == null) return;
        SetStage(boss.TierIndex + 1, true);
    }

    // DEV 버튼·보스 처치에서 호출. restyle = 지금 화면에 있는 몹도 바로 바꿈
    public static void SetStage(int stage, bool restyle)
    {
        int s = Mathf.Clamp(stage, 0, 2);
        if (s <= Stage && !restyle) return;
        bool changed = s != Stage;
        Stage = s;
        if (Instance != null && changed && restyle) Instance.RestyleAll();
    }

    public static string StageName(int s) => s == 0 ? "슬라임 · 버섯 · 고블린" : s == 1 ? "나무 정령 · 묘목 · 늑대 · 가시 덩굴" : "좀비 · 스켈레톤 · 구울 · 해골 궁수";

    private void RestyleAll()
    {
        // 화면의 기존 몹도 새 단계 모습으로 (체력은 그대로)
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
        {
            if (e == null || IsBoss(e) || e.GetComponent<BossMinion>() != null) continue;
            Dress(e, false);
        }
    }

    private static bool IsBoss(EnemyHealth e) => e.GetComponent<BossController>() != null || e.GetComponent<BossHitProxy>() != null;

    private void LateUpdate()
    {
        List<EnemyHealth> enemies = SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null));
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth e = enemies[i];
            if (e == null || seen.Contains(e)) continue;
            seen.Add(e);
            if (IsBoss(e) || e.GetComponent<BossMinion>() != null || Stage == 0) continue;
            Dress(e, true);
        }
        if (Time.unscaledTime >= nextCleanup)
        {
            nextCleanup = Time.unscaledTime + 2f;
            drop.Clear();
            foreach (EnemyHealth e in seen) if (e == null) drop.Add(e);
            foreach (EnemyHealth e in drop) seen.Remove(e);
        }
    }

    private void Dress(EnemyHealth e, bool applyStats)
    {
        if (Stage <= 0) return;
        SlingshotGoblin goblin = e.GetComponent<SlingshotGoblin>();
        Kind kind;
        if (goblin != null) kind = Ranged[Stage];
        else { Kind[] list = Melee[Stage]; kind = list[Random.Range(0, list.Length)]; }

        MobLook old = e.GetComponent<MobLook>();
        if (old != null && old.KindId == kind.id) return;

        Sprite[] walk = Load("mob_" + kind.id);
        if (walk == null) return; // 그림이 없으면 원래 모습 유지

        SpriteRenderer sr = e.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;

        if (goblin != null)
        {
            Sprite[] atk = Load("mob_" + kind.id + "_atk") ?? walk;
            ReskinGoblin(goblin, sr, walk, atk, kind);
        }
        else
        {
            EnemyAppearance app = e.GetComponent<EnemyAppearance>();
            if (app != null) app.enabled = false;
            MobLook look = old != null ? old : e.gameObject.AddComponent<MobLook>();
            look.Init(kind.id, Rebuild(walk, sr.sprite, kind.size), kind.fps);
        }

        if (applyStats) ApplyStats(e, kind);
    }

    private void ApplyStats(EnemyHealth e, Kind kind)
    {
        if (maxHp != null && curHp != null && !Mathf.Approximately(kind.hp, 1f))
        {
            int max = Mathf.Max(1, Mathf.CeilToInt((int)maxHp.GetValue(e) * kind.hp));
            maxHp.SetValue(e, max);
            curHp.SetValue(e, max);
        }
        EnemyMovement move = e.GetComponent<EnemyMovement>();
        if (move != null && moveSpeed != null && !Mathf.Approximately(kind.speed, 1f))
            moveSpeed.SetValue(move, (float)moveSpeed.GetValue(move) * kind.speed);
    }

    private void ReskinGoblin(SlingshotGoblin goblin, SpriteRenderer sr, Sprite[] walk, Sprite[] atk, Kind kind)
    {
        if (goblinWalk == null || goblinAttack == null) return;
        Sprite[] oldWalk = goblinWalk.GetValue(goblin) as Sprite[];
        Sprite[] oldAtk = goblinAttack.GetValue(goblin) as Sprite[];
        if (oldWalk == null || oldWalk.Length == 0 || oldAtk == null || oldAtk.Length == 0) return;
        Sprite reference = oldWalk[0] != null ? oldWalk[0] : sr.sprite;
        Sprite[] w = Rebuild(walk, reference, kind.size);
        Sprite[] a = Rebuild(atk, reference, kind.size);
        var newWalk = new Sprite[oldWalk.Length];
        for (int i = 0; i < newWalk.Length; i++) newWalk[i] = w[i % w.Length];
        var newAtk = new Sprite[oldAtk.Length];
        for (int i = 0; i < newAtk.Length; i++) newAtk[i] = i < 5 ? a[0] : a[Mathf.Min(1, a.Length - 1)]; // 0~4 겨누기, 5~ 쏘기
        goblinWalk.SetValue(goblin, newWalk);
        goblinAttack.SetValue(goblin, newAtk);
        sr.sprite = newWalk[0];
        MobLook mark = goblin.GetComponent<MobLook>();
        if (mark == null) mark = goblin.gameObject.AddComponent<MobLook>();
        mark.MarkOnly(kind.id);
    }

    private static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();

    private static Sprite[] Load(string id)
    {
        Sprite[] f = SkillFx.Frames(id);
        return f != null && f.Length > 0 ? f : null;
    }

    // 죽는 그림 등: 지금 몹 그림(reference)과 같은 크기·기준점으로
    public static Sprite[] RebuildLike(Sprite[] src, Sprite reference) => Rebuild(src, reference, 1f);

    // 원래 몹 그림과 같은 키·기준점이 되도록 다시 만듦 (충돌·체력바 위치는 그대로)
    private static Sprite[] Rebuild(Sprite[] src, Sprite reference, float sizeMul)
    {
        // (GetInstanceID는 새 Unity에서 막혀서 이름·크기로 구분)
        string key = src[0].texture.name + "_" + reference.name + "_" + reference.rect.height + "_" + reference.pixelsPerUnit + "_" + sizeMul;
        if (cache.TryGetValue(key, out Sprite[] c) && c[0] != null) return c;
        float refHeight = reference.bounds.size.y;
        Vector2 pivot = new Vector2(reference.pivot.x / reference.rect.width, reference.pivot.y / reference.rect.height);
        var result = new Sprite[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            Texture2D tex = src[i].texture;
            tex.filterMode = FilterMode.Point;
            float ppu = tex.height / Mathf.Max(0.01f, refHeight * sizeMul);
            result[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu);
        }
        cache[key] = result;
        return result;
    }
}

// 새 몹 그림을 걷기 칸으로 돌리고 이동 방향으로 뒤집음
[DisallowMultipleComponent]
public class MobLook : MonoBehaviour
{
    public string KindId { get; private set; }
    private Sprite[] frames;
    private float fps, t;
    private SpriteRenderer sr;
    private Rigidbody2D body;
    private Vector3 last;
    private bool animate;

    public void Init(string id, Sprite[] f, float framesPerSecond)
    {
        KindId = id; frames = f; fps = framesPerSecond; animate = true;
        sr = GetComponent<SpriteRenderer>(); body = GetComponent<Rigidbody2D>();
        t = Random.value * 4f; last = transform.position;
        if (sr != null && frames.Length > 0) sr.sprite = frames[0];
    }

    public void MarkOnly(string id) { KindId = id; animate = false; }

    private void LateUpdate()
    {
        if (!animate || sr == null || frames == null || frames.Length == 0 || Time.timeScale <= 0f) return;
        Vector3 p = transform.position;
        float vx = body != null ? body.linearVelocity.x : (p.x - last.x) / Mathf.Max(Time.deltaTime, 0.0001f);
        float moving = body != null ? body.linearVelocity.sqrMagnitude : (p - last).sqrMagnitude;
        last = p;
        if (Mathf.Abs(vx) > 0.02f) sr.flipX = vx < 0f;
        if (moving > 0.0001f) t += Time.deltaTime * fps;
        sr.sprite = frames[(int)t % frames.Length];
    }
}
