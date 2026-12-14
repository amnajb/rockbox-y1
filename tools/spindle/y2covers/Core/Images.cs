using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Y2Covers.Core;

/// <summary>Cover image preparation for the Y2.
/// Rockbox cannot decode progressive JPEGs, and resizing on the player costs
/// time, so every cover is re-encoded here as a baseline JPEG (GDI+ only
/// writes baseline) and as exact-size BMPs the Spindle skin uses as they are.</summary>
public static class Images
{
    public const int EmbedSize = 500;   // in the songs and cover.jpg (Cover Flow, stock player)

    /// <summary>Exact sizes the Spindle theme asks for: menu art panel and Now Playing.</summary>
    public static readonly int[] SkinSizes = { 240, 200 };

    public static Bitmap? Load(byte[] data)
    {
        try
        {
            using var ms = new MemoryStream(data);
            using var img = Image.FromStream(ms, false, true);
            return new Bitmap(img);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Square crop when the picture is nearly square, otherwise fit it on black.</summary>
    public static Bitmap Square(Image src, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(dst);
        g.Clear(Color.Black);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        double aspect = (double)src.Width / src.Height;
        Rectangle srcRect;
        Rectangle dstRect = new(0, 0, size, size);
        if (aspect > 0.9 && aspect < 1.1)
        {
            int side = Math.Min(src.Width, src.Height);
            srcRect = new((src.Width - side) / 2, (src.Height - side) / 2, side, side);
        }
        else
        {
            srcRect = new(0, 0, src.Width, src.Height);
            if (aspect > 1) { int h = (int)Math.Round(size / aspect); dstRect = new(0, (size - h) / 2, size, h); }
            else { int w = (int)Math.Round(size * aspect); dstRect = new((size - w) / 2, 0, w, size); }
        }
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);   // no grey fringe at the edges
        g.DrawImage(src, dstRect, srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, GraphicsUnit.Pixel, attrs);
        return dst;
    }

    public static byte[] Jpeg(Image img, long quality = 90)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var p = new EncoderParameters(1);
        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        using var ms = new MemoryStream();
        img.Save(ms, codec, p);
        return ms.ToArray();
    }

    /// <summary>Any picture to the standard 500x500 baseline JPEG. Null if it isn't a picture.</summary>
    public static byte[]? Prepare(byte[] data)
    {
        using var bmp = Load(data);
        if (bmp == null || bmp.Width < 50 || bmp.Height < 50) return null;
        using var sq = Square(bmp, EmbedSize);
        return Jpeg(sq);
    }

    public static void SaveBmp(byte[] coverJpeg, int size, string path)
    {
        using var bmp = Load(coverJpeg) ?? throw new InvalidDataException("cover");
        using var sq = Square(bmp, size);
        sq.Save(path, ImageFormat.Bmp);
    }
}
