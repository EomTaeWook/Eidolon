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

        public static ModelingMaterialState GetState(string materialPath)
        {
            if (HasContent(materialPath) == false)
            {
                return ModelingMaterialState.Missing;
            }
            try
            {
                if (File.ReadLines(materialPath).Any(IsTextureCommand) == false)
                {
                    return ModelingMaterialState.Usable;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return ModelingMaterialState.Unreadable;
            }
            // Painted parts read their colors from an image next to the material file.
            if (HasContent(Path.ChangeExtension(materialPath, ".png")) == false)
            {
                return ModelingMaterialState.Missing;
            }
            return ModelingMaterialState.Usable;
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
