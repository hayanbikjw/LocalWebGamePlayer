using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LocalWebGamePlayer;

internal static class DefaultBrowser
{
    private const uint AssocFlagIsProtocol = 0x00001000;
    private const int AssocStringExecutable = 2;
    private const int AssocStringAppId = 21;

    /// <summary>http 주소를 열 수 있는 프로그램이 등록되어 있는지 확인한다.</summary>
    public static bool IsAvailable()
    {
        var executable = Query(AssocStringExecutable);
        if (executable is not null
            && File.Exists(executable)
            && !Path.GetFileName(executable).Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 스토어 앱 형태의 브라우저는 실행 파일 경로 대신 앱 ID로 등록된다.
        return Query(AssocStringAppId) is not null;
    }

    public static bool TryOpen(Uri url)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            return false;
        }
    }

    private static string? Query(int what)
    {
        var buffer = new char[1024];
        var length = (uint)buffer.Length;
        var result = AssocQueryString(AssocFlagIsProtocol, what, "http", null, buffer, ref length);
        return result == 0 && length > 1 ? new string(buffer, 0, (int)length - 1) : null;
    }

    [DllImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(
        uint flags, int str, string assoc, string? extra, [Out] char[] output, ref uint outputLength);
}
