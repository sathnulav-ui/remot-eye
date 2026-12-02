
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SIPSorceryMedia.Abstractions;
using Vpx.Net;

namespace RemoteEye.Client;

public sealed class VideoFrameEncoder : IDisposable
{
    private readonly Vp8NetVideoEncoderEndPoint encoder;

    public event Action<uint, byte[]>? FrameEncoded;

    public VideoFrameEncoder()
    {
        encoder = new Vp8NetVideoEncoderEndPoint();

        encoder.OnVideoSourceEncodedSample +=
            (duration, encodedFrame) =>
            {
                FrameEncoded?.Invoke(duration, encodedFrame);
            };
    }

    public void Encode(Bitmap screenshot)
    {
        using Bitmap converted = new Bitmap(
            screenshot.Width,
            screenshot.Height,
            PixelFormat.Format24bppRgb
        );

        using (Graphics graphics = Graphics.FromImage(converted))
        {
            graphics.DrawImage(
                screenshot,
                0,
                0,
                screenshot.Width,
                screenshot.Height
            );
        }

        Rectangle rectangle = new Rectangle(
            0,
            0,
            converted.Width,
            converted.Height
        );

        BitmapData data = converted.LockBits(
            rectangle,
            ImageLockMode.ReadOnly,
            PixelFormat.Format24bppRgb
        );

        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] pixels = new byte[stride * data.Height];

            Marshal.Copy(
                data.Scan0,
                pixels,
                0,
                pixels.Length
            );

            encoder.ExternalVideoSourceRawSample(
                100,
                converted.Width,
                converted.Height,
                pixels,
                VideoPixelFormatsEnum.Bgr
            );
        }
        finally
        {
            converted.UnlockBits(data);
        }
    }

    public void Dispose()
    {
        encoder.Dispose();
    }
}
