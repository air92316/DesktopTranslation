using System.IO;

namespace DesktopTranslation.Helpers;

internal static class SafeFile
{
    /// <summary>Replaces the file in one step: a power cut leaves the old content, never half of the new one.</summary>
    public static void WriteAllText(string path, string content)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, path, overwrite: true);
    }
}
