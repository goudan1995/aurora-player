using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace AuroraPlayer.Sources;

/// <summary>
/// 单个洛雪脚本的 JavaScriptCore 沙箱运行时。
///
/// 设计要点：
/// 1. 每个脚本一个独立 JSGlobalContextRef，脚本间隔离，不能互相访问全局。
/// 2. 注入 lx shim：on/send/request/utils/EVENT_NAMES/currentScriptInfo。
/// 3. lx.request 桥接到同步 HTTP（本实例只在后台线程使用，见 SourceManager），
///    因此脚本里的 new Promise(...request(...cb)) 会同步 resolve；
///    JavaScriptCore 在 evaluate/call 返回时自动 drain microtask，async handler 结果可同步取回。
/// 4. 全局注册表按 ctx 指针定位实例，供静态原生回调取回状态。
/// </summary>
internal sealed class LxJsRuntime : IDisposable
{
    private static readonly ConcurrentDictionary<nint, LxJsRuntime> Registry = new();

    private static readonly JavaScriptCore.JSObjectCallAsFunctionCallback RequestCallback = OnRequestCalled;
    private static readonly JavaScriptCore.JSObjectCallAsFunctionCallback CryptoCallback = OnCryptoCalled;

    private nint _ctx;
    private nint _global;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    /// <summary>供原生 request 回调注入 HTTP 响应。</summary>
    internal Func<HttpRequestSpec, Task<HttpResponseSpec>> HttpBridge { get; set; }
        = HttpBridgeDefault.SendAsync;

    /// <summary>lx.send('inited', ...) 捕获到的能力数据（原始 JSON）。</summary>
    internal string? InitedPayloadJson { get; private set; }

    /// <summary>脚本执行期间 console.log 的输出，便于诊断失效音源。</summary>
    internal List<string> Logs { get; } = new();

    public LxJsRuntime()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _ctx = JavaScriptCore.JSGlobalContextCreate(0);
        if (_ctx == 0) throw new InvalidOperationException("无法创建 JavaScriptCore 上下文。");
        _global = JavaScriptCore.JSContextGetGlobalObject(_ctx);
        Registry[_ctx] = this;

