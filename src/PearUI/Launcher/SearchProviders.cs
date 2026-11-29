using System.ComponentModel;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using PearUI.Core;
using PearUI.Native;

namespace PearUI.Launcher;

public sealed class SearchResult : INotifyPropertyChanged
{
    private ImageSource _icon;
    public string Title { get; init; }
    public string Subtitle { get; init; }
    public string Category { get; init; }
    public string Glyph { get; init; }
    public Action Execute { get; init; }
    public string RevealPath { get; init; }
    public double Score { get; init; }
    public string IconSource { get; init; }

    public ImageSource Icon
    {
        get => _icon;
        set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); }
    }

    public Visibility SubtitleVisibility => string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    public event PropertyChangedEventHandler PropertyChanged;
}

/// <summary>Search sources for the launcher: apps, calculator, settings pages, commands, files, web.</summary>
public static class SearchProviders
{
    private static readonly (string Name, string Uri, string Keywords)[] SettingsPages =
    {
        ("Wi-Fi 无线网络", "network-wifi", "wireless internet network wifi 无线 网络"),
        ("蓝牙与其他设备", "bluetooth", "devices mouse headphones 蓝牙 鼠标 耳机 设备"),
        ("显示与屏幕", "display", "brightness resolution screen monitor scale night light 显示 屏幕 亮度 分辨率 夜灯"),
        ("声音与音频", "sound", "volume audio speakers microphone 声音 音量 扬声器 麦克风"),
        ("通知与专注助手", "notifications", "focus do not disturb 通知 专注 勿扰"),
        ("电源与电池", "batterysaver", "energy sleep 电源 电池 睡眠 节电"),
        ("已安装的应用", "appsfeatures", "uninstall programs 安装 卸载 程序 软件"),
        ("默认应用", "defaultapps", "browser 默认 浏览器 打开方式"),
        ("个性化背景", "personalization-background", "wallpaper desktop 背景 壁纸 桌面"),
        ("颜色与主题色", "colors", "dark mode light accent theme 颜色 深色 浅色 强调色 主题"),
        ("系统主题", "themes", "personalization 主题 个性化"),
        ("网络和 Internet", "network", "ethernet vpn proxy 网络 以太网 vpn 代理"),
        ("Windows 更新", "windowsupdate", "updates 更新 补丁 升级"),
        ("隐私与安全性", "privacy", "permissions 隐私 安全 权限"),
        ("账户设置", "accounts", "user sign-in password 账户 登录 密码 用户"),
        ("日期和时间", "dateandtime", "clock timezone 日期 时间 时区 时钟"),
        ("语言和区域", "regionlanguage", "keyboard 语言 区域 输入法 键盘"),
        ("鼠标", "mousetouchpad", "pointer cursor 鼠标 指针 触控板"),
        ("键盘与输入", "typing", "typing 键盘 打字 输入"),
        ("存储感知与空间", "storagesense", "disk space 存储 空间 磁盘 垃圾清理"),
        ("打印机和扫描仪", "printers", "printer 打印机 扫描仪"),
        ("多任务处理与贴靠", "multitasking", "snap desktops 多任务 贴靠 虚拟桌面"),
        ("关于本机", "about", "system info specs 关于 系统 配置 硬件"),
    };

    private static (string Name, string Glyph, string Keywords, Action Run)[] Commands => new (string, string, string, Action)[]
    {
        ("PearUI 偏好设置", "", "preferences dock menu bar 设置 偏好 程序坞 菜单栏", () => App.Instance.ShowSettings()),
        ("PearUI 极速终端", "", "command prompt shell cmd powershell console 终端 命令行 控制台", () => Launch.Terminal()),
        ("锁定屏幕", "", "lock 锁屏 锁定", Launch.Lock),
        ("睡眠", "", "suspend 睡眠 待机", Launch.Sleep),
        ("重新启动", "", "reboot 重启 重新启动", Launch.Restart),
        ("关机", "", "power off shutdown 关机 关闭电脑", Launch.ShutDown),
        ("注销当前用户", "", "sign out logout 注销 登出 退出登录", Launch.LogOut),
        ("清倒废纸篓", "", "trash empty 清空 回收站 废纸篓", () => Win32.SHEmptyRecycleBin(IntPtr.Zero, null, 0)),
        ("任务管理器", "", "force quit processes 任务管理器 进程 强制退出", () => Launch.Open("taskmgr.exe")),
        ("切换深色/浅色模式", "", "appearance theme light 主题 深色 浅色 暗色 夜间", () => SystemStatus.SetSystemDark(!SystemStatus.IsSystemDark())),
        ("退出 PearUI", "", "exit close 退出 关闭", () => App.Instance.Quit()),
    };

