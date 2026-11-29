using Mirror;
using UnityEngine;

public class TankHealth : NetworkBehaviour
{
    [SyncVar] public int maxHealth = 3;
    [SyncVar] public int currentHealth = 3;

    [SyncVar(hook = nameof(OnDeadChanged))]
    public bool isDead;

    // 只初始化一次，避免客户端血量被服务端权值覆盖
    private bool healthInitialized;

    public override void OnStartServer()
    {
        base.OnStartServer();

        if (healthInitialized) return;
        healthInitialized = true;

        if (maxHealth < 1) maxHealth = 3;
        currentHealth = maxHealth;
    }

    [Server]
    public void TakeDamage(int damage, int attackerSlot)
    {
        // 已阵亡或对局已结束不再扣血
        if (isDead) return;
        if (GameManager.singleton != null && GameManager.singleton.isGameOver) return;

        currentHealth -= damage;
        if (currentHealth <= 0)
        {
            currentHealth = 0;
            isDead = true;

            if (GameManager.singleton != null)
            {
                GameManager.singleton.ServerEndGame(attackerSlot);
            }
        }
    }

    void OnDeadChanged(bool oldValue, bool newValue)
    {
        if (!newValue) return;

        TankController tc = GetComponent<TankController>();
        if (tc != null) tc.SetDeadVisual();

        // 阵亡后关闭所有碰撞体，避免尸体继续阻挡子弹与路径
        Collider2D[] cols = GetComponentsInChildren<Collider2D>();
        foreach (Collider2D col in cols)
        {
            col.enabled = false;
        }

        if (FxManager.singleton != null) FxManager.singleton.SpawnHit(transform.position, HitKind.Tank);
        if (SfxManager.singleton != null) SfxManager.singleton.PlayExplosion();
    }
}
