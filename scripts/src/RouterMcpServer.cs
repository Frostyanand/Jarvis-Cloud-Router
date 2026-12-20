using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CloudRouterMcp
{
    internal static class JsonUtil
    {
        private static JavaScriptSerializer CreateSer()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = 64 * 1024 * 1024;
            return js;
        }

        public static Dictionary<string, object> ParseDict(string json)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json)) return null;
                return CreateSer().DeserializeObject(json) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        public static string Serialize(object o)
        {
            return CreateSer().Serialize(o);
        }

        public static string Str(Dictionary<string, object> d, string k, string def = "")
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
            return Convert.ToString(d[k]);
        }

        public static int Int(Dictionary<string, object> d, string k, int def = 0)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
            try { return Convert.ToInt32(d[k]); } catch { return def; }
        }

        public static bool Bool(Dictionary<string, object> d, string k, bool def = false)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
            try
            {
                if (d[k] is bool) return (bool)d[k];
                return string.Equals(Convert.ToString(d[k]), "true", StringComparison.OrdinalIgnoreCase);
            }
            catch { return def; }
        }

        public static object[] Arr(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return null;
            if (d[k] is object[]) return (object[])d[k];
            if (d[k] is ArrayList) return ((ArrayList)d[k]).ToArray();
            return null;
        }

        public static Dictionary<string, object> Dict(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return null;
            return d[k] as Dictionary<string, object>;
        }
    }

    internal sealed class Program
    {
        private static string _modRoot = "";
        private static string _overrideBuiltinUrl = "";
        private static string _overrideFreeUrl = "";
        private static readonly object _writeLock = new object();

        static int Main(string[] args)
        {
            ServicePointManager.Expect100Continue = false;
            string exeDir = Path.GetDirectoryName(typeof(Program).Assembly.Location) ?? Environment.CurrentDirectory;
            _modRoot = Path.GetFullPath(Path.Combine(exeDir, ".."));

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--router-root" && i + 1 < args.Length) _modRoot = Path.GetFullPath(args[++i]);
                else if (args[i] == "--builtin-url" && i + 1 < args.Length) _overrideBuiltinUrl = args[++i].TrimEnd('/');
                else if (args[i] == "--freellmapi-url" && i + 1 < args.Length) _overrideFreeUrl = args[++i].TrimEnd('/');
            }

            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                HandleRpcLine(line);
            }
            return 0;
        }

        private static void WriteRpc(object payload)
        {
            string json = JsonUtil.Serialize(payload);
            lock (_writeLock)
            {
                Console.Out.WriteLine(json);
                Console.Out.Flush();
            }
        }

        private static void WriteRpcResult(object id, object result)
        {
            WriteRpc(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } });
        }

        private static void WriteRpcError(object id, int code, string msg)
        {
            WriteRpc(new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "error", new Dictionary<string, object> { { "code", code }, { "message", msg } } }
            });
        }

        private static void HandleRpcLine(string line)
        {
            var req = JsonUtil.ParseDict(line);
            if (req == null) return;
            object id = req.ContainsKey("id") ? req["id"] : null;
            string method = JsonUtil.Str(req, "method", "");
            var parms = JsonUtil.Dict(req, "params") ?? new Dictionary<string, object>();

            if (method == "notifications/initialized" || method == "initialized") return;
            if (id == null) return;

            try
            {
                if (method == "initialize")
                {
                    string pv = JsonUtil.Str(parms, "protocolVersion", "2024-11-05");
                    WriteRpcResult(id, new Dictionary<string, object>
                    {
                        { "protocolVersion", pv },
                        { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object>() } } },
                        { "serverInfo", new Dictionary<string, object> { { "name", "jarvis-cloud-router-mcp" }, { "version", "2.0.0" } } }
                    });
                    return;
                }
                if (method == "ping")
                {
                    WriteRpcResult(id, new Dictionary<string, object>());
                    return;
                }
                if (method == "tools/list")
                {
                    WriteRpcResult(id, new Dictionary<string, object> { { "tools", BuildToolList() } });
                    return;
                }
                if (method == "tools/call")
                {
                    string toolName = JsonUtil.Str(parms, "name", "").Trim();
                    var args = JsonUtil.Dict(parms, "arguments") ?? new Dictionary<string, object>();
                    WriteRpcResult(id, ExecuteToolCall(toolName, args));
                    return;
                }
                WriteRpcError(id, -32601, "Method not found: " + method);
            }
            catch (Exception ex)
            {
                WriteRpcError(id, -32000, ex.Message);
            }
        }

        private static string HttpRequest(string url, string method, string jsonBody, string bearerToken, int timeoutMs, out int status)
        {
            status = 0;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.Proxy = null;
                req.Accept = "application/json";
                if (!string.IsNullOrWhiteSpace(bearerToken))
                    req.Headers["Authorization"] = "Bearer " + bearerToken;
                if (jsonBody != null)
                {
                    byte[] b = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentType = "application/json; charset=utf-8";
                    req.ContentLength = b.Length;
                    using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                if (wex.Response is HttpWebResponse)
                {
                    using (var r = (HttpWebResponse)wex.Response)
                    using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    {
                        status = (int)r.StatusCode;
                        return sr.ReadToEnd();
                    }
                }
                return wex.Message;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private static bool ProbeOk(string url, string bearer)
        {
            int st;
            HttpRequest(url, "GET", null, bearer, 1200, out st);
            return st >= 200 && st < 300;
        }

        private static string DiscoverBuiltinUrl(bool autoStartIfMissing)
        {
            if (!string.IsNullOrWhiteSpace(_overrideBuiltinUrl)) return _overrideBuiltinUrl;
            string envUrl = Environment.GetEnvironmentVariable("PORTABLE_CLOUD_ROUTER_URL");
            if (!string.IsNullOrWhiteSpace(envUrl))
            {
                string u = envUrl.Trim().TrimEnd('/');
                if (ProbeOk(u + "/health", "")) return u;
            }
            string portFile = Path.Combine(_modRoot, "logs", "cloud_router.port");
            if (File.Exists(portFile))
            {
                string p = File.ReadAllText(portFile).Trim();
                int pv;
                if (int.TryParse(p, out pv) && ProbeOk("http://127.0.0.1:" + pv + "/health", ""))
                    return "http://127.0.0.1:" + pv;
            }
            for (int port = 11437; port <= 11441; port++)
            {
                if (port == 11440) continue;
                string cand = "http://127.0.0.1:" + port;
                if (ProbeOk(cand + "/health", "")) return cand;
            }
            if (autoStartIfMissing)
            {
                string exe = Path.Combine(_modRoot, "bin", "cloud-router.exe");
                if (File.Exists(exe))
                {
                    try
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = exe,
                            Arguments = "--port 11437",
                            WorkingDirectory = _modRoot,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        Process.Start(psi);
                        for (int i = 0; i < 20; i++)
                        {
                            Thread.Sleep(200);
                            if (ProbeOk("http://127.0.0.1:11437/health", "")) return "http://127.0.0.1:11437";
                        }
                    }
                    catch { }
                }
            }
            return "http://127.0.0.1:11437";
        }

        private static string GetFreeLlmApiKey()
        {
            string envKey = Environment.GetEnvironmentVariable("FREELLMAPI_API_KEY");
            if (!string.IsNullOrWhiteSpace(envKey)) return envKey.Trim();
            string clientCfg = Path.Combine(_modRoot, "config", "freellmapi_client.json");
            if (File.Exists(clientCfg))
            {
                var d = JsonUtil.ParseDict(File.ReadAllText(clientCfg, Encoding.UTF8));
                string k = JsonUtil.Str(d, "api_key", "");
                if (!string.IsNullOrWhiteSpace(k)) return k.Trim();
            }
            return "";
        }

        private static string DiscoverFreeLlmApiUrl()
        {
            if (!string.IsNullOrWhiteSpace(_overrideFreeUrl)) return _overrideFreeUrl;
            string envUrl = Environment.GetEnvironmentVariable("FREELLMAPI_URL");
            if (!string.IsNullOrWhiteSpace(envUrl)) return envUrl.Trim().TrimEnd('/');
            string clientCfg = Path.Combine(_modRoot, "config", "freellmapi_client.json");
            if (File.Exists(clientCfg))
            {
                var d = JsonUtil.ParseDict(File.ReadAllText(clientCfg, Encoding.UTF8));
                string u = JsonUtil.Str(d, "url", "");
                if (!string.IsNullOrWhiteSpace(u)) return u.Trim().TrimEnd('/');
            }
            return "http://127.0.0.1:3001";
        }

        private static Dictionary<string, object> MakeSchema(Dictionary<string, object> props, string[] req)
        {
            var s = new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", props ?? new Dictionary<string, object>() }
            };
            if (req != null && req.Length > 0) s["required"] = req;
            return s;
        }

        private static Dictionary<string, object> Prop(string tp, string desc)
        {
            return new Dictionary<string, object> { { "type", tp }, { "description", desc } };
        }

        private static object[] BuildToolList()
        {
            var list = new List<object>();

            list.Add(new Dictionary<string, object>
            {
                { "name", "router_status" },
                { "description", "Check live connectivity, ports, active models, and health of BOTH the Built-in Cloud Router and the FreeLLMAPI gateway." },
                { "inputSchema", MakeSchema(null, null) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_list_endpoints" },
                { "description", "List all Built-in Cloud Router endpoints (/route/<slug>) and FreeLLMAPI available models." },
                { "inputSchema", MakeSchema(null, null) }
            });

            var chatProps = new Dictionary<string, object>
            {
                { "prompt", Prop("string", "User prompt text (alternative to messages).") },
                { "system", Prop("string", "Optional system prompt.") },
                { "messages", Prop("array", "OpenAI-format messages array.") },
                { "attachments", Prop("array", "Optional attachments [{type:'image'|'document'|'audio'|'video', data, mime_type, url, filename}].") },
                { "complexity", Prop("string", "Optional task complexity: low | medium | high | xhigh.") },
                { "preferred_model", Prop("string", "Optional preferred model ID or Model Club name.") },
                { "router", Prop("string", "Which router engine to use: 'builtin' (default) | 'freellmapi' | 'auto' (tries builtin then fails over to freellmapi).") }
            };

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_chat" },
                { "description", "Route a general chat or multimodal LLM request via Built-in Cloud Router, FreeLLMAPI, or auto failover." },
                { "inputSchema", MakeSchema(chatProps, null) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_coding" },
                { "description", "Route a software engineering / code generation / debugging request via Built-in Coding list, FreeLLMAPI, or auto failover." },
                { "inputSchema", MakeSchema(chatProps, null) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_fusion" },
                { "description", "Fan out a prompt to k (2-5) distinct models in parallel and synthesize one higher-confidence answer." },
                { "inputSchema", MakeSchema(new Dictionary<string, object>(chatProps) { { "k", Prop("integer", "Panel size 2..5 (default 3).") } }, null) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_embeddings" },
                { "description", "Generate embedding vectors using Built-in Embeddings list or FreeLLMAPI /v1/embeddings." },
                { "inputSchema", MakeSchema(new Dictionary<string, object> {
                    { "input", Prop("string", "Text or JSON array of strings to embed.") },
                    { "preferred_model", Prop("string", "Optional embedding model ID.") },
                    { "router", Prop("string", "builtin (default) | freellmapi | auto") }
                }, new[] { "input" }) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_rerank" },
                { "description", "Rerank candidate documents against a query using Built-in Rerank list or FreeLLMAPI /v1/rerank." },
                { "inputSchema", MakeSchema(new Dictionary<string, object> {
                    { "query", Prop("string", "Search query.") },
                    { "documents", Prop("array", "Array of document strings to score.") },
                    { "top_n", Prop("integer", "Optional number of top results to return.") },
                    { "preferred_model", Prop("string", "Optional rerank model ID.") },
                    { "router", Prop("string", "builtin (default) | freellmapi | auto") }
                }, new[] { "query", "documents" }) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_audio" },
                { "description", "Route audio TTS ('tts') or transcription ('transcription') across Built-in Audio tiers or FreeLLMAPI." },
                { "inputSchema", MakeSchema(new Dictionary<string, object> {
                    { "task", Prop("string", "tts or transcription.") },
                    { "input", Prop("string", "Text to speak (tts).") },
                    { "voice", Prop("string", "Voice name (tts).") },
                    { "output_path", Prop("string", "Optional file path for synthesized audio.") },
                    { "audio_path", Prop("string", "Local audio path for transcription.") },
                    { "audio_base64", Prop("string", "Base64 audio for transcription.") },
                    { "preferred_model", Prop("string", "Optional audio model ID.") },
                    { "router", Prop("string", "builtin (default) | freellmapi | auto") }
                }, new[] { "task" }) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_invoke" },
                { "description", "Invoke any custom or built-in routing list slug by name (with optional router engine selector)." },
                { "inputSchema", MakeSchema(new Dictionary<string, object>(chatProps) {
                    { "slug", Prop("string", "Routing list slug (chat, coding, embeddings, rerank, tts, transcription, video, fusion, or custom slug).") }
                }, new[] { "slug" }) }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "freellmapi_mcp" },
                { "description", "Directly call any native MCP tool on FreeLLMAPI (ask_freellmapi, list_models, provider_health, quota_outlook, routing_info, set_routing_strategy, usage_summary). Web search and deep research live in the research-engine module (MCP: research-engine, HTTP: /modules/research-engine/v1/*), not in the router." },
                { "inputSchema", MakeSchema(new Dictionary<string, object> {
                    { "tool", Prop("string", "FreeLLMAPI MCP tool name.") },
                    { "arguments", Prop("object", "JSON arguments object for that tool.") }
                }, new[] { "tool" }) }
            });

            // Discover custom route_<slug> endpoints dynamically if Built-in Router is up
            try
            {
                string bu = DiscoverBuiltinUrl(false);
                int st;
                string raw = HttpRequest(bu + "/api/routing/endpoints", "GET", null, "", 1500, out st);
                var doc = st == 200 ? JsonUtil.ParseDict(raw) : null;
                var eps = doc != null ? JsonUtil.Arr(doc, "endpoints") : null;
                if (eps != null)
                {
                    foreach (var eo in eps)
                    {
                        var ed = eo as Dictionary<string, object>;
                        if (ed == null) continue;
                        if (JsonUtil.Bool(ed, "is_builtin", true)) continue;
                        string sl = JsonUtil.Str(ed, "slug", "");
                        string nm = JsonUtil.Str(ed, "name", sl);
                        if (!string.IsNullOrWhiteSpace(sl))
                        {
                            list.Add(new Dictionary<string, object>
                            {
                                { "name", "route_" + sl.Replace('-', '_') },
                                { "description", "Custom routing list '" + nm + "' (slug: " + sl + ")." },
                                { "inputSchema", MakeSchema(chatProps, null) }
                            });
                        }
                    }
                }
            }
            catch { }

            return list.ToArray();
        }

        private static Dictionary<string, object> WrapToolText(string txt, bool isError)
        {
            var r = new Dictionary<string, object>
            {
                { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", txt } } } }
            };
            if (isError) r["isError"] = true;
            return r;
        }

        private static Dictionary<string, object> ExecuteToolCall(string name, Dictionary<string, object> args)
        {
            string builtinUrl = DiscoverBuiltinUrl(true);
            string freeUrl = DiscoverFreeLlmApiUrl();
            string freeKey = GetFreeLlmApiKey();

            if (name == "router_status")
            {
                int bSt, fSt;
                string bRaw = HttpRequest(builtinUrl + "/api/status", "GET", null, "", 2500, out bSt);
                string fRaw = HttpRequest(freeUrl + "/api/ping", "GET", null, "", 2500, out fSt);
                var outObj = new Dictionary<string, object>
                {
                    { "builtin", new Dictionary<string, object> { { "url", builtinUrl }, { "online", bSt == 200 }, { "status", bSt }, { "summary", bSt == 200 ? "Online" : bRaw } } },
                    { "freellmapi", new Dictionary<string, object> { { "url", freeUrl }, { "online", fSt == 200 }, { "status", fSt }, { "has_key", !string.IsNullOrEmpty(freeKey) } } }
                };
                return WrapToolText(JsonUtil.Serialize(outObj), false);
            }

            if (name == "route_list_endpoints")
            {
                int bSt, fSt;
                string bRaw = HttpRequest(builtinUrl + "/api/routing/endpoints", "GET", null, "", 2500, out bSt);
                string fRaw = !string.IsNullOrEmpty(freeKey)
                    ? HttpRequest(freeUrl + "/v1/models", "GET", null, freeKey, 2500, out fSt)
                    : "{\"note\":\"freellmapi_client.json api_key not set\"}";
                return WrapToolText("{\n  \"builtin_endpoints\": " + (bSt == 200 ? bRaw : JsonUtil.Serialize(bRaw)) + ",\n  \"freellmapi_models\": " + (fRaw.TrimStart().StartsWith("{") ? fRaw : JsonUtil.Serialize(fRaw)) + "\n}", false);
            }

            if (name == "freellmapi_mcp")
            {
                string targetTool = JsonUtil.Str(args, "tool", "");
                var innerArgs = JsonUtil.Dict(args, "arguments") ?? new Dictionary<string, object>();
                var rpcBody = new Dictionary<string, object>
                {
                    { "jsonrpc", "2.0" },
                    { "id", 1 },
                    { "method", "tools/call" },
                    { "params", new Dictionary<string, object> { { "name", targetTool }, { "arguments", innerArgs } } }
                };
                int st;
                string raw = HttpRequest(freeUrl + "/mcp", "POST", JsonUtil.Serialize(rpcBody), freeKey, 90000, out st);
                var parsed = JsonUtil.ParseDict(raw);
                var res = parsed != null ? JsonUtil.Dict(parsed, "result") : null;
                if (st == 200 && res != null) return res;
                return WrapToolText("FreeLLMAPI MCP call failed (HTTP " + st + "): " + raw, true);
            }

            string slug = "chat";
            if (name == "route_coding") slug = "coding";
            else if (name == "route_embeddings") slug = "embeddings";
            else if (name == "route_rerank") slug = "rerank";
            else if (name == "route_audio") slug = "audio";
            else if (name == "route_video") slug = "video";
            else if (name == "route_fusion") slug = "fusion";
            else if (name == "route_invoke")
            {
                string rawSlug = JsonUtil.Str(args, "slug", "");
                if (string.IsNullOrWhiteSpace(rawSlug)) rawSlug = JsonUtil.Str(args, "endpoint", "chat");
                slug = rawSlug.Trim().ToLowerInvariant();
            }
            else if (name.StartsWith("route_", StringComparison.OrdinalIgnoreCase)) slug = name.Substring(6).Trim().ToLowerInvariant();

            string routerPref = JsonUtil.Str(args, "router", "builtin").Trim().ToLowerInvariant();
            var cleanArgs = new Dictionary<string, object>(args);
            cleanArgs.Remove("router");
            cleanArgs.Remove("slug");
            cleanArgs.Remove("endpoint");

            if (routerPref == "freellmapi")
            {
                return CallFreeLlmApiUnified(freeUrl, freeKey, slug, cleanArgs);
            }

            // Built-in or Auto: call Built-in /route/<slug> first
            int biSt;
            string biRaw = HttpRequest(builtinUrl + "/route/" + Uri.EscapeDataString(slug), "POST", JsonUtil.Serialize(cleanArgs), "", 120000, out biSt);
            if (biSt >= 200 && biSt < 300)
            {
                return WrapToolText(biRaw, false);
            }

            if (routerPref == "auto" && !string.IsNullOrEmpty(freeKey))
            {
                var fbRes = CallFreeLlmApiUnified(freeUrl, freeKey, slug, cleanArgs);
                if (!JsonUtil.Bool(fbRes, "isError", false)) return fbRes;
            }
            return WrapToolText("Builtin Router HTTP " + biSt + ": " + biRaw, true);
        }

        private static Dictionary<string, object> CallFreeLlmApiUnified(string freeUrl, string freeKey, string slug, Dictionary<string, object> args)
        {
            if (string.IsNullOrEmpty(freeKey))
                return WrapToolText("FreeLLMAPI api_key is not configured in config/freellmapi_client.json.", true);

            int st;
            if (slug == "embeddings")
            {
                var body = new Dictionary<string, object>
                {
                    { "model", JsonUtil.Str(args, "preferred_model", "auto") },
                    { "input", args.ContainsKey("input") ? args["input"] : "" }
                };
                string raw = HttpRequest(freeUrl + "/v1/embeddings", "POST", JsonUtil.Serialize(body), freeKey, 60000, out st);
                return WrapToolText(raw, st < 200 || st >= 300);
            }
            if (slug == "rerank")
            {
                var body = new Dictionary<string, object>
                {
                    { "model", JsonUtil.Str(args, "preferred_model", "rerank") },
                    { "query", JsonUtil.Str(args, "query", "") },
                    { "documents", args.ContainsKey("documents") ? args["documents"] : new object[0] }
                };
                if (args.ContainsKey("top_n")) body["top_n"] = args["top_n"];
                string raw = HttpRequest(freeUrl + "/v1/rerank", "POST", JsonUtil.Serialize(body), freeKey, 60000, out st);
                return WrapToolText(raw, st < 200 || st >= 300);
            }

            // Build OpenAI chat body for FreeLLMAPI
            object msgsObj;
            if (args.ContainsKey("messages") && args["messages"] != null)
            {
                msgsObj = args["messages"];
            }
            else
            {
                var mList = new List<object>();
                string sys = JsonUtil.Str(args, "system", "");
                if (!string.IsNullOrWhiteSpace(sys)) mList.Add(new Dictionary<string, object> { { "role", "system" }, { "content", sys } });
                mList.Add(new Dictionary<string, object> { { "role", "user" }, { "content", JsonUtil.Str(args, "prompt", "") } });
                msgsObj = mList.ToArray();
            }

            string mdl = (slug == "fusion") ? "fusion" : JsonUtil.Str(args, "preferred_model", "");
            if (string.IsNullOrWhiteSpace(mdl)) mdl = JsonUtil.Str(args, "model", "");
            if (string.IsNullOrWhiteSpace(mdl)) mdl = "auto";
            var chatBody = new Dictionary<string, object>
            {
                { "model", mdl },
                { "messages", msgsObj },
                { "stream", false }
            };
            string resRaw = HttpRequest(freeUrl + "/v1/chat/completions", "POST", JsonUtil.Serialize(chatBody), freeKey, 120000, out st);
            return WrapToolText(resRaw, st < 200 || st >= 300);
        }
    }
}
