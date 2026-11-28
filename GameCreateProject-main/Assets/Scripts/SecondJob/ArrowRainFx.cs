using System.Collections.Generic;
using UnityEngine;

// [2차 X 화살비] 그림 연출 (바닥에 눕힌 타원 표시 + 비스듬히 날아와 땅에 박히는 화살)
//   그림: Resources/SkillFx/rain_zone, rain_fall, rain_stuck, rain_burst, rain_shadow
//   그림이 없으면 ArrowRainSkill이 예전 방식(원 + 수직 화살)으로 그립니다.
public static class ArrowRainFx
{
    // 바닥 표시 그림의 세로 ÷ 가로 (위에서 비스듬히 내려다본 원)
    public const float Flatten = 0.515f;

    // 그림 안에서의 기준점 (왼쪽 아래 = 0,0) — 화살촉 / 박힌 화살의 밑동
    public static readonly Vector2 FallTip = new Vector2(0.10f, 0.005f);
    public static readonly Vector2 StuckBase = new Vector2(0.20f, 0.007f);
    // 화살이 날아오는 쪽 (그림 속 화살의 기울기와 같음: 오른쪽 위에서 왼쪽 아래로)
    public static readonly Vector2 FromDirection = new Vector2(0.285f, 0.959f);

    public static bool HasArt => SkillFx.Frames("rain_zone") != null && SkillFx.Frames("rain_fall") != null;

    // 원(반지름 radius)과 넓이가 같은 타원의 가로·세로 반지름
    public static Vector2 Radii(float radius)
    {
        float k = Mathf.Sqrt(Flatten);
        return new Vector2(radius / k, radius * k);
    }

    public static Vector2 RandomPoint(Vector2 center, Vector2 radii) => center + Vector2.Scale(Random.insideUnitCircle, radii);

    // 타원 안의 적에게 피해 (돌려주는 값 = 맞은 수)
    public static int DamageInEllipse(Transform container, Vector2 center, Vector2 radii, int damage)
    {
        int count = 0;
        float rx = radii.x + SkillUtil.EnemyRadius, ry = radii.y + SkillUtil.EnemyRadius;
        List<EnemyHealth> list = SkillUtil.EnemiesNow(container);
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth enemy = list[i];
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
            Vector2 d = (Vector2)enemy.transform.position - center;
            if (d.x * d.x / (rx * rx) + d.y * d.y / (ry * ry) > 1f) continue;
            enemy.TakeDamage(damage);
            count++;
        }
        return count;
    }

    // 그림의 기준점(anchor)이 world 위치에 오도록 놓음. width = 그림 가로 크기(칸)
    public static void Place(SpriteRenderer r, Sprite sprite, Vector2 world, float width, Vector2 anchor)
    {
        r.sprite = sprite;
        Vector2 size = sprite.bounds.size;
        float s = width / Mathf.Max(0.0001f, size.x);
        r.transform.localScale = new Vector3(s, s, 1f);
        r.transform.position = new Vector3(world.x + (0.5f - anchor.x) * size.x * s, world.y + (0.5f - anchor.y) * size.y * s, 0f);
    }

    public static SpriteRenderer NewRenderer(string name, Transform parent, int order)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sortingOrder = order;
        return r;
    }
}

// 바닥 표시: 나타남(0~1) → 은은하게 깜빡임(2~5 반복) → 사라짐(6~7)
public class RainZoneView : MonoBehaviour
{
    private const float AppearSeconds = 0.18f, FadeSeconds = 0.25f, LoopFps = 5f;
    private Sprite[] frames;
    private SpriteRenderer view;
    private float age, life, width;

    public static RainZoneView Spawn(Vector2 center, Vector2 radii, float seconds)
    {
        Sprite[] f = SkillFx.Frames("rain_zone");
        if (f == null) return null;
        var go = new GameObject("ArrowRainZone");
        go.transform.position = center;
        RainZoneView v = go.AddComponent<RainZoneView>();
        v.frames = f;
        v.life = seconds;
        v.width = radii.x * 2f * 1.02f; // 그림 가로 = 타원 가로 (테두리 장식만큼 살짝 크게)
        v.view = ArrowRainFx.NewRenderer("View", go.transform, -3); // 땅 위, 캐릭터·그림자 아래
        v.Show();
        return v;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= life + FadeSeconds) { Destroy(gameObject); return; }
        Show();
    }

    // 스킬이 일찍 끝나면(사망 등) 바로 사라지는 단계로
    public void End() { if (age < life) life = age; }

    private void Show()
    {
        int last = frames.Length - 1, index;
        if (frames.Length < 8) index = Mathf.Min(last, (int)(age * LoopFps) % frames.Length);
        else if (age < AppearSeconds) index = age < AppearSeconds * 0.5f ? 0 : 1;
        else if (age < life) index = 2 + (int)((age - AppearSeconds) * LoopFps) % 4;
        else index = age - life < FadeSeconds * 0.5f ? 6 : 7;
        ArrowRainFx.Place(view, frames[index], transform.position, width, new Vector2(0.5f, 0.5f));
    }
}

