using System.Runtime.InteropServices;
using System.Text;

namespace ChickenGunRun.Audio;

/// <summary>
/// Звук через встроенный в Windows MCI (winmm.dll): mp3 и wav без сторонних библиотек.
/// Несколько алиасов играют одновременно. Вызывать только из UI-потока.
/// </summary>
static class Mci
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder ret, int retLen, IntPtr callback);

    public static string Send(string cmd)
    {
        var sb = new StringBuilder(128);
        try { mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return sb.ToString();
    }

    public static bool Open(string file, string alias)
    {
        Send($"close {alias}");
        Send($"open \"{file}\" type mpegvideo alias {alias}");
        return Send($"status {alias} mode") != "";
    }
}
