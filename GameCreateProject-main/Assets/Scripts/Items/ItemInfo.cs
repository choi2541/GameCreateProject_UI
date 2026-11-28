using System;
using UnityEngine;

public enum ItemKind { Armor, Weapon }
public enum ArmorSlot { Helmet, Top, Bottom, Boots }
public enum WeaponType { StormBow, ShadowBow, SpiritSword, BloodSword, Common }
public enum ItemGrade { Common, Rare, Epic, Legend }
// 세트: 에픽 = 사냥꾼·수확·철벽 / 레전드 = 피의 서약·질풍·수호
public enum GearSet { None = -1, Hunter = 0, Harvest = 1, Bulwark = 2, BloodOath = 3, Gale = 4, Guardian = 5, Shadow = 6, Element = 7 }

// 아이템 하나의 종류 (같은 종류는 개수로 쌓임)
[Serializable]
public struct ItemKey : IEquatable<ItemKey>
{
    public ItemKind kind;
    public int slot;       // 방어구: ArmorSlot, 무기: WeaponType
    public ItemGrade grade;
    public GearSet set;    // 에픽·레전드 방어구만. 나머지는 None

    public static ItemKey Armor(ArmorSlot slot, ItemGrade grade, GearSet set) =>
        new ItemKey { kind = ItemKind.Armor, slot = (int)slot, grade = grade, set = grade >= ItemGrade.Epic ? set : GearSet.None };
    public static ItemKey Weapon(WeaponType type, ItemGrade grade) =>
        new ItemKey { kind = ItemKind.Weapon, slot = (int)type, grade = grade, set = GearSet.None };

    public bool IsArmor => kind == ItemKind.Armor;
    public ArmorSlot ArmorSlot => (ArmorSlot)slot;
    public WeaponType WeaponType => (WeaponType)slot;

    public bool Equals(ItemKey o) => kind == o.kind && slot == o.slot && grade == o.grade && set == o.set;
    public override bool Equals(object obj) => obj is ItemKey k && Equals(k);
    public override int GetHashCode() => ((int)kind * 31 + slot) * 31 * 31 + (int)grade * 31 + (int)set + 1;
}

// 이름·색·설명 (나중에 이름을 바꾸려면 여기만 고치면 됨)
public static class ItemInfo
{
    public const int SlotCount = 4, GradeCount = 4, WeaponCount = 5;
    public static readonly string[] SlotNames = { "투구", "상의", "하의", "신발" };
    public static readonly string[] SlotKeys = { "helmet", "top", "bottom", "boots" };
    public static readonly string[] GradeNames = { "일반", "레어", "에픽", "레전드" };
    public static readonly string[] GradeKeys = { "common", "rare", "epic", "legend" };
    public static readonly Color[] GradeColors =
    {
        new Color(0.82f, 0.82f, 0.80f), // 일반: 회색
        new Color(0.36f, 0.66f, 1.00f), // 레어: 파랑
        new Color(0.78f, 0.45f, 1.00f), // 에픽: 보라
        new Color(1.00f, 0.72f, 0.20f), // 레전드: 금색
    };

    // ───────── 아이템 이름 (등급마다 다름: 일반 = 모험가의, 레어 = 장인의, 에픽·레전드 = 고유 이름) ─────────
    // 방어구 [부위] 투구·상의·하의·신발
    private static readonly string[] CommonArmor = { "모험가의 투구", "모험가의 상의", "모험가의 하의", "모험가의 신발" };
    private static readonly string[] RareArmor = { "장인의 투구", "장인의 상의", "장인의 하의", "장인의 신발" };
    // 에픽·레전드 방어구 [세트, 부위] (세트 순서: 사냥꾼, 수확, 철벽, 피의 서약, 질풍, 수호)
    private static readonly string[,] SetArmor =
    {
        { "사냥꾼의 두건", "사냥꾼의 가죽 갑옷", "사냥꾼의 각반", "사냥꾼의 장화" },
        { "수확자의 밀짚 투구", "수확자의 외투", "수확자의 덧바지", "수확자의 흙빛 장화" },
        { "철벽의 투구", "철벽의 흉갑", "철벽의 다리 갑옷", "철벽의 강철 장화" },
        { "피의 서약 왕관", "피의 서약 갑옷", "피의 서약 각반", "피의 서약 장화" },
        { "질풍의 깃털 투구", "질풍의 망토 갑옷", "질풍의 각반", "바람걸음 장화" },
        { "수호자의 룬 투구", "수호자의 룬 흉갑", "수호자의 룬 각반", "수호자의 룬 장화" },
        { "심판의 그림자 두건", "심판의 그림자 갑옷", "심판의 그림자 각반", "심판의 그림자 장화" },
        { "원소의 서약 관", "원소의 서약 갑옷", "원소의 서약 각반", "원소의 서약 장화" },
    };
    // 무기 [종류, 등급]  (종류: 폭풍 활, 그림자 활, 정령검, 피의 대검, 공통 활, 공통 검)
    //   일반·레어는 그냥 "모험가의 활 / 장인의 활" (검도 같음), 에픽·레전드만 고유 이름
    private static readonly string[,] WeaponGradeNames =
    {
        { "모험가의 활", "장인의 활", "유적의 폭풍 활", "하늘을 가르는 폭풍궁" },
        { "모험가의 활", "장인의 활", "유적의 월식 활", "심판의 그림자궁" },
        { "모험가의 검", "장인의 검", "유적의 원소검", "정령왕의 검" },
        { "모험가의 검", "장인의 검", "유적의 핏빛 대검", "피의 서약 대검" },
        { "모험가의 활", "장인의 활", "유적의 장궁", "고대 왕의 장궁" },
        { "모험가의 검", "장인의 검", "유적의 수호검", "고대 왕의 검" },
    };

