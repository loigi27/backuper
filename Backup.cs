using System.Runtime.InteropServices;

namespace MatrixBackup;

internal static class Backup
{
    public const string VolumeName = "Python";
    public const string FolderName = "Matrix Backup";

    public static DriveInfo? FindDrive()
    {
        var matches = new List<DriveInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is DriveType.Fixed or DriveType.Removable &&
                    drive.IsReady && string.Equals(drive.VolumeLabel, VolumeName,
                        StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(drive.Name, Path.GetPathRoot(Environment.SystemDirectory),
                        StringComparison.OrdinalIgnoreCase))
                    matches.Add(drive);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (matches.Count > 1)
            throw new IOException("Há mais de uma unidade chamada Python. Deixe apenas o HD de backup conectado.");
        return matches.Count == 1 ? matches[0] : null;
    }

    public sealed class Result
    {
        public int Files, Folders, Errors;
        public readonly List<string> Details = new();
        public void Error(string path, Exception error)
        {
            Errors++;
            if (Details.Count < 10)
                Details.Add($"{path}: {error.Message}");
        }
    }

    public static Result Run()
    {
        var drive = FindDrive() ?? throw new IOException("Conecte o HD com o nome Python.");
        var target = Path.Combine(drive.RootDirectory.FullName, FolderName);
        var result = new Result();
        EnsureDirectory(target);
        foreach (var (guid, name) in new[]
        {
            ("33E28130-4E1E-4676-835A-98395C3BC3BB", "Imagens"),
            ("FDD39AD0-238F-46AF-ADB4-6C85480369C7", "Documentos")
        })
        {
            try
            {
                var source = KnownFolder(new Guid(guid));
                if (source.StartsWith(drive.Name, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("A pasta de origem já fica no HD de backup.");
                CopyTree(source, Path.Combine(target, name), result);
            }
            catch (Exception error) when (IsFileError(error)) { result.Error(name, error); }
        }
        return result;
    }

    private static void CopyTree(string source, string destination, Result result)
    {
        EnsureDirectory(destination, result);
        foreach (var item in Directory.EnumerateFileSystemEntries(source))
        {
            try
            {
                var attributes = File.GetAttributes(item);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Link ou item especial ignorado.");
                var target = Path.Combine(destination, Path.GetFileName(item));
                if (attributes.HasFlag(FileAttributes.Directory))
                    CopyTree(item, target, result);
                else if (!File.Exists(target))
                    CopyNewFile(item, target, result);
            }
            catch (Exception error) when (IsFileError(error)) { result.Error(item, error); }
        }
    }

    private static void EnsureDirectory(string path, Result? result = null)
    {
        bool existed = Directory.Exists(path);
        if (!existed)
            Directory.CreateDirectory(path);
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("O destino da cópia é um link: " + path);
        if (!existed && result != null)
            result.Folders++;
    }

    private static void CopyNewFile(string source, string target, Result result)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".matrix-{Guid.NewGuid():N}.tmp");
        using var input = File.OpenRead(source);
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            File.SetLastWriteTimeUtc(temporary, File.GetLastWriteTimeUtc(source));
            File.Move(temporary, target);
            result.Files++;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or COMException;

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);

    private static string KnownFolder(Guid id)
    {
        int status = SHGetKnownFolderPath(in id, 0, IntPtr.Zero, out var path);
        try
        {
            Marshal.ThrowExceptionForHR(status);
            return Marshal.PtrToStringUni(path) ?? throw new IOException("Pasta não encontrada.");
        }
        finally { Marshal.FreeCoTaskMem(path); }
    }
}
