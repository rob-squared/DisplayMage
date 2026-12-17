namespace DisplayMage;

internal static class AppIcon
{
    public static Icon Get(Size size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("DisplayMage.ico")!;
        return new Icon(stream, size);
    }
}
