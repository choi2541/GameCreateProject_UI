using System.Collections.Generic;
using UnityEngine;

// 단검 투척의 단검. 끝에 갈수록 느려졌다가 주인에게 돌아옵니다. 갈 때 / 올 때 각각 적마다 한 번씩 맞음.
public class BoomerangDagger : MonoBehaviour
{
    private Transform owner;
    private Transform enemies;
    private Vector2 direction;
    private int damage, returnDamage;
    private float range, speed, hitRadius, spin;
    private float traveled, life, returnTime;
    private bool returning;
    private readonly HashSet<EnemyHealth> hit = new HashSet<EnemyHealth>();

    public static BoomerangDagger Spawn(Transform owner, Vector2 from, Vector2 direction, int damage, int returnDamage,
        float range, float speed, float hitRadius, float length, float spin, Transform enemies, Sprite fallback, Color fallbackColor)
    {
        var go = new GameObject("BoomerangDagger");
        go.transform.position = from;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        Sprite[] frames = SkillFx.Frames("dagger");
        bool hasArt = frames != null && frames.Length > 0 && frames[0] != null;
        sr.sprite = hasArt ? frames[0] : (fallback != null ? fallback : SkillUtil.ArrowSprite());
        sr.color = hasArt ? Color.white : fallbackColor;
        sr.sortingOrder = 60;
        if (sr.sprite != null)
        {
            float w = sr.sprite.bounds.size.x;
            if (w > 0.0001f) go.transform.localScale = Vector3.one * (length / w);
        }

        BoomerangDagger d = go.AddComponent<BoomerangDagger>();
        d.owner = owner;
        d.enemies = enemies;
        d.direction = direction.normalized;
        d.damage = damage;
        d.returnDamage = returnDamage;
        d.range = Mathf.Max(0.5f, range);
        d.speed = Mathf.Max(0.5f, speed);
        d.hitRadius = hitRadius;
        d.spin = spin;
        return d;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        life += dt;
        if (owner == null || life > 8f) { Destroy(gameObject); return; }

        Vector2 pos = transform.position;
        if (!returning)
        {
            // 끝에 갈수록 느려짐 (25%까지)
            float t = Mathf.Clamp01(traveled / range);
            float step = speed * Mathf.Lerp(1f, 0.25f, t * t) * dt;
            pos += direction * step;
            traveled += step;
            if (traveled >= range)
            {
                returning = true;
                hit.Clear(); // 돌아올 때 다시 맞음
            }
        }
        else
        {
            // 돌아오면서 다시 빨라짐 (플레이어가 움직여도 따라옴)
            returnTime += dt;
            Vector2 target = owner.position;
            float step = speed * Mathf.Lerp(0.3f, 1.15f, Mathf.Clamp01(returnTime / 0.35f)) * dt;
            if (Vector2.Distance(pos, target) <= Mathf.Max(0.35f, step)) { Destroy(gameObject); return; }
            pos = Vector2.MoveTowards(pos, target, step);
        }
        transform.position = pos;
        transform.Rotate(0f, 0f, -spin * dt);

        int amount = returning ? returnDamage : damage;
        if (amount <= 0 || enemies == null) return;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(enemies);
        float r2 = hitRadius * hitRadius;
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || !e.isActiveAndEnabled || e.IsDead || hit.Contains(e)) continue;
            if (((Vector2)e.transform.position - pos).sqrMagnitude > r2) continue;
            hit.Add(e);
            e.TakeDamage(amount);
        }
    }
}