    // 공통 무기(4번)는 지금 직업에 맞춰 궁수에겐 활, 미전직·기사에겐 검으로 보임 (효과는 같음)
    private static readonly string[] WeaponNameList = { "바람결 활", "그림자 활", "정령검", "피의 대검", "모험가의 검" };
    private static readonly string[] WeaponKeyList = { "storm_bow", "shadow_bow", "spirit_sword", "blood_sword", "common_sword" };
    private static readonly string[] WeaponShortList = { "활", "활", "검", "검", "검" };

    private static bool ArcherNow => PlayerProgression.Instance != null && PlayerProgression.Instance.CurrentJob == PlayerJob.Archer;
    public static string WeaponName(int slot) => slot == (int)WeaponType.Common && ArcherNow ? "모험가의 활" : WeaponNameList[slot];
    public static string WeaponKey(int slot) => slot == (int)WeaponType.Common && ArcherNow ? "common_bow" : WeaponKeyList[slot];
    public static string WeaponShort(int slot) => slot == (int)WeaponType.Common && ArcherNow ? "활" : WeaponShortList[slot];

    public static readonly string[] SetNames = { "사냥꾼", "수확", "철벽", "피의 서약", "질풍", "수호", "심판의 그림자", "원소의 서약" };
    public static readonly string[] SetKeys = { "hunter", "harvest", "bulwark", "blood", "gale", "guardian", "shadow", "element" };
    public static readonly Color[] SetColors =
    {
        new Color(0.95f, 0.62f, 0.35f), // 사냥꾼
        new Color(0.55f, 0.85f, 0.40f), // 수확
        new Color(0.70f, 0.78f, 0.88f), // 철벽
        new Color(0.95f, 0.30f, 0.35f), // 피의 서약
        new Color(0.45f, 0.92f, 0.85f), // 질풍
        new Color(0.45f, 0.75f, 1.00f), // 수호
        new Color(0.70f, 0.45f, 1.00f), // 심판의 그림자
        new Color(1.00f, 0.80f, 0.45f), // 원소의 서약
    };

    // 세트 설명 [세트, 0~3 = 투구·상의·하의·신발, 4 = 2세트, 5 = 4세트]  (숫자는 GearEffects 기본값과 같게)
    public static readonly string[,] SetText =
    {
        { "보스 피해 +3%", "체력이 가득 찬 적 첫 타 피해 +5%", "기본 공격 사거리 +5%", "근처 적 5마리 이상이면 피해 +3%",
          "보스 피해 +3%", "체력 20% 이하 적에게 피해 +10%" },
        { "구슬 끌어오는 범위 +20%", "레벨업 5번마다 체력 1 회복", "구슬을 먹으면 1초간 이동 속도 +5%", "몬스터가 장비를 떨어뜨릴 확률 2배",
          "레벨업 5번마다 주변 적을 살짝 밀침", "구슬 끌어오는 범위 +30% 추가" },
        { "방어력 +2", "맞은 뒤 무적 시간 +0.1초", "최대 체력 +1", "체력 30% 이하일 때 방어력 +5",
          "방어력 +3", "몬스터 관통 -5" },
        { "처치 시 2% 확률로 체력 1 회복", "입고 레벨업할 때마다 최대 체력 +2", "맞으면 주변 적에게 공격력 50% 피해", "체력 30% 이하일 때 이동 속도 +15%",
          "체력 50% 이하일 때 주는 피해 +10%", "한 판에 한 번, 죽을 피해를 버티고 체력 30%" },
        { "처치 시 3초간 공격 속도 +3% (5번 쌓임)", "공격을 계속 맞히면 공격 속도 최대 +10%", "움직이는 동안 공격 속도 +5%", "5번째 공격마다 화살 1개 추가",
          "공격 속도 +5%", "처치 쌓임이 꽉 차면 매 공격마다 뚫고 가는 화살 추가" },
        { "30초마다 피해 1번 막는 보호막", "에너지 고리: 안에 든 적에게 1초마다 공격력 30% 피해", "닿은 적에게 공격력 50% 반사", "적에게 밀려나지 않음",
          "고리 범위 +20%, 보호막 주기 -5초", "보호막이 깨지면 고리가 터지며 공격력 300% 피해" },
        { "체력 50% 이하 적에게 피해 +8%", "치명타가 터지면 0.5초 동안 피해를 받지 않음", "처치하면 다음 공격 피해 +15%", "대쉬 뒤 1초 동안 이동 속도 +15%",
          "보스 피해 +5%", "적을 처치하면 그 자리에 그림자 폭발 (공격력 100%)" },
        { "속성 효과(화상·빙결) 시간 +20%", "속성을 바꾸면 2초 동안 공격 속도 +10%", "원소 질주(대쉬) 거리 +20%", "원소 질주가 지나간 길이 1초 더 남아 피해",
          "속성 피해 +10%", "5번째 기본 공격마다 지금 속성의 원소 폭발" },
    };

