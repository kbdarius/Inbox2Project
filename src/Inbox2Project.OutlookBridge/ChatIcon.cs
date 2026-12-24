using System.Drawing;
using System.Drawing.Drawing2D;

namespace Inbox2Project;

internal static class ChatIcon
{
    internal static Bitmap Create(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var canvas = Graphics.FromImage(bitmap);
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        canvas.ScaleTransform(size / 32f, size / 32f);
        using var gradient = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
            Color.FromArgb(11, 196, 177), Color.FromArgb(64, 50, 181), 48f);
        using var bubble = new GraphicsPath();
        bubble.AddArc(1, 2, 12, 12, 180, 90);
        bubble.AddArc(19, 2, 12, 12, 270, 90);
        bubble.AddArc(19, 14, 12, 12, 0, 90);
        bubble.AddLine(15, 26, 7, 31);
        bubble.AddLine(7, 31, 8, 26);
        bubble.AddArc(1, 14, 12, 12, 90, 90);
        bubble.CloseFigure();
        canvas.FillPath(gradient, bubble);
        void Spark(float x, float y, float radius)
        {
            var inner = radius * .3f;
            canvas.FillPolygon(Brushes.White, new PointF[] {
                new PointF(x, y-radius), new PointF(x+inner, y-inner), new PointF(x+radius, y),
                new PointF(x+inner, y+inner), new PointF(x, y+radius), new PointF(x-inner, y+inner),
                new PointF(x-radius, y), new PointF(x-inner, y-inner) });
        }
        Spark(14, 15, 9);
        Spark(23, 8, 4);
        return bitmap;
    }
}
