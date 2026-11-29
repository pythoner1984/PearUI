using System.Diagnostics;
using PearUI.Core;
using PearUI.Native;
using Forms = System.Windows.Forms;

namespace PearUI.Shell;

public enum ArgKind { None, Target, Command, App }

/// <summary>Everything a shortcut can do. Each action has an id (saved in the settings), a title and a group for the picker.</summary>
public sealed class ShortcutAction
{
    public string Id { get; init; }
    public string Title { get; init; }
    public string Group { get; init; }
    public ArgKind Arg { get; init; }
    public Action<string> Run { get; init; }
}

public static class ShortcutActions
{
    private const string GroupPearUI = "PearUI", GroupWindows = "Windows", GroupSystem = "System", GroupLaunch = "Launch";

    private static ShortcutAction A(string id, string group, string title, Action run, ArgKind arg = ArgKind.None) =>
        new() { Id = id, Group = group, Title = title, Arg = arg, Run = _ => run() };

    private static ShortcutAction A(string id, string group, string title, ArgKind arg, Action<string> run) =>
        new() { Id = id, Group = group, Title = title, Arg = arg, Run = run };

    private static void Key(params byte[] keys) => Win32.PressKeys(keys);

    public static readonly IReadOnlyList<ShortcutAction> All = new List<ShortcutAction>
    {
        // PearUI
        A("search", GroupPearUI, "打开 PearUI 搜索", () => App.Instance.ToggleLauncher()),
        A("explorer", GroupLaunch, "打开文件资源管理器", () => RunOrRaise("explorer.exe")),
        A("clipboard", GroupPearUI, "打开剪贴板历史", () => App.Instance.ToggleClipboardHistory()),
        A("allapps", GroupPearUI, "打开全部应用启动台", () => App.Instance.ToggleAllApps()),
        A("terminal", GroupPearUI, "显示/隐藏 PearUI 终端", () => Terminal.TerminalWindow.Toggle()),
        A("terminal-tab", GroupPearUI, "新建终端标签页", () => Core.Launch.Terminal(true)),
        A("controlcenter", GroupPearUI, "显示/隐藏 控制中心", () => App.Instance.ToggleControlCenter(Forms.Screen.FromPoint(Forms.Cursor.Position))),
        A("missioncontrol", GroupPearUI, "调度中心 / 任务视图 (所有窗口)", Features.MissionControl),
        A("stagemanager", GroupPearUI, "开启/关闭 台前调度", ToggleStageManager),
        A("settings", GroupPearUI, "打开 PearUI 设置", () => App.Instance.ShowSettings()),
        A("darkmode", GroupPearUI, "切换深色 / 浅色模式", () => SystemStatus.SetSystemDark(!SystemStatus.IsSystemDark())),

        // Windows (the window in front)
        A("win-left", GroupWindows, "窗口贴靠至左半屏", () => WindowActions.Place(0, 0, 0.5, 1)),
        A("win-right", GroupWindows, "窗口贴靠至右半屏", () => WindowActions.Place(0.5, 0, 0.5, 1)),
        A("win-top", GroupWindows, "窗口贴靠至上半屏", () => WindowActions.Place(0, 0, 1, 0.5)),
        A("win-bottom", GroupWindows, "窗口贴靠至下半屏", () => WindowActions.Place(0, 0.5, 1, 0.5)),
        A("win-topleft", GroupWindows, "窗口贴靠至左上角", () => WindowActions.Place(0, 0, 0.5, 0.5)),
        A("win-topright", GroupWindows, "窗口贴靠至右上角", () => WindowActions.Place(0.5, 0, 0.5, 0.5)),
        A("win-bottomleft", GroupWindows, "窗口贴靠至左下角", () => WindowActions.Place(0, 0.5, 0.5, 0.5)),
        A("win-bottomright", GroupWindows, "窗口贴靠至右下角", () => WindowActions.Place(0.5, 0.5, 0.5, 0.5)),
        A("win-center", GroupWindows, "窗口居中", WindowActions.Center),
        A("win-max", GroupWindows, "最大化 / 还原窗口", WindowActions.ToggleMaximize),
        A("win-min", GroupWindows, "最小化当前窗口", WindowActions.Minimize),
        A("win-close", GroupWindows, "关闭当前窗口", WindowActions.Close),
        A("win-display", GroupWindows, "将窗口移至下一个显示器", WindowActions.NextDisplay),
        A("desktop", GroupWindows, "显示桌面", () => Key(Win32.VK_LWIN, (byte)'D')),

        // System
        A("lock", GroupSystem, "锁定屏幕", Core.Launch.Lock),
        A("sleep", GroupSystem, "睡眠", Core.Launch.Sleep),
        A("screenshot", GroupSystem, "屏幕截图 (截图工具)", () => Key(Win32.VK_LWIN, 0x10 /*Shift*/, (byte)'S')),
        A("taskmanager", GroupSystem, "打开任务管理器", () => Core.Launch.Open("taskmgr.exe")),
        A("volume-up", GroupSystem, "增加音量", () => Key(0xAF)),
        A("volume-down", GroupSystem, "减小音量", () => Key(0xAE)),
        A("volume-mute", GroupSystem, "静音 / 取消静音", () => Key(0xAD)),
        A("media-play", GroupSystem, "播放 / 暂停媒体", () => Key(0xB3)),
        A("media-next", GroupSystem, "下一首曲目", () => Key(0xB0)),
        A("media-prev", GroupSystem, "上一首曲目", () => Key(0xB1)),
        A("brightness-up", GroupSystem, "增加屏幕亮度", () => ChangeBrightness(+10)),
        A("brightness-down", GroupSystem, "降低屏幕亮度", () => ChangeBrightness(-10)),

        // Launch
        A("open", GroupLaunch, "打开应用、文件、文件夹或网址", ArgKind.Target, arg => Core.Launch.Open(arg)),
        A("run", GroupLaunch, "后台静默运行命令", ArgKind.Command, RunCommand),
        A("raise", GroupLaunch, "切换至应用 (若未运行则启动)", ArgKind.App, RunOrRaise),
    }.Concat(SlotActions()).Concat(DesktopActions()).Concat(MoveToDesktopActions()).ToList();

