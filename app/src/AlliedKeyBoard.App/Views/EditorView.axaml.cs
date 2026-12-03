using AlliedKeyBoard.App.Controls;
using AlliedKeyBoard.Cloud;
using AlliedKeyBoard.Native;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AlliedKeyBoard.App.Views;

/// <summary>레이아웃/키맵 에디터. 변환·정규화는 Rust 코어, 화면과 편집은 C#.</summary>
public partial class EditorView : UserControl
{
    private static readonly string StorePath = Path.Combine(AwsSettings.ConfigDir, $"editor-layout.v{AppServices.Info.FormatVersion}.json");
    private static readonly string[] Swatches = ["#3B404C", "#5B6170", "#C9CED8", "#4F8CFF", "#2FBF71", "#FFB547", "#FF5470", "#7B5CFF"];

    private LayoutModel _layout;
    private readonly HashSet<string> _sel = [];
    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private readonly List<PresetInfo> _presets = AlliedCore.Presets();
    private readonly List<string> _allActions;
    private int _layer;
    private string? _capture;
    private bool _chain;
    private bool _active;
    private TopLevel? _top;

    public EditorView()
    {
        InitializeComponent();
        _layout = Load() ?? AlliedCore.Preset("full104");
        _allActions = AlliedCore.Keycodes.Palette.SelectMany(c => c.Items)
            .Concat(AlliedCore.Keycodes.Codes.Select(c => c.Kc)).Distinct().ToList();

        AppServices.EditorLayout = () => _layout;
        AppServices.OpenInEditor = (layout, source) =>
        {
            Replace(layout);
            AppServices.SwitchTab?.Invoke("editor");
            AppServices.Toast?.Invoke($"{source}에서 키 {layout.Keys.Count}개를 불러왔습니다", false);
        };

        foreach (var p in _presets) PresetBox.Items.Add(p.Name);
        PresetBox.SelectedIndex = 0;
        LoadPresetBtn.Click += async (_, _) => await LoadPresetAsync();
        AddBtn.Click += (_, _) => AddKey();
        DupBtn.Click += (_, _) => Duplicate();
        DelBtn.Click += (_, _) => RemoveSelected();
        UndoBtn.Click += (_, _) => Undo();
        RedoBtn.Click += (_, _) => Redo();
        MatrixBtn.Click += (_, _) =>
        {
            Mutate(() => _layout = AlliedCore.Normalize(_layout, autoMatrix: true).Layout);
            AppServices.Toast?.Invoke("행·열 순서대로 매트릭스 위치를 지정했습니다", false);
        };
        ZoomInBtn.Click += (_, _) => Zoom(6);
        ZoomOutBtn.Click += (_, _) => Zoom(-6);
        ImportBtn.Click += async (_, _) => await ImportAsync();
        foreach (var mi in new[] { ExpJson, ExpKle, ExpKeymap, ExpQmk })
            mi.Click += async (s, _) => await ExportAsync((string)((MenuItem)s!).Tag!);
        S3SaveBtn.Click += async (_, _) => await SaveToS3Async();
        TestBtn.Click += (_, _) =>
        {
            AppServices.SwitchTab?.Invoke("tester");
            (TopLevel.GetTopLevel(this) as MainWindow)?.Tester.UseEditorLayout();
        };
        PalSearch.TextChanged += (_, _) => RenderPalette();

        Board.Selection = _sel;
        Board.Unit = 48;
        Board.Painter = Paint;
        Board.SelectionChanged += () => { RenderProps(); UpdateButtons(); Board.Refresh(); };
        Board.MoveStarted += PushUndo;
        Board.MoveEnded += moved => { if (moved) Changed(rebuildProps: true); };
        Board.CanvasPressed += () => { if (_capture != null) StopCapture(); Focus(); };
        Focusable = true;

        RenderLayerBar();
        RenderPalette();
        Render();
        RenderProps();
        UpdateButtons();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    public void SetActive(bool active)
    {
        _active = active;
        if (!active && _capture != null) StopCapture();
    }

    /* ---------------- 저장 · 실행 취소 ---------------- */

    private static LayoutModel? Load()
    {
        try
        {
            if (File.Exists(StorePath)) return AlliedCore.Normalize(LayoutModel.FromJson(File.ReadAllText(StorePath))).Layout;
        }
        catch { /* 손상된 저장값 무시 */ }
        return null;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AwsSettings.ConfigDir);
            File.WriteAllText(StorePath, _layout.ToJson());
        }
        catch { /* 디스크 오류는 무시 */ }
    }

    private void PushUndo()
    {
        _undo.Add(_layout.ToJson());
        if (_undo.Count > 200) _undo.RemoveAt(0);
        _redo.Clear();
    }

    /// <summary>현재 레이아웃 객체를 바꾸면 테스터·AWS 화면도 같은 객체를 보게 됨</summary>
    private void SetLayout(LayoutModel l)
    {
        _layout = l;
        Board.Keys = _layout.Keys;
    }

    private void Changed(bool rebuildProps = true)
    {
        Save();
        Render();
        if (rebuildProps) RenderProps();
        UpdateButtons();
    }

    private void Mutate(Action fn, bool rebuildProps = true)
    {
        PushUndo();
        fn();
        Board.Keys = _layout.Keys;
        Changed(rebuildProps);
    }

    private void Replace(LayoutModel l)
    {
        PushUndo();
        SetLayout(l);
        _sel.Clear();
        Changed();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Add(_layout.ToJson());
        SetLayout(LayoutModel.FromJson(_undo[^1]));
        _undo.RemoveAt(_undo.Count - 1);
        _sel.IntersectWith(_layout.Keys.Select(k => k.Id));
        Changed();
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Add(_layout.ToJson());
        SetLayout(LayoutModel.FromJson(_redo[^1]));
        _redo.RemoveAt(_redo.Count - 1);
        _sel.IntersectWith(_layout.Keys.Select(k => k.Id));
        Changed();
    }

    private void UpdateButtons()
    {
        UndoBtn.IsEnabled = _undo.Count > 0;
        RedoBtn.IsEnabled = _redo.Count > 0;
        DupBtn.IsEnabled = DelBtn.IsEnabled = _sel.Count > 0;
    }

    private List<KeyModel> Selected() => _layout.Keys.Where(k => _sel.Contains(k.Id)).ToList();

    /* ---------------- 렌더링 ---------------- */

    private KeyPaint Paint(KeyModel k)
    {
        var a = _layer < k.Actions.Count ? k.Actions[_layer] : "";
        var p = new KeyPaint { Selected = _sel.Contains(k.Id), Capturing = _capture == k.Id };
        if (_layer == 0) { p.Label = k.Label; p.Sub = a; }
        else if (a is "" or "KC_TRNS") { p.Label = k.Label; p.Sub = "▽"; p.Dim = true; }
        else { p.Label = AlliedCore.ActionLabel(a); p.Sub = a; }
        return p;
    }

    private void Render()
    {
        double w = 0, h = 0;
        foreach (var k in _layout.Keys) { w = Math.Max(w, k.X + k.W); h = Math.Max(h, k.Y + k.H); }
        Board.Keys = _layout.Keys;
        Board.MinUnitsW = Math.Max(w + 1, 12);
        Board.MinUnitsH = Math.Max(h + 1.5, 5);
        Board.Refresh(layoutChanged: true);
        ZoomText.Text = $"{Math.Round(Board.Unit / 48 * 100)}%";
        RenderLayerBar();
    }

    private void Zoom(int d)
    {
        Board.Unit = Math.Clamp(Board.Unit + d, 24, 96);
        Render();
    }

    private void RenderLayerBar()
    {
        LayerBar.Children.Clear();
        for (var l = 0; l < AppServices.Info.Layers; l++)
        {
            var layer = l;
            var n = l == 0 ? _layout.Keys.Count : _layout.Keys.Count(k => l < k.Actions.Count && k.Actions[l] is not ("" or "KC_TRNS"));
            var b = new ToggleButton { Content = $"레이어 {l}{(l == 0 ? " · 기본" : "")}  ({n})", IsChecked = l == _layer, Classes = { "layer" } };
            b.Click += (_, _) => { _layer = layer; Render(); RenderProps(); };
            LayerBar.Children.Add(b);
        }
        LayerBar.Children.Add(new TextBlock
        {
            Text = _layer == 0 ? "키 아래 작은 글씨는 펌웨어 키코드입니다" : "▽ = 투명 (아래 레이어 동작 사용)",
            Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
        });
    }

    /* ---------------- 편집 동작 ---------------- */

    private async Task LoadPresetAsync()
    {
        var p = _presets[Math.Max(0, PresetBox.SelectedIndex)];
        if (TopLevel.GetTopLevel(this) is Window w &&
            !await Dialogs.ConfirmAsync(w, "프리셋 불러오기", $"현재 레이아웃을 \"{p.Name}\"(으)로 바꿀까요?\n(실행 취소로 되돌릴 수 있습니다)"))
            return;
        Replace(AlliedCore.Preset(p.Id));
    }

    private void AddKey()
    {
        Mutate(() =>
        {
            var s = Selected();
            double x = 0, y = 0;
            if (s.Count > 0)
            {
                var last = s.OrderBy(k => k.Y).ThenBy(k => k.X).Last();
                (x, y) = (last.X + last.W, last.Y);
            }
            else if (_layout.Keys.Count > 0)
            {
                y = Math.Round((_layout.Keys.Max(k => k.Y + k.H) + 0.25) * 4) / 4;
            }
            var k = new KeyModel { Id = KeyModel.NewId(), X = x, Y = y, Actions = ["KC_NO", "KC_TRNS", "KC_TRNS", "KC_TRNS"] };
            _layout.Keys.Add(k);
            _sel.Clear();
            _sel.Add(k.Id);
        });
    }

    private void Duplicate()
    {
        var s = Selected();
        if (s.Count == 0) return;
        Mutate(() =>
        {
            var dy = s.Max(k => k.Y + k.H) - s.Min(k => k.Y);
            var copies = s.Select(k => { var c = k.Clone(); c.Id = KeyModel.NewId(); c.Y += dy; c.Matrix = null; return c; }).ToList();
            _layout.Keys.AddRange(copies);
            _sel.Clear();
            _sel.UnionWith(copies.Select(c => c.Id));
        });
    }

    private void RemoveSelected()
    {
        if (_sel.Count == 0) return;
        Mutate(() =>
        {
            _layout.Keys.RemoveAll(k => _sel.Contains(k.Id));
            _sel.Clear();
        });
    }

    private void Nudge(double dx, double dy)
    {
        var s = Selected();
        if (s.Count == 0) return;
        dx = Math.Max(dx, -s.Min(k => k.X));
        dy = Math.Max(dy, -s.Min(k => k.Y));
        if (dx == 0 && dy == 0) return;
        Mutate(() => s.ForEach(k => { k.X = Math.Round((k.X + dx) * 4) / 4; k.Y = Math.Round((k.Y + dy) * 4) / 4; }), rebuildProps: true);
    }

    private List<KeyModel> ReadingOrder()
    {
        var order = AlliedCore.Normalize(_layout).ReadingOrder;
        return order.Select(i => _layout.Keys[i]).ToList();
    }

    private KeyModel? SelectNext(string id)
    {
        var order = ReadingOrder();
        var i = order.FindIndex(k => k.Id == id);
        if (i < 0 || i + 1 >= order.Count) return null;
        var next = order[i + 1];
        _sel.Clear();
        _sel.Add(next.Id);
        if (Board.KeyBounds(next.Id) is { } r) Board.BringIntoView(r);
        Board.Refresh();
        RenderProps();
        UpdateButtons();
        return next;
    }

    private void AssignAction(string a)
    {
        var s = Selected();
        if (s.Count == 0) { AppServices.Toast?.Invoke("먼저 키를 선택하세요", false); return; }
        Mutate(() => s.ForEach(k => SetAction(k, _layer, a)));
        if (s.Count == 1) SelectNext(s[0].Id);
    }

    private static void SetAction(KeyModel k, int layer, string a)
    {
        while (k.Actions.Count <= layer) k.Actions.Add(k.Actions.Count == 0 ? "KC_NO" : "KC_TRNS");
        k.Actions[layer] = a.Trim();
    }

    /* ---------------- 물리 키로 code 지정 ---------------- */

    private void StartCapture(string id)
    {
        _capture = id;
        _sel.Clear();
        _sel.Add(id);
        Board.StartAnimation();
        Board.Refresh();
        RenderProps();
        Focus();
    }

    private void StopCapture()
    {
        _capture = null;
        Board.Refresh();
        RenderProps();
    }

    private void DoCapture(KeyEventArgs e)
    {
        var k = _layout.Keys.FirstOrDefault(x => x.Id == _capture);
        if (k == null) { StopCapture(); return; }
        var code = AppServices.ToCode(e.PhysicalKey, e.Key);
        Mutate(() =>
        {
            k.Code = code;
            if (AlliedCore.Keycodes.ByCode.TryGetValue(code, out var ci))
            {
                k.Label = ci.Label;
                SetAction(k, 0, ci.Kc);
            }
        });
        if (_chain)
        {
            var next = SelectNext(k.Id);
            if (next != null) { StartCapture(next.Id); return; }
            AppServices.Toast?.Invoke("마지막 키까지 지정했습니다", false);
        }
        else AppServices.Toast?.Invoke($"{code} 지정됨", false);
        StopCapture();
    }

    /* ---------------- 단축키 ---------------- */

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (!_active) return;
        if (_capture != null) { e.Handled = true; DoCapture(e); return; }
        if (AppServices.IsTyping(_top)) return;
        var ctrl = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var pk = e.PhysicalKey;
        void Done() => e.Handled = true;
        if (ctrl && pk == PhysicalKey.Z) { Done(); if ((e.KeyModifiers & KeyModifiers.Shift) != 0) Redo(); else Undo(); return; }
        if (ctrl && pk == PhysicalKey.Y) { Done(); Redo(); return; }
        if (ctrl && pk == PhysicalKey.D) { Done(); Duplicate(); return; }
        if (ctrl && pk == PhysicalKey.A)
        {
            Done();
            _sel.Clear();
            _sel.UnionWith(_layout.Keys.Select(k => k.Id));
            Board.Refresh(); RenderProps(); UpdateButtons();
            return;
        }
        if (e.Key is Key.Delete or Key.Back) { if (_sel.Count > 0) { Done(); RemoveSelected(); } return; }
        if (e.Key == Key.Escape) { _sel.Clear(); Board.Refresh(); RenderProps(); UpdateButtons(); return; }
        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 1.0 : 0.25;
        (double, double)? dir = e.Key switch
        {
            Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => null,
        };
        if (dir is { } d && _sel.Count > 0) { Done(); Nudge(d.Item1, d.Item2); }
    }

    /* ---------------- 속성 패널 ---------------- */

    private static TextBlock Label(string t) => new() { Text = t, Classes = { "fieldLabel" } };

    private static TextBox Text(string? value, Action<string> commit, string? watermark = null, bool multiline = false)
    {
        var tb = new TextBox { Text = value ?? "", Watermark = watermark, AcceptsReturn = multiline, MinHeight = multiline ? 54 : 0 };
        var last = tb.Text;
        void Commit() { if (tb.Text != last) { last = tb.Text; commit(tb.Text ?? ""); } }
        tb.LostFocus += (_, _) => Commit();
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter && !multiline) { Commit(); e.Handled = true; } };
        return tb;
    }

    private static NumericUpDown Number(double? value, double step, double min, Action<double?> commit, string? watermark = null)
    {
        var n = new NumericUpDown
        {
            Value = value is { } v ? (decimal)v : null, Increment = (decimal)step, Minimum = (decimal)min, Maximum = 999,
            FormatString = step < 1 ? "0.##" : "0", Watermark = watermark, MinWidth = 0,
        };
        n.ValueChanged += (_, e) => commit(e.NewValue is { } d ? (double)d : null);
        return n;
    }

    private AutoCompleteBox ActionBox(string value, Action<string> commit)
    {
        var box = new AutoCompleteBox
        {
            Text = value, ItemsSource = _allActions, FilterMode = AutoCompleteFilterMode.ContainsOrdinal,
            MinimumPrefixLength = 1, FontFamily = (FontFamily)this.FindResource("MonoFont")!,
        };
        var last = value;
        void Commit() { var t = box.Text ?? ""; if (t != last) { last = t; commit(t); } }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        return box;
    }

    private static Grid Row(params Control[] cells)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", cells.Select(_ => "*"))) };
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            cells[i].Margin = new Thickness(i == 0 ? 0 : 3, 0, i == cells.Length - 1 ? 0 : 3, 0);
            g.Children.Add(cells[i]);
        }
        return g;
    }

    private static StackPanel Field(string label, Control c) => new() { Children = { Label(label), c } };

    private WrapPanel ColorRow(List<KeyModel> keys)
    {
        var wrap = new WrapPanel();
        foreach (var hex in Swatches)
        {
            var b = new Button
            {
                Width = 26, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4),
                Background = new SolidColorBrush(Color.Parse(hex)), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
            };
            ToolTip.SetTip(b, hex);
            b.Click += (_, _) => Mutate(() => keys.ForEach(k => k.Color = hex), rebuildProps: false);
            wrap.Children.Add(b);
        }
        var reset = new Button { Content = "기본색", Height = 26, Padding = new Thickness(8, 0), Margin = new Thickness(0, 0, 4, 4) };
        reset.Click += (_, _) => Mutate(() => keys.ForEach(k => k.Color = null), rebuildProps: false);
        wrap.Children.Add(reset);
        return wrap;
    }

    private void RenderProps()
    {
        var p = PropsPanel.Children;
        p.Clear();
        var s = Selected();
        if (s.Count == 0)
        {
            p.Add(new TextBlock { Text = "레이아웃", Classes = { "h3" } });
            p.Add(Field("이름", Text(_layout.Name, v => Mutate(() => _layout.Name = v.Trim().Length > 0 ? v.Trim() : "이름 없는 레이아웃", false))));
            p.Add(new TextBlock { Text = $"키 {_layout.Keys.Count}개 · 레이어 {AppServices.Info.Layers}개 · 자동 저장됨", Classes = { "muted" }, FontSize = 12, Margin = new Thickness(0, 6) });
            p.Add(new TextBlock { Text = "사용법", Classes = { "h4" } });
            p.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Classes = { "muted" }, LineHeight = 20,
                Text = "· 클릭: 선택 / Shift·Ctrl+클릭: 여러 개 / 빈 곳 드래그: 영역 선택\n" +
                       "· 드래그: 이동 (0.25u) / 방향키 0.25u / Shift+방향키 1u\n" +
                       "· Ctrl+D 복제 · Delete 삭제 · Ctrl+A 전체 선택 · Esc 해제\n" +
                       "· Ctrl+Z 실행 취소 · Ctrl+Y 다시 실행\n" +
                       "· 팔레트를 누르면 선택한 키의 현재 레이어에 지정되고 다음 키로 넘어갑니다.",
            });
            return;
        }

        if (s.Count == 1)
        {
            var k = s[0];
            var capturing = _capture == k.Id;
            p.Add(new TextBlock { Text = "키 속성", Classes = { "h3" } });
            p.Add(Field("레이블 (줄바꿈 = 위/아래 글자)", Text(k.Label, v => Mutate(() => k.Label = v, false), multiline: true)));
            p.Add(Row(
                Field("X", Number(k.X, 0.25, 0, v => { if (v is { } x) Mutate(() => k.X = x, false); })),
                Field("Y", Number(k.Y, 0.25, 0, v => { if (v is { } y) Mutate(() => k.Y = y, false); })),
                Field("너비", Number(k.W, 0.25, 0.25, v => { if (v is { } w) Mutate(() => k.W = w, false); })),
                Field("높이", Number(k.H, 0.25, 0.25, v => { if (v is { } h) Mutate(() => k.H = h, false); }))));

            var codeBox = Text(k.Code, v => Mutate(() => k.Code = v.Trim(), false), "예: KeyA");
            var capBtn = new Button { Content = capturing ? "취소" : "키 눌러 지정", Margin = new Thickness(6, 0, 0, 0) };
            capBtn.Classes.Add(capturing ? "warn" : "primary");
            capBtn.Click += (_, _) => { if (capturing) StopCapture(); else StartCapture(k.Id); };
            var codeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(capBtn, 1);
            codeRow.Children.Add(codeBox);
            codeRow.Children.Add(capBtn);
            p.Add(Field("물리 키 코드 (테스터 연동)", codeRow));
            if (capturing)
                p.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(30, 255, 181, 71)), BorderBrush = (IBrush)this.FindResource("WarnBrush")!,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8), Margin = new Thickness(0, 6, 0, 0),
                    Child = new TextBlock { Text = "⌨ 지정할 물리 키를 누르세요…", Foreground = (IBrush)this.FindResource("WarnBrush")! },
                });
            var chain = new CheckBox { Content = "지정 후 다음 키로 연속 진행", IsChecked = _chain, Margin = new Thickness(0, 6, 0, 0) };
            chain.IsCheckedChanged += (_, _) => _chain = chain.IsChecked == true;
            p.Add(chain);

            var m = k.Matrix ?? [null, null];
            void SetM(int i, double? v) => Mutate(() =>
            {
                var mm = k.Matrix is { Length: 2 } ? (int?[])k.Matrix.Clone() : [null, null];
                mm[i] = v is { } d ? (int)d : null;
                k.Matrix = mm[0] == null && mm[1] == null ? null : mm;
            }, false);
            p.Add(Row(
                Field("매트릭스 행", Number(m[0], 1, 0, v => SetM(0, v), "자동")),
                Field("매트릭스 열", Number(m[1], 1, 0, v => SetM(1, v), "자동"))));
            p.Add(Field("키캡 색상", ColorRow(s)));

            p.Add(new TextBlock { Text = "레이어별 키코드", Classes = { "h4" } });
            for (var l = 0; l < AppServices.Info.Layers; l++)
            {
                var layer = l;
                var lbl = new TextBlock
                {
                    Text = $"L{l}", Width = 28, VerticalAlignment = VerticalAlignment.Center,
                    FontFamily = (FontFamily)this.FindResource("MonoFont")!,
                    Foreground = l == _layer ? (IBrush)this.FindResource("AccentBrush")! : (IBrush)this.FindResource("MutedBrush")!,
                    FontWeight = l == _layer ? FontWeight.Bold : FontWeight.Normal,
                };
                var box = ActionBox(l < k.Actions.Count ? k.Actions[l] : "", v => Mutate(() => SetAction(k, layer, v), false));
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                DockPanel.SetDock(lbl, Dock.Left);
                row.Children.Add(lbl);
                row.Children.Add(box);
                p.Add(row);
            }
            return;
        }

        p.Add(new TextBlock { Text = $"{s.Count}개 키 선택됨", Classes = { "h3" } });
        double? Same(Func<KeyModel, double> f) => s.All(k => f(k) == f(s[0])) ? f(s[0]) : null;
        p.Add(Row(
            Field("너비", Number(Same(k => k.W), 0.25, 0.25, v => { if (v is { } w) Mutate(() => s.ForEach(k => k.W = w), false); }, "여러 값")),
            Field("높이", Number(Same(k => k.H), 0.25, 0.25, v => { if (v is { } h) Mutate(() => s.ForEach(k => k.H = h), false); }, "여러 값"))));
        p.Add(Field("키캡 색상", ColorRow(s)));
        var acts = s.Select(k => _layer < k.Actions.Count ? k.Actions[_layer] : "").Distinct().ToList();
        p.Add(Field($"레이어 {_layer} 키코드 (모두 적용)", ActionBox(acts.Count == 1 ? acts[0] : "", v => Mutate(() => s.ForEach(k => SetAction(k, _layer, v)), false))));
        p.Add(new TextBlock { Text = "드래그나 방향키로 함께 이동할 수 있습니다.", Classes = { "muted" }, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) });
    }

    /* ---------------- 팔레트 ---------------- */

    private void RenderPalette()
    {
        var q = (PalSearch.Text ?? "").Trim();
        var desc = AlliedCore.Keycodes.ActionDesc;
        PalettePanel.Children.Clear();
        foreach (var cat in AlliedCore.Keycodes.Palette)
        {
            var items = cat.Items.Where(a => q.Length == 0 ||
                new[] { a, AlliedCore.ActionLabel(a), desc.GetValueOrDefault(a, ""), cat.Name }
                    .Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
            if (items.Count == 0) continue;
            PalettePanel.Children.Add(new TextBlock { Text = cat.Name, Classes = { "fieldLabel" } });
            var wrap = new WrapPanel();
            foreach (var a in items)
            {
                var b = new Button { Content = AlliedCore.ActionLabel(a), Classes = { "pal" } };
                ToolTip.SetTip(b, desc.TryGetValue(a, out var d) ? $"{a} — {d}" : a);
                b.Click += (_, _) => AssignAction(a);
                wrap.Children.Add(b);
            }
            PalettePanel.Children.Add(wrap);
        }
        if (PalettePanel.Children.Count == 0)
            PalettePanel.Children.Add(new TextBlock { Text = "검색 결과가 없습니다. 속성 칸에 직접 입력할 수도 있습니다.", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap });
    }

    /* ---------------- 가져오기 · 내보내기 · S3 ---------------- */

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        await Dialogs.ShowTextAsync(w, "레이아웃 가져오기",
            "이 프로그램(또는 웹 버전)에서 내보낸 JSON, keyboard-layout-editor.com의 Raw data를 붙여넣거나 파일을 선택하세요.",
            "", false,
            new Dialogs.DialogButton("파일 선택…", async (box, dlg) =>
            {
                var t = await Dialogs.OpenTextFileAsync(dlg, "레이아웃 파일 열기");
                if (t != null) box.Text = t;
            }),
            new Dialogs.DialogButton("가져오기", (box, dlg) =>
            {
                var r = AlliedCore.Import(box.Text ?? "");
                if (!r.Ok || r.Layout == null)
                {
                    AppServices.Toast?.Invoke("가져오기 실패: " + r.Error, true);
                    return Task.CompletedTask;
                }
                Replace(r.Layout);
                dlg.Close();
                AppServices.Toast?.Invoke($"키 {r.Layout.Keys.Count}개를 가져왔습니다" + (r.Warnings.Count > 0 ? " · " + string.Join(" · ", r.Warnings) : ""), false);
                return Task.CompletedTask;
            }, Primary: true));
    }

    private async Task ExportAsync(string format)
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        var r = AlliedCore.Export(_layout, format);
        if (!r.Ok) { AppServices.Toast?.Invoke("내보내기 실패: " + r.Error, true); return; }
        var baseName = string.Concat(_layout.Name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        var (file, note) = format switch
        {
            "json" => ($"{baseName}.json", $"이 프로그램과 웹 버전에서 다시 불러올 수 있는 전체 데이터입니다 (LTS 저장 형식 v{AppServices.Info.FormatVersion})."),
            "kle" => ($"{baseName}.kle.txt", "keyboard-layout-editor.com → Raw data 탭에 그대로 붙여넣으세요."),
            "keymap" => ("keymap.c", "QMK의 keyboards/<이름>/keymaps/default/keymap.c 로 사용하세요. 키 순서는 keyboard.json과 같습니다."),
            _ => ("keyboard.json", "QMK keyboard.json 초안입니다. matrix_pins, processor, bootloader 등은 실제 보드에 맞게 채워야 합니다."
                + (r.Warnings.Count > 0 ? "  ⚠ " + string.Join(", ", r.Warnings) : "")
                + (_layout.Keys.Any(k => k.Matrix is not [not null, not null]) ? "  (매트릭스가 빈 키는 행·열 순서로 자동 지정됨)" : "")),
        };
        await Dialogs.ShowTextAsync(w, "내보내기 — " + file, note, r.Text, true,
            new Dialogs.DialogButton("클립보드에 복사", async (box, dlg) =>
            {
                if (dlg.Clipboard != null) await dlg.Clipboard.SetTextAsync(box.Text);
                AppServices.Toast?.Invoke("클립보드에 복사했습니다", false);
            }),
            new Dialogs.DialogButton("파일로 저장", async (box, dlg) =>
            {
                if (await Dialogs.SaveTextFileAsync(dlg, file, box.Text ?? ""))
                    AppServices.Toast?.Invoke(file + " 저장", false);
            }, Primary: true));
    }

    private async Task SaveToS3Async()
    {
        if (!AppServices.Settings.IsConfigured)
        {
            AppServices.Toast?.Invoke("AWS 클라우드 탭에서 S3 버킷과 DynamoDB 테이블을 먼저 설정하세요", true);
            AppServices.SwitchTab?.Invoke("cloud");
            return;
        }
        S3SaveBtn.IsEnabled = false;
        try
        {
            var json = AlliedCore.Export(_layout, "json").Text;
            var key = await AppServices.Cloud.UploadLayoutAsync(_layout.Name, json, AppServices.VersionText);
            AppServices.Toast?.Invoke($"S3에 저장했습니다: s3://{AppServices.Settings.BucketName}/{key}", false);
        }
        catch (Exception ex)
        {
            AppServices.Toast?.Invoke("S3 저장 실패: " + ex.Message, true);
        }
        finally
        {
            S3SaveBtn.IsEnabled = true;
        }
    }
}
