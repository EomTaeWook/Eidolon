namespace Eidolon.Modeling
{
    internal class ModelingTexture
    {
        public ModelingTexture(int size, byte[] pixels)
        {
            Size = size;
            Pixels = pixels;
        }

        public int Size
        {
            get;
        }

        // Three sRGB bytes per texel, top row first.
        public byte[] Pixels
        {
            get;
        }
    }
}
