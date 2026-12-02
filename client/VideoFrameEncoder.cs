
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SIPSorceryMedia.Abstractions;
using Vpx.Net;

namespace RemoteEye.Client;

public sealed class VideoFrameEncoder : IDisposable
{
    private readonly VP8Codec codec;
    private readonly Vp8NetVideoEncoderEndPoint encoder;

    public event Action<uint, byte[]>? FrameEncoded;

    public VideoFrameEncoder()
    {
        codec = new VP8Codec();

        encoder = new Vp8NetVideoEncoderEndPoint(codec);

        encoder.OnVideoSourceEncodedSample +=
            (duration, encodedFrame) =>
            {
                FrameEncoded?.Invoke(
                    duration,
                    encodedFrame
                );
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
            int rowBytes = converted.Width * 3;

            byte[] pixels = new byte[
                rowBytes * converted.Height
            ];

            for (int y = 0; y < converted.Height; y++)
            {
                IntPtr rowAddress = IntPtr.Add(
                    data.Scan0,
                    y * data.Stride
                );

                Marshal.Copy(
                    rowAddress,
                    pixels,
                    y * rowBytes,
                    rowBytes
                );
            }

            encoder.ExternalVideoSourceRawSample(
                200,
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
        codec.Dispose();
    }
}
