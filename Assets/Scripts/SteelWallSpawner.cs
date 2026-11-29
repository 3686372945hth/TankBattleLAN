using System.Collections.Generic;
using UnityEngine;

public class SteelWallSpawner : MonoBehaviour
{
    public static SteelWallSpawner singleton;

    [Header("钢墙预制体")]
    public GameObject steelWallPrefab;

    [Header("边界墙尺寸")]
    public float wallUnitSize = 1f;

    [Header("内部随机墙")]
    [Tooltip("随机墙数量")]
    public int randomWallCount = 40;

    [Tooltip("随机墙之间最小间距，避免重叠堵死")]
    public float randomWallSpacing = 2.2f;

    [Tooltip("出生点 / 基地的最小避让距离")]
    public float keyPointClearance = 3f;

    [Tooltip("离地图边界的最小距离")]
    public float edgeMargin = 1.5f;

    private bool borderSpawned = false;
    private bool randomSpawned = false;
    private int randomSeed = -1;

    private readonly List<GameObject> borderObjects = new List<GameObject>();
    private readonly List<GameObject> randomObjects = new List<GameObject>();
    private readonly List<Vector2> randomPositions = new List<Vector2>();

    void Awake()
    {
        if (singleton != null && singleton != this)
        {
            Destroy(gameObject);
            return;
        }
        singleton = this;
    }

    // 生成钢墙边界，主机和客户端各自生成，位置完全一致
    public void SpawnBorder()
    {
        if (borderSpawned) return;
        if (steelWallPrefab == null) return;
        borderSpawned = true;

        foreach (GameObject old in borderObjects)
        {
            if (old != null) Destroy(old);
        }
        borderObjects.Clear();

        float halfWidth = MapConfig.HalfWidth;
        float halfHeight = MapConfig.HalfHeight;

        for (float x = -halfWidth; x <= halfWidth; x += wallUnitSize)
        {
            borderObjects.Add(Instantiate(steelWallPrefab, new Vector3(x, halfHeight, 0), Quaternion.identity, transform));
        }

        for (float x = -halfWidth; x <= halfWidth; x += wallUnitSize)
        {
            borderObjects.Add(Instantiate(steelWallPrefab, new Vector3(x, -halfHeight, 0), Quaternion.identity, transform));
        }

        for (float y = -halfHeight + wallUnitSize; y <= halfHeight - wallUnitSize; y += wallUnitSize)
        {
            borderObjects.Add(Instantiate(steelWallPrefab, new Vector3(-halfWidth, y, 0), Quaternion.identity, transform));
        }

        for (float y = -halfHeight + wallUnitSize; y <= halfHeight - wallUnitSize; y += wallUnitSize)
        {
            borderObjects.Add(Instantiate(steelWallPrefab, new Vector3(halfWidth, y, 0), Quaternion.identity, transform));
        }
    }

    // 内部随机墙：按同一个 seed 生成同一套位置，客户端收到种子后复现
    public void SpawnRandomWalls(int seed)
    {
        if (seed == randomSeed && randomSpawned) return;
        if (steelWallPrefab == null) return;

        ClearRandomWalls();
        randomSeed = seed;
        randomSpawned = true;

        randomPositions.AddRange(BuildRandomPositions(seed));

        foreach (Vector2 p in randomPositions)
        {
            GameObject wall = Instantiate(steelWallPrefab, new Vector3(p.x, p.y, 0f), Quaternion.identity, transform);
            randomObjects.Add(wall);
        }
    }

    // 砖墙摆放时避让随机墙
    public bool IsNearRandomWall(Vector2 p, float radius)
    {
        foreach (Vector2 w in randomPositions)
        {
            if (Vector2.Distance(p, w) < radius) return true;
        }
        return false;
    }

    void ClearRandomWalls()
    {
        foreach (GameObject w in randomObjects)
        {
            if (w != null) Destroy(w);
        }
        randomObjects.Clear();
        randomPositions.Clear();
    }

    // 确定性随机，主机和客户端用同一套算法保证布局一致
    List<Vector2> BuildRandomPositions(int seed)
    {
        List<Vector2> result = new List<Vector2>();
        LcgRandom rng = new LcgRandom(seed);

        float minX = -MapConfig.HalfWidth + edgeMargin;
        float maxX = MapConfig.HalfWidth - edgeMargin;
        float minY = -MapConfig.HalfHeight + edgeMargin;
        float maxY = MapConfig.HalfHeight - edgeMargin;

        for (int i = 0; i < randomWallCount; i++)
        {
            for (int attempt = 0; attempt < 120; attempt++)
            {
                Vector2 candidate = new Vector2(rng.Range(minX, maxX), rng.Range(minY, maxY));

                if (Vector2.Distance(candidate, MapConfig.SpawnP1) < keyPointClearance) continue;
                if (Vector2.Distance(candidate, MapConfig.SpawnP2) < keyPointClearance) continue;
                if (Vector2.Distance(candidate, MapConfig.BaseLeft) < keyPointClearance) continue;
                if (Vector2.Distance(candidate, MapConfig.BaseRight) < keyPointClearance) continue;

                bool tooClose = false;
                foreach (Vector2 p in result)
                {
                    if (Vector2.Distance(candidate, p) < randomWallSpacing)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                result.Add(candidate);
                break;
            }
        }

        return result;
    }
}

// 跨平台确定性随机，避免 UnityEngine.Random 在 PC / Android 上结果不一致
public class LcgRandom
{
    private uint state;

    public LcgRandom(int seed)
    {
        state = seed <= 0 ? 1u : (uint)seed;
    }

    public float NextFloat()
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (state >> 8) / 16777216f;
    }

    public float Range(float min, float max)
    {
        return min + NextFloat() * (max - min);
    }
}
