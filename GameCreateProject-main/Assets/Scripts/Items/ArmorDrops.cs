using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 장비(방어구·무기)가 나오는 곳: 상자(확정), 보스(확정), 몬스터(낮은 확률). (팀 ChestManager는 고치지 않고, 상자가 열렸는지만 읽어 옴)
[DisallowMultipleComponent]
public class ArmorDrops : MonoBehaviour
{
    [Header("상자")]
    [Tooltip("상자를 열었을 때 장비가 같이 나올 확률 (1 = 확정)")]
    [SerializeField, Range(0f, 1f)] private float chestChance = 1f;

    [Header("몬스터")]
    [Tooltip("몬스터를 잡을 때 장비가 나올 확률 (0.004 = 0.4%, 250마리에 1개꼴)")]
    [SerializeField, Range(0f, 0.1f)] private float mobChance = 0.004f;
    [Tooltip("몬스터 장비 등급 비율 (일반, 레어, 에픽, 레전드)")]
    [SerializeField, Min(0f)] private float mobCommon = 85f, mobRare = 14f, mobEpic = 1f, mobLegend = 0f;
    [Tooltip("나온 장비가 무기일 확률 (나머지는 방어구)")]
    [SerializeField, Range(0f, 1f)] private float weaponShare = 0.3f;
    [Tooltip("상자 방어구 등급 비율 (일반, 레어, 에픽, 레전드)")]
    [SerializeField, Min(0f)] private float commonWeight = 75f, rareWeight = 20f, epicWeight = 4.5f, legendWeight = 0.5f;

    [Header("보스 (5분, 10분, 15분 순서)")]
    [SerializeField] private ItemGrade[] bossGrades = { ItemGrade.Rare, ItemGrade.Epic, ItemGrade.Legend };
    [Tooltip("보스 한 마리가 주는 방어구 개수")]
    [SerializeField, Min(0)] private int bossCount = 1;
    [Tooltip("보스 한 마리가 주는 무기 개수 (방어구와 같은 등급)")]
    [SerializeField, Min(0)] private int bossWeaponCount = 1;

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private ChestManager chests;
    private FieldInfo activeField, openedField, positionField;
    private readonly HashSet<object> seenOpened = new HashSet<object>();
    private float nextPoll;

    private GameSession killSource;

    private void OnEnable() { BossController.AnyDied += OnBossDied; }
    private void OnDisable()
    {
        BossController.AnyDied -= OnBossDied;
        if (killSource != null) killSource.KillRegistered -= OnKill;
        killSource = null;
    }

    // 몬스터 처치: 낮은 확률로 장비 (수확 신발이면 확률 2배)
    private void OnKill()
    {
        if (this == null) return;
        MobDeathFx.OnKill(); // 몹이 죽는 그림 (없으면 연기 뭉게)
        float chance = mobChance * GearEffects.MobDropMultiplier;
        if (UnityEngine.Random.value >= chance) return;
        ItemGrade grade = RollGrade(mobCommon, mobRare, mobEpic, mobLegend);
        Drop(KillPosition(), grade, false);
    }

    // 방금 죽은 몹 자리 (죽는 순간엔 아직 지워지기 전이라 IsDead로 찾음). 못 찾으면 플레이어 근처
    private static Vector2 KillPosition()
    {
        foreach (EnemyHealth e in SkillUtil.EnemiesNow(SkillUtil.EnemyContainer(null)))
            if (e != null && e.IsDead) return e.transform.position;
        PlayerHealth p = BossUtil.Player();
        return p != null ? (Vector2)p.transform.position + UnityEngine.Random.insideUnitCircle * 1.5f : Vector2.zero;
    }

    // 장비를 바닥에 떨어뜨림 (경험치 구슬처럼 주워 먹음)
    public void Drop(Vector2 pos, ItemGrade grade, bool autoFly)
    {
        ItemKey key = UnityEngine.Random.value < weaponShare ? PlayerEquipment.RollWeapon(grade) : PlayerEquipment.RollArmor(grade);
        ItemPickup.Drop(pos, key, autoFly);
    }

    private void Update()
    {
        if (killSource == null && GameSession.Instance != null)
        {
            killSource = GameSession.Instance;
            killSource.KillRegistered += OnKill;
        }
        if (Time.time < nextPoll) return;
        nextPoll = Time.time + 0.15f;
        PollChests();
    }

    private void PollChests()
    {
        if (chests == null)
        {
            chests = FindAnyObjectByType<ChestManager>();
            if (chests == null) return;
            activeField = typeof(ChestManager).GetField("active", Any);
        }
        if (activeField == null) return;
        IEnumerable list = activeField.GetValue(chests) as IEnumerable;
        if (list == null) return;

        var opened = new List<Vector2>();
        foreach (object record in list)
        {
            if (record == null || seenOpened.Contains(record)) continue;
            if (openedField == null) openedField = record.GetType().GetField("opened", Any);
            if (openedField == null) return;
            if (!(bool)openedField.GetValue(record)) continue;
            seenOpened.Add(record);
            if (positionField == null) positionField = record.GetType().GetField("position", Any);
            object v = positionField != null ? positionField.GetValue(record) : null;
            PlayerHealth p = BossUtil.Player();
            opened.Add(v is Vector2 vp ? vp : (p != null ? (Vector2)p.transform.position : Vector2.zero));
        }
        foreach (Vector2 at in opened)
        {
            if (UnityEngine.Random.value > chestChance) continue;
            ItemGrade grade = RollGrade(commonWeight, rareWeight, epicWeight, legendWeight);
            Drop(at, grade, false);
        }
    }

    private void OnBossDied(BossController boss)
    {
        if (boss == null || bossGrades == null || bossGrades.Length == 0) return;
        ItemGrade grade = bossGrades[Mathf.Clamp(boss.TierIndex, 0, bossGrades.Length - 1)];
        Vector2 at = boss.transform.position;
        // 보스 자리에 와르르 떨어지고, 잠깐 뒤 알아서 날아옴
        for (int i = 0; i < bossCount; i++) ItemPickup.Drop(at, PlayerEquipment.RollArmor(grade), true);
        for (int i = 0; i < bossWeaponCount; i++) ItemPickup.Drop(at, PlayerEquipment.RollWeapon(grade), true);
    }

    public static ItemGrade RollGrade(float common, float rare, float epic, float legend)
    {
        float total = Mathf.Max(0f, common) + Mathf.Max(0f, rare) + Mathf.Max(0f, epic) + Mathf.Max(0f, legend);
        if (total <= 0f) return ItemGrade.Common;
        float pick = UnityEngine.Random.value * total;
        if ((pick -= Mathf.Max(0f, common)) < 0f) return ItemGrade.Common;
        if ((pick -= Mathf.Max(0f, rare)) < 0f) return ItemGrade.Rare;
        if ((pick -= Mathf.Max(0f, epic)) < 0f) return ItemGrade.Epic;
        return ItemGrade.Legend;
    }
}
