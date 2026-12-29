using System.Text;
using System.Text.Json;

namespace Eidolon.Modeling
{
    internal static class ModelingFiles
    {
        public const int MaximumControlBytes = 1024 * 1024;

        public static void RequireOutputFile(string path)
        {
            EnsurePathHasNoLinks(path);
            FileInfo file = new(path);
            if (file.Exists == false)
            {
                throw new FileNotFoundException("Missing modeling output: " + file.Name);
            }
            if (file.Length == 0)
            {
                throw new InvalidDataException("Empty modeling output: " + file.Name);
            }
        }

        public static async Task<JsonDocument> ReadControlJsonAsync(string path, CancellationToken token)
        {
            RequireOutputFile(path);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            if (stream.Length > MaximumControlBytes)
            {
                throw new InvalidDataException("The modeling control file is too large: " + Path.GetFileName(path));
            }
            return await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
        }

        public static async Task WriteNewTextAsync(string path, string text, CancellationToken token)
        {
            await using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(text), token).ConfigureAwait(false);
        }

        public static void EnsurePathHasNoLinks(string path)
        {
            string currentPath = Path.GetFullPath(path);
            while (string.IsNullOrEmpty(currentPath) == false)
            {
                try
                {
                    if ((File.GetAttributes(currentPath) & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new IOException("Linked modeling paths are not accepted.");
                    }
                }
                catch (FileNotFoundException)
                {
                }
                catch (DirectoryNotFoundException)
                {
                }
                currentPath = Path.GetDirectoryName(currentPath);
            }
        }
    }
}
