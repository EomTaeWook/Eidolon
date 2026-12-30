namespace Eidolon.Modeling
{
    // The material file that belongs to a saved OBJ.
    public static class ModelingMaterialFile
    {
        public const string TextureCommand = "map_Kd ";

        public static bool IsTextureCommand(string line)
        {
            return line.StartsWith(TextureCommand, StringComparison.Ordinal);
        }

        public static bool IsUsable(string materialPath)
        {
            if (HasContent(materialPath) == false)
            {
                return false;
            }
            try
            {
                if (File.ReadLines(materialPath).Any(IsTextureCommand) == false)
                {
                    return true;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The file is there but cannot be read now. Copying it reports that failure.
                return true;
            }
            // Painted parts read their colors from an image next to the material file.
            return HasContent(Path.ChangeExtension(materialPath, ".png"));
        }

        private static bool HasContent(string path)
        {
            FileInfo file = new(path);
            if (file.Exists == false)
            {
                return false;
            }
            return file.Length > 0;
        }
    }
}
