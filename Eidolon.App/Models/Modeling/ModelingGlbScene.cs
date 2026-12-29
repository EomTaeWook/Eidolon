namespace Eidolon.App.Models.Modeling
{
    internal class ModelingGlbScene
    {
        internal ModelingGlbScene(float[] vertices, int textureWidth, int textureHeight, byte[] texturePixels)
        {
            Vertices = vertices;
            TextureWidth = textureWidth;
            TextureHeight = textureHeight;
            TexturePixels = texturePixels;
        }

        internal float[] Vertices
        {
            get;
        }

        internal int TextureWidth
        {
            get;
        }

        internal int TextureHeight
        {
            get;
        }

        // Four sRGB bytes per texel, top row first. Empty when the model has no texture.
        internal byte[] TexturePixels
        {
            get;
        }
    }
}
