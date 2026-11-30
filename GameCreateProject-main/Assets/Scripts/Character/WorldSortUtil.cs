using System.Reflection;
using UnityEngine;

// 팀장 "앞뒤 정렬 + 가림 실루엣" 시스템(WorldDepthSort · CharacterOcclusion)에 우리 물체를 연결하는 도우미.
//   팀장 코드는 고치지 않고, 팀장 컴포넌트를 붙인 뒤 값만 리플렉션으로 넣음
public static class WorldSortUtil
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static bool Ready => SortingLayer.NameToID("WorldActors") != 0 && SortingLayer.IsValid(SortingLayer.NameToID("WorldActors"));

    // 발밑 좌표(로컬)로 앞뒤 정렬. obstacle = true면 다른 캐릭터를 가리는 물체(나무처럼)로도 등록
    public static WorldDepthSort AddDepth(GameObject go, SpriteRenderer[] renderers, Vector2 footLocal, bool obstacle)
    {
        if (go == null || !Ready) return null;
        WorldDepthSort d = go.GetComponent<WorldDepthSort>();
        if (d == null) d = go.AddComponent<WorldDepthSort>();
        Set(d, "footOffset", footLocal);
        Set(d, "renderers", renderers);
        Set(d, "obstacle", obstacle);
        d.enabled = false; d.enabled = true; // 장애물 목록에 다시 등록
        return d;
    }

    // ── 실루엣 모양 (팀장 CharacterOcclusion에서 재질·색을 빌려 옴) ──
    public struct Look { public Material mat; public Color fill, outline; public float px, time; public bool ok; }
    private static Look playerLook, enemyLook;

    public static Look From(CharacterOcclusion c)
    {
        var l = new Look();
        if (c == null) return l;
        l.mat = Get<Material>(c, "silhouetteMaterial");
        l.fill = Get<Color>(c, "fillColor");
        l.outline = Get<Color>(c, "outlineColor");
        l.px = Get<float>(c, "outlinePixels");
        l.time = Mathf.Max(0.001f, Get<float>(c, "transitionTime"));
        l.ok = l.mat != null;
        return l;
    }

    // 주인공 실루엣 (하늘색)
    public static Look PlayerLook()
    {
        if (playerLook.ok) return playerLook;
        PlayerHealth p = Object.FindAnyObjectByType<PlayerHealth>();
        if (p != null) playerLook = From(p.GetComponent<CharacterOcclusion>());
        return playerLook;
    }

    // 몹 실루엣 (붉은색)
    public static Look EnemyLook()
    {
        if (enemyLook.ok) return enemyLook;
        foreach (CharacterOcclusion c in Object.FindObjectsByType<CharacterOcclusion>(FindObjectsSortMode.None))
            if (c != null && c.GetComponent<EnemyHealth>() != null) { enemyLook = From(c); if (enemyLook.ok) break; }
        return enemyLook;
    }

    public static ActorSilhouette AddSilhouette(GameObject go, SpriteRenderer target, WorldDepthSort depth, Look look)
    {
        if (go == null || target == null || depth == null || !look.ok) return null;
        ActorSilhouette s = go.AddComponent<ActorSilhouette>();
        s.Setup(target, depth, look);
        return s;
    }

    private static void Set(object o, string field, object v)
    {
        FieldInfo f = o.GetType().GetField(field, F);
        if (f != null) f.SetValue(o, v);
    }

    private static T Get<T>(object o, string field)
    {
        FieldInfo f = o.GetType().GetField(field, F);
        return f != null && f.GetValue(o) is T v ? v : default(T);
    }
}

// 팀장 CharacterOcclusion과 같은 실루엣인데, "보이는 그림"이 따로 있는 물체용
// (몹 스킨 · 신전 · 보스처럼 본체 그림이 꺼져 있거나 다른 그림을 쓰는 경우)
[DefaultExecutionOrder(460), DisallowMultipleComponent]
public class ActorSilhouette : MonoBehaviour
{
    private SpriteRenderer target, overlay;
    private WorldDepthSort depth;
    private WorldSortUtil.Look look;
    private EnemyHealth enemy;
    private MaterialPropertyBlock props;
    private float visibility;

    public void Setup(SpriteRenderer t, WorldDepthSort d, WorldSortUtil.Look l)
    {
        target = t; depth = d; look = l;
        enemy = GetComponentInParent<EnemyHealth>();
        props = new MaterialPropertyBlock();
        var go = new GameObject(name + " Silhouette (Runtime)");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        overlay = go.AddComponent<SpriteRenderer>();
        overlay.sharedMaterial = look.mat;
        overlay.sortingLayerName = "WorldSilhouettes";
        overlay.enabled = false;
    }

    private void LateUpdate()
    {
        if (overlay == null || target == null || depth == null) return;
        bool alive = target.enabled && target.gameObject.activeInHierarchy && (enemy == null || !enemy.IsDead);
        if (!alive) { overlay.enabled = false; visibility = 0f; return; }
        bool covered = false;
        Bounds tb = target.bounds;
        foreach (WorldDepthSort o in WorldDepthSort.Obstacles)
        {
            if (o == null || o == depth || o.Order <= depth.Order) continue;
            foreach (SpriteRenderer r in o.Renderers)
                if (r != null && r.enabled && r.gameObject.activeInHierarchy && Overlap2D(r.bounds, tb)) { covered = true; break; }
            if (covered) break;
        }
        visibility = Mathf.MoveTowards(visibility, covered ? 1f : 0f, Time.deltaTime / look.time);
        overlay.enabled = visibility > 0f;
        if (!overlay.enabled) return;
        overlay.sprite = target.sprite;
        overlay.flipX = target.flipX;
        overlay.flipY = target.flipY;
        overlay.transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);
        overlay.transform.localScale = target.transform.lossyScale;
        overlay.color = new Color(1f, 1f, 1f, target.color.a);
        overlay.sortingOrder = depth.Order;
        props.SetColor("_FillColor", look.fill);
        props.SetColor("_OutlineColor", look.outline);
        props.SetFloat("_OutlinePixels", look.px);
        props.SetFloat("_Visibility", visibility);
        props.SetFloat("_ActorOrder", depth.Order);
        overlay.SetPropertyBlock(props);
    }

    public static bool Overlap2D(Bounds a, Bounds b) =>
        a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.y <= b.max.y && a.max.y >= b.min.y;

    private void OnDisable() { visibility = 0f; if (overlay != null) overlay.enabled = false; }
    private void OnDestroy() { if (overlay != null) Destroy(overlay.gameObject); }
}
