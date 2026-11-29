using UnityEngine;
using TMPro;

public class MenuManager : MonoBehaviour
{
    public static MenuManager singleton;

    public enum MenuState { Main, Match, InGame }

    [Header("面板")]
    public GameObject mainMenuPanel;
    public GameObject matchPanel;

    [Header("文本")]
    public TMP_Text tipText;
    public TMP_Text matchText;

    private bool networkStarting;

    void Awake()
    {
        if (singleton != null && singleton != this)
        {
            Destroy(gameObject);
            return;
        }
        singleton = this;
    }

    void Start()
    {
        if (TouchInputManager.singleton != null)
        {
            TouchInputManager.singleton.gameObject.SetActive(false);
        }
        ShowMainMenu();
    }

    // 单人模式入口：本地起 Host，服务端 AI 陪练
    public void OnClickSolo()
    {
        if (networkStarting) return;

        ModeContext.Current = GameMode.Single;

        if (CustomNetworkManager.singleton != null)
        {
            networkStarting = true;
            CustomNetworkManager.singleton.StartSoloHost();
        }
    }

    // 多人模式入口：进入自动发现匹配
    public void OnClickMulti()
    {
        if (networkStarting) return;

        ModeContext.Current = GameMode.Multi;
        ShowMatchWaiting("匹配中，等待对手加入…");

        if (CustomNetworkManager.singleton != null)
        {
            networkStarting = true;
            CustomNetworkManager.singleton.StartMatchmaking();
        }
    }

    // 取消匹配，返回主菜单
    public void OnClickCancelMatch()
    {
        if (CustomNetworkManager.singleton != null)
        {
            CustomNetworkManager.singleton.CancelMatchmaking();
        }

        networkStarting = false;
        ShowMainMenu();
    }

    // 进入对局：隐藏所有菜单与匹配面板
    public void EnterGame()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (matchPanel != null) matchPanel.SetActive(false);
    }

    public void ShowMainMenu()
    {
        networkStarting = false;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (matchPanel != null) matchPanel.SetActive(false);

        if (TouchInputManager.singleton != null)
        {
            TouchInputManager.singleton.gameObject.SetActive(false);
        }
    }

    public void ShowMatchWaiting(string message)
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (matchPanel != null) matchPanel.SetActive(true);
        if (matchText != null) matchText.text = message;
    }

    // 更新匹配等待提示文字
    public void SetMatchText(string message)
    {
        if (matchText != null) matchText.text = message;
    }

    // 兼容现有网络回调：连接成功后隐藏菜单
    public void HideMenu()
    {
        EnterGame();

        if (TouchInputManager.singleton != null)
        {
            TouchInputManager.singleton.gameObject.SetActive(true);
        }
    }

    // 兼容现有网络回调：连接失败 / 被拒绝后回主菜单
    public void ShowConnectFailed()
    {
        networkStarting = false;
        ShowMainMenu();
        SetTip("连接失败，请重试");
    }

    void SetTip(string message)
    {
        if (tipText != null) tipText.text = message;
    }
}
