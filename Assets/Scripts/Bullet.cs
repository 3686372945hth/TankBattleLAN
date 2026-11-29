using Mirror;
using UnityEngine;

public class Bullet : NetworkBehaviour
{
    public int damage = 1;

    // 发射方槽位，服务端记录归属；AI 无连接也能据此判胜负
    public int ownerSlot = -1;

    private const float LifeTime = 2f;

    private bool resolved;
    private float lifeTimer;

    void Update()
    {
        if (!isServer) return;

        lifeTimer += Time.deltaTime;
        if (lifeTimer >= LifeTime)
        {
            NetworkServer.Destroy(gameObject);
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!isServer)
        {
            if (IsHittable(other) && !IsOwnTankOnClient(other))
            {
                gameObject.SetActive(false);
            }
            return;
        }

        if (resolved) return;

        if (other.CompareTag("Wall"))
        {
            resolved = true;
            LocalHitFx(transform.position, HitKind.Wall);
            RpcHitFx(transform.position, (int)HitKind.Wall);
            NetworkServer.Destroy(other.gameObject);
            NetworkServer.Destroy(gameObject);
        }
        else if (other.CompareTag("Steel"))
        {
            resolved = true;
            LocalHitFx(transform.position, HitKind.Steel);
            RpcHitFx(transform.position, (int)HitKind.Steel);
            NetworkServer.Destroy(gameObject);
        }
        else if (other.CompareTag("Tank"))
        {
            if (IsOwnTankOnServer(other)) return;

            resolved = true;

            TankHealth health = other.GetComponent<TankHealth>();
            if (health != null)
            {
                health.TakeDamage(damage, ownerSlot);
            }

            LocalHitFx(transform.position, HitKind.Tank);
            RpcHitFx(transform.position, (int)HitKind.Tank);
            NetworkServer.Destroy(gameObject);
        }
        else if (other.CompareTag("Base"))
        {
            resolved = true;

            Base baseObj = other.GetComponent<Base>();
            if (baseObj != null)
            {
                baseObj.MarkDestroyed();

                if (GameManager.singleton != null)
                {
                    // 打对方基地：攻击方胜；打自己基地：对方胜（自己判负）
                    int winnerSlot = baseObj.ownerSlot != ownerSlot ? ownerSlot : 1 - ownerSlot;
                    GameManager.singleton.ServerEndGame(winnerSlot);
                }
            }

            LocalHitFx(transform.position, HitKind.Base);
            RpcHitFx(transform.position, (int)HitKind.Base);
            NetworkServer.Destroy(gameObject);
        }
    }

    void LocalHitFx(Vector3 pos, HitKind kind)
    {
        if (FxManager.singleton != null) FxManager.singleton.SpawnHit(pos, kind);
        if (SfxManager.singleton != null) SfxManager.singleton.PlayHit(kind, pos);
    }

    [ClientRpc]
    void RpcHitFx(Vector3 pos, int kind)
    {
        if (isServer) return;
        LocalHitFx(pos, (HitKind)kind);
    }

    bool IsHittable(Collider2D other)
    {
        return other.CompareTag("Wall")
            || other.CompareTag("Steel")
            || other.CompareTag("Tank")
            || other.CompareTag("Base");
    }

    bool IsOwnTankOnServer(Collider2D other)
    {
        TankController otherTank = other.GetComponent<TankController>();
        return otherTank != null && otherTank.playerSlot == ownerSlot;
    }

    bool IsOwnTankOnClient(Collider2D other)
    {
        NetworkIdentity id = other.GetComponent<NetworkIdentity>();
        return id != null && NetworkClient.localPlayer != null && id == NetworkClient.localPlayer;
    }
}
