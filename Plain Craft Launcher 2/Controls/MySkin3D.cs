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
    private readonly Dictionary<string, GeometryModel3D> _outerParts = new();
    private bool _outerVisible = true;
    private readonly AxisAngleRotation3D _yawRotation = new(new Vector3D(0, 1, 0), 0d);
    private readonly AxisAngleRotation3D _pitchRotation = new(new Vector3D(1, 0, 0), 0d);
    private readonly AxisAngleRotation3D _rightArmRotation = new(new Vector3D(0, 0, 1), -6d);
    private readonly AxisAngleRotation3D _leftArmRotation = new(new Vector3D(0, 0, 1), 6d);
    private readonly ImageBrush _skinBrush = new()
    {
        Stretch = Stretch.Fill,
        ViewboxUnits = BrushMappingMode.Absolute,
        ViewportUnits = BrushMappingMode.Absolute
    };
    private readonly DiffuseMaterial _skinMaterial;
    private readonly ImageBrush _capeBrush = new()
    {
        Stretch = Stretch.Fill,
        ViewboxUnits = BrushMappingMode.Absolute,
        ViewportUnits = BrushMappingMode.Absolute
    };
    private readonly DiffuseMaterial _capeMaterial;
    private readonly GeometryModel3D _capeModel = new();

    private static bool _activeCapeLoaded;
    private static string? _activeCapeAlias;
    private static Rect _capeViewbox;
    private BitmapSource? _skin;
    private bool _hasSkin;
    private bool _hasCape;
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
        RenderOptions.SetBitmapScalingMode(_skinBrush, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetBitmapScalingMode(_capeBrush, BitmapScalingMode.NearestNeighbor);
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
        // 真实披风由 SetCape(alias) 决定；未选披风时不显示假披风。
        _capeModel.Geometry = BuildCapeMesh();
        _capeModel.Material = _capeMaterial;
        _capeModel.BackMaterial = _capeMaterial;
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
        UpdateCapePresence();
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

    public bool ShowOuter
    {
        get => _outerVisible;
        set
        {
            if (_outerVisible == value) return;
            _outerVisible = value;
            UpdateOuterPresence();
        }
    }

    private void UpdateOuterPresence()
    {
        foreach (var outer in _outerParts.Values)
        {
            bool on = _outerVisible && _hasSkin && outer.Geometry is not null;
            outer.Material = on ? _skinMaterial : null;
            outer.BackMaterial = null;
        }
    }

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
            foreach (var outer in _outerParts.Values)
            {
                outer.Material = null;
                outer.BackMaterial = null;
            }
            UpdateCapePresence();
            return;
        }

        double width = skin!.PixelWidth;
        double height = skin.PixelHeight;
        var legacy = height < 64;
        var scale = width / 64d;
        // ImageBrush 使用绝对坐标映射，mesh 的 UV 直接使用贴图像素坐标。
        _skinBrush.Viewbox = new Rect(0, 0, width, height);
        _skinBrush.Viewport = new Rect(0, 0, width, height);

        SetPartGeometry("Head", 8, 8, 8, scale,
            new UvRect(8, 8, 8, 8), new UvRect(24, 8, 8, 8), new UvRect(0, 8, 8, 8),
            new UvRect(16, 8, 8, 8), new UvRect(8, 0, 8, 8), new UvRect(16, 0, 8, 8));
        SetPartGeometry("Body", 8, 12, 4, scale,
            new UvRect(20, 20, 8, 12), new UvRect(32, 20, 8, 12), new UvRect(16, 20, 4, 12),
            new UvRect(28, 20, 4, 12), new UvRect(20, 16, 8, 4), new UvRect(28, 16, 8, 4));
        SetPartGeometry("RightArm", 4, 12, 4, scale,
            new UvRect(44, 20, 4, 12), new UvRect(52, 20, 4, 12), new UvRect(40, 20, 4, 12),
            new UvRect(48, 20, 4, 12), new UvRect(44, 16, 4, 4), new UvRect(48, 16, 4, 4));
        SetPartGeometry("LeftArm", 4, 12, 4, scale,
            legacy ? new UvRect(44, 20, 4, 12) : new UvRect(36, 52, 4, 12),
            legacy ? new UvRect(52, 20, 4, 12) : new UvRect(44, 52, 4, 12),
            legacy ? new UvRect(40, 20, 4, 12) : new UvRect(32, 52, 4, 12),
            legacy ? new UvRect(48, 20, 4, 12) : new UvRect(40, 52, 4, 12),
            legacy ? new UvRect(44, 16, 4, 4) : new UvRect(36, 48, 4, 4),
            legacy ? new UvRect(48, 16, 4, 4) : new UvRect(40, 48, 4, 4));
        SetPartGeometry("RightLeg", 4, 12, 4, scale,
            new UvRect(4, 20, 4, 12), new UvRect(12, 20, 4, 12), new UvRect(0, 20, 4, 12),
            new UvRect(8, 20, 4, 12), new UvRect(4, 16, 4, 4), new UvRect(8, 16, 4, 4));
        SetPartGeometry("LeftLeg", 4, 12, 4, scale,
            legacy ? new UvRect(4, 20, 4, 12) : new UvRect(20, 52, 4, 12),
            legacy ? new UvRect(12, 20, 4, 12) : new UvRect(28, 52, 4, 12),
            legacy ? new UvRect(0, 20, 4, 12) : new UvRect(16, 52, 4, 12),
            legacy ? new UvRect(8, 20, 4, 12) : new UvRect(24, 52, 4, 12),
            legacy ? new UvRect(4, 16, 4, 4) : new UvRect(20, 48, 4, 4),
            legacy ? new UvRect(8, 16, 4, 4) : new UvRect(24, 48, 4, 4));

        // 外套层（overlay）：头层在旧版皮肤里也有，其余层只在 64 高皮肤中存在。
        SetOuterGeometry("Head", 8, 8, 8, 0.5, scale,
            new UvRect(40, 8, 8, 8), new UvRect(56, 8, 8, 8), new UvRect(32, 8, 8, 8),
            new UvRect(48, 8, 8, 8), new UvRect(40, 0, 8, 8), new UvRect(48, 0, 8, 8));
        if (!legacy)
        {
            SetOuterGeometry("Body", 8, 12, 4, 0.25, scale,
                new UvRect(20, 36, 8, 12), new UvRect(32, 36, 8, 12), new UvRect(16, 36, 4, 12),
                new UvRect(28, 36, 4, 12), new UvRect(20, 32, 8, 4), new UvRect(28, 32, 8, 4));
            SetOuterGeometry("RightArm", 4, 12, 4, 0.25, scale,
                new UvRect(44, 36, 4, 12), new UvRect(52, 36, 4, 12), new UvRect(40, 36, 4, 12),
                new UvRect(48, 36, 4, 12), new UvRect(44, 32, 4, 4), new UvRect(48, 32, 4, 4));
            SetOuterGeometry("LeftArm", 4, 12, 4, 0.25, scale,
                new UvRect(52, 52, 4, 12), new UvRect(60, 52, 4, 12), new UvRect(48, 52, 4, 12),
                new UvRect(56, 52, 4, 12), new UvRect(52, 48, 4, 4), new UvRect(56, 48, 4, 4));
            SetOuterGeometry("RightLeg", 4, 12, 4, 0.25, scale,
                new UvRect(4, 36, 4, 12), new UvRect(12, 36, 4, 12), new UvRect(0, 36, 4, 12),
                new UvRect(8, 36, 4, 12), new UvRect(4, 32, 4, 4), new UvRect(8, 32, 4, 4));
            SetOuterGeometry("LeftLeg", 4, 12, 4, 0.25, scale,
                new UvRect(4, 52, 4, 12), new UvRect(12, 52, 4, 12), new UvRect(0, 52, 4, 12),
                new UvRect(8, 52, 4, 12), new UvRect(4, 48, 4, 4), new UvRect(8, 48, 4, 4));
        }
        else
        {
            foreach (var key in _outerParts.Keys.Where(k => k != "Head").ToArray())
            {
                _outerParts[key].Material = null;
                _outerParts[key].BackMaterial = null;
                _outerParts[key].Geometry = null;
            }
        }

        UpdateOuterPresence();
        UpdateCapePresence();
    }

    private void AddPart(string key, Vector3D pivot, AxisAngleRotation3D? limbRotation = null)
    {
        var model = new GeometryModel3D();
        var transform = CreatePartTransform(pivot, limbRotation, 0d);
        model.Transform = transform;
        _parts[key] = model;
        _character.Children.Add(model);

        var outer = new GeometryModel3D();
        var inflate = key == "Head" ? 0.5d : 0.25d;
        outer.Transform = CreatePartTransform(pivot, limbRotation, inflate);
        _outerParts[key] = outer;
        _character.Children.Add(outer);
    }

    private static Transform3D CreatePartTransform(Vector3D pivot, AxisAngleRotation3D? limbRotation, double yOffset)
    {
        var transform = new Transform3DGroup();
        if (limbRotation is not null)
            transform.Children.Add(new RotateTransform3D(limbRotation));
        transform.Children.Add(new TranslateTransform3D(pivot.X, pivot.Y + yOffset, pivot.Z));
        return transform;
    }

    private void SetPartGeometry(string key, double w, double h, double d, double scale,
        UvRect front, UvRect back, UvRect right, UvRect left, UvRect top, UvRect bottom)
    {
        _parts[key].Geometry = BuildBoxMesh(w, h, d, scale, front, back, right, left, top, bottom);
    }

    private void SetOuterGeometry(string key, double w, double h, double d, double inflate, double scale,
        UvRect front, UvRect back, UvRect right, UvRect left, UvRect top, UvRect bottom)
    {
        var outer = _outerParts[key];
        outer.Geometry = BuildBoxMesh(w + inflate * 2, h + inflate * 2, d + inflate * 2, scale,
            front, back, right, left, top, bottom);
        outer.Material = _hasSkin && _outerVisible ? _skinMaterial : null;
        outer.BackMaterial = null;
    }

    private static MeshGeometry3D BuildBoxMesh(double width, double height, double depth, double scale,
        UvRect front, UvRect back, UvRect right, UvRect left, UvRect top, UvRect bottom)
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
            // ImageBrush 的 Viewbox/Viewport 用绝对坐标，UV 即贴图像素坐标。
            var u0 = uv.X * scale;
            var u1 = (uv.X + uv.W) * scale;
            var v0 = uv.Y * scale;
            var v1 = (uv.Y + uv.H) * scale;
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
        // 披风正面 UV 使用 10x16 像素坐标，与 SetCape 的 Viewbox/Viewport 对齐。
        mesh.TextureCoordinates.Add(new Point(0, 16));
        mesh.TextureCoordinates.Add(new Point(10, 16));
        mesh.TextureCoordinates.Add(new Point(10, 0));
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
        var shouldShow = _capeVisible && _hasSkin && _hasCape;
        var attached = _character.Children.Contains(_capeModel);
        if (shouldShow && !attached)
            _character.Children.Add(_capeModel);
        else if (!shouldShow && attached)
            _character.Children.Remove(_capeModel);
    }

    public static string? ActiveCapeAlias => _activeCapeAlias;

    public static event Action<string?>? ActiveCapeChanged;

    public static void SetActiveCape(string? alias)
    {
        alias = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
        _activeCapeAlias = alias;
        _activeCapeLoaded = true;
        try
        {
            var folder = Path.Combine(ModBase.pathTemp, "Cache", "Capes");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "active.txt"), alias ?? "");
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Skin3D] 保存当前披风失败", ModBase.LogLevel.Debug);
        }

        ActiveCapeChanged?.Invoke(alias);
    }

    /// <summary>从已登录档案的 ProfileJson 或本地记忆文件同步当前生效的披风别名。</summary>
    public static void SyncActiveCape()
    {
        try
        {
            if (ModLaunch.mcLoginMsLoader.State == ModBase.LoadState.Finished &&
                !string.IsNullOrWhiteSpace(ModLaunch.mcLoginMsLoader.output.ProfileJson))
            {
                var root = ModBase.GetJson(ModLaunch.mcLoginMsLoader.output.ProfileJson);
                if (root is System.Text.Json.Nodes.JsonObject obj && obj["capes"] is System.Text.Json.Nodes.JsonArray capes)
                {
                    string? active = null;
                    foreach (var item in capes)
                    {
                        var state = item?["state"]?.ToString();
                        if (state is not null && state.Equals("ACTIVE", StringComparison.OrdinalIgnoreCase))
                        {
                            active = item?["alias"]?.ToString();
                            break;
                        }
                    }
                    if (!string.Equals(active, _activeCapeAlias, StringComparison.Ordinal))
                    {
                        _activeCapeAlias = active;
                        ActiveCapeChanged?.Invoke(active);
                    }
                    _activeCapeLoaded = true;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Skin3D] 从档案读取披风失败", ModBase.LogLevel.Debug);
        }

        if (_activeCapeLoaded) return;
        _activeCapeLoaded = true;
        try
        {
            var file = Path.Combine(ModBase.pathTemp, "Cache", "Capes", "active.txt");
            if (File.Exists(file))
            {
                var text = File.ReadAllText(file).Trim();
                _activeCapeAlias = text.Length == 0 ? null : text;
            }
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Skin3D] 读取当前披风记忆失败", ModBase.LogLevel.Debug);
        }
    }

    /// <summary>设置当前显示的披风；alias 为空或缓存不存在时不显示披风。</summary>
    public void SetCape(string? alias)
    {
        var bitmap = LoadCapeBitmap(alias);
        if (bitmap is null)
        {
            _capeBrush.ImageSource = null;
            _hasCape = false;
            UpdateCapePresence();
            return;
        }

        _capeBrush.ImageSource = bitmap;
        _capeBrush.Viewbox = _capeViewbox;
        _capeBrush.Viewport = new Rect(0, 0, 10, 16);
        _hasCape = true;
        UpdateCapePresence();
    }

    private static BitmapSource? LoadCapeBitmap(string? alias)
    {
        if (string.IsNullOrWhiteSpace(alias)) return null;
        try
        {
            var folder = Path.Combine(ModBase.pathTemp, "Cache", "Capes");
            var frontFile = Path.Combine(folder, alias + "-front.png");
            var fullFile = Path.Combine(folder, alias + ".png");
            string? file = null;
            if (File.Exists(frontFile))
            {
                file = frontFile;
                _capeViewbox = new Rect(0, 1, 10, 16);
            }
            else if (File.Exists(fullFile))
            {
                file = fullFile;
                _capeViewbox = new Rect(1, 1, 10, 16);
            }
            if (file is null) return null;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(file, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, "[Skin3D] 读取披风贴图失败: " + alias, ModBase.LogLevel.Debug);
            return null;
        }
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