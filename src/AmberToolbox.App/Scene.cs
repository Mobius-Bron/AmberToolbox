using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace AmberToolbox.App;

public partial class MainWindow
{
    // Controlled viewport. Measures the presentation cadence of this scene only.
    private void SceneTest()
    {
        if (_testing) return;
        var win = new Window
        {
            Title = "AmberToolbox · 3D 帧时间",
            Width = 920,
            Height = 620,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint("#111C30"),
            ResizeMode = ResizeMode.NoResize
        };
        var viewport = new Viewport3D
        {
            Camera = new PerspectiveCamera(new Point3D(0, 5, 10), new Vector3D(0, -5, -10), new Vector3D(0, 1, 0), 52)
        };
        var group = new Model3DGroup();
        group.Children.Add(new AmbientLight(Color.FromRgb(65, 74, 96)));
        group.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-3, -6, -1)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(78, 152, 201), new Vector3D(4, 1, -4)));
        var shapes = new Model3DGroup();
        var mesh = new MeshGeometry3D();
        void Face(Point3D a, Point3D b, Point3D c, Point3D d)
        {
            int n = mesh.Positions.Count;
            foreach (var p in new[] { a, b, c, d }) mesh.Positions.Add(p);
            foreach (var i in new[] { 0, 1, 2, 0, 2, 3 }) mesh.TriangleIndices.Add(n + i);
        }
        Face(new(0, 1, 0), new(0, 1, 1), new(1, 1, 1), new(1, 1, 0));
        Face(new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1));
        Face(new(0, 0, 0), new(0, 0, 1), new(0, 1, 1), new(0, 1, 0));
        Face(new(1, 0, 1), new(1, 0, 0), new(1, 1, 0), new(1, 1, 1));
        Face(new(1, 0, 0), new(0, 0, 0), new(0, 1, 0), new(1, 1, 0));
        mesh.Freeze();
        var rng = new Random(7);
        for (int x = -12; x <= 12; x++) for (int z = -12; z <= 12; z++)
        {
            var radius = Math.Sqrt(x * x + z * z);
            if (radius > 12.5) continue;
            var height = .2 + rng.NextDouble() * .7 + Math.Exp(-radius * radius / 20) * 2;
            var tf = new Transform3DGroup();
            tf.Children.Add(new ScaleTransform3D(.24, height, .24));
            tf.Children.Add(new TranslateTransform3D(x * .30 - .12, -1, z * .3 - .12));
            var face = radius < 4 ? "#FFAE35" : radius < 5 ? "#FDE4A8" : (x + z) % 4 == 0 ? "#31B5B2" : "#53769C";
            var cube = new GeometryModel3D(mesh, new DiffuseMaterial(Paint(face))) { Transform = tf };
            cube.Freeze(); shapes.Children.Add(cube);
        }
        var spin = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        shapes.Transform = new RotateTransform3D(spin); group.Children.Add(shapes);
        viewport.Children.Add(new ModelVisual3D { Content = group });
        var legend = Label("准备图形场景…", 19, true, "White");
        legend.Margin = new Thickness(22); legend.VerticalAlignment = VerticalAlignment.Top;
        var note = Label("15 秒自动停止    ·    Esc 退出    ·    WPF 呈现回调间隔，非外部游戏 FPS", 13, false, "#CCDDED");
        note.VerticalAlignment = VerticalAlignment.Bottom; note.Margin = new Thickness(22);
        var grid = new Grid(); grid.Children.Add(viewport); grid.Children.Add(legend); grid.Children.Add(note);
        win.Content = grid;
        var timer = new Stopwatch();
        var timings = new List<double>();
        double prior = 0;
        void Frame(object? sender, EventArgs args)
        {
            var ms = timer.Elapsed.TotalMilliseconds;
            if (ms - prior < 1) return;
            if (prior > 500) timings.Add(ms - prior);
            prior = ms; spin.Angle = ms * .03;
            if (timings.Count > 0 && (timings.Count % 15 == 0 || ms > 15000))
            {
                var avg = timings.Average();
                var p95 = timings.Order().ElementAt((int)((timings.Count - 1) * .95));
                legend.Text = $"{1000 / avg:0.0} FPS    ·    平均 {avg:0.0} ms    ·    P95 {p95:0.0} ms    ·    WPF Tier {RenderCapability.Tier >> 16}";
            }
            if (ms >= 15000) { CompositionTarget.Rendering -= Frame; note.Text = "测量已结束    ·    Esc 返回"; }
        }
        win.Loaded += (_, _) => { timer.Start(); CompositionTarget.Rendering += Frame; };
        win.Closed += (_, _) => CompositionTarget.Rendering -= Frame;
        win.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        win.ShowDialog();
    }
}
