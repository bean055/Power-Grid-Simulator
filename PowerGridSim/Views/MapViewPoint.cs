using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PowerGridSim.Models;
using PowerGridSim.ViewModels;
using System;
using System.Globalization;

namespace PowerGridSim.Views;

public class MapViewpoint : Control 
{
    // 16:9 world. 400 px = 1 mile
    public const double WorldW = 9600, WorldH = 5400;
    public const double PxPerMile = 400;
    static readonly double[] RingMiles = { 1, 2, 5, 10 };
    const double MaxZoom = 6.0;

    static readonly IBrush WorldBrush = new SolidColorBrush(Color.Parse("#282A36"));
    static readonly IPen GridPenBase = new Pen(new SolidColorBrush(Color.Parse("#323644")), 1);

    double _zoom = 0.25;
    Vector _pan;
    bool _panning, _initialised;
    Point _panStartMouse;
    Vector _panStart;
    Vector _moveOffset;
    bool _moving;
    MapNode? _moveNode;

    private MainViewModel? vm;
    
    public event Action<MapNode>? NodeMoved;

    double MinZoom => Math.Max(0.01, Math.Min(Bounds.Width / WorldW, Bounds.Height / WorldH));

    public static readonly StyledProperty<PowerGridBlueprint?> BlueprintProperty =
    AvaloniaProperty.Register<MapViewpoint, PowerGridBlueprint?>(nameof(Blueprint));

    public static readonly StyledProperty<MapNode?> SelectedNodeProperty =
    AvaloniaProperty.Register<MapViewpoint, MapNode?>(nameof(SelectedNode),
        defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public MapNode? SelectedNode
    {
        get => GetValue(SelectedNodeProperty);
        set => SetValue(SelectedNodeProperty, value);
    }

    public PowerGridBlueprint? Blueprint
    {
        get => GetValue(BlueprintProperty);
        set => SetValue(BlueprintProperty, value);
    }

    static MapViewpoint()
    {
        AffectsRender<MapViewpoint>(BlueprintProperty, SelectedNodeProperty);
        ClipToBoundsProperty.OverrideDefaultValue<MapViewpoint>(true);
    }

    public Point ScreenToWorld(Point s) => new((s.X - _pan.X) / _zoom, (s.Y - _pan.Y) / _zoom);
    public Point WorldToScreen(Point w) => new(w.X * _zoom + _pan.X, w.Y * _zoom + _pan.Y);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (vm != null)
            vm.RedrawRequested -= OnRedrawRequested;

        vm = DataContext as MainViewModel;

        if (vm != null)
            vm.RedrawRequested += OnRedrawRequested;
    }

    private void OnRedrawRequested(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }

    //  input 
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        var mouseScreen = e.GetPosition(this);
        var mouseWorld = ScreenToWorld(mouseScreen);

        if (props.IsMiddleButtonPressed)
        {
            _panning = true;
            _panStartMouse = e.GetPosition(this);
            _panStart = _pan;
            e.Pointer.Capture(this);
            Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            SelectedNode = HitTest(ScreenToWorld(e.GetPosition(this)));
            if (SelectedNode != null)
            {
                _moving = true;
                _moveNode = SelectedNode;
                _moveOffset = new Vector(_moveNode.X - mouseWorld.X, _moveNode.Y - mouseWorld.Y);
                e.Pointer.Capture(this);
                e.Handled = true;
            }
        }
        else if (props.IsLeftButtonPressed)
        {
            var node = HitTest(mouseWorld);
            if (node != null)
            {
                SelectedNode = node;
                SelectedCable = null;
            }
            else
            {
                var cable = HitTestCable(mouseWorld);
                SelectedCable = cable;
                SelectedNode = null;
            }
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var mouseScreen = e.GetPosition(this);

        if (_panning)
        {
            _pan = _panStart + (mouseScreen - _panStartMouse);
            ClampPan();
            InvalidateVisual();
        }
        else if (_moving && _moveNode != null)
        {
            var mouseWorld = ScreenToWorld(mouseScreen);

            _moveNode.X = mouseWorld.X + _moveOffset.X;
            _moveNode.Y = mouseWorld.Y + _moveOffset.Y;

            NodeMoved?.Invoke(_moveNode);

            InvalidateVisual();
            e.Handled = true;
        }
        else
        {
            var world = ScreenToWorld(mouseScreen);
            var node = HitTest(world);
            var cable = node == null ? HitTestCable(world) : null;

            Cursor = (node != null || cable != null) ? HandCursor : Cursor.Default;
            if (cable != _hoverCable) { _hoverCable = cable; InvalidateVisual(); }
        }
    }
    protected override void OnPointerExited(PointerEventArgs e)
    {
        if (_hoverCable != null) { _hoverCable = null; InvalidateVisual(); }
        if (!_panning) Cursor = Cursor.Default;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_panning && !_moving) return;

        if (_moving && _moveNode != null)
            NodeMoved?.Invoke(_moveNode);   

