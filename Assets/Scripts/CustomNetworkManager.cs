using Mirror;
using Mirror.Discovery;
using System.Collections;
using System.Reflection;
using UnityEngine;

public class CustomNetworkManager : NetworkManager
{
    public new static CustomNetworkManager singleton;

    public static bool quitting = false;

    // 是否已经成功加入对局，断线时据此区分连接失败与对手退出
    public static bool matchJoined = false;

    [Header("场景预制体")]
    public GameObject basePrefab;

    [Header("局域网发现")]
    public NetworkDiscovery discovery;

    [Header("匹配等待")]
    [Tooltip("超时未发现主机后，本机作为主机开房的最短等待（秒）")]
    public float hostMinWait = 3f;

    [Tooltip("超时未发现主机后，本机作为主机开房的最长等待（秒）")]
    public float hostMaxWait = 5f;

    // 主客机必须使用同一握手值，否则互相不认；编辑器默认随机值两端不一致
    private const long SecretHandshake = 4815162342L;

    private int mapSeed = 0;
    private Coroutine matchmakingRoutine;
    private bool battlefieldPrepared = false;

    public override void Awake()
    {
        base.Awake();
        singleton = this;

        if (discovery != null)
        {
            discovery.OnServerFound.RemoveListener(OnFoundServer);
            discovery.OnServerFound.AddListener(OnFoundServer);
        }
    }

    // 单人模式：本地起 Host，不广播、不做局域网发现
    public void StartSoloHost()
    {
        if (NetworkClient.isConnected || NetworkServer.active) return;

        ModeContext.Current = GameMode.Single;
        StartHost();
    }

    // 多人模式：进入自动发现匹配
    public void StartMatchmaking()
    {
        if (NetworkClient.isConnected || NetworkServer.active) return;
        if (discovery == null) return;

        ModeContext.Current = GameMode.Multi;

        discovery.secretHandshake = SecretHandshake;

        // 缩短主动发现请求周期，让已建房主机更快被搜到
        SetDiscoveryInterval(1f);

        discovery.OnServerFound.RemoveListener(OnFoundServer);
        discovery.OnServerFound.AddListener(OnFoundServer);

        discovery.StartDiscovery();

        if (matchmakingRoutine != null) StopCoroutine(matchmakingRoutine);
        matchmakingRoutine = StartCoroutine(MatchmakingRoutine());
    }

    // 取消匹配：停止发现并回到主菜单
    public void CancelMatchmaking()
    {
        if (matchmakingRoutine != null)
        {
            StopCoroutine(matchmakingRoutine);
            matchmakingRoutine = null;
        }

        if (discovery != null) discovery.StopDiscovery();

        // 匹配阶段只作为客机在监听，尚未建服；若已起客机则断开
        if (NetworkClient.active && !NetworkServer.active) StopClient();
    }

    // 超时未发现主机，则本机作为主机开房并广播
    IEnumerator MatchmakingRoutine()
    {
        // 随机抖动错开两端同时建房；等待期间持续检查是否已加入 / 已建服
        float wait = Random.Range(hostMinWait, hostMaxWait);
        float deadline = Time.time + wait;

        while (Time.time < deadline)
        {
            if (NetworkClient.isConnected || NetworkServer.active) yield break;
            yield return new WaitForSeconds(0.3f);
        }

        if (NetworkClient.isConnected || NetworkServer.active) yield break;

        try
        {
            StartHost();

            if (discovery != null) discovery.AdvertiseServer();
        }
        catch (System.Exception e)
        {
            // 端口被占用（如同机双开重复建房）：不崩协程，回主菜单提示重试
            Debug.LogError($"[匹配] 建房失败，端口可能被占用: {e.Message}");

            if (NetworkClient.active && !NetworkServer.active) StopClient();

            if (MenuManager.singleton != null)
            {
                MenuManager.singleton.ShowConnectFailed();
            }
        }
    }

    // 发现局域网内已有主机，自动加入
    void OnFoundServer(ServerResponse response)
    {
        if (NetworkClient.isConnected || NetworkServer.active) return;

        if (matchmakingRoutine != null)
        {
            StopCoroutine(matchmakingRoutine);
            matchmakingRoutine = null;
        }

        if (discovery != null) discovery.StopDiscovery();

        StartClient(response.uri);
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        // 纯客机加入后停止发现；主机（Host）仍需广播应答后来者
        if (!NetworkServer.active && discovery != null)
        {
            discovery.StopDiscovery();
        }
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        quitting = false;
        matchJoined = false;
        battlefieldPrepared = false;

        // 每局只生成一次，保证两台机器同一张地图
        mapSeed = Random.Range(1000, int.MaxValue);
        if (mapSeed <= 0) mapSeed = 12345;

        // 战场延迟到 PrepareBattlefield() 开局准备时再生成，等待期间不显示地图
    }

    // 开局准备：生成钢墙、砖墙、基地与边界（服务端执行，防重复）
    [Server]
    public void PrepareBattlefield()
    {
        if (battlefieldPrepared) return;
        battlefieldPrepared = true;

        if (SteelWallSpawner.singleton != null)
        {
            SteelWallSpawner.singleton.SpawnRandomWalls(mapSeed);
        }

        if (BrickSpawner.singleton != null)
        {
            BrickSpawner.singleton.ServerSpawnBricks();
        }

        SpawnBases();

        if (SteelWallSpawner.singleton != null)
        {
            SteelWallSpawner.singleton.SpawnBorder();
        }
    }

