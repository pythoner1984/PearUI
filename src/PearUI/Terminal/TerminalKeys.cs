using PearUI.Core;
using PearUI.Shell;

namespace PearUI.Terminal;

/// <summary>The keys used inside PearUI Terminal (new tab, copy, zoom…). Each one has a default and can be changed in Settings → Shortcuts.</summary>
internal static class TerminalKeys
{
    public sealed record Def(string Id, string Title, string Default);

    public static readonly IReadOnlyList<Def> All = new List<Def>
    {
        new("new-tab", "新建标签页", "Ctrl+Shift+T"),
        new("new-powershell-tab", "新建 PowerShell 标签页", "Ctrl+Shift+P"),
        new("shell-menu", "选择 Shell 并新建标签页", "Ctrl+Shift+N"),
        new("close-tab", "关闭当前标签页", "Ctrl+Shift+W"),
        new("next-tab", "切换至下一个标签页", "Ctrl+Tab"),
        new("previous-tab", "切换至上一个标签页", "Ctrl+Shift+Tab"),
        new("history", "命令历史记录", "Ctrl+Shift+H"),
        new("clear", "清屏", "Ctrl+K"),
        new("copy", "复制", "Ctrl+Shift+C"),
        new("paste", "粘贴", "Ctrl+V"),
        new("zoom-in", "放大字号", "Ctrl+="),
        new("zoom-out", "缩小字号", "Ctrl+-"),
        new("zoom-reset", "重置字号", "Ctrl+0"),
    };

    public static Def Find(string id) => All.FirstOrDefault(d => d.Id == id);

    /// <summary>The keys currently assigned to an action: the user's choice, otherwise the default.</summary>
    public static string Get(string id)
    {
        var saved = SettingsStore.Current.TerminalKeys;
        if (saved != null && saved.TryGetValue(id, out var keys) && !string.IsNullOrWhiteSpace(keys)) return keys;
        return Find(id)?.Default ?? "";
    }

    public static void Set(string id, string keys)
    {
        var s = SettingsStore.Current;
        s.TerminalKeys ??= new();
        if (keys == Find(id)?.Default) s.TerminalKeys.Remove(id); else s.TerminalKeys[id] = keys;
    }

    public static void ResetAll() => SettingsStore.Current.TerminalKeys = new();

    /// <summary>The action that a key combination such as "Ctrl+Shift+T" triggers, or null.</summary>
    public static string ActionFor(string spec)
    {
        foreach (var d in All)
            if (string.Equals(Normalize(Get(d.Id)), spec, StringComparison.OrdinalIgnoreCase)) return d.Id;
        return null;
    }

    /// <summary>Another terminal action that already uses these keys, or null.</summary>
    public static Def Conflict(string id, string keys)
    {
        string n = Normalize(keys);
        return All.FirstOrDefault(d => d.Id != id && string.Equals(Normalize(Get(d.Id)), n, StringComparison.OrdinalIgnoreCase));
    }

    public static string Normalize(string spec) =>
        Shortcuts.TryParse(spec, out var mods, out int vk) ? Shortcuts.Format(mods, vk) : spec ?? "";
}
