using UnityEngine;

public class RangedHumanDamageEvent : MonoBehaviour
{
    private RangedHumanEnemy enemy;

    private void Awake()
    {
        enemy = GetComponentInParent<RangedHumanEnemy>();
    }

    // Animation event. The enemy script is removed when it dies, so check it's still there.
    public void ShootEvent()
    {
        if (enemy != null)
            enemy.ShootProjectile();
    }
}
