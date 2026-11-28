using UnityEngine;

// 장비를 얻으면: 캐릭터 근처에서 장비 그림이 등급 빛과 함께 톡 튀어 올랐다가 캐릭터에게 쏙 들어감
public class ItemGetFx : MonoBehaviour
{
    private SpriteRenderer icon, glow, ray;
    private Vector3 start, peak;
    private float t;
    private const float PopTime = 0.45f, HoldTime = 0.55f, FlyTime = 0.3f;
    private static int live; // 한꺼번에 여러 개면 조금씩 옆으로

    public static void Show(ItemKey key)
    {
        PlayerHealth p = BossUtil.Player();
        if (p == null) return;
        Sprite s = ItemInfo.Icon(key);
        Color c = ItemInfo.GradeColor(key.grade);
        var go = new GameObject("ItemGetFx");
        ItemGetFx fx = go.AddComponent<ItemGetFx>();
        float side = (live % 3 - 1) * 0.9f;
        live++;
        fx.start = p.transform.position + new Vector3(side + Random.Range(-0.3f, 0.3f), 0.2f, 0f);
        fx.peak = fx.start + new Vector3(0f, 1.6f, 0f);
        go.transform.position = fx.start;

        // 뒤에서 도는 빛줄기 (레전드·에픽만)
        if (key.grade >= ItemGrade.Epic)
        {
            var r = new GameObject("Ray"); r.transform.SetParent(go.transform, false);
            fx.ray = r.AddComponent<SpriteRenderer>();
            fx.ray.sprite = SkillUtil.RingSprite();
            fx.ray.color = new Color(c.r, c.g, c.b, 0.5f);
            fx.ray.sortingOrder = 88;
            r.transform.localScale = Vector3.one * 1.6f;
        }
        var g = new GameObject("Glow"); g.transform.SetParent(go.transform, false);
        fx.glow = g.AddComponent<SpriteRenderer>();
        fx.glow.sprite = SkillUtil.CircleSprite();
        fx.glow.color = new Color(c.r, c.g, c.b, 0.45f);
        fx.glow.sortingOrder = 89;
        g.transform.localScale = Vector3.one * 1.1f;

        var i = new GameObject("Icon"); i.transform.SetParent(go.transform, false);
        fx.icon = i.AddComponent<SpriteRenderer>();
        fx.icon.sprite = s != null ? s : SkillUtil.CircleSprite();
        if (s == null) fx.icon.color = c;
        fx.icon.sortingOrder = 90;
        float size = s != null ? Mathf.Max(s.bounds.size.x, s.bounds.size.y) : 1f;
        i.transform.localScale = Vector3.one * (0.9f / Mathf.Max(0.01f, size));
    }

    private void Update()
    {
        t += Time.unscaledDeltaTime;
        PlayerHealth p = BossUtil.Player();
        if (ray != null) ray.transform.Rotate(0f, 0f, 120f * Time.unscaledDeltaTime);
        if (t < PopTime) // 톡 튀어 오름 (조금 커졌다 제자리)
        {
            float k = t / PopTime;
            transform.position = Vector3.Lerp(start, peak, 1f - (1f - k) * (1f - k)) + new Vector3(0f, Mathf.Sin(k * Mathf.PI) * 0.3f, 0f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 1.15f, k);
        }
        else if (t < PopTime + HoldTime) // 잠깐 떠서 반짝
        {
            float k = (t - PopTime) / HoldTime;
            transform.position = peak + new Vector3(0f, Mathf.Sin(k * Mathf.PI * 2f) * 0.06f, 0f);
            transform.localScale = Vector3.one * (1.15f - 0.15f * k);
        }
        else // 캐릭터에게 쏙
        {
            float k = Mathf.Clamp01((t - PopTime - HoldTime) / FlyTime);
            Vector3 target = p != null ? p.transform.position : peak;
            transform.position = Vector3.Lerp(peak, target, k * k);
            transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, k);
            if (k >= 1f) { live = Mathf.Max(0, live - 1); Destroy(gameObject); }
        }
    }
}
