using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace RemoteEye.Client;

internal static class BrandLogo
{
    public static PictureBox Create(int x, int y, int size)
    {
        PictureBox picture = new()
        {
            Location = new Point(x, y),
            Size = new Size(size, size),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent
        };

        Stream? stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("RemoteEye.Client.Resources.remote-eye.ico");

        if (stream != null)
        {
            using (stream)
            using (Icon icon = new(stream))
            {
                picture.Image = icon.ToBitmap();
            }
        }

        return picture;
    }
}
