using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The same sphere and crop corners as the window header, at Windows icon sizes.
internal static class Icon
{
    private static byte[] Render(int size)
    {
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(18, 36, 53)), null, new Rect(0,0,64,64), 13, 13);
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(128,216,245)), size < 32 ? 4 : 3);
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            pen.LineJoin = PenLineJoin.Round;
            dc.DrawGeometry(null, pen, Geometry.Parse("M10,21 V10 H21 M43,10 H54 V21 M10,43 V54 H21 M43,54 H54 V43"));
            var ink=new Pen(new SolidColorBrush(Color.FromRgb(250,249,244)),size<32 ? 3.6 : 2.6);
            dc.DrawEllipse(null,ink,new Point(32,32),17,17);
            dc.PushTransform(new RotateTransform(-26,32,32));
            dc.DrawEllipse(null,pen,new Point(32,32),17,7);
            if (size>=24) dc.DrawEllipse(null,ink,new Point(32,32),8,17);
            dc.Pop();
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = new MemoryStream()) { png.Save(stream); return stream.ToArray(); }
    }

    [STAThread]
    public static void Main()
    {
        int[] sizes = {16, 24, 32, 48, 64, 128, 256};
        byte[][] data = sizes.Select(Render).ToArray();
        using (var writer = new BinaryWriter(File.Create(@"build\app.ico")))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i=0; i<sizes.Length; i++)
            {
                writer.Write((byte)sizes[i]);
                writer.Write((byte)sizes[i]);
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(data[i].Length);
                writer.Write(offset);
                offset += data[i].Length;
            }
            foreach (var image in data) writer.Write(image);
        }
    }
}
