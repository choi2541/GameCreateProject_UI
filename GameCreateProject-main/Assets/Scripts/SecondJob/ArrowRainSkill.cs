using System.Collections;
using UnityEngine;

// [2차 X] 화살비
// 적이 많은 자리(없으면 앞쪽)에 장판을 깔고, 그 안에 일정 시간 화살이 쏟아지며 계속 피해.
// 그림(Resources/SkillFx/rain_zone 등)이 있으면: 바닥에 눕힌 타원 + 비스듬히 날아와 땅에 박히는 화살 (ArrowRainFx)
//   타원은 원(Radius)과 넓이가 같아요 → 가로로 조금 넓고 세로로 좁음. 피해 범위도 그 타원 그대로.
[DisallowMultipleComponent]
public class ArrowRainSkill : ArcherSkillBase, ISecondJobSkill
{
    [Tooltip("켜면 적이 많이 맞는 자리를 고름 / 끄면 가장 가까운 적")]
    [SerializeField] private bool preferMultipleTargets = true;
    [Header("화살비")]
    [SerializeField, Min(0.5f)] private float radius = 2.5f;
    [SerializeField, Min(0.2f)] private float duration = 2.5f;
    [SerializeField, Min(0.05f)] private float tickInterval = 0.25f;
    [SerializeField, Min(1)] private int damagePerTick = 2;
    [Tooltip("한 번에 떨어지는 화살 연출 개수")]
    [SerializeField, Range(1, 20)] private int arrowsPerTick = 6;
    [Tooltip("떨어지는 화살 이미지 크기. 장판 범위와 피해량은 바뀌지 않습니다.")]
    [SerializeField, Min(0.01f)] private float arrowScale = 0.7f;
    [Tooltip("적이 없을 때 앞쪽 몇 칸에 깔지")]
    [SerializeField, Min(0f)] private float defaultDistance = 3f;
    [SerializeField] private Color zoneColor = new Color(1f, 0.55f, 0.25f, 0.22f);

    private GameObject zone;
    private RainZoneView zoneView;

    private void Reset()
    {
        key = KeyCode.X;
        cooldown = 8f;
        aimRange = 7f;
    }

    protected override bool Cast()
    {
        StopAllCoroutines();
        Vector2 center = Origin + LastMoveDirection * defaultDistance;
        if (preferMultipleTargets) // 적이 가장 많이 들어오는 자리 (팀장님 조준)
            center = SkillTargeting.Rain(Enemies, Origin, aimRange, radius, center).Aim;
        else
        {
            EnemyHealth target = SkillUtil.Nearest(Enemies, Origin, aimRange);
            if (target != null) center = target.transform.position;
        }
        GetComponentInParent<PlayerAttackVisual>()?.PlayAttack(center - Origin);
        StartCoroutine(Rain(center));
        return true;
    }

    private IEnumerator Rain(Vector2 center)
    {
        if (zone != null) Destroy(zone);
        if (zoneView != null) zoneView.End();
        bool art = ArrowRainFx.HasArt;
        Vector2 radii = art ? ArrowRainFx.Radii(radius) : new Vector2(radius, radius);
        if (art) zoneView = RainZoneView.Spawn(center, radii, duration);
        else
        {
            zone = CreateZone(center);
            SkillFx.Burst(center, radius * 2f, radius * 2.3f, new Color(1f, 0.7f, 0.3f, 0.7f), 0.3f, true);
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            while (Time.timeScale <= 0f && !OwnerDead) yield return null;
            if (OwnerDead) break;
            for (int i = 0; i < arrowsPerTick; i++)
            {
                Vector2 spot = ArrowRainFx.RandomPoint(center, radii);
                // 새 그림: 그림자 → 비스듬히 날아옴 → 흙먼지 + 땅에 박힘 (크기는 Arrow Scale로 조절, 조금씩 엇갈려 떨어짐)
                if (art && RainArrowView.Spawn(spot, arrowScale / 0.7f, Random.Range(0f, Mathf.Max(0.05f, tickInterval) * 0.7f))) continue;
                // 예전 그림: 떨어지는 화살(3칸) → 땅에 닿으면 흙·초록 불꽃
                if (!SkillFx.FallFrames("rain_arrow", spot, 1.6f, 0.14f, 1.4f * arrowScale / 0.7f, "rain_hit", 0.9f, 0.3f))
                    SkillFx.Fall(arrowSprite, spot, 1.6f, arrowColor, 0.14f, Mathf.Max(0.01f, arrowScale));
            }
            if (art) ArrowRainFx.DamageInEllipse(Enemies, center, radii, SkillModifiers.Damage(damagePerTick));
            else SkillUtil.DamageInRadius(Enemies, center, radius, SkillModifiers.Damage(damagePerTick));

            float wait = Mathf.Min(Mathf.Max(0.05f, tickInterval), duration - elapsed);
            yield return new WaitForSeconds(wait);
            elapsed += wait;
        }

        if (zone != null) Destroy(zone);
        if (zoneView != null) { zoneView.End(); zoneView = null; }
    }

    private GameObject CreateZone(Vector2 center)
    {
        GameObject obj = new GameObject("ArrowRainZone");
        obj.transform.position = center;
        obj.transform.localScale = Vector3.one * radius * 2f;

        // 그림이 있으면: 초록 원형 표시가 은은하게 깜빡임 (장판 크기 그대로)
        if (SkillFx.Loop("rain_mark", obj.transform, radius * 2f, 6f, 6) != null) return obj;

        SpriteRenderer fill = obj.AddComponent<SpriteRenderer>();
        fill.sprite = SkillUtil.CircleSprite();
        fill.color = zoneColor;
        fill.sortingOrder = 5;

        GameObject edge = new GameObject("Edge");
        edge.transform.SetParent(obj.transform, false);
        SpriteRenderer ring = edge.AddComponent<SpriteRenderer>();
        ring.sprite = SkillUtil.RingSprite();
        ring.color = new Color(zoneColor.r, zoneColor.g, zoneColor.b, 0.8f);
        ring.sortingOrder = 6;
        return obj;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (zone != null) Destroy(zone);
        if (zoneView != null) { zoneView.End(); zoneView = null; }
    }
}
