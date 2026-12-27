namespace Notch;

internal static class Log
{
    public static void Write(string what, Exception e)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Path.Combine(Settings.Folder, "notch.log"), $"{DateTime.Now:s} {what}: {e.GetType().Name} {e.Message}\n");
        }
        catch (IOException) { }
    }
}
