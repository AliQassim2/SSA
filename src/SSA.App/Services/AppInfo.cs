using System.Diagnostics;
using System.Reflection;

namespace SSA.App.Services;

/// <summary>Name, version and author, read from the assembly (set in Directory.Build.props).</summary>
public static class AppInfo
{
    static readonly Assembly Asm = typeof(AppInfo).Assembly;

    public static string Version { get; } = Asm.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
    public static string Author { get; } = Asm.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";
    public static string Copyright { get; } = Asm.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";
    public const string RepositoryUrl = "https://github.com/AliQassim2/SSA";

    public static void OpenRepository() => Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true });
}
