using System.Drawing.Drawing2D;
using System.Numerics;

namespace MinecraftClient;

internal sealed class SkinPreview3D : Control
{
    private Bitmap _skin = CreatePlaceholder();
    private bool _slim;
    private float _yaw = -0.5f;
    private float _pitch = 0.2f;
    private Point? _dragStart;

    public SkinPreview3D()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.FromArgb(12, 21, 15);
        Cursor = Cursors.SizeAll;
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Slim
    {
        get => _slim;
        set
        {
            _slim = value;
            Invalidate();
        }
    }

    public void SetSkin(Image image)
    {
        var replacement = new Bitmap(image);
        if (SkinTexture.HasOpaqueLegacyHat(replacement))
        {
            for (int y = 0; y < 16; y++)
            for (int x = 32; x < 64; x++)
            {
                replacement.SetPixel(x, y, Color.Transparent);
            }
        }
        var previous = _skin;
        _skin = replacement;
        previous.Dispose();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _skin.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragStart = e.Location;
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragStart is Point previous && e.Button == MouseButtons.Left)
        {
            _yaw += (e.X - previous.X) * 0.015f;
            _pitch = Math.Clamp(_pitch + (e.Y - previous.Y) * 0.01f, -1.15f, 1.15f);
            _dragStart = e.Location;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragStart = null;
        Capture = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
        {
            return;
        }

        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.None;
        if (BackColor != Color.Transparent)
        {
            using var background = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(27, 49, 31), Color.FromArgb(8, 15, 10), 90f);
            graphics.FillRectangle(background, ClientRectangle);
        }

        float maxPreviewHeight = 560f * DeviceDpi / 96f;
        float scale = Math.Min(Math.Min(ClientSize.Width / 24f, ClientSize.Height / 37f), maxPreviewHeight / 37f);
        float centerX = ClientSize.Width / 2f;
        float centerY = ClientSize.Height / 2f;
        var faces = CreateFaces();
        var visible = faces
            .Select(face => new
            {
                Face = face,
                Normal = Rotate(face.Normal),
                Depth = Rotate((face.TopLeft + face.TopRight + face.BottomLeft + face.BottomRight) / 4).Z
            })
            .Where(item => item.Normal.Z > 0.001f)
            .OrderBy(item => item.Depth)
            .ToArray();

