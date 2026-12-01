using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace DiskAtlas.SoftwareAnalysis;

// Read a shortcut target without invoking the target or asking the shell to
// resolve a missing file. Only a local, existing EXE can become a scan anchor.
internal static class SoftwareLinkResolver
{
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");
    private const int StgmRead = 0;
    private const uint SlgpRawPath = 0x0004;

    internal static string GetRawExecutablePath(string shortcutPath)
    {
        object? instance = null;
        try
        {
            Type type = Type.GetTypeFromCLSID(ShellLinkClass, throwOnError: true)!;
            instance = Activator.CreateInstance(type) ?? throw new COMException("Shell Link is unavailable.");
            ((IPersistFile)instance).Load(shortcutPath, StgmRead);
            var buffer = new StringBuilder(32768);
            int result = ((IShellLinkW)instance).GetPath(buffer, buffer.Capacity, IntPtr.Zero, SlgpRawPath);
            if (result < 0 || buffer.Length == 0)
                throw new ArgumentException("快捷方式没有可用的本地程序目标。");
            return buffer.ToString();
        }
        catch (Exception error) when (error is COMException or InvalidCastException)
        {
            throw new ArgumentException("无法读取快捷方式的程序目标。");
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
        }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int capacity, IntPtr findData, uint flags);
    }
}