        InjectShim();
    }

    private void InjectShim()
    {
        // 把原生桥接函数挂到全局，供 shim 调用。
        var requestFn = JavaScriptCore.JSObjectMakeFunctionWithCallback(_ctx,
            JavaScriptCore.CreateJSString("__auroraRequestNative"), RequestCallback);
        JavaScriptCore.SetProperty(_ctx, _global, "__auroraRequestNative", requestFn);

        var cryptoFn = JavaScriptCore.JSObjectMakeFunctionWithCallback(_ctx,
            JavaScriptCore.CreateJSString("__auroraCryptoNative"), CryptoCallback);
        JavaScriptCore.SetProperty(_ctx, _global, "__auroraCryptoNative", cryptoFn);

        // lx 事件契约 shim。用同步 request 让 Promise 链在本轮 evaluate 内收敛。
        const string shim = """
        (function () {
          var handlers = {};
          var sent = {};
          var info = globalThis.__auroraScriptInfo || {};

          function normalizeResp(raw) {
            // raw 是 C# 传回的 JSON 字符串
            var r;
            try { r = JSON.parse(raw); } catch (e) { r = { statusCode: 0, body: '', headers: {} }; }
            return r;
          }

          var lx = {
            version: '1.0.0',
            env: 'android',
            currentScriptInfo: {
              name: info.name || '',
              description: info.description || '',
              version: info.version || '',
              author: info.author || '',
              homepage: info.homepage || '',
              rawScript: info.rawScript || ''
            },
            EVENT_NAMES: {
              inited: 'inited',
              request: 'request',
              updateAlert: 'updateAlert'
            },
            on: function (event, handler) {
              handlers[event] = handler;
            },
            send: function (event, data) {
              sent[event] = data;
              // 立刻暴露给宿主，便于初始化后读取
              try { globalThis.__auroraSent = JSON.stringify(sent); } catch (e) {}
            },
            request: function (url, options, callback) {
              var optJson = '{}';
              try { optJson = JSON.stringify(options || {}); } catch (e) {}
              var raw = globalThis.__auroraRequestNative(String(url), optJson);
              var resp = normalizeResp(raw);
              if (typeof callback === 'function') {
                // 错误优先风格：成功时 err=null，resp 含 body/headers，第三参数为 body 字符串
                callback(null, resp, resp.body);
              }
              return function () {}; // 可调用的取消句柄
            },
            utils: {
              buffer: {
                from: function (v, enc) {
                  // 简化 Buffer：{__b: base64}
                  if (v && typeof v === 'object' && '__b' in v) return { __b: v.__b };
                  if (typeof v !== 'string') v = String(v);
                  if (enc === 'base64') return { __b: v };
                  // 默认 utf8 -> base64
                  return { __b: utf8ToBase64(v) };
                },
                bufToString: function (buf, fmt) {
                  var b64 = buf && buf.__b ? buf.__b : String(buf || '');
                  return base64ToString(b64, fmt || 'utf8');
                }
              },
              crypto: {
                md5: function (str) {
                  return globalThis.__auroraCryptoNative('md5', String(str));
                },
                aesEncrypt: function (buf, mode, key, iv) {
                  var b64 = buf && buf.__b ? buf.__b : '';
                  var payload = JSON.stringify({ data: b64, mode: mode, key: key, iv: iv || '' });
                  return { __b: globalThis.__auroraCryptoNative('aesEncrypt', payload) };
                },
                aesDecrypt: function (buf, mode, key, iv) {
                  var b64 = buf && buf.__b ? buf.__b : '';
                  var payload = JSON.stringify({ data: b64, mode: mode, key: key, iv: iv || '' });
                  return { __b: globalThis.__auroraCryptoNative('aesDecrypt', payload) };
                },
                randomBytes: function (size) {
                  return globalThis.__auroraCryptoNative('randomBytes', String(size));
                },
                rsaEncrypt: function (buf, key) {
                  var b64 = buf && buf.__b ? buf.__b : '';
                  var payload = JSON.stringify({ data: b64, key: key });
                  return { __b: globalThis.__auroraCryptoNative('rsaEncrypt', payload) };
                }
              },
              zlib: {
                inflateRaw: function (buf) {
                  var b64 = buf && buf.__b ? buf.__b : '';
                  return { __b: globalThis.__auroraCryptoNative('inflateRaw', b64) };
                }
              }
            }
          };

          globalThis.lx = lx;

          // ---- 宿主调用入口 ----
          globalThis.__auroraCall = function (payloadJson) {
            var payload = JSON.parse(payloadJson);
            var handler = handlers['request'];
            globalThis.__auroraResult = undefined;
            globalThis.__auroraError = undefined;
            if (typeof handler !== 'function') {
              globalThis.__auroraError = 'NO_REQUEST_HANDLER';
              return;
            }
            try {
              var p = handler(payload);
              Promise.resolve(p).then(function (v) {
                globalThis.__auroraResult = v;
              }, function (e) {
                globalThis.__auroraError = (e && (e.message || e.stack)) || String(e);
              });
            } catch (e) {
              globalThis.__auroraError = (e && (e.message || e.stack)) || String(e);
            }
          };

          globalThis.__auroraReadResult = function () {
            var v = globalThis.__auroraResult;
            if (v === undefined) return null;
            if (typeof v === 'string') return JSON.stringify({ kind: 'string', value: v });
            return JSON.stringify({ kind: 'object', value: v });
          };

          globalThis.console = {
            log: function () {
              try {
                var args = Array.prototype.slice.call(arguments);
                globalThis.__auroraLog(JSON.stringify(args));
              } catch (e) {}
            },
            warn: function () { globalThis.console.log.apply(null, arguments); },
            error: function () { globalThis.console.log.apply(null, arguments); }
          };

          // ---- UTF-8 / base64 辅助（JS 侧） ----
          function utf8ToBase64(str) {
            var bytes = new TextEncoder().encode(str);
            var bin = '';
            for (var i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
            return btoa(bin);
          }
          function base64ToString(b64, fmt) {
            var bin = atob(b64);
            var bytes = new Uint8Array(bin.length);
            for (var i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
            if (fmt === 'hex') {
              var h = '';
              for (var j = 0; j < bytes.length; j++) h += ('0' + bytes[j].toString(16)).slice(-2);
              return h;
            }
            if (fmt === 'base64') return b64;
            return new TextDecoder().decode(bytes);
          }
        })();
        """;

        Evaluate(shim, "__lx_shim__");
    }

    /// <summary>在脚本执行前注入元数据，供 lx.currentScriptInfo 使用。</summary>
    public void SetScriptInfo(ScriptMetadata meta, string rawScript)
    {
        var info = new
        {
            name = meta.Name,
            description = meta.Description,
            version = meta.Version,
            author = meta.Author,
            homepage = meta.HomePage,
            rawScript = rawScript
        };
        var json = JsonSerializer.Serialize(info, _json);
        var expr = $"globalThis.__auroraScriptInfo = {json};";
        Evaluate(expr, "__lx_info__");
    }

    /// <summary>执行脚本正文；脚本必须同步执行完并通过 send('inited') 声明能力。</summary>
    public void ExecuteScript(string body)
    {
        Evaluate(body, "__lx_script__");

        var sent = Evaluate("globalThis.__auroraSent || '{}'", "__lx_read_sent__");
        InitedPayloadJson = JavaScriptCore.ValueToString(_ctx, sent, out _);
    }

    /// <summary>调用脚本注册的 request handler，返回其结果（string 或 JSON）。</summary>
    public string? CallHandler(string payloadJson, out string? error)
    {
        error = null;

        // 用 JSON.stringify 包一层，安全地把任意 payload 注入 JS
        var callExpr = $"globalThis.__auroraCall({ToJsStringLiteral(payloadJson)});";
        Evaluate(callExpr, "__lx_call__");

        // 主动 drain 一次 microtask：再 evaluate 一个微任务锚点
        Evaluate("Promise.resolve().then(function(){});", "__lx_drain__");

        var errVal = Evaluate("globalThis.__auroraError || null", "__lx_err__");
        error = JavaScriptCore.ValueToString(_ctx, errVal, out _);

        var resultVal = Evaluate("globalThis.__auroraReadResult()", "__lx_result__");
        return JavaScriptCore.ValueToString(_ctx, resultVal, out _);
    }

    private nint Evaluate(string script, string sourceName)
    {
        var s = JavaScriptCore.CreateJSString(script);
        var src = JavaScriptCore.CreateJSString(sourceName);
        try
        {
            var value = JavaScriptCore.JSEvaluateScript(_ctx, s, 0, src, 1, out var exception);
            if (exception != 0)
            {
                var msg = JavaScriptCore.ValueToString(_ctx, exception, out _);
                Logs.Add($"[eval:{sourceName}] {msg}");
            }
            return value;
        }
        finally
        {
            JavaScriptCore.JSStringRelease(s);
            JavaScriptCore.JSStringRelease(src);
        }
    }

    private static string ToJsStringLiteral(string value)
        => JsonSerializer.Serialize(value);

    // ---- 原生回调：lx.request ----

    private static nint OnRequestCalled(nint ctx, nint function, nint thisObject,
        nuint argumentCount, nint arguments, out nint exception)
    {
        exception = 0;
        if (!Registry.TryGetValue(ctx, out var self)) return JavaScriptCore.JSValueMakeNull(ctx);
        if (argumentCount < 2) return JavaScriptCore.JSValueMakeNull(ctx);

        var args = ReadArguments(ctx, arguments, (int)argumentCount);
        var url = JavaScriptCore.ValueToString(ctx, args[0], out _) ?? string.Empty;
        var optionsJson = JavaScriptCore.ValueToString(ctx, args[1], out _) ?? "{}";

        var spec = JsonSerializer.Deserialize<HttpRequestSpec>(optionsJson, self._json) ?? new HttpRequestSpec();
        spec.Url = url;

        HttpResponseSpec resp;
        try
        {
            // 原生回调运行在脚本求值线程（已在后台线程），同步等待 HTTP 完成。
            resp = self.HttpBridge(spec).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            resp = new HttpResponseSpec { StatusCode = 0, Body = string.Empty, Error = ex.Message };
        }

        var respJson = JsonSerializer.Serialize(resp, self._json);
        return JavaScriptCore.CreateStringValue(ctx, respJson);
    }

    // ---- 原生回调：lx.utils.crypto ----

    private static nint OnCryptoCalled(nint ctx, nint function, nint thisObject,
        nuint argumentCount, nint arguments, out nint exception)
    {
        exception = 0;
        if (!Registry.TryGetValue(ctx, out var self) || argumentCount < 2)
            return JavaScriptCore.CreateStringValue(ctx, string.Empty);

        var args = ReadArguments(ctx, arguments, (int)argumentCount);
        var op = JavaScriptCore.ValueToString(ctx, args[0], out _) ?? string.Empty;
        var payload = JavaScriptCore.ValueToString(ctx, args[1], out _) ?? string.Empty;

        string result;
        try
        {
            result = op switch
            {
                "md5" => CryptoBridge.Md5(payload),
                "aesEncrypt" => CryptoBridge.Aes(payload, decrypt: false),
                "aesDecrypt" => CryptoBridge.Aes(payload, decrypt: true),
                "randomBytes" => CryptoBridge.RandomBytes(int.TryParse(payload, out var n) ? n : 16),
                "rsaEncrypt" => CryptoBridge.RsaEncrypt(payload),
                "inflateRaw" => CryptoBridge.InflateRaw(payload),
                _ => string.Empty
            };
        }
        catch (Exception ex)
        {
            self.Logs.Add($"[crypto:{op}] {ex.Message}");
            result = string.Empty;
        }

        return JavaScriptCore.CreateStringValue(ctx, result);
    }

    private static nint[] ReadArguments(nint ctx, nint argumentsPtr, int count)
    {
        var result = new nint[count];
        if (argumentsPtr == 0) return result;
        for (var i = 0; i < count; i++)
            result[i] = Marshal.ReadIntPtr(argumentsPtr, i * IntPtr.Size);
        return result;
    }

    public void Dispose()
    {
        if (_ctx != 0)
        {
            Registry.TryRemove(_ctx, out _);
            JavaScriptCore.JSGlobalContextRelease(_ctx);
            _ctx = 0;
            _global = 0;
        }
        _http.Dispose();
    }
}
