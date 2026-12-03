using System.Globalization;
using AlliedKeyBoard.Native;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace AlliedKeyBoard.App.Controls;

/// <summary>키 하나를 그리는 방법</summary>
public struct KeyPaint
{
    public string Label;
    public string? Sub;
    public bool Pressed, Tested, Selected, Capturing, Dim;
}

/// <summary>
/// 키보드 렌더러. 테스터(자동 크기, 상태 표시)와 에디터(격자, 선택·드래그·영역 선택) 모두에 사용.
/// </summary>
public sealed class KeyboardView : Control
{
    private const double Pad = 14;

    private static readonly IBrush FrameBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#1B1E26"), 0), new GradientStop(Color.Parse("#14161B"), 1) },
    };
    private static readonly IPen FramePen = new Pen(new SolidColorBrush(Color.Parse("#2A2F3A")), 1);
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)), 1);
    private static readonly IPen GridMinorPen = new Pen(new SolidColorBrush(Color.FromArgb(7, 255, 255, 255)), 1);
    private static readonly IPen SelectPen = new Pen(new SolidColorBrush(Color.Parse("#FFB547")), 2);
    private static readonly IBrush MarqueeBrush = new SolidColorBrush(Color.FromArgb(30, 79, 140, 255));
    private static readonly IPen MarqueePen = new Pen(new SolidColorBrush(Color.Parse("#4F8CFF")), 1, new DashStyle([4, 3], 0));
    private static readonly Color CapColor = Color.Parse("#383D48");
    private static readonly Color TestedColor = Color.Parse("#28654A");
    private static readonly Color PressedColor = Color.Parse("#4F8CFF");
    private static readonly Typeface MonoFace = new("DejaVu Sans Mono, monospace");

    private readonly Dictionary<string, DateTime> _flash = [];
    private readonly DispatcherTimer _anim;
    private double _u = 48;

    public IReadOnlyList<KeyModel> Keys { get; set; } = [];
    public Func<KeyModel, KeyPaint>? Painter { get; set; }
    /// <summary>true면 가용 너비에 맞춰 키 크기를 자동 조절 (테스터)</summary>
    public bool AutoFit { get; set; }
    public double Unit { get; set; } = 48;
    public double MinUnitsW { get; set; }
    public double MinUnitsH { get; set; }
    public bool ShowGrid { get; set; }
    public bool Editable { get; set; }
    public HashSet<string> Selection { get; set; } = [];
    public double EffectiveUnit => _u;

    public event Action? SelectionChanged;
    /// <summary>드래그로 키가 처음 움직이기 직전 (실행 취소 스냅숏 시점)</summary>
    public event Action? MoveStarted;
    public event Action<bool>? MoveEnded;
    public event Action? CanvasPressed;

    private sealed record DragItem(KeyModel Key, double X, double Y);
    private List<DragItem>? _drag;
    private Point _dragStart;
    private bool _moved;
    private Rect? _marquee;
    private Point _marqueeStart;
    private HashSet<string>? _marqueeBase;

    public KeyboardView()
    {
        ClipToBounds = false;
        Focusable = false;
        _anim = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) =>
        {
            if (_flash.Count == 0 && !Keys.Any(k => Painter?.Invoke(k).Capturing == true)) _anim!.Stop();
            InvalidateVisual();
        });
    }

    public void Refresh(bool layoutChanged = false)
    {
        if (layoutChanged) InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>채터링 등 경고 깜빡임</summary>
    public void Flash(string id)
    {
        _flash[id] = DateTime.UtcNow;
        _anim.Start();
    }

    public void StartAnimation() => _anim.Start();

    private (double W, double H) Units()
    {
        double w = 0, h = 0;
        foreach (var k in Keys) { w = Math.Max(w, k.X + k.W); h = Math.Max(h, k.Y + k.H); }
        return (Math.Max(w, MinUnitsW), Math.Max(h, MinUnitsH));
    }

    protected override Size MeasureOverride(Size available)
    {
        var (bw, bh) = Units();
        _u = Unit;
        if (AutoFit && !double.IsInfinity(available.Width) && bw > 0)
            _u = Math.Clamp(Math.Floor((available.Width - 2 * Pad) / bw), 22, 60);
        return new Size(Math.Max(bw, 1) * _u + 2 * Pad, Math.Max(bh, 1) * _u + 2 * Pad);
    }

    private Rect KeyRect(KeyModel k) => new(Pad + k.X * _u, Pad + k.Y * _u, k.W * _u, k.H * _u);

    private static Color Darken(Color c, double f) =>
        Color.FromArgb(c.A, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static Color TextOn(Color c) =>
        0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150 ? Color.Parse("#1A1D24") : Color.Parse("#E4E7EE");

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.DrawRectangle(FrameBrush, FramePen, bounds.Deflate(0.5), 16, 16);

        if (ShowGrid)
        {
            var (bw, bh) = Units();
            for (var i = 0; i <= bw * 4; i++)
            {
                var x = Pad + i * _u / 4;
                ctx.DrawLine(i % 4 == 0 ? GridPen : GridMinorPen, new Point(x, Pad), new Point(x, Pad + bh * _u));
            }
            for (var i = 0; i <= bh * 4; i++)
            {
                var y = Pad + i * _u / 4;
                ctx.DrawLine(i % 4 == 0 ? GridPen : GridMinorPen, new Point(Pad, y), new Point(Pad + bw * _u, y));
            }
        }

        var face = new Typeface(GetValue(TextElement.FontFamilyProperty));
        var now = DateTime.UtcNow;
        var pulse = 0.5 + 0.5 * Math.Sin(now.TimeOfDay.TotalMilliseconds / 160.0);
        var inset = _u * 0.045;
        var radius = _u * 0.12;

        foreach (var k in Keys)
        {
            var p = Painter?.Invoke(k) ?? new KeyPaint { Label = k.Label };
            var r = KeyRect(k).Deflate(inset);
            var baseColor = p.Pressed ? PressedColor : p.Tested ? TestedColor
                : k.Color != null && Color.TryParse(k.Color, out var c) ? c : CapColor;
            var lift = p.Pressed ? _u * 0.015 : _u * 0.07;
            var top = p.Pressed ? r.Translate(new Vector(0, _u * 0.04)) : r;

            // 키 옆면(그림자) → 윗면
            ctx.DrawRectangle(new SolidColorBrush(Darken(baseColor, 0.62)), null, top, radius, radius);
            var faceRect = new Rect(top.X, top.Y, top.Width, Math.Max(top.Height - lift, 1));
            var grad = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(baseColor.A, (byte)Math.Min(255, baseColor.R + 10), (byte)Math.Min(255, baseColor.G + 10), (byte)Math.Min(255, baseColor.B + 12)), 0),
                    new GradientStop(baseColor, 1),
                },
            };
            ctx.DrawRectangle(grad, null, faceRect, radius, radius);

            if (p.Pressed)
                ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 79, 140, 255)), 3), top.Inflate(1), radius + 1, radius + 1);
            if (p.Selected)
                ctx.DrawRectangle(null, SelectPen, top.Inflate(1), radius + 1, radius + 1);
            if (p.Capturing)
                ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(120 + 135 * pulse), 255, 181, 71)), 2 + 2 * pulse), top.Inflate(1.5), radius + 1, radius + 1);
            if (_flash.TryGetValue(k.Id, out var ft))
            {
                var age = (now - ft).TotalMilliseconds;
                if (age > 900) _flash.Remove(k.Id);
                else
                {
                    var a = (byte)(255 * (1 - age / 900));
                    ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(a, 255, 84, 112)), 3), top.Inflate(1.5), radius + 1, radius + 1);
                }
            }

            // 레이블
            var fg = TextOn(baseColor);
            if (p.Dim) fg = Color.FromArgb(100, fg.R, fg.G, fg.B);
            var brush = new SolidColorBrush(fg);
            var padX = _u * 0.12;
            var textRect = faceRect.Deflate(new Thickness(padX, _u * 0.07, padX, _u * 0.05));
            using (ctx.PushClip(faceRect))
            {
                var fs = _u * 0.22;
                var withSub = !string.IsNullOrEmpty(p.Sub);
                // 아래에 키코드를 표시할 때는 두 줄 레이블을 한 줄로 합쳐 겹치지 않게 함
                var lines = withSub ? [(p.Label ?? "").Replace('\n', ' ')] : (p.Label ?? "").Split('\n');
                for (var i = 0; i < Math.Min(lines.Length, 2); i++)
                {
                    if (lines[i].Length == 0) continue;
                    var t = MakeText(lines[i], face, fs, brush, textRect.Width);
                    double y = (i == 1 && !withSub) ? textRect.Bottom - t.Height : textRect.Y + i * t.Height;
                    ctx.DrawText(t, new Point(textRect.X, y));
                }
                if (withSub)
                {
                    var sub = MakeText(p.Sub!, MonoFace, _u * 0.16,
                        new SolidColorBrush(Color.FromArgb((byte)(p.Dim ? 90 : 150), fg.R, fg.G, fg.B)), textRect.Width);
                    ctx.DrawText(sub, new Point(textRect.X, textRect.Bottom - sub.Height));
                }
            }
        }

        if (_marquee is { } m) ctx.DrawRectangle(MarqueeBrush, MarqueePen, m);
    }

    private static FormattedText MakeText(string s, Typeface face, double size, IBrush brush, double maxW) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush)
        {
            MaxTextWidth = Math.Max(maxW, 1), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };

    /* ---------------- 편집: 선택 · 드래그 · 영역 선택 ---------------- */

    private KeyModel? HitTest(Point p)
    {
        for (var i = Keys.Count - 1; i >= 0; i--)
            if (KeyRect(Keys[i]).Contains(p)) return Keys[i];
        return null;
    }

    private static double Snap(double v) => Math.Round(v * 4) / 4;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!Editable || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        CanvasPressed?.Invoke();
        var pos = e.GetPosition(this);
        var hit = HitTest(pos);
        var additive = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (hit != null)
        {
            if (additive)
            {
                if (!Selection.Remove(hit.Id)) Selection.Add(hit.Id);
                SelectionChanged?.Invoke();
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (!Selection.Contains(hit.Id))
            {
                Selection.Clear();
                Selection.Add(hit.Id);
                SelectionChanged?.Invoke();
            }
            _drag = Keys.Where(k => Selection.Contains(k.Id)).Select(k => new DragItem(k, k.X, k.Y)).ToList();
            _dragStart = pos;
            _moved = false;
        }
        else
        {
            _marqueeStart = pos;
            _marqueeBase = additive ? [.. Selection] : [];
            _marquee = new Rect(pos, pos);
        }
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_drag is { Count: > 0 })
        {
            var minX = _drag.Min(d => d.X);
            var minY = _drag.Min(d => d.Y);
            var dx = Math.Max(Snap((pos.X - _dragStart.X) / _u), -minX);
            var dy = Math.Max(Snap((pos.Y - _dragStart.Y) / _u), -minY);
            var moving = dx != 0 || dy != 0;
            if (moving && !_moved) MoveStarted?.Invoke();
            _moved |= moving;
            foreach (var d in _drag) { d.Key.X = d.X + dx; d.Key.Y = d.Y + dy; }
            InvalidateVisual();
        }
        else if (_marquee != null && _marqueeBase != null)
        {
            var r = new Rect(_marqueeStart, pos).Normalize();
            _marquee = r;
            Selection.Clear();
            Selection.UnionWith(_marqueeBase);
            foreach (var k in Keys)
                if (KeyRect(k).Intersects(r)) Selection.Add(k.Id);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != null)
        {
            var moved = _moved && _drag.Any(d => d.Key.X != d.X || d.Key.Y != d.Y);
            _drag = null;
            MoveEnded?.Invoke(moved);
            if (moved) InvalidateMeasure();
        }
        else if (_marquee is { } m)
        {
            var additive = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (m.Width + m.Height < 4 && !additive) Selection.Clear();
            _marquee = null;
            _marqueeBase = null;
            SelectionChanged?.Invoke();
        }
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    public Rect? KeyBounds(string id) => Keys.FirstOrDefault(k => k.Id == id) is { } k ? KeyRect(k) : null;
}
