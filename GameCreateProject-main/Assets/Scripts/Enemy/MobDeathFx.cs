using System.Collections.Generic;
using UnityEngine;

// 몹이 죽으면 그 자리에서 죽는 그림을 재생 (Resources/SkillFx/mob_death_<종류>)
//   2·3단계 몹: mob_death_treant · sapling · wolf · sprout · zombie · skeleton · ghoul · skarcher
//   1단계 몹: mob_death_slime_<색> · mob_death_mushroom_<색> (색 = green · blue · purple · red · yellow)
//   그림이 없으면 연기 뭉게(mob_poof)만
public static class MobDeathFx
{
    private static readonly string[] Colors = { "green", "blue", "purple", "red", "yellow" };
    private static readonly HashSet<EnemyHealth> handled = new HashSet<EnemyHealth>();
    private static float nextClean;

    // 죽은 몹을 모두 찾아서 한 번씩만 재생
    public static void OnKill()
    {
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
        {
            if (e == null || !e.IsDead || handled.Contains(e)) continue;
            handled.Add(e);
            if (e.GetComponent<BossController>() != null || e.GetComponent<BossHitProxy>() != null) continue;
            if (!Play(e)) KnightUtil.Fx("mob_poof", e.transform.position, 1.2f, 0.4f, 0f, Color.white, false, null, 47);
        }
        if (Time.unscaledTime >= nextClean)
        {
            nextClean = Time.unscaledTime + 3f;
            handled.RemoveWhere(x => x == null);
        }
    }

    private static string IdFor(EnemyHealth e)
    {
        MobLook look = e.GetComponent<MobLook>();
        if (look != null && !string.IsNullOrEmpty(look.KindId)) return "mob_death_" + look.KindId;
        if (e.GetComponent<SlingshotGoblin>() != null) return "mob_death_goblin";
        EnemyAppearance app = e.GetComponent<EnemyAppearance>();
        if (app != null && app.enabled && app.VariantIndex >= 0)
            return (app.IsSlime ? "mob_death_slime_" : "mob_death_mushroom_") + Colors[Mathf.Clamp(app.VariantIndex, 0, Colors.Length - 1)];
        return null;
    }

    public static bool Play(EnemyHealth e)
    {
        string id = IdFor(e);
        if (id == null) return false;
        Sprite[] src = SkillFx.Frames(id);
        SpriteRenderer sr = e.GetComponent<SpriteRenderer>();
        if (src == null || src.Length == 0 || sr == null || sr.sprite == null) return false;
        Sprite[] frames = MobThemes.RebuildLike(src, sr.sprite);
        var go = new GameObject("MobDeath");
        go.transform.position = e.transform.position;
        go.transform.localScale = e.transform.lossyScale;
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = frames[0];
        r.flipX = sr.flipX;
        r.sortingLayerID = sr.sortingLayerID;
        r.sortingOrder = sr.sortingOrder;
        go.AddComponent<MobDeathAnim>().frames = frames;
        return true;
    }
}

public class MobDeathAnim : MonoBehaviour
{
    public Sprite[] frames;
    private SpriteRenderer sr;
    private float t;
    private const float Fps = 10f, Fade = 0.35f;
    private void Awake() { sr = GetComponent<SpriteRenderer>(); }
    private void Update()
    {
        if (sr == null || frames == null || frames.Length == 0) { Destroy(gameObject); return; }
        t += Time.deltaTime;
        int i = Mathf.FloorToInt(t * Fps);
        if (i < frames.Length) { sr.sprite = frames[i]; return; }
        float k = (t - frames.Length / Fps) / Fade;
        if (k >= 1f) { Destroy(gameObject); return; }
        sr.color = new Color(1f, 1f, 1f, 1f - k);
    }
}
