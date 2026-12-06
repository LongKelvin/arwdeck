namespace SonyMediaManager;

public static class AppInfo
{
    public static string VersionString
    {
        get
        {
            var v = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            return v == null ? "" : $"Version {v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