    public static readonly int[] WeaponSpeedByGrade = { 5, 10, 15, 20 }; // 무기 공격 속도 +%

    public static bool IsEpicSet(GearSet s) => s >= GearSet.Hunter && s <= GearSet.Bulwark;
    public static bool IsLegendSet(GearSet s) => s >= GearSet.BloodOath && s <= GearSet.Element;

    // 레전드 세트는 직업별: 내 3차 갈래 세트 또는 공용 수호 (3차 전이면 수호만)
    //   폭풍 궁수 = 질풍 · 그림자 궁수 = 심판의 그림자 · 버서커 = 피의 서약 · 마검사 = 원소의 서약
    public static GearSet LegendSetForJob()
    {
        GearSet mine = GearSet.None;
        KnightJobSystem k = KnightJobSystem.Instance;
        if (k != null && k.Tier >= 3 && k.Branch != KnightBranch.None)
            mine = k.Branch == KnightBranch.Berserker ? GearSet.BloodOath : GearSet.Element;
        else if (JobTierSystem.Instance != null && JobTierSystem.Instance.Tier >= 3)
            mine = JobTierSystem.Instance.Branch == ArcherBranch.Shadow ? GearSet.Shadow : GearSet.Gale;
        if (mine == GearSet.None) return GearSet.Guardian;
        return UnityEngine.Random.value < 0.5f ? mine : GearSet.Guardian;
    }

    public static GearSet RandomSet(ItemGrade grade)
    {
        if (grade == ItemGrade.Epic) return (GearSet)UnityEngine.Random.Range(0, 3);
        if (grade == ItemGrade.Legend) return LegendSetForJob();
        return GearSet.None;
    }

    public static string Name(ItemKey k)
    {
        int g = (int)k.grade;
        if (!k.IsArmor)
        {
            int row = k.slot == (int)WeaponType.Common ? (ArcherNow ? 4 : 5) : k.slot;
            return WeaponGradeNames[row, g];
        }
        if (k.grade == ItemGrade.Common) return CommonArmor[k.slot];
        if (k.grade == ItemGrade.Rare) return RareArmor[k.slot];
        if (k.set != GearSet.None) return SetArmor[(int)k.set, k.slot];
        return GradeNames[g] + " " + SlotNames[k.slot];
    }

    public static string ShortLabel(ItemKey k) => k.IsArmor ? SlotNames[k.slot] : WeaponShort(k.slot);
    public static Color GradeColor(ItemGrade g) => GradeColors[(int)g];
    public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

    // 그림 (있으면 사용). Assets/Resources/Items/ 안에:
    //   방어구: armor_{helmet|top|bottom|boots}_{common|rare|epic|legend}[_{세트}].png  예) armor_top_epic_bulwark.png
    //   무기:   weapon_{storm_bow|shadow_bow|spirit_sword|blood_sword|common_bow|common_sword}_{등급}.png
    public static Sprite Icon(ItemKey k)
    {
        string grade = GradeKeys[(int)k.grade];
        if (!k.IsArmor) return Resources.Load<Sprite>("Items/weapon_" + WeaponKey(k.slot) + "_" + grade);
        string basePath = "Items/armor_" + SlotKeys[k.slot] + "_" + grade;
        Sprite s = k.set != GearSet.None ? Resources.Load<Sprite>(basePath + "_" + SetKeys[(int)k.set]) : null;
        return s != null ? s : Resources.Load<Sprite>(basePath);
    }

    // 직업에 맞는 무기인지: 궁수 = 활 2개 + 공통, 미전직·기사 = 검 2개 + 공통
    public static bool CanUse(WeaponType type, PlayerJob job)
    {
        if (type == WeaponType.Common) return true;
        bool bow = type == WeaponType.StormBow || type == WeaponType.ShadowBow;
        return job == PlayerJob.Archer ? bow : !bow;
    }

    public static string JobLabel(WeaponType type)
    {
        switch (type)
        {
            case WeaponType.StormBow: return "폭풍 궁수";
            case WeaponType.ShadowBow: return "그림자 궁수";
            case WeaponType.SpiritSword: return "마검사";
            case WeaponType.BloodSword: return "버서커";
            default: return "모든 직업 (궁수는 활, 기사는 검)";
        }
    }
}