        var brushes = new Dictionary<int, SolidBrush>();
        try
        {
            foreach (var item in visible)
            {
                var face = item.Face;
                for (int y = 0; y < face.Texture.Height; y++)
                {
                    for (int x = 0; x < face.Texture.Width; x++)
                    {
                        int textureX = face.Texture.X + (face.Mirror ? face.Texture.Width - 1 - x : x);
                        int textureY = face.Texture.Y + y;
                        if (textureX >= _skin.Width || textureY >= _skin.Height)
                        {
                            continue;
                        }

                        Color color = _skin.GetPixel(textureX, textureY);
                        if (face.Overlay && color.A == 0)
                        {
                            continue;
                        }
                        if (!face.Overlay)
                        {
                            color = Color.FromArgb(255, color.R, color.G, color.B);
                        }

                        if (!brushes.TryGetValue(color.ToArgb(), out SolidBrush? brush))
                        {
                            brush = new SolidBrush(color);
                            brushes.Add(color.ToArgb(), brush);
                        }

                        float x0 = (float)x / face.Texture.Width;
                        float x1 = (float)(x + 1) / face.Texture.Width;
                        float y0 = (float)y / face.Texture.Height;
                        float y1 = (float)(y + 1) / face.Texture.Height;
                        graphics.FillPolygon(brush,
                        [
                            Project(Interpolate(face, x0, y0), scale, centerX, centerY),
                            Project(Interpolate(face, x1, y0), scale, centerX, centerY),
                            Project(Interpolate(face, x1, y1), scale, centerX, centerY),
                            Project(Interpolate(face, x0, y1), scale, centerX, centerY)
                        ]);
                    }
                }
            }
        }
        finally
        {
            foreach (var brush in brushes.Values)
            {
                brush.Dispose();
            }
        }
    }

    private List<SkinFace> CreateFaces()
    {
        var faces = new List<SkinFace>();
        bool modern = _skin.Height == 64;
        int arm = _slim ? 3 : 4;
        AddBox(faces, -4, 24, -4, 8, 8, 8, 0, 0, false);
        AddBox(faces, -4, 12, -2, 8, 12, 4, 16, 16, false);
        AddBox(faces, -4 - arm, 12, -2, arm, 12, 4, 40, 16, false);
        AddBox(faces, 4, 12, -2, arm, 12, 4, modern ? 32 : 40, modern ? 48 : 16, false, !modern);
        AddBox(faces, -4, 0, -2, 4, 12, 4, 0, 16, false);
        AddBox(faces, 0, 0, -2, 4, 12, 4, modern ? 16 : 0, modern ? 48 : 16, false, !modern);

        AddBox(faces, -4, 24, -4, 8, 8, 8, 32, 0, true);
        if (modern)
        {
            AddBox(faces, -4, 12, -2, 8, 12, 4, 16, 32, true);
            AddBox(faces, -4 - arm, 12, -2, arm, 12, 4, 40, 32, true);
            AddBox(faces, 4, 12, -2, arm, 12, 4, 48, 48, true);
            AddBox(faces, -4, 0, -2, 4, 12, 4, 0, 32, true);
            AddBox(faces, 0, 0, -2, 4, 12, 4, 0, 48, true);
        }
        return faces;
    }

    private static void AddBox(List<SkinFace> faces, float x, float y, float z,
        int width, int height, int depth, int u, int v, bool overlay, bool mirror = false)
    {
        float expansion = overlay ? (width == 8 && height == 8 ? 0.5f : 0.25f) : 0;
        float x0 = x - expansion, x1 = x + width + expansion;
        float y0 = y - expansion - 16, y1 = y + height + expansion - 16;
        float z0 = z - expansion, z1 = z + depth + expansion;

        void Face(Vector3 tl, Vector3 tr, Vector3 bl, Vector3 br, Vector3 normal, Rectangle texture) =>
            faces.Add(new SkinFace(tl, tr, bl, br, normal, texture, overlay, mirror));

        Face(new(x0, y1, z1), new(x1, y1, z1), new(x0, y0, z1), new(x1, y0, z1),
            Vector3.UnitZ, new Rectangle(u + depth, v + depth, width, height));
        Face(new(x1, y1, z0), new(x0, y1, z0), new(x1, y0, z0), new(x0, y0, z0),
            -Vector3.UnitZ, new Rectangle(u + depth + width + depth, v + depth, width, height));
        Face(new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z0), new(x0, y0, z1),
            -Vector3.UnitX, new Rectangle(mirror ? u + depth + width : u, v + depth, depth, height));
        Face(new(x1, y1, z1), new(x1, y1, z0), new(x1, y0, z1), new(x1, y0, z0),
            Vector3.UnitX, new Rectangle(mirror ? u : u + depth + width, v + depth, depth, height));
        Face(new(x0, y1, z0), new(x1, y1, z0), new(x0, y1, z1), new(x1, y1, z1),
            Vector3.UnitY, new Rectangle(u + depth, v, width, depth));
        Face(new(x0, y0, z1), new(x1, y0, z1), new(x0, y0, z0), new(x1, y0, z0),
            -Vector3.UnitY, new Rectangle(u + depth + width, v, width, depth));
    }

    private static Vector3 Interpolate(SkinFace face, float x, float y) =>
        Vector3.Lerp(Vector3.Lerp(face.TopLeft, face.TopRight, x),
            Vector3.Lerp(face.BottomLeft, face.BottomRight, x), y);

    private Vector3 Rotate(Vector3 value)
    {
        float cosYaw = MathF.Cos(_yaw), sinYaw = MathF.Sin(_yaw);
        float cosPitch = MathF.Cos(_pitch), sinPitch = MathF.Sin(_pitch);
        float x = value.X * cosYaw + value.Z * sinYaw;
        float z = -value.X * sinYaw + value.Z * cosYaw;
        return new Vector3(x, value.Y * cosPitch - z * sinPitch, value.Y * sinPitch + z * cosPitch);
    }

    private PointF Project(Vector3 value, float scale, float centerX, float centerY)
    {
        Vector3 rotated = Rotate(value);
        return new PointF(centerX + rotated.X * scale, centerY - rotated.Y * scale);
    }

    private static Bitmap CreatePlaceholder()
    {
        var bitmap = new Bitmap(64, 64);
        using var graphics = Graphics.FromImage(bitmap);
        using var head = new SolidBrush(Color.FromArgb(207, 183, 166));
        using var shirt = new SolidBrush(Color.FromArgb(112, 78, 162));
        using var trousers = new SolidBrush(Color.FromArgb(65, 64, 96));
        graphics.FillRectangle(head, 0, 0, 32, 16);
        graphics.FillRectangle(shirt, 16, 16, 40, 16);
        graphics.FillRectangle(shirt, 32, 48, 16, 16);
        graphics.FillRectangle(trousers, 0, 16, 16, 16);
        graphics.FillRectangle(trousers, 16, 48, 16, 16);
        using var eyes = new SolidBrush(Color.FromArgb(42, 34, 57));
        graphics.FillRectangle(eyes, 10, 11, 2, 2);
        graphics.FillRectangle(eyes, 14, 11, 2, 2);
        return bitmap;
    }

    private sealed record SkinFace(Vector3 TopLeft, Vector3 TopRight, Vector3 BottomLeft,
        Vector3 BottomRight, Vector3 Normal, Rectangle Texture, bool Overlay, bool Mirror);
}
