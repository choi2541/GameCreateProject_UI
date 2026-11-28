using UnityEngine;

// 1차 궁수 C: 단검 투척. 단검이 빙글빙글 날아갔다가 부메랑처럼 돌아옵니다. 갈 때와 올 때 모두 맞음.
[DisallowMultipleComponent]
public class BoomerangDaggerSkill : ArcherSkillBase, IFirstJobSkill
{
    [Header("단검 투척")]
    [SerializeField, Min(1)] private int damage = 8;
    [Tooltip("돌아올 때 피해 (0이면 돌아올 때는 안 맞음)")]
    [SerializeField, Min(0)] private int returnDamage = 8;
    [Tooltip("날아가는 거리")]
    [SerializeField, Min(1f)] private float range = 6.5f;
    [SerializeField, Min(1f)] private float speed = 15f;
    [SerializeField, Min(0.1f)] private float hitRadius = 0.55f;
    [Tooltip("단검 그림 길이 (월드 단위)")]
    [SerializeField, Min(0.1f)] private float daggerLength = 0.9f;
    [Tooltip("1초에 도는 각도")]
    [SerializeField] private float spin = 1080f;

    private void Reset()
    {
        key = KeyCode.C;
        cooldown = 7f;
    }

    protected override bool Cast()
    {
        if (OwnerDead) return false;
        Vector2 aim = AimDirection();
        if (aim.sqrMagnitude < 0.0001f) aim = Vector2.right;
        BoomerangDagger.Spawn(transform, Origin, aim, SkillModifiers.Damage(damage),
            returnDamage > 0 ? SkillModifiers.Damage(returnDamage) : 0,
            range, speed, hitRadius, daggerLength, spin, Enemies, arrowSprite, arrowColor);
        GetComponentInParent<PlayerAttackVisual>()?.PlayAttack(aim);
        return true;
    }
}
