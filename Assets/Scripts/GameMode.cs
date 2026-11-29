// 对局模式：单人（本地 AI）/ 多人（局域网联机）
public enum GameMode
{
    Single,
    Multi
}

// 跨脚本共享当前对局模式，开局与结算时读取
public static class ModeContext
{
    public static GameMode Current = GameMode.Multi;
}
