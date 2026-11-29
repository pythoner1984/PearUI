using Microsoft.Win32;

namespace PearUI.Core;

/// <summary>
/// Optional, reversible File Explorer settings that make it feel more like Finder: a tidier sidebar, hidden file
/// extensions, no recent-file clutter. Everything is a per-user registry value; unticking puts Windows' default back.
/// New Explorer windows pick the change up.
/// </summary>
public static class ExplorerTweaks
{
    public sealed record Reg(string Path, string Name, object Apply, object Undo); // Undo null = delete the value
    public sealed record Tweak(string Title, string Description, Reg[] Entries);

    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

    private static Reg Pinned(string clsid) => new(@"Software\Classes\CLSID\" + clsid, "System.IsPinnedToNameSpaceTree", 0, null);

    public static readonly IReadOnlyList<Tweak> All = new List<Tweak>
    {
        new("精简导航侧边栏：隐藏图库与 OneDrive",
            "从文件资源管理器左侧边栏移除图库和 OneDrive 项，仅保留主页、桌面、下载、文档、此电脑和网络，更贴合 Finder 风格。",
            new[] { Pinned("{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}"), Pinned("{018D5C66-4533-4307-9B53-224DE2ED1FE6}") }),
        new("隐藏已知文件扩展名",
            "像 Finder 默认行为一样，隐藏 .docx 等文件后缀名 (关闭此项可显示后缀)。",
            new[] { new Reg(Advanced, "HideFileExt", 1, 0) }),
        new("不显示最近使用的文件和常用文件夹",
            "保持主页和快速访问界面整洁，避免显示最近打开的文件和频繁访问的历史文件夹。",
            new[] { new Reg(ExplorerKey, "ShowRecent", 0, 1), new Reg(ExplorerKey, "ShowFrequent", 0, 1) }),
        new("打开文件资源管理器时定位到“此电脑”",
            "启动新的文件资源管理器窗口时，直接定位到“此电脑”(磁盘驱动器列表) 而非“主页”。",
            new[] { new Reg(Advanced, "LaunchTo", 1, 2) }),
    };

    private static bool Matches(object actual, object wanted) => actual != null && Convert.ToInt64(actual) == Convert.ToInt64(wanted);

    public static bool IsApplied(Tweak t)
    {
        try
        {
            foreach (var e in t.Entries)
            {
                using var k = Registry.CurrentUser.OpenSubKey(e.Path);
                if (!Matches(k?.GetValue(e.Name), e.Apply)) return false;
            }
            return true;
        }
        catch { return false; }
    }

    public static void Set(Tweak t, bool on)
    {
        foreach (var e in t.Entries)
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(e.Path);
                object value = on ? e.Apply : e.Undo;
                if (value == null) k.DeleteValue(e.Name, false);
                else k.SetValue(e.Name, value, RegistryValueKind.DWord);
            }
            catch { }
        }
    }
}
