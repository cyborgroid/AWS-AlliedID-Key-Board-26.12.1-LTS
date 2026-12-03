using System.Reflection;
using System.Runtime.InteropServices;

namespace AlliedKeyBoard.Native;

/// <summary>Rust 코어(liballied_core.so)의 C ABI. 문자열 반환값은 반드시 StringFree로 해제.</summary>
internal static partial class NativeMethods
{
    private const string Lib = "allied_core";

    static NativeMethods()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, Resolve);
    }

    /// <summary>앱 폴더 → ALLIED_CORE_PATH → 개발 중 core/target/release 순으로 탐색</summary>
    private static IntPtr Resolve(string name, Assembly asm, DllImportSearchPath? path)
    {
        if (name != Lib) return IntPtr.Zero;
        if (NativeLibrary.TryLoad(name, asm, path, out var h)) return h;
        var candidates = new List<string>();
        var env = Environment.GetEnvironmentVariable("ALLIED_CORE_PATH");
        if (!string.IsNullOrEmpty(env)) candidates.Add(env);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            candidates.Add(Path.Combine(dir.FullName, "core", "target", "release", "liballied_core.so"));
        foreach (var c in candidates)
            if (File.Exists(c) && NativeLibrary.TryLoad(c, out h)) return h;
        return IntPtr.Zero;
    }

    [LibraryImport(Lib, EntryPoint = "allied_string_free")]
    internal static partial void StringFree(IntPtr p);

    [LibraryImport(Lib, EntryPoint = "allied_info")]
    internal static partial IntPtr Info();

    [LibraryImport(Lib, EntryPoint = "allied_keycodes")]
    internal static partial IntPtr Keycodes();

    [LibraryImport(Lib, EntryPoint = "allied_action_label", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ActionLabel(string action);

    [LibraryImport(Lib, EntryPoint = "allied_presets")]
    internal static partial IntPtr Presets();

    [LibraryImport(Lib, EntryPoint = "allied_preset", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr Preset(string id);

    [LibraryImport(Lib, EntryPoint = "allied_export", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr Export(string layoutJson, string format);

    [LibraryImport(Lib, EntryPoint = "allied_import", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr Import(string text);

    [LibraryImport(Lib, EntryPoint = "allied_normalize", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr Normalize(string layoutJson, [MarshalAs(UnmanagedType.U1)] bool autoMatrix);

    [LibraryImport(Lib, EntryPoint = "allied_session_new")]
    internal static partial IntPtr SessionNew(double chatterMs);

    [LibraryImport(Lib, EntryPoint = "allied_session_free")]
    internal static partial void SessionFree(IntPtr s);

    [LibraryImport(Lib, EntryPoint = "allied_session_set_chatter")]
    internal static partial void SessionSetChatter(IntPtr s, double chatterMs);

    [LibraryImport(Lib, EntryPoint = "allied_session_reset")]
    internal static partial void SessionReset(IntPtr s);

    [LibraryImport(Lib, EntryPoint = "allied_session_release_all")]
    internal static partial void SessionReleaseAll(IntPtr s);

    [LibraryImport(Lib, EntryPoint = "allied_session_feed", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr SessionFeed(IntPtr s, string code, int kind, ulong tUs);

    [LibraryImport(Lib, EntryPoint = "allied_session_summary", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr SessionSummary(IntPtr s, string layoutCodesJson);

    [LibraryImport(Lib, EntryPoint = "allied_input_devices")]
    internal static partial IntPtr InputDevices();

    [LibraryImport(Lib, EntryPoint = "allied_input_start", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr InputStart(string pathsJson, [MarshalAs(UnmanagedType.U1)] bool grab);

    [LibraryImport(Lib, EntryPoint = "allied_input_poll")]
    internal static partial IntPtr InputPoll();

    [LibraryImport(Lib, EntryPoint = "allied_input_stop")]
    internal static partial void InputStop();

    /// <summary>네이티브 문자열을 읽고 즉시 해제</summary>
    internal static string Take(IntPtr p)
    {
        if (p == IntPtr.Zero) return "";
        try { return Marshal.PtrToStringUTF8(p) ?? ""; }
        finally { StringFree(p); }
    }
}