        _panning = false;
        _moving = false;
        _moveNode = null;
        e.Pointer.Capture(null);
        Cursor = Cursor.Default;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var mouse = e.GetPosition(this);
        double newZoom = Math.Clamp(_zoom * Math.Pow(1.1, e.Delta.Y), MinZoom, MaxZoom);
        double k = newZoom / _zoom;
        _pan = new Vector(mouse.X - (mouse.X - _pan.X) * k, mouse.Y - (mouse.Y - _pan.Y) * k);
        _zoom = newZoom;
        ClampPan();
        InvalidateVisual();
        e.Handled = true;
    }

    MapNode? HitTest(Point world)
    {
        if (Blueprint == null) return null;
        double reach = Math.Max(15, 10 / _zoom);
        MapNode? best = null;
        double bestSq = reach * reach;
        foreach (var n in Blueprint.Nodes)
        {
            double dx = n.X - world.X, dy = n.Y - world.Y;
            double sq = dx * dx + dy * dy;
            if (sq <= bestSq) { bestSq = sq; best = n; }
        }
        return best;
    }
    GridCable? HitTestCable(Point world)
    {
        if (Blueprint == null) return null;
        double reach = Math.Max(8, 6 / _zoom);
        double bestSq = reach * reach;
        GridCable? best = null;
        var index = Blueprint.BuildNodeIndex();

        foreach (var c in Blueprint.Cables)
        {
            if (!index.TryGetValue(c.FromNodeId, out int a) || !index.TryGetValue(c.ToNodeId, out int b)) continue;
            var from = Blueprint.Nodes[a]; var to = Blueprint.Nodes[b];

            double dx = to.X - from.X, dy = to.Y - from.Y;
            double lenSq = dx * dx + dy * dy;
            double t = lenSq > 0 ? Math.Clamp(((world.X - from.X) * dx + (world.Y - from.Y) * dy) / lenSq, 0, 1) : 0;
            double px = from.X + t * dx - world.X, py = from.Y + t * dy - world.Y;
            double sq = px * px + py * py;
            if (sq <= bestSq) { bestSq = sq; best = c; }
        }
        return best;
    }

    void ClampPan()
    {
        double sw = WorldW * _zoom, sh = WorldH * _zoom;
        double x = sw <= Bounds.Width ? (Bounds.Width - sw) / 2 : Math.Clamp(_pan.X, Bounds.Width - sw, 0);
        double y = sh <= Bounds.Height ? (Bounds.Height - sh) / 2 : Math.Clamp(_pan.Y, Bounds.Height - sh, 0);
        _pan = new Vector(x, y);
    }

    void Initialise()
    {
        _zoom = Math.Clamp(0.25, MinZoom, MaxZoom);
        _pan = new Vector(Bounds.Width / 2 - WorldW / 2 * _zoom, Bounds.Height / 2 - WorldH / 2 * _zoom);
        _initialised = true;
    }

    public static readonly StyledProperty<GridCable?> SelectedCableProperty =
    AvaloniaProperty.Register<MapViewpoint, GridCable?>(nameof(SelectedCable),
        defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public GridCable? SelectedCable
    {
        get => GetValue(SelectedCableProperty);
        set => SetValue(SelectedCableProperty, value);
    }

    GridCable? _hoverCable;
    static readonly Cursor HandCursor = new(StandardCursorType.Hand);



    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 1 || Bounds.Height < 1) return;

        ctx.DrawRectangle(WorldBrush, null, new Rect(Bounds.Size));

        if (!_initialised) Initialise();
        _zoom = Math.Max(_zoom, MinZoom);
        ClampPan();

        double cx = WorldW / 2, cy = WorldH / 2;

        using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_pan.X, _pan.Y)))
        using (ctx.PushClip(new Rect(0, 0, WorldW, WorldH)))
        {
            var grid = new Pen(new SolidColorBrush(Color.Parse("#323644")), 1 / _zoom);
            for (double x = 0; x <= WorldW; x += 200) ctx.DrawLine(grid, new Point(x, 0), new Point(x, WorldH));
            for (double y = 0; y <= WorldH; y += 200) ctx.DrawLine(grid, new Point(0, y), new Point(WorldW, y));

            var ringPen = new Pen(new SolidColorBrush(Color.Parse("#6B7089")), 1.5 / _zoom,
                                  new DashStyle(new[] { 6.0, 4.0 }, 0));
            var typeface = new Typeface("Biome, monospace");
            foreach (double miles in RingMiles)
            {
                double r = miles * PxPerMile;
                ctx.DrawEllipse(null, ringPen, new Point(cx, cy), r, r);

                var label = new FormattedText($"{miles:0} mi", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, typeface, 12 / _zoom,
                    new SolidColorBrush(Color.Parse("#9AA0B8")));
                ctx.DrawText(label, new Point(cx + r + 4 / _zoom, cy - 14 / _zoom));
            }

            //CABLES
            if (Blueprint != null)
            {
                foreach (var cable in Blueprint.Cables)
                {
                    var fromNode = Blueprint.Nodes.Find(n => n.Id == cable.FromNodeId);
                    var toNode = Blueprint.Nodes.Find(n => n.Id == cable.ToNodeId);
                    if (fromNode == null || toNode == null) continue;
                    if (cable.Type == NodeCableType.TransmissionLine)
                    {
                        IPen pen =
                            cable == SelectedCable ? new Pen(Brushes.Yellow, 4 / _zoom) :
                            cable == _hoverCable ? new Pen(new SolidColorBrush(Color.Parse("#7F8110")), 3 / _zoom) :
                                                     new Pen(new SolidColorBrush(Color.Parse("#7A7B41")), 2 / _zoom);
                        ctx.DrawLine(pen, new Point(fromNode.X, fromNode.Y), new Point(toNode.X, toNode.Y));
                    }
                    else
                    {
                        IPen pen =
                            cable == SelectedCable ? new Pen(Brushes.Yellow, 4 / _zoom) :
                            cable == _hoverCable ? new Pen(new SolidColorBrush(Color.Parse("#82CBAA")), 3 / _zoom) :
                                                     new Pen(new SolidColorBrush(Color.Parse("#7BA08F")), 2 / _zoom);
                        ctx.DrawLine(pen, new Point(fromNode.X, fromNode.Y), new Point(toNode.X, toNode.Y));
                    }

                        
                }
            }
            // NODES
            if (Blueprint != null)
                foreach (var n in Blueprint.Nodes)
                {
                    IBrush backgroundBrush = n switch
                    {
                        GeneratorNode => new SolidColorBrush(Color.Parse("#FFC40C")),
                        SubstationNode => new SolidColorBrush(Color.Parse("#03C03C")),
                        ConsumerNode => new SolidColorBrush(Color.Parse("#B53389")),
                        FeederPillarNode => new SolidColorBrush(Color.Parse("#00BFFF")),
                        _ => new SolidColorBrush(Color.Parse("#FFFFFF")),
                    };
                    if (!(n is FeederPillarNode))
                    {
                        ctx.DrawRectangle(
                            backgroundBrush,
                            new Pen(Brushes.White, 1),
                            new Rect(n.X - 20, n.Y - 20, 40, 40)
                        );
                    }else
                    {
                        ctx.DrawEllipse(
                            backgroundBrush,
                            new Pen(Brushes.White, 1),
                            new Point(n.X, n.Y),
                            10,
                            10
                        );
                    }
                    
                    var icon = GetIcon(GetNodeIconName(n));
                    if (icon != null && !(n is FeederPillarNode))
                    {
                        ctx.DrawImage(icon, new Rect(n.X - 17, n.Y - 17, 35, 35));
                    }
                    else if (icon != null && n is FeederPillarNode)
                    {
                        ctx.DrawImage(icon, new Rect(n.X - 7, n.Y - 7, 14, 14));
                    }

                    if (!string.IsNullOrEmpty(n.Name))
                    {
                        var nodeText = new FormattedText(
                            n.Name,
                            System.Globalization.CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight,
                            typeface,
                            10,
                            Brushes.LightGray
                        );
                        var textPosition = new Point(
                            n.X - (nodeText.Width / 2),
                            n.Y + 24
                        );
                        ctx.DrawText(nodeText, textPosition);
                    }
                }
                if (SelectedNode != null)
                            ctx.DrawEllipse(null, new Pen(Brushes.Yellow, 2 / _zoom),
                                            new Point(SelectedNode.X, SelectedNode.Y), 42, 42);
        }
        
    }
    static readonly Dictionary<string, Bitmap?> IconCache = new();

    static Bitmap? GetIcon(string name)
    {
        if (IconCache.TryGetValue(name, out var cached)) return cached;
        var uri = new Uri($"avares://PowerGridSim/Assets/Images/{name}");
        var bmp = AssetLoader.Exists(uri) ? new Bitmap(AssetLoader.Open(uri)) : null;
        return IconCache[name] = bmp;
    }
    private string GetNodeIconName(MapNode node)
    {
        return node switch
        {
            GeneratorNode genNode => genNode.GeneratorType switch
            {
                GeneratorType.PowerPlant => "PowerPlant-icon.png",
                GeneratorType.AlternativeGeneration => "Solar-icon.png",
                GeneratorType.HVDC_Link => "HVDC-icon.png",
                _ => "PowerPlant-icon.png"
            },

            SubstationNode subNode => subNode.SubstationType switch
            {
                SubstationType.TransmissionSubstation => "TransmissionSS-icon.png",
                SubstationType.GridSupplyPoint => "GridSupplyPoint-icon.png",
                SubstationType.DistributionSubstation => "DistributionSS-icon.png",
                _ => "DistributionSS-icon.png"
            },

            ConsumerNode conNode => conNode.ConsumerType switch
            {
                ConsumerType.Industrial => "Industrial-icon.png",
                ConsumerType.Commercial => "Commercial-icon.png",
                ConsumerType.Residential => "Residential-icon.png",
                _ => "Residential-icon.png"
            },
            FeederPillarNode feeder => feeder.FeederType switch
            {
                FeederPillarType.Regular => "FeederPillar-icon.png",
                FeederPillarType.Industrial => "FeederPillar-icon.png",
                _ => "FeederPillar-icon.png"
            },

        };
    }
}