    public override void OnClientConnect()
    {
        base.OnClientConnect();

        quitting = false;
        matchJoined = false;

        if (SteelWallSpawner.singleton != null)
        {
            SteelWallSpawner.singleton.SpawnBorder();
        }

        if (MenuManager.singleton != null)
        {
            MenuManager.singleton.HideMenu();
        }
    }

    public override void OnClientDisconnect()
    {
        base.OnClientDisconnect();

        if (quitting) return;

        // 未成功加入对局：连接失败 / 被拒绝，提示并回主菜单
        if (!matchJoined)
        {
            matchJoined = false;
            if (MenuManager.singleton != null)
            {
                MenuManager.singleton.ShowConnectFailed();
            }
            return;
        }

        // 对局中断线：以双方 SyncVar 结果为准做结算展示
        matchJoined = false;
        if (GameManager.singleton == null || GameManager.singleton.isGameOver) return;

        GameManager.singleton.ShowGameOverUI("对手已退出", TankController.ResultOpponentLeft);
    }

    void SpawnBases()
    {
        if (basePrefab == null) return;

        GameObject leftBase = Instantiate(basePrefab, new Vector3(-MapConfig.BaseX, 0f, 0f), Quaternion.identity);
        Base left = leftBase.GetComponent<Base>();
        if (left != null) left.ownerSlot = 0;
        NetworkServer.Spawn(leftBase);

        GameObject rightBase = Instantiate(basePrefab, new Vector3(MapConfig.BaseX, 0f, 0f), Quaternion.identity);
        Base right = rightBase.GetComponent<Base>();
        if (right != null) right.ownerSlot = 1;
        NetworkServer.Spawn(rightBase);
    }

    // 单人模式生成 AI 机器人：占 slot 1，不绑定网络连接
    void SpawnBot()
    {
        if (playerPrefab == null) return;

        GameObject bot = Instantiate(playerPrefab, new Vector3(MapConfig.SpawnX, 0f, 0f), Quaternion.identity);

        TankController botTank = bot.GetComponent<TankController>();
        if (botTank != null)
        {
            botTank.playerSlot = 1;
            botTank.mapSeed = mapSeed;
            botTank.IsBot = true;
        }

        // AI 由服务端驱动，改为服务端到客户端同步。
        // ClientToServer（客户端到服务端）方向依赖网络连接，AI 无连接会在同步分支空引用。
        NetworkTransformReliable netTransform = bot.GetComponent<NetworkTransformReliable>();
        if (netTransform != null)
        {
            netTransform.syncDirection = SyncDirection.ServerToClient;
        }

        NetworkServer.Spawn(bot);

        if (botTank != null)
        {
            bot.AddComponent<BotController>();
        }
    }

    int FindFreeSlot()
    {
        for (int slot = 0; slot <= 1; slot++)
        {
            bool used = false;

            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
            {
                if (conn == null || conn.identity == null) continue;

                TankController tank = conn.identity.GetComponent<TankController>();
                if (tank != null && tank.playerSlot == slot)
                {
                    used = true;
                    break;
                }
            }

            if (!used) return slot;
        }

        return 1;
    }

    int CountPlayers()
    {
        int count = 0;
        foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
        {
            if (conn != null && conn.identity != null) count++;
        }
        return count;
    }

    public override void OnServerAddPlayer(NetworkConnectionToClient conn)
    {
        // 人数上限按模式区分：单人只允许本机，多人最多两人
        int maxPlayers = ModeContext.Current == GameMode.Single ? 1 : 2;
        if (CountPlayers() >= maxPlayers)
        {
            conn.Disconnect();
            return;
        }

        if (playerPrefab == null) return;

        int slot = FindFreeSlot();

        Vector3 spawnPos = slot == 0
            ? new Vector3(-MapConfig.SpawnX, 0f, 0f)
            : new Vector3(MapConfig.SpawnX, 0f, 0f);

        GameObject player = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

        TankController tank = player.GetComponent<TankController>();
        if (tank != null)
        {
            tank.playerSlot = slot;
            tank.mapSeed = mapSeed;
        }

        NetworkServer.AddPlayerForConnection(conn, player);

        if (ModeContext.Current == GameMode.Single)
        {
            // 单人：生成 AI，准备战场并开倒数
            SpawnBot();
            PrepareBattlefield();

            if (GameManager.singleton != null)
            {
                GameManager.singleton.ServerMarkMatchStarted();
            }
        }
        else if (ModeContext.Current == GameMode.Multi && CountPlayers() >= 2)
        {
            // 多人：两人齐了准备战场并开倒数
            PrepareBattlefield();

            if (GameManager.singleton != null)
            {
                GameManager.singleton.ServerMarkMatchStarted();
            }
        }
    }

    public override void OnServerDisconnect(NetworkConnectionToClient conn)
    {
        base.OnServerDisconnect(conn);

        // 被拒绝的玩家没有生成玩家对象，直接返回
        if (conn == null || conn.identity == null) return;

        if (GameManager.singleton != null)
        {
            GameManager.singleton.ServerNotifyOpponentLeft(conn);
        }
    }

    // 反射读取并设置 Mirror 发现组件的主动请求周期；字段名随版本可能变化，取不到则保持默认
    void SetDiscoveryInterval(float seconds)
    {
        if (discovery == null) return;

        FieldInfo field = discovery.GetType().GetField(
            "ActiveDiscoveryInterval",
            BindingFlags.NonPublic | BindingFlags.Instance);

        if (field != null) field.SetValue(discovery, seconds);
    }
}
