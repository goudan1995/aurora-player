using System.Runtime.InteropServices;
using System.Text;

namespace AuroraPlayer.Sources;

/// <summary>
/// JavaScriptCore C API 的最小 P/Invoke 绑定（iOS 系统框架，无需第三方包）。
/// 只暴露音源脚本沙箱所必需的一组函数。
/// 参考：Apple JavaScriptCore Framework Reference。
/// </summary>
internal static class JavaScriptCore
{
    // .NET for iOS 中系统框架符号通过 __Internal 解析；需在 csproj 链接 JavaScriptCore.framework。
    private const string Lib = "__Internal";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint JSObjectCallAsFunctionCallback(
        nint ctx, nint function, nint thisObject,
        nuint argumentCount, nint arguments, out nint exception);

    [DllImport(Lib)]
    internal static extern nint JSGlobalContextCreate(nint globalObjectClass);

    [DllImport(Lib)]
    internal static extern void JSGlobalContextRelease(nint ctx);

    [DllImport(Lib)]
    internal static extern nint JSStringCreateWithUTF8CString(byte[] utf8);

    [DllImport(Lib)]
    internal static extern void JSStringRelease(nint str);

    [DllImport(Lib)]
    internal static extern nuint JSStringGetMaximumUTF8CStringSize(nint str);

    [DllImport(Lib)]
    internal static extern nuint JSStringGetUTF8CString(nint str, byte[] buffer, nuint bufferSize);

    [DllImport(Lib)]
    internal static extern nint JSContextGetGlobalObject(nint ctx);

    [DllImport(Lib)]
    internal static extern nint JSEvaluateScript(
        nint ctx, nint script, nint thisObject, nint sourceUrl,
        int startingLineNumber, out nint exception);

    [DllImport(Lib)]
    internal static extern nint JSObjectGetProperty(nint ctx, nint obj, nint propertyName, out nint exception);

    [DllImport(Lib)]
    internal static extern void JSObjectSetProperty(
        nint ctx, nint obj, nint propertyName, nint value, uint attributes, out nint exception);

    [DllImport(Lib)]
    internal static extern nint JSObjectMakeFunctionWithCallback(
        nint ctx, nint name, JSObjectCallAsFunctionCallback callback);

    [DllImport(Lib)]
    internal static extern nint JSValueMakeString(nint ctx, nint str);

    [DllImport(Lib)]
    internal static extern nint JSValueMakeBoolean(nint ctx, [MarshalAs(UnmanagedType.I1)] bool value);

    [DllImport(Lib)]
    internal static extern nint JSValueMakeNull(nint ctx);

    [DllImport(Lib)]
    internal static extern nint JSValueMakeUndefined(nint ctx);

    [DllImport(Lib)]
    internal static extern nint JSValueToStringCopy(nint ctx, nint value, out nint exception);

    [DllImport(Lib)]
    internal static extern bool JSValueIsUndefined(nint ctx, nint value);

    [DllImport(Lib)]
    internal static extern bool JSValueIsNull(nint ctx, nint value);

    [DllImport(Lib)]
    internal static extern nint JSValueToObject(nint ctx, nint value, out nint exception);

    [DllImport(Lib)]
    internal static extern nint JSObjectCallAsFunction(
        nint ctx, nint function, nint thisObject,
        nuint argumentCount, nint[]? arguments, out nint exception);

    // ---- 托管侧辅助：JSString <-> string ----

    internal static nint CreateJSString(string? value)
        => JSStringCreateWithUTF8CString(Encoding.UTF8.GetBytes((value ?? string.Empty) + "\0"));

    internal static string? ReadJsString(nint jsString)
    {
        if (jsString == 0) return null;
        var size = JSStringGetMaximumUTF8CStringSize(jsString);
        if (size == 0) return string.Empty;
        var buffer = new byte[(int)size];
        JSStringGetUTF8CString(jsString, buffer, size);
        var len = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, len < 0 ? buffer.Length : len);
    }

    /// <summary>把 JSValue 转成托管 string（若非 string 返回 null）。</summary>
    internal static string? ValueToString(nint ctx, nint value, out nint exception)
    {
        var strRef = JSValueToStringCopy(ctx, value, out exception);
        try
        {
            return ReadJsString(strRef);
        }
        finally
        {
            if (strRef != 0) JSStringRelease(strRef);
        }
    }

    internal static nint CreateStringValue(nint ctx, string? value)
    {
        var js = CreateJSString(value);
        try
        {
            return JSValueMakeString(ctx, js);
        }
        finally
        {
            JSStringRelease(js);
        }
    }

    internal static nint GetProperty(nint ctx, nint obj, string name)
    {
        var key = CreateJSString(name);
        try
        {
            return JSObjectGetProperty(ctx, obj, key, out _);
        }
        finally
        {
            JSStringRelease(key);
        }
    }

    internal static void SetProperty(nint ctx, nint obj, string name, nint value)
    {
        var key = CreateJSString(name);
        try
        {
            JSObjectSetProperty(ctx, obj, key, value, 0, out _);
        }
        finally
        {
            JSStringRelease(key);
        }
    }
}
