using System.Collections.Generic;
using UnityEngine;

// 이펙트 앞뒤 정렬 (파일 이름은 예전 그대로 · 내용은 팀장 새 정렬 시스템에 맞춰 새로 씀)
//   팀장 최신본: 캐릭터·나무·바위는 "WorldActors" 층에서 발밑 높이로 앞뒤 정렬 (WorldDepthSort)
//   우리 이펙트는 "Default" 층이라 항상 나무 위에 그려졌음 → 여기서 WorldActors 층으로 옮겨서
//     - 캐릭터에 붙은 이펙트: 그 캐릭터와 같은 높이 (캐릭터 바로 앞/뒤)
//     - 따로 떠 있는 이펙트(스킬·보스 공격·경고): 자기 위치로 앞뒤 정렬 + 겹친 나무·바위보다는 항상 아래
//   제외: UI(Canvas), 몹 체력바, 고블린 예고선(팀장이 일부러 맨 위에 둠), 화면 전체를 덮는 연출
[DefaultExecutionOrder(900)]
public class TerrainOnTop : MonoBehaviour
{
    private class T { public WorldDepthSort actor; public int orig; public bool keep; public int lastSet = int.MinValue; }

    private readonly Dictionary<Renderer, T> tracked = new Dictionary<Renderer, T>();
    private readonly HashSet<Renderer> ignored = new HashSet<Renderer>();
    private readonly List<Renderer> dead = new List<Renderer>();
    private int defaultId, actorsId;
    private bool ready;
    private float nextPrune;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindAnyObjectByType<TerrainOnTop>() != null) return;
        var go = new GameObject("FxDepthSort");
        DontDestroyOnLoad(go);
        go.AddComponent<TerrainOnTop>();
    }

    private void Start()
    {
        defaultId = SortingLayer.NameToID("Default");
        actorsId = SortingLayer.NameToID("WorldActors");
        ready = WorldSortUtil.Ready;
        if (!ready) enabled = false; // 팀장 정렬 시스템이 없는 버전이면 아무것도 안 함
    }

    private void LateUpdate()
    {
        Camera cam = GameCamera.Get();
        if (cam == null) return;
        Discover(FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None), cam);
        Discover(FindObjectsByType<LineRenderer>(FindObjectsSortMode.None), cam);

        dead.Clear();
        foreach (KeyValuePair<Renderer, T> kv in tracked)
        {
            Renderer r = kv.Key;
            if (r == null) { dead.Add(r); continue; }
            if (r.sortingLayerID != defaultId && r.sortingLayerID != actorsId) { dead.Add(r); continue; } // 다른 코드가 다른 층으로 옮김
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            T t = kv.Value;
            // 코드가 매번 순서를 직접 정하는 그림(예: 몸 바로 뒤/앞) → 그 순서를 존중
            if (!t.keep && t.lastSet != int.MinValue && r.sortingOrder != t.lastSet) t.keep = true;
            int order;
            if (t.keep) order = r.sortingOrder;
            else if (t.actor != null) order = t.actor.Order + (t.orig >= 1 ? Mathf.Clamp(t.orig, 1, 40) : Mathf.Clamp(t.orig - 1, -40, -1));
            else
            {
                Bounds b = r.bounds;
                order = Depth(cam, b.center.y) + (t.orig <= 0 ? -20 : 60 + Mathf.Clamp(t.orig, 0, 80) / 4);
                order = UnderTerrain(b, order); // 겹친 나무·바위보다 아래
            }
            r.sortingLayerID = actorsId;
            r.sortingOrder = order;
            t.lastSet = order;
        }
        foreach (Renderer r in dead) tracked.Remove(r);

        if (Time.unscaledTime >= nextPrune)
        {
            nextPrune = Time.unscaledTime + 2f;
            ignored.RemoveWhere(x => x == null);
        }
    }

    private void Discover<R>(R[] list, Camera cam) where R : Renderer
    {
        foreach (R r in list)
        {
            if (r == null || r.sortingLayerID != defaultId || tracked.ContainsKey(r) || ignored.Contains(r)) continue;
            if (Skip(r, cam)) { ignored.Add(r); continue; }
            tracked[r] = new T { actor = r.GetComponentInParent<WorldDepthSort>(), orig = r.sortingOrder };
        }
    }

    private static bool Skip(Renderer r, Camera cam)
    {
        if (r.GetComponentInParent<Canvas>(true) != null) return true;
        if (r.GetComponentInParent<SlingshotGoblin>(true) != null) return true; // 고블린 예고선은 팀장이 맨 위에 둠
        if (r.transform.IsChildOf(cam.transform)) return true;
        for (Transform p = r.transform; p != null; p = p.parent)
            if (p.name.StartsWith("MobHpBar") || p.name.StartsWith("MobHealthBars")) return true; // 몹 체력바는 잘 보이게 맨 위
        if (cam.orthographic && r.bounds.extents.y > cam.orthographicSize * 0.9f) return true; // 화면 전체 연출
        return false;
    }

    private static int Depth(Camera cam, float y) =>
        Mathf.Clamp(Mathf.RoundToInt((cam.transform.position.y - y) * 100f), -30000, 30000);

    private static int UnderTerrain(Bounds b, int order)
    {
        foreach (WorldDepthSort o in WorldDepthSort.Obstacles)
        {
            if (o == null || o.Order > order) continue;
            foreach (SpriteRenderer r in o.Renderers)
                if (r != null && r.enabled && r.gameObject.activeInHierarchy && ActorSilhouette.Overlap2D(r.bounds, b))
                { order = Mathf.Min(order, o.Order - 1); break; }
        }
        return order;
    }
}