    /// <summary>"Switch to window 1" … "Switch to window 10": the actions behind Win+1 … Win+0.</summary>
    private static IEnumerable<ShortcutAction> SlotActions() =>
        Enumerable.Range(1, WindowSlots.Count).Select(i => A("slot-" + i, GroupWindows, "Switch to window " + i, () => WindowSlots.Focus(i)));

    /// <summary>"Switch to desktop 1" … "Switch to desktop 10": the actions behind Win+Shift+1 … Win+Shift+0.</summary>
    private static IEnumerable<ShortcutAction> DesktopActions() =>
        Enumerable.Range(1, VirtualDesktops.MaxDesktops).Select(i => A("desktop-" + i, GroupWindows, "Switch to desktop " + i, () => VirtualDesktops.GoTo(i)));

    /// <summary>"Move window to desktop 1" … "Move window to desktop 10": the actions behind Win+Shift+1 … Win+Shift+0.</summary>
    private static IEnumerable<ShortcutAction> MoveToDesktopActions() =>
        Enumerable.Range(1, VirtualDesktops.MaxDesktops).Select(i => A("movedesktop-" + i, GroupWindows, "Move window to desktop " + i, () =>
        {
            IntPtr hwnd = WindowActions.Target();
            if (hwnd == IntPtr.Zero) return;
            if (!VirtualDesktops.MoveWindowTo(hwnd, i))
                ShortcutToast.Show("Win+Shift+" + (i % 10), "Moving windows between desktops needs Windows 11 24H2 or newer");
        }));

    public static ShortcutAction Find(string id) => All.FirstOrDefault(a => a.Id == id);

    public static string ArgLabel(ArgKind k) => k switch
    {
        ArgKind.Target => "应用、文件、文件夹或网页地址",
        ArgKind.Command => "要运行的命令",
        ArgKind.App => "目标应用 (路径或程序名，如 brave.exe)",
        _ => "",
    };

    /// <summary>Runs a binding on the UI thread. Errors are swallowed: a shortcut must never crash the shell.</summary>
    public static void Run(ShortcutBinding b)
    {
        var action = Find(b.Action);
        if (action == null) return;

        // Window actions need a window to act on. PearUI's own windows (such as Settings) never count.
        // ("Show the desktop" and "Switch to window N" do not act on the window in front, so they always run.)
        if (action.Group == GroupWindows && action.Id != "desktop" && !action.Id.StartsWith("slot-") && !action.Id.StartsWith("desktop-") && WindowActions.Target() == IntPtr.Zero)
        {
            ShortcutToast.Show(b.Keys, "No window to act on (click the window first)");
            return;
        }

        // Changing or moving to a desktop is obvious on screen (Windows shows nothing for it either): no popup.
        bool silent = action.Id.StartsWith("desktop-") || action.Id.StartsWith("movedesktop-");
        if (!silent) ShortcutToast.Show(b.Keys, action.Arg == ArgKind.None || string.IsNullOrWhiteSpace(b.Arg) ? action.Title : action.Title + ": " + b.Arg);
        try { action.Run(b.Arg ?? ""); } catch { }
    }

    // ---------- actions that need a little code ----------
    private static void ToggleStageManager()
    {
        bool on = !StageManager.StageManager.Instance.Enabled;
        StageManager.StageManager.Instance.SetEnabled(on);
        SettingsStore.Current.StageManager = on;
        SettingsStore.Save(raiseEvent: false);
    }

    private static void ChangeBrightness(int delta)
    {
        int? cur = SystemStatus.GetBrightness();
        if (cur != null) SystemStatus.SetBrightness(Math.Clamp(cur.Value + delta, 0, 100));
    }

    private static void RunCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command) { CreateNoWindow = true, UseShellExecute = false });
    }

    /// <summary>"Run or raise" from tiling window managers: jump to the app if it is open, otherwise start it.</summary>
    private static void RunOrRaise(string app)
    {
        if (string.IsNullOrWhiteSpace(app)) return;
        string wanted = System.IO.Path.GetFileName(app.Trim().Trim('"'));
        var running = WindowTracker.Instance.Apps.FirstOrDefault(a =>
            (a.ExePath != null && string.Equals(System.IO.Path.GetFileName(a.ExePath), wanted, StringComparison.OrdinalIgnoreCase)) ||
            string.Equals(a.Name, app, StringComparison.OrdinalIgnoreCase));
        if (running != null && running.Windows.Count > 0)
        {
            foreach (var w in running.Windows.Where(w => w.Minimized)) Win32.ShowWindowAsync(w.Hwnd, Win32.SW_RESTORE);
            WindowTracker.ActivateApp(running);
        }
        else Core.Launch.Open(app);
    }
}
