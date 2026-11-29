using UnityEngine;

// 보스가 쏘는 탄. 플레이어에게 닿으면 피해를 주고 사라집니다. (돌/나무는 통과)
public class BossBullet : MonoBehaviour
{
    private Vector2 direction;
    private float speed;
    private float range;
    private float travelled;
    private float radius;
    private int damage;
    private PlayerHealth player;
    private Sprite[] art;
    private string hitId;
    private SpriteRenderer sr;
    private bool spin;
    private float age;

    public static void Spawn(Vector2 position, Vector2 direction, float speed, float range, int damage, Color color, float size = 0.35f)
    {
        GameObject obj = new GameObject("BossBullet");
        obj.transform.position = position;
        obj.transform.localScale = Vector3.one * size;
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = SkillUtil.CircleSprite();
        sr.color = color;
        sr.sortingOrder = 58;

        BossBullet b = obj.AddComponent<BossBullet>();
        // 보스마다 다른 탄 그림: 주황 = 오크 돌 조각 · 초록 = 뿌리 씨앗 · 보라/파랑 = 망령 유령불 (Resources/SkillFx/bullet_*)
        string id = color.g > color.r && color.g > color.b ? "bullet_seed" : color.b > color.r ? "bullet_ghost" : "bullet_rock";
        Sprite[] art = SkillFx.Frames(id);
        if (art != null)
        {
            b.art = art; b.sr = sr; b.spin = id == "bullet_rock";
            b.hitId = id == "bullet_rock" ? "hit_rock" : id == "bullet_seed" ? "hit_seed" : "hit_ghost";
            sr.sprite = art[0];
            sr.color = Color.white;
            // 돌은 폭 기준, 씨앗·유령불은 높이 기준 (그림 가운데 = 탄 머리, 꼬리는 뒤로 길게)
            float s = id == "bullet_rock" ? size * 1.4f / Mathf.Max(0.01f, art[0].bounds.size.x)
                                            : size * 1.5f / Mathf.Max(0.01f, art[0].bounds.size.y);
            obj.transform.localScale = Vector3.one * s;
            if (!b.spin) obj.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }
        b.direction = direction.normalized;
        b.speed = speed;
        b.range = range;
        b.damage = damage;
        b.radius = size * 0.5f;
        b.player = BossUtil.Player();
    }

    private void Update()
    {
        float step = speed * Time.deltaTime;
        if (step <= 0f)
            return;
        if (art != null)
        {
            age += Time.deltaTime;
            sr.sprite = art[Mathf.FloorToInt(age * 10f) % art.Length];
            if (spin) transform.Rotate(0f, 0f, -360f * Time.deltaTime);
        }

        transform.position = (Vector2)transform.position + direction * step;
        travelled += step;

        if (player != null && !player.IsDead
            && Vector2.Distance(transform.position, player.transform.position) <= radius + 0.3f)
        {
            BossUtil.DamagePlayer(player, damage);
            // 맞은 자리: 돌 부서짐 · 씨앗 터짐 · 유령불 튐 (Resources/SkillFx/hit_*)
            if (art != null && hitId != null) KnightUtil.Fx(hitId, transform.position, radius * 2f * 3.2f, 0.35f, 0f, Color.white, false, null, 59);
            Destroy(gameObject);
            return;
        }

        if (travelled >= range)
            Destroy(gameObject);
    }
}