// 화살 한 발: 떨어질 자리에 그림자 → 비스듬히 날아옴 → 흙먼지 + 땅에 박힘 → 사라짐
public class RainArrowView : MonoBehaviour
{
    private const float FallSeconds = 0.2f, FallDistance = 3.4f;
    private const float BurstSeconds = 0.36f, StuckSeconds = 0.6f, StuckFadeSeconds = 0.2f;
    private const float ArrowWidth = 0.42f;   // 떨어지는 화살 그림의 가로 (칸), scale 1 기준
    private const float BurstWidth = 1.05f, ShadowWidth = 0.5f;

    private Sprite[] fall, stuck, burst, shadow;
    private SpriteRenderer arrowView, burstView, shadowView;
    private Vector2 spot;
    private float age, scale, stuckWidth;
    private bool landed;

    public static bool Spawn(Vector2 spot, float scale, float delay)
    {
        Sprite[] f = SkillFx.Frames("rain_fall");
        if (f == null) return false;
        var go = new GameObject("RainArrow");
        go.transform.position = spot;
        RainArrowView v = go.AddComponent<RainArrowView>();
        v.spot = spot;
        v.scale = Mathf.Max(0.05f, scale);
        v.age = -Mathf.Max(0f, delay);
        v.fall = f;
        v.stuck = SkillFx.Frames("rain_stuck");
        v.burst = SkillFx.Frames("rain_burst");
        v.shadow = SkillFx.Frames("rain_shadow");
        v.arrowView = ArrowRainFx.NewRenderer("Arrow", go.transform, 61);
        v.arrowView.enabled = false;
        if (v.shadow != null) { v.shadowView = ArrowRainFx.NewRenderer("Shadow", go.transform, -2); v.shadowView.enabled = false; }
        if (v.burst != null) { v.burstView = ArrowRainFx.NewRenderer("Burst", go.transform, 9); v.burstView.enabled = false; }
        // 박힌 화살은 떨어지는 화살과 같은 도트 크기
        if (v.stuck != null) v.stuckWidth = ArrowWidth * v.stuck[0].bounds.size.x / Mathf.Max(0.0001f, f[0].bounds.size.x);
        return true;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age < 0f) return;

        if (age < FallSeconds)
        {
            float u = age / FallSeconds;
            Vector2 tip = spot + ArrowRainFx.FromDirection * FallDistance * (1f - u);
            arrowView.enabled = true;
            ArrowRainFx.Place(arrowView, fall[Mathf.Min(fall.Length - 1, (int)(u * fall.Length))], tip, ArrowWidth * scale, ArrowRainFx.FallTip);
            if (shadowView != null)
            {
                shadowView.enabled = true;
                ArrowRainFx.Place(shadowView, shadow[Mathf.Min(shadow.Length - 1, (int)(u * shadow.Length))], spot, ShadowWidth * scale, new Vector2(0.5f, 0.5f));
            }
            return;
        }

        float t = age - FallSeconds;
        if (!landed)
        {
            landed = true;
            arrowView.sortingOrder = 9; // 땅에 박힌 뒤에는 나무 윗부분보다 아래
            if (stuck == null) arrowView.enabled = false;
        }
        if (t >= Mathf.Max(BurstSeconds, stuck != null ? StuckSeconds : 0f)) { Destroy(gameObject); return; }

        if (burstView != null)
        {
            burstView.enabled = t < BurstSeconds;
            if (burstView.enabled)
                ArrowRainFx.Place(burstView, burst[Mathf.Min(burst.Length - 1, (int)(t / BurstSeconds * burst.Length))], spot, BurstWidth * scale, new Vector2(0.5f, 0f));
        }
        if (stuck != null)
        {
            // 0: 막 박힘 → 1: 휘청 → 2: 멈춤 … 마지막 칸: 흐려짐
            int index = t < 0.07f ? 0 : t < 0.16f ? Mathf.Min(1, stuck.Length - 1) : Mathf.Min(2, stuck.Length - 1);
            float fadeStart = StuckSeconds - StuckFadeSeconds;
            float alpha = 1f;
            if (t >= fadeStart)
            {
                index = stuck.Length - 1;
                alpha = Mathf.Clamp01(1f - (t - fadeStart) / StuckFadeSeconds);
            }
            ArrowRainFx.Place(arrowView, stuck[index], spot, stuckWidth * scale, ArrowRainFx.StuckBase);
            arrowView.color = new Color(1f, 1f, 1f, alpha);
            if (shadowView != null)
            {
                ArrowRainFx.Place(shadowView, shadow[Mathf.Min(shadow.Length - 1, 3)], spot, ShadowWidth * scale, new Vector2(0.5f, 0.5f));
                shadowView.color = new Color(1f, 1f, 1f, alpha);
            }
        }
        else if (shadowView != null) shadowView.enabled = false;
    }
}
