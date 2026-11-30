using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 경험치 구슬 연출 (보이는 것만 · 팀장 ExperienceDropManager 계산은 그대로)
//   1) 몹이 죽으면 구슬이 "톡" 튀어 올랐다가 바닥에 떨어짐
//   2) 가까이 있으면 그 다음에 캐릭터에게 빨려 들어감
//   3) 먹으면 캐릭터 몸에서 하늘색 반짝임
//   + 튀어 오르는 구슬은 몹보다 앞에, 조금 크게 (바닥에 놓인 구슬은 팀장 설정대로 바닥 층)
[DefaultExecutionOrder(300)]
public class ExpOrbFx : MonoBehaviour
{
    [SerializeField] private float popTime = 0.38f;     // 튀어 오르는 시간
    [SerializeField] private float popHeight = 0.55f;   // 튀어 오르는 높이
    [SerializeField] private float orbScale = 1.35f;    // 구슬 크기 배율 (보이게)
    [SerializeField] private int orbOrder = 4;          // 몹(1)보다 위
    private static readonly Color Cyan = new Color(0.45f, 0.95f, 1f, 1f);

    private static readonly BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static FieldInfo dropsField, fId, fPos, fAttract, fMagnet, fView;
    private static bool reflected, reflectOk;

    private class Track { public float born; public Vector2 pos; public bool faking; }
    private readonly Dictionary<long, Track> tracks = new Dictionary<long, Track>();
    private readonly Dictionary<long, bool> wasAttracting = new Dictionary<long, bool>();
    private readonly HashSet<long> present = new HashSet<long>();
    private readonly List<long> gone = new List<long>();
    private readonly HashSet<ExperiencePickupView> hidden = new HashSet<ExperiencePickupView>();
    private readonly HashSet<ExperiencePickupView> shouldHide = new HashSet<ExperiencePickupView>();
    private float lastAbsorb;
    private static Sprite glow;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindAnyObjectByType<ExpOrbFx>() != null) return;
        var go = new GameObject("ExpOrbFx");
        DontDestroyOnLoad(go);
        go.AddComponent<ExpOrbFx>();
    }

    private static bool Reflect()
    {
        if (reflected) return reflectOk;
        reflected = true;
        dropsField = typeof(ExperienceDropManager).GetField("drops", F);
        System.Type drop = typeof(ExperienceDropManager).GetNestedType("Drop", BindingFlags.NonPublic | BindingFlags.Public);
        if (drop != null)
        {
            fId = drop.GetField("id", F); fPos = drop.GetField("position", F); fAttract = drop.GetField("attracting", F);
            fMagnet = drop.GetField("magnetCarrier", F); fView = drop.GetField("view", F);
        }
        reflectOk = dropsField != null && fId != null && fPos != null && fAttract != null && fView != null;
        if (!reflectOk) Debug.LogWarning("ExpOrbFx: 팀 경험치 코드 구조가 바뀌어서 구슬 연출을 끔 (경험치는 정상)");
        return reflectOk;
    }

    private void LateUpdate()
    {
        ExperienceDropManager mgr = ExperienceDropManager.Instance;
        if (mgr == null || !Reflect()) return;
        var dict = dropsField.GetValue(mgr) as IDictionary;
        if (dict == null) return;
        PlayerProgression player = PlayerProgression.Instance;
        float now = Time.time;

        present.Clear();
        shouldHide.Clear();
        foreach (object d in dict.Values)
        {
            long id = (long)fId.GetValue(d);
            present.Add(id);
            bool attracting = (bool)fAttract.GetValue(d);
            bool magnet = fMagnet != null && (bool)fMagnet.GetValue(d);
            var view = fView.GetValue(d) as ExperiencePickupView;
            Vector2 pos = (Vector2)fPos.GetValue(d);
            wasAttracting[id] = attracting;

            if (!tracks.TryGetValue(id, out Track t))
            {
                t = new Track { born = now, pos = pos };
                tracks[id] = t;
                // 새로 떨어진 구슬: 가짜 구슬이 튀어 오르는 연출을 하고, 진짜 구슬은 그동안 숨김
                if (!magnet && Time.timeScale > 0f) { t.faking = true; StartCoroutine(FakeOrb(id, pos, view)); }
            }
            if (t.faking && view != null) shouldHide.Add(view);
        }

        // 사라진 구슬 = 먹힘 → (가짜가 처리하지 않은 것만) 반짝임
        gone.Clear();
        foreach (long id in tracks.Keys) if (!present.Contains(id)) gone.Add(id);
        foreach (long id in gone)
        {
            Track t = tracks[id];
            bool absorbed = wasAttracting.TryGetValue(id, out bool a) && a;
            if (!t.faking && absorbed && player != null) Absorb(player.transform.position);
            tracks.Remove(id);
            wasAttracting.Remove(id);
        }

        // 진짜 구슬 숨김/보임 정리 (풀로 돌아간 것도 다시 보이게)
        foreach (ExperiencePickupView v in shouldHide) if (v != null && hidden.Add(v)) SetVisible(v, false);
        hidden.RemoveWhere(v =>
        {
            if (v == null) return true;
            if (shouldHide.Contains(v)) return false;
            SetVisible(v, true);
            return true;
        });
    }

    private static void SetVisible(ExperiencePickupView v, bool on)
    {
        foreach (SpriteRenderer r in v.GetComponentsInChildren<SpriteRenderer>(true)) r.enabled = on;
    }

    // 가짜 구슬: 튀어 올랐다 떨어짐 → (먹히는 중이면) 캐릭터에게 날아감 → 반짝임
    private IEnumerator FakeOrb(long id, Vector2 start, ExperiencePickupView view)
    {
        var go = new GameObject("ExpOrbPop");
        go.transform.position = start;
        var sr = go.AddComponent<SpriteRenderer>();
        var src = view != null ? view.GetComponent<SpriteRenderer>() : null;
        sr.sprite = src != null ? src.sprite : null;
        if (sr.sprite == null) sr.sprite = Glow();
        if (src != null) { sr.sortingLayerID = src.sortingLayerID; sr.sharedMaterial = src.sharedMaterial; }
        sr.sortingOrder = orbOrder + 1;
        float baseScale = (view != null ? view.transform.localScale.x : 0.26f) * orbScale;

        // 바닥 빛 (작은 그림자 겸 반짝임)
        var shGo = new GameObject("ExpOrbShadow");
        var sh = shGo.AddComponent<SpriteRenderer>();
        sh.sprite = Glow(); sh.color = new Color(0f, 0f, 0f, 0.3f);
        sh.sortingOrder = orbOrder - 1;
        if (WorldSortUtil.Ready) { sh.sortingLayerName = "WorldGround"; sh.sortingOrder = 30000; } // 바닥 그림자
        shGo.transform.position = start;
        shGo.transform.localScale = new Vector3(0.28f, 0.1f, 1f);

        // 1) 튀어 오르기 (위로 갔다가 바닥에 "톡" + 작은 바운스)
        float t = 0f;
        float side = (Random.value - 0.5f) * 0.25f;
        while (t < popTime)
        {
            if (Time.timeScale > 0f) t += Time.deltaTime;
            float k = Mathf.Clamp01(t / popTime);
            float h = k < 0.72f ? Mathf.Sin(k / 0.72f * Mathf.PI) * popHeight
                                : Mathf.Sin((k - 0.72f) / 0.28f * Mathf.PI) * popHeight * 0.22f;
            float sx = side * Mathf.Sin(k * Mathf.PI); // 살짝 옆으로 흔들렸다 제자리
            go.transform.position = start + new Vector2(sx, h);
            float pulse = 1f + 0.25f * Mathf.Sin(k * Mathf.PI * 2f);
            go.transform.localScale = Vector3.one * baseScale * pulse;
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 2f) * 15f);
            shGo.transform.localScale = new Vector3(0.28f - h * 0.15f, 0.1f, 1f);
            yield return null;
        }
        go.transform.rotation = Quaternion.identity;
        Destroy(shGo);

        // 2) 아직 바닥에 있으면 → 진짜 구슬에게 넘김
        bool stillThere = tracks.TryGetValue(id, out Track tr);
        bool attracting = stillThere && wasAttracting.TryGetValue(id, out bool a) && a;
        if (stillThere && !attracting)
        {
            tr.faking = false; // 진짜 구슬이 다시 보임 (같은 자리)
            Destroy(go);
            yield break;
        }

        // 3) 캐릭터에게 빨려 들어감
        float speed = 3f;
        float life = 0f;
        while (life < 1.5f)
        {
            PlayerProgression p = PlayerProgression.Instance;
            if (p == null) break;
            if (Time.timeScale > 0f)
            {
                life += Time.deltaTime;
                speed += 35f * Time.deltaTime;
                Vector2 target = (Vector2)p.transform.position + new Vector2(0f, 0.35f);
                Vector2 cur = go.transform.position;
                Vector2 next = Vector2.MoveTowards(cur, target, speed * Time.deltaTime);
                go.transform.position = next;
                float d = Vector2.Distance(next, target);
                go.transform.localScale = Vector3.one * baseScale * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(d / 0.8f));
                if (d < 0.08f) break;
            }
            yield return null;
        }
        if (PlayerProgression.Instance != null) Absorb(PlayerProgression.Instance.transform.position);
        Destroy(go);
    }

    // 먹었을 때: 캐릭터 몸에서 하늘색 링 + 반짝이 (너무 자주면 하나로)
    private void Absorb(Vector2 playerPos)
    {
        if (Time.time - lastAbsorb < 0.07f) return;
        lastAbsorb = Time.time;
        StartCoroutine(AbsorbFx(playerPos + new Vector2(0f, 0.35f)));
    }

    private IEnumerator AbsorbFx(Vector2 c)
    {
        var ring = new GameObject("ExpAbsorb");
        var r = ring.AddComponent<SpriteRenderer>();
        r.sprite = Glow(); r.sortingOrder = 70;
        var sparks = new List<(Transform tf, SpriteRenderer sr, Vector2 dir)>();
        for (int i = 0; i < 5; i++)
        {
            var s = new GameObject("ExpSpark");
            var ssr = s.AddComponent<SpriteRenderer>();
            ssr.sprite = Glow(); ssr.sortingOrder = 71;
            float ang = (i * 72f + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
            sparks.Add((s.transform, ssr, new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.7f + 0.6f)));
        }
        float t = 0f, dur = 0.32f;
        while (t < dur)
        {
            PlayerProgression p = PlayerProgression.Instance;
            if (p != null) c = (Vector2)p.transform.position + new Vector2(0f, 0.35f); // 캐릭터 따라감
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            ring.transform.position = c;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 0.9f, k);
            r.color = new Color(Cyan.r, Cyan.g, Cyan.b, (1f - k) * 0.7f);
            foreach (var s in sparks)
            {
                s.tf.position = c + s.dir * Mathf.Lerp(0.05f, 0.45f, k);
                s.tf.localScale = Vector3.one * Mathf.Lerp(0.14f, 0.04f, k);
                s.sr.color = new Color(0.85f, 1f, 1f, 1f - k);
            }
            yield return null;
        }
        Destroy(ring);
        foreach (var s in sparks) if (s.tf != null) Destroy(s.tf.gameObject);
    }

    private static Sprite Glow()
    {
        if (glow != null) return glow;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d); a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        glow = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return glow;
    }
}
