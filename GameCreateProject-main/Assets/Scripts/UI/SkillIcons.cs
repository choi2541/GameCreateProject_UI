using System.Collections.Generic;
using UnityEngine;

// 받은 스킬 아이콘 (Resources/SkillIcons/knight_01~20, archer_01~20)
//   기사: 1~4 1차 Z·X·C·SHIFT / 5~8 2차 / 9~12 마검사 / 13~16 버서커 / 17 검의 연꽃 · 18 천검 난무 · 19 각성 · 20 정령왕 강림
//   궁수: 1~4 1차 / 5~8 2차 / 9~12 폭풍 / 13~16 그림자 / 17 뇌령의 화살 · 18 폭풍 소환 · 19 그림자 추적 · 20 그림자 군단
// 스킬 칸(SkillSlotUI) · 4차 칸이 여기서 아이콘을 받아 감. 그림이 없으면 원래 아이콘 그대로.
public static class SkillIcons
{
    private static readonly Dictionary<string, string> ByType = new Dictionary<string, string>
    {
        // 기사
        { "KnightHeavySlash", "knight_01" }, { "KnightGroundSlam", "knight_02" }, { "KnightSwordWave", "knight_03" },
        { "KnightComboSlash", "knight_05" }, { "KnightWarCry", "knight_06" }, { "KnightSwordThrow", "knight_07" },
        { "SpellbladeElementSwap", "knight_09" }, { "SpellbladeSlashY", "knight_10" }, { "SpellbladeBurst", "knight_11" },
        { "BerserkerBloodSlam", "knight_13" }, { "BerserkerFrenzy", "knight_14" }, { "BloodMoonSlash", "knight_15" },
        { "BerserkerDeathLotus", "knight_17" }, { "BerserkerOrigin", "knight_18" },
        { "SpellbladeAwakening", "knight_19" }, { "SpellbladeSpiritKing", "knight_20" },
        // 궁수
        { "PiercingProjectileSkill", "archer_01" }, { "FirstFanShotSkill", "archer_02" }, { "BoomerangDaggerSkill", "archer_03" },
        { "ArcherVolleySkill", "archer_05" }, { "ArrowRainSkill", "archer_06" }, { "CrystalArrowSkill", "archer_07" },
        { "GaleBarrageSkill", "archer_09" }, { "WindVortexSkill", "archer_10" }, { "PiercingGaleSkill", "archer_11" },
        { "ShadowPierceSkill", "archer_13" }, { "CurseBurstSkill", "archer_14" }, { "DarkSnipeSkill", "archer_15" },
        { "ThunderSpiritArrow", "archer_17" }, { "StormSummon", "archer_18" },
        { "ShadowHomingArrow", "archer_19" }, { "ShadowLegion", "archer_20" },
    };

    private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    public static Sprite Load(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (cache.TryGetValue(id, out Sprite s) && s != null) return s;
        Texture2D tex = Resources.Load<Texture2D>("SkillIcons/" + id);
        s = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        cache[id] = s;
        return s;
    }

    public static Sprite ForType(string typeName)
    {
        return typeName != null && ByType.TryGetValue(typeName, out string id) ? Load(id) : null;
    }

    // 칸에 연결된 스킬의 아이콘 (대쉬 칸은 지금 직업·단계에 맞는 SHIFT 아이콘)
    public static Sprite For(MonoBehaviour source)
    {
        if (source == null) return null;
        string name = source.GetType().Name;
        Sprite s = ForType(name);
        if (s != null) return s;
        if (name.IndexOf("Dash", System.StringComparison.OrdinalIgnoreCase) >= 0) return DashIcon();
        return null;
    }

    public static Sprite DashIcon()
    {
        PlayerProgression p = PlayerProgression.Instance;
        if (p == null) return null;
        if (p.CurrentJob == PlayerJob.Warrior)
        {
            KnightJobSystem k = KnightJobSystem.Instance;
            int tier = k != null ? k.Tier : 1;
            if (tier <= 0) return null;
            if (tier == 1) return Load("knight_04");
            if (tier == 2) return Load("knight_08");
            return Load(k.Branch == KnightBranch.Spellblade ? "knight_12" : "knight_16");
        }
        if (p.CurrentJob == PlayerJob.Archer)
        {
            JobTierSystem j = JobTierSystem.Instance;
            if (j != null && j.Tier >= 3) return Load(j.Branch == ArcherBranch.Storm ? "archer_12" : "archer_16");
            SecondJobSystem s2 = SecondJobSystem.Instance;
            return Load(s2 != null && s2.HasAdvanced ? "archer_08" : "archer_04");
        }
        return null;
    }
}

// 대쉬할 때 먼지·바람 이펙트 (Resources/SkillFx/dash_dust, 흰색 그림에 직업 색을 입힘)
public class DashDustFx : DashAddon
{
    public static void Ensure()
    {
        PlayerMovement m = Object.FindAnyObjectByType<PlayerMovement>();
        if (m != null && m.GetComponent<DashDustFx>() == null) m.gameObject.AddComponent<DashDustFx>();
    }

    protected override void OnDashStart(Vector2 direction, Vector2 from)
    {
        if (direction == Vector2.zero) direction = Vector2.right;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        KnightUtil.Fx("dash_dust", from - direction * 0.3f, 1.1f, 0.35f, angle, JobColor(), direction.x < 0f, null, 30);
    }

    private static Color JobColor()
    {
        PlayerProgression p = PlayerProgression.Instance;
        if (p == null || p.CurrentJob == PlayerJob.None) return Color.white;
        if (p.CurrentJob == PlayerJob.Warrior)
        {
            KnightJobSystem k = KnightJobSystem.Instance;
            if (k != null && k.Tier >= 3) return k.Branch == KnightBranch.Spellblade ? new Color(0.75f, 0.9f, 1f) : new Color(1f, 0.6f, 0.6f);
            return new Color(1f, 0.92f, 0.8f);
        }
        JobTierSystem j = JobTierSystem.Instance;
        if (j != null && j.Tier >= 3) return j.Branch == ArcherBranch.Storm ? new Color(0.7f, 1f, 0.95f) : new Color(0.85f, 0.7f, 1f);
        return new Color(0.85f, 1f, 0.8f);
    }
}
