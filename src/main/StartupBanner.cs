using System.Reflection;
using MelonLoader;

namespace SkinForger;

/// <summary>
/// 启动时打在 MelonLoader 控制台上的横幅（big 字体，2026-12-04 玩家点的）。
///
/// 用 MelonLogger.MsgDirect 而不是 Msg：Msg 会给每行加上时间戳和 [SkinForger] 前缀，
/// 那样 ASCII 图的每一行都会往右错开，整张图就散了。
/// 版本号不写死，从本程序集的 MelonInfo 上读，改一处就够。
/// </summary>
internal static class StartupBanner
{
    private const string Author = "雷茂教主Ray5Green";
    private const string FallbackVersion = "1.2.1";

    private static readonly string[] Lines =
    {
        @"  _____ _    _       ______",
        @" / ____| |  (_)     |  ____|",
        @"| (___ | | ___ _ __ | |__ ___  _ __ __ _  ___ _ __",
        @" \___ \| |/ / | '_ \|  __/ _ \| '__/ _` |/ _ \ '__|",
        @" ____) |   <| | | | | | | (_) | | | (_| |  __/ |     v{0}",
        @"|_____/|_|\_\_|_| |_|_|  \___/|_|  \__, |\___|_|",
        @"                                    __/ |",
        @"                                   |___/   by {1}",
    };

    internal static void Print()
    {
        var version = Assembly.GetExecutingAssembly()
                              .GetCustomAttribute<MelonInfoAttribute>()?.Version ?? FallbackVersion;

        try
        {
            var ink = MelonLoader.Logging.ColorARGB.White;

            MelonLogger.MsgDirect(ink, string.Empty);
            foreach (var line in Lines)
                MelonLogger.MsgDirect(ink, string.Format(line, version, Author));
            MelonLogger.MsgDirect(ink, string.Empty);
        }
        catch
        {
            // 横幅只是好看，任何情况下都不许它拦住启动。
        }
    }
}
