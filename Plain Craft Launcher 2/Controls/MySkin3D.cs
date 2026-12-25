using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PCL;

/// <summary>
/// 账户卡里的 3D 皮肤展示台：不依赖外部渲染库，用 WPF 自带 Viewport3D 画出方块小人。
/// 左键拖动旋转，滚轮缩放，点一下（没有拖动）触发 Click 去打开换皮肤菜单。
/// </summary>
public sealed class MySkin3D : Grid
{
    private readonly record struct UvRect(double X, double Y, double W, double H);

    private const double MinCameraDistance = 44d;
    private const double MaxCameraDistance = 82d;

    private readonly Viewport3D _viewport = new();
    private readonly PerspectiveCamera _camera;
    private readonly Model3DGroup _character = new();
    private readonly Dictionary<string, GeometryModel3D> _parts = new();
    private readonly AxisAngleRotation3D _yawRotation = new(new Vector3D(0, 1, 0), 0d);
    private readonly AxisAngleRotation3D _pitchRotation = new(new Vector3D(1, 0, 0), 0d);
    private readonly AxisAngleRotation3D _rightArmRotation = new(new Vector3D(0, 0, 1), -6d);
    private readonly AxisAngleRotation3D _leftArmRotation = new(new Vector3D(0, 0, 1), 6d);
    private readonly ImageBrush _skinBrush = new() { Stretch = Stretch.Fill };
    private readonly DiffuseMaterial _skinMaterial;
    private readonly ImageBrush _capeBrush = new() { Stretch = Stretch.Fill };
    private readonly DiffuseMaterial _capeMaterial;
    private readonly GeometryModel3D _capeModel = new();

    private BitmapSource? _skin;
    private bool _hasSkin;
    private bool _capeVisible = true;
    private int _poseIndex;
    private double _cameraDistance = 56d;
    private Point _lastPoint;
    private Point _downPoint;
    private bool _dragging;
    private bool _dragged;

    public MySkin3D()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.Hand;
        ToolTip = "拖动旋转 · 滚轮缩放 · 点一下换皮肤";

        _skinMaterial = new DiffuseMaterial(_skinBrush);
        _capeMaterial = new DiffuseMaterial(_capeBrush);
        _camera = new PerspectiveCamera(new Point3D(0, 0, _cameraDistance), new Vector3D(0, 0, -1),
            new Vector3D(0, 1, 0), 36d);
        _viewport.Camera = _camera;

        // 小人以原点为中心：脚底 y=-16，头顶 y=+16。各部件先绕自己的顶端枢轴旋转，再平移到对应位置。
        AddPart("Head", new Vector3D(0, 16, 0));
        AddPart("Body", new Vector3D(0, 8, 0));
        AddPart("RightArm", new Vector3D(-6, 8, 0), _rightArmRotation);
        AddPart("LeftArm", new Vector3D(6, 8, 0), _leftArmRotation);
        AddPart("RightLeg", new Vector3D(-2, -4, 0));
        AddPart("LeftLeg", new Vector3D(2, -4, 0));

        // 披风先放在身体背后，开关只是把它从模型组里拿掉/放回去。
        _capeModel.Geometry = BuildCapeMesh();
        _capeModel.Material = _capeMaterial;
        _capeModel.BackMaterial = _capeMaterial;
        _capeBrush.ImageSource = BuildCapeTexture();
        _character.Children.Add(_capeModel);

        var modelTransform = new Transform3DGroup();
        modelTransform.Children.Add(new RotateTransform3D(_pitchRotation));
        modelTransform.Children.Add(new RotateTransform3D(_yawRotation));
        _character.Transform = modelTransform;

