
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RemoteEye.Client;

public static class ScreenFrameEncoder
{
    public static byte[] EncodeJpeg(
        Bitmap screenshot,
        long quality = 60)
    {
        using MemoryStream stream = new MemoryStream();

        ImageCodecInfo encoder = ImageCodecInfo
            .GetImageEncoders()
            .First(codec => codec.MimeType == "image/jpeg");

        using EncoderParameters parameters =
            new EncoderParameters(1);

        parameters.Param[0] = new EncoderParameter(
            System.Drawing.Imaging.Encoder.Quality,
            quality
        );

        screenshot.Save(stream, encoder, parameters);

        return stream.ToArray();
    }
}

