using System.Collections;
using UnityEngine;

// 1차 궁수 X: 부채꼴 연사. 화살을 한 발씩 다다닥 쓸면서 쏩니다. (2차 Z의 약한 버전)
[DisallowMultipleComponent]
public class FirstFanShotSkill : ArcherSkillBase, IFirstJobSkill
{
    private const float HitRadius = 0.28f;

    [Header("부채꼴 연사")]
    [SerializeField, Range(1, 30)] private int arrowCount = 7;
    [Tooltip("부채꼴 전체 각도")]
    [SerializeField, Range(0f, 120f)] private float sweepAngle = 40f;
    [Tooltip("화살 사이 간격(초). 작을수록 빠르게 다다닥")]
    [SerializeField, Min(0.01f)] private float interval = 0.045f;
    [SerializeField, Min(1)] private int damage = 4;
    [SerializeField, Min(1f)] private float speed = 18f;
    [SerializeField, Min(1f)] private float range = 10f;
    [Tooltip("켜면 적을 뚫고 지나감")]
    [SerializeField] private bool pierce = false;
    [SerializeField, Min(0.5f)] private float arrowScale = 1.2f;

    private bool firing;

    private void Reset()
    {
        key = KeyCode.X;
        cooldown = 6f;
    }

    protected override bool Cast()
    {
        if (firing || OwnerDead) return false;
        Vector2 aim = SkillTargeting.Volley(Enemies, Origin, aimRange, range, HitRadius, arrowCount, sweepAngle, LastMoveDirection).Aim;
        if (aim.sqrMagnitude < 0.0001f) aim = AimDirection();
        firing = true;
        StartCoroutine(Sweep(aim));
        return true;
    }

    private IEnumerator Sweep(Vector2 aim)
    {
        PlayerAttackVisual visual = GetComponentInParent<PlayerAttackVisual>();
        for (int i = 0; i < arrowCount; i++)
        {
            while (Time.timeScale <= 0f && !OwnerDead) yield return null;
            if (OwnerDead) break;
            float t = arrowCount == 1 ? 0.5f : i / (arrowCount - 1f);
            Vector2 dir = SkillUtil.Rotate(aim, Mathf.Lerp(-sweepAngle * 0.5f, sweepAngle * 0.5f, t));
            SkillProjectile.Spawn(arrowSprite, arrowColor, Origin, dir, speed, range,
                SkillModifiers.Damage(damage), HitRadius, pierce, false, Enemies, arrowScale);
            if (visual != null) visual.PlayAttack(dir);
            yield return new WaitForSeconds(Mathf.Max(0.01f, interval));
        }
        firing = false;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        firing = false;
    }
}
