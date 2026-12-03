using AlliedKeyBoard.Native;
using Avalonia.Controls;
using Avalonia.Input;

namespace AlliedKeyBoard.App;

/// <summary>
/// "Allied": 테스터·에디터 화면이 함께 쓰는 상태.
/// 레이아웃 데이터는 에디터가 소유하고, 테스터가 같은 객체를 참조합니다.
/// </summary>
public static class AppServices
{
    public static readonly (string App, string Version, string Channel, int FormatVersion, int Layers) Info = AlliedCore.Info();
    public static string VersionText => $"{Info.Version} {Info.Channel}";

    /// <summary>설정·자동 저장 위치 (~/.config/aws-allied-key-board)</summary>
    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "aws-allied-key-board");

    /// <summary>검사 결과 등 데이터 위치 (~/.local/share/aws-allied-key-board)</summary>
    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "aws-allied-key-board");

    /// <summary>에디터의 현재 레이아웃 (에디터가 설정)</summary>
    public static Func<LayoutModel>? EditorLayout { get; set; }
    public static Action<string>? SwitchTab { get; set; }
    public static Action<string, bool>? Toast { get; set; }

    public static void Shutdown() => HardwareInput.Stop();

    /// <summary>TextBox 등 글자 입력 중인지 (단축키·키 테스트를 가로채지 않기 위함)</summary>
    public static bool IsTyping(TopLevel? top)
    {
        var f = top?.FocusManager?.GetFocusedElement();
        return f is TextBox or AutoCompleteBox or NumericUpDown
            || (f is Avalonia.Visual v && v.FindAncestorOfType<TextBox>() != null);
    }

    /// <summary>Avalonia PhysicalKey → W3C UI Events code (Rust 코어·웹 버전과 같은 이름)</summary>
    public static string ToCode(PhysicalKey pk, Key key)
    {
        if (pk == PhysicalKey.None) return key == Key.None ? "Unidentified" : "Key:" + key;
        var n = pk.ToString();
        if (n.Length == 1 && char.IsLetter(n[0])) return "Key" + n;
        if (n.StartsWith("NumPad", StringComparison.Ordinal)) return "Numpad" + n[6..];
        return n;
    }

    public static ulong NowUs() => (ulong)(System.Diagnostics.Stopwatch.GetTimestamp() * 1_000_000.0 / System.Diagnostics.Stopwatch.Frequency);
}

internal static class VisualExt
{
    public static T? FindAncestorOfType<T>(this Avalonia.Visual v) where T : class
    {
        for (var p = v.GetVisualParentSafe(); p != null; p = p.GetVisualParentSafe())
            if (p is T t) return t;
        return null;
    }

    private static Avalonia.Visual? GetVisualParentSafe(this Avalonia.Visual v) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualParent(v);
}
