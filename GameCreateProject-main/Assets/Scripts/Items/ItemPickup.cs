using UnityEngine;

// 바닥에 떨어진 장비 (경험치 구슬처럼)
//   톡 튀어 나와 바닥에 떨어짐 → 둥실둥실 + 등급 색 빛 → 가까이 가면 빨려 와서 먹힘 → 가방에 들어감
//   보스가 떨어뜨린 건 잠깐 뒤에 알아서 날아옴
public class ItemPickup : MonoBehaviour
{
    public const float AttractRadius = 2.6f;  // 이 안에 들어오면 빨려 옴
    private const float CollectRadius = 0.45f;
    private const float PopTime = 0.45f;

    private ItemKey key;
    private bool autoFly;
    private float age, speed;
    private bool flying;
    private Vector3 from, land;
    private Transform body;
    private SpriteRenderer glow, ring, beam;
    private SpriteRenderer art;   // 그림으로 만든 바닥 빛 (Resources/SkillFx/drop_<등급>)
    private string artId;
    private const float ArtWidth = 2.0f; // 바닥 빛 그림 가로 크기(월드)

    public static ItemPickup Drop(Vector2 pos, ItemKey key, bool autoFly = false)
    {
        var go = new GameObject("ItemPickup_" + ItemInfo.Name(key));
        go.transform.position = pos;
        ItemPickup p = go.AddComponent<ItemPickup>();
        p.key = key;
        p.autoFly = autoFly;
        p.from = pos;
        p.land = pos + Random.insideUnitCircle.normalized * Random.Range(0.5f, 1.1f);
        Color c = ItemInfo.GradeColor(key.grade);

        // 바닥 빛 그림이 있으면 그걸로 (4장 반복: 일반 흰빛 / 레어 파란 고리 / 에픽 보라 마법진+빛기둥 / 레전드 금빛 마법진+빛기둥)
        p.artId = "drop_" + ItemInfo.GradeKeys[(int)key.grade];
        Sprite[] frames = SkillFx.Frames(p.artId);
        if (frames != null)
        {
            var a = new GameObject("GlowArt"); a.transform.SetParent(go.transform, false);
            a.transform.localPosition = new Vector3(0f, -0.28f, 0f);
            float w = Mathf.Max(0.01f, frames[0].bounds.size.x);
            a.transform.localScale = Vector3.one * (ArtWidth / w);
            p.art = a.AddComponent<SpriteRenderer>();
            p.art.sprite = frames[0];
            p.art.sortingOrder = 68;
        }
        else
        {
        // 바닥 빛 (그림이 없을 때: 코드로 그린 빛)
        var g = new GameObject("Glow"); g.transform.SetParent(go.transform, false);
        g.transform.localScale = new Vector3(1.3f, 0.6f, 1f);
        g.transform.localPosition = new Vector3(0f, -0.28f, 0f);
        p.glow = g.AddComponent<SpriteRenderer>();
        p.glow.sprite = SkillUtil.CircleSprite();
        p.glow.color = new Color(c.r, c.g, c.b, 0.35f);
        p.glow.sortingOrder = 68;

        // 에픽·레전드: 위로 솟는 빛기둥 + 도는 고리 (멀리서도 보이게)
        if (key.grade >= ItemGrade.Epic)
        {
            var b = new GameObject("Beam"); b.transform.SetParent(go.transform, false);
            b.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            b.transform.localScale = new Vector3(0.35f, 2.4f, 1f);
            p.beam = b.AddComponent<SpriteRenderer>();
            p.beam.sprite = SkillUtil.CircleSprite();
            p.beam.color = new Color(c.r, c.g, c.b, 0.25f);
            p.beam.sortingOrder = 67;
            var r = new GameObject("Ring"); r.transform.SetParent(go.transform, false);
            r.transform.localScale = Vector3.one * 1.1f;
            p.ring = r.AddComponent<SpriteRenderer>();
            p.ring.sprite = SkillUtil.RingSprite();
            p.ring.color = new Color(c.r, c.g, c.b, 0.55f);
            p.ring.sortingOrder = 69;
        }
        }

        // 장비 그림
        var ic = new GameObject("Icon"); ic.transform.SetParent(go.transform, false);
        p.body = ic.transform;
        SpriteRenderer sr = ic.AddComponent<SpriteRenderer>();
        sr.sprite = ItemInfo.Icon(key);
        if (sr.sprite == null) { sr.sprite = SkillUtil.CircleSprite(); sr.color = c; }
        float size = sr.sprite != null ? Mathf.Max(sr.sprite.bounds.size.x, sr.sprite.bounds.size.y) : 1f;
        ic.transform.localScale = Vector3.one * (0.75f / Mathf.Max(0.01f, size));
        sr.sortingOrder = 70;
        return p;
    }

    private void Update()
    {
        age += Time.deltaTime;
        PlayerHealth player = BossUtil.Player();

        // 1) 톡 튀어나와 떨어짐
        if (age < PopTime)
        {
            float k = age / PopTime;
            Vector3 p = Vector3.Lerp(from, land, k);
            transform.position = p;
            body.localPosition = new Vector3(0f, Mathf.Sin(k * Mathf.PI) * 0.9f, 0f);
            return;
        }

        // 2) 둥실둥실 + 빛 깜빡
        float bob = Mathf.Sin(age * 3.2f) * 0.08f;
        body.localPosition = new Vector3(0f, 0.12f + bob, 0f);
        if (art != null) { Sprite s = SkillFx.LoopFrame(artId, age, 6f); if (s != null) art.sprite = s; }
        if (glow != null) { Color c = glow.color; c.a = 0.28f + 0.12f * Mathf.Sin(age * 4f); glow.color = c; }
        if (ring != null) ring.transform.Rotate(0f, 0f, 90f * Time.deltaTime);
        if (beam != null) { Color c = beam.color; c.a = 0.18f + 0.1f * Mathf.Sin(age * 2.5f); beam.color = c; }

        if (player == null) return;
        Vector2 to = player.transform.position - transform.position;
        float d = to.magnitude;

        // 3) 가까이 오면(또는 보스 장비면 잠깐 뒤) 빨려 옴
        if (!flying && (d <= AttractRadius || (autoFly && age > 1.4f))) { flying = true; speed = 3f; }
        if (flying)
        {
            speed += 22f * Time.deltaTime;
            transform.position += (Vector3)(to.normalized * Mathf.Min(d, speed * Time.deltaTime));
            if (beam != null) beam.enabled = false;
            if (art != null) art.enabled = false;
        }
        if (d <= CollectRadius) Collect();
    }

    private void Collect()
    {
        PlayerEquipment eq = PlayerEquipment.Ensure();
        if (eq != null) eq.Add(key, true, false); // 이미 날아와 먹었으니 튀어나오는 그림은 생략
        Destroy(gameObject);
    }
}
