using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

public enum HitKind { Wall, Steel, Tank, Base }

public class FxManager : MonoBehaviour
{
    public static FxManager singleton;

    [Tooltip("池内最多保留的闲置特效物体数量，超出后直接销毁")]
    public int maxPooled = 20;

    private readonly Queue<GameObject> pool = new Queue<GameObject>();
    private Sprite cachedSprite;

    public static void EnsureExists()
    {
        if (singleton == null)
        {
            GameObject go = new GameObject("FxManager");
            go.AddComponent<FxManager>();
        }
    }

    void Awake()
    {
        if (singleton != null && singleton != this)
        {
            Destroy(gameObject);
            return;
        }
        singleton = this;
    }

    public void SpawnHit(Vector3 pos, HitKind kind)
    {
        Color color;
        bool big;

        switch (kind)
        {
            case HitKind.Wall: color = new Color(0.85f, 0.55f, 0.25f); big = false; break;
            case HitKind.Steel: color = new Color(0.60f, 0.70f, 0.85f); big = false; break;
            case HitKind.Tank: color = new Color(1f, 0.45f, 0.20f); big = true; break;
            default: color = Color.red; big = true; break;
        }

        StartCoroutine(HitRoutine(pos, color, big));
    }

    IEnumerator HitRoutine(Vector3 pos, Color color, bool big)
    {
        Sprite sprite = ResolveSprite();
        if (sprite == null) yield break;

        GameObject fx = GetFromPool();
        fx.transform.position = pos;
        fx.SetActive(true);

        SpriteRenderer sr = fx.GetComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = 20;

        float startScale = big ? 0.5f : 0.35f;
        float endScale = big ? 1.4f : 0.8f;
        float duration = big ? 0.40f : 0.25f;

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);

            fx.transform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, k);
            sr.color = new Color(color.r, color.g, color.b, 1f - k);

            yield return null;
        }

        ReturnToPool(fx);
    }

    GameObject GetFromPool()
    {
        while (pool.Count > 0)
        {
            GameObject item = pool.Dequeue();
            if (item != null) return item;
        }

        GameObject fx = new GameObject("HitFx");
        fx.layer = 0;
        fx.AddComponent<SpriteRenderer>();
        return fx;
    }

    void ReturnToPool(GameObject fx)
    {
        if (fx == null) return;

        SpriteRenderer sr = fx.GetComponent<SpriteRenderer>();
        if (sr != null) sr.color = Color.white;

        fx.transform.localScale = Vector3.one;
        fx.SetActive(false);

        if (pool.Count < maxPooled)
        {
            pool.Enqueue(fx);
        }
        else
        {
            Destroy(fx);
        }
    }

    Sprite ResolveSprite()
    {
        if (cachedSprite != null) return cachedSprite;

        SpriteRenderer sr;

        if (SteelWallSpawner.singleton != null && SteelWallSpawner.singleton.steelWallPrefab != null)
        {
            sr = SteelWallSpawner.singleton.steelWallPrefab.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null) { cachedSprite = sr.sprite; return cachedSprite; }
        }

        if (NetworkManager.singleton != null && NetworkManager.singleton.playerPrefab != null)
        {
            sr = NetworkManager.singleton.playerPrefab.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null) { cachedSprite = sr.sprite; return cachedSprite; }
        }

        TankController[] tanks = FindObjectsOfType<TankController>();
        foreach (TankController t in tanks)
        {
            sr = t.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null) { cachedSprite = sr.sprite; return cachedSprite; }
        }

        Bullet[] bullets = FindObjectsOfType<Bullet>();
        foreach (Bullet b in bullets)
        {
            sr = b.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null) { cachedSprite = sr.sprite; return cachedSprite; }
        }

        return null;
    }
}
