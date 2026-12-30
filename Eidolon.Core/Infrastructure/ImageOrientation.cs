using SkiaSharp;

namespace Eidolon.Core.Infrastructure
{
    internal static class ImageOrientation
    {
        public static SKSizeI GetSize(SKEncodedOrigin origin, int width, int height)
        {
            switch (origin)
            {
                case SKEncodedOrigin.LeftTop:
                case SKEncodedOrigin.RightTop:
                case SKEncodedOrigin.RightBottom:
                case SKEncodedOrigin.LeftBottom:
                    return new SKSizeI(height, width);
                default:
                    return new SKSizeI(width, height);
            }
        }

        // Turns the stored pixels the way the photo is shown. The width and height are the size after turning, as returned by GetSize.
        public static SKMatrix GetMatrix(SKEncodedOrigin origin, int width, int height)
        {
            switch (origin)
            {
                case SKEncodedOrigin.TopRight:
                    return new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1);
                case SKEncodedOrigin.BottomRight:
                    return new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1);
                case SKEncodedOrigin.BottomLeft:
                    return new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1);
                case SKEncodedOrigin.LeftTop:
                    return new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1);
                case SKEncodedOrigin.RightTop:
                    return new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1);
                case SKEncodedOrigin.RightBottom:
                    return new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1);
                case SKEncodedOrigin.LeftBottom:
                    return new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1);
                default:
                    return SKMatrix.Identity;
            }
        }
    }
}