    /// <summary>0 = no match; higher = better.</summary>
    public static double Score(string text, string query, string keywords = null)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return 0;
        var ci = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions o = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        if (ci.Compare(text, query, o) == 0) return 120;
        if (ci.IsPrefix(text, query, o)) return 100 - Math.Min(text.Length, 30) * 0.3;
        foreach (var word in text.Split(' ', '-', '_', '.', '(', ')'))
            if (word.Length > 0 && ci.IsPrefix(word, query, o)) return 80;
        // Initials: "vsc" -> "Visual Studio Code"
        var initials = new string(text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]).ToArray());
        if (query.Length >= 2 && ci.IsPrefix(initials, query, o)) return 75;
        if (ci.IndexOf(text, query, o) >= 0) return 60;
        if (keywords != null && ci.IndexOf(keywords, query, o) >= 0) return 45;
        // Subsequence (fuzzy)
        int qi = 0;
        string t = text.ToLowerInvariant(), q = query.ToLowerInvariant();
        foreach (char c in t) if (qi < q.Length && c == q[qi]) qi++;
        return qi == q.Length && q.Length >= 3 ? 25 : 0;
    }

    public static List<SearchResult> Instant(string query)
    {
        var results = new List<SearchResult>();
        query = query.Trim();
        if (query.Length == 0) return results;

        // Calculator
        var calc = TryCalculate(query);
        if (calc != null)
        {
            string value = calc;
            results.Add(new SearchResult
            {
                Title = "= " + value, Subtitle = query + "   (按 Enter 复制计算结果)", Category = "计算器", Glyph = "", Score = 200,
                Execute = () => Clipboard.SetText(value),
            });
        }

        // Apps
        foreach (var app in AppCatalog.Instance.Apps)
        {
            double s = Score(app.Name, query);
            if (s <= 0) continue;
            var entry = app;
            results.Add(new SearchResult
            {
                Title = app.Name, Category = "应用程序", Score = s + 10, IconSource = app.IconSource,
                Subtitle = app.ExePath,
                RevealPath = app.ExePath,
                Execute = () => Launch.Open(entry.Target),
            });
        }

        // PearUI commands
        foreach (var c in Commands)
        {
            double s = Score(c.Name, query, c.Keywords);
            if (s > 0) results.Add(new SearchResult { Title = c.Name, Category = "系统命令", Glyph = c.Glyph, Score = s, Execute = c.Run });
        }

        // Settings pages
        foreach (var p in SettingsPages)
        {
            double s = Score(p.Name, query, p.Keywords);
            string uri = p.Uri;
            if (s > 0) results.Add(new SearchResult
            {
                Title = p.Name, Subtitle = "Windows 设置", Category = "系统设置", Glyph = "", Score = s - 5,
                Execute = () => Launch.Settings(uri),
            });
        }

        var top = results.OrderByDescending(r => r.Score).Take(12).ToList();

        // Web search fallback is always last.
        string q = query;
        top.Add(new SearchResult
        {
            Title = $"在 Web 网页中搜索 “{query}”", Category = "网络搜索", Glyph = "", Score = 1,
            Execute = () => Launch.Open("https://www.bing.com/search?q=" + Uri.EscapeDataString(q)),
        });
        return top;
    }

    private static readonly Regex MathChars = new(@"^[\d\s\.\,\+\-\*/\(\)%\^x×÷]+$", RegexOptions.Compiled);

    public static string TryCalculate(string q)
    {
        if (!MathChars.IsMatch(q) || !q.Any(c => "+-*/%^x×÷".Contains(c)) || !q.Any(char.IsDigit)) return null;
        string expr = q.Replace('×', '*').Replace('x', '*').Replace('÷', '/').Replace(",", "");
        try
        {
            expr = ExpandPower(expr);
            var result = new DataTable().Compute(expr, null);
            if (result == null || result is DBNull) return null;
            double d = Convert.ToDouble(result, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d)) return null;
            return Math.Round(d, 10).ToString("#,0.##########", CultureInfo.CurrentCulture);
        }
        catch { return null; }
    }

    /// <summary>DataTable.Compute has no '^'; evaluate simple "a^b" pairs up front.</summary>
    private static string ExpandPower(string expr)
    {
        var rx = new Regex(@"(\d+(?:\.\d+)?)\s*\^\s*(\d+(?:\.\d+)?)");
        while (rx.IsMatch(expr))
            expr = rx.Replace(expr, m => Math.Pow(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture), 1);
        return expr;
    }

    /// <summary>Queries the Windows Search index for files in the user's profile.</summary>
    public static List<SearchResult> Files(string query, CancellationToken ct)
    {
        var list = new List<SearchResult>();
        query = query.Trim();
        if (query.Length < 2) return list;
        string term = new string(query.Where(c => c != '"' && c != '\'' && c != '*').ToArray()).Trim();
        if (term.Length < 2) return list;

        string scope = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/');
        string sql = "SELECT TOP 8 System.ItemPathDisplay, System.ItemNameDisplay, System.ItemTypeText FROM SYSTEMINDEX " +
                     $"WHERE SCOPE='file:{scope.Replace("'", "''")}' AND CONTAINS(System.FileName, '\"{term}*\"') " +
                     "ORDER BY System.DateModified DESC";
        try
        {
            using var conn = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            conn.Open();
            using var cmd = new OleDbCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            while (reader != null && reader.Read())
            {
                if (ct.IsCancellationRequested) break;
                string path = reader.IsDBNull(0) ? null : reader.GetString(0);
                if (path == null) continue;
                string name = reader.IsDBNull(1) ? Path.GetFileName(path) : reader.GetString(1);
                string type = reader.IsDBNull(2) ? "File" : reader.GetString(2);
                list.Add(new SearchResult
                {
                    Title = name, Subtitle = path, Category = type, IconSource = path, RevealPath = path, Score = 5,
                    Execute = () => Launch.Open(path),
                });
            }
        }
        catch { /* Windows Search not available */ }
        return list;
    }
}
