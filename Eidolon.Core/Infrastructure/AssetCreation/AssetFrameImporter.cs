using Eidolon.Core.Domain;
using SkiaSharp;

namespace Eidolon.Core.Infrastructure.AssetCreation
{
    public class AssetFrameImporter
    {
        private readonly JobStore _jobs;

        public AssetFrameImporter(JobStore jobs)
        {
            _jobs = jobs;
        }

        public string Import(string collectionId, byte[] data, CancellationToken token)
        {
            if (data == null)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if (data.Length < 1)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if (data.Length > GenerationReferenceInput.MaximumImageBytes)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            using SKMemoryStream stream = new(data);
            using SKCodec codec = SKCodec.Create(stream);
            if (codec == null)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if (codec.Info.Width < 1)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if (codec.Info.Height < 1)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if ((long)codec.Info.Width * codec.Info.Height > GenerationReferenceInput.MaximumImagePixels)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            using SKBitmap decoded = SKBitmap.Decode(codec);
            if (decoded == null)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            SKSizeI size = ImageOrientation.GetSize(codec.EncodedOrigin, decoded.Width, decoded.Height);
            using SKBitmap oriented = new(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using (SKCanvas canvas = new(oriented))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.SetMatrix(ImageOrientation.GetMatrix(codec.EncodedOrigin, size.Width, size.Height));
                canvas.DrawBitmap(decoded, 0, 0, SKSamplingOptions.Default, null);
            }
            token.ThrowIfCancellationRequested();
            string path = Path.Combine(_jobs.DirectoryFor(collectionId), "Replacement-" + Guid.NewGuid().ToString("N") + ".png");
            using SKImage image = SKImage.FromBitmap(oriented);
            using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
            if (png == null)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            if (png.Size > GenerationReferenceInput.MaximumImageBytes)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write);
            png.SaveTo(output);
            output.Flush(true);
            return path;
        }
    }
}
