using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Render the list's check mark for the tray and shell at each native icon size.
internal static class IconBuilder
{
    [STAThread]
    static void Main(string[] args)
    {
        var tile = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(40,39,38)),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromRgb(110,99,85)),
            Child = new TextBlock { Text = "\uE73E", FontSize = 26, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                Foreground = new SolidColorBrush(Color.FromRgb(237,197,147)), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center } };
        tile.Measure(new Size(44,44));
        tile.Arrange(new Rect(0,0,44,44));
        tile.UpdateLayout();
        int[] sizes = {16,24,32,48,64,128,256};
        using (var writer = new BinaryWriter(File.Create(args[0])))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            int index = 6;
            foreach (int size in sizes)
            {
                var image = new RenderTargetBitmap(size,size,size*96.0/44,size*96.0/44,PixelFormats.Pbgra32);
                image.Render(tile);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                var buf = new MemoryStream();
                encoder.Save(buf);
                writer.Seek(index, SeekOrigin.Begin);
                writer.Write((byte)size);
                writer.Write((byte)size);
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write((int)buf.Length);
                writer.Write(offset);
                writer.Seek(offset, SeekOrigin.Begin);
                writer.Write(buf.ToArray());
                index += 16;
                offset += (int)buf.Length;
            }
        }
    }
}