        _viewport.Children.Add(new ModelVisual3D { Content = new AmbientLight(Color.FromRgb(150, 150, 150)) });
        _viewport.Children.Add(new ModelVisual3D { Content = new DirectionalLight(Colors.White, new Vector3D(0.35, -0.45, -1)) });
        _viewport.Children.Add(new ModelVisual3D { Content = _character });
        Children.Add(_viewport);

        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        PreviewMouseMove += OnPreviewMouseMove;
        PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
        PreviewMouseWheel += OnPreviewMouseWheel;
        MouseLeave += OnMouseLeave;
    }

    /// <summary>点击（没有发生拖动）时触发，让账户卡去打开原有皮肤菜单。</summary>
    public event EventHandler? Click;

    public int PoseIndex => _poseIndex;

    public string PoseName => _poseIndex switch
    {
        1 => "挥手",
        2 => "张开双臂",
        _ => "站立"
    };

    public bool ShowCape
    {
        get => _capeVisible;
        set
        {
            if (_capeVisible == value) return;
            _capeVisible = value;
            UpdateCapePresence();
        }
    }

    public void NextPose()
    {
        _poseIndex = (_poseIndex + 1) % 3;
        ApplyPose();
    }

    public void SetSkin(BitmapSource? skin)
    {
        _skin = skin;
        _skinBrush.ImageSource = skin;
        _hasSkin = skin is not null;

        foreach (var part in _parts.Values)
        {
            part.Material = _hasSkin ? _skinMaterial : null;
            part.BackMaterial = _hasSkin ? _skinMaterial : null;
        }

        if (!_hasSkin)
        {
            UpdateCapePresence();
            return;
        }

        double width = skin!.PixelWidth;
        double height = skin.PixelHeight;
        var legacy = height < 64;

        SetPartGeometry("Head", 8, 8, 8, width, height,
            new UvRect(8, 8, 8, 8), new UvRect(24, 8, 8, 8), new UvRect(0, 8, 8, 8),
            new UvRect(16, 8, 8, 8), new UvRect(8, 0, 8, 8), new UvRect(16, 0, 8, 8));
        SetPartGeometry("Body", 8, 12, 4, width, height,
            new UvRect(20, 20, 8, 12), new UvRect(32, 20, 8, 12), new UvRect(16, 20, 4, 12),
            new UvRect(28, 20, 4, 12), new UvRect(20, 16, 8, 4), new UvRect(28, 16, 8, 4));
        SetPartGeometry("RightArm", 4, 12, 4, width, height,
            new UvRect(44, 20, 4, 12), new UvRect(52, 20, 4, 12), new UvRect(40, 20, 4, 12),
            new UvRect(48, 20, 4, 12), new UvRect(44, 16, 4, 4), new UvRect(48, 16, 4, 4));
        SetPartGeometry("LeftArm", 4, 12, 4, width, height,
            legacy ? new UvRect(44, 20, 4, 12) : new UvRect(36, 52, 4, 12),
            legacy ? new UvRect(52, 20, 4, 12) : new UvRect(44, 52, 4, 12),
            legacy ? new UvRect(40, 20, 4, 12) : new UvRect(32, 52, 4, 12),
            legacy ? new UvRect(48, 20, 4, 12) : new UvRect(40, 52, 4, 12),
            legacy ? new UvRect(44, 16, 4, 4) : new UvRect(36, 48, 4, 4),
            legacy ? new UvRect(48, 16, 4, 4) : new UvRect(40, 48, 4, 4));
        SetPartGeometry("RightLeg", 4, 12, 4, width, height,
            new UvRect(4, 20, 4, 12), new UvRect(12, 20, 4, 12), new UvRect(0, 20, 4, 12),
            new UvRect(8, 20, 4, 12), new UvRect(4, 16, 4, 4), new UvRect(8, 16, 4, 4));
        SetPartGeometry("LeftLeg", 4, 12, 4, width, height,
            legacy ? new UvRect(4, 20, 4, 12) : new UvRect(20, 52, 4, 12),
            legacy ? new UvRect(12, 20, 4, 12) : new UvRect(28, 52, 4, 12),
            legacy ? new UvRect(0, 20, 4, 12) : new UvRect(16, 52, 4, 12),
            legacy ? new UvRect(8, 20, 4, 12) : new UvRect(24, 52, 4, 12),
            legacy ? new UvRect(4, 16, 4, 4) : new UvRect(20, 48, 4, 4),
            legacy ? new UvRect(8, 16, 4, 4) : new UvRect(24, 48, 4, 4));

        UpdateCapePresence();
    }

    private void AddPart(string key, Vector3D pivot, AxisAngleRotation3D? limbRotation = null)
    {
        var model = new GeometryModel3D();
        var transform = new Transform3DGroup();
        if (limbRotation is not null)
            transform.Children.Add(new RotateTransform3D(limbRotation));
        transform.Children.Add(new TranslateTransform3D(pivot));
        model.Transform = transform;
        _parts[key] = model;
        _character.Children.Add(model);
    }

    private void SetPartGeometry(string key, double w, double h, double d, double texWidth, double texHeight,
        UvRect front, UvRect back, UvRect right, UvRect left, UvRect top, UvRect bottom)
    {
        _parts[key].Geometry = BuildBoxMesh(w, h, d, texWidth, texHeight, front, back, right, left, top, bottom);
    }

    private static MeshGeometry3D BuildBoxMesh(double width, double height, double depth, double texWidth,
        double texHeight, UvRect front, UvRect back, UvRect right, UvRect left, UvRect top, UvRect bottom)
    {
        var mesh = new MeshGeometry3D();
        var x0 = -width / 2d;
        var x1 = width / 2d;
        var y1 = 0d;
        var y0 = -height;
        var z0 = -depth / 2d;
        var z1 = depth / 2d;

        void Face(Point3D bl, Point3D br, Point3D tr, Point3D tl, UvRect uv)
        {
            var i = mesh.Positions.Count;
            mesh.Positions.Add(bl);
            mesh.Positions.Add(br);
            mesh.Positions.Add(tr);
            mesh.Positions.Add(tl);
            var u0 = uv.X / texWidth;
            var u1 = (uv.X + uv.W) / texWidth;
            var v0 = uv.Y / texHeight;
            var v1 = (uv.Y + uv.H) / texHeight;
            mesh.TextureCoordinates.Add(new Point(u0, v1));
            mesh.TextureCoordinates.Add(new Point(u1, v1));
            mesh.TextureCoordinates.Add(new Point(u1, v0));
            mesh.TextureCoordinates.Add(new Point(u0, v0));
            mesh.TriangleIndices.Add(i);
            mesh.TriangleIndices.Add(i + 1);
            mesh.TriangleIndices.Add(i + 2);
            mesh.TriangleIndices.Add(i);
            mesh.TriangleIndices.Add(i + 2);
            mesh.TriangleIndices.Add(i + 3);
        }

        Face(new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1), front);
        Face(new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0), back);
        Face(new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1), right);
        Face(new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0), left);
        Face(new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0), top);
        Face(new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1), bottom);
        mesh.Freeze();
        return mesh;
    }

    private static MeshGeometry3D BuildCapeMesh()
    {
        var mesh = new MeshGeometry3D();
        const double x0 = -5.5, x1 = 5.5, y0 = -12, y1 = 8, z = -2.65;
        mesh.Positions.Add(new Point3D(x0, y0, z));
        mesh.Positions.Add(new Point3D(x1, y0, z));
        mesh.Positions.Add(new Point3D(x1, y1, z));
        mesh.Positions.Add(new Point3D(x0, y1, z));
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(1);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(3);
        mesh.Freeze();
        return mesh;
    }

    private void UpdateCapePresence()
    {
        var shouldShow = _capeVisible && _hasSkin;
        var attached = _character.Children.Contains(_capeModel);
        if (shouldShow && !attached)
            _character.Children.Add(_capeModel);
        else if (!shouldShow && attached)
            _character.Children.Remove(_capeModel);
    }

    private static BitmapSource BuildCapeTexture()
    {
        try
        {
            var folder = Path.Combine(ModBase.pathTemp, "Cache", "Capes");
            if (Directory.Exists(folder))
            {
                var file = Directory.GetFiles(folder, "*-front.png")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (file is not null)
                {
                    var cached = new BitmapImage();
                    cached.BeginInit();
                    cached.CacheOption = BitmapCacheOption.OnLoad;
                    cached.UriSource = new Uri(file, UriKind.Absolute);
                    cached.EndInit();
                    cached.Freeze();
                    return cached;
                }
            }
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Skin3D] 读取披风缓存失败，使用内置披风", ModBase.LogLevel.Debug);
        }

        const int w = 64;
        const int h = 32;
        var pixels = new int[w * h];
        var top = Color.FromRgb(244, 160, 208);
        var middle = Color.FromRgb(201, 128, 218);
        var bottom = Color.FromRgb(112, 90, 190);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var t = y / (double)(h - 1);
                Color color;
                if (t < 0.5)
                {
                    var k = t / 0.5;
                    color = Color.FromRgb((byte)(top.R + (middle.R - top.R) * k),
                        (byte)(top.G + (middle.G - top.G) * k), (byte)(top.B + (middle.B - top.B) * k));
                }
                else
                {
                    var k = (t - 0.5) / 0.5;
                    color = Color.FromRgb((byte)(middle.R + (bottom.R - middle.R) * k),
                        (byte)(middle.G + (bottom.G - middle.G) * k), (byte)(middle.B + (bottom.B - middle.B) * k));
                }

                // 两侧淡一点，中间亮一点，做成缎带的感觉
                var shine = Math.Abs(x - (w - 1) / 2d) / (w / 2d);
                color = Color.FromRgb((byte)Math.Clamp(color.R + 18 * (1 - shine), 0, 255),
                    (byte)Math.Clamp(color.G + 16 * (1 - shine), 0, 255),
                    (byte)Math.Clamp(color.B + 20 * (1 - shine), 0, 255));
                pixels[y * w + x] = (255 << 24) | (color.R << 16) | (color.G << 8) | color.B;
            }
        }

        int[] stars = { 8, 6, 20, 11, 30, 4, 43, 9, 54, 7, 14, 20, 27, 23, 39, 19, 50, 24, 59, 15, 5, 27, 34, 28 };
        for (var i = 0; i + 1 < stars.Length; i += 2)
        {
            var idx = stars[i + 1] * w + stars[i];
            pixels[idx] = unchecked((int)0xFFFFF4FF);
        }

        var bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private void ApplyPose()
    {
        switch (_poseIndex)
        {
            case 1:
                _rightArmRotation.Angle = -145;
                _leftArmRotation.Angle = 6;
                break;
            case 2:
                _rightArmRotation.Angle = -78;
                _leftArmRotation.Angle = 78;
                break;
            default:
                _rightArmRotation.Angle = -6;
                _leftArmRotation.Angle = 6;
                break;
        }
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragged = false;
        _downPoint = _lastPoint = e.GetPosition(this);
        CaptureMouse();
        Focus();
        Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndDrag();
            return;
        }

        var current = e.GetPosition(this);
        var dx = current.X - _lastPoint.X;
        var dy = current.Y - _lastPoint.Y;
        _lastPoint = current;
        if (Math.Abs(current.X - _downPoint.X) + Math.Abs(current.Y - _downPoint.Y) > 3)
            _dragged = true;

        _yawRotation.Angle += dx * 0.55;
        _pitchRotation.Angle = Math.Clamp(_pitchRotation.Angle - dy * 0.35, -28, 28);
        e.Handled = true;
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        var wasDragged = _dragged;
        EndDrag();
        if (!wasDragged)
            Click?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (_dragging && e.LeftButton != MouseButtonState.Pressed)
            EndDrag();
    }

    private void EndDrag()
    {
        _dragging = false;
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        Cursor = Cursors.Hand;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        _cameraDistance = Math.Clamp(_cameraDistance - e.Delta * 0.03, MinCameraDistance, MaxCameraDistance);
        _camera.Position = new Point3D(0, 0, _cameraDistance);
        e.Handled = true;
    }
}
