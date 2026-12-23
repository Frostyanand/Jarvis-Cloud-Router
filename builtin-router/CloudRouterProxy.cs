using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PortableCloudRouter
{
    internal static class JsonHelper
    {
        public static JavaScriptSerializer NewSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        }

        public static string Serialize(object obj)
        {
            return NewSerializer().Serialize(obj);
        }

        public static Dictionary<string, object> ParseDict(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            return NewSerializer().DeserializeObject(json) as Dictionary<string, object>;
        }

        public static object TryParseAny(string json)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json)) return null;
                return NewSerializer().DeserializeObject(json);
            }
            catch { return null; }
        }

        public static string Str(Dictionary<string, object> d, string key, string def = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            return Convert.ToString(d[key]);
        }

        public static int Int(Dictionary<string, object> d, string key, int def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            int v;
            return int.TryParse(Convert.ToString(d[key]), out v) ? v : def;
        }

        public static bool Bool(Dictionary<string, object> d, string key, bool def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            if (d[key] is bool) return (bool)d[key];
            bool b;
            return bool.TryParse(Convert.ToString(d[key]), out b) ? b : def;
        }

        public static Dictionary<string, object> Dict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        public static object[] Arr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            if (d[key] is object[]) return (object[])d[key];
            var al = d[key] as ArrayList;
            if (al != null) return al.ToArray();
            return null;
        }

        public static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }
    }

    internal sealed class ApiKeyEntry
    {
        public string Id = "";
        public string Label = "";
        public string Description = "";
        public string GroupName = "";
        public string ModelType = "general"; // general | audio | embeddings
        public string Provider = "openrouter";
        public string Dialect = "openai";
        public string BaseUrl = "";
        public string ApiKey = "";
        public string ApiVersion = "2024-10-21";
        public string CustomHeadersJson = "";
        public bool Enabled = true;

        public static ApiKeyEntry FromDict(Dictionary<string, object> d, int index)
        {
            var k = new ApiKeyEntry();
            k.Id = JsonHelper.Str(d, "id", "key-" + (index + 1));
            if (string.IsNullOrWhiteSpace(k.Id)) k.Id = "key-" + (index + 1);
            k.Provider = JsonHelper.Str(d, "provider", "custom-openai").Trim();
            k.Dialect = JsonHelper.Str(d, "dialect", "openai").Trim().ToLowerInvariant();
            k.BaseUrl = JsonHelper.Str(d, "base_url", "").Trim().TrimEnd('/');
            k.ApiKey = JsonHelper.Str(d, "api_key", "").Trim();
            k.Label = JsonHelper.Str(d, "label", "");
            if (string.IsNullOrWhiteSpace(k.Label)) k.Label = k.Provider + " #" + (index + 1);
            k.Description = JsonHelper.Str(d, "description", "").Trim();
            k.GroupName = JsonHelper.Str(d, "group_name", "").Trim();
            k.ApiVersion = JsonHelper.Str(d, "api_version", "2024-10-21").Trim();
            k.CustomHeadersJson = JsonHelper.Str(d, "custom_headers_json", "");
            k.Enabled = JsonHelper.Bool(d, "enabled", true);
            return k;
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "label", Label },
                { "description", Description },
                { "group_name", GroupName },
                { "model_type", ModelType },
                { "provider", Provider },
                { "dialect", Dialect },
                { "base_url", BaseUrl },
                { "api_key", ApiKey },
                { "api_version", ApiVersion },
                { "custom_headers_json", CustomHeadersJson },
                { "enabled", Enabled }
            };
        }
    }

    internal sealed class TierConfig
    {
        public string Id = "";
        public string KeyId = "";
        public string KeyLabel = "";
        public string GroupName = "";
        public string ModelType = "general"; // general | audio | embeddings
        public string Name = "";
        public string Provider = "openrouter";
        public string Dialect = "openai"; // openai | anthropic | gemini | azure-openai
        public string BaseUrl = "";
        public string ApiKey = "";
        public string Model = "";
        public string ApiVersion = "2024-10-21"; // azure-openai
        public bool Enabled = true;
        public int ContextLimit = 128000;
        public int OutputLimit = 16384;
        public bool ThinkingEnabled = false;
        public int ThinkingBudget = 8192;
        public string ReasoningEffort = ""; // low | medium | high | ""
        public bool UseMaxCompletionTokens = false;
        public string CustomHeadersJson = "";
        public string ExtraBodyJson = "";
        public string LastTestState = ""; // "" | "ok" | "fail"
        public int LastTestStatus = 0;
        public int LastTestMs = 0;
        public string LastTestError = "";
        public List<string> InputModalities = new List<string> { "text" };
        public List<string> OutputModalities = new List<string> { "text" };
        public List<string> Suitability = new List<string>();

        private static List<string> ParseModalityList(Dictionary<string, object> d, string key)
        {
            var res = new List<string>();
            var arr = JsonHelper.Arr(d, key);
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    if (item == null) continue;
                    string s = Convert.ToString(item).Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(s) && !res.Contains(s)) res.Add(s);
                }
            }
            if (res.Count == 0) res.Add("text");
            return res;
        }

        public static TierConfig FromDict(Dictionary<string, object> d, int index)
        {
            var t = new TierConfig();
            t.Id = JsonHelper.Str(d, "id", "tier-" + (index + 1));
            if (string.IsNullOrWhiteSpace(t.Id)) t.Id = "tier-" + (index + 1);
            t.KeyId = JsonHelper.Str(d, "key_id", "").Trim();
            t.KeyLabel = JsonHelper.Str(d, "key_label", "").Trim();
            t.GroupName = JsonHelper.Str(d, "group_name", "").Trim();
            t.ModelType = JsonHelper.Str(d, "model_type", "general").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(t.ModelType)) t.ModelType = "general";
            t.Provider = JsonHelper.Str(d, "provider", "custom-openai").Trim();
            t.Dialect = JsonHelper.Str(d, "dialect", "openai").Trim().ToLowerInvariant();
            t.BaseUrl = JsonHelper.Str(d, "base_url", "").Trim().TrimEnd('/');
            t.ApiKey = JsonHelper.Str(d, "api_key", "").Trim();
            t.Model = JsonHelper.Str(d, "model", "").Trim();
            t.Name = JsonHelper.Str(d, "name", "");
            if (string.IsNullOrWhiteSpace(t.Name))
                t.Name = t.Model;
            t.ApiVersion = JsonHelper.Str(d, "api_version", "2024-10-21").Trim();
            t.Enabled = JsonHelper.Bool(d, "enabled", true);
            t.ContextLimit = Math.Max(4096, JsonHelper.Int(d, "context_limit", 128000));
            t.OutputLimit = Math.Max(1024, JsonHelper.Int(d, "output_limit", 16384));
            t.ThinkingEnabled = JsonHelper.Bool(d, "thinking_enabled", false);
            t.ThinkingBudget = Math.Max(0, JsonHelper.Int(d, "thinking_budget", 8192));
            t.ReasoningEffort = JsonHelper.Str(d, "reasoning_effort", "").Trim();
            t.UseMaxCompletionTokens = JsonHelper.Bool(d, "use_max_completion_tokens", false);
            t.CustomHeadersJson = JsonHelper.Str(d, "custom_headers_json", "");
            t.ExtraBodyJson = JsonHelper.Str(d, "extra_body_json", "");
            t.LastTestState = JsonHelper.Str(d, "last_test_state", "").Trim();
            t.LastTestStatus = JsonHelper.Int(d, "last_test_status", 0);
            t.LastTestMs = JsonHelper.Int(d, "last_test_ms", 0);
            t.LastTestError = JsonHelper.Str(d, "last_test_error", "");
            t.InputModalities = ParseModalityList(d, "input_modalities");
            t.OutputModalities = ParseModalityList(d, "output_modalities");
            var suitArr = JsonHelper.Arr(d, "suitability");
            if (suitArr != null)
            {
                foreach (var item in suitArr)
                {
                    if (item == null) continue;
                    string s = Convert.ToString(item).Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(s) && !t.Suitability.Contains(s)) t.Suitability.Add(s);
                }
            }
            if (t.Suitability.Count == 0)
            {
                if (string.Equals(t.ModelType, "rerank", StringComparison.OrdinalIgnoreCase))
                    t.Suitability.Add("rerank");
                else if (string.Equals(t.ModelType, "embeddings", StringComparison.OrdinalIgnoreCase))
                    t.Suitability.Add("embeddings");
                else if (string.Equals(t.ModelType, "audio", StringComparison.OrdinalIgnoreCase))
                {
                    if (t.OutputModalities.Contains("audio")) t.Suitability.Add("tts");
                    if (t.InputModalities.Contains("audio")) t.Suitability.Add("transcription");
                    if (t.Suitability.Count == 0) t.Suitability.Add("tts");
                }
                else
                {
                    t.Suitability.Add("chat");
                    t.Suitability.Add("coding");
                }
            }
            return t;
        }

        public void ApplyKey(ApiKeyEntry k)
        {
            if (k == null) return;
            KeyId = k.Id;
            KeyLabel = k.Label;
            if (!string.IsNullOrWhiteSpace(k.GroupName))
                GroupName = k.GroupName;
            Provider = k.Provider;
            Dialect = k.Dialect;
            BaseUrl = k.BaseUrl;
            ApiKey = k.ApiKey;
            ApiVersion = k.ApiVersion;
            if (!string.IsNullOrWhiteSpace(k.CustomHeadersJson))
                CustomHeadersJson = k.CustomHeadersJson;
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "key_id", KeyId },
                { "key_label", KeyLabel },
                { "group_name", GroupName },
                { "model_type", ModelType },
                { "name", Name },
                { "provider", Provider },
                { "dialect", Dialect },
                { "base_url", BaseUrl },
                { "api_key", ApiKey },
                { "model", Model },
                { "api_version", ApiVersion },
                { "enabled", Enabled },
                { "context_limit", ContextLimit },
                { "output_limit", OutputLimit },
                { "thinking_enabled", ThinkingEnabled },
                { "thinking_budget", ThinkingBudget },
                { "reasoning_effort", ReasoningEffort },
                { "use_max_completion_tokens", UseMaxCompletionTokens },
                { "custom_headers_json", CustomHeadersJson },
                { "extra_body_json", ExtraBodyJson },
                { "last_test_state", LastTestState },
                { "last_test_status", LastTestStatus },
                { "last_test_ms", LastTestMs },
                { "last_test_error", LastTestError },
                { "input_modalities", InputModalities.ToArray() },
                { "output_modalities", OutputModalities.ToArray() },
                { "suitability", Suitability.ToArray() }
            };
        }
    }

    internal sealed class ModelClubEntry
    {
        public string Id = "";
        public string CanonicalName = "";
        public List<string> Members = new List<string>();

        public static ModelClubEntry FromDict(Dictionary<string, object> d, int index)
        {
            var mc = new ModelClubEntry();
            mc.Id = JsonHelper.Str(d, "id", "club-" + (index + 1));
            if (string.IsNullOrWhiteSpace(mc.Id)) mc.Id = "club-" + (index + 1);
            mc.CanonicalName = JsonHelper.Str(d, "canonical_name", "").Trim();
            var arr = JsonHelper.Arr(d, "members");
            if (arr != null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in arr)
                {
                    if (item == null) continue;
                    string s = Convert.ToString(item).Trim();
                    if (!string.IsNullOrEmpty(s) && seen.Add(s))
                        mc.Members.Add(s);
                }
            }
            return mc;
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "canonical_name", CanonicalName },
                { "members", Members.ToArray() }
            };
        }
    }

    internal sealed class RoutingListConfig
    {
        public string Id = "";
        public string Slug = "";
        public string Name = "";
        public string Kind = "custom"; // chat | coding | embeddings | tts | transcription | video | custom
        public bool IsBuiltin = false;
        public string Description = "";
        public List<string> TierIds = new List<string>();

        public static RoutingListConfig FromDict(Dictionary<string, object> d, int index)
        {
            var r = new RoutingListConfig();
            r.Slug = SanitizeSlug(JsonHelper.Str(d, "slug", ""));
            if (string.IsNullOrWhiteSpace(r.Slug)) r.Slug = "custom-" + (index + 1);
            r.Id = JsonHelper.Str(d, "id", "list-" + r.Slug);
            if (string.IsNullOrWhiteSpace(r.Id)) r.Id = "list-" + r.Slug;
            r.Name = JsonHelper.Str(d, "name", r.Slug).Trim();
            r.Kind = JsonHelper.Str(d, "kind", "custom").Trim().ToLowerInvariant();
            r.IsBuiltin = JsonHelper.Bool(d, "is_builtin", false);
            r.Description = JsonHelper.Str(d, "description", "").Trim();
            var arr = JsonHelper.Arr(d, "tier_ids");
            if (arr != null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in arr)
                {
                    if (item == null) continue;
                    string s = Convert.ToString(item).Trim();
                    if (!string.IsNullOrEmpty(s) && seen.Add(s))
                        r.TierIds.Add(s);
                }
            }
            return r;
        }

        public static string SanitizeSlug(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder();
            foreach (char ch in raw.Trim().ToLowerInvariant())
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_')
                    sb.Append(ch);
                else if (ch == ' ' || ch == '/')
                    sb.Append('-');
            }
            return sb.ToString().Trim('-', '_');
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "slug", Slug },
                { "name", Name },
                { "kind", Kind },
                { "is_builtin", IsBuiltin },
                { "description", Description },
                { "tier_ids", TierIds.ToArray() }
            };
        }
    }

    internal sealed class TierOutcomeSample
    {
        public bool Ok = true;
        public long Ms = 0;
    }

    internal sealed class TierLatencyWindow
    {
        public const int MaxSamples = 50;
        public List<TierOutcomeSample> Outcomes = new List<TierOutcomeSample>();
        public double AvgLatencyMs = 0;
        public double ReliabilityPct = 0;
        public int SuccessSamples = 0;
        public string LastUpdatedUtc = "";

        public void AddSample(long ms, bool ok = true)
        {
            if (ms < 1) ms = 1;
            Outcomes.Add(new TierOutcomeSample { Ok = ok, Ms = ms });
            while (Outcomes.Count > MaxSamples) Outcomes.RemoveAt(0);
            Recompute();
            LastUpdatedUtc = DateTime.UtcNow.ToString("o");
        }

        public void Recompute()
        {
            long sumOk = 0;
            int cntOk = 0;
            foreach (var o in Outcomes)
            {
                if (o.Ok)
                {
                    sumOk += o.Ms;
                    cntOk++;
                }
            }
            SuccessSamples = cntOk;
            AvgLatencyMs = cntOk > 0 ? Math.Round((double)sumOk / cntOk, 1) : 0;
            ReliabilityPct = Outcomes.Count > 0 ? Math.Round((double)cntOk * 100.0 / Outcomes.Count, 1) : 0;
        }
    }

    internal sealed class TierHealthState
    {
        public DateTime CooldownUntilUtc = DateTime.MinValue;
        public string CooldownSource = "heuristic"; // heuristic | authoritative | credit
        public int LastStatusCode = 0;
        public string LastError = "";
        public DateTime LastErrorUtc = DateTime.MinValue;
        public DateTime LastSuccessUtc = DateTime.MinValue;
        public long SuccessCount = 0;
        public long FailureCount = 0;
    }

    internal sealed class QuotaHeadroomEntry
    {
        public double Ratio = 1.0;
        public DateTime ExpiresUtc = DateTime.MinValue;
    }

    internal sealed class StickySessionEntry
    {
        public string TierId = "";
        public DateTime LastUsedUtc = DateTime.UtcNow;
    }

    internal sealed class ThoughtSigEntry
    {
        public string Sig = "";
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    internal sealed class ActiveRouteEntry
    {
        public long ReqId = 0;
        public string TierId = "";
        public string Model = "";
        public string KeyId = "";
        public string GroupName = "";
        public string Kind = "chat";
        public DateTime StartedUtc = DateTime.UtcNow;
        public DateTime CompletedUtc = DateTime.MinValue;
    }

    internal sealed class LearnedModelCap
    {
        public int MaxTokensCap = 0;
        public int ThinkingBudgetCap = 0; // 0 = unset, -1 = disable thinking, >0 = max budget
        public HashSet<string> StripFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string LastReason = "";
        public string UpdatedUtc = "";
    }

    internal sealed class RetiredTierEntry
    {
        public bool Retired = false;
        public int ProbableCount = 0;
        public string Reason = "";
        public string RetiredUtc = "";
        public DateTime FirstSeenUtc = DateTime.MinValue;
    }

    internal sealed class ProviderCircuitState
    {
        public string State = "CLOSED"; // CLOSED | OPEN | HALF_OPEN
        public int InfraFailures = 0;
        public int OpenCycles = 0;
        public DateTime WindowStartUtc = DateTime.MinValue;
        public DateTime OpenUntilUtc = DateTime.MinValue;
        public bool ProbeInFlight = false;
        public int LastStatus = 0;
    }

    internal sealed class ClaudeThinkingEntry
    {
        public string BindingKey = "";
        public List<Dictionary<string, object>> Blocks = new List<Dictionary<string, object>>();
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    internal sealed class CachedResponseEntry
    {
        public string Json = "";
        public string TierId = "";
        public string Model = "";
        public string Engine = "builtin";
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    internal sealed class RouterConfig
    {
        public string RoutingMode = "waterfall"; // legacy waterfall | pinned
        public string RoutingAlgo = "best_response_first"; // best_response_first | smart_bandit | round_robin | lowest_delay
        public string SelectedTierId = "";
        public bool FallbackFromPinned = true;
        public int CooldownRateLimitSec = 60;
        public int CooldownErrorSec = 25;
        public int CooldownAuthSec = 300;
        public int RequestTimeoutSec = 180;
        public string RouterEngine = "builtin"; // builtin | freellmapi
        public string FreeLlmApiUrl = "http://127.0.0.1:3001";
        public string FreeLlmApiKey = "";
        public bool FreeLlmApiFallbackToBuiltin = true;
        public string CompressionMode = "rtk"; // off | rtk | standard
        public bool SelfHealingEnabled = true;
        public bool StreamContinuationEnabled = true;
        public bool LoopGuardEnabled = true;
        public bool AutoComplexityEnabled = false;
        public List<ApiKeyEntry> Keys = new List<ApiKeyEntry>();
        public List<TierConfig> Tiers = new List<TierConfig>();
        public List<ModelClubEntry> ModelClubs = new List<ModelClubEntry>();
        public List<RoutingListConfig> RoutingLists = new List<RoutingListConfig>();

        public static string NormalizeAlgoName(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "round_robin" || s == "round-robin") return "round_robin";
            if (s == "lowest_delay" || s == "lowest-delay" || s == "latency") return "lowest_delay";
            if (s == "smart_bandit" || s == "smart-bandit" || s == "bandit" || s == "thompson") return "smart_bandit";
            return "best_response_first";
        }

        public static RouterConfig CreateDefault()
        {
            var cfg = new RouterConfig();
            cfg.NormalizeRoutingLists();
            return cfg;
        }

        public static bool TierMatchesBuiltinList(TierConfig t, string listKind)
        {
            if (t == null) return false;
            var suits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (t.Suitability != null)
            {
                foreach (string s in t.Suitability) suits.Add(s);
            }
            if (string.Equals(listKind, "chat", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("chat") || (suits.Count == 0 && string.Equals(t.ModelType, "general", StringComparison.OrdinalIgnoreCase));
            if (string.Equals(listKind, "coding", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("coding");
            if (string.Equals(listKind, "rerank", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("rerank") || string.Equals(t.ModelType, "rerank", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(listKind, "embeddings", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("embeddings") || string.Equals(t.ModelType, "embeddings", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(listKind, "tts", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("tts") || (string.Equals(t.ModelType, "audio", StringComparison.OrdinalIgnoreCase) && t.OutputModalities != null && t.OutputModalities.Contains("audio"));
            if (string.Equals(listKind, "transcription", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("transcription") || suits.Contains("stt") || (string.Equals(t.ModelType, "audio", StringComparison.OrdinalIgnoreCase) && t.InputModalities != null && t.InputModalities.Contains("audio"));
            if (string.Equals(listKind, "video", StringComparison.OrdinalIgnoreCase))
                return suits.Contains("video") || (t.OutputModalities != null && t.OutputModalities.Contains("video"));
            return false;
        }

        public void NormalizeRoutingLists()
        {
            var tierById = new Dictionary<string, TierConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in Tiers) tierById[t.Id] = t;

            var builtinDefs = new[]
            {
                new[] { "chat", "Chat", "General conversational chat and multimodal Q&A" },
                new[] { "coding", "Coding", "Software engineering, debugging, and agentic coding workflows" },
                new[] { "embeddings", "Embeddings", "Vector embedding models for semantic indexing and retrieval" },
                new[] { "rerank", "Rerank", "Cross-encoder document reranking models for search relevance scoring" },
                new[] { "tts", "Text to Speech", "Speech synthesis models producing audio output" },
                new[] { "transcription", "Transcription", "Speech-to-text transcription and audio understanding models" },
                new[] { "video", "Video Generation", "Video synthesis and generation models" }
            };

            var bySlug = new Dictionary<string, RoutingListConfig>(StringComparer.OrdinalIgnoreCase);
            var cleanCustom = new List<RoutingListConfig>();
            foreach (var rl in RoutingLists)
            {
                if (rl == null || string.IsNullOrWhiteSpace(rl.Slug)) continue;
                bySlug[rl.Slug] = rl;
                if (!rl.IsBuiltin)
                {
                    bool isBuiltinSlug = false;
                    foreach (var def in builtinDefs)
                    {
                        if (string.Equals(def[0], rl.Slug, StringComparison.OrdinalIgnoreCase)) { isBuiltinSlug = true; break; }
                    }
                    if (!isBuiltinSlug)
                    {
                        var filtered = new List<string>();
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string tid in rl.TierIds)
                        {
                            if (tierById.ContainsKey(tid) && seen.Add(tid)) filtered.Add(tid);
                        }
                        rl.TierIds = filtered;
                        cleanCustom.Add(rl);
                    }
                }
            }

            var finalLists = new List<RoutingListConfig>();
            foreach (var def in builtinDefs)
            {
                string slug = def[0];
                RoutingListConfig existing;
                if (!bySlug.TryGetValue(slug, out existing) || existing == null)
                {
                    existing = new RoutingListConfig
                    {
                        Id = "list-" + slug,
                        Slug = slug,
                        Name = def[1],
                        Kind = slug,
                        IsBuiltin = true,
                        Description = def[2]
                    };
                }
                else
                {
                    existing.Id = "list-" + slug;
                    existing.Slug = slug;
                    existing.Name = def[1];
                    existing.Kind = slug;
                    existing.IsBuiltin = true;
                    if (string.IsNullOrWhiteSpace(existing.Description)) existing.Description = def[2];
                }

                var ordered = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string tid in existing.TierIds)
                {
                    TierConfig t;
                    if (tierById.TryGetValue(tid, out t) && TierMatchesBuiltinList(t, slug) && seen.Add(t.Id))
                        ordered.Add(t.Id);
                }
                foreach (var t in Tiers)
                {
                    if (TierMatchesBuiltinList(t, slug) && seen.Add(t.Id))
                        ordered.Add(t.Id);
                }
                existing.TierIds = ordered;
                finalLists.Add(existing);
            }

            foreach (var cl in cleanCustom) finalLists.Add(cl);
            RoutingLists = finalLists;
        }

        public static RouterConfig FromDict(Dictionary<string, object> d)
        {
            var cfg = CreateDefault();
            if (d == null) return cfg;
            cfg.RoutingMode = JsonHelper.Str(d, "routing_mode", "waterfall");
            string algoRaw = JsonHelper.Str(d, "routing_algo", "");
            cfg.RoutingAlgo = string.IsNullOrWhiteSpace(algoRaw) ? "best_response_first" : NormalizeAlgoName(algoRaw);
            cfg.SelectedTierId = JsonHelper.Str(d, "selected_tier_id", "");
            cfg.FallbackFromPinned = JsonHelper.Bool(d, "fallback_from_pinned", true);
            cfg.CooldownRateLimitSec = Math.Max(5, JsonHelper.Int(d, "cooldown_rate_limit_sec", 60));
            cfg.CooldownErrorSec = Math.Max(5, JsonHelper.Int(d, "cooldown_error_sec", 25));
            cfg.CooldownAuthSec = Math.Max(10, JsonHelper.Int(d, "cooldown_auth_sec", 300));
            cfg.RequestTimeoutSec = Math.Max(20, JsonHelper.Int(d, "request_timeout_sec", 180));
            string engRaw = JsonHelper.Str(d, "router_engine", "builtin").Trim().ToLowerInvariant();
            cfg.RouterEngine = (engRaw == "freellmapi") ? "freellmapi" : "builtin";
            cfg.FreeLlmApiUrl = JsonHelper.Str(d, "freellmapi_url", "http://127.0.0.1:3001").Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(cfg.FreeLlmApiUrl)) cfg.FreeLlmApiUrl = "http://127.0.0.1:3001";
            cfg.FreeLlmApiKey = JsonHelper.Str(d, "freellmapi_api_key", "").Trim();
            cfg.FreeLlmApiFallbackToBuiltin = JsonHelper.Bool(d, "freellmapi_fallback_to_builtin", true);
            string compRaw = JsonHelper.Str(d, "compression_mode", "rtk").Trim().ToLowerInvariant();
            cfg.CompressionMode = (compRaw == "off" || compRaw == "standard") ? compRaw : "rtk";
            cfg.SelfHealingEnabled = JsonHelper.Bool(d, "self_healing_enabled", true);
            cfg.StreamContinuationEnabled = JsonHelper.Bool(d, "stream_continuation_enabled", true);
            cfg.LoopGuardEnabled = JsonHelper.Bool(d, "loop_guard_enabled", true);
            cfg.AutoComplexityEnabled = JsonHelper.Bool(d, "auto_complexity_enabled", false);

            var keyMap = new Dictionary<string, ApiKeyEntry>(StringComparer.OrdinalIgnoreCase);
            var keysArr = JsonHelper.Arr(d, "keys");
            if (keysArr != null)
            {
                for (int i = 0; i < keysArr.Length; i++)
                {
                    var kd = keysArr[i] as Dictionary<string, object>;
                    if (kd == null) continue;
                    var ke = ApiKeyEntry.FromDict(kd, i);
                    cfg.Keys.Add(ke);
                    keyMap[ke.Id] = ke;
                }
            }

            var arr = JsonHelper.Arr(d, "tiers");
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var td = arr[i] as Dictionary<string, object>;
                    if (td == null) continue;
                    var t = TierConfig.FromDict(td, i);
                    if (!string.IsNullOrWhiteSpace(t.KeyId) && keyMap.ContainsKey(t.KeyId))
                    {
                        t.ApplyKey(keyMap[t.KeyId]);
                    }
                    else if (string.IsNullOrWhiteSpace(t.KeyId) && !string.IsNullOrWhiteSpace(t.BaseUrl))
                    {
                        // Auto-group legacy tiers into Keys if keys array wasn't present
                        ApiKeyEntry matchedKey = null;
                        foreach (var ek in cfg.Keys)
                        {
                            if (string.Equals(ek.BaseUrl, t.BaseUrl, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(ek.ApiKey, t.ApiKey, StringComparison.Ordinal) &&
                                string.Equals(ek.Dialect, t.Dialect, StringComparison.OrdinalIgnoreCase))
                            {
                                matchedKey = ek;
                                break;
                            }
                        }
                        if (matchedKey == null)
                        {
                            matchedKey = new ApiKeyEntry
                            {
                                Id = "key-" + (cfg.Keys.Count + 1),
                                Label = t.Provider + " Account " + (cfg.Keys.Count + 1),
                                Description = "Auto-grouped account",
                                Provider = t.Provider,
                                Dialect = t.Dialect,
                                BaseUrl = t.BaseUrl,
                                ApiKey = t.ApiKey,
                                ApiVersion = t.ApiVersion,
                                CustomHeadersJson = t.CustomHeadersJson
                            };
                            cfg.Keys.Add(matchedKey);
                            keyMap[matchedKey.Id] = matchedKey;
                        }
                        t.ApplyKey(matchedKey);
                    }
                    cfg.Tiers.Add(t);
                }
            }

            var mcArr = JsonHelper.Arr(d, "model_clubs");
            if (mcArr != null)
            {
                for (int i = 0; i < mcArr.Length; i++)
                {
                    var mcd = mcArr[i] as Dictionary<string, object>;
                    if (mcd != null) cfg.ModelClubs.Add(ModelClubEntry.FromDict(mcd, i));
                }
            }

            var rlArr = JsonHelper.Arr(d, "routing_lists");
            if (rlArr != null)
            {
                for (int i = 0; i < rlArr.Length; i++)
                {
                    var rld = rlArr[i] as Dictionary<string, object>;
                    if (rld != null) cfg.RoutingLists.Add(RoutingListConfig.FromDict(rld, i));
                }
            }
            cfg.NormalizeRoutingLists();
            return cfg;
        }

        public Dictionary<string, object> ToDict()
        {
            var keysOut = new List<object>();
            foreach (var k in Keys) keysOut.Add(k.ToDict());
            var tiersList = new List<object>();
            foreach (var t in Tiers) tiersList.Add(t.ToDict());
            var clubsOut = new List<object>();
            foreach (var mc in ModelClubs) clubsOut.Add(mc.ToDict());
            var rlOut = new List<object>();
            foreach (var rl in RoutingLists) rlOut.Add(rl.ToDict());
            return new Dictionary<string, object>
            {
                { "routing_mode", RoutingMode },
                { "routing_algo", RoutingAlgo },
                { "selected_tier_id", SelectedTierId },
                { "fallback_from_pinned", FallbackFromPinned },
                { "cooldown_rate_limit_sec", CooldownRateLimitSec },
                { "cooldown_error_sec", CooldownErrorSec },
                { "cooldown_auth_sec", CooldownAuthSec },
                { "request_timeout_sec", RequestTimeoutSec },
                { "router_engine", RouterEngine },
                { "freellmapi_url", FreeLlmApiUrl },
                { "freellmapi_api_key", FreeLlmApiKey },
                { "freellmapi_fallback_to_builtin", FreeLlmApiFallbackToBuiltin },
                { "compression_mode", CompressionMode },
                { "self_healing_enabled", SelfHealingEnabled },
                { "stream_continuation_enabled", StreamContinuationEnabled },
                { "loop_guard_enabled", LoopGuardEnabled },
                { "auto_complexity_enabled", AutoComplexityEnabled },
                { "keys", keysOut.ToArray() },
                { "tiers", tiersList.ToArray() },
                { "model_clubs", clubsOut.ToArray() },
                { "routing_lists", rlOut.ToArray() }
            };
        }
    }

    internal static class Program
    {
        private static int _port = 11437;
        private static string _configPath = "";
        private static string _metricsPath = "";
        private static string _portFilePath = "";
        private static string _uiPath = "";
        private static string _logPath = "";

        private static readonly object _cfgLock = new object();
        private static readonly object _stateLock = new object();
        private static readonly object _metricsLock = new object();
        private static readonly object _logLock = new object();

        private static RouterConfig _config = RouterConfig.CreateDefault();
        private static readonly Dictionary<string, TierHealthState> _health = new Dictionary<string, TierHealthState>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, QuotaHeadroomEntry> _quotaHeadrooms = new Dictionary<string, QuotaHeadroomEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, StickySessionEntry> _stickySessions = new Dictionary<string, StickySessionEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ThoughtSigEntry> _thoughtSigs = new Dictionary<string, ThoughtSigEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ClaudeThinkingEntry> _claudeThinking = new Dictionary<string, ClaudeThinkingEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, LearnedModelCap> _learnedCaps = new Dictionary<string, LearnedModelCap>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, RetiredTierEntry> _retiredTiers = new Dictionary<string, RetiredTierEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ProviderCircuitState> _providerBreakers = new Dictionary<string, ProviderCircuitState>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _deprecatedModelAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "gemini-pro", "gemini-2.5-pro" },
            { "gemini-1.5-pro", "gemini-2.5-pro" },
            { "gemini-1.5-flash", "gemini-2.5-flash" },
            { "gemini-2.0-flash", "gemini-2.5-flash" },
            { "claude-3-opus-20240229", "claude-opus-4-8" },
            { "claude-3-sonnet-20240229", "claude-sonnet-4-6" },
            { "claude-3-5-sonnet-latest", "claude-sonnet-4-6" },
            { "claude-3-5-haiku-latest", "claude-haiku-4-5-20251001" },
            { "deepseek-v4-flash-free", "deepseek-v4.1-flash-free" },
            { "mimo-v2.5-free", "mimo-v2.6-flash-free" },
            { "llama-3.3", "llama-3.3-70b-versatile" },
            { "llama-3-70b", "llama-3.3-70b-versatile" }
        };
        private static readonly Dictionary<int, int> _threadRetryAfterSec = new Dictionary<int, int>();
        private static readonly Dictionary<int, bool> _threadForceFreshSocket = new Dictionary<int, bool>();
        private static readonly Dictionary<int, HttpWebRequest> _threadActiveReq = new Dictionary<int, HttpWebRequest>();
        private static readonly Dictionary<string, int> _keyInFlight = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Queue<DateTime>> _keyRpmWindow = new Dictionary<string, Queue<DateTime>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CachedResponseEntry> _responseCache = new Dictionary<string, CachedResponseEntry>(StringComparer.Ordinal);
        private static readonly Random _rng = new Random();
        private static readonly Dictionary<string, TierLatencyWindow> _latencyWindows = new Dictionary<string, TierLatencyWindow>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _rrOffsets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<long, ActiveRouteEntry> _activeRoutes = new Dictionary<long, ActiveRouteEntry>();
        private static long _nextActiveReqId = 0;
        private static readonly List<Dictionary<string, object>> _recentEvents = new List<Dictionary<string, object>>();

        private static long _totalRequests = 0;
        private static long _totalFailovers = 0;
        private static string _lastActiveTierId = "";
        private static string _lastActiveTierName = "";

        static int Main(string[] args)
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            ServicePointManager.DefaultConnectionLimit = 128;
            ServicePointManager.Expect100Continue = false;
            try { ThreadPool.SetMinThreads(64, 64); } catch { }

            string exeDir = Path.GetDirectoryName(typeof(Program).Assembly.Location) ?? Environment.CurrentDirectory;
            string modRoot = Path.GetFullPath(Path.Combine(exeDir, ".."));
            string modUi = Path.Combine(modRoot, "ui", "cloud-config.html");
            string modCfgDir = Path.Combine(modRoot, "config");
            if (File.Exists(modUi) || Directory.Exists(modCfgDir))
            {
                _configPath = Path.Combine(modRoot, "config", "cloud_tiers.json");
                _metricsPath = Path.Combine(modRoot, "config", "router_metrics.json");
                _portFilePath = Path.Combine(modRoot, "logs", "cloud_router.port");
                _uiPath = modUi;
                _logPath = Path.Combine(modRoot, "logs", "cloud_router.log");
            }
            else
            {
                string kitRoot = Path.GetFullPath(Path.Combine(exeDir, "..", ".."));
                _configPath = Path.Combine(kitRoot, "agent", "config", "cloud_tiers.json");
                _metricsPath = Path.Combine(kitRoot, "agent", "data", "router_metrics.json");
                _portFilePath = Path.Combine(kitRoot, "logs", "cloud_router.port");
                _uiPath = Path.Combine(kitRoot, "scripts", "ui", "cloud-config.html");
                _logPath = Path.Combine(kitRoot, "logs", "cloud_router.log");
            }

            string defaultConfigPath = _configPath;
            bool customCfgPath = false;
            bool customMetricsPath = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out _port);
                else if (args[i] == "--config" && i + 1 < args.Length)
                {
                    string passedCfg = Path.GetFullPath(args[++i]);
                    customCfgPath = !string.Equals(passedCfg, defaultConfigPath, StringComparison.OrdinalIgnoreCase);
                    _configPath = passedCfg;
                }
                else if (args[i] == "--metrics" && i + 1 < args.Length) { _metricsPath = Path.GetFullPath(args[++i]); customMetricsPath = true; }
                else if (args[i] == "--ui" && i + 1 < args.Length) _uiPath = Path.GetFullPath(args[++i]);
                else if (args[i] == "--log" && i + 1 < args.Length) _logPath = Path.GetFullPath(args[++i]);
            }
            if (customCfgPath && !customMetricsPath)
                _metricsPath = Path.Combine(Path.GetDirectoryName(_configPath) ?? exeDir, "router_metrics.json");

            LoadConfigFromDisk();
            LoadMetricsFromDisk();

            var listener = new HttpListener();
            listener.Prefixes.Add(string.Format("http://127.0.0.1:{0}/", _port));
            try
            {
                listener.Start();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Failed to bind CloudRouterProxy on 127.0.0.1:" + _port + ": " + ex.Message);
                return 1;
            }

            Log("CloudRouterProxy listening on http://127.0.0.1:" + _port + " (config=" + _configPath + ")");
            Console.WriteLine("CloudRouterProxy ready on http://127.0.0.1:" + _port);
            if (!customCfgPath)
            {
                try
                {
                    string pDir = Path.GetDirectoryName(_portFilePath);
                    if (!string.IsNullOrEmpty(pDir) && !Directory.Exists(pDir)) Directory.CreateDirectory(pDir);
                    File.WriteAllText(_portFilePath, _port.ToString(), new UTF8Encoding(false));
                }
                catch { }
            }

            bool stopping = false;
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; stopping = true; listener.Stop(); };

            while (!stopping)
            {
                try
                {
                    var ctx = listener.GetContext();
                    ThreadPool.QueueUserWorkItem(delegate { HandleHttp(ctx); });
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log("Accept error: " + ex.Message);
                }
            }
            return 0;
        }

        private static void Log(string msg)
        {
            if (string.IsNullOrWhiteSpace(_logPath)) return;
            lock (_logLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(_logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + Environment.NewLine, new UTF8Encoding(false));
                }
                catch { }
            }
        }

        private static void RecordEvent(string kind, string tierId, string tierName, string detail, int statusCode = 0)
        {
            lock (_stateLock)
            {
                _recentEvents.Insert(0, new Dictionary<string, object>
                {
                    { "ts", DateTime.UtcNow.ToString("o") },
                    { "kind", kind },
                    { "tier_id", tierId ?? "" },
                    { "tier_name", tierName ?? "" },
                    { "status", statusCode },
                    { "detail", detail ?? "" }
                });
                if (_recentEvents.Count > 40) _recentEvents.RemoveAt(_recentEvents.Count - 1);
            }
        }

        private static void LoadConfigFromDisk()
        {
            lock (_cfgLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(_configPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    if (!File.Exists(_configPath))
                    {
                        _config = RouterConfig.CreateDefault();
                        SaveConfigLocked(_config);
                        return;
                    }
                    string raw = File.ReadAllText(_configPath, Encoding.UTF8);
                    var parsed = JsonHelper.ParseDict(raw);
                    _config = RouterConfig.FromDict(parsed);
                }
                catch (Exception ex)
                {
                    Log("Failed loading config: " + ex.Message);
                    if (_config == null) _config = RouterConfig.CreateDefault();
                }
            }
        }

        private static void SaveConfigLocked(RouterConfig cfg)
        {
            string dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string json = JsonHelper.Serialize(cfg.ToDict());
            string tmp = _configPath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(_configPath)) File.Delete(_configPath);
            File.Move(tmp, _configPath);
        }

        private static RouterConfig GetConfigSnapshot()
        {
            lock (_cfgLock)
            {
                return RouterConfig.FromDict(_config.ToDict());
            }
        }

        private static byte[] ReadBody(Stream s)
        {
            if (s == null) return new byte[0];
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static void WriteJson(HttpListenerResponse resp, int status, object payload)
        {
            try
            {
                resp.StatusCode = status;
                resp.ContentType = "application/json; charset=utf-8";
                resp.Headers["Cache-Control"] = "no-store";
                byte[] bytes = Encoding.UTF8.GetBytes(JsonHelper.Serialize(payload));
                resp.ContentLength64 = bytes.Length;
                resp.OutputStream.Write(bytes, 0, bytes.Length);
                resp.Close();
            }
            catch { }
        }

        private static void WriteHtml(HttpListenerResponse resp, int status, string html)
        {
            try
            {
                resp.StatusCode = status;
                resp.ContentType = "text/html; charset=utf-8";
                resp.Headers["Cache-Control"] = "no-store";
                byte[] bytes = Encoding.UTF8.GetBytes(html);
                resp.ContentLength64 = bytes.Length;
                resp.OutputStream.Write(bytes, 0, bytes.Length);
                resp.Close();
            }
            catch { }
        }

        /// <summary>
        /// Only this computer's own programs and local pages. A web page the owner happens to visit can send
        /// requests to 127.0.0.1 (its Origin gives it away), or point its own name at this address (the Host does).
        /// </summary>
        private static bool IsLocalRequest(HttpListenerRequest req)
        {
            string origin = req.Headers["Origin"];
            Uri from;
            if (!string.IsNullOrEmpty(origin) &&
                (!Uri.TryCreate(origin, UriKind.Absolute, out from) || !IsLoopbackName(from.Host))) return false;
            string host = req.Headers["Host"] ?? "";
            int colon = host.LastIndexOf(':');
            if (colon > host.LastIndexOf(']')) host = host.Substring(0, colon);
            return IsLoopbackName(host);
        }

        private static bool IsLoopbackName(string name)
        {
            switch ((name ?? "").ToLowerInvariant())
            {
                case "127.0.0.1":
                case "localhost":
                case "::1":
                case "[::1]":
                case "tauri.localhost":
                    return true;
                default:
                    return false;
            }
        }

        private static void HandleHttp(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var resp = ctx.Response;
            try
            {
                string rawUrl = req.RawUrl ?? "/";
                string path = rawUrl;
                int qIdx = path.IndexOf('?');
                if (qIdx >= 0) path = path.Substring(0, qIdx);
                string method = req.HttpMethod.ToUpperInvariant();

                if (!IsLocalRequest(req)) { resp.StatusCode = 403; resp.Close(); return; }
                string origin = req.Headers["Origin"] ?? "";
                bool isLoopbackOrigin = true; // anything else was refused just above
                if (isLoopbackOrigin && !string.IsNullOrEmpty(origin))
                    resp.Headers["Access-Control-Allow-Origin"] = origin;
                resp.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
                resp.Headers["Access-Control-Allow-Headers"] = "Content-Type, Authorization, X-Task-Complexity, X-Preferred-Model, X-Route-Slug, X-Session-Id, X-Router-Compress, X-Router-Engine, Mcp-Session-Id, x-api-key, anthropic-version, anthropic-beta, x-goog-api-key";
                if (method == "OPTIONS")
                {
                    resp.StatusCode = isLoopbackOrigin ? 204 : 403;
                    resp.Close();
                    return;
                }

                if (method == "GET" && (path == "/" || path == "/index.html"))
                {
                    ServeUi(resp);
                    return;
                }
                if (method == "GET" && path == "/health")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "port", _port } });
                    return;
                }
                if (method == "GET" && path == "/api/presets")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "presets", GetProviderPresets() } });
                    return;
                }
                if (method == "GET" && path == "/api/config")
                {
                    if (!isLoopbackOrigin)
                    {
                        WriteJson(resp, 403, new Dictionary<string, object> { { "ok", false }, { "error", "Cross-origin access to /api/config denied" } });
                        return;
                    }
                    LoadConfigFromDisk();
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "config_path", _configPath }, { "config", GetConfigSnapshot().ToDict() } });
                    return;
                }
                if (method == "POST" && path == "/api/config")
                {
                    if (!isLoopbackOrigin)
                    {
                        WriteJson(resp, 403, new Dictionary<string, object> { { "ok", false }, { "error", "Cross-origin access to /api/config denied" } });
                        return;
                    }
                    byte[] body = ReadBody(req.InputStream);
                    var dict = JsonHelper.ParseDict(Encoding.UTF8.GetString(body));
                    if (dict == null)
                    {
                        WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Invalid JSON body" } });
                        return;
                    }
                    var newCfg = RouterConfig.FromDict(dict);
                    lock (_cfgLock)
                    {
                        _config = newCfg;
                        SaveConfigLocked(_config);
                    }
                    Log("Configuration saved (" + newCfg.Tiers.Count + " tier(s), mode=" + newCfg.RoutingMode + ").");
                    RecordEvent("config", "", "", "Saved " + newCfg.Tiers.Count + " tier(s), routing=" + newCfg.RoutingMode);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "config", newCfg.ToDict() } });
                    return;
                }
                if (method == "GET" && path == "/api/status")
                {
                    WriteJson(resp, 200, BuildStatusPayload());
                    return;
                }
                if (method == "GET" && path == "/api/routing/endpoints")
                {
                    WriteJson(resp, 200, BuildRoutingEndpointsPayload());
                    return;
                }
                if (method == "POST" && path == "/api/reset-cooldowns")
                {
                    lock (_stateLock)
                    {
                        _health.Clear();
                        _providerBreakers.Clear();
                    }
                    RecordEvent("cooldown_reset", "", "", "All tier cooldowns and provider circuit breakers cleared.");
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true } });
                    return;
                }
                if (method == "POST" && path == "/api/unretire-tier")
                {
                    byte[] body = ReadBody(req.InputStream);
                    var dict = JsonHelper.ParseDict(Encoding.UTF8.GetString(body));
                    string tid = dict != null ? JsonHelper.Str(dict, "tier_id", "").Trim() : "";
                    lock (_metricsLock)
                    {
                        if (string.IsNullOrEmpty(tid)) _retiredTiers.Clear();
                        else _retiredTiers.Remove(tid);
                        SaveMetricsLocked();
                    }
                    RecordEvent("unretire", tid, tid, string.IsNullOrEmpty(tid) ? "Cleared all retired model flags." : "Re-enabled retired model tier.");
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true } });
                    return;
                }
                if (method == "POST" && path == "/api/reset-learned-caps")
                {
                    lock (_metricsLock)
                    {
                        _learnedCaps.Clear();
                        SaveMetricsLocked();
                    }
                    RecordEvent("learned_caps_reset", "", "", "Cleared all learned model parameter ceilings and strip rules.");
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true } });
                    return;
                }
                if (method == "POST" && path == "/api/test-freellmapi")
                {
                    byte[] body = ReadBody(req.InputStream);
                    var dict = JsonHelper.ParseDict(Encoding.UTF8.GetString(body));
                    string testUrl = dict != null ? JsonHelper.Str(dict, "url", "").Trim().TrimEnd('/') : "";
                    string testKey = dict != null ? JsonHelper.Str(dict, "api_key", "").Trim() : "";
                    var cfgSnap = GetConfigSnapshot();
                    if (string.IsNullOrWhiteSpace(testUrl)) testUrl = cfgSnap.FreeLlmApiUrl;
                    if (string.IsNullOrWhiteSpace(testKey)) testKey = cfgSnap.FreeLlmApiKey;
                    WriteJson(resp, 200, TestFreeLlmApiLive(testUrl, testKey));
                    return;
                }
                if (method == "POST" && path == "/api/test-tier")
                {
                    byte[] body = ReadBody(req.InputStream);
                    var dict = JsonHelper.ParseDict(Encoding.UTF8.GetString(body));
                    if (dict == null)
                    {
                        WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Invalid JSON body" } });
                        return;
                    }
                    var tier = TierConfig.FromDict(dict, 0);
                    if (!string.IsNullOrWhiteSpace(tier.KeyId))
                    {
                        var snap = GetConfigSnapshot();
                        foreach (var k in snap.Keys)
                        {
                            if (string.Equals(k.Id, tier.KeyId, StringComparison.OrdinalIgnoreCase))
                            {
                                tier.ApplyKey(k);
                                break;
                            }
                        }
                    }
                    var resTest = TestTierLive(tier);
                    // Persist test outcome into 50-request reliability & latency window if this is a configured tier
                    if (!string.IsNullOrWhiteSpace(tier.Id))
                    {
                        bool testOk = false;
                        if (resTest.ContainsKey("ok")) testOk = Convert.ToBoolean(resTest["ok"]);
                        long testMs = resTest.ContainsKey("latency_ms") ? Convert.ToInt64(resTest["latency_ms"]) : 0;
                        RecordTierOutcome(tier.Id, testOk, testMs);
                        if (testOk)
                        {
                            ClearTierRetirement(tier.Id);
                            MarkTierSuccess(tier);
                        }
                    }
                    WriteJson(resp, 200, resTest);
                    return;
                }
                if (method == "GET" && path == "/v1/models")
                {
                    HandleListModels(resp);
                    return;
                }
                if (method == "POST" && path == "/v1/messages")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleAnthropicMessages(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path == "/v1/messages/count_tokens")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleAnthropicCountTokens(resp, body);
                    return;
                }
                if (method == "POST" && path == "/v1/chat/completions")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleChatCompletions(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path == "/v1/responses")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleOpenAiResponses(resp, body, req.Headers);
                    return;
                }
                if (method == "GET" && (path == "/v1beta/models" || path == "/v1beta/models/"))
                {
                    HandleGeminiListModels(resp);
                    return;
                }
                if (method == "POST" && path.StartsWith("/v1beta/models/", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleGeminiInbound(path, rawUrl, resp, body, req.Headers);
                    return;
                }
                if (method == "GET" && path == "/api/version")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "version", "0.9.9" } });
                    return;
                }
                if (method == "GET" && path == "/api/tags")
                {
                    HandleOllamaTags(resp);
                    return;
                }
                if (method == "POST" && path == "/api/chat")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleOllamaChat(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && (path == "/api/embed" || path == "/api/embeddings"))
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleEmbeddings(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path == "/v1/embeddings")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleEmbeddings(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && (path == "/v1/rerank" || path == "/rerank" || path == "/v2/rerank"))
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleUnifiedRouteHttp("rerank", resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path == "/v1/audio/speech")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleOpenAiSpeech(resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path == "/v1/audio/transcriptions")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleOpenAiTranscription(req, resp, body);
                    return;
                }
                if (method == "POST" && path == "/v1/videos/generations")
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleUnifiedRouteHttp("video", resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && path.StartsWith("/route/", StringComparison.OrdinalIgnoreCase))
                {
                    string slug = path.Substring(7).Trim('/');
                    byte[] body = ReadBody(req.InputStream);
                    HandleUnifiedRouteHttp(slug, resp, body, req.Headers);
                    return;
                }
                if (method == "POST" && (path == "/mcp" || path == "/api/mcp"))
                {
                    byte[] body = ReadBody(req.InputStream);
                    HandleHttpMcp(resp, body);
                    return;
                }

                WriteJson(resp, 404, new Dictionary<string, object> { { "error", new Dictionary<string, object> { { "message", "Not found: " + path } } } });
            }
            catch (HttpListenerException) { }
            catch (Exception ex)
            {
                Log("HTTP error: " + ex);
                WriteJson(resp, 500, new Dictionary<string, object> { { "error", new Dictionary<string, object> { { "message", ex.Message } } } });
            }
        }

        private static void ServeUi(HttpListenerResponse resp)
        {
            if (File.Exists(_uiPath))
            {
                WriteHtml(resp, 200, File.ReadAllText(_uiPath, Encoding.UTF8));
                return;
            }
            WriteHtml(resp, 200, "<html><body style='background:#0d1117;color:#e6edf3;font-family:sans-serif;padding:32px'><h2>Cloud Router Proxy Running</h2><p>UI file not found at: " + WebUtility.HtmlEncode(_uiPath) + "</p></body></html>");
        }

        private static object[] GetProviderPresets()
        {
            return new object[]
            {
                Preset("openrouter", "OpenRouter (Multi-Model Aggregator)", "openai", "https://openrouter.ai/api/v1", "anthropic/claude-sonnet-4", 200000, 16384),
                Preset("anthropic", "Anthropic Claude (Official Messages API)", "anthropic", "https://api.anthropic.com", "claude-sonnet-4-20250514", 200000, 16384),
                Preset("gemini", "Google Gemini (Native v1beta API)", "gemini", "https://generativelanguage.googleapis.com", "gemini-2.5-pro", 1000000, 32768),
                Preset("gemini-openai", "Google Gemini (OpenAI-Compatible)", "openai", "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-2.5-flash", 1000000, 32768),
                Preset("openai", "OpenAI (Official API)", "openai", "https://api.openai.com/v1", "gpt-4.1", 128000, 16384),
                Preset("deepseek", "DeepSeek API", "openai", "https://api.deepseek.com/v1", "deepseek-chat", 128000, 8192),
                Preset("groq", "Groq (Ultra-Fast Inference)", "openai", "https://api.groq.com/openai/v1", "llama-3.3-70b-versatile", 128000, 8192),
                Preset("together", "Together AI", "openai", "https://api.together.xyz/v1", "Qwen/Qwen3-Coder-480B-A35B-Instruct-FP8", 256000, 16384),
                Preset("fireworks", "Fireworks AI", "openai", "https://api.fireworks.ai/inference/v1", "accounts/fireworks/models/deepseek-v3p1", 128000, 16384),
                Preset("xai", "xAI (Grok)", "openai", "https://api.x.ai/v1", "grok-3", 131072, 16384),
                Preset("mistral", "Mistral AI (Codestral / Mistral)", "openai", "https://api.mistral.ai/v1", "codestral-latest", 256000, 16384),
                Preset("cerebras", "Cerebras Inference", "openai", "https://api.cerebras.ai/v1", "qwen-3-coder-480b", 128000, 16384),
                Preset("nvidia-nim", "NVIDIA NIM", "openai", "https://integrate.api.nvidia.com/v1", "qwen/qwen3-235b-a22b", 128000, 8192),
                Preset("siliconflow", "SiliconFlow", "openai", "https://api.siliconflow.cn/v1", "Qwen/Qwen2.5-Coder-32B-Instruct", 128000, 8192),
                Preset("perplexity", "Perplexity Sonar", "openai", "https://api.perplexity.ai", "sonar-pro", 128000, 8192),
                Preset("ollama-cloud", "Ollama Cloud / Remote Ollama", "openai", "https://ollama.com/v1", "qwen3-coder:480b-cloud", 128000, 16384),
                Preset("azure-openai", "Azure OpenAI Service", "azure-openai", "https://YOUR-RESOURCE.openai.azure.com", "gpt-4o", 128000, 16384),
                Preset("custom-openai", "Custom OpenAI-Compatible Endpoint", "openai", "http://127.0.0.1:8000/v1", "custom-model", 128000, 16384),
                Preset("custom-anthropic", "Custom Anthropic-Compatible Endpoint", "anthropic", "https://api.anthropic.com", "claude-sonnet-4-20250514", 200000, 16384),
                Preset("custom-gemini", "Custom Gemini-Compatible Endpoint", "gemini", "https://generativelanguage.googleapis.com", "gemini-2.5-pro", 1000000, 32768)
            };
        }

        private static Dictionary<string, object> Preset(string id, string label, string dialect, string baseUrl, string sampleModel, int ctx, int outLim)
        {
            return new Dictionary<string, object>
            {
                { "provider", id },
                { "label", label },
                { "dialect", dialect },
                { "base_url", baseUrl },
                { "sample_model", sampleModel },
                { "context_limit", ctx },
                { "output_limit", outLim }
            };
        }

        private static bool IsKeyEnabled(RouterConfig cfg, string keyId)
        {
            if (cfg == null || cfg.Keys == null || string.IsNullOrWhiteSpace(keyId)) return true;
            foreach (var k in cfg.Keys)
            {
                if (string.Equals(k.Id, keyId, StringComparison.Ordinal))
                    return k.Enabled;
            }
            return true;
        }

        private static Dictionary<string, object> BuildStatusPayload()
        {
            var cfg = GetConfigSnapshot();
            var now = DateTime.UtcNow;
            var tierStatuses = new List<object>();
            var activeRoutesOut = new List<object>();
            var activeTierIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (_stateLock)
            {
                var pruneIds = new List<long>();
                foreach (var kv in _activeRoutes)
                {
                    var ar = kv.Value;
                    if (ar.CompletedUtc != DateTime.MinValue && (now - ar.CompletedUtc).TotalMilliseconds > 1000)
                    {
                        pruneIds.Add(kv.Key);
                        continue;
                    }
                    if (!string.IsNullOrWhiteSpace(ar.TierId))
                        activeTierIdSet.Add(ar.TierId);
                    activeRoutesOut.Add(new Dictionary<string, object>
                    {
                        { "req_id", ar.ReqId },
                        { "tier_id", ar.TierId },
                        { "model", ar.Model },
                        { "key_id", ar.KeyId },
                        { "group_name", ar.GroupName },
                        { "kind", ar.Kind },
                        { "in_flight", ar.CompletedUtc == DateTime.MinValue }
                    });
                }
                foreach (long pid in pruneIds) _activeRoutes.Remove(pid);

                foreach (var t in cfg.Tiers)
                {
                    TierHealthState st;
                    _health.TryGetValue(t.Id, out st);
                    double cooldownRem = (st != null && st.CooldownUntilUtc > now) ? Math.Ceiling((st.CooldownUntilUtc - now).TotalSeconds) : 0;
                    string brState; int brRem;
                    GetProviderBreakerInfoLocked(t, out brState, out brRem);
                    double avgMs = 0;
                    int sampCount = 0;
                    int totalSamples = 0;
                    double reliabilityPct = 0;
                    bool isRetired = false;
                    string retiredReason = "";
                    int learnedMaxTok = 0;
                    string[] learnedStrips = new string[0];
                    TierLatencyWindow lw;
                    lock (_metricsLock)
                    {
                        if (_latencyWindows.TryGetValue(t.Id, out lw) && lw != null)
                        {
                            avgMs = lw.AvgLatencyMs;
                            sampCount = lw.SuccessSamples;
                            totalSamples = lw.Outcomes.Count;
                            reliabilityPct = lw.ReliabilityPct;
                        }
                        RetiredTierEntry retEnt;
                        if (_retiredTiers.TryGetValue(t.Id, out retEnt) && retEnt != null && retEnt.Retired)
                        {
                            isRetired = true;
                            retiredReason = retEnt.Reason ?? "Model retired/unavailable";
                        }
                        LearnedModelCap lc;
                        if (_learnedCaps.TryGetValue(GetLearnedCapKey(t), out lc) && lc != null)
                        {
                            learnedMaxTok = lc.MaxTokensCap;
                            if (lc.StripFields != null && lc.StripFields.Count > 0)
                            {
                                learnedStrips = new string[lc.StripFields.Count];
                                lc.StripFields.CopyTo(learnedStrips);
                            }
                        }
                    }
                    tierStatuses.Add(new Dictionary<string, object>
                    {
                        { "id", t.Id },
                        { "key_id", t.KeyId },
                        { "key_label", t.KeyLabel },
                        { "name", t.Name },
                        { "provider", t.Provider },
                        { "dialect", t.Dialect },
                        { "model", t.Model },
                        { "enabled", t.Enabled && IsKeyEnabled(cfg, t.KeyId) },
                        { "key_enabled", IsKeyEnabled(cfg, t.KeyId) },
                        { "in_cooldown", cooldownRem > 0 },
                        { "cooldown_remaining_sec", cooldownRem },
                        { "cooldown_source", st != null ? st.CooldownSource : "" },
                        { "breaker_state", brState },
                        { "breaker_remaining_sec", brRem },
                        { "retired", isRetired },
                        { "retired_reason", retiredReason },
                        { "learned_max_tokens", learnedMaxTok },
                        { "learned_stripped_fields", learnedStrips },
                        { "last_status", st != null ? st.LastStatusCode : 0 },
                        { "last_error", st != null ? st.LastError : "" },
                        { "success_count", st != null ? st.SuccessCount : 0 },
                        { "failure_count", st != null ? st.FailureCount : 0 },
                        { "avg_latency_ms", avgMs },
                        { "latency_samples", sampCount },
                        { "total_samples", totalSamples },
                        { "reliability_pct", reliabilityPct }
                    });
                }

                var breakersOut = new List<object>();
                foreach (var bkv in _providerBreakers)
                {
                    var br = bkv.Value;
                    if (br == null) continue;
                    string effState = br.State;
                    int bRem = 0;
                    if (effState == "OPEN")
                    {
                        if (br.OpenUntilUtc > now) bRem = (int)Math.Ceiling((br.OpenUntilUtc - now).TotalSeconds);
                        else effState = "HALF_OPEN";
                    }
                    if (effState != "CLOSED" || br.InfraFailures > 0)
                    {
                        breakersOut.Add(new Dictionary<string, object>
                        {
                            { "key", bkv.Key },
                            { "state", effState },
                            { "open_remaining_sec", bRem },
                            { "infra_failures", br.InfraFailures }
                        });
                    }
                }

                var activeTierIdsArr = new string[activeTierIdSet.Count];
                activeTierIdSet.CopyTo(activeTierIdsArr);

                return new Dictionary<string, object>
                {
                    { "ok", true },
                    { "port", _port },
                    { "routing_mode", cfg.RoutingMode },
                    { "routing_algo", cfg.RoutingAlgo },
                    { "router_engine", cfg.RouterEngine },
                    { "compression_mode", cfg.CompressionMode },
                    { "self_healing_enabled", cfg.SelfHealingEnabled },
                    { "stream_continuation_enabled", cfg.StreamContinuationEnabled },
                    { "loop_guard_enabled", cfg.LoopGuardEnabled },
                    { "auto_complexity_enabled", cfg.AutoComplexityEnabled },
                    { "selected_tier_id", cfg.SelectedTierId },
                    { "total_requests", Interlocked.Read(ref _totalRequests) },
                    { "total_failovers", Interlocked.Read(ref _totalFailovers) },
                    { "last_active_tier_id", _lastActiveTierId },
                    { "last_active_tier_name", _lastActiveTierName },
                    { "active_tier_ids", activeTierIdsArr },
                    { "active_routes", activeRoutesOut.ToArray() },
                    { "provider_breakers", breakersOut.ToArray() },
                    { "tiers", tierStatuses.ToArray() },
                    { "events", _recentEvents.ToArray() }
                };
            }
        }

        private static void HandleListModels(HttpListenerResponse resp)
        {
            var cfg = GetConfigSnapshot();
            var data = new List<object>();
            data.Add(new Dictionary<string, object>
            {
                { "id", "auto/waterfall" },
                { "object", "model" },
                { "owned_by", "cloud-router" }
            });
            foreach (var rl in cfg.RoutingLists)
            {
                if (string.Equals(rl.Kind, "chat", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rl.Kind, "coding", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rl.Kind, "custom", StringComparison.OrdinalIgnoreCase))
                {
                    data.Add(new Dictionary<string, object>
                    {
                        { "id", "route/" + rl.Slug },
                        { "object", "model" },
                        { "owned_by", "cloud-router-list" }
                    });
                }
            }
            foreach (var t in cfg.Tiers)
            {
                if (!t.Enabled || !IsKeyEnabled(cfg, t.KeyId)) continue;
                if (string.Equals(t.ModelType, "audio", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.ModelType, "embeddings", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.ModelType, "rerank", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.ModelType, "video", StringComparison.OrdinalIgnoreCase)) continue;
                data.Add(new Dictionary<string, object>
                {
                    { "id", "tier/" + t.Id },
                    { "object", "model" },
                    { "owned_by", t.Provider }
                });
            }
            WriteJson(resp, 200, new Dictionary<string, object>
            {
                { "object", "list" },
                { "data", data.ToArray() }
            });
        }

        private static void LoadMetricsFromDisk()
        {
            lock (_metricsLock)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(_metricsPath) || !File.Exists(_metricsPath)) return;
                    var parsed = JsonHelper.ParseDict(File.ReadAllText(_metricsPath, Encoding.UTF8));
                    if (parsed == null) return;
                    var latDict = JsonHelper.Dict(parsed, "tier_latencies");
                    if (latDict != null)
                    {
                        _latencyWindows.Clear();
                        foreach (var kv in latDict)
                        {
                            var wd = kv.Value as Dictionary<string, object>;
                            if (wd == null) continue;
                            var win = new TierLatencyWindow();
                            var outArr = JsonHelper.Arr(wd, "outcomes");
                            if (outArr != null)
                            {
                                foreach (var item in outArr)
                                {
                                    var od = item as Dictionary<string, object>;
                                    if (od == null) continue;
                                    bool okVal = JsonHelper.Bool(od, "ok", true);
                                    long ms = JsonHelper.Int(od, "ms", 1);
                                    win.AddSample(ms, okVal);
                                }
                            }
                            else
                            {
                                var arr = JsonHelper.Arr(wd, "samples");
                                if (arr != null)
                                {
                                    foreach (var item in arr)
                                    {
                                        long ms;
                                        if (item != null && long.TryParse(Convert.ToString(item), out ms) && ms > 0)
                                            win.AddSample(ms, true);
                                    }
                                }
                            }
                            string lu = JsonHelper.Str(wd, "last_updated_utc", "");
                            if (!string.IsNullOrEmpty(lu)) win.LastUpdatedUtc = lu;
                            _latencyWindows[kv.Key] = win;
                        }
                    }
                    var rrDict = JsonHelper.Dict(parsed, "rr_offsets");
                    if (rrDict != null)
                    {
                        _rrOffsets.Clear();
                        foreach (var kv in rrDict)
                        {
                            int off;
                            if (kv.Value != null && int.TryParse(Convert.ToString(kv.Value), out off))
                                _rrOffsets[kv.Key] = Math.Max(0, off);
                        }
                    }
                    var lcDict = JsonHelper.Dict(parsed, "learned_caps");
                    if (lcDict != null)
                    {
                        _learnedCaps.Clear();
                        foreach (var kv in lcDict)
                        {
                            var d = kv.Value as Dictionary<string, object>;
                            if (d == null) continue;
                            var cap = new LearnedModelCap
                            {
                                MaxTokensCap = JsonHelper.Int(d, "max_tokens_cap", 0),
                                ThinkingBudgetCap = JsonHelper.Int(d, "thinking_budget_cap", 0),
                                LastReason = JsonHelper.Str(d, "last_reason", ""),
                                UpdatedUtc = JsonHelper.Str(d, "updated_utc", "")
                            };
                            var sf = JsonHelper.Arr(d, "strip_fields");
                            if (sf != null)
                            {
                                foreach (var f in sf) if (f != null) cap.StripFields.Add(Convert.ToString(f).Trim());
                            }
                            _learnedCaps[kv.Key] = cap;
                        }
                    }
                    var rtDict = JsonHelper.Dict(parsed, "retired_tiers");
                    if (rtDict != null)
                    {
                        _retiredTiers.Clear();
                        foreach (var kv in rtDict)
                        {
                            var d = kv.Value as Dictionary<string, object>;
                            if (d == null) continue;
                            _retiredTiers[kv.Key] = new RetiredTierEntry
                            {
                                Retired = JsonHelper.Bool(d, "retired", false),
                                ProbableCount = JsonHelper.Int(d, "probable_count", 0),
                                Reason = JsonHelper.Str(d, "reason", ""),
                                RetiredUtc = JsonHelper.Str(d, "retired_utc", "")
                            };
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log("Failed loading metrics: " + ex.Message);
                }
            }
        }

        private static void SaveMetricsLocked()
        {
            if (string.IsNullOrWhiteSpace(_metricsPath)) return;
            try
            {
                string dir = Path.GetDirectoryName(_metricsPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var latOut = new Dictionary<string, object>();
                foreach (var kv in _latencyWindows)
                {
                    var outcomesOut = new object[kv.Value.Outcomes.Count];
                    var okSamples = new List<long>();
                    for (int i = 0; i < kv.Value.Outcomes.Count; i++)
                    {
                        var o = kv.Value.Outcomes[i];
                        outcomesOut[i] = new Dictionary<string, object> { { "ok", o.Ok }, { "ms", o.Ms } };
                        if (o.Ok) okSamples.Add(o.Ms);
                    }
                    latOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "outcomes", outcomesOut },
                        { "samples", okSamples.ToArray() },
                        { "avg_latency_ms", kv.Value.AvgLatencyMs },
                        { "reliability_pct", kv.Value.ReliabilityPct },
                        { "sample_count", kv.Value.SuccessSamples },
                        { "total_samples", kv.Value.Outcomes.Count },
                        { "last_updated_utc", kv.Value.LastUpdatedUtc }
                    };
                }
                var rrOut = new Dictionary<string, object>();
                foreach (var kv in _rrOffsets) rrOut[kv.Key] = kv.Value;

                var lcOut = new Dictionary<string, object>();
                foreach (var kv in _learnedCaps)
                {
                    var sArr = new string[kv.Value.StripFields.Count];
                    kv.Value.StripFields.CopyTo(sArr);
                    lcOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "max_tokens_cap", kv.Value.MaxTokensCap },
                        { "thinking_budget_cap", kv.Value.ThinkingBudgetCap },
                        { "strip_fields", sArr },
                        { "last_reason", kv.Value.LastReason },
                        { "updated_utc", kv.Value.UpdatedUtc }
                    };
                }

                var rtOut = new Dictionary<string, object>();
                foreach (var kv in _retiredTiers)
                {
                    if (!kv.Value.Retired) continue;
                    rtOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "retired", kv.Value.Retired },
                        { "probable_count", kv.Value.ProbableCount },
                        { "reason", kv.Value.Reason },
                        { "retired_utc", kv.Value.RetiredUtc }
                    };
                }

                var root = new Dictionary<string, object>
                {
                    { "tier_latencies", latOut },
                    { "rr_offsets", rrOut },
                    { "learned_caps", lcOut },
                    { "retired_tiers", rtOut }
                };
                string tmp = _metricsPath + ".tmp";
                File.WriteAllText(tmp, JsonHelper.Serialize(root), new UTF8Encoding(false));
                if (File.Exists(_metricsPath)) File.Delete(_metricsPath);
                File.Move(tmp, _metricsPath);
            }
            catch { }
        }

        private static void RecordTierOutcome(string tierId, bool ok, long elapsedMs)
        {
            if (string.IsNullOrWhiteSpace(tierId)) return;
            lock (_metricsLock)
            {
                TierLatencyWindow win;
                if (!_latencyWindows.TryGetValue(tierId, out win))
                {
                    win = new TierLatencyWindow();
                    _latencyWindows[tierId] = win;
                }
                win.AddSample(elapsedMs, ok);
                SaveMetricsLocked();
            }
        }

        private static void RecordTierLatency(string tierId, long elapsedMs)
        {
            RecordTierOutcome(tierId, true, elapsedMs);
        }

        private static bool TryGetTierMetrics(string tierId, out double avgMs, out double reliabilityPct, out int successSamples, out int totalSamples)
        {
            lock (_metricsLock)
            {
                TierLatencyWindow win;
                if (_latencyWindows.TryGetValue(tierId, out win) && win != null && win.Outcomes.Count > 0)
                {
                    avgMs = win.AvgLatencyMs;
                    reliabilityPct = win.ReliabilityPct;
                    successSamples = win.SuccessSamples;
                    totalSamples = win.Outcomes.Count;
                    return true;
                }
            }
            avgMs = double.MaxValue;
            reliabilityPct = 0;
            successSamples = 0;
            totalSamples = 0;
            return false;
        }

        private static bool TryGetAvgLatency(string tierId, out double avgMs, out int sampleCount)
        {
            double rel; int tot;
            bool has = TryGetTierMetrics(tierId, out avgMs, out rel, out sampleCount, out tot);
            return has && sampleCount > 0;
        }

        private static RoutingListConfig FindRoutingList(RouterConfig cfg, string slug)
        {
            if (cfg == null || cfg.RoutingLists == null || string.IsNullOrWhiteSpace(slug)) return null;
            string s = slug.Trim().ToLowerInvariant();
            string sNorm = s.Replace('_', '-');
            foreach (var rl in cfg.RoutingLists)
            {
                if (string.Equals(rl.Slug, s, StringComparison.OrdinalIgnoreCase)) return rl;
                if (string.Equals((rl.Slug ?? "").Replace('_', '-'), sNorm, StringComparison.OrdinalIgnoreCase)) return rl;
            }
            return null;
        }

        private static string NormalizeComplexity(string raw)
        {
            string c = (raw ?? "").Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
            if (c == "extra_high" || c == "extrahigh" || c == "xhigh" || c == "xh") return "xhigh";
            if (c == "high" || c == "h") return "high";
            if (c == "medium" || c == "med" || c == "m") return "medium";
            if (c == "low" || c == "l") return "low";
            return "";
        }

        private static string GetStrHeaderOrBody(System.Collections.Specialized.NameValueCollection headers, Dictionary<string, object> body, string headerName, string bodyKey1, string bodyKey2 = "")
        {
            if (headers != null && !string.IsNullOrWhiteSpace(headerName))
            {
                string hv = headers[headerName];
                if (!string.IsNullOrWhiteSpace(hv)) return hv.Trim();
            }
            if (body != null)
            {
                if (!string.IsNullOrWhiteSpace(bodyKey1))
                {
                    string v1 = JsonHelper.Str(body, bodyKey1, "").Trim();
                    if (!string.IsNullOrWhiteSpace(v1)) return v1;
                }
                if (!string.IsNullOrWhiteSpace(bodyKey2))
                {
                    string v2 = JsonHelper.Str(body, bodyKey2, "").Trim();
                    if (!string.IsNullOrWhiteSpace(v2)) return v2;
                }
            }
            return "";
        }

        private static void ScanPartDictForModality(Dictionary<string, object> pd, HashSet<string> reqInMods)
        {
            if (pd == null) return;
            string pType = JsonHelper.Str(pd, "type", "").Trim().ToLowerInvariant();
            if (pType == "image_url" || pType == "image" || pType == "input_image" || pd.ContainsKey("image_url") || pd.ContainsKey("image"))
                reqInMods.Add("image");
            if (pType == "input_audio" || pType == "audio" || pd.ContainsKey("input_audio") || pd.ContainsKey("audio"))
                reqInMods.Add("audio");
            if (pType == "file" || pType == "document" || pType == "input_file" || pd.ContainsKey("file"))
                reqInMods.Add("document");
            if (pType == "video" || pType == "video_url" || pd.ContainsKey("video_url") || pd.ContainsKey("video"))
                reqInMods.Add("video");
        }

        private static void DetectRequestCapabilities(string listKind, Dictionary<string, object> reqJson, out string detectedKind, out HashSet<string> reqInMods, out HashSet<string> reqOutMods)
        {
            reqInMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            reqOutMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string explicitTask = JsonHelper.Str(reqJson, "task", "");
            if (string.IsNullOrWhiteSpace(explicitTask)) explicitTask = JsonHelper.Str(reqJson, "request_type", "");
            if (string.IsNullOrWhiteSpace(explicitTask)) explicitTask = JsonHelper.Str(reqJson, "type", "");
            explicitTask = explicitTask.Trim().ToLowerInvariant();
            if (explicitTask == "stt") explicitTask = "transcription";

            bool hasMessages = reqJson != null && JsonHelper.Arr(reqJson, "messages") != null;
            bool hasPrompt = reqJson != null && !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "prompt", ""));
            bool hasInput = reqJson != null && reqJson.ContainsKey("input") && reqJson["input"] != null;
            bool inputIsArray = hasInput && (reqJson["input"] is object[] || reqJson["input"] is ArrayList);
            bool hasAudioPayload = reqJson != null && (!string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "audio_base64", "")) ||
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "audio_path", "")) ||
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "file_base64", "")) ||
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "audio_url", "")));
            bool hasVoice = reqJson != null && !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "voice", ""));
            bool hasQueryAndDocs = reqJson != null &&
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "query", "")) &&
                reqJson.ContainsKey("documents") && reqJson["documents"] != null;
            bool hasVideoParams = reqJson != null && (!string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "aspect_ratio", "")) ||
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "duration_sec", "")) ||
                !string.IsNullOrWhiteSpace(JsonHelper.Str(reqJson, "video_prompt", "")));

            if (explicitTask == "video" || explicitTask == "video_generation" || (hasVideoParams && !hasMessages) || (string.Equals(listKind, "video", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(explicitTask) && !hasMessages && !hasAudioPayload && hasPrompt))
            {
                detectedKind = "video";
                reqInMods.Add("text");
                reqOutMods.Add("video");
            }
            else if (explicitTask == "rerank" || (hasQueryAndDocs && !hasMessages && !hasAudioPayload))
            {
                detectedKind = "rerank";
                reqInMods.Add("text");
                reqOutMods.Add("text");
            }
            else if (explicitTask == "embeddings" || (inputIsArray && !hasVoice && !hasAudioPayload && explicitTask != "tts") || (!hasMessages && !hasPrompt && hasInput && !hasVoice && !hasAudioPayload && explicitTask != "tts" && !string.Equals(listKind, "tts", StringComparison.OrdinalIgnoreCase)))
            {
                detectedKind = "embeddings";
                reqInMods.Add("text");
                reqOutMods.Add("text");
            }
            else if (explicitTask == "transcription" || hasAudioPayload)
            {
                detectedKind = "transcription";
                reqInMods.Add("audio");
                reqOutMods.Add("text");
            }
            else if (explicitTask == "tts" || hasVoice || (string.Equals(listKind, "tts", StringComparison.OrdinalIgnoreCase) && hasInput && !hasMessages))
            {
                detectedKind = "tts";
                reqInMods.Add("text");
                reqOutMods.Add("audio");
            }
            else
            {
                detectedKind = string.Equals(listKind, "coding", StringComparison.OrdinalIgnoreCase) ? "coding" : "chat";
                reqInMods.Add("text");
                reqOutMods.Add("text");
            }

            // Scan OpenAI multimodal messages, embeddings/rerank input items, and attachments for modality requirements
            var msgs = reqJson != null ? JsonHelper.Arr(reqJson, "messages") : null;
            if (msgs != null)
            {
                foreach (var mObj in msgs)
                {
                    var md = mObj as Dictionary<string, object>;
                    if (md == null) continue;
                    if (md.ContainsKey("content") && md["content"] is System.Collections.IEnumerable && !(md["content"] is string))
                    {
                        foreach (var pObj in (System.Collections.IEnumerable)md["content"])
                            ScanPartDictForModality(pObj as Dictionary<string, object>, reqInMods);
                    }
                }
            }

            object inputRaw = null;
            if (reqJson != null && reqJson.TryGetValue("input", out inputRaw) && inputRaw != null)
            {
                if (inputRaw is Dictionary<string, object>)
                    ScanPartDictForModality((Dictionary<string, object>)inputRaw, reqInMods);
                else if (inputRaw is System.Collections.IEnumerable && !(inputRaw is string))
                {
                    foreach (var item in (System.Collections.IEnumerable)inputRaw)
                        ScanPartDictForModality(item as Dictionary<string, object>, reqInMods);
                }
            }

            var atts = reqJson != null ? JsonHelper.Arr(reqJson, "attachments") : null;
            if (atts != null)
            {
                foreach (var aObj in atts)
                {
                    var ad = aObj as Dictionary<string, object>;
                    if (ad == null) continue;
                    string aType = JsonHelper.Str(ad, "type", "").Trim().ToLowerInvariant();
                    string mime = JsonHelper.Str(ad, "mime_type", "").Trim().ToLowerInvariant();
                    string fn = JsonHelper.Str(ad, "filename", "").Trim().ToLowerInvariant();
                    if (aType == "image" || mime.StartsWith("image/")) reqInMods.Add("image");
                    else if (aType == "audio" || mime.StartsWith("audio/")) reqInMods.Add("audio");
                    else if (aType == "video" || mime.StartsWith("video/")) reqInMods.Add("video");
                    else if (aType == "document" || aType == "file" || mime == "application/pdf" || fn.EndsWith(".pdf") || fn.EndsWith(".docx")) reqInMods.Add("document");
                }
            }

            var explicitIn = reqJson != null ? JsonHelper.Arr(reqJson, "required_inputs") : null;
            if (explicitIn != null)
            {
                foreach (var item in explicitIn)
                {
                    if (item != null) reqInMods.Add(Convert.ToString(item).Trim().ToLowerInvariant());
                }
            }
            var explicitOut = reqJson != null ? JsonHelper.Arr(reqJson, "required_outputs") : null;
            if (explicitOut != null)
            {
                foreach (var item in explicitOut)
                {
                    if (item != null) reqOutMods.Add(Convert.ToString(item).Trim().ToLowerInvariant());
                }
            }
        }

        private static bool ValidateEndpointCompatibility(RoutingListConfig targetList, string detectedKind, out string errMsg)
        {
            errMsg = "";
            string k = (targetList.Kind ?? "custom").ToLowerInvariant();
            if (k == "chat" || k == "coding")
            {
                if (detectedKind == "video" || detectedKind == "embeddings" || detectedKind == "rerank" || detectedKind == "tts" || detectedKind == "transcription")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for endpoint '" + targetList.Slug + "'. Expected chat/coding completion request (or use '/route/" + detectedKind + "').";
                    return false;
                }
                return true;
            }
            if (k == "rerank")
            {
                if (detectedKind != "rerank")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for 'rerank' endpoint. Expected 'query' + 'documents' array (or task=rerank).";
                    return false;
                }
                return true;
            }
            if (k == "embeddings")
            {
                if (detectedKind != "embeddings")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for 'embeddings' endpoint. Expected 'input' text/array for embedding vectors.";
                    return false;
                }
                return true;
            }
            if (k == "tts")
            {
                if (detectedKind != "tts")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for 'tts' endpoint. Expected speech synthesis input (e.g. 'input' or 'task=tts').";
                    return false;
                }
                return true;
            }
            if (k == "transcription")
            {
                if (detectedKind != "transcription")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for 'transcription' endpoint. Expected audio payload (audio_base64 / audio_path / audio file).";
                    return false;
                }
                return true;
            }
            if (k == "video")
            {
                if (detectedKind != "video")
                {
                    errMsg = "Invalid request type '" + detectedKind + "' for 'video' endpoint. Expected video generation request (prompt / task=video).";
                    return false;
                }
                return true;
            }
            // Custom list accepts chat/coding/multimodal LLM calls and whatever compatible types its tiers cover
            return true;
        }

        private static bool TierSupportsModalities(TierConfig t, HashSet<string> reqInMods, HashSet<string> reqOutMods)
        {
            if (reqInMods != null)
            {
                foreach (string m in reqInMods)
                {
                    if (string.IsNullOrWhiteSpace(m) || string.Equals(m, "text", StringComparison.OrdinalIgnoreCase)) continue;
                    if (t.InputModalities == null || !t.InputModalities.Contains(m)) return false;
                }
            }
            if (reqOutMods != null)
            {
                foreach (string m in reqOutMods)
                {
                    if (string.IsNullOrWhiteSpace(m) || string.Equals(m, "text", StringComparison.OrdinalIgnoreCase)) continue;
                    if (t.OutputModalities == null || !t.OutputModalities.Contains(m)) return false;
                }
            }
            return true;
        }

        private static bool TierMatchesPreferredModel(RouterConfig cfg, TierConfig t, string preferred)
        {
            if (string.IsNullOrWhiteSpace(preferred)) return false;
            string p = preferred.Trim();
            if (p.StartsWith("tier/", StringComparison.OrdinalIgnoreCase)) p = p.Substring(5);
            if (string.Equals(t.Id, p, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Model, p, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Name, p, StringComparison.OrdinalIgnoreCase))
                return true;

            if (cfg.ModelClubs != null)
            {
                foreach (var mc in cfg.ModelClubs)
                {
                    bool prefInClub = string.Equals(mc.CanonicalName, p, StringComparison.OrdinalIgnoreCase);
                    if (!prefInClub && mc.Members != null)
                    {
                        foreach (string m in mc.Members)
                        {
                            if (string.Equals(m, p, StringComparison.OrdinalIgnoreCase)) { prefInClub = true; break; }
                        }
                    }
                    if (prefInClub && mc.Members != null)
                    {
                        foreach (string m in mc.Members)
                        {
                            if (string.Equals(t.Model, m, StringComparison.OrdinalIgnoreCase)) return true;
                        }
                    }
                }
            }
            return false;
        }

        private static List<TierConfig> OrderTierBucket(RouterConfig cfg, string listSlug, List<TierConfig> bucket, string complexity)
        {
            if (bucket == null || bucket.Count <= 1) return bucket ?? new List<TierConfig>();
            var baseList = new List<TierConfig>(bucket);

            if (!string.IsNullOrEmpty(complexity))
            {
                int n = baseList.Count;
                var arranged = new List<TierConfig>(n);
                if (complexity == "xhigh")
                {
                    foreach (var t in baseList) if (t.ThinkingEnabled) arranged.Add(t);
                    foreach (var t in baseList) if (!t.ThinkingEnabled) arranged.Add(t);
                    return arranged;
                }
                if (complexity == "high")
                {
                    return baseList;
                }
                if (complexity == "medium")
                {
                    int mid = n / 2;
                    for (int i = mid; i < n; i++) arranged.Add(baseList[i]);
                    for (int i = mid - 1; i >= 0; i--) arranged.Add(baseList[i]);
                    return arranged;
                }
                if (complexity == "low")
                {
                    for (int i = n - 1; i >= 0; i--) arranged.Add(baseList[i]);
                    return arranged;
                }
            }

            string algo = RouterConfig.NormalizeAlgoName(cfg.RoutingAlgo);
            if (algo == "lowest_delay")
            {
                // Rank by reliability band (healthy >=50% -> flaky >0% -> unmeasured 0 samples -> 0% failing), then lowest 50-req average latency.
                var indexed = new List<KeyValuePair<int, TierConfig>>();
                for (int i = 0; i < baseList.Count; i++) indexed.Add(new KeyValuePair<int, TierConfig>(i, baseList[i]));
                indexed.Sort(delegate(KeyValuePair<int, TierConfig> a, KeyValuePair<int, TierConfig> b)
                {
                    return CompareTiersByReliabilityAndLatency(a.Value.Id, b.Value.Id, a.Key, b.Key, false);
                });
                var outList = new List<TierConfig>(baseList.Count);
                foreach (var kv in indexed) outList.Add(kv.Value);
                return outList;
            }
            if (algo == "smart_bandit")
            {
                // Thompson-sampled Beta reliability + latency + priority rank + proactive quota headroom damping
                var scored = new List<KeyValuePair<double, KeyValuePair<int, TierConfig>>>();
                for (int i = 0; i < baseList.Count; i++)
                {
                    var t = baseList[i];
                    double avgMs, relPct; int succ, tot;
                    TryGetTierMetrics(t.Id, out avgMs, out relPct, out succ, out tot);
                    int fails = Math.Max(0, tot - succ);
                    double relSample = SampleBeta(succ + 1.0, fails + 1.0);
                    double latScore = (succ > 0 && avgMs > 0 && avgMs < 1e9) ? (1.0 / (1.0 + avgMs / 2500.0)) : 0.65;
                    double rankPrior = baseList.Count > 1 ? (1.0 - (0.35 * i / (double)(baseList.Count - 1))) : 1.0;
                    double headroom = GetQuotaHeadroomFactor(t.Id);
                    double loadFactor = GetKeyLoadDamping(t.KeyId);
                    double score = (0.55 * relSample + 0.25 * latScore + 0.20 * rankPrior) * headroom * loadFactor;
                    scored.Add(new KeyValuePair<double, KeyValuePair<int, TierConfig>>(score, new KeyValuePair<int, TierConfig>(i, t)));
                }
                scored.Sort(delegate(KeyValuePair<double, KeyValuePair<int, TierConfig>> a, KeyValuePair<double, KeyValuePair<int, TierConfig>> b)
                {
                    int cmp = b.Key.CompareTo(a.Key);
                    return cmp != 0 ? cmp : a.Value.Key.CompareTo(b.Value.Key);
                });
                var outList = new List<TierConfig>(baseList.Count);
                foreach (var item in scored) outList.Add(item.Value.Value);
                return outList;
            }
            if (algo == "round_robin")
            {
                int offset = 0;
                lock (_metricsLock)
                {
                    int cur;
                    _rrOffsets.TryGetValue(listSlug ?? "default", out cur);
                    offset = cur % baseList.Count;
                    _rrOffsets[listSlug ?? "default"] = cur + 1;
                    SaveMetricsLocked();
                }
                var outList = new List<TierConfig>(baseList.Count);
                for (int i = offset; i < baseList.Count; i++) outList.Add(baseList[i]);
                for (int i = 0; i < offset; i++) outList.Add(baseList[i]);
                return outList;
            }
            return baseList; // best_response_first
        }

        private static bool IsTierRetired(string tierId)
        {
            if (string.IsNullOrWhiteSpace(tierId)) return false;
            lock (_metricsLock)
            {
                RetiredTierEntry ent;
                return _retiredTiers.TryGetValue(tierId, out ent) && ent != null && ent.Retired;
            }
        }

        private static void ClearTierRetirement(string tierId)
        {
            if (string.IsNullOrWhiteSpace(tierId)) return;
            lock (_metricsLock)
            {
                if (_retiredTiers.Remove(tierId))
                    SaveMetricsLocked();
            }
        }

        private static string SuggestDeprecatedAlias(string model)
        {
            if (string.IsNullOrWhiteSpace(model)) return "";
            string trimmed = model.Trim();
            string rep;
            if (_deprecatedModelAliases.TryGetValue(trimmed, out rep)) return rep;
            int slash = trimmed.LastIndexOf('/');
            if (slash >= 0 && slash + 1 < trimmed.Length)
            {
                string leaf = trimmed.Substring(slash + 1);
                if (_deprecatedModelAliases.TryGetValue(leaf, out rep))
                    return trimmed.Substring(0, slash + 1) + rep;
            }
            return "";
        }

        private static int ClassifyModelDeathSignal(int statusCode, string errMsg)
        {
            string e = (errMsg ?? "").ToLowerInvariant();
            if (statusCode == 410) return 2;
            if (e.Contains("reached its end of life") || e.Contains("end of life") || e.Contains("no longer available") ||
                e.Contains("has been retired") || e.Contains("decommissioned") || e.Contains("has been deprecated"))
                return 2;
            if ((statusCode == 404 || statusCode == 400) &&
                (e.Contains("model_not_found") || e.Contains("does not exist") || e.Contains("unknown model") ||
                 e.Contains("model is unavailable") || (e.Contains("model") && e.Contains("not found"))))
                return 1;
            return 0;
        }

        private static void RecordModelDeathEvidence(TierConfig tier, int statusCode, string errMsg)
        {
            if (tier == null || string.IsNullOrWhiteSpace(tier.Id)) return;
            int sig = ClassifyModelDeathSignal(statusCode, errMsg);
            if (sig <= 0) return;

            DateTime now = DateTime.UtcNow;
            string aliasHint = SuggestDeprecatedAlias(tier.Model);
            string reason = (sig == 2 ? "Upstream EOL/retired (" : "Model not found (") + "HTTP " + statusCode + ")";
            if (!string.IsNullOrEmpty(aliasHint)) reason += " — suggested: " + aliasHint;

            bool newlyRetired = false;
            lock (_metricsLock)
            {
                RetiredTierEntry ent;
                if (!_retiredTiers.TryGetValue(tier.Id, out ent) || ent == null)
                {
                    ent = new RetiredTierEntry { FirstSeenUtc = now };
                    _retiredTiers[tier.Id] = ent;
                }
                if (ent.Retired) return;

                if (sig >= 2)
                {
                    ent.Retired = true;
                    ent.Reason = reason;
                    ent.RetiredUtc = now.ToString("o");
                    newlyRetired = true;
                }
                else
                {
                    if ((now - ent.FirstSeenUtc).TotalMinutes > 60)
                    {
                        ent.FirstSeenUtc = now;
                        ent.ProbableCount = 1;
                    }
                    else
                    {
                        ent.ProbableCount++;
                    }
                    if (ent.ProbableCount >= 2)
                    {
                        ent.Retired = true;
                        ent.Reason = reason;
                        ent.RetiredUtc = now.ToString("o");
                        newlyRetired = true;
                    }
                }
                if (newlyRetired) SaveMetricsLocked();
            }
            if (newlyRetired)
            {
                Log("Auto-retired model tier [" + tier.Name + "]: " + reason);
                RecordEvent("model_retired", tier.Id, tier.Name, reason, statusCode);
            }
        }

        private static string GetProviderBreakerKey(TierConfig tier)
        {
            if (tier == null) return "unknown";
            string grp = !string.IsNullOrWhiteSpace(tier.GroupName) ? tier.GroupName : tier.Provider;
            string host = (tier.BaseUrl ?? "").Trim().ToLowerInvariant();
            try
            {
                if (!string.IsNullOrWhiteSpace(host))
                {
                    var u = new Uri(host);
                    host = u.Host.ToLowerInvariant();
                }
            }
            catch { }
            return (grp ?? "provider").Trim().ToLowerInvariant() + "|" + host;
        }

        private static void GetProviderBreakerInfoLocked(TierConfig tier, out string state, out int remSec)
        {
            state = "CLOSED";
            remSec = 0;
            if (tier == null) return;
            string key = GetProviderBreakerKey(tier);
            ProviderCircuitState br;
            if (!_providerBreakers.TryGetValue(key, out br) || br == null) return;
            DateTime now = DateTime.UtcNow;
            if (br.State == "OPEN")
            {
                if (br.OpenUntilUtc > now)
                {
                    state = "OPEN";
                    remSec = (int)Math.Ceiling((br.OpenUntilUtc - now).TotalSeconds);
                }
                else
                {
                    br.State = "HALF_OPEN";
                    state = "HALF_OPEN";
                }
            }
            else
            {
                state = br.State;
            }
        }

        private static bool IsProviderBreakerBlocking(TierConfig tier)
        {
            if (tier == null) return false;
            lock (_stateLock)
            {
                string key = GetProviderBreakerKey(tier);
                ProviderCircuitState br;
                if (!_providerBreakers.TryGetValue(key, out br) || br == null) return false;
                DateTime now = DateTime.UtcNow;
                if (br.State == "OPEN")
                {
                    if (br.OpenUntilUtc > now) return true;
                    br.State = "HALF_OPEN";
                    br.ProbeInFlight = false;
                }
                if (br.State == "HALF_OPEN")
                {
                    if (br.ProbeInFlight) return true;
                    br.ProbeInFlight = true;
                    return false;
                }
                return false;
            }
        }

        private static bool IsProviderInfraError(int statusCode, string errMsg)
        {
            if (statusCode == 0 || statusCode == 408 || statusCode == 500 || statusCode == 502 ||
                statusCode == 503 || statusCode == 504 || statusCode == 529)
                return true;
            string e = (errMsg ?? "").ToLowerInvariant();
            if (statusCode != 429 && statusCode != 400 && statusCode != 401 && statusCode != 403 && statusCode != 404 &&
                (e.Contains("timed out") || e.Contains("timeout") || e.Contains("unable to connect") || e.Contains("name resolution")))
                return true;
            return false;
        }

        private static void RecordProviderInfraFailure(TierConfig tier, int statusCode, string errMsg)
        {
            if (tier == null || !IsProviderInfraError(statusCode, errMsg)) return;
            string key = GetProviderBreakerKey(tier);
            bool opened = false;
            int openSec = 30;
            lock (_stateLock)
            {
                DateTime now = DateTime.UtcNow;
                ProviderCircuitState br;
                if (!_providerBreakers.TryGetValue(key, out br) || br == null)
                {
                    br = new ProviderCircuitState { WindowStartUtc = now };
                    _providerBreakers[key] = br;
                }
                br.ProbeInFlight = false;
                br.LastStatus = statusCode;
                if (br.State == "HALF_OPEN")
                {
                    br.OpenCycles = Math.Min(4, br.OpenCycles + 1);
                    openSec = Math.Min(300, 30 * (1 << br.OpenCycles));
                    br.State = "OPEN";
                    br.OpenUntilUtc = now.AddSeconds(openSec);
                    opened = true;
                }
                else
                {
                    if ((now - br.WindowStartUtc).TotalSeconds > 180)
                    {
                        br.WindowStartUtc = now;
                        br.InfraFailures = 1;
                    }
                    else
                    {
                        br.InfraFailures++;
                    }
                    if (br.InfraFailures >= 4)
                    {
                        openSec = Math.Min(300, 30 * (1 << Math.Min(3, br.OpenCycles)));
                        br.OpenCycles = Math.Min(4, br.OpenCycles + 1);
                        br.State = "OPEN";
                        br.OpenUntilUtc = now.AddSeconds(openSec);
                        opened = true;
                    }
                }
            }
            if (opened)
            {
                Log("Provider circuit breaker OPEN [" + key + "] for " + openSec + "s after infra failures (HTTP " + statusCode + ").");
                RecordEvent("breaker_open", tier.Id, tier.Name, "Provider group breaker OPEN (" + key + ") for " + openSec + "s", statusCode);
            }
        }

        private static void RecordProviderBreakerSuccess(TierConfig tier)
        {
            if (tier == null) return;
            string key = GetProviderBreakerKey(tier);
            lock (_stateLock)
            {
                ProviderCircuitState br;
                if (_providerBreakers.TryGetValue(key, out br) && br != null)
                {
                    br.State = "CLOSED";
                    br.InfraFailures = 0;
                    br.OpenCycles = 0;
                    br.ProbeInFlight = false;
                    br.OpenUntilUtc = DateTime.MinValue;
                }
            }
        }

        private static List<TierConfig> SplitCooldownReadyFirst(List<TierConfig> ordered)
        {
            var ready = new List<TierConfig>();
            var cooled = new List<KeyValuePair<DateTime, TierConfig>>();
            var now = DateTime.UtcNow;
            lock (_stateLock)
            {
                foreach (var t in ordered)
                {
                    TierHealthState st;
                    _health.TryGetValue(t.Id, out st);
                    string bState; int bRem;
                    GetProviderBreakerInfoLocked(t, out bState, out bRem);
                    DateTime effectiveUntil = (st != null && st.CooldownUntilUtc > now) ? st.CooldownUntilUtc : DateTime.MinValue;
                    if (bState == "OPEN" && bRem > 0)
                    {
                        DateTime bu = now.AddSeconds(bRem + 15);
                        if (bu > effectiveUntil) effectiveUntil = bu;
                    }
                    if (effectiveUntil > now)
                        cooled.Add(new KeyValuePair<DateTime, TierConfig>(effectiveUntil, t));
                    else
                        ready.Add(t);
                }
            }
            cooled.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var kv in cooled) ready.Add(kv.Value);
            return ready;
        }

        private static string ClassifyPromptComplexity(Dictionary<string, object> reqJson)
        {
            if (reqJson == null) return "medium";
            int totalChars = 0;
            var msgs = JsonHelper.Arr(reqJson, "messages");
            string tailText = "";
            if (msgs != null)
            {
                foreach (var mObj in msgs)
                {
                    var md = mObj as Dictionary<string, object>;
                    if (md == null) continue;
                    string txt = ExtractTextContent(md.ContainsKey("content") ? md["content"] : null);
                    totalChars += txt.Length;
                    string role = JsonHelper.Str(md, "role", "").ToLowerInvariant();
                    if (role == "user" && !string.IsNullOrWhiteSpace(txt)) tailText = txt;
                }
            }
            var tools = JsonHelper.Arr(reqJson, "tools");
            int toolCount = tools != null ? tools.Length : 0;
            string lowTail = (tailText ?? "").ToLowerInvariant();

            if (Regex.IsMatch(lowTail, @"\b(security|vulnerability|exploit|auth bypass|race condition|deadlock|architecture|end[- ]?to[- ]?end|deep dive|root cause)\b") ||
                totalChars > 24000 || toolCount >= 8)
                return "xhigh";
            if (Regex.IsMatch(lowTail, @"\b(debug|refactor|implement|migrate|analy[sz]e|benchmark|design|optimize)\b") ||
                totalChars > 6000 || toolCount >= 3 || (msgs != null && msgs.Length >= 6))
                return "high";
            if (Regex.IsMatch(lowTail, @"^(?:hi|hello|hey|thanks|ping|ok)\b") || (totalChars < 240 && toolCount == 0))
                return "low";
            return "medium";
        }

        private static string ComputeStableTurnSignature(Dictionary<string, object> msg)
        {
            if (msg == null) return "";
            var sb = new StringBuilder();
            var tcs = JsonHelper.Arr(msg, "tool_calls");
            if (tcs != null)
            {
                foreach (var tcObj in tcs)
                {
                    var tc = tcObj as Dictionary<string, object>;
                    var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                    if (fn == null) continue;
                    sb.Append(JsonHelper.Str(fn, "name", ""));
                    sb.Append(':');
                    sb.Append(JsonHelper.Str(fn, "arguments", "").Trim());
                    sb.Append(';');
                }
            }
            return sb.ToString();
        }

        private static bool DetectAndMitigateAgenticLoop(RouterConfig cfg, Dictionary<string, object> reqJson, ref string complexity)
        {
            if (cfg == null || !cfg.LoopGuardEnabled || reqJson == null) return false;
            var rawMsgs = JsonHelper.Arr(reqJson, "messages");
            if (rawMsgs == null || rawMsgs.Length < 6) return false;

            var sigs = new List<string>();
            var outputs = new List<string>();
            bool hasErr = false;
            for (int i = rawMsgs.Length - 1; i >= 0 && sigs.Count < 3; i--)
            {
                var d = rawMsgs[i] as Dictionary<string, object>;
                if (d == null) continue;
                string role = JsonHelper.Str(d, "role", "").ToLowerInvariant();
                if (role == "tool")
                {
                    string ot = ExtractTextContent(d.ContainsKey("content") ? d["content"] : null).Trim();
                    if (ot.Length > 400) ot = ot.Substring(0, 400);
                    outputs.Add(ot);
                    string low = ot.ToLowerInvariant();
                    if (low.Contains("error") || low.Contains("failed") || low.Contains("exception") || low.Contains("not found"))
                        hasErr = true;
                }
                else if (role == "assistant")
                {
                    string sig = ComputeStableTurnSignature(d);
                    if (!string.IsNullOrEmpty(sig)) sigs.Add(sig);
                    else break;
                }
            }

            if (sigs.Count < 3 || outputs.Count < 3) return false;
            if (!string.Equals(sigs[0], sigs[1], StringComparison.Ordinal) || !string.Equals(sigs[1], sigs[2], StringComparison.Ordinal))
                return false;
            bool sameOut = string.Equals(outputs[0], outputs[1], StringComparison.Ordinal) && string.Equals(outputs[1], outputs[2], StringComparison.Ordinal);
            if (!sameOut && !hasErr) return false;

            // Inject corrective hint onto the last tool message (preserving prompt prefix!) & escalate complexity if unset
            var list = new List<object>(rawMsgs);
            var lastMsg = list[list.Count - 1] as Dictionary<string, object>;
            if (lastMsg != null)
            {
                var copy = new Dictionary<string, object>(lastMsg);
                string cur = ExtractTextContent(copy.ContainsKey("content") ? copy["content"] : null);
                if (!cur.Contains("[Router Loop Guard]"))
                {
                    copy["content"] = cur + "\n\n[Router Loop Guard]: Identical tool call repeated 3 times with no progress. Stop repeating that exact call and inspect the error or choose a different approach.";
                    list[list.Count - 1] = copy;
                    reqJson["messages"] = list.ToArray();
                }
            }
            if (string.IsNullOrWhiteSpace(complexity) || complexity == "low" || complexity == "medium")
                complexity = "xhigh";
            RecordEvent("loop_guard", "", "", "Detected 3x identical tool loop — injected corrective hint & escalated to xhigh.");
            return true;
        }

        private static List<TierConfig> ResolveRouteCandidates(
            RouterConfig cfg,
            string slugOrModel,
            Dictionary<string, object> reqJson,
            string explicitComplexity,
            string explicitPreferredModel,
            out RoutingListConfig resolvedList,
            out string detectedKind,
            out int errStatus,
            out string errMsg)
        {
            resolvedList = null;
            detectedKind = "chat";
            errStatus = 0;
            errMsg = "";

            string targetSlug = (slugOrModel ?? "").Trim();
            if (targetSlug.StartsWith("route/", StringComparison.OrdinalIgnoreCase))
                targetSlug = targetSlug.Substring(6).Trim();

            string initialHintKind = targetSlug;
            if (string.Equals(targetSlug, "audio", StringComparison.OrdinalIgnoreCase))
                initialHintKind = "";

            HashSet<string> reqInMods;
            HashSet<string> reqOutMods;
            DetectRequestCapabilities(initialHintKind, reqJson, out detectedKind, out reqInMods, out reqOutMods);

            if (string.Equals(targetSlug, "audio", StringComparison.OrdinalIgnoreCase))
            {
                if (detectedKind == "transcription" || reqInMods.Contains("audio"))
                    targetSlug = "transcription";
                else if (detectedKind == "tts" || reqOutMods.Contains("audio"))
                    targetSlug = "tts";
                else
                {
                    errStatus = 400;
                    errMsg = "Endpoint 'audio' requires an audio task: provide audio input for transcription, or speech synthesis text/voice (task='tts').";
                    return new List<TierConfig>();
                }
            }

            resolvedList = FindRoutingList(cfg, targetSlug);
            if (resolvedList == null)
            {
                var names = new List<string>();
                foreach (var rl in cfg.RoutingLists) names.Add(rl.Slug);
                errStatus = 404;
                errMsg = "Unknown routing endpoint '" + targetSlug + "'. Available endpoints: " + string.Join(", ", names.ToArray()) + ", audio.";
                return new List<TierConfig>();
            }

            if (!ValidateEndpointCompatibility(resolvedList, detectedKind, out errMsg))
            {
                errStatus = 400;
                return new List<TierConfig>();
            }

            var tierById = new Dictionary<string, TierConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in cfg.Tiers) tierById[t.Id] = t;

            var enabledInList = new List<TierConfig>();
            foreach (string tid in resolvedList.TierIds)
            {
                TierConfig t;
                if (tierById.TryGetValue(tid, out t) && t.Enabled && IsKeyEnabled(cfg, t.KeyId) && !string.IsNullOrWhiteSpace(t.Model) && !string.IsNullOrWhiteSpace(t.BaseUrl))
                {
                    if (string.IsNullOrWhiteSpace(explicitPreferredModel) && IsTierRetired(t.Id)) continue;
                    enabledInList.Add(t);
                }
            }
            if (enabledInList.Count == 0)
            {
                // Last-resort check in case every configured tier in this list was auto-retired
                foreach (string tid in resolvedList.TierIds)
                {
                    TierConfig t;
                    if (tierById.TryGetValue(tid, out t) && t.Enabled && IsKeyEnabled(cfg, t.KeyId) && !string.IsNullOrWhiteSpace(t.Model) && !string.IsNullOrWhiteSpace(t.BaseUrl))
                        enabledInList.Add(t);
                }
            }
            if (enabledInList.Count == 0)
            {
                errStatus = 503;
                errMsg = "No enabled models configured in routing list '" + resolvedList.Slug + "'.";
                return new List<TierConfig>();
            }

            var capable = new List<TierConfig>();
            foreach (var t in enabledInList)
            {
                if (TierSupportsModalities(t, reqInMods, reqOutMods))
                    capable.Add(t);
            }
            if (capable.Count == 0)
            {
                var inArr = new List<string>(reqInMods);
                var outArr = new List<string>(reqOutMods);
                errStatus = 422;
                errMsg = "No enabled model in list '" + resolvedList.Slug + "' supports required capabilities (inputs=[" + string.Join(",", inArr.ToArray()) + "], outputs=[" + string.Join(",", outArr.ToArray()) + "]).";
                return new List<TierConfig>();
            }

            string complexity = NormalizeComplexity(explicitComplexity);
            if (string.IsNullOrEmpty(complexity) && (cfg.AutoComplexityEnabled || string.Equals((explicitComplexity ?? "").Trim(), "auto", StringComparison.OrdinalIgnoreCase)))
                complexity = ClassifyPromptComplexity(reqJson);
            if (detectedKind == "chat" || detectedKind == "coding")
                DetectAndMitigateAgenticLoop(cfg, reqJson, ref complexity);
            string pref = (explicitPreferredModel ?? "").Trim();

            var combined = new List<TierConfig>();
            if (!string.IsNullOrWhiteSpace(pref))
            {
                var matched = new List<TierConfig>();
                var rest = new List<TierConfig>();
                foreach (var t in capable)
                {
                    if (TierMatchesPreferredModel(cfg, t, pref)) matched.Add(t);
                    else rest.Add(t);
                }
                combined.AddRange(SplitCooldownReadyFirst(matched));
                var orderedRest = OrderTierBucket(cfg, resolvedList.Slug, rest, complexity);
                combined.AddRange(SplitCooldownReadyFirst(orderedRest));
            }
            else
            {
                var ordered = OrderTierBucket(cfg, resolvedList.Slug, capable, complexity);
                combined.AddRange(SplitCooldownReadyFirst(ordered));
            }
            return combined;
        }

        private static List<TierConfig> BuildCandidateQueue(RouterConfig cfg, string requestedModel, string requiredModelType = null)
        {
            var enabled = new List<TierConfig>();
            foreach (var t in cfg.Tiers)
            {
                if (t.Enabled && IsKeyEnabled(cfg, t.KeyId) && !string.IsNullOrWhiteSpace(t.Model) && !string.IsNullOrWhiteSpace(t.BaseUrl))
                {
                    string mt = string.IsNullOrWhiteSpace(t.ModelType) ? "general" : t.ModelType.Trim().ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(requiredModelType) && !string.Equals(mt, requiredModelType, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (string.IsNullOrWhiteSpace(requestedModel) && IsTierRetired(t.Id)) continue;
                    enabled.Add(t);
                }
            }
            if (enabled.Count == 0) return enabled;

            string targetId = "";
            if (!string.IsNullOrWhiteSpace(requestedModel))
            {
                if (requestedModel.StartsWith("tier/", StringComparison.OrdinalIgnoreCase))
                    targetId = requestedModel.Substring(5);
                else if (!string.Equals(requestedModel, "auto/waterfall", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(requestedModel, "waterfall", StringComparison.OrdinalIgnoreCase))
                    targetId = requestedModel;
            }
            if (string.IsNullOrWhiteSpace(targetId) && string.Equals(cfg.RoutingMode, "pinned", StringComparison.OrdinalIgnoreCase))
            {
                targetId = cfg.SelectedTierId;
            }

            var ordered = new List<TierConfig>();
            if (!string.IsNullOrWhiteSpace(targetId))
            {
                int foundIdx = -1;
                for (int i = 0; i < enabled.Count; i++)
                {
                    if (TierMatchesPreferredModel(cfg, enabled[i], targetId))
                    {
                        foundIdx = i;
                        break;
                    }
                }
                if (foundIdx >= 0)
                {
                    // Group matching preferred/clubbed keys first, then remaining ordered by global algo
                    var matched = new List<TierConfig>();
                    var rest = new List<TierConfig>();
                    foreach (var t in enabled)
                    {
                        if (TierMatchesPreferredModel(cfg, t, targetId)) matched.Add(t);
                        else rest.Add(t);
                    }
                    ordered.AddRange(matched);
                    if (cfg.FallbackFromPinned) ordered.AddRange(OrderTierBucket(cfg, requiredModelType ?? "general", rest, ""));
                }
                else
                {
                    ordered.AddRange(OrderTierBucket(cfg, requiredModelType ?? "general", enabled, ""));
                }
            }
            else
            {
                ordered.AddRange(OrderTierBucket(cfg, requiredModelType ?? "general", enabled, ""));
            }

            return SplitCooldownReadyFirst(ordered);
        }

        private static double GetKeyLoadDamping(string keyId)
        {
            if (string.IsNullOrWhiteSpace(keyId)) return 1.0;
            int inflight = 0;
            int rpm = 0;
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-60);
            lock (_stateLock)
            {
                _keyInFlight.TryGetValue(keyId, out inflight);
                Queue<DateTime> q;
                if (_keyRpmWindow.TryGetValue(keyId, out q) && q != null)
                {
                    while (q.Count > 0 && q.Peek() < cutoff) q.Dequeue();
                    rpm = q.Count;
                }
            }
            return 1.0 / (1.0 + 0.35 * Math.Max(0, inflight) + 0.03 * Math.Max(0, rpm));
        }

        private static long BeginActiveRoute(TierConfig tier, string kind)
        {
            if (tier == null) return 0;
            long id = Interlocked.Increment(ref _nextActiveReqId);
            DateTime now = DateTime.UtcNow;
            var entry = new ActiveRouteEntry
            {
                ReqId = id,
                TierId = tier.Id ?? "",
                Model = tier.Model ?? "",
                KeyId = tier.KeyId ?? "",
                GroupName = tier.GroupName ?? "",
                Kind = kind ?? "chat",
                StartedUtc = now
            };
            lock (_stateLock)
            {
                _activeRoutes[id] = entry;
                if (!string.IsNullOrWhiteSpace(entry.KeyId))
                {
                    int cur = 0;
                    _keyInFlight.TryGetValue(entry.KeyId, out cur);
                    _keyInFlight[entry.KeyId] = cur + 1;
                    Queue<DateTime> q;
                    if (!_keyRpmWindow.TryGetValue(entry.KeyId, out q) || q == null)
                    {
                        q = new Queue<DateTime>();
                        _keyRpmWindow[entry.KeyId] = q;
                    }
                    DateTime cutoff = now.AddSeconds(-60);
                    while (q.Count > 0 && q.Peek() < cutoff) q.Dequeue();
                    q.Enqueue(now);
                }
            }
            return id;
        }

        private static void EndActiveRoute(long reqId)
        {
            if (reqId <= 0) return;
            lock (_stateLock)
            {
                ActiveRouteEntry entry;
                if (_activeRoutes.TryGetValue(reqId, out entry))
                {
                    if (entry.CompletedUtc == DateTime.MinValue && !string.IsNullOrWhiteSpace(entry.KeyId))
                    {
                        int cur = 0;
                        if (_keyInFlight.TryGetValue(entry.KeyId, out cur))
                            _keyInFlight[entry.KeyId] = Math.Max(0, cur - 1);
                    }
                    entry.CompletedUtc = DateTime.UtcNow;
                }
            }
        }

        private static void MarkTierSuccess(TierConfig tier)
        {
            RecordProviderBreakerSuccess(tier);
            ClearTierRetirement(tier != null ? tier.Id : "");
            lock (_stateLock)
            {
                TierHealthState st;
                if (!_health.TryGetValue(tier.Id, out st))
                {
                    st = new TierHealthState();
                    _health[tier.Id] = st;
                }
                st.CooldownUntilUtc = DateTime.MinValue;
                st.LastStatusCode = 200;
                st.LastError = "";
                st.LastSuccessUtc = DateTime.UtcNow;
                st.SuccessCount++;
                _lastActiveTierId = tier.Id;
                _lastActiveTierName = tier.Name;
            }
        }

        private static string GetEndpointSignature(TierConfig tier)
        {
            if (tier == null) return "";
            return (tier.BaseUrl ?? "").Trim().TrimEnd('/').ToLowerInvariant() + "|" + (tier.Model ?? "").Trim().ToLowerInvariant();
        }

        private static bool ShouldSkipSiblingKeysOnFailure(int statusCode, string errMsg)
        {
            string e = (errMsg ?? "").ToLowerInvariant();
            if (statusCode == 429 || statusCode == 401 || statusCode == 402 || statusCode == 403)
                return false;
            if (e.Contains("rate limit") || e.Contains("rate_limit") || e.Contains("quota") || e.Contains("resource_exhausted") || e.Contains("too many requests") || e.Contains("credits"))
                return false;
            // Timeouts, 5xx demand/overload, and 404 model-not-found are endpoint/model-wide -> waterfall to next model rather than stalling on sibling keys.
            if (statusCode == 504 || statusCode == 503 || statusCode == 502 || statusCode == 500 || statusCode == 529 || statusCode == 404 || statusCode == 0)
                return true;
            if (e.Contains("timed out") || e.Contains("timeout"))
                return true;
            return false;
        }

        private static bool IsConcurrencyLimit429(int statusCode, string errMsg)
        {
            if (statusCode != 429) return false;
            string e = (errMsg ?? "").ToLowerInvariant();
            if (e.Contains("daily") || e.Contains("per_day") || e.Contains("per day") || e.Contains("quota exhausted") || e.Contains("credits"))
                return false;
            return e.Contains("too many concurrent") || e.Contains("concurrency limit") || e.Contains("concurrent requests") ||
                   e.Contains("parallel request") || e.Contains("concurrency_limit") || e.Contains("concurrent limit") ||
                   e.Contains("并发");
        }

        private static bool IsFake200ErrorBody(string raw, out string detectedErr)
        {
            detectedErr = "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                detectedErr = "Empty response body";
                return true;
            }
            string t = raw.TrimStart();
            string low = t.Length > 1500 ? t.Substring(0, 1500).ToLowerInvariant() : t.ToLowerInvariant();
            if (low.StartsWith("<!doctype html") || low.StartsWith("<html") || low.StartsWith("<head") ||
                low.Contains("just a moment...") || low.Contains("cf-chl-") || low.Contains("attention required! | cloudflare"))
            {
                detectedErr = "Upstream returned HTML / Cloudflare challenge instead of JSON";
                return true;
            }
            return false;
        }

        private static bool IsEmptyChatCompletion(string respJsonStr)
        {
            if (string.IsNullOrWhiteSpace(respJsonStr)) return true;
            var d = JsonHelper.ParseDict(respJsonStr);
            if (d == null) return false;
            var choices = JsonHelper.Arr(d, "choices");
            if (choices == null || choices.Length == 0) return false;
            var c0 = choices[0] as Dictionary<string, object>;
            if (c0 == null) return false;
            var msg = JsonHelper.Dict(c0, "message");
            if (msg == null) return false;
            object rawC = msg.ContainsKey("content") ? msg["content"] : null;
            string content = ExtractTextContent(rawC);
            string reasoning = JsonHelper.Str(msg, "reasoning_content", "");
            if (string.IsNullOrWhiteSpace(reasoning)) reasoning = JsonHelper.Str(msg, "reasoning", "");
            var toolCalls = JsonHelper.Arr(msg, "tool_calls");
            bool hasTools = toolCalls != null && toolCalls.Length > 0;
            return string.IsNullOrWhiteSpace(content) && string.IsNullOrWhiteSpace(reasoning) && !hasTools;
        }

        private static int GetReliabilityBand(int succ, int tot, double rel)
        {
            if (succ > 0 && rel >= 50.0) return 0; // Proven reliable
            if (succ > 0) return 1;                // Flaky but sometimes succeeds
            if (tot == 0) return 2;                // Unmeasured (never used)
            return 3;                              // Repeatedly failing (0% reliability)
        }

        private static int CompareTiersByReliabilityAndLatency(string idA, string idB, int idxA, int idxB, bool reliabilityFirst)
        {
            double avgA, avgB, relA, relB;
            int succA, succB, totA, totB;
            TryGetTierMetrics(idA, out avgA, out relA, out succA, out totA);
            TryGetTierMetrics(idB, out avgB, out relB, out succB, out totB);

            int bandA = GetReliabilityBand(succA, totA, relA);
            int bandB = GetReliabilityBand(succB, totB, relB);
            if (bandA != bandB) return bandA.CompareTo(bandB);

            if (bandA <= 1)
            {
                if (reliabilityFirst)
                {
                    int relCmp = relB.CompareTo(relA);
                    if (relCmp != 0) return relCmp;
                }
                int latCmp = avgA.CompareTo(avgB);
                if (latCmp != 0) return latCmp;
                if (!reliabilityFirst)
                {
                    int relCmp = relB.CompareTo(relA);
                    if (relCmp != 0) return relCmp;
                }
            }
            return idxA.CompareTo(idxB);
        }

        private static void PromoteReliableRemainder(List<TierConfig> candidates, int fromIdx)
        {
            if (candidates == null || fromIdx >= candidates.Count - 1) return;
            var tail = new List<KeyValuePair<int, TierConfig>>();
            for (int k = fromIdx; k < candidates.Count; k++)
                tail.Add(new KeyValuePair<int, TierConfig>(k, candidates[k]));
            tail.Sort(delegate(KeyValuePair<int, TierConfig> a, KeyValuePair<int, TierConfig> b)
            {
                return CompareTiersByReliabilityAndLatency(a.Value.Id, b.Value.Id, a.Key, b.Key, true);
            });
            for (int k = 0; k < tail.Count; k++)
                candidates[fromIdx + k] = tail[k].Value;
        }

        private static void RecordFailureAndUpdateSkips(TierConfig tier, int statusCode, string errMsg, RouterConfig cfg, HashSet<string> skippedSignatures)
        {
            bool isConcurrency = IsConcurrencyLimit429(statusCode, errMsg);
            MarkTierFailure(tier, statusCode, errMsg, cfg);
            // Concurrency 429 means all parallel slots are busy, not a reliability defect — keep reliability intact while failing over.
            if (!isConcurrency)
                RecordTierOutcome(tier.Id, false, 1);

            RecordModelDeathEvidence(tier, statusCode, errMsg);
            if (!isConcurrency)
                RecordProviderInfraFailure(tier, statusCode, errMsg);

            if (!ShouldSkipSiblingKeysOnFailure(statusCode, errMsg)) return;

            string sig = GetEndpointSignature(tier);
            if (!string.IsNullOrEmpty(sig) && skippedSignatures != null)
                skippedSignatures.Add(sig);

            // Place sibling keys on the same overloaded/timed-out endpoint into short cooldown so subsequent requests jump straight past it.
            int siblingCooldownSec = Math.Min(Math.Max(5, cfg.CooldownErrorSec), 30);
            if (cfg != null && cfg.Tiers != null && !string.IsNullOrEmpty(sig))
            {
                lock (_stateLock)
                {
                    DateTime until = DateTime.UtcNow.AddSeconds(siblingCooldownSec);
                    foreach (var sib in cfg.Tiers)
                    {
                        if (sib.Id == tier.Id) continue;
                        if (!string.Equals(GetEndpointSignature(sib), sig, StringComparison.Ordinal)) continue;
                        TierHealthState st;
                        if (!_health.TryGetValue(sib.Id, out st))
                        {
                            st = new TierHealthState();
                            _health[sib.Id] = st;
                        }
                        if (st.CooldownUntilUtc < until)
                        {
                            st.LastStatusCode = statusCode;
                            st.LastError = "Skipped sibling (" + (statusCode == 504 ? "endpoint timeout" : "endpoint error") + ")";
                            st.LastErrorUtc = DateTime.UtcNow;
                            st.CooldownUntilUtc = until;
                        }
                    }
                }
            }
        }

        private static double SampleNormal()
        {
            double u1, u2;
            lock (_rng)
            {
                u1 = Math.Max(1e-12, _rng.NextDouble());
                u2 = _rng.NextDouble();
            }
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        private static double SampleGamma(double shape)
        {
            if (shape <= 0) return 0.001;
            if (shape < 1.0)
            {
                double u;
                lock (_rng) { u = Math.Max(1e-12, _rng.NextDouble()); }
                return SampleGamma(shape + 1.0) * Math.Pow(u, 1.0 / shape);
            }
            double d = shape - 1.0 / 3.0;
            double c = 1.0 / Math.Sqrt(9.0 * d);
            for (int iter = 0; iter < 64; iter++)
            {
                double x = SampleNormal();
                double v = 1.0 + c * x;
                if (v <= 0) continue;
                v = v * v * v;
                double u;
                lock (_rng) { u = Math.Max(1e-12, _rng.NextDouble()); }
                if (u < 1.0 - 0.0331 * x * x * x * x) return d * v;
                if (Math.Log(u) < 0.5 * x * x + d * (1.0 - v + Math.Log(v))) return d * v;
            }
            return d;
        }

        private static double SampleBeta(double alpha, double beta)
        {
            double x = SampleGamma(alpha);
            double y = SampleGamma(beta);
            double sum = x + y;
            return sum > 0 ? (x / sum) : 0.5;
        }

        private static void CaptureQuotaHeaders(TierConfig tier, WebHeaderCollection headers)
        {
            if (tier == null || string.IsNullOrWhiteSpace(tier.Id) || headers == null) return;
            try
            {
                double bestRatio = 1.0;
                bool foundAny = false;
                string[][] pairs = new[]
                {
                    new[] { "x-ratelimit-remaining-requests", "x-ratelimit-limit-requests" },
                    new[] { "x-ratelimit-remaining-tokens", "x-ratelimit-limit-tokens" },
                    new[] { "x-ratelimit-remaining", "x-ratelimit-limit" }
                };
                foreach (var p in pairs)
                {
                    string remS = headers[p[0]];
                    string limS = headers[p[1]];
                    double rem, lim;
                    if (!string.IsNullOrWhiteSpace(remS) && !string.IsNullOrWhiteSpace(limS) &&
                        double.TryParse(remS.Trim(), out rem) && double.TryParse(limS.Trim(), out lim) && lim > 0)
                    {
                        double r = Math.Max(0.0, Math.Min(1.0, rem / lim));
                        if (!foundAny || r < bestRatio) { bestRatio = r; foundAny = true; }
                    }
                }
                if (foundAny)
                {
                    lock (_stateLock)
                    {
                        _quotaHeadrooms[tier.Id] = new QuotaHeadroomEntry
                        {
                            Ratio = bestRatio,
                            ExpiresUtc = DateTime.UtcNow.AddSeconds(90)
                        };
                    }
                }
            }
            catch { }
        }

        private static double GetQuotaHeadroomFactor(string tierId)
        {
            if (string.IsNullOrWhiteSpace(tierId)) return 1.0;
            lock (_stateLock)
            {
                QuotaHeadroomEntry ent;
                if (_quotaHeadrooms.TryGetValue(tierId, out ent) && ent != null && ent.ExpiresUtc > DateTime.UtcNow)
                {
                    if (ent.Ratio >= 0.2) return 1.0;
                    // Ramp down smoothly from 1.0 to 0.15 as remaining headroom drops below 20%
                    return 0.15 + 0.85 * (ent.Ratio / 0.2);
                }
            }
            return 1.0;
        }

        private static string ResolveStickySessionKey(System.Collections.Specialized.NameValueCollection headers, Dictionary<string, object> reqJson, string listSlug)
        {
            if (reqJson == null) return "";
            var msgs = JsonHelper.Arr(reqJson, "messages");
            if (msgs == null || msgs.Length < 2) return "";
            bool hasAssistant = false;
            string firstUser = "";
            foreach (var mObj in msgs)
            {
                var md = mObj as Dictionary<string, object>;
                if (md == null) continue;
                string role = JsonHelper.Str(md, "role", "").ToLowerInvariant();
                if (role == "assistant") hasAssistant = true;
                else if (role == "user" && string.IsNullOrEmpty(firstUser))
                    firstUser = ExtractTextContent(md.ContainsKey("content") ? md["content"] : null);
            }
            if (!hasAssistant) return "";

            string hdrId = headers != null ? (headers["X-Session-Id"] ?? headers["x-session-id"] ?? "") : "";
            string scope = string.IsNullOrWhiteSpace(listSlug) ? "default" : listSlug.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(hdrId)) return "hdr:" + hdrId.Trim() + "::" + scope;
            if (string.IsNullOrWhiteSpace(firstUser)) return "";
            string sample = firstUser.Length > 1000 ? firstUser.Substring(0, 1000) : firstUser;
            using (var sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(sample + "::" + scope));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return "u1:" + sb.ToString();
            }
        }

        private static void PromoteStickyTier(string sessionKey, List<TierConfig> candidates)
        {
            if (string.IsNullOrWhiteSpace(sessionKey) || candidates == null || candidates.Count <= 1) return;
            string stickyId = null;
            DateTime now = DateTime.UtcNow;
            lock (_stateLock)
            {
                StickySessionEntry ent;
                if (_stickySessions.TryGetValue(sessionKey, out ent) && ent != null)
                {
                    if ((now - ent.LastUsedUtc).TotalMinutes <= 30)
                        stickyId = ent.TierId;
                    else
                        _stickySessions.Remove(sessionKey);
                }
            }
            if (string.IsNullOrWhiteSpace(stickyId)) return;

            int idx = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (string.Equals(candidates[i].Id, stickyId, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            }
            if (idx > 0)
            {
                var chosen = candidates[idx];
                // Only promote if not currently in cooldown
                bool inCd = false;
                lock (_stateLock)
                {
                    TierHealthState st;
                    if (_health.TryGetValue(chosen.Id, out st) && st != null && st.CooldownUntilUtc > now) inCd = true;
                }
                if (!inCd && GetQuotaHeadroomFactor(chosen.Id) >= 0.6)
                {
                    candidates.RemoveAt(idx);
                    candidates.Insert(0, chosen);
                }
            }
        }

        private static void RecordStickySuccess(string sessionKey, string tierId)
        {
            if (string.IsNullOrWhiteSpace(sessionKey) || string.IsNullOrWhiteSpace(tierId)) return;
            lock (_stateLock)
            {
                if (_stickySessions.Count > 500)
                {
                    DateTime cutoff = DateTime.UtcNow.AddMinutes(-30);
                    var stale = new List<string>();
                    foreach (var kv in _stickySessions) if (kv.Value.LastUsedUtc < cutoff) stale.Add(kv.Key);
                    foreach (var k in stale) _stickySessions.Remove(k);
                    if (_stickySessions.Count > 500) _stickySessions.Clear();
                }
                _stickySessions[sessionKey] = new StickySessionEntry { TierId = tierId, LastUsedUtc = DateTime.UtcNow };
            }
        }

        private static int ParseRetryAfterSeconds(WebHeaderCollection headers, string errBody)
        {
            try
            {
                if (headers != null)
                {
                    string msStr = headers["retry-after-ms"] ?? headers["x-ratelimit-reset-ms"];
                    double msVal;
                    if (!string.IsNullOrWhiteSpace(msStr) && double.TryParse(msStr.Trim(), out msVal) && msVal > 0)
                        return Math.Min(86400, Math.Max(1, (int)Math.Ceiling(msVal / 1000.0)));

                    string ra = headers["Retry-After"] ?? headers["retry-after"];
                    int raSec;
                    if (!string.IsNullOrWhiteSpace(ra) && int.TryParse(ra.Trim(), out raSec) && raSec > 0)
                        return Math.Min(86400, raSec);
                    DateTime raDate;
                    if (!string.IsNullOrWhiteSpace(ra) && DateTime.TryParse(ra.Trim(), out raDate))
                    {
                        int dSec = (int)Math.Ceiling((raDate.ToUniversalTime() - DateTime.UtcNow).TotalSeconds);
                        if (dSec > 0) return Math.Min(86400, dSec);
                    }
                }
                if (!string.IsNullOrWhiteSpace(errBody))
                {
                    var m1 = Regex.Match(errBody, @"(?:retryDelay|retry_after|retryAfter)""?\s*[:=]\s*""?(\d+(?:\.\d+)?)\s*(ms|s|m)?", RegexOptions.IgnoreCase);
                    if (m1.Success)
                    {
                        double val;
                        if (double.TryParse(m1.Groups[1].Value, out val) && val > 0)
                        {
                            string u = m1.Groups[2].Value.ToLowerInvariant();
                            if (u == "ms") val /= 1000.0;
                            else if (u == "m") val *= 60.0;
                            return Math.Min(86400, Math.Max(1, (int)Math.Ceiling(val)));
                        }
                    }
                }
            }
            catch { }
            return 0;
        }

        private static int SecondsUntilNextDailyReset(bool isGoogle)
        {
            DateTime now = DateTime.UtcNow;
            if (isGoogle)
            {
                try
                {
                    var tz = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
                    DateTime local = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
                    DateTime nextMidLocal = local.Date.AddDays(1);
                    DateTime nextMidUtc = TimeZoneInfo.ConvertTimeToUtc(nextMidLocal, tz);
                    return Math.Max(60, (int)Math.Ceiling((nextMidUtc - now).TotalSeconds));
                }
                catch { }
            }
            DateTime nextUtc = now.Date.AddDays(1);
            return Math.Max(60, (int)Math.Ceiling((nextUtc - now).TotalSeconds));
        }

        private static void MarkTierFailure(TierConfig tier, int statusCode, string errMsg, RouterConfig cfg)
        {
            int cooldownSec = cfg.CooldownErrorSec;
            string source = "heuristic";
            bool isConcurrency429 = IsConcurrencyLimit429(statusCode, errMsg);
            if (isConcurrency429)
            {
                cooldownSec = 2;
                source = "concurrency";
            }
            else if (statusCode == 429) cooldownSec = cfg.CooldownRateLimitSec;
            else if (statusCode == 401 || statusCode == 402 || statusCode == 403)
            {
                cooldownSec = cfg.CooldownAuthSec;
                source = statusCode == 402 ? "credit" : "authoritative";
            }

            int hdrRetrySec = 0;
            lock (_stateLock)
            {
                _threadRetryAfterSec.TryGetValue(Thread.CurrentThread.ManagedThreadId, out hdrRetrySec);
                _threadRetryAfterSec.Remove(Thread.CurrentThread.ManagedThreadId);
            }
            int bodyRetrySec = ParseRetryAfterSeconds(null, errMsg);
            int authRetrySec = isConcurrency429 ? Math.Min(5, Math.Max(hdrRetrySec, bodyRetrySec)) : Math.Max(hdrRetrySec, bodyRetrySec);
            if (authRetrySec > cooldownSec)
            {
                cooldownSec = authRetrySec;
                source = isConcurrency429 ? "concurrency" : "authoritative";
            }

            string errLower = (errMsg ?? "").ToLowerInvariant();
            if (statusCode == 429 && (errLower.Contains("per_day") || errLower.Contains("per day") || errLower.Contains("daily")))
            {
                bool isGoogle = string.Equals(tier.Dialect, "gemini", StringComparison.OrdinalIgnoreCase) ||
                                (tier.Provider ?? "").IndexOf("google", StringComparison.OrdinalIgnoreCase) >= 0;
                cooldownSec = Math.Max(cooldownSec, SecondsUntilNextDailyReset(isGoogle));
                source = "authoritative";
            }

            DateTime now = DateTime.UtcNow;
            DateTime newUntil = now.AddSeconds(cooldownSec);

            lock (_stateLock)
            {
                TierHealthState st;
                if (!_health.TryGetValue(tier.Id, out st))
                {
                    st = new TierHealthState();
                    _health[tier.Id] = st;
                }
                st.LastStatusCode = statusCode;
                st.LastError = errMsg ?? "";
                st.LastErrorUtc = now;
                st.FailureCount++;

                // No-shorten provenance guard: do not let heuristic errors shorten unexpired authoritative/credit bans.
                if (st.CooldownUntilUtc > now &&
                    !string.Equals(st.CooldownSource, "heuristic", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(source, "heuristic", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                if (newUntil > st.CooldownUntilUtc)
                {
                    st.CooldownUntilUtc = newUntil;
                    st.CooldownSource = source;
                }
            }
        }

        private static Dictionary<string, object> BuildRoutingEndpointsPayload()
        {
            var cfg = GetConfigSnapshot();
            var tierById = new Dictionary<string, TierConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in cfg.Tiers) tierById[t.Id] = t;

            var listOut = new List<object>();
            foreach (var rl in cfg.RoutingLists)
            {
                int activeCnt = 0;
                var inMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var outMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var tierIds = new List<string>();
                foreach (string tid in rl.TierIds)
                {
                    TierConfig t;
                    if (!tierById.TryGetValue(tid, out t)) continue;
                    tierIds.Add(t.Id);
                    if (t.Enabled && IsKeyEnabled(cfg, t.KeyId))
                    {
                        activeCnt++;
                        if (t.InputModalities != null) foreach (string m in t.InputModalities) inMods.Add(m);
                        if (t.OutputModalities != null) foreach (string m in t.OutputModalities) outMods.Add(m);
                    }
                }
                var inArr = new string[inMods.Count]; inMods.CopyTo(inArr);
                var outArr = new string[outMods.Count]; outMods.CopyTo(outArr);
                listOut.Add(new Dictionary<string, object>
                {
                    { "id", rl.Id },
                    { "slug", rl.Slug },
                    { "name", rl.Name },
                    { "kind", rl.Kind },
                    { "is_builtin", rl.IsBuiltin },
                    { "description", rl.Description },
                    { "rest_path", "/route/" + rl.Slug },
                    { "openai_model", "route/" + rl.Slug },
                    { "mcp_tool", "route_" + rl.Slug.Replace('-', '_') },
                    { "active_count", activeCnt },
                    { "total_count", tierIds.Count },
                    { "supported_inputs", inArr },
                    { "supported_outputs", outArr },
                    { "tier_ids", tierIds.ToArray() }
                });
            }

            return new Dictionary<string, object>
            {
                { "ok", true },
                { "port", _port },
                { "routing_algo", cfg.RoutingAlgo },
                { "endpoints", listOut.ToArray() }
            };
        }

        private static Dictionary<string, object> NormalizeOpenAiChatRequest(Dictionary<string, object> rawReq)
        {
            var copy = new Dictionary<string, object>();
            if (rawReq != null)
            {
                foreach (var kv in rawReq) copy[kv.Key] = kv.Value;
            }
            if (!copy.ContainsKey("messages") || copy["messages"] == null)
            {
                string prompt = JsonHelper.Str(copy, "prompt", "");
                string sys = JsonHelper.Str(copy, "system", "");
                var msgs = new List<object>();
                if (!string.IsNullOrWhiteSpace(sys))
                    msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", sys } });

                var atts = JsonHelper.Arr(copy, "attachments");
                if (atts != null && atts.Length > 0)
                {
                    var parts = new List<object>();
                    if (!string.IsNullOrEmpty(prompt))
                        parts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", prompt } });
                    foreach (var aObj in atts)
                    {
                        var ad = aObj as Dictionary<string, object>;
                        if (ad == null) continue;
                        string at = JsonHelper.Str(ad, "type", "").Trim().ToLowerInvariant();
                        string url = JsonHelper.Str(ad, "url", "");
                        string b64 = JsonHelper.Str(ad, "data", "");
                        string mime = JsonHelper.Str(ad, "mime_type", "");
                        if (at == "image" || mime.StartsWith("image/"))
                        {
                            string imgUrl = !string.IsNullOrWhiteSpace(url) ? url : ("data:" + (string.IsNullOrEmpty(mime) ? "image/png" : mime) + ";base64," + b64);
                            parts.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", imgUrl } } } });
                        }
                        else if (!string.IsNullOrEmpty(url) || !string.IsNullOrEmpty(b64))
                        {
                            parts.Add(new Dictionary<string, object>
                            {
                                { "type", "file" },
                                { "file", new Dictionary<string, object> { { "filename", JsonHelper.Str(ad, "filename", "attachment") }, { "file_data", b64 }, { "url", url }, { "mime_type", mime } } }
                            });
                        }
                    }
                    msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", parts.ToArray() } });
                }
                else
                {
                    msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", prompt } });
                }
                copy["messages"] = msgs.ToArray();
            }
            copy.Remove("prompt");
            copy.Remove("system");
            copy.Remove("attachments");
            copy.Remove("endpoint");
            copy.Remove("router");
            copy.Remove("slug");
            return copy;
        }

        private static bool ExecuteTtsBytes(TierConfig tier, Dictionary<string, object> reqJson, int timeoutSec, out int status, out byte[] audioBytes, out string contentType, out string err)
        {
            status = 0;
            audioBytes = null;
            contentType = "audio/mpeg";
            err = "";
            try
            {
                string b = (tier.BaseUrl ?? "").TrimEnd('/');
                string url = b.EndsWith("/audio/speech", StringComparison.OrdinalIgnoreCase) ? b : (b + "/audio/speech");
                string textInput = JsonHelper.Str(reqJson, "input", "");
                if (string.IsNullOrWhiteSpace(textInput)) textInput = JsonHelper.Str(reqJson, "prompt", "");
                string voice = JsonHelper.Str(reqJson, "voice", "alloy");
                string fmt = JsonHelper.Str(reqJson, "response_format", "mp3");
                var bodyObj = new Dictionary<string, object>
                {
                    { "model", tier.Model },
                    { "input", textInput },
                    { "voice", string.IsNullOrWhiteSpace(voice) ? "alloy" : voice },
                    { "response_format", string.IsNullOrWhiteSpace(fmt) ? "mp3" : fmt }
                };
                byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(bodyObj));
                var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);
                req.Accept = "audio/*, application/octet-stream, application/json";
                try
                {
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var ms = new MemoryStream())
                    {
                        status = (int)resp.StatusCode;
                        contentType = resp.ContentType ?? "audio/mpeg";
                        resp.GetResponseStream().CopyTo(ms);
                        audioBytes = ms.ToArray();
                        if (status >= 200 && status < 300 && audioBytes.Length > 0) return true;
                        err = "Empty audio response (HTTP " + status + ")";
                        return false;
                    }
                }
                catch (WebException wex)
                {
                    ReadWebException(wex, out status, out err);
                    return false;
                }
            }
            catch (Exception ex)
            {
                err = ex.Message;
                if (status == 0) status = 502;
                return false;
            }
        }

        private static bool ExecuteSttBytes(TierConfig tier, byte[] audioBytes, string filename, string language, string prompt, int timeoutSec, out int status, out string rawJson, out string err)
        {
            status = 0;
            rawJson = null;
            err = "";
            try
            {
                string fname = string.IsNullOrWhiteSpace(filename) ? "audio.wav" : Path.GetFileName(filename);
                string mime = fname.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? "audio/mpeg" :
                    (fname.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? "audio/ogg" :
                    (fname.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) ? "audio/webm" : "audio/wav"));

                if (string.Equals(tier.Dialect, "gemini", StringComparison.OrdinalIgnoreCase))
                {
                    var gemReq = new Dictionary<string, object>
                    {
                        { "contents", new object[] {
                            new Dictionary<string, object> {
                                { "parts", new object[] {
                                    new Dictionary<string, object> { { "text", string.IsNullOrWhiteSpace(prompt) ? "Transcribe this audio accurately and return only the transcription text." : prompt } },
                                    new Dictionary<string, object> { { "inline_data", new Dictionary<string, object> { { "mime_type", mime }, { "data", Convert.ToBase64String(audioBytes) } } } }
                                } }
                            }
                        } }
                    };
                    string urlG = ResolveGeminiUrl(tier, false);
                    byte[] payloadG = Encoding.UTF8.GetBytes(JsonHelper.Serialize(gemReq));
                    var reqG = BuildHttpRequest(urlG, "POST", tier, payloadG, timeoutSec);
                    try
                    {
                        using (var respG = (HttpWebResponse)reqG.GetResponse())
                        using (var srG = new StreamReader(respG.GetResponseStream(), Encoding.UTF8))
                        {
                            status = (int)respG.StatusCode;
                            string rawG = srG.ReadToEnd();
                            var docG = JsonHelper.ParseDict(rawG);
                            var cands = docG != null ? JsonHelper.Arr(docG, "candidates") : null;
                            string txtG = "";
                            if (cands != null && cands.Length > 0)
                            {
                                var c0 = cands[0] as Dictionary<string, object>;
                                var content = c0 != null ? JsonHelper.Dict(c0, "content") : null;
                                var parts = content != null ? JsonHelper.Arr(content, "parts") : null;
                                if (parts != null)
                                {
                                    foreach (var pObj in parts)
                                    {
                                        var pd = pObj as Dictionary<string, object>;
                                        if (pd != null) txtG += JsonHelper.Str(pd, "text", "");
                                    }
                                }
                            }
                            rawJson = JsonHelper.Serialize(new Dictionary<string, object> { { "text", txtG.Trim() } });
                            return true;
                        }
                    }
                    catch (WebException wexG)
                    {
                        ReadWebException(wexG, out status, out err);
                        return false;
                    }
                }

                string b = (tier.BaseUrl ?? "").TrimEnd('/');
                string url = b.EndsWith("/audio/transcriptions", StringComparison.OrdinalIgnoreCase) ? b : (b + "/audio/transcriptions");
                string boundary = "----CloudRouterBoundary" + Guid.NewGuid().ToString("N");

                using (var ms = new MemoryStream())
                {
                    var headSb = new StringBuilder();
                    headSb.Append("--").Append(boundary).Append("\r\n");
                    headSb.Append("Content-Disposition: form-data; name=\"model\"\r\n\r\n").Append(tier.Model).Append("\r\n");
                    if (!string.IsNullOrWhiteSpace(language))
                    {
                        headSb.Append("--").Append(boundary).Append("\r\n");
                        headSb.Append("Content-Disposition: form-data; name=\"language\"\r\n\r\n").Append(language).Append("\r\n");
                    }
                    if (!string.IsNullOrWhiteSpace(prompt))
                    {
                        headSb.Append("--").Append(boundary).Append("\r\n");
                        headSb.Append("Content-Disposition: form-data; name=\"prompt\"\r\n\r\n").Append(prompt).Append("\r\n");
                    }
                    headSb.Append("--").Append(boundary).Append("\r\n");
                    headSb.Append("Content-Disposition: form-data; name=\"file\"; filename=\"").Append(fname).Append("\"\r\n");
                    headSb.Append("Content-Type: ").Append(mime).Append("\r\n\r\n");

                    byte[] headBytes = Encoding.UTF8.GetBytes(headSb.ToString());
                    byte[] footer = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
                    ms.Write(headBytes, 0, headBytes.Length);
                    ms.Write(audioBytes, 0, audioBytes.Length);
                    ms.Write(footer, 0, footer.Length);
                    byte[] multipartBytes = ms.ToArray();

                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "POST";
                    req.Timeout = timeoutSec * 1000;
                    req.ReadWriteTimeout = timeoutSec * 1000;
                    req.KeepAlive = true;
                    req.Proxy = null;
                    req.ContentType = "multipart/form-data; boundary=" + boundary;
                    req.Accept = "application/json, text/plain";
                    if (tier.Dialect == "anthropic")
                    {
                        if (!string.IsNullOrWhiteSpace(tier.ApiKey)) req.Headers["x-api-key"] = tier.ApiKey;
                    }
                    else if (tier.Dialect != "gemini")
                    {
                        ApplyOpenAiAuth(req, tier);
                    }
                    if (!string.IsNullOrWhiteSpace(tier.CustomHeadersJson))
                    {
                        var hdrs = JsonHelper.ParseDict(tier.CustomHeadersJson);
                        if (hdrs != null)
                        {
                            foreach (var kv in hdrs) { try { req.Headers[kv.Key] = Convert.ToString(kv.Value); } catch { } }
                        }
                    }
                    req.ContentLength = multipartBytes.Length;
                    using (var s = req.GetRequestStream()) s.Write(multipartBytes, 0, multipartBytes.Length);

                    try
                    {
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        {
                            status = (int)resp.StatusCode;
                            rawJson = sr.ReadToEnd();
                            if (status >= 200 && status < 300) return true;
                            err = "HTTP " + status + ": " + rawJson;
                            return false;
                        }
                    }
                    catch (WebException wex)
                    {
                        ReadWebException(wex, out status, out err);
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                err = ex.Message;
                if (status == 0) status = 502;
                return false;
            }
        }

        private static bool ExecuteVideoTier(TierConfig tier, Dictionary<string, object> reqJson, int timeoutSec, out int status, out string respJsonStr, out string err)
        {
            status = 0;
            respJsonStr = null;
            err = "";
            string baseU = (tier.BaseUrl ?? "").TrimEnd('/');
            string url = baseU.EndsWith("/videos/generations", StringComparison.OrdinalIgnoreCase) ? baseU : (baseU + "/videos/generations");
            var bodyOut = new Dictionary<string, object>();
            if (reqJson != null)
            {
                foreach (var kv in reqJson) bodyOut[kv.Key] = kv.Value;
            }
            bodyOut["model"] = tier.Model;
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(bodyOut));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    respJsonStr = sr.ReadToEnd();
                    return status >= 200 && status < 300 && !string.IsNullOrEmpty(respJsonStr);
                }
            }
            catch (WebException wex)
            {
                ReadWebException(wex, out status, out err);
                return false;
            }
        }

        private static string ComputeShortSha256(string s)
        {
            using (var sha = SHA256.Create())
            {
                byte[] b = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                var sb = new StringBuilder(16);
                for (int i = 0; i < 8 && i < b.Length; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static bool HasCacheControlMarker(Dictionary<string, object> msg)
        {
            if (msg == null) return false;
            if (msg.ContainsKey("cache_control") && msg["cache_control"] != null) return true;
            object rawC = msg.ContainsKey("content") ? msg["content"] : null;
            var arr = rawC as object[];
            if (arr == null && rawC is ArrayList) arr = ((ArrayList)rawC).ToArray();
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    var d = item as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("cache_control") && d["cache_control"] != null) return true;
                }
            }
            return false;
        }

        private static string RtkCompactToolText(string body)
        {
            if (string.IsNullOrEmpty(body) || body.Length < 800) return body;
            // 1. Strip ANSI terminal escape sequences
            string work = Regex.Replace(body, @"\x1b\[[0-9;?]*[ -/]*[@-~]", "");

            // 2. Collapse repeated lines (>= 3 occurrences) while preserving order
            string[] lines = work.Replace("\r\n", "\n").Split('\n');
            if (lines.Length >= 8)
            {
                var lineCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (string ln in lines)
                {
                    string key = ln.TrimEnd();
                    if (key.Length < 4) continue;
                    int cnt;
                    lineCounts.TryGetValue(key, out cnt);
                    lineCounts[key] = cnt + 1;
                }
                var collapsed = new List<string>(lines.Length);
                var emittedRepeat = new HashSet<string>(StringComparer.Ordinal);
                foreach (string ln in lines)
                {
                    string key = ln.TrimEnd();
                    int cnt;
                    if (key.Length >= 4 && lineCounts.TryGetValue(key, out cnt) && cnt >= 3)
                    {
                        if (emittedRepeat.Add(key))
                            collapsed.Add(ln + "  (x" + cnt + " repeated)");
                    }
                    else
                    {
                        collapsed.Add(ln);
                    }
                }
                work = string.Join("\n", collapsed.ToArray());
            }

            // 3. Anchored head + error-lines + tail compaction for oversized tool dumps
            if (work.Length > 8000)
            {
                var errLines = new List<string>();
                foreach (string ln in work.Split('\n'))
                {
                    string llow = ln.ToLowerInvariant();
                    if ((llow.Contains("error") || llow.Contains("exception") || llow.Contains("traceback") || llow.Contains("failed") || llow.Contains("warning:")) && errLines.Count < 14)
                        errLines.Add(ln.TrimEnd('\r'));
                }
                string hash = ComputeShortSha256(body);
                string errSec = errLines.Count > 0 ? ("\n[Preserved error/warning lines]\n" + string.Join("\n", errLines.ToArray()) + "\n") : "\n";
                work = work.Substring(0, 3200) + "\n...[compacted sha256=" + hash + "; original=" + body.Length + " chars]..." + errSec + work.Substring(work.Length - 3200);
            }
            return PassesCompactionFidelity(body, work) ? work : body;
        }

        private static bool PassesCompactionFidelity(string orig, string compacted)
        {
            if (string.IsNullOrEmpty(orig)) return true;
            if (string.IsNullOrEmpty(compacted) || compacted.Length > orig.Length) return false;
            string[] lines = orig.Replace("\r\n", "\n").Split('\n');
            int checkedCritical = 0;
            for (int i = 0; i < lines.Length && checkedCritical < 12; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length < 6) continue;
                string low = trimmed.ToLowerInvariant();
                bool isCritical = trimmed.StartsWith("diff --git", StringComparison.Ordinal) ||
                    trimmed.StartsWith("@@ ", StringComparison.Ordinal) ||
                    low.Contains("error:") || low.Contains("exception:") || low.Contains("traceback");
                if (isCritical)
                {
                    checkedCritical++;
                    string probe = trimmed.Length > 80 ? trimmed.Substring(0, 80) : trimmed;
                    if (compacted.IndexOf(probe, StringComparison.Ordinal) < 0) return false;
                }
            }
            return true;
        }

        private static string ApplyPromptCompression(Dictionary<string, object> reqJson, System.Collections.Specialized.NameValueCollection headers)
        {
            if (reqJson == null) return "";
            string mode = GetStrHeaderOrBody(headers, reqJson, "X-Router-Compress", "compress").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(mode))
            {
                var cfg = GetConfigSnapshot();
                mode = (cfg != null ? cfg.CompressionMode : "off") ?? "off";
                mode = mode.Trim().ToLowerInvariant();
            }
            if (string.IsNullOrEmpty(mode) || mode == "off" || mode == "false" || mode == "0") return "";
            bool isRtk = (mode == "rtk");
            bool isStandard = (mode == "standard" || mode == "aggressive" || mode == "true" || mode == "1");
            if (mode != "lossless" && !isRtk && !isStandard) return "";

            var rawMsgs = JsonHelper.Arr(reqJson, "messages");
            if (rawMsgs == null || rawMsgs.Length < 3) return "";

            try
            {
                int beforeChars = 0;
                int afterChars = 0;
                var msgList = new List<Dictionary<string, object>>();
                foreach (var obj in rawMsgs)
                {
                    var d = obj as Dictionary<string, object>;
                    if (d == null) continue;
                    var copy = new Dictionary<string, object>(d);
                    msgList.Add(copy);
                    beforeChars += ExtractTextContent(copy.ContainsKey("content") ? copy["content"] : null).Length;
                }

                // Cache-aware prefix freeze: determine trailing index of system/cache_control prefix and NEVER mutate before/inside it.
                int frozenPrefixEnd = 0;
                for (int idx = 0; idx < msgList.Count - 1; idx++)
                {
                    string role = JsonHelper.Str(msgList[idx], "role", "").ToLowerInvariant();
                    if (role == "system" || role == "developer" || HasCacheControlMarker(msgList[idx]))
                        frozenPrefixEnd = idx + 1;
                    else
                        break;
                }
                if (isStandard && !HasCacheControlMarker(msgList[0]))
                {
                    // Only dedup consecutive identical extra system turns outside frozen cached prefixes
                    var seenSys = new HashSet<string>(StringComparer.Ordinal);
                    var nextList = new List<Dictionary<string, object>>(msgList.Count);
                    foreach (var m in msgList)
                    {
                        string role = JsonHelper.Str(m, "role", "").ToLowerInvariant();
                        if (role == "system" || role == "developer")
                        {
                            string stxt = ExtractTextContent(m.ContainsKey("content") ? m["content"] : null).Trim();
                            if (!string.IsNullOrEmpty(stxt) && !seenSys.Add(stxt)) continue;
                        }
                        nextList.Add(m);
                    }
                    msgList = nextList;
                }

                var deduped = msgList;

                // RTK + Standard: supersede older read_file/view calls for identical paths & compact old CLI tool outputs (keep latest turn untouched)
                if ((isRtk || isStandard) && deduped.Count > 2)
                {
                    var callIdToPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var toolMsgLatestIdxByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int idx = frozenPrefixEnd; idx < deduped.Count; idx++)
                    {
                        var m = deduped[idx];
                        string role = JsonHelper.Str(m, "role", "").ToLowerInvariant();
                        if (role == "assistant")
                        {
                            var tcs = JsonHelper.Arr(m, "tool_calls");
                            if (tcs != null)
                            {
                                foreach (var tcObj in tcs)
                                {
                                    var tc = tcObj as Dictionary<string, object>;
                                    var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                                    if (fn == null) continue;
                                    string fnName = JsonHelper.Str(fn, "name", "").ToLowerInvariant();
                                    if (fnName.Contains("read") || fnName.Contains("view") || fnName == "cat")
                                    {
                                        var argDict = JsonHelper.ParseDict(JsonHelper.Str(fn, "arguments", "{}"));
                                        if (argDict != null)
                                        {
                                            string fpath = JsonHelper.Str(argDict, "path", JsonHelper.Str(argDict, "file_path", JsonHelper.Str(argDict, "Path", "")));
                                            string tcId = JsonHelper.Str(tc, "id", "");
                                            if (!string.IsNullOrWhiteSpace(fpath) && !string.IsNullOrEmpty(tcId))
                                                callIdToPath[tcId] = fpath.Trim().Replace('\\', '/').ToLowerInvariant();
                                        }
                                    }
                                }
                            }
                        }
                        else if (role == "tool")
                        {
                            string tcId = JsonHelper.Str(m, "tool_call_id", "");
                            string pth;
                            if (!string.IsNullOrEmpty(tcId) && callIdToPath.TryGetValue(tcId, out pth))
                                toolMsgLatestIdxByPath[pth] = idx;
                        }
                    }

                    // Keep the most recent tool output completely raw if it's at the tail; only compact older turns
                    int limitIdx = Math.Max(frozenPrefixEnd, deduped.Count - 2);
                    for (int idx = frozenPrefixEnd; idx < limitIdx; idx++)
                    {
                        var m = deduped[idx];
                        if (HasCacheControlMarker(m)) continue;
                        if (!string.Equals(JsonHelper.Str(m, "role", ""), "tool", StringComparison.OrdinalIgnoreCase)) continue;
                        string tcId = JsonHelper.Str(m, "tool_call_id", "");
                        string pth;
                        int latestIdx;
                        if (isStandard && !string.IsNullOrEmpty(tcId) && callIdToPath.TryGetValue(tcId, out pth) &&
                            toolMsgLatestIdxByPath.TryGetValue(pth, out latestIdx) && idx < latestIdx)
                        {
                            m["content"] = "[superseded earlier read of " + pth + " — see latest version later in conversation]";
                            continue;
                        }
                        if (m.ContainsKey("content") && m["content"] is string)
                        {
                            string body = (string)m["content"];
                            m["content"] = RtkCompactToolText(body);
                        }
                    }
                }

                // Lossless / Standard: deduplicate identical multi-line blocks across older non-system turns outside frozen prefix
                if (mode == "lossless" || isStandard)
                {
                    var seenBlocks = new HashSet<string>(StringComparer.Ordinal);
                    for (int idx = frozenPrefixEnd; idx < deduped.Count - 1; idx++)
                    {
                        var m = deduped[idx];
                        if (HasCacheControlMarker(m)) continue;
                        string role = JsonHelper.Str(m, "role", "").ToLowerInvariant();
                        if (role == "system" || role == "developer") continue;
                        if (!(m.ContainsKey("content") && m["content"] is string)) continue;
                        string txt = (string)m["content"];
                        if (txt.Length < 140) continue;
                        string[] paras = Regex.Split(txt, @"\r?\n\r?\n");
                        if (paras.Length < 2) continue;
                        bool mod = false;
                        for (int p = 0; p < paras.Length; p++)
                        {
                            string para = paras[p].Trim();
                            if (para.Length >= 120 && para.IndexOf('\n') >= 0)
                            {
                                if (!seenBlocks.Add(para))
                                {
                                    string preview = para.Substring(0, Math.Min(50, para.Length)).Replace("\n", " ");
                                    paras[p] = "[repeated earlier block: " + preview + "...]";
                                    mod = true;
                                }
                            }
                        }
                        if (mod) m["content"] = string.Join("\n\n", paras);
                    }
                }

                foreach (var m in deduped)
                    afterChars += ExtractTextContent(m.ContainsKey("content") ? m["content"] : null).Length;

                if (afterChars <= beforeChars)
                {
                    reqJson["messages"] = deduped.ToArray();
                    int savedTok = Math.Max(0, (beforeChars - afterChars) / 4);
                    return (isStandard ? "standard" : (isRtk ? "rtk" : "lossless")) + ";saved~=" + savedTok;
                }
            }
            catch { }
            return "";
        }

        private static bool DispatchFusion(
            Dictionary<string, object> reqJson,
            System.Collections.Specialized.NameValueCollection headers,
            string outModelName,
            out int httpStatus,
            out string resultJsonStr,
            out string selectedTierId,
            out string selectedModel)
        {
            httpStatus = 502;
            resultJsonStr = null;
            selectedTierId = "";
            selectedModel = "";

            var cfg = GetConfigSnapshot();
            string baseSlug = JsonHelper.Str(reqJson, "endpoint", "");
            if (string.IsNullOrWhiteSpace(baseSlug) || string.Equals(baseSlug, "fusion", StringComparison.OrdinalIgnoreCase))
                baseSlug = "coding";

            var tools = JsonHelper.Arr(reqJson, "tools");
            if (tools != null && tools.Length > 0)
            {
                // Tools run sequentially through standard router list rather than parallel multi-model splitting
                string dummySlug, dummyKind;
                return DispatchUnifiedRoute(baseSlug, reqJson, headers, out httpStatus, out resultJsonStr, out selectedTierId, out selectedModel, out dummySlug, out dummyKind);
            }

            string complexity = GetStrHeaderOrBody(headers, reqJson, "X-Task-Complexity", "complexity");
            string prefModel = GetStrHeaderOrBody(headers, reqJson, "X-Preferred-Model", "preferred_model");
            RoutingListConfig rList; string dKind; int eStat; string eMsg;
            var candidates = ResolveRouteCandidates(cfg, baseSlug, reqJson, complexity, prefModel, out rList, out dKind, out eStat, out eMsg);
            if (eStat != 0)
            {
                httpStatus = eStat;
                resultJsonStr = JsonHelper.Serialize(OpenAiError(eMsg));
                return false;
            }

            int k = Math.Max(2, Math.Min(5, JsonHelper.Int(reqJson, "k", 3)));
            var panel = new List<TierConfig>();
            var seenSigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DateTime now = DateTime.UtcNow;

            foreach (var t in candidates)
            {
                bool inCd = false;
                lock (_stateLock)
                {
                    TierHealthState st;
                    if (_health.TryGetValue(t.Id, out st) && st != null && st.CooldownUntilUtc > now) inCd = true;
                }
                if (inCd) continue;
                string sig = GetEndpointSignature(t);
                string mdl = (t.Model ?? "").ToLowerInvariant();
                if (seenSigs.Contains(sig) || seenModels.Contains(mdl)) continue;
                seenSigs.Add(sig);
                seenModels.Add(mdl);
                panel.Add(t);
                if (panel.Count >= k) break;
            }
            if (panel.Count == 0 && candidates.Count > 0) panel.Add(candidates[0]);
            if (panel.Count == 0)
            {
                httpStatus = 503;
                resultJsonStr = JsonHelper.Serialize(OpenAiError("No eligible models available for fusion."));
                return false;
            }

            var normReq = NormalizeOpenAiChatRequest(reqJson);
            normReq["stream"] = false;

            var drafts = new string[panel.Count];
            var draftModels = new string[panel.Count];
            var draftOk = new bool[panel.Count];
            int remaining = panel.Count;
            var doneEvt = new ManualResetEvent(false);
            int evtReleased = 0; // ref-count: waiter + panel workers; dispose only after all finish
            int activeHandles = panel.Count + 1;
            Action releaseEvt = delegate
            {
                if (Interlocked.Decrement(ref activeHandles) == 0 && Interlocked.Exchange(ref evtReleased, 1) == 0)
                {
                    try { doneEvt.Dispose(); } catch { }
                }
            };
            for (int idx = 0; idx < panel.Count; idx++)
            {
                int localIdx = idx;
                var tier = panel[localIdx];
                ThreadPool.QueueUserWorkItem(delegate
                {
                    long rid = BeginActiveRoute(tier, "fusion");
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        int st; string rj; string err;
                        bool ok = ExecuteNonStreamingTier(tier, normReq, Math.Min(cfg.RequestTimeoutSec, 30), tier.Model, out st, out rj, out err);
                        sw.Stop();
                        if (ok && !IsEmptyChatCompletion(rj))
                        {
                            var doc = JsonHelper.ParseDict(rj);
                            var chs = doc != null ? JsonHelper.Arr(doc, "choices") : null;
                            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
                            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
                            string txt = msg != null ? JsonHelper.Str(msg, "content", "") : "";
                            if (!string.IsNullOrWhiteSpace(txt))
                            {
                                drafts[localIdx] = txt;
                                draftModels[localIdx] = tier.Name + " (" + tier.Model + ")";
                                draftOk[localIdx] = true;
                                MarkTierSuccess(tier);
                                RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                            }
                        }
                        else
                        {
                            MarkTierFailure(tier, st == 0 ? 502 : st, err, cfg);
                            RecordTierOutcome(tier.Id, false, Math.Max(1, sw.ElapsedMilliseconds));
                        }
                    }
                    catch { }
                    finally
                    {
                        EndActiveRoute(rid);
                        try
                        {
                            if (Interlocked.Decrement(ref remaining) == 0) doneEvt.Set();
                        }
                        catch (ObjectDisposedException) { }
                        releaseEvt();
                    }
                });
            }
            doneEvt.WaitOne(28000);
            releaseEvt();

            var validDrafts = new List<string>();
            var validNames = new List<string>();
            for (int i = 0; i < panel.Count; i++)
            {
                if (draftOk[i] && !string.IsNullOrWhiteSpace(drafts[i]))
                {
                    validDrafts.Add(drafts[i]);
                    validNames.Add(draftModels[i]);
                }
            }

            if (validDrafts.Count == 0)
            {
                httpStatus = 502;
                resultJsonStr = JsonHelper.Serialize(OpenAiError("All fusion panel models failed to produce a valid draft."));
                return false;
            }

            if (validDrafts.Count == 1)
            {
                selectedTierId = panel[0].Id;
                selectedModel = validNames[0];
                httpStatus = 200;
                resultJsonStr = JsonHelper.Serialize(new Dictionary<string, object>
                {
                    { "id", "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8) },
                    { "object", "chat.completion" },
                    { "created", UnixNow() },
                    { "model", outModelName },
                    { "choices", new object[] {
                        new Dictionary<string, object> {
                            { "index", 0 },
                            { "message", new Dictionary<string, object> { { "role", "assistant" }, { "content", validDrafts[0] } } },
                            { "finish_reason", "stop" }
                        }
                    }},
                    { "x_fusion", new Dictionary<string, object> { { "synthesized", false }, { "panel", validNames.ToArray() } } }
                });
                return true;
            }

            // Synthesize multiple drafts using highest-ranked ready model (#01)
            string origUser = "";
            var origMsgs = JsonHelper.Arr(normReq, "messages");
            if (origMsgs != null)
            {
                for (int i = origMsgs.Length - 1; i >= 0; i--)
                {
                    var md = origMsgs[i] as Dictionary<string, object>;
                    if (md != null && string.Equals(JsonHelper.Str(md, "role", ""), "user", StringComparison.OrdinalIgnoreCase))
                    {
                        origUser = ExtractTextContent(md.ContainsKey("content") ? md["content"] : null);
                        break;
                    }
                }
            }

            var judgePrompt = new StringBuilder();
            judgePrompt.Append("You are a master synthesis judge. Combine the best insights, resolve contradictions, and deliver one authoritative, concise answer to the user's prompt.\n\n");
            judgePrompt.Append("User Request:\n").Append(origUser).Append("\n\n");
            for (int d = 0; d < validDrafts.Count; d++)
            {
                judgePrompt.Append("--- Candidate Response ").Append(d + 1).Append(" ---\n");
                string dt = validDrafts[d];
                if (dt.Length > 8000) dt = dt.Substring(0, 8000);
                judgePrompt.Append(dt).Append("\n\n");
            }

            var judgeReq = new Dictionary<string, object>
            {
                { "stream", false },
                { "messages", new object[] {
                    new Dictionary<string, object> { { "role", "user" }, { "content", judgePrompt.ToString() } }
                }}
            };
            if (normReq.ContainsKey("max_tokens")) judgeReq["max_tokens"] = normReq["max_tokens"];

            var judgeTier = panel[0];
            long jRid = BeginActiveRoute(judgeTier, "fusion-judge");
            var jSw = Stopwatch.StartNew();
            try
            {
                int jSt; string jJson; string jErr;
                bool jOk = ExecuteNonStreamingTier(judgeTier, judgeReq, Math.Min(cfg.RequestTimeoutSec, 45), outModelName, out jSt, out jJson, out jErr);
                jSw.Stop();
                if (jOk && !IsEmptyChatCompletion(jJson))
                {
                    MarkTierSuccess(judgeTier);
                    RecordTierLatency(judgeTier.Id, jSw.ElapsedMilliseconds);
                    var doc = JsonHelper.ParseDict(jJson);
                    if (doc != null)
                    {
                        doc["x_fusion"] = new Dictionary<string, object>
                        {
                            { "synthesized", true },
                            { "judge", judgeTier.Name },
                            { "panel", validNames.ToArray() }
                        };
                        resultJsonStr = JsonHelper.Serialize(doc);
                    }
                    else resultJsonStr = jJson;
                    selectedTierId = judgeTier.Id;
                    selectedModel = judgeTier.Model;
                    httpStatus = 200;
                    return true;
                }
            }
            catch { }
            finally { EndActiveRoute(jRid); }

            // Judge fallback: pick longest coherent draft
            int bestIdx = 0;
            for (int d = 1; d < validDrafts.Count; d++)
                if (validDrafts[d].Length > validDrafts[bestIdx].Length) bestIdx = d;

            httpStatus = 200;
            selectedTierId = panel[0].Id;
            selectedModel = validNames[bestIdx];
            resultJsonStr = JsonHelper.Serialize(new Dictionary<string, object>
            {
                { "id", "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8) },
                { "object", "chat.completion" },
                { "created", UnixNow() },
                { "model", outModelName },
                { "choices", new object[] {
                    new Dictionary<string, object> {
                        { "index", 0 },
                        { "message", new Dictionary<string, object> { { "role", "assistant" }, { "content", validDrafts[bestIdx] } } },
                        { "finish_reason", "stop" }
                    }
                }},
                { "x_fusion", new Dictionary<string, object> { { "synthesized", false }, { "panel", validNames.ToArray() } } }
            });
            return true;
        }

        private static void HandleFusionHttp(HttpListenerResponse resp, Dictionary<string, object> reqJson, System.Collections.Specialized.NameValueCollection headers, string outModelName, bool stream)
        {
            Interlocked.Increment(ref _totalRequests);
            int httpStatus; string resultStr; string tid; string mdl;
            bool ok = DispatchFusion(reqJson, headers, outModelName, out httpStatus, out resultStr, out tid, out mdl);
            if (!ok) { WriteJson(resp, httpStatus, JsonHelper.ParseDict(resultStr ?? "{}") ?? OpenAiError("Fusion failed.")); return; }
            if (!string.IsNullOrEmpty(tid)) resp.Headers["X-Router-Tier"] = tid;
            if (!string.IsNullOrEmpty(mdl)) resp.Headers["X-Router-Model"] = mdl;
            resp.Headers["X-Router-Fusion"] = "true";

            if (stream)
            {
                var doc = JsonHelper.ParseDict(resultStr);
                var chs = doc != null ? JsonHelper.Arr(doc, "choices") : null;
                var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
                var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
                string txt = msg != null ? JsonHelper.Str(msg, "content", "") : "";
                resp.StatusCode = 200;
                resp.ContentType = "text/event-stream; charset=utf-8";
                resp.SendChunked = true;
                resp.Headers["Cache-Control"] = "no-cache";
                bool sr = false;
                string cid = "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                long cr = UnixNow();
                Action<string> emit = delegate(string s)
                {
                    byte[] b = Encoding.UTF8.GetBytes(s);
                    resp.OutputStream.Write(b, 0, b.Length);
                    resp.OutputStream.Flush();
                };
                EmitOpenAiDelta(emit, cid, cr, outModelName, ref sr, txt, null, null, null, null);
                EmitOpenAiDelta(emit, cid, cr, outModelName, ref sr, null, null, null, "stop", null);
                emit("data: [DONE]\n\n");
                resp.Close();
                return;
            }

            resp.StatusCode = 200;
            resp.ContentType = "application/json; charset=utf-8";
            byte[] bytes = Encoding.UTF8.GetBytes(resultStr ?? "{}");
            resp.ContentLength64 = bytes.Length;
            resp.OutputStream.Write(bytes, 0, bytes.Length);
            resp.Close();
        }

        private static Dictionary<string, string> BuildAnthropicToolPropTypes(Dictionary<string, object> oaiReq, string toolName)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var tools = oaiReq != null ? JsonHelper.Arr(oaiReq, "tools") : null;
            if (tools == null) return map;
            foreach (var tObj in tools)
            {
                var td = tObj as Dictionary<string, object>;
                var fn = td != null ? JsonHelper.Dict(td, "function") : null;
                if (fn == null) continue;
                if (!string.Equals(JsonHelper.Str(fn, "name", ""), toolName, StringComparison.OrdinalIgnoreCase)) continue;
                var prms = JsonHelper.Dict(fn, "parameters");
                var props = prms != null ? JsonHelper.Dict(prms, "properties") : null;
                if (props != null)
                {
                    foreach (var kv in props)
                    {
                        var pd = kv.Value as Dictionary<string, object>;
                        if (pd != null) map[kv.Key] = JsonHelper.Str(pd, "type", "string").ToLowerInvariant();
                    }
                }
                break;
            }
            return map;
        }

        private static string ExtractAnthropicDocumentText(Dictionary<string, object> docBlk)
        {
            if (docBlk == null) return "";
            string title = JsonHelper.Str(docBlk, "title", "");
            var src = JsonHelper.Dict(docBlk, "source");
            if (src == null) return "";
            string st = JsonHelper.Str(src, "type", "").ToLowerInvariant();
            string mt = JsonHelper.Str(src, "media_type", "").ToLowerInvariant();
            string txt = "";
            if (st == "text" || st == "content")
                txt = JsonHelper.Str(src, "data", JsonHelper.Str(src, "text", ""));
            else if (st == "base64" && (mt.StartsWith("text/") || mt == "application/json" || mt == "application/xml"))
            {
                try { txt = Encoding.UTF8.GetString(Convert.FromBase64String(JsonHelper.Str(src, "data", ""))); } catch { }
            }
            else if (mt == "application/pdf")
            {
                return "[PDF document attached" + (string.IsNullOrEmpty(title) ? "" : ": " + title) + "; binary PDF requires native multimodal model or extracted text.]";
            }
            if (string.IsNullOrEmpty(txt)) return "";
            return (string.IsNullOrEmpty(title) ? "" : "[Document: " + title + "]\n") + txt;
        }

        private static Dictionary<string, object> TranslateAnthropicToOpenAi(Dictionary<string, object> antReq, out string complexity, out string prefModel, out string targetSlug)
        {
            complexity = "";
            prefModel = "";
            targetSlug = "coding";

            string reqModel = JsonHelper.Str(antReq, "model", "").Trim();
            string reqLower = reqModel.ToLowerInvariant();
            if (reqModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase))
            {
                targetSlug = reqModel.Substring(6).Trim();
            }
            else if (!string.IsNullOrEmpty(reqModel) && !reqLower.StartsWith("claude-"))
            {
                prefModel = reqModel;
            }
            else if (reqLower.Contains("haiku"))
            {
                complexity = "low";
                targetSlug = "chat";
            }
            else if (reqLower.Contains("opus"))
            {
                complexity = "high";
                targetSlug = "coding";
            }

            var thk = JsonHelper.Dict(antReq, "thinking");
            bool disableThinking = false;
            if (thk != null)
            {
                string thType = JsonHelper.Str(thk, "type", "").Trim().ToLowerInvariant();
                if (thType == "enabled") complexity = "xhigh";
                else if (thType == "adaptive" && string.IsNullOrEmpty(complexity)) complexity = "high";
                else if (thType == "disabled" || thType == "off" || thType == "none") disableThinking = true;
            }

            var oaiMsgs = new List<Dictionary<string, object>>();
            object sysObj = antReq.ContainsKey("system") ? antReq["system"] : null;
            int totalChars = 0;
            if (sysObj != null)
            {
                string sysTxt = ExtractTextContent(sysObj);
                if (!string.IsNullOrWhiteSpace(sysTxt))
                {
                    oaiMsgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", sysTxt } });
                    totalChars += sysTxt.Length;
                }
            }

            var msgs = JsonHelper.Arr(antReq, "messages");
            if (msgs != null)
            {
                foreach (var mObj in msgs)
                {
                    var m = mObj as Dictionary<string, object>;
                    if (m == null) continue;
                    string role = JsonHelper.Str(m, "role", "user").ToLowerInvariant();
                    object contentObj = m.ContainsKey("content") ? m["content"] : "";
                    if (contentObj is string)
                    {
                        string cs = (string)contentObj;
                        oaiMsgs.Add(new Dictionary<string, object> { { "role", role }, { "content", cs } });
                        totalChars += cs.Length;
                        continue;
                    }
                    var arr = contentObj as System.Collections.IEnumerable;
                    if (arr == null) continue;

                    var contentParts = new List<Dictionary<string, object>>();
                    var deferredToolImgs = new List<Dictionary<string, object>>();
                    var toolCalls = new List<Dictionary<string, object>>();
                    var toolResultMsgs = new List<Dictionary<string, object>>();
                    var textSb = new StringBuilder();
                    foreach (var blkObj in arr)
                    {
                        var b = blkObj as Dictionary<string, object>;
                        if (b == null) continue;
                        string bt = JsonHelper.Str(b, "type", "").ToLowerInvariant();
                        if (bt == "text")
                        {
                            string t = JsonHelper.Str(b, "text", "");
                            textSb.Append(t);
                            totalChars += t.Length;
                            contentParts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", t } });
                        }
                        else if (bt == "image")
                        {
                            var src = JsonHelper.Dict(b, "source");
                            if (src != null)
                            {
                                string stype = JsonHelper.Str(src, "type", "");
                                string url = stype == "url"
                                    ? JsonHelper.Str(src, "url", "")
                                    : ("data:" + JsonHelper.Str(src, "media_type", "image/png") + ";base64," + JsonHelper.Str(src, "data", ""));
                                if (!string.IsNullOrWhiteSpace(url))
                                {
                                    contentParts.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", url } } } });
                                    totalChars += 800;
                                }
                            }
                        }
                        else if (bt == "document")
                        {
                            string dtTxt = ExtractAnthropicDocumentText(b);
                            if (!string.IsNullOrEmpty(dtTxt))
                            {
                                textSb.AppendLine(dtTxt);
                                totalChars += dtTxt.Length;
                                contentParts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", dtTxt } });
                            }
                        }
                        else if (bt == "server_tool_use")
                        {
                            string sName = JsonHelper.Str(b, "name", "web_search");
                            string sInp = b.ContainsKey("input") ? JsonHelper.Serialize(b["input"]) : "{}";
                            string note = "[ServerToolCall " + sName + ": " + sInp + "]";
                            textSb.AppendLine(note);
                            contentParts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", note } });
                        }
                        else if (bt == "web_search_tool_result")
                        {
                            string wTxt = ExtractTextContent(b.ContainsKey("content") ? b["content"] : null);
                            if (string.IsNullOrWhiteSpace(wTxt)) wTxt = JsonHelper.Serialize(b.ContainsKey("content") ? b["content"] : new object[0]);
                            string note = "[WebSearchResult: " + wTxt + "]";
                            textSb.AppendLine(note);
                            contentParts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", note } });
                        }
                        else if (bt == "tool_use" && role == "assistant")
                        {
                            string argsSer = JsonHelper.Serialize(b.ContainsKey("input") ? b["input"] : new Dictionary<string, object>());
                            totalChars += argsSer.Length;
                            toolCalls.Add(new Dictionary<string, object>
                            {
                                { "id", JsonHelper.Str(b, "id", "call_" + Guid.NewGuid().ToString("N").Substring(0, 10)) },
                                { "type", "function" },
                                { "function", new Dictionary<string, object>
                                {
                                    { "name", JsonHelper.Str(b, "name", "") },
                                    { "arguments", argsSer }
                                }}
                            });
                        }
                        else if (bt == "tool_result")
                        {
                            var trSb = new StringBuilder();
                            object trContent = b.ContainsKey("content") ? b["content"] : null;
                            if (trContent is string)
                            {
                                trSb.Append((string)trContent);
                            }
                            else if (trContent is System.Collections.IEnumerable)
                            {
                                foreach (var innerObj in (System.Collections.IEnumerable)trContent)
                                {
                                    var ib = innerObj as Dictionary<string, object>;
                                    if (ib == null) continue;
                                    string ibt = JsonHelper.Str(ib, "type", "").ToLowerInvariant();
                                    if (ibt == "text") trSb.AppendLine(JsonHelper.Str(ib, "text", ""));
                                    else if (ibt == "document")
                                    {
                                        string dTxt = ExtractAnthropicDocumentText(ib);
                                        if (!string.IsNullOrEmpty(dTxt)) trSb.AppendLine(dTxt);
                                    }
                                    else if (ibt == "image")
                                    {
                                        var src = JsonHelper.Dict(ib, "source");
                                        if (src != null)
                                        {
                                            string stype = JsonHelper.Str(src, "type", "");
                                            string url = stype == "url"
                                                ? JsonHelper.Str(src, "url", "")
                                                : ("data:" + JsonHelper.Str(src, "media_type", "image/png") + ";base64," + JsonHelper.Str(src, "data", ""));
                                            if (!string.IsNullOrWhiteSpace(url))
                                            {
                                                deferredToolImgs.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", url } } } });
                                            }
                                        }
                                    }
                                }
                            }
                            else
                            {
                                trSb.Append(ExtractTextContent(trContent));
                            }
                            string resTxt = trSb.ToString().Trim();
                            if (string.IsNullOrEmpty(resTxt) && deferredToolImgs.Count > 0)
                                resTxt = "Image attached in follow-up user turn.";
                            totalChars += resTxt.Length;
                            toolResultMsgs.Add(new Dictionary<string, object>
                            {
                                { "role", "tool" },
                                { "tool_call_id", JsonHelper.Str(b, "tool_use_id", "") },
                                { "content", resTxt }
                            });
                        }
                    }

                    if (role == "assistant")
                    {
                        if (toolCalls.Count > 0 || textSb.Length > 0)
                        {
                            var am = new Dictionary<string, object> { { "role", "assistant" }, { "content", textSb.Length > 0 ? (object)textSb.ToString() : null } };
                            if (toolCalls.Count > 0) am["tool_calls"] = toolCalls.ToArray();
                            oaiMsgs.Add(am);
                        }
                    }
                    else
                    {
                        foreach (var tm in toolResultMsgs) oaiMsgs.Add(tm);
                        if (deferredToolImgs.Count > 0)
                        {
                            foreach (var imgPart in deferredToolImgs) contentParts.Add(imgPart);
                        }
                        if (contentParts.Count > 0)
                        {
                            bool hasImg = false;
                            foreach (var cp in contentParts) if (JsonHelper.Str(cp, "type", "") == "image_url") { hasImg = true; break; }
                            oaiMsgs.Add(new Dictionary<string, object>
                            {
                                { "role", role },
                                { "content", hasImg ? (object)contentParts.ToArray() : textSb.ToString() }
                            });
                        }
                    }
                }
            }

            var oai = new Dictionary<string, object>
            {
                { "model", string.IsNullOrEmpty(reqModel) ? "route/coding" : reqModel },
                { "messages", oaiMsgs.ToArray() },
                { "stream", JsonHelper.Bool(antReq, "stream", false) },
                { "_est_input_tokens", Math.Max(1, totalChars / 4) }
            };
            if (disableThinking) oai["_disable_thinking"] = true;
            int maxTok = JsonHelper.Int(antReq, "max_tokens", 0);
            if (maxTok > 0) oai["max_tokens"] = maxTok;
            if (antReq.ContainsKey("temperature") && antReq["temperature"] != null) oai["temperature"] = antReq["temperature"];
            if (antReq.ContainsKey("top_p") && antReq["top_p"] != null) oai["top_p"] = antReq["top_p"];
            if (antReq.ContainsKey("stop_sequences") && antReq["stop_sequences"] != null) oai["stop"] = antReq["stop_sequences"];

            var tcChoice = JsonHelper.Dict(antReq, "tool_choice");
            if (tcChoice != null)
            {
                string tcType = JsonHelper.Str(tcChoice, "type", "").Trim().ToLowerInvariant();
                if (tcType == "auto") oai["tool_choice"] = "auto";
                else if (tcType == "any") oai["tool_choice"] = "required";
                else if (tcType == "none") oai["tool_choice"] = "none";
                else if (tcType == "tool")
                {
                    string tcName = JsonHelper.Str(tcChoice, "name", "");
                    if (!string.IsNullOrEmpty(tcName))
                    {
                        oai["tool_choice"] = new Dictionary<string, object>
                        {
                            { "type", "function" },
                            { "function", new Dictionary<string, object> { { "name", tcName } } }
                        };
                    }
                }
                if (JsonHelper.Bool(tcChoice, "disable_parallel_tool_use", false))
                    oai["parallel_tool_calls"] = false;
            }

            var antTools = JsonHelper.Arr(antReq, "tools");
            if (antTools != null && antTools.Length > 0)
            {
                var oaiTools = new List<Dictionary<string, object>>();
                foreach (var tObj in antTools)
                {
                    var td = tObj as Dictionary<string, object>;
                    if (td == null) continue;
                    string tName = JsonHelper.Str(td, "name", "");
                    if (string.IsNullOrEmpty(tName)) continue;
                    totalChars += tName.Length + JsonHelper.Str(td, "description", "").Length;
                    var fn = new Dictionary<string, object>
                    {
                        { "name", tName },
                        { "description", JsonHelper.Str(td, "description", "") },
                        { "parameters", td.ContainsKey("input_schema") ? td["input_schema"] : new Dictionary<string, object> { { "type", "object" } } }
                    };
                    oaiTools.Add(new Dictionary<string, object> { { "type", "function" }, { "function", fn } });
                }
                if (oaiTools.Count > 0) oai["tools"] = oaiTools.ToArray();
            }
            oai["_est_input_tokens"] = Math.Max(1, totalChars / 4);
            return oai;
        }

        private static Dictionary<string, object> TranslateOpenAiRespToAnthropic(Dictionary<string, object> oaiDoc, string servedModel)
        {
            var blocks = new List<Dictionary<string, object>>();
            var choices = oaiDoc != null ? JsonHelper.Arr(oaiDoc, "choices") : null;
            var c0 = (choices != null && choices.Length > 0) ? choices[0] as Dictionary<string, object> : null;
            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
            string finish = c0 != null ? JsonHelper.Str(c0, "finish_reason", "stop") : "stop";

            if (msg != null)
            {
                string thinkTxt = JsonHelper.Str(msg, "reasoning_content", "");
                if (!string.IsNullOrEmpty(thinkTxt))
                    blocks.Add(new Dictionary<string, object> { { "type", "thinking" }, { "thinking", thinkTxt } });
                string txt = JsonHelper.Str(msg, "content", "");
                if (!string.IsNullOrEmpty(txt))
                    blocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", txt } });
                var tcs = JsonHelper.Arr(msg, "tool_calls");
                if (tcs != null)
                {
                    foreach (var tcObj in tcs)
                    {
                        var tc = tcObj as Dictionary<string, object>;
                        var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                        if (fn == null) continue;
                        var inputDict = JsonHelper.ParseDict(JsonHelper.Str(fn, "arguments", "{}")) ?? new Dictionary<string, object>();
                        blocks.Add(new Dictionary<string, object>
                        {
                            { "type", "tool_use" },
                            { "id", JsonHelper.Str(tc, "id", "toolu_" + Guid.NewGuid().ToString("N").Substring(0, 12)) },
                            { "name", JsonHelper.Str(fn, "name", "") },
                            { "input", inputDict }
                        });
                    }
                }
            }

            string stopReason = "end_turn";
            if (finish == "tool_calls") stopReason = "tool_use";
            else if (finish == "length") stopReason = "max_tokens";

            var usage = oaiDoc != null ? JsonHelper.Dict(oaiDoc, "usage") : null;
            return new Dictionary<string, object>
            {
                { "id", "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                { "type", "message" },
                { "role", "assistant" },
                { "model", string.IsNullOrEmpty(servedModel) ? "route/coding" : servedModel },
                { "content", blocks.ToArray() },
                { "stop_reason", stopReason },
                { "stop_sequence", null },
                { "usage", new Dictionary<string, object>
                    {
                        { "input_tokens", usage != null ? JsonHelper.Int(usage, "prompt_tokens", 0) : 0 },
                        { "output_tokens", usage != null ? JsonHelper.Int(usage, "completion_tokens", 0) : 0 }
                    }
                }
            };
        }

        private static void EmitAnthropicSseEvent(Action<string> writeRaw, string evtName, Dictionary<string, object> payload)
        {
            writeRaw("event: " + evtName + "\ndata: " + JsonHelper.Serialize(payload) + "\n\n");
        }

        private static void HandleAnthropicCountTokens(HttpListenerResponse resp, byte[] reqBytes)
        {
            var d = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (d == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON body.")); return; }
            int chars = ExtractTextContent(d.ContainsKey("system") ? d["system"] : null).Length;
            var msgs = JsonHelper.Arr(d, "messages");
            if (msgs != null) foreach (var m in msgs) chars += JsonHelper.Serialize(m).Length;
            var tools = JsonHelper.Arr(d, "tools");
            if (tools != null) foreach (var t in tools) chars += JsonHelper.Serialize(t).Length;
            WriteJson(resp, 200, new Dictionary<string, object> { { "input_tokens", Math.Max(1, chars / 4) } });
        }

        private static string ResolveEffectiveFreeLlmApiKey(string explicitKey)
        {
            if (!string.IsNullOrWhiteSpace(explicitKey)) return explicitKey.Trim();
            string envKey = Environment.GetEnvironmentVariable("FREELLMAPI_API_KEY");
            if (!string.IsNullOrWhiteSpace(envKey)) return envKey.Trim();
            try
            {
                string cfgDir = Path.GetDirectoryName(_configPath) ?? "";
                string clientCfg = Path.Combine(cfgDir, "freellmapi_client.json");
                if (File.Exists(clientCfg))
                {
                    var d = JsonHelper.ParseDict(File.ReadAllText(clientCfg, Encoding.UTF8));
                    string k = JsonHelper.Str(d, "api_key", "");
                    if (!string.IsNullOrWhiteSpace(k)) return k.Trim();
                }
            }
            catch { }
            return "";
        }

        private static Dictionary<string, object> TestFreeLlmApiLive(string baseUrl, string apiKey)
        {
            var sw = Stopwatch.StartNew();
            apiKey = ResolveEffectiveFreeLlmApiKey(apiKey);
            string cleanBase = (baseUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(cleanBase))
            {
                return new Dictionary<string, object>
                {
                    { "ok", false },
                    { "status", 400 },
                    { "latency_ms", 0 },
                    { "models_count", 0 },
                    { "error", "FreeLLMAPI URL is empty." }
                };
            }

            string[] probePaths = new[] { "/v1/models", "/api/status", "/health" };
            int lastStatus = 0;
            string lastErr = "";
            for (int i = 0; i < probePaths.Length; i++)
            {
                string probeUrl = cleanBase + probePaths[i];
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(probeUrl);
                    req.Method = "GET";
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 8000;
                    req.Proxy = null;
                    if (!string.IsNullOrWhiteSpace(apiKey))
                    {
                        req.Headers["Authorization"] = "Bearer " + apiKey;
                        req.Headers["x-api-key"] = apiKey;
                    }
                    using (var r = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    {
                        lastStatus = (int)r.StatusCode;
                        string raw = sr.ReadToEnd();
                        if (lastStatus >= 200 && lastStatus < 300)
                        {
                            sw.Stop();
                            int modelsCount = 0;
                            var parsed = JsonHelper.ParseDict(raw);
                            var dataArr = parsed != null ? JsonHelper.Arr(parsed, "data") : null;
                            if (dataArr != null) modelsCount = dataArr.Length;
                            return new Dictionary<string, object>
                            {
                                { "ok", true },
                                { "status", lastStatus },
                                { "latency_ms", sw.ElapsedMilliseconds },
                                { "models_count", modelsCount },
                                { "endpoint", probePaths[i] },
                                { "error", "" }
                            };
                        }
                        lastErr = raw;
                    }
                }
                catch (WebException wex)
                {
                    ReadWebException(wex, out lastStatus, out lastErr);
                }
                catch (Exception ex)
                {
                    lastStatus = 502;
                    lastErr = ex.Message;
                }
            }

            sw.Stop();
            return new Dictionary<string, object>
            {
                { "ok", false },
                { "status", lastStatus },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "models_count", 0 },
                { "error", string.IsNullOrEmpty(lastErr) ? "Unable to reach FreeLLMAPI server at " + cleanBase : lastErr }
            };
        }

        private static TierConfig BuildFreeLlmApiBridgeTier(RouterConfig cfg, string preferredModel)
        {
            string b = (cfg.FreeLlmApiUrl ?? "http://127.0.0.1:3001").Trim().TrimEnd('/');
            if (!b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) b = b + "/v1";
            return new TierConfig
            {
                Id = "freellmapi-bridge",
                Name = "FreeLLMAPI Bridge",
                Provider = "freellmapi",
                Dialect = "freellmapi-bridge",
                BaseUrl = b,
                ApiKey = ResolveEffectiveFreeLlmApiKey(cfg.FreeLlmApiKey),
                Model = string.IsNullOrWhiteSpace(preferredModel) ? "auto" : preferredModel,
                Enabled = true,
                ContextLimit = 128000,
                OutputLimit = 16384
            };
        }

        private static List<TierConfig> ApplyFreeLlmApiBridgeIfEnabled(RouterConfig cfg, List<TierConfig> builtinCandidates, string preferredModel)
        {
            if (cfg == null || !string.Equals(cfg.RouterEngine, "freellmapi", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(cfg.FreeLlmApiUrl))
                return builtinCandidates;

            var merged = new List<TierConfig>();
            merged.Add(BuildFreeLlmApiBridgeTier(cfg, preferredModel));
            if (cfg.FreeLlmApiFallbackToBuiltin && builtinCandidates != null)
            {
                foreach (var t in builtinCandidates) merged.Add(t);
            }
            return merged;
        }

        private static string GetThinkingBindingKey(TierConfig tier)
        {
            if (tier == null) return "";
            return (tier.Provider ?? "").Trim().ToLowerInvariant() + "|" + (tier.Model ?? "").Trim().ToLowerInvariant() + "|" + (tier.KeyId ?? "").Trim().ToLowerInvariant();
        }

        private static void StoreClaudeThinkingBlocks(TierConfig tier, List<string> toolIds, List<Dictionary<string, object>> thinkingBlocks)
        {
            if (tier == null || toolIds == null || toolIds.Count == 0 || thinkingBlocks == null || thinkingBlocks.Count == 0) return;
            string bKey = GetThinkingBindingKey(tier);
            lock (_stateLock)
            {
                if (_claudeThinking.Count > 256)
                {
                    var oldKeys = new List<string>();
                    DateTime cutoff = DateTime.UtcNow.AddMinutes(-45);
                    foreach (var kv in _claudeThinking)
                    {
                        if (kv.Value == null || kv.Value.CreatedUtc < cutoff) oldKeys.Add(kv.Key);
                    }
                    foreach (string k in oldKeys) _claudeThinking.Remove(k);
                    if (_claudeThinking.Count > 256) _claudeThinking.Clear();
                }

                for (int i = 0; i < toolIds.Count; i++)
                {
                    string tid = toolIds[i];
                    if (string.IsNullOrEmpty(tid)) continue;
                    _claudeThinking[bKey + "::" + tid] = new ClaudeThinkingEntry
                    {
                        BindingKey = bKey,
                        Blocks = new List<Dictionary<string, object>>(thinkingBlocks),
                        CreatedUtc = DateTime.UtcNow
                    };
                }
            }
        }

        private static List<Dictionary<string, object>> RestoreClaudeThinkingBlocks(TierConfig tier, string toolUseId)
        {
            if (tier == null || string.IsNullOrEmpty(toolUseId)) return null;
            string fullKey = GetThinkingBindingKey(tier) + "::" + toolUseId;
            lock (_stateLock)
            {
                ClaudeThinkingEntry entry;
                if (_claudeThinking.TryGetValue(fullKey, out entry) && entry != null &&
                    string.Equals(entry.BindingKey, GetThinkingBindingKey(tier), StringComparison.OrdinalIgnoreCase) &&
                    entry.Blocks != null && entry.Blocks.Count > 0)
                {
                    return entry.Blocks;
                }
            }
            return null;
        }

        private static RouterConfig GetEffectiveRouterConfig(RouterConfig baseCfg, System.Collections.Specialized.NameValueCollection headers)
        {
            if (baseCfg == null || headers == null) return baseCfg;
            string hdr = (headers["X-Router-Engine"] ?? headers["x-router-engine"] ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(hdr)) return baseCfg;
            if (hdr == "builtin" || hdr == "freellmapi")
            {
                var copy = RouterConfig.FromDict(baseCfg.ToDict());
                copy.RouterEngine = hdr;
                return copy;
            }
            if (hdr == "auto")
            {
                var copy = RouterConfig.FromDict(baseCfg.ToDict());
                // Auto prefers native builtin if healthy built-in tiers exist, else freellmapi bridge if configured
                bool hasBuiltin = false;
                foreach (var t in copy.Tiers)
                {
                    if (t.Enabled && IsKeyEnabled(copy, t.KeyId) && !IsTierRetired(t.Id)) { hasBuiltin = true; break; }
                }
                copy.RouterEngine = (!hasBuiltin && !string.IsNullOrWhiteSpace(copy.FreeLlmApiUrl)) ? "freellmapi" : "builtin";
                return copy;
            }
            return baseCfg;
        }

        private static void SetThreadFreshSocket(bool fresh)
        {
            int tid = Thread.CurrentThread.ManagedThreadId;
            lock (_stateLock)
            {
                if (fresh) _threadForceFreshSocket[tid] = true;
                else _threadForceFreshSocket.Remove(tid);
            }
        }

        private static void AbortThreadUpstreamRequest()
        {
            int tid = Thread.CurrentThread.ManagedThreadId;
            HttpWebRequest r = null;
            lock (_stateLock)
            {
                _threadActiveReq.TryGetValue(tid, out r);
                _threadActiveReq.Remove(tid);
            }
            if (r != null)
            {
                try { r.Abort(); } catch { }
            }
        }

        private static string ComputeResponseCacheKey(Dictionary<string, object> reqJson, string scopeSlug, System.Collections.Specialized.NameValueCollection headers)
        {
            if (reqJson == null) return "";
            if (JsonHelper.Bool(reqJson, "stream", false)) return "";
            var tools = JsonHelper.Arr(reqJson, "tools");
            if (tools != null && tools.Length > 0) return "";
            if (!reqJson.ContainsKey("temperature") || reqJson["temperature"] == null) return "";
            double temp = 1.0;
            try { temp = Convert.ToDouble(reqJson["temperature"]); } catch { return ""; }
            if (temp > 0.0) return "";

            string cc = headers != null ? (headers["Cache-Control"] ?? headers["cache-control"] ?? "").ToLowerInvariant() : "";
            if (cc.Contains("no-cache") || cc.Contains("no-store")) return "";

            string engHdr = headers != null ? (headers["X-Router-Engine"] ?? headers["x-router-engine"] ?? "").ToLowerInvariant() : "";
            var keyObj = new Dictionary<string, object>
            {
                { "scope", scopeSlug ?? "" },
                { "engine", engHdr },
                { "model", JsonHelper.Str(reqJson, "model", "") },
                { "pref", JsonHelper.Str(reqJson, "preferred_model", "") },
                { "max_tok", JsonHelper.Int(reqJson, "max_tokens", 0) },
                { "top_p", reqJson.ContainsKey("top_p") ? reqJson["top_p"] : null },
                { "seed", reqJson.ContainsKey("seed") ? reqJson["seed"] : null },
                { "stop", reqJson.ContainsKey("stop") ? reqJson["stop"] : null },
                { "resp_fmt", reqJson.ContainsKey("response_format") ? reqJson["response_format"] : null },
                { "msgs", reqJson.ContainsKey("messages") ? reqJson["messages"] : null }
            };
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(JsonHelper.Serialize(keyObj)));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static bool TryGetCachedCompletion(string cacheKey, out CachedResponseEntry hit)
        {
            hit = null;
            if (string.IsNullOrEmpty(cacheKey)) return false;
            DateTime now = DateTime.UtcNow;
            lock (_stateLock)
            {
                CachedResponseEntry e;
                if (_responseCache.TryGetValue(cacheKey, out e) && e != null)
                {
                    if ((now - e.CreatedUtc).TotalMinutes <= 5.0)
                    {
                        hit = e;
                        return true;
                    }
                    _responseCache.Remove(cacheKey);
                }
            }
            return false;
        }

        private static void StoreCachedCompletion(string cacheKey, string outJson, TierConfig tier)
        {
            if (string.IsNullOrEmpty(cacheKey) || string.IsNullOrEmpty(outJson)) return;
            var doc = JsonHelper.ParseDict(outJson);
            var chs = doc != null ? JsonHelper.Arr(doc, "choices") : null;
            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
            if (c0 != null && string.Equals(JsonHelper.Str(c0, "finish_reason", ""), "length", StringComparison.OrdinalIgnoreCase))
                return;
            lock (_stateLock)
            {
                if (_responseCache.Count > 256)
                {
                    DateTime cutoff = DateTime.UtcNow.AddMinutes(-5);
                    var rm = new List<string>();
                    foreach (var kv in _responseCache) if (kv.Value.CreatedUtc < cutoff) rm.Add(kv.Key);
                    foreach (string k in rm) _responseCache.Remove(k);
                    if (_responseCache.Count > 256) _responseCache.Clear();
                }
                _responseCache[cacheKey] = new CachedResponseEntry
                {
                    Json = outJson,
                    TierId = tier != null ? tier.Id : "",
                    Model = tier != null ? tier.Model : "",
                    Engine = (tier != null && string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase)) ? "freellmapi" : "builtin",
                    CreatedUtc = DateTime.UtcNow
                };
            }
        }

        private static void HandleAnthropicMessages(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            Interlocked.Increment(ref _totalRequests);
            var cfg = GetEffectiveRouterConfig(GetConfigSnapshot(), headers);
            var antReq = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (antReq == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON request body.")); return; }

            string complexity, prefModel, targetSlug;
            var oaiReq = TranslateAnthropicToOpenAi(antReq, out complexity, out prefModel, out targetSlug);
            string hComp = GetStrHeaderOrBody(headers, antReq, "X-Task-Complexity", "complexity");
            if (!string.IsNullOrWhiteSpace(hComp)) complexity = hComp;
            string hPref = GetStrHeaderOrBody(headers, antReq, "X-Preferred-Model", "preferred_model");
            if (!string.IsNullOrWhiteSpace(hPref)) prefModel = hPref;

            string cMeta = ApplyPromptCompression(oaiReq, headers);
            if (!string.IsNullOrEmpty(cMeta)) resp.Headers["X-Router-Compress"] = cMeta;

            RoutingListConfig rList; string dKind; int eStat; string eMsg;
            var candidates = ResolveRouteCandidates(cfg, targetSlug, oaiReq, complexity, prefModel, out rList, out dKind, out eStat, out eMsg);
            if (eStat != 0) { WriteJson(resp, eStat, OpenAiError(eMsg)); return; }

            string sessionKey = string.IsNullOrWhiteSpace(prefModel) ? ResolveStickySessionKey(headers, oaiReq, rList.Slug) : "";
            PromoteStickyTier(sessionKey, candidates);
            candidates = ApplyFreeLlmApiBridgeIfEnabled(cfg, candidates, prefModel);
            bool isStream = JsonHelper.Bool(antReq, "stream", false);
            int reqMaxTokens = JsonHelper.Int(antReq, "max_tokens", 0);
            bool isProbeBudget = (reqMaxTokens > 0 && reqMaxTokens <= 4);
            int estInputTokens = JsonHelper.Int(oaiReq, "_est_input_tokens", 1);

            var errors = new List<string>();
            var skippedSignatures = new HashSet<string>(StringComparer.Ordinal);
            var outLock = new object();
            bool committed = false;
            bool clientDisconnected = false;
            var wfSw = Stopwatch.StartNew();

            for (int i = 0; i < candidates.Count; i++)
            {
                if (errors.Count > 0 && (wfSw.ElapsedMilliseconds > 90000 || errors.Count >= 12)) break;
                var tier = candidates[i];
                if (skippedSignatures.Contains(GetEndpointSignature(tier)) || IsProviderBreakerBlocking(tier)) continue;
                if (errors.Count > 0) Interlocked.Increment(ref _totalFailovers);
                SetThreadFreshSocket(errors.Count > 0);

                int status = 0; string err = "";
                long rid = BeginActiveRoute(tier, "anthropic-api");
                var sw = Stopwatch.StartNew();

                if (!isStream)
                {
                    string outJson = null;
                    bool ok = false;
                    try
                    {
                        ok = ExecuteNonStreamingTier(tier, oaiReq, cfg.RequestTimeoutSec, tier.Model, out status, out outJson, out err);
                        if (ok && IsEmptyChatCompletion(outJson))
                        {
                            if (isProbeBudget && !string.IsNullOrEmpty(outJson))
                            {
                                var antProbe = TranslateOpenAiRespToAnthropic(JsonHelper.ParseDict(outJson), tier.Model);
                                antProbe["stop_reason"] = "max_tokens";
                                resp.Headers["X-Router-Tier"] = tier.Id;
                                resp.Headers["X-Router-Model"] = tier.Model;
                                WriteJson(resp, 200, antProbe);
                                return;
                            }
                            ok = false; status = 502; err = "Empty completion";
                        }
                    }
                    finally { sw.Stop(); EndActiveRoute(rid); SetThreadFreshSocket(false); }

                    if (ok && !string.IsNullOrEmpty(outJson))
                    {
                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        RecordStickySuccess(sessionKey, tier.Id);
                        var antOut = TranslateOpenAiRespToAnthropic(JsonHelper.ParseDict(outJson), tier.Model);
                        var uDict = JsonHelper.Dict(antOut, "usage");
                        if (uDict != null && JsonHelper.Int(uDict, "input_tokens", 0) <= 0)
                            uDict["input_tokens"] = estInputTokens;
                        resp.Headers["X-Router-Tier"] = tier.Id;
                        resp.Headers["X-Router-Model"] = tier.Model;
                        resp.Headers["X-Router-Engine"] = string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase) ? "freellmapi" : "builtin";
                        WriteJson(resp, 200, antOut);
                        return;
                    }
                }
                else
                {
                    int blockIdx = -1;
                    string openBlockType = "";
                    int openToolOaiIdx = -1;
                    string finalStop = "end_turn";
                    int usagePromptTokens = estInputTokens;
                    int usageOutputTokens = 0;
                    int emittedOutChars = 0;
                    DateTime lastPingUtc = DateTime.UtcNow;
                    var toolIdsByOaiIdx = new Dictionary<int, string>();
                    var toolNamesByOaiIdx = new Dictionary<int, string>();
                    var toolArgsByOaiIdx = new Dictionary<int, StringBuilder>();
                    var toolFlushedByOaiIdx = new HashSet<int>();

                    Action<string> writeRaw = delegate(string s)
                    {
                        lock (outLock)
                        {
                            if (!committed)
                            {
                                resp.StatusCode = 200;
                                resp.ContentType = "text/event-stream; charset=utf-8";
                                resp.SendChunked = true;
                                resp.Headers["Cache-Control"] = "no-cache";
                                resp.Headers["X-Router-Tier"] = tier.Id;
                                resp.Headers["X-Router-Model"] = tier.Model;
                                resp.Headers["X-Router-Engine"] = string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase) ? "freellmapi" : "builtin";
                                committed = true;
                                byte[] msBytes = Encoding.UTF8.GetBytes("event: message_start\ndata: " + JsonHelper.Serialize(new Dictionary<string, object>
                                {
                                    { "type", "message_start" },
                                    { "message", new Dictionary<string, object> {
                                        { "id", "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                                        { "type", "message" },
                                        { "role", "assistant" },
                                        { "model", tier.Model },
                                        { "content", new object[0] },
                                        { "stop_reason", null },
                                        { "usage", new Dictionary<string, object> { { "input_tokens", usagePromptTokens }, { "output_tokens", 0 } } }
                                    }}
                                }) + "\n\n");
                                try { resp.OutputStream.Write(msBytes, 0, msBytes.Length); }
                                catch { clientDisconnected = true; AbortThreadUpstreamRequest(); return; }
                            }
                            byte[] b = Encoding.UTF8.GetBytes(s);
                            try { resp.OutputStream.Write(b, 0, b.Length); resp.OutputStream.Flush(); lastPingUtc = DateTime.UtcNow; }
                            catch { clientDisconnected = true; AbortThreadUpstreamRequest(); }
                        }
                    };

                    Action<int> flushToolArgs = delegate(int tIdx)
                    {
                        if (toolFlushedByOaiIdx.Contains(tIdx)) return;
                        toolFlushedByOaiIdx.Add(tIdx);
                        string tName = toolNamesByOaiIdx.ContainsKey(tIdx) ? toolNamesByOaiIdx[tIdx] : "";
                        string rawArgs = toolArgsByOaiIdx.ContainsKey(tIdx) ? toolArgsByOaiIdx[tIdx].ToString() : "{}";
                        var propTypes = BuildAnthropicToolPropTypes(oaiReq, tName);
                        string repaired = RepairToolArgumentsJson(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs, propTypes);
                        emittedOutChars += repaired.Length;
                        EmitAnthropicSseEvent(writeRaw, "content_block_delta", new Dictionary<string, object>
                        {
                            { "type", "content_block_delta" },
                            { "index", blockIdx },
                            { "delta", new Dictionary<string, object> { { "type", "input_json_delta" }, { "partial_json", repaired } } }
                        });
                    };

                    Action closeActiveBlock = delegate()
                    {
                        if (blockIdx < 0) return;
                        if (openBlockType == "tool_use" && openToolOaiIdx >= 0) flushToolArgs(openToolOaiIdx);
                        EmitAnthropicSseEvent(writeRaw, "content_block_stop", new Dictionary<string, object> { { "type", "content_block_stop" }, { "index", blockIdx } });
                        openBlockType = "";
                        openToolOaiIdx = -1;
                    };

                    bool ok = false;
                    try
                    {
                        ok = ExecuteStreamingTier(tier, oaiReq, cfg.RequestTimeoutSec, tier.Model, delegate(string sseLine)
                        {
                            if (clientDisconnected) return;
                            if (!sseLine.StartsWith("data:", StringComparison.Ordinal)) return;
                            string data = sseLine.Substring(5).Trim();
                            if (string.IsNullOrEmpty(data) || data == "[DONE]") return;
                            var ch = JsonHelper.ParseDict(data);
                            if (ch == null) return;
                            var chUsage = JsonHelper.Dict(ch, "usage");
                            if (chUsage != null)
                            {
                                int pt = JsonHelper.Int(chUsage, "prompt_tokens", 0);
                                int ct = JsonHelper.Int(chUsage, "completion_tokens", 0);
                                if (pt > 0) usagePromptTokens = pt;
                                if (ct > 0) usageOutputTokens = ct;
                            }
                            var chs = JsonHelper.Arr(ch, "choices");
                            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
                            var delta = c0 != null ? JsonHelper.Dict(c0, "delta") : null;
                            string fr = c0 != null ? JsonHelper.Str(c0, "finish_reason", "") : "";
                            if (fr == "tool_calls") finalStop = "tool_use";
                            else if (fr == "length") finalStop = "max_tokens";

                            if (committed && (DateTime.UtcNow - lastPingUtc).TotalSeconds >= 15.0)
                            {
                                EmitAnthropicSseEvent(writeRaw, "ping", new Dictionary<string, object> { { "type", "ping" } });
                            }

                            if (delta == null) return;
                            string thinkTxt = JsonHelper.Str(delta, "reasoning_content", "");
                            if (!string.IsNullOrEmpty(thinkTxt))
                            {
                                emittedOutChars += thinkTxt.Length;
                                if (openBlockType != "thinking")
                                {
                                    closeActiveBlock();
                                    blockIdx++;
                                    openBlockType = "thinking";
                                    EmitAnthropicSseEvent(writeRaw, "content_block_start", new Dictionary<string, object> { { "type", "content_block_start" }, { "index", blockIdx }, { "content_block", new Dictionary<string, object> { { "type", "thinking" }, { "thinking", "" } } } });
                                }
                                EmitAnthropicSseEvent(writeRaw, "content_block_delta", new Dictionary<string, object> { { "type", "content_block_delta" }, { "index", blockIdx }, { "delta", new Dictionary<string, object> { { "type", "thinking_delta" }, { "thinking", thinkTxt } } } });
                            }
                            string txt = JsonHelper.Str(delta, "content", "");
                            if (!string.IsNullOrEmpty(txt))
                            {
                                emittedOutChars += txt.Length;
                                if (openBlockType != "text")
                                {
                                    closeActiveBlock();
                                    blockIdx++;
                                    openBlockType = "text";
                                    EmitAnthropicSseEvent(writeRaw, "content_block_start", new Dictionary<string, object> { { "type", "content_block_start" }, { "index", blockIdx }, { "content_block", new Dictionary<string, object> { { "type", "text" }, { "text", "" } } } });
                                }
                                EmitAnthropicSseEvent(writeRaw, "content_block_delta", new Dictionary<string, object> { { "type", "content_block_delta" }, { "index", blockIdx }, { "delta", new Dictionary<string, object> { { "type", "text_delta" }, { "text", txt } } } });
                            }
                            var tcs = JsonHelper.Arr(delta, "tool_calls");
                            if (tcs != null)
                            {
                                foreach (var tcObj in tcs)
                                {
                                    var tc = tcObj as Dictionary<string, object>;
                                    if (tc == null) continue;
                                    int ti = JsonHelper.Int(tc, "index", 0);
                                    var fn = JsonHelper.Dict(tc, "function");
                                    string fnName = fn != null ? JsonHelper.Str(fn, "name", "") : "";
                                    string fnArgs = fn != null ? JsonHelper.Str(fn, "arguments", "") : "";
                                    if (!toolIdsByOaiIdx.ContainsKey(ti))
                                    {
                                        closeActiveBlock();
                                        blockIdx++;
                                        openBlockType = "tool_use";
                                        openToolOaiIdx = ti;
                                        string tid = JsonHelper.Str(tc, "id", "toolu_" + Guid.NewGuid().ToString("N").Substring(0, 10));
                                        toolIdsByOaiIdx[ti] = tid;
                                        toolNamesByOaiIdx[ti] = fnName;
                                        toolArgsByOaiIdx[ti] = new StringBuilder();
                                        EmitAnthropicSseEvent(writeRaw, "content_block_start", new Dictionary<string, object> { { "type", "content_block_start" }, { "index", blockIdx }, { "content_block", new Dictionary<string, object> { { "type", "tool_use" }, { "id", tid }, { "name", fnName }, { "input", new Dictionary<string, object>() } } } });
                                    }
                                    if (!string.IsNullOrEmpty(fnArgs))
                                    {
                                        if (!toolArgsByOaiIdx.ContainsKey(ti)) toolArgsByOaiIdx[ti] = new StringBuilder();
                                        toolArgsByOaiIdx[ti].Append(fnArgs);
                                    }
                                }
                            }
                        }, delegate { return committed; }, out status, out err);
                    }
                    finally { sw.Stop(); EndActiveRoute(rid); SetThreadFreshSocket(false); }

                    if (clientDisconnected) { try { resp.Close(); } catch { } return; }
                    if (ok && committed)
                    {
                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        RecordStickySuccess(sessionKey, tier.Id);
                        closeActiveBlock();
                        if (usageOutputTokens <= 0) usageOutputTokens = Math.Max(1, emittedOutChars / 4);
                        EmitAnthropicSseEvent(writeRaw, "message_delta", new Dictionary<string, object> { { "type", "message_delta" }, { "delta", new Dictionary<string, object> { { "stop_reason", finalStop }, { "stop_sequence", null } } }, { "usage", new Dictionary<string, object> { { "input_tokens", usagePromptTokens }, { "output_tokens", usageOutputTokens } } } });
                        EmitAnthropicSseEvent(writeRaw, "message_stop", new Dictionary<string, object> { { "type", "message_stop" } });
                        try { resp.Close(); } catch { }
                        return;
                    }
                    if (!ok && isProbeBudget && !committed && status == 502 && err.IndexOf("empty", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        MarkTierSuccess(tier);
                        writeRaw("event: ping\ndata: {\"type\":\"ping\"}\n\n");
                        EmitAnthropicSseEvent(writeRaw, "message_delta", new Dictionary<string, object> { { "type", "message_delta" }, { "delta", new Dictionary<string, object> { { "stop_reason", "max_tokens" }, { "stop_sequence", null } } }, { "usage", new Dictionary<string, object> { { "input_tokens", usagePromptTokens }, { "output_tokens", 1 } } } });
                        EmitAnthropicSseEvent(writeRaw, "message_stop", new Dictionary<string, object> { { "type", "message_stop" } });
                        try { resp.Close(); } catch { }
                        return;
                    }
                    if (committed) { try { resp.Close(); } catch { } return; }
                }

                RecordFailureAndUpdateSkips(tier, status, err, cfg, skippedSignatures);
                RecordEvent("tier_error", tier.Id, tier.Name, err, status);
                errors.Add(tier.Name + " (HTTP " + status + "): " + err);
                if (errors.Count == 4) PromoteReliableRemainder(candidates, i + 1);
            }

            WriteJson(resp, 502, new Dictionary<string, object> { { "type", "error" }, { "error", new Dictionary<string, object> { { "type", "api_error" }, { "message", "All tiers failed: " + string.Join(" | ", errors.ToArray()) } } } });
        }

        private static void HandleChatCompletions(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers = null)
        {
            Interlocked.Increment(ref _totalRequests);
            var cfg = GetEffectiveRouterConfig(GetConfigSnapshot(), headers);
            string reqText = Encoding.UTF8.GetString(reqBytes);
            var reqJson = JsonHelper.ParseDict(reqText);
            if (reqJson == null)
            {
                WriteJson(resp, 400, OpenAiError("Invalid JSON request body."));
                return;
            }

            var compressionMeta = ApplyPromptCompression(reqJson, headers);
            if (!string.IsNullOrEmpty(compressionMeta)) resp.Headers["X-Router-Compress"] = compressionMeta;

            string reqModel = JsonHelper.Str(reqJson, "model", "auto/waterfall");
            bool isStream = JsonHelper.Bool(reqJson, "stream", false);
            string routeSlug = GetStrHeaderOrBody(headers, reqJson, "X-Route-Slug", "route_slug");
            if (string.IsNullOrWhiteSpace(routeSlug) && reqModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase))
                routeSlug = reqModel.Substring(6).Trim();

            if (string.Equals(routeSlug, "fusion", StringComparison.OrdinalIgnoreCase))
            {
                HandleFusionHttp(resp, reqJson, headers, reqModel, isStream);
                return;
            }

            string complexity = GetStrHeaderOrBody(headers, reqJson, "X-Task-Complexity", "complexity");
            string prefModel = GetStrHeaderOrBody(headers, reqJson, "X-Preferred-Model", "preferred_model");

            string cacheKey = ComputeResponseCacheKey(reqJson, string.IsNullOrEmpty(routeSlug) ? "chat" : routeSlug, headers);
            CachedResponseEntry cacheHit;
            if (TryGetCachedCompletion(cacheKey, out cacheHit))
            {
                resp.Headers["X-Router-Cache"] = "HIT";
                resp.Headers["X-Router-Tier"] = cacheHit.TierId;
                resp.Headers["X-Router-Model"] = cacheHit.Model;
                resp.Headers["X-Router-Engine"] = cacheHit.Engine;
                resp.StatusCode = 200;
                resp.ContentType = "application/json; charset=utf-8";
                byte[] hb = Encoding.UTF8.GetBytes(cacheHit.Json);
                resp.ContentLength64 = hb.Length;
                resp.OutputStream.Write(hb, 0, hb.Length);
                resp.Close();
                return;
            }

            List<TierConfig> candidates;
            string activeListSlug = "";
            if (!string.IsNullOrWhiteSpace(routeSlug))
            {
                RoutingListConfig rList; string dKind; int eStat; string eMsg;
                candidates = ResolveRouteCandidates(cfg, routeSlug, reqJson, complexity, prefModel, out rList, out dKind, out eStat, out eMsg);
                if (eStat != 0)
                {
                    WriteJson(resp, eStat, OpenAiError(eMsg));
                    return;
                }
                activeListSlug = rList != null ? rList.Slug : routeSlug;
            }
            else if (!string.IsNullOrWhiteSpace(complexity) || !string.IsNullOrWhiteSpace(prefModel))
            {
                RoutingListConfig rList; string dKind; int eStat; string eMsg;
                candidates = ResolveRouteCandidates(cfg, "chat", reqJson, complexity, prefModel, out rList, out dKind, out eStat, out eMsg);
                if (eStat != 0)
                {
                    WriteJson(resp, eStat, OpenAiError(eMsg));
                    return;
                }
                activeListSlug = rList != null ? rList.Slug : "chat";
            }
            else
            {
                candidates = BuildCandidateQueue(cfg, reqModel, "general");
            }

            candidates = ApplyFreeLlmApiBridgeIfEnabled(cfg, candidates, prefModel);
            if (candidates.Count == 0)
            {
                WriteJson(resp, 503, OpenAiError("No enabled cloud tiers configured. Open Cloud Config GUI (http://127.0.0.1:" + _port + "/) to add an API key & model."));
                return;
            }

            string sessionKey = string.IsNullOrWhiteSpace(prefModel) ? ResolveStickySessionKey(headers, reqJson, activeListSlug) : "";
            PromoteStickyTier(sessionKey, candidates);

            if (isStream)
            {
                HandleStreamingWaterfall(resp, reqJson, candidates, cfg, reqModel, sessionKey);
                return;
            }

            var errors = new List<string>();
            var skippedSignatures = new HashSet<string>(StringComparer.Ordinal);
            var wfSw = Stopwatch.StartNew();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (errors.Count > 0 && (wfSw.ElapsedMilliseconds > 90000 || errors.Count >= 12)) break;
                var tier = candidates[i];
                if (skippedSignatures.Contains(GetEndpointSignature(tier)) || IsProviderBreakerBlocking(tier)) continue;
                if (errors.Count > 0)
                {
                    Interlocked.Increment(ref _totalFailovers);
                    RecordEvent("failover", tier.Id, tier.Name, "Falling back to tier #" + (i + 1) + " (" + tier.Name + ")");
                }
                SetThreadFreshSocket(errors.Count > 0);

                int status = 0;
                string err = "";
                string respJsonStr = null;
                long routeId = BeginActiveRoute(tier, string.IsNullOrEmpty(activeListSlug) ? "chat" : activeListSlug);
                var sw = Stopwatch.StartNew();
                try
                {
                    bool ok = ExecuteNonStreamingTier(tier, reqJson, cfg.RequestTimeoutSec, reqModel, out status, out respJsonStr, out err);
                    if (ok && IsEmptyChatCompletion(respJsonStr))
                    {
                        ok = false;
                        status = 502;
                        err = "Upstream returned empty completion (no content, reasoning, or tool_calls)";
                    }
                    sw.Stop();
                    if (ok && !string.IsNullOrEmpty(respJsonStr))
                    {
                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        RecordStickySuccess(sessionKey, tier.Id);
                        StoreCachedCompletion(cacheKey, respJsonStr, tier);
                        resp.Headers["X-Router-Tier"] = tier.Id;
                        resp.Headers["X-Router-Model"] = tier.Model;
                        resp.Headers["X-Router-Algo"] = cfg.RoutingAlgo;
                        resp.Headers["X-Router-Engine"] = string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase) ? "freellmapi" : "builtin";
                        if (!string.IsNullOrEmpty(activeListSlug)) resp.Headers["X-Router-List"] = activeListSlug;
                        resp.StatusCode = 200;
                        resp.ContentType = "application/json; charset=utf-8";
                        byte[] outBytes = Encoding.UTF8.GetBytes(respJsonStr);
                        resp.ContentLength64 = outBytes.Length;
                        resp.OutputStream.Write(outBytes, 0, outBytes.Length);
                        resp.Close();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    err = ex.Message;
                    if (status == 0) status = 502;
                }
                finally
                {
                    EndActiveRoute(routeId);
                    SetThreadFreshSocket(false);
                }

                RecordFailureAndUpdateSkips(tier, status, err, cfg, skippedSignatures);
                Log("Tier failed [" + tier.Name + "] HTTP " + status + ": " + err);
                RecordEvent("tier_error", tier.Id, tier.Name, err, status);
                errors.Add(tier.Name + " (HTTP " + status + "): " + err);
                if (errors.Count == 4) PromoteReliableRemainder(candidates, i + 1);
            }

            WriteJson(resp, 502, OpenAiError("All configured cloud tiers failed:\n- " + string.Join("\n- ", errors.ToArray())));
        }

        private static string TrimContinuationOverlap(string tailText, string nextText)
        {
            if (string.IsNullOrEmpty(tailText) || string.IsNullOrEmpty(nextText)) return nextText;
            int maxProbe = Math.Min(64, Math.Min(tailText.Length, nextText.Length));
            for (int len = maxProbe; len >= 6; len--)
            {
                string suffix = tailText.Substring(tailText.Length - len);
                if (nextText.StartsWith(suffix, StringComparison.Ordinal))
                    return nextText.Substring(len);
            }
            return nextText;
        }

        private static void HandleStreamingWaterfall(HttpListenerResponse resp, Dictionary<string, object> reqJson, List<TierConfig> candidates, RouterConfig cfg, string outModelName, string sessionKey = "")
        {
            var outLock = new object();
            bool committedToClient = false;
            var reqTools = reqJson != null ? JsonHelper.Arr(reqJson, "tools") : null;
            bool hasTools = reqTools != null && reqTools.Length > 0;
            int clientExplicitMax = reqJson != null ? Math.Max(JsonHelper.Int(reqJson, "max_tokens", 0), JsonHelper.Int(reqJson, "max_completion_tokens", 0)) : 0;
            bool canAutoContinue = cfg != null && cfg.StreamContinuationEnabled && !hasTools && clientExplicitMax <= 0;

            var errors = new List<string>();
            var skippedSignatures = new HashSet<string>(StringComparer.Ordinal);
            bool clientDisconnected = false;
            var wfSw = Stopwatch.StartNew();
            try
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (errors.Count > 0 && (wfSw.ElapsedMilliseconds > 90000 || errors.Count >= 12)) break;
                    var tier = candidates[i];
                    if (skippedSignatures.Contains(GetEndpointSignature(tier)) || IsProviderBreakerBlocking(tier)) continue;
                    if (errors.Count > 0)
                    {
                        Interlocked.Increment(ref _totalFailovers);
                        RecordEvent("failover", tier.Id, tier.Name, "Waterfall falling back to tier #" + (i + 1) + " (" + tier.Name + ")");
                    }
                    SetThreadFreshSocket(errors.Count > 0);

                    int status = 0;
                    string err = "";
                    long routeId = BeginActiveRoute(tier, "stream");
                    var sw = Stopwatch.StartNew();
                    bool tierCompleted = false;
                    var streamedText = new StringBuilder();
                    string lastFinishReason = "";
                    string heldLengthLine = null;
                    try
                    {
                        tierCompleted = ExecuteStreamingTier(tier, reqJson, cfg.RequestTimeoutSec, outModelName, delegate(string sseLine)
                        {
                            if (!string.IsNullOrEmpty(sseLine) && sseLine.StartsWith("data:", StringComparison.Ordinal))
                            {
                                string payloadStr = sseLine.Substring(5).Trim();
                                if (payloadStr == "[DONE]") return;
                                var cDoc = JsonHelper.ParseDict(payloadStr);
                                var chs = cDoc != null ? JsonHelper.Arr(cDoc, "choices") : null;
                                var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
                                if (c0 != null)
                                {
                                    string fr = JsonHelper.Str(c0, "finish_reason", "");
                                    if (!string.IsNullOrEmpty(fr)) lastFinishReason = fr;
                                    var delta = JsonHelper.Dict(c0, "delta");
                                    string dTxt = delta != null ? JsonHelper.Str(delta, "content", "") : "";
                                    if (!string.IsNullOrEmpty(dTxt) && streamedText.Length < 98304)
                                        streamedText.Append(dTxt);

                                    if (canAutoContinue && string.Equals(fr, "length", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(dTxt) && streamedText.Length >= 80)
                                    {
                                        heldLengthLine = sseLine;
                                        return;
                                    }
                                }
                            }

                            lock (outLock)
                            {
                                if (!committedToClient)
                                {
                                    resp.StatusCode = 200;
                                    resp.ContentType = "text/event-stream; charset=utf-8";
                                    resp.SendChunked = true;
                                    resp.Headers["Cache-Control"] = "no-cache";
                                    resp.Headers["X-Router-Tier"] = tier.Id;
                                    resp.Headers["X-Router-Model"] = tier.Model;
                                    resp.Headers["X-Router-Engine"] = string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase) ? "freellmapi" : "builtin";
                                    committedToClient = true;
                                }
                                byte[] b = Encoding.UTF8.GetBytes(sseLine);
                                try { resp.OutputStream.Write(b, 0, b.Length); resp.OutputStream.Flush(); }
                                catch { clientDisconnected = true; AbortThreadUpstreamRequest(); }
                            }
                        }, delegate { return committedToClient; }, out status, out err);
                        sw.Stop();
                    }
                    finally
                    {
                        EndActiveRoute(routeId);
                        SetThreadFreshSocket(false);
                    }

                    if (clientDisconnected) return;
                    if (tierCompleted)
                    {
                        if (canAutoContinue && string.Equals(lastFinishReason, "length", StringComparison.OrdinalIgnoreCase) && streamedText.Length >= 80)
                        {
                            try
                            {
                                var contReq = new Dictionary<string, object>(reqJson);
                                var srcMsgs = JsonHelper.Arr(reqJson, "messages");
                                var contMsgs = new List<object>();
                                if (srcMsgs != null) foreach (var m in srcMsgs) contMsgs.Add(m);
                                string partialSoFar = streamedText.ToString();
                                contMsgs.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", partialSoFar } });
                                contMsgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "Continue seamlessly from where you stopped without repeating any earlier text." } });
                                contReq["messages"] = contMsgs.ToArray();

                                string tailSample = partialSoFar.Length > 128 ? partialSoFar.Substring(partialSoFar.Length - 128) : partialSoFar;
                                bool overlapChecked = false;
                                int cStatus; string cErr;
                                RecordEvent("stream_continue", tier.Id, tier.Name, "Auto-continuing after finish_reason=length");
                                bool contOk = ExecuteStreamingTier(tier, contReq, cfg.RequestTimeoutSec, outModelName, delegate(string cSse)
                                {
                                    if (!string.IsNullOrEmpty(cSse) && cSse.StartsWith("data:", StringComparison.Ordinal))
                                    {
                                        string cPay = cSse.Substring(5).Trim();
                                        if (cPay == "[DONE]") return;
                                        if (!overlapChecked)
                                        {
                                            var cd = JsonHelper.ParseDict(cPay);
                                            var cchs = cd != null ? JsonHelper.Arr(cd, "choices") : null;
                                            var cc0 = (cchs != null && cchs.Length > 0) ? cchs[0] as Dictionary<string, object> : null;
                                            var cDelta = cc0 != null ? JsonHelper.Dict(cc0, "delta") : null;
                                            string cTxt = cDelta != null ? JsonHelper.Str(cDelta, "content", "") : "";
                                            if (!string.IsNullOrEmpty(cTxt))
                                            {
                                                overlapChecked = true;
                                                string trimmed = TrimContinuationOverlap(tailSample, cTxt);
                                                if (!string.Equals(trimmed, cTxt, StringComparison.Ordinal))
                                                {
                                                    cDelta["content"] = trimmed;
                                                    cSse = "data: " + JsonHelper.Serialize(cd) + "\n\n";
                                                }
                                            }
                                        }
                                    }
                                    lock (outLock)
                                    {
                                        byte[] cb = Encoding.UTF8.GetBytes(cSse);
                                        resp.OutputStream.Write(cb, 0, cb.Length);
                                        resp.OutputStream.Flush();
                                    }
                                }, delegate { return true; }, out cStatus, out cErr);
                                if (!contOk && heldLengthLine != null)
                                {
                                    lock (outLock)
                                    {
                                        byte[] hb = Encoding.UTF8.GetBytes(heldLengthLine);
                                        resp.OutputStream.Write(hb, 0, hb.Length);
                                        resp.OutputStream.Flush();
                                    }
                                }
                            }
                            catch
                            {
                                if (heldLengthLine != null)
                                {
                                    lock (outLock)
                                    {
                                        byte[] hb = Encoding.UTF8.GetBytes(heldLengthLine);
                                        resp.OutputStream.Write(hb, 0, hb.Length);
                                        resp.OutputStream.Flush();
                                    }
                                }
                            }
                        }
                        else if (heldLengthLine != null)
                        {
                            lock (outLock)
                            {
                                byte[] hb = Encoding.UTF8.GetBytes(heldLengthLine);
                                resp.OutputStream.Write(hb, 0, hb.Length);
                                resp.OutputStream.Flush();
                            }
                        }

                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        RecordStickySuccess(sessionKey, tier.Id);
                        lock (outLock)
                        {
                            byte[] done = Encoding.UTF8.GetBytes("data: [DONE]\n\n");
                            resp.OutputStream.Write(done, 0, done.Length);
                            resp.OutputStream.Flush();
                        }
                        return;
                    }

                    RecordFailureAndUpdateSkips(tier, status, err, cfg, skippedSignatures);
                    Log("Stream tier failed [" + tier.Name + "] HTTP " + status + " (committed=" + committedToClient + "): " + err);
                    RecordEvent("tier_error", tier.Id, tier.Name, err, status);
                    errors.Add(tier.Name + " (HTTP " + status + "): " + err);
                    if (errors.Count == 4 && !committedToClient) PromoteReliableRemainder(candidates, i + 1);

                    if (committedToClient)
                    {
                        // Stream already started delivering tokens; emit error chunk cleanly and stop.
                        string errChunk = JsonHelper.Serialize(new Dictionary<string, object>
                        {
                            { "error", new Dictionary<string, object> { { "message", "Upstream stream interrupted on " + tier.Name + ": " + err } } }
                        });
                        lock (outLock)
                        {
                            byte[] b = Encoding.UTF8.GetBytes("data: " + errChunk + "\n\ndata: [DONE]\n\n");
                            resp.OutputStream.Write(b, 0, b.Length);
                            resp.OutputStream.Flush();
                        }
                        return;
                    }
                }

                WriteJson(resp, 502, OpenAiError("All configured cloud tiers failed:\n- " + string.Join("\n- ", errors.ToArray())));
            }
            catch (Exception ex)
            {
                Log("Streaming outer error: " + ex.Message);
            }
            finally
            {
                if (committedToClient)
                {
                    try { resp.Close(); } catch { }
                }
            }
        }

        private static void HandleEmbeddings(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers = null)
        {
            Interlocked.Increment(ref _totalRequests);
            var cfg = GetConfigSnapshot();
            string reqText = Encoding.UTF8.GetString(reqBytes);
            var reqJson = JsonHelper.ParseDict(reqText);
            if (reqJson == null)
            {
                WriteJson(resp, 400, OpenAiError("Invalid JSON request body."));
                return;
            }

            string prefModel = GetStrHeaderOrBody(headers, reqJson, "X-Preferred-Model", "preferred_model", "model");
            if (prefModel.StartsWith("auto/", StringComparison.OrdinalIgnoreCase) || prefModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase))
                prefModel = "";
            RoutingListConfig rList; string dKind; int eStat; string eMsg;
            var candidates = ResolveRouteCandidates(cfg, "embeddings", reqJson, "", prefModel, out rList, out dKind, out eStat, out eMsg);
            if (eStat != 0)
            {
                WriteJson(resp, eStat, OpenAiError(eMsg));
                return;
            }

            var errors = new List<string>();
            var skippedSignatures = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < candidates.Count; i++)
            {
                var tier = candidates[i];
                if (skippedSignatures.Contains(GetEndpointSignature(tier))) continue;
                if (errors.Count > 0)
                {
                    Interlocked.Increment(ref _totalFailovers);
                    RecordEvent("failover", tier.Id, tier.Name, "Embeddings waterfall falling back to tier #" + (i + 1) + " (" + tier.Name + ")");
                }

                int status = 0;
                string err = "";
                string respJsonStr = null;
                long routeId = BeginActiveRoute(tier, "embeddings");
                var sw = Stopwatch.StartNew();
                try
                {
                    bool ok = ExecuteEmbeddingsTier(tier, reqJson, cfg.RequestTimeoutSec, out status, out respJsonStr, out err);
                    sw.Stop();
                    if (ok && !string.IsNullOrEmpty(respJsonStr))
                    {
                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        resp.Headers["X-Router-Tier"] = tier.Id;
                        resp.Headers["X-Router-Model"] = tier.Model;
                        resp.Headers["X-Router-List"] = "embeddings";
                        resp.StatusCode = 200;
                        resp.ContentType = "application/json; charset=utf-8";
                        byte[] outBytes = Encoding.UTF8.GetBytes(respJsonStr);
                        resp.ContentLength64 = outBytes.Length;
                        resp.OutputStream.Write(outBytes, 0, outBytes.Length);
                        resp.Close();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    err = ex.Message;
                    if (status == 0) status = 502;
                }
                finally
                {
                    EndActiveRoute(routeId);
                    SetThreadFreshSocket(false);
                }

                RecordFailureAndUpdateSkips(tier, status, err, cfg, skippedSignatures);
                Log("Embeddings tier failed [" + tier.Name + "] HTTP " + status + ": " + err);
                RecordEvent("tier_error", tier.Id, tier.Name, err, status);
                errors.Add(tier.Name + " (HTTP " + status + "): " + err);
            }

            WriteJson(resp, 502, OpenAiError("All embeddings tiers failed. " + string.Join(" | ", errors.ToArray())));
        }

        private static bool DispatchUnifiedRoute(
            string slug,
            Dictionary<string, object> rawReqJson,
            System.Collections.Specialized.NameValueCollection headers,
            out int httpStatus,
            out string jsonResultStr,
            out string selectedTierId,
            out string selectedModel,
            out string selectedListSlug,
            out string detectedKind)
        {
            httpStatus = 500;
            jsonResultStr = null;
            selectedTierId = "";
            selectedModel = "";
            selectedListSlug = slug ?? "";
            detectedKind = "chat";

            Interlocked.Increment(ref _totalRequests);
            var cfg = GetEffectiveRouterConfig(GetConfigSnapshot(), headers);

            if (string.Equals(slug, "fusion", StringComparison.OrdinalIgnoreCase))
            {
                bool ok = DispatchFusion(rawReqJson, headers, "route/fusion", out httpStatus, out jsonResultStr, out selectedTierId, out selectedModel);
                selectedListSlug = "fusion";
                detectedKind = "chat";
                return ok;
            }

            ApplyPromptCompression(rawReqJson, headers);
            string complexity = GetStrHeaderOrBody(headers, rawReqJson, "X-Task-Complexity", "complexity");
            string prefModel = GetStrHeaderOrBody(headers, rawReqJson, "X-Preferred-Model", "preferred_model", "model");
            if (prefModel.StartsWith("auto/", StringComparison.OrdinalIgnoreCase) || prefModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase))
                prefModel = "";

            RoutingListConfig resolvedList;
            int eStat; string eMsg;
            var candidates = ResolveRouteCandidates(cfg, slug, rawReqJson, complexity, prefModel, out resolvedList, out detectedKind, out eStat, out eMsg);
            if (eStat != 0)
            {
                httpStatus = eStat;
                jsonResultStr = JsonHelper.Serialize(OpenAiError(eMsg));
                return false;
            }
            selectedListSlug = resolvedList != null ? resolvedList.Slug : slug;
            string sessionKey = string.IsNullOrWhiteSpace(prefModel) ? ResolveStickySessionKey(headers, rawReqJson, selectedListSlug) : "";
            PromoteStickyTier(sessionKey, candidates);
            if (detectedKind == "chat" || detectedKind == "coding")
                candidates = ApplyFreeLlmApiBridgeIfEnabled(cfg, candidates, prefModel);

            var errors = new List<string>();
            var skippedSignatures = new HashSet<string>(StringComparer.Ordinal);
            var wfSw = Stopwatch.StartNew();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (errors.Count > 0 && (wfSw.ElapsedMilliseconds > 90000 || errors.Count >= 12)) break;
                var tier = candidates[i];
                if (skippedSignatures.Contains(GetEndpointSignature(tier)) || IsProviderBreakerBlocking(tier)) continue;
                if (errors.Count > 0)
                {
                    Interlocked.Increment(ref _totalFailovers);
                    RecordEvent("failover", tier.Id, tier.Name, "Route '" + selectedListSlug + "' falling back to #" + (i + 1) + " (" + tier.Name + ")");
                }
                SetThreadFreshSocket(errors.Count > 0);

                int status = 0;
                string err = "";
                long routeId = BeginActiveRoute(tier, selectedListSlug);
                var sw = Stopwatch.StartNew();
                try
                {
                    bool ok = false;
                    if (detectedKind == "embeddings")
                    {
                        ok = ExecuteEmbeddingsTier(tier, rawReqJson, cfg.RequestTimeoutSec, out status, out jsonResultStr, out err);
                    }
                    else if (detectedKind == "rerank")
                    {
                        ok = ExecuteRerankTier(tier, rawReqJson, cfg.RequestTimeoutSec, out status, out jsonResultStr, out err);
                    }
                    else if (detectedKind == "video")
                    {
                        ok = ExecuteVideoTier(tier, rawReqJson, cfg.RequestTimeoutSec, out status, out jsonResultStr, out err);
                    }
                    else if (detectedKind == "tts")
                    {
                        byte[] audioBytes; string mimeType;
                        ok = ExecuteTtsBytes(tier, rawReqJson, cfg.RequestTimeoutSec, out status, out audioBytes, out mimeType, out err);
                        if (ok && audioBytes != null)
                        {
                            string outPath = JsonHelper.Str(rawReqJson, "output_path", "");
                            if (!string.IsNullOrWhiteSpace(outPath))
                            {
                                string pDir = Path.GetDirectoryName(outPath);
                                if (!string.IsNullOrEmpty(pDir) && !Directory.Exists(pDir)) Directory.CreateDirectory(pDir);
                                File.WriteAllBytes(outPath, audioBytes);
                            }
                            jsonResultStr = JsonHelper.Serialize(new Dictionary<string, object>
                            {
                                { "ok", true },
                                { "tier_id", tier.Id },
                                { "model", tier.Model },
                                { "mime_type", mimeType },
                                { "bytes", audioBytes.Length },
                                { "output_path", outPath },
                                { "audio_base64", Convert.ToBase64String(audioBytes) }
                            });
                        }
                    }
                    else if (detectedKind == "transcription")
                    {
                        string audioPath = JsonHelper.Str(rawReqJson, "audio_path", "");
                        string b64 = JsonHelper.Str(rawReqJson, "audio_base64", "");
                        if (string.IsNullOrWhiteSpace(b64)) b64 = JsonHelper.Str(rawReqJson, "file_base64", "");
                        byte[] audioBytes = null;
                        string fname = JsonHelper.Str(rawReqJson, "filename", "audio.wav");
                        if (!string.IsNullOrWhiteSpace(b64))
                            audioBytes = Convert.FromBase64String(b64);
                        else if (!string.IsNullOrWhiteSpace(audioPath) && File.Exists(audioPath))
                        {
                            audioBytes = File.ReadAllBytes(audioPath);
                            fname = Path.GetFileName(audioPath);
                        }
                        if (audioBytes == null || audioBytes.Length == 0)
                        {
                            httpStatus = 400;
                            jsonResultStr = JsonHelper.Serialize(OpenAiError("Transcription request requires non-empty audio_base64 or existing audio_path."));
                            return false;
                        }
                        string lang = JsonHelper.Str(rawReqJson, "language", "");
                        string prm = JsonHelper.Str(rawReqJson, "prompt", "");
                        ok = ExecuteSttBytes(tier, audioBytes, fname, lang, prm, cfg.RequestTimeoutSec, out status, out jsonResultStr, out err);
                    }
                    else
                    {
                        var chatPayload = NormalizeOpenAiChatRequest(rawReqJson);
                        ok = ExecuteNonStreamingTier(tier, chatPayload, cfg.RequestTimeoutSec, "route/" + selectedListSlug, out status, out jsonResultStr, out err);
                        if (ok && IsEmptyChatCompletion(jsonResultStr))
                        {
                            ok = false;
                            status = 502;
                            err = "Upstream returned empty completion (no content, reasoning, or tool_calls)";
                        }
                    }

                    sw.Stop();
                    if (ok && !string.IsNullOrEmpty(jsonResultStr))
                    {
                        MarkTierSuccess(tier);
                        RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                        RecordStickySuccess(sessionKey, tier.Id);
                        httpStatus = 200;
                        selectedTierId = tier.Id;
                        selectedModel = tier.Model;
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    err = ex.Message;
                    if (status == 0) status = 502;
                }
                finally
                {
                    EndActiveRoute(routeId);
                    SetThreadFreshSocket(false);
                }

                RecordFailureAndUpdateSkips(tier, status, err, cfg, skippedSignatures);
                Log("Route [" + selectedListSlug + "/" + tier.Name + "] HTTP " + status + ": " + err);
                RecordEvent("tier_error", tier.Id, tier.Name, err, status);
                errors.Add(tier.Name + " (HTTP " + status + "): " + err);
                if (errors.Count == 4) PromoteReliableRemainder(candidates, i + 1);
            }

            httpStatus = 502;
            jsonResultStr = JsonHelper.Serialize(OpenAiError("All eligible tiers in list '" + selectedListSlug + "' failed: " + string.Join(" | ", errors.ToArray())));
            return false;
        }

        private static void HandleUnifiedRouteHttp(string slug, HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            string reqText = Encoding.UTF8.GetString(reqBytes);
            var reqJson = JsonHelper.ParseDict(reqText);
            if (reqJson == null)
            {
                WriteJson(resp, 400, OpenAiError("Invalid JSON request body."));
                return;
            }

            if (string.Equals(slug, "fusion", StringComparison.OrdinalIgnoreCase))
            {
                HandleFusionHttp(resp, reqJson, headers, "route/fusion", JsonHelper.Bool(reqJson, "stream", false));
                return;
            }

            if (JsonHelper.Bool(reqJson, "stream", false))
            {
                // For streaming chat/coding requests on /route/<slug>, reuse streaming pipeline with ResolveRouteCandidates
                Interlocked.Increment(ref _totalRequests);
                var cfg = GetEffectiveRouterConfig(GetConfigSnapshot(), headers);
                string cMeta = ApplyPromptCompression(reqJson, headers);
                if (!string.IsNullOrEmpty(cMeta)) resp.Headers["X-Router-Compress"] = cMeta;
                string complexity = GetStrHeaderOrBody(headers, reqJson, "X-Task-Complexity", "complexity");
                string prefModel = GetStrHeaderOrBody(headers, reqJson, "X-Preferred-Model", "preferred_model", "model");
                if (prefModel.StartsWith("auto/", StringComparison.OrdinalIgnoreCase) || prefModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase)) prefModel = "";
                RoutingListConfig resolvedList; string detectedKind; int eStat; string eMsg;
                var cands = ResolveRouteCandidates(cfg, slug, reqJson, complexity, prefModel, out resolvedList, out detectedKind, out eStat, out eMsg);
                if (eStat != 0) { WriteJson(resp, eStat, OpenAiError(eMsg)); return; }
                if (detectedKind != "chat" && detectedKind != "coding") { WriteJson(resp, 400, OpenAiError("Streaming is only supported for chat/coding/custom LLM endpoints.")); return; }
                string sessionKey = string.IsNullOrWhiteSpace(prefModel) ? ResolveStickySessionKey(headers, reqJson, resolvedList.Slug) : "";
                PromoteStickyTier(sessionKey, cands);
                cands = ApplyFreeLlmApiBridgeIfEnabled(cfg, cands, prefModel);
                HandleStreamingWaterfall(resp, NormalizeOpenAiChatRequest(reqJson), cands, cfg, "route/" + resolvedList.Slug, sessionKey);
                return;
            }

            string compHeader = ApplyPromptCompression(reqJson, headers);
            if (!string.IsNullOrEmpty(compHeader)) resp.Headers["X-Router-Compress"] = compHeader;

            int httpStatus; string resultStr; string selTierId; string selModel; string selSlug; string dKind;
            DispatchUnifiedRoute(slug, reqJson, headers, out httpStatus, out resultStr, out selTierId, out selModel, out selSlug, out dKind);

            if (!string.IsNullOrEmpty(selTierId)) resp.Headers["X-Router-Tier"] = selTierId;
            if (!string.IsNullOrEmpty(selModel)) resp.Headers["X-Router-Model"] = selModel;
            if (!string.IsNullOrEmpty(selSlug)) resp.Headers["X-Router-List"] = selSlug;
            if (!string.IsNullOrEmpty(selTierId))
                resp.Headers["X-Router-Engine"] = string.Equals(selTierId, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase) ? "freellmapi" : "builtin";
            resp.StatusCode = httpStatus;
            resp.ContentType = "application/json; charset=utf-8";
            resp.Headers["Cache-Control"] = "no-store";
            byte[] outBytes = Encoding.UTF8.GetBytes(resultStr ?? "{}");
            resp.ContentLength64 = outBytes.Length;
            resp.OutputStream.Write(outBytes, 0, outBytes.Length);
            resp.Close();
        }

        private static void HandleOpenAiSpeech(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            Interlocked.Increment(ref _totalRequests);
            var cfg = GetConfigSnapshot();
            var reqJson = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (reqJson == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON body.")); return; }
            reqJson["task"] = "tts";
            string prefModel = GetStrHeaderOrBody(headers, reqJson, "X-Preferred-Model", "preferred_model", "model");
            if (prefModel.StartsWith("auto/", StringComparison.OrdinalIgnoreCase) || prefModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase)) prefModel = "";
            RoutingListConfig rl; string dk; int eStat; string eMsg;
            var candidates = ResolveRouteCandidates(cfg, "tts", reqJson, GetStrHeaderOrBody(headers, reqJson, "X-Task-Complexity", "complexity"), prefModel, out rl, out dk, out eStat, out eMsg);
            if (eStat != 0) { WriteJson(resp, eStat, OpenAiError(eMsg)); return; }

            var errors = new List<string>();
            foreach (var tier in candidates)
            {
                int status = 0; byte[] audioBytes; string mimeType; string err;
                long routeId = BeginActiveRoute(tier, "tts");
                var sw = Stopwatch.StartNew();
                bool ok = ExecuteTtsBytes(tier, reqJson, cfg.RequestTimeoutSec, out status, out audioBytes, out mimeType, out err);
                sw.Stop();
                EndActiveRoute(routeId);
                if (ok && audioBytes != null)
                {
                    MarkTierSuccess(tier);
                    RecordTierLatency(tier.Id, sw.ElapsedMilliseconds);
                    resp.Headers["X-Router-Tier"] = tier.Id;
                    resp.Headers["X-Router-Model"] = tier.Model;
                    resp.StatusCode = 200;
                    resp.ContentType = mimeType;
                    resp.ContentLength64 = audioBytes.Length;
                    resp.OutputStream.Write(audioBytes, 0, audioBytes.Length);
                    resp.Close();
                    return;
                }
                MarkTierFailure(tier, status, err, cfg);
                errors.Add(tier.Name + " (" + status + "): " + err);
            }
            WriteJson(resp, 502, OpenAiError("All TTS tiers failed: " + string.Join(" | ", errors.ToArray())));
        }

        private static int IndexOfBytes(byte[] haystack, byte[] needle, int start)
        {
            if (haystack == null || needle == null || needle.Length == 0 || start < 0 || start + needle.Length > haystack.Length) return -1;
            int limit = haystack.Length - needle.Length;
            for (int i = start; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return i;
            }
            return -1;
        }

        private static bool TryParseMultipartTranscription(string contentType, byte[] rawBytes, out byte[] fileBytes, out string fileName, out Dictionary<string, string> fields)
        {
            fileBytes = null;
            fileName = "audio.wav";
            fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(contentType) || rawBytes == null || rawBytes.Length == 0) return false;
            var mb = Regex.Match(contentType, @"boundary=(?:""([^""]+)""|([^;\s]+))", RegexOptions.IgnoreCase);
            if (!mb.Success) return false;
            string boundary = mb.Groups[1].Success ? mb.Groups[1].Value : mb.Groups[2].Value;
            if (string.IsNullOrEmpty(boundary)) return false;

            byte[] delim = Encoding.ASCII.GetBytes("--" + boundary);
            byte[] headerEnd = new byte[] { 13, 10, 13, 10 };
            int pos = IndexOfBytes(rawBytes, delim, 0);
            while (pos >= 0)
            {
                pos += delim.Length;
                if (pos + 2 <= rawBytes.Length && rawBytes[pos] == '-' && rawBytes[pos + 1] == '-') break;
                if (pos + 2 <= rawBytes.Length && rawBytes[pos] == 13 && rawBytes[pos + 1] == 10) pos += 2;
                int hEnd = IndexOfBytes(rawBytes, headerEnd, pos);
                if (hEnd < 0) break;
                string hdrText = Encoding.UTF8.GetString(rawBytes, pos, hEnd - pos);
                int dataStart = hEnd + 4;
                int nextDelim = IndexOfBytes(rawBytes, delim, dataStart);
                if (nextDelim < 0) break;
                int dataEnd = nextDelim;
                if (dataEnd >= dataStart + 2 && rawBytes[dataEnd - 2] == 13 && rawBytes[dataEnd - 1] == 10)
                    dataEnd -= 2;

                var mName = Regex.Match(hdrText, @"name=""([^""]+)""", RegexOptions.IgnoreCase);
                var mFile = Regex.Match(hdrText, @"filename=""([^""]+)""", RegexOptions.IgnoreCase);
                string fName = mName.Success ? mName.Groups[1].Value : "";
                if (mFile.Success || string.Equals(fName, "file", StringComparison.OrdinalIgnoreCase))
                {
                    if (mFile.Success && !string.IsNullOrWhiteSpace(mFile.Groups[1].Value))
                        fileName = Path.GetFileName(mFile.Groups[1].Value);
                    int len = Math.Max(0, dataEnd - dataStart);
                    fileBytes = new byte[len];
                    Buffer.BlockCopy(rawBytes, dataStart, fileBytes, 0, len);
                }
                else if (!string.IsNullOrEmpty(fName))
                {
                    fields[fName] = Encoding.UTF8.GetString(rawBytes, dataStart, Math.Max(0, dataEnd - dataStart));
                }
                pos = nextDelim;
            }
            return fileBytes != null && fileBytes.Length > 0;
        }

        private static void HandleOpenAiTranscription(HttpListenerRequest req, HttpListenerResponse resp, byte[] reqBytes)
        {
            string ctype = req != null ? (req.ContentType ?? "") : "";
            if (ctype.IndexOf("multipart/form-data", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                byte[] fileBytes; string fileName; Dictionary<string, string> fields;
                if (!TryParseMultipartTranscription(ctype, reqBytes, out fileBytes, out fileName, out fields))
                {
                    WriteJson(resp, 400, OpenAiError("Malformed multipart/form-data request or missing audio 'file' field."));
                    return;
                }
                var mDict = new Dictionary<string, object>
                {
                    { "task", "transcription" },
                    { "audio_base64", Convert.ToBase64String(fileBytes) },
                    { "filename", fileName }
                };
                if (fields.ContainsKey("language")) mDict["language"] = fields["language"];
                if (fields.ContainsKey("prompt")) mDict["prompt"] = fields["prompt"];
                if (fields.ContainsKey("model")) mDict["model"] = fields["model"];
                if (fields.ContainsKey("preferred_model")) mDict["preferred_model"] = fields["preferred_model"];
                HandleUnifiedRouteHttp("transcription", resp, Encoding.UTF8.GetBytes(JsonHelper.Serialize(mDict)), req.Headers);
                return;
            }

            // JSON { audio_base64 / audio_path, ... } fallback
            string text = Encoding.UTF8.GetString(reqBytes);
            var dict = JsonHelper.ParseDict(text);
            if (dict == null)
            {
                WriteJson(resp, 400, OpenAiError("Send multipart/form-data ('file') or JSON { audio_base64, filename?, prompt?, language? } to /v1/audio/transcriptions."));
                return;
            }
            dict["task"] = "transcription";
            HandleUnifiedRouteHttp("transcription", resp, Encoding.UTF8.GetBytes(JsonHelper.Serialize(dict)), req.Headers);
        }

        private static void HandleOpenAiResponses(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            var rReq = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (rReq == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON request body.")); return; }

            var msgs = new List<object>();
            string inst = JsonHelper.Str(rReq, "instructions", "");
            if (!string.IsNullOrWhiteSpace(inst))
                msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", inst } });

            object inp = rReq.ContainsKey("input") ? rReq["input"] : null;
            if (inp is string)
            {
                msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", (string)inp } });
            }
            else if (inp is object[] || inp is ArrayList)
            {
                var arr = inp is object[] ? (object[])inp : ((ArrayList)inp).ToArray();
                foreach (var it in arr)
                {
                    var d = it as Dictionary<string, object>;
                    if (d == null) continue;
                    string tp = JsonHelper.Str(d, "type", "").ToLowerInvariant();
                    if (tp == "function_call")
                    {
                        msgs.Add(new Dictionary<string, object>
                        {
                            { "role", "assistant" },
                            { "content", "" },
                            { "tool_calls", new object[] {
                                new Dictionary<string, object> {
                                    { "id", JsonHelper.Str(d, "call_id", JsonHelper.Str(d, "id", "call_1")) },
                                    { "type", "function" },
                                    { "function", new Dictionary<string, object> {
                                        { "name", JsonHelper.Str(d, "name", "") },
                                        { "arguments", JsonHelper.Str(d, "arguments", "{}") }
                                    }}
                                }
                            }}
                        });
                        continue;
                    }
                    if (tp == "function_call_output")
                    {
                        msgs.Add(new Dictionary<string, object>
                        {
                            { "role", "tool" },
                            { "tool_call_id", JsonHelper.Str(d, "call_id", "call_1") },
                            { "content", JsonHelper.Str(d, "output", "") }
                        });
                        continue;
                    }
                    string role = JsonHelper.Str(d, "role", "user");
                    object content = d.ContainsKey("content") ? d["content"] : "";
                    if (content is object[] || content is ArrayList)
                    {
                        var cArr = content is object[] ? (object[])content : ((ArrayList)content).ToArray();
                        var parts = new List<object>();
                        foreach (var pObj in cArr)
                        {
                            var pd = pObj as Dictionary<string, object>;
                            if (pd == null) continue;
                            string pt = JsonHelper.Str(pd, "type", "input_text");
                            if (pt == "input_text" || pt == "text" || pt == "output_text")
                                parts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", JsonHelper.Str(pd, "text", "") } });
                            else if (pt == "input_image" || pt == "image_url")
                            {
                                string iurl = JsonHelper.Str(pd, "image_url", "");
                                if (string.IsNullOrEmpty(iurl)) { var uo = JsonHelper.Dict(pd, "image_url"); if (uo != null) iurl = JsonHelper.Str(uo, "url", ""); }
                                if (!string.IsNullOrEmpty(iurl))
                                    parts.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", iurl } } } });
                            }
                        }
                        msgs.Add(new Dictionary<string, object> { { "role", role }, { "content", parts.ToArray() } });
                    }
                    else
                    {
                        msgs.Add(new Dictionary<string, object> { { "role", role }, { "content", ExtractTextContent(content) } });
                    }
                }
            }

            string reqModel = JsonHelper.Str(rReq, "model", "route/chat");
            var chatReq = new Dictionary<string, object>
            {
                { "model", reqModel },
                { "messages", msgs.ToArray() },
                { "stream", false }
            };
            if (rReq.ContainsKey("temperature") && rReq["temperature"] != null) chatReq["temperature"] = rReq["temperature"];
            int maxOut = JsonHelper.Int(rReq, "max_output_tokens", 0);
            if (maxOut > 0) chatReq["max_tokens"] = maxOut;
            var toolsArr = JsonHelper.Arr(rReq, "tools");
            if (toolsArr != null && toolsArr.Length > 0)
            {
                var oaiTools = new List<object>();
                foreach (var tObj in toolsArr)
                {
                    var td = tObj as Dictionary<string, object>;
                    if (td == null) continue;
                    if (JsonHelper.Dict(td, "function") != null) { oaiTools.Add(td); continue; }
                    string tType = JsonHelper.Str(td, "type", "function");
                    if (tType == "function")
                    {
                        oaiTools.Add(new Dictionary<string, object>
                        {
                            { "type", "function" },
                            { "function", new Dictionary<string, object> {
                                { "name", JsonHelper.Str(td, "name", "") },
                                { "description", JsonHelper.Str(td, "description", "") },
                                { "parameters", td.ContainsKey("parameters") ? td["parameters"] : new Dictionary<string, object>() }
                            }}
                        });
                    }
                }
                if (oaiTools.Count > 0) chatReq["tools"] = oaiTools.ToArray();
            }

            string slug = reqModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase) ? reqModel.Substring(6).Trim() : "chat";
            int hStat; string resStr; string tId; string mdl; string sSlug; string dKind;
            bool ok = DispatchUnifiedRoute(slug, chatReq, headers, out hStat, out resStr, out tId, out mdl, out sSlug, out dKind);
            if (!ok) { WriteJson(resp, hStat, JsonHelper.ParseDict(resStr ?? "{}") ?? OpenAiError("Responses request failed.")); return; }

            var oaiDoc = JsonHelper.ParseDict(resStr);
            var chs = oaiDoc != null ? JsonHelper.Arr(oaiDoc, "choices") : null;
            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
            string outTxt = msg != null ? JsonHelper.Str(msg, "content", "") : "";
            var tcArr = msg != null ? JsonHelper.Arr(msg, "tool_calls") : null;

            var outputItems = new List<object>();
            if (!string.IsNullOrEmpty(outTxt) || tcArr == null || tcArr.Length == 0)
            {
                outputItems.Add(new Dictionary<string, object>
                {
                    { "id", "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                    { "type", "message" },
                    { "role", "assistant" },
                    { "status", "completed" },
                    { "content", new object[] { new Dictionary<string, object> { { "type", "output_text" }, { "text", outTxt ?? "" } } } }
                });
            }
            if (tcArr != null)
            {
                foreach (var tcObj in tcArr)
                {
                    var tc = tcObj as Dictionary<string, object>;
                    var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                    if (fn == null) continue;
                    outputItems.Add(new Dictionary<string, object>
                    {
                        { "id", "fc_" + Guid.NewGuid().ToString("N").Substring(0, 10) },
                        { "type", "function_call" },
                        { "status", "completed" },
                        { "call_id", JsonHelper.Str(tc, "id", "call_1") },
                        { "name", JsonHelper.Str(fn, "name", "") },
                        { "arguments", JsonHelper.Str(fn, "arguments", "{}") }
                    });
                }
            }

            if (!string.IsNullOrEmpty(tId)) resp.Headers["X-Router-Tier"] = tId;
            if (!string.IsNullOrEmpty(mdl)) resp.Headers["X-Router-Model"] = mdl;
            WriteJson(resp, 200, new Dictionary<string, object>
            {
                { "id", "resp_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                { "object", "response" },
                { "created_at", UnixNow() },
                { "status", "completed" },
                { "model", string.IsNullOrEmpty(mdl) ? reqModel : mdl },
                { "output", outputItems.ToArray() },
                { "output_text", outTxt ?? "" }
            });
        }

        private static void HandleGeminiListModels(HttpListenerResponse resp)
        {
            var cfg = GetConfigSnapshot();
            var list = new List<object>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in cfg.Tiers)
            {
                if (!t.Enabled || !IsKeyEnabled(cfg, t.KeyId) || string.IsNullOrWhiteSpace(t.Model)) continue;
                if (!seen.Add(t.Model)) continue;
                list.Add(new Dictionary<string, object>
                {
                    { "name", "models/" + t.Model },
                    { "displayName", string.IsNullOrWhiteSpace(t.Name) ? t.Model : t.Name },
                    { "supportedGenerationMethods", new[] { "generateContent", "streamGenerateContent", "countTokens" } }
                });
            }
            WriteJson(resp, 200, new Dictionary<string, object> { { "models", list.ToArray() } });
        }

        private static void HandleGeminiInbound(string path, string rawUrl, HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            string rest = path.Substring("/v1beta/models/".Length);
            int colonIdx = rest.IndexOf(':');
            if (colonIdx < 0) { WriteJson(resp, 404, OpenAiError("Expected :<action> in Gemini path.")); return; }
            string reqModel = Uri.UnescapeDataString(rest.Substring(0, colonIdx)).Trim();
            string action = rest.Substring(colonIdx + 1).Trim().ToLowerInvariant();

            var gReq = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (gReq == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON request body.")); return; }

            if (action == "counttokens")
            {
                int chars = JsonHelper.Serialize(gReq).Length;
                WriteJson(resp, 200, new Dictionary<string, object> { { "totalTokens", Math.Max(1, chars / 4) } });
                return;
            }
            if (action != "generatecontent" && action != "streamgeneratecontent")
            {
                WriteJson(resp, 404, OpenAiError("Unsupported Gemini action: " + action));
                return;
            }

            var msgs = new List<object>();
            var sysInst = JsonHelper.Dict(gReq, "systemInstruction") ?? JsonHelper.Dict(gReq, "system_instruction");
            if (sysInst != null)
            {
                string st = ExtractGeminiPartsText(JsonHelper.Arr(sysInst, "parts"));
                if (!string.IsNullOrWhiteSpace(st))
                    msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", st } });
            }
            var contents = JsonHelper.Arr(gReq, "contents");
            if (contents != null)
            {
                foreach (var cObj in contents)
                {
                    var cd = cObj as Dictionary<string, object>;
                    if (cd == null) continue;
                    string gRole = JsonHelper.Str(cd, "role", "user").ToLowerInvariant();
                    string oRole = (gRole == "model") ? "assistant" : "user";
                    var parts = JsonHelper.Arr(cd, "parts");
                    var oParts = new List<object>();
                    if (parts != null)
                    {
                        foreach (var pObj in parts)
                        {
                            var pd = pObj as Dictionary<string, object>;
                            if (pd == null) continue;
                            if (pd.ContainsKey("text") && pd["text"] != null)
                                oParts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", Convert.ToString(pd["text"]) } });
                            else if (pd.ContainsKey("inlineData") && pd["inlineData"] is Dictionary<string, object>)
                            {
                                var idd = (Dictionary<string, object>)pd["inlineData"];
                                string mt = JsonHelper.Str(idd, "mimeType", "image/png");
                                string dt = JsonHelper.Str(idd, "data", "");
                                if (!string.IsNullOrEmpty(dt))
                                    oParts.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", "data:" + mt + ";base64," + dt } } } });
                            }
                        }
                    }
                    msgs.Add(new Dictionary<string, object> { { "role", oRole }, { "content", oParts.ToArray() } });
                }
            }

            var oaiReq = new Dictionary<string, object>
            {
                { "model", string.IsNullOrEmpty(reqModel) ? "route/chat" : reqModel },
                { "messages", msgs.ToArray() }
            };
            if (!reqModel.StartsWith("route/", StringComparison.OrdinalIgnoreCase) && !reqModel.StartsWith("auto", StringComparison.OrdinalIgnoreCase))
                oaiReq["preferred_model"] = reqModel;

            int hStat; string resStr; string tId; string mdl; string sSlug; string dKind;
            bool ok = DispatchUnifiedRoute("chat", oaiReq, headers, out hStat, out resStr, out tId, out mdl, out sSlug, out dKind);
            if (!ok) { WriteJson(resp, hStat, JsonHelper.ParseDict(resStr ?? "{}") ?? OpenAiError("Gemini request failed.")); return; }

            var oaiDoc = JsonHelper.ParseDict(resStr);
            var chs = oaiDoc != null ? JsonHelper.Arr(oaiDoc, "choices") : null;
            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
            string outTxt = msg != null ? JsonHelper.Str(msg, "content", "") : "";

            var gemOut = new Dictionary<string, object>
            {
                { "candidates", new object[] {
                    new Dictionary<string, object> {
                        { "index", 0 },
                        { "content", new Dictionary<string, object> {
                            { "role", "model" },
                            { "parts", new object[] { new Dictionary<string, object> { { "text", outTxt ?? "" } } } }
                        }},
                        { "finishReason", "STOP" }
                    }
                }}
            };

            if (!string.IsNullOrEmpty(tId)) resp.Headers["X-Router-Tier"] = tId;
            if (action == "streamgeneratecontent" && rawUrl.IndexOf("alt=sse", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                resp.StatusCode = 200;
                resp.ContentType = "text/event-stream; charset=utf-8";
                byte[] sb = Encoding.UTF8.GetBytes("data: " + JsonHelper.Serialize(gemOut) + "\n\n");
                resp.ContentLength64 = sb.Length;
                resp.OutputStream.Write(sb, 0, sb.Length);
                resp.Close();
                return;
            }
            WriteJson(resp, 200, gemOut);
        }

        private static string ExtractGeminiPartsText(object[] parts)
        {
            if (parts == null) return "";
            var sb = new StringBuilder();
            foreach (var p in parts)
            {
                var d = p as Dictionary<string, object>;
                if (d != null && d.ContainsKey("text") && d["text"] != null) sb.Append(Convert.ToString(d["text"]));
            }
            return sb.ToString();
        }

        private static void HandleOllamaTags(HttpListenerResponse resp)
        {
            var cfg = GetConfigSnapshot();
            var models = new List<object>();
            models.Add(new Dictionary<string, object> { { "name", "route/coding" }, { "model", "route/coding" } });
            models.Add(new Dictionary<string, object> { { "name", "route/chat" }, { "model", "route/chat" } });
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in cfg.Tiers)
            {
                if (!t.Enabled || !IsKeyEnabled(cfg, t.KeyId) || !seen.Add(t.Model)) continue;
                models.Add(new Dictionary<string, object> { { "name", t.Model }, { "model", t.Model } });
            }
            WriteJson(resp, 200, new Dictionary<string, object> { { "models", models.ToArray() } });
        }

        private static void HandleOllamaChat(HttpListenerResponse resp, byte[] reqBytes, System.Collections.Specialized.NameValueCollection headers)
        {
            var olReq = JsonHelper.ParseDict(Encoding.UTF8.GetString(reqBytes));
            if (olReq == null) { WriteJson(resp, 400, OpenAiError("Invalid JSON request body.")); return; }
            string mdl = JsonHelper.Str(olReq, "model", "route/chat");
            var chatReq = new Dictionary<string, object>
            {
                { "model", mdl },
                { "messages", olReq.ContainsKey("messages") ? olReq["messages"] : new object[0] },
                { "stream", false }
            };
            string slug = mdl.StartsWith("route/", StringComparison.OrdinalIgnoreCase) ? mdl.Substring(6).Trim() : "chat";
            if (!mdl.StartsWith("route/", StringComparison.OrdinalIgnoreCase) && !mdl.StartsWith("auto", StringComparison.OrdinalIgnoreCase))
                chatReq["preferred_model"] = mdl;

            int hStat; string resStr; string tId; string usedMdl; string sSlug; string dKind;
            bool ok = DispatchUnifiedRoute(slug, chatReq, headers, out hStat, out resStr, out tId, out usedMdl, out sSlug, out dKind);
            if (!ok) { WriteJson(resp, hStat, JsonHelper.ParseDict(resStr ?? "{}") ?? OpenAiError("Ollama compat request failed.")); return; }

            var oaiDoc = JsonHelper.ParseDict(resStr);
            var chs = oaiDoc != null ? JsonHelper.Arr(oaiDoc, "choices") : null;
            var c0 = (chs != null && chs.Length > 0) ? chs[0] as Dictionary<string, object> : null;
            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
            string outTxt = msg != null ? JsonHelper.Str(msg, "content", "") : "";

            var olOut = new Dictionary<string, object>
            {
                { "model", string.IsNullOrEmpty(usedMdl) ? mdl : usedMdl },
                { "created_at", DateTime.UtcNow.ToString("o") },
                { "message", new Dictionary<string, object> { { "role", "assistant" }, { "content", outTxt ?? "" } } },
                { "done", true },
                { "done_reason", "stop" }
            };
            if (JsonHelper.Bool(olReq, "stream", true))
            {
                resp.StatusCode = 200;
                resp.ContentType = "application/x-ndjson; charset=utf-8";
                byte[] nb = Encoding.UTF8.GetBytes(JsonHelper.Serialize(olOut) + "\n");
                resp.ContentLength64 = nb.Length;
                resp.OutputStream.Write(nb, 0, nb.Length);
                resp.Close();
                return;
            }
            WriteJson(resp, 200, olOut);
        }

        private static object[] BuildMcpToolDefs(RouterConfig cfg)
        {
            var list = new List<object>();

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_list_endpoints" },
                { "description", "List all built-in and custom routing endpoints, slugs, supported modalities, latency stats, and health." },
                { "inputSchema", new Dictionary<string, object> { { "type", "object" }, { "properties", new Dictionary<string, object>() } } }
            });

            var commonChatProps = new Dictionary<string, object>
            {
                { "prompt", new Dictionary<string, object> { { "type", "string" }, { "description", "User prompt text (alternative to messages)." } } },
                { "system", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional system prompt." } } },
                { "messages", new Dictionary<string, object> { { "type", "array" }, { "description", "OpenAI-style message objects (supports multimodal image_url, input_audio, file/document parts)." } } },
                { "attachments", new Dictionary<string, object> { { "type", "array" }, { "description", "Optional attachments [{type:'image'|'document'|'audio'|'video', data, mime_type, url, filename}]." } } },
                { "complexity", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional task complexity tier: low | medium | high | xhigh (xhigh prefers thinking models)." } } },
                { "preferred_model", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional preferred model ID or club name; tries all keys serving it then falls back." } } }
            };

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_chat" },
                { "description", "Route a general conversational or multimodal chat request through the Chat list." },
                { "inputSchema", new Dictionary<string, object> { { "type", "object" }, { "properties", commonChatProps } } }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_coding" },
                { "description", "Route a coding, architecture, or debugging request through the Coding list (supports complexity, preferred_model, and image/document attachments)." },
                { "inputSchema", new Dictionary<string, object> { { "type", "object" }, { "properties", commonChatProps } } }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_embeddings" },
                { "description", "Generate embedding vectors using the Embeddings routing list." },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "input", new Dictionary<string, object> { { "type", "string" }, { "description", "Input text or array of strings to embed." } } },
                                { "preferred_model", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional preferred embeddings model." } } }
                            }
                        },
                        { "required", new[] { "input" } }
                    }
                }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_rerank" },
                { "description", "Rerank candidate documents against a search query using the Rerank routing list." },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "query", new Dictionary<string, object> { { "type", "string" }, { "description", "Search query to score documents against." } } },
                                { "documents", new Dictionary<string, object> { { "type", "array" }, { "description", "List of document strings to rerank." } } },
                                { "top_n", new Dictionary<string, object> { { "type", "integer" }, { "description", "Optional maximum number of top results to return." } } },
                                { "preferred_model", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional preferred rerank model." } } }
                            }
                        },
                        { "required", new[] { "query", "documents" } }
                    }
                }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_audio" },
                { "description", "Route an audio workload (task='tts' for speech synthesis or task='transcription' with audio_base64/audio_path for transcription)." },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "task", new Dictionary<string, object> { { "type", "string" }, { "description", "tts | transcription" } } },
                                { "input", new Dictionary<string, object> { { "type", "string" }, { "description", "Text to synthesize (when task='tts')." } } },
                                { "voice", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional voice name (when task='tts')." } } },
                                { "output_path", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional file path to save generated TTS audio." } } },
                                { "audio_base64", new Dictionary<string, object> { { "type", "string" }, { "description", "Base64 audio bytes (for transcription)." } } },
                                { "audio_path", new Dictionary<string, object> { { "type", "string" }, { "description", "Local file path to audio clip (for transcription)." } } },
                                { "filename", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional audio filename/extension (e.g. clip.wav)." } } },
                                { "preferred_model", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional preferred audio model." } } }
                            }
                        }
                    }
                }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_fusion" },
                { "description", "Fan out a prompt to k (2-5, default 3) distinct top models in parallel and synthesize the strongest combined response." },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "prompt", new Dictionary<string, object> { { "type", "string" }, { "description", "Prompt text to synthesize across models." } } },
                                { "system", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional system prompt." } } },
                                { "messages", new Dictionary<string, object> { { "type", "array" }, { "description", "Optional OpenAI messages array." } } },
                                { "k", new Dictionary<string, object> { { "type", "integer" }, { "description", "Number of parallel panel models (2-5, default 3)." } } },
                                { "endpoint", new Dictionary<string, object> { { "type", "string" }, { "description", "Base routing list to draw panel from (default 'coding')." } } }
                            }
                        }
                    }
                }
            });

            list.Add(new Dictionary<string, object>
            {
                { "name", "route_video" },
                { "description", "Generate video using models in the Video Generation list." },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" },
                        { "properties", new Dictionary<string, object>
                            {
                                { "prompt", new Dictionary<string, object> { { "type", "string" }, { "description", "Video generation prompt." } } },
                                { "aspect_ratio", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional aspect ratio (e.g. 16:9)." } } },
                                { "duration_sec", new Dictionary<string, object> { { "type", "integer" }, { "description", "Optional duration in seconds." } } },
                                { "preferred_model", new Dictionary<string, object> { { "type", "string" }, { "description", "Optional preferred video model." } } }
                            }
                        },
                        { "required", new[] { "prompt" } }
                    }
                }
            });

            var invokeProps = new Dictionary<string, object>(commonChatProps);
            invokeProps["endpoint"] = new Dictionary<string, object> { { "type", "string" }, { "description", "Target routing list slug (built-in or custom, e.g. 'roleplay-chatbot')." } };
            invokeProps["input"] = new Dictionary<string, object> { { "type", "string" }, { "description", "Optional text input for embeddings or TTS." } };
            invokeProps["audio_base64"] = new Dictionary<string, object> { { "type", "string" }, { "description", "Optional base64 audio payload." } };
            invokeProps["audio_path"] = new Dictionary<string, object> { { "type", "string" }, { "description", "Optional audio file path." } };
            list.Add(new Dictionary<string, object>
            {
                { "name", "route_invoke" },
                { "description", "Invoke ANY built-in or custom routing list by slug (works immediately even for newly added custom lists)." },
                { "inputSchema", new Dictionary<string, object> { { "type", "object" }, { "properties", invokeProps }, { "required", new[] { "endpoint" } } } }
            });

            if (cfg != null && cfg.RoutingLists != null)
            {
                foreach (var rl in cfg.RoutingLists)
                {
                    if (rl.IsBuiltin) continue;
                    string tName = "route_" + rl.Slug.Replace('-', '_');
                    list.Add(new Dictionary<string, object>
                    {
                        { "name", tName },
                        { "description", "Custom routing list '" + rl.Name + "' (slug: " + rl.Slug + ")." + (string.IsNullOrEmpty(rl.Description) ? "" : (" " + rl.Description)) },
                        { "inputSchema", new Dictionary<string, object> { { "type", "object" }, { "properties", commonChatProps } } }
                    });
                }
            }

            return list.ToArray();
        }

        private static void HandleHttpMcp(HttpListenerResponse resp, byte[] reqBytes)
        {
            string raw = Encoding.UTF8.GetString(reqBytes);
            var req = JsonHelper.ParseDict(raw);
            if (req == null)
            {
                WriteJson(resp, 400, new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "error", new Dictionary<string, object> { { "code", -32700 }, { "message", "Parse error" } } } });
                return;
            }
            object id = req.ContainsKey("id") ? req["id"] : null;
            string method = JsonHelper.Str(req, "method", "");
            var prms = JsonHelper.Dict(req, "params") ?? new Dictionary<string, object>();

            if (method == "notifications/initialized" || method == "notifications/cancelled")
            {
                resp.StatusCode = 202;
                resp.Close();
                return;
            }

            object resultObj = null;
            if (method == "initialize")
            {
                resultObj = new Dictionary<string, object>
                {
                    { "protocolVersion", "2024-11-05" },
                    { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object> { { "listChanged", true } } } } },
                    { "serverInfo", new Dictionary<string, object> { { "name", "portable-cloud-router" }, { "version", "1.0.0" } } }
                };
            }
            else if (method == "ping")
            {
                resultObj = new Dictionary<string, object>();
            }
            else if (method == "tools/list")
            {
                resultObj = new Dictionary<string, object> { { "tools", BuildMcpToolDefs(GetConfigSnapshot()) } };
            }
            else if (method == "tools/call")
            {
                string toolName = JsonHelper.Str(prms, "name", "");
                var args = JsonHelper.Dict(prms, "arguments") ?? new Dictionary<string, object>();
                if (toolName == "route_list_endpoints")
                {
                    resultObj = McpTextResult(JsonHelper.Serialize(BuildRoutingEndpointsPayload()), false);
                }
                else
                {
                    string slug = "";
                    if (toolName == "route_chat") slug = "chat";
                    else if (toolName == "route_coding") slug = "coding";
                    else if (toolName == "route_embeddings") slug = "embeddings";
                    else if (toolName == "route_rerank") slug = "rerank";
                    else if (toolName == "route_audio") slug = "audio";
                    else if (toolName == "route_tts") slug = "tts";
                    else if (toolName == "route_transcription") slug = "transcription";
                    else if (toolName == "route_video") slug = "video";
                    else if (toolName == "route_fusion") slug = "fusion";
                    else if (toolName == "route_invoke") slug = JsonHelper.Str(args, "endpoint", "");
                    else if (toolName.StartsWith("route_", StringComparison.OrdinalIgnoreCase))
                    {
                        string cand = toolName.Substring(6);
                        var snap = GetConfigSnapshot();
                        foreach (var rl in snap.RoutingLists)
                        {
                            if (string.Equals(rl.Slug, cand, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(rl.Slug.Replace('-', '_'), cand, StringComparison.OrdinalIgnoreCase))
                            {
                                slug = rl.Slug;
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(slug)) slug = cand;
                    }

                    if (string.IsNullOrWhiteSpace(slug))
                    {
                        resultObj = McpTextResult(JsonHelper.Serialize(OpenAiError("Unknown MCP routing tool: " + toolName)), true);
                    }
                    else
                    {
                        int hStat; string rStr; string sTier; string sMod; string sSlug; string dKind;
                        bool ok = DispatchUnifiedRoute(slug, args, null, out hStat, out rStr, out sTier, out sMod, out sSlug, out dKind);
                        resultObj = McpTextResult(rStr ?? "{}", !ok);
                    }
                }
            }
            else
            {
                WriteJson(resp, 200, new Dictionary<string, object>
                {
                    { "jsonrpc", "2.0" },
                    { "id", id },
                    { "error", new Dictionary<string, object> { { "code", -32601 }, { "message", "Method not found: " + method } } }
                });
                return;
            }

            WriteJson(resp, 200, new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "result", resultObj }
            });
        }

        private static Dictionary<string, object> McpTextResult(string text, bool isError)
        {
            return new Dictionary<string, object>
            {
                { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", text ?? "" } } } },
                { "isError", isError }
            };
        }

        private static bool ExecuteEmbeddingsTier(TierConfig tier, Dictionary<string, object> reqJson, int timeoutSec, out int status, out string respJsonStr, out string err)
        {
            status = 0;
            respJsonStr = null;
            err = "";

            if (string.Equals(tier.Dialect, "gemini", StringComparison.OrdinalIgnoreCase))
            {
                object inputObj = null;
                if (reqJson != null) reqJson.TryGetValue("input", out inputObj);
                string textInput = "";
                if (inputObj is string) textInput = (string)inputObj;
                else if (inputObj is object[])
                {
                    var arr = (object[])inputObj;
                    if (arr.Length > 0 && arr[0] != null) textInput = arr[0].ToString();
                }
                else if (inputObj is ArrayList)
                {
                    var al = (ArrayList)inputObj;
                    if (al.Count > 0 && al[0] != null) textInput = al[0].ToString();
                }
                else if (inputObj != null) textInput = inputObj.ToString();

                string b = (tier.BaseUrl ?? "").TrimEnd('/');
                if (!b.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase) && !b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
                    b = b + "/v1beta";
                string modelPath = tier.Model.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? tier.Model : ("models/" + tier.Model);
                string url = b + "/" + modelPath + ":embedContent?key=" + Uri.EscapeDataString(tier.ApiKey ?? "");

                var gemBody = new Dictionary<string, object>
                {
                    { "model", modelPath },
                    { "content", new Dictionary<string, object>
                        {
                            { "parts", new object[] { new Dictionary<string, object> { { "text", textInput } } } }
                        }
                    }
                };
                byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(gemBody));
                var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);
                try
                {
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        status = (int)resp.StatusCode;
                        string raw = sr.ReadToEnd();
                        var doc = JsonHelper.ParseDict(raw);
                        var emb = doc != null ? JsonHelper.Dict(doc, "embedding") : null;
                        var vals = emb != null ? JsonHelper.Arr(emb, "values") : null;
                        if (vals == null)
                        {
                            err = "Invalid Gemini embedContent response: " + (raw.Length > 180 ? raw.Substring(0, 180) : raw);
                            return false;
                        }
                        var norm = new Dictionary<string, object>
                        {
                            { "object", "list" },
                            { "model", tier.Model },
                            { "data", new object[]
                                {
                                    new Dictionary<string, object>
                                    {
                                        { "object", "embedding" },
                                        { "index", 0 },
                                        { "embedding", vals }
                                    }
                                }
                            }
                        };
                        respJsonStr = JsonHelper.Serialize(norm);
                        return true;
                    }
                }
                catch (WebException wex)
                {
                    ReadWebException(wex, out status, out err);
                    return false;
                }
            }

            string baseU = (tier.BaseUrl ?? "").TrimEnd('/');
            string openAiUrl = baseU.EndsWith("/embeddings", StringComparison.OrdinalIgnoreCase) ? baseU : (baseU + "/embeddings");
            var bodyOut = new Dictionary<string, object>();
            if (reqJson != null)
            {
                foreach (var kv in reqJson) bodyOut[kv.Key] = kv.Value;
            }
            bodyOut["model"] = tier.Model;

            byte[] openAiPayload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(bodyOut));
            var openAiReq = BuildHttpRequest(openAiUrl, "POST", tier, openAiPayload, timeoutSec);
            try
            {
                using (var resp = (HttpWebResponse)openAiReq.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    respJsonStr = sr.ReadToEnd();
                    return status >= 200 && status < 300 && !string.IsNullOrEmpty(respJsonStr);
                }
            }
            catch (WebException wex)
            {
                ReadWebException(wex, out status, out err);
                return false;
            }
        }

        private static string ResolveRerankUrl(TierConfig tier)
        {
            string b = (tier.BaseUrl ?? "").TrimEnd('/');
            if (b.EndsWith("/rerank", StringComparison.OrdinalIgnoreCase)) return b;
            // Cohere OpenAI-compat URL ends in /compatibility/v1, whereas Cohere's native Rerank endpoint sits at /v2/rerank.
            if (b.EndsWith("/compatibility/v1", StringComparison.OrdinalIgnoreCase))
                return b.Substring(0, b.Length - "/compatibility/v1".Length) + "/v2/rerank";
            if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                b = b.Substring(0, b.Length - "/chat/completions".Length);
            else if (b.EndsWith("/embeddings", StringComparison.OrdinalIgnoreCase))
                b = b.Substring(0, b.Length - "/embeddings".Length);
            return b + "/rerank";
        }

        private static bool ExecuteRerankTier(TierConfig tier, Dictionary<string, object> reqJson, int timeoutSec, out int status, out string respJsonStr, out string err)
        {
            status = 0;
            respJsonStr = null;
            err = "";

            var bodyOut = new Dictionary<string, object>();
            if (reqJson != null)
            {
                foreach (var kv in reqJson)
                {
                    string kl = (kv.Key ?? "").ToLowerInvariant();
                    if (kl == "preferred_model" || kl == "complexity" || kl == "task" || kl == "request_type" || kl == "endpoint") continue;
                    bodyOut[kv.Key] = kv.Value;
                }
            }
            bodyOut["model"] = tier.Model;

            string url = ResolveRerankUrl(tier);
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(bodyOut));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);
            req.Accept = "application/json";
            req.KeepAlive = false;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    respJsonStr = sr.ReadToEnd();
                    return status >= 200 && status < 300 && !string.IsNullOrEmpty(respJsonStr);
                }
            }
            catch (WebException wex)
            {
                ReadWebException(wex, out status, out err);
                return false;
            }
        }

        private static Dictionary<string, object> TestRerankLive(TierConfig tier)
        {
            var sw = Stopwatch.StartNew();
            var probeReq = new Dictionary<string, object>
            {
                { "model", tier.Model },
                { "query", "cloud router search" },
                { "documents", new object[] { "cloud router handles multi-provider failover", "bananas and apples" } },
                { "top_n", 1 }
            };
            int status = 0;
            string respStr = null;
            string err = "";
            bool ok = false;
            try
            {
                ok = ExecuteRerankTier(tier, probeReq, 30, out status, out respStr, out err);
            }
            catch (Exception ex)
            {
                err = ex.Message;
                if (status == 0) status = 502;
            }
            sw.Stop();

            string replyPreview = "";
            if (ok && !string.IsNullOrEmpty(respStr))
            {
                var doc = JsonHelper.ParseDict(respStr);
                var results = doc != null ? JsonHelper.Arr(doc, "results") : null;
                replyPreview = results != null ? ("Rerank OK (" + results.Length + " result)") : "Rerank OK";
            }

            if (!ok && (status == 404 || status == 410))
            {
                string aliasHint = SuggestDeprecatedAlias(tier.Model);
                if (!string.IsNullOrEmpty(aliasHint) && (err ?? "").IndexOf(aliasHint, StringComparison.OrdinalIgnoreCase) < 0)
                    err = (err ?? "").Trim() + " (Suggested replacement: " + aliasHint + ")";
            }

            return new Dictionary<string, object>
            {
                { "ok", ok },
                { "status", status },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "reply", replyPreview },
                { "error", err }
            };
        }

        private static Dictionary<string, object> TestEmbeddingsLive(TierConfig tier)
        {
            var sw = Stopwatch.StartNew();
            var probeReq = new Dictionary<string, object>
            {
                { "model", tier.Model },
                { "input", "Embedding connection test." }
            };
            int status = 0;
            string respStr = null;
            string err = "";
            bool ok = false;
            try
            {
                ok = ExecuteEmbeddingsTier(tier, probeReq, 30, out status, out respStr, out err);
            }
            catch (Exception ex)
            {
                err = ex.Message;
                if (status == 0) status = 502;
            }
            sw.Stop();

            string replyPreview = "";
            if (ok && !string.IsNullOrEmpty(respStr))
            {
                var doc = JsonHelper.ParseDict(respStr);
                var data = doc != null ? JsonHelper.Arr(doc, "data") : null;
                int dims = 0;
                if (data != null && data.Length > 0)
                {
                    var item = data[0] as Dictionary<string, object>;
                    var vec = item != null ? JsonHelper.Arr(item, "embedding") : null;
                    if (vec != null) dims = vec.Length;
                }
                replyPreview = dims > 0 ? ("Embeddings OK (" + dims + " dims)") : "Embeddings OK";
            }

            if (!ok && (status == 404 || status == 410))
            {
                string aliasHint = SuggestDeprecatedAlias(tier.Model);
                if (!string.IsNullOrEmpty(aliasHint) && (err ?? "").IndexOf(aliasHint, StringComparison.OrdinalIgnoreCase) < 0)
                    err = (err ?? "").Trim() + " (Suggested replacement: " + aliasHint + ")";
            }

            return new Dictionary<string, object>
            {
                { "ok", ok },
                { "status", status },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "reply", replyPreview },
                { "error", err }
            };
        }

        private static Dictionary<string, object> TestTierLive(TierConfig tier)
        {
            long routeId = BeginActiveRoute(tier, "test");
            try
            {
                return TestTierLiveInner(tier);
            }
            finally
            {
                EndActiveRoute(routeId);
            }
        }

        private static Dictionary<string, object> TestTierLiveInner(TierConfig tier)
        {
            if (string.Equals(tier.ModelType, "rerank", StringComparison.OrdinalIgnoreCase) ||
                (tier.Suitability != null && tier.Suitability.Contains("rerank")))
            {
                return TestRerankLive(tier);
            }
            if (string.Equals(tier.ModelType, "embeddings", StringComparison.OrdinalIgnoreCase))
            {
                return TestEmbeddingsLive(tier);
            }
            if (string.Equals(tier.ModelType, "audio", StringComparison.OrdinalIgnoreCase))
            {
                bool inAudio = tier.InputModalities != null && tier.InputModalities.Contains("audio");
                bool outAudio = tier.OutputModalities != null && tier.OutputModalities.Contains("audio");
                if (outAudio && !inAudio) return TestTtsLive(tier);
                if (inAudio) return TestSttLive(tier);
                return TestTtsLive(tier);
            }

            var sw = Stopwatch.StartNew();
            var probeReq = new Dictionary<string, object>
            {
                { "model", tier.Model },
                { "stream", false },
                { "max_tokens", 24 },
                { "temperature", 0.1 },
                { "messages", new object[] {
                    new Dictionary<string, object> { { "role", "user" }, { "content", "Reply with exactly: OK" } }
                }}
            };

            int status = 0;
            string respStr = null;
            string err = "";
            bool ok = false;
            try
            {
                ok = ExecuteNonStreamingTier(tier, probeReq, 30, tier.Model, out status, out respStr, out err);
            }
            catch (Exception ex)
            {
                err = ex.Message;
                if (status == 0) status = 502;
            }
            sw.Stop();

            string replyPreview = "";
            if (ok && !string.IsNullOrEmpty(respStr))
            {
                var doc = JsonHelper.ParseDict(respStr);
                var choices = doc != null ? JsonHelper.Arr(doc, "choices") : null;
                if (choices != null && choices.Length > 0)
                {
                    var ch = choices[0] as Dictionary<string, object>;
                    var msg = ch != null ? JsonHelper.Dict(ch, "message") : null;
                    if (msg != null) replyPreview = JsonHelper.Str(msg, "content", "");
                }
            }

            if (!ok && (status == 404 || status == 410))
            {
                string aliasHint = SuggestDeprecatedAlias(tier.Model);
                if (!string.IsNullOrEmpty(aliasHint) && (err ?? "").IndexOf(aliasHint, StringComparison.OrdinalIgnoreCase) < 0)
                    err = (err ?? "").Trim() + " (Suggested replacement: " + aliasHint + ")";
            }

            return new Dictionary<string, object>
            {
                { "ok", ok },
                { "status", status },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "reply", replyPreview },
                { "error", err }
            };
        }

        private static byte[] BuildTestWavBytes()
        {
            // Valid 0.5-second 16kHz 16-bit mono PCM WAV (16,000 bytes of 440Hz soft sine tone + 44-byte RIFF header)
            int sampleRate = 16000;
            int numSamples = sampleRate / 2;
            int dataSize = numSamples * 2;
            using (var ms = new MemoryStream(44 + dataSize))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataSize);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataSize);
                for (int i = 0; i < numSamples; i++)
                {
                    short sample = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / sampleRate) * 4000.0);
                    bw.Write(sample);
                }
                return ms.ToArray();
            }
        }

        private static Dictionary<string, object> TestTtsLive(TierConfig tier)
        {
            var sw = Stopwatch.StartNew();
            int status; byte[] data; string mimeType; string err;
            var probe = new Dictionary<string, object> { { "input", "Audio connection test." }, { "voice", "alloy" }, { "response_format", "mp3" } };
            bool ok = ExecuteTtsBytes(tier, probe, 30, out status, out data, out mimeType, out err);
            sw.Stop();
            string reply = (ok && data != null) ? ("TTS OK (" + data.Length + " bytes, " + (mimeType ?? "audio") + ")") : "";
            return new Dictionary<string, object>
            {
                { "ok", ok },
                { "status", status },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "reply", reply },
                { "error", err }
            };
        }

        private static Dictionary<string, object> TestSttLive(TierConfig tier)
        {
            var sw = Stopwatch.StartNew();
            int status; string raw; string err;
            byte[] wav = BuildTestWavBytes();
            bool ok = ExecuteSttBytes(tier, wav, "test.wav", "", "", 30, out status, out raw, out err);
            sw.Stop();
            string reply = "";
            if (ok && raw != null)
            {
                var doc = JsonHelper.ParseDict(raw);
                string txt = doc != null ? JsonHelper.Str(doc, "text", raw) : raw;
                if (txt.Length > 120) txt = txt.Substring(0, 120);
                reply = "Transcription OK" + (string.IsNullOrWhiteSpace(txt) ? " (empty transcript)" : ": \"" + txt.Trim() + "\"");
            }
            return new Dictionary<string, object>
            {
                { "ok", ok },
                { "status", status },
                { "latency_ms", sw.ElapsedMilliseconds },
                { "reply", reply },
                { "error", err }
            };
        }

        private static string GetLearnedCapKey(TierConfig tier)
        {
            if (tier == null) return "";
            string p = (tier.Provider ?? "").Trim().ToLowerInvariant();
            string m = (tier.Model ?? "").Trim().ToLowerInvariant();
            string k = (tier.KeyId ?? "").Trim().ToLowerInvariant();
            return string.IsNullOrEmpty(k) ? (p + "::" + m) : (p + "::" + m + "::" + k);
        }

        private static Dictionary<string, object> SanitizeToolSchemaDict(Dictionary<string, object> src, bool forGemini, int depth)
        {
            if (src == null || depth > 24) return new Dictionary<string, object>();
            var dst = new Dictionary<string, object>();
            foreach (var kv in src)
            {
                string k = kv.Key;
                if (kv.Value == null) continue;
                if (forGemini && (k == "$schema" || k == "additionalProperties" || k == "exclusiveMinimum" || k == "exclusiveMaximum" || k == "const" || k == "default" || k == "nullable"))
                    continue;
                if (k == "enum")
                {
                    var rawEnum = kv.Value as object[];
                    if (rawEnum == null && kv.Value is ArrayList) rawEnum = ((ArrayList)kv.Value).ToArray();
                    if (rawEnum != null)
                    {
                        var cleanEnum = new List<object>();
                        foreach (var item in rawEnum) if (item != null) cleanEnum.Add(item);
                        dst[k] = cleanEnum.ToArray();
                    }
                    continue;
                }
                if (k == "items")
                {
                    if (kv.Value is Dictionary<string, object>)
                        dst[k] = SanitizeToolSchemaDict((Dictionary<string, object>)kv.Value, forGemini, depth + 1);
                    else
                    {
                        var arr = kv.Value as object[];
                        if (arr == null && kv.Value is ArrayList) arr = ((ArrayList)kv.Value).ToArray();
                        if (arr != null)
                        {
                            Dictionary<string, object> firstObj = null;
                            foreach (var it in arr) if (it is Dictionary<string, object>) { firstObj = (Dictionary<string, object>)it; break; }
                            dst[k] = firstObj != null ? SanitizeToolSchemaDict(firstObj, forGemini, depth + 1) : new Dictionary<string, object> { { "type", "string" } };
                        }
                    }
                    continue;
                }
                if (kv.Value is Dictionary<string, object>)
                {
                    dst[k] = SanitizeToolSchemaDict((Dictionary<string, object>)kv.Value, forGemini, depth + 1);
                }
                else if (kv.Value is object[] || kv.Value is ArrayList)
                {
                    var arr = kv.Value is object[] ? (object[])kv.Value : ((ArrayList)kv.Value).ToArray();
                    var newList = new List<object>(arr.Length);
                    for (int i = 0; i < arr.Length; i++)
                    {
                        if (arr[i] is Dictionary<string, object>)
                            newList.Add(SanitizeToolSchemaDict((Dictionary<string, object>)arr[i], forGemini, depth + 1));
                        else if (arr[i] != null)
                            newList.Add(arr[i]);
                    }
                    dst[k] = newList.ToArray();
                }
                else
                {
                    dst[k] = kv.Value;
                }
            }
            if (dst.ContainsKey("required") && dst.ContainsKey("properties") && dst["properties"] is Dictionary<string, object>)
            {
                var props = (Dictionary<string, object>)dst["properties"];
                var reqArr = dst["required"] as object[];
                if (reqArr != null)
                {
                    var validReq = new List<object>();
                    foreach (var r in reqArr)
                    {
                        string rs = r != null ? Convert.ToString(r) : "";
                        if (!string.IsNullOrEmpty(rs) && props.ContainsKey(rs)) validReq.Add(rs);
                    }
                    if (validReq.Count > 0) dst["required"] = validReq.ToArray();
                    else dst.Remove("required");
                }
            }
            if (!forGemini && !dst.ContainsKey("additionalProperties"))
            {
                string typeStr = JsonHelper.Str(dst, "type", "").ToLowerInvariant();
                if (typeStr == "object" || dst.ContainsKey("properties"))
                {
                    var props = dst.ContainsKey("properties") ? dst["properties"] as Dictionary<string, object> : null;
                    if (props == null || props.Count == 0)
                    {
                        if (props == null) dst["properties"] = new Dictionary<string, object>();
                        dst["additionalProperties"] = true;
                    }
                }
            }
            return dst;
        }

        private static Dictionary<string, object> SanitizeOpenAiToolsInRequest(Dictionary<string, object> req, bool forGemini)
        {
            if (req == null) return req;
            var tools = JsonHelper.Arr(req, "tools");
            if (tools == null || tools.Length == 0) return req;
            var copy = new Dictionary<string, object>(req);
            var cleanTools = new List<object>(tools.Length);
            foreach (var tObj in tools)
            {
                var td = tObj as Dictionary<string, object>;
                if (td == null) continue;
                var fn = JsonHelper.Dict(td, "function");
                if (fn == null) { cleanTools.Add(td); continue; }
                var fnCopy = new Dictionary<string, object>(fn);
                var rawP = JsonHelper.Dict(fn, "parameters");
                if (rawP != null)
                    fnCopy["parameters"] = SanitizeToolSchemaDict(rawP, forGemini, 0);
                var tdCopy = new Dictionary<string, object>(td);
                tdCopy["function"] = fnCopy;
                cleanTools.Add(tdCopy);
            }
            copy["tools"] = cleanTools.ToArray();
            return copy;
        }

        private static Dictionary<string, object> CloneWithLearnedCaps(TierConfig tier, Dictionary<string, object> srcReq, out TierConfig effectiveTier)
        {
            effectiveTier = tier;
            if (srcReq == null) return new Dictionary<string, object>();
            var copy = new Dictionary<string, object>(srcReq);
            LearnedModelCap cap = null;
            string capKey = GetLearnedCapKey(tier);
            if (!string.IsNullOrEmpty(capKey))
            {
                lock (_metricsLock) { _learnedCaps.TryGetValue(capKey, out cap); }
            }
            if (cap == null) return copy;

            if (cap.MaxTokensCap >= 128)
            {
                int curMax = JsonHelper.Int(copy, "max_tokens", 0);
                if (curMax > cap.MaxTokensCap) copy["max_tokens"] = cap.MaxTokensCap;
                int curMc = JsonHelper.Int(copy, "max_completion_tokens", 0);
                if (curMc > cap.MaxTokensCap) copy["max_completion_tokens"] = cap.MaxTokensCap;
                if (tier.OutputLimit > cap.MaxTokensCap)
                {
                    effectiveTier = CloneTierShallow(tier);
                    effectiveTier.OutputLimit = cap.MaxTokensCap;
                }
            }
            if (cap.ThinkingBudgetCap < 0 || cap.StripFields.Contains("thinking"))
            {
                copy.Remove("thinking");
                if (effectiveTier.ThinkingEnabled)
                {
                    if (effectiveTier == tier) effectiveTier = CloneTierShallow(tier);
                    effectiveTier.ThinkingEnabled = false;
                    effectiveTier.ThinkingBudget = 0;
                }
            }
            else if (cap.ThinkingBudgetCap > 0 && effectiveTier.ThinkingBudget > cap.ThinkingBudgetCap)
            {
                if (effectiveTier == tier) effectiveTier = CloneTierShallow(tier);
                effectiveTier.ThinkingBudget = cap.ThinkingBudgetCap;
            }
            foreach (string field in cap.StripFields)
            {
                if (string.Equals(field, "reasoning_effort", StringComparison.OrdinalIgnoreCase))
                {
                    copy.Remove("reasoning_effort");
                    if (!string.IsNullOrEmpty(effectiveTier.ReasoningEffort))
                    {
                        if (effectiveTier == tier) effectiveTier = CloneTierShallow(tier);
                        effectiveTier.ReasoningEffort = "";
                    }
                }
                else if (string.Equals(field, "stream_options", StringComparison.OrdinalIgnoreCase))
                {
                    copy["_strip_stream_options"] = true;
                    copy.Remove("stream_options");
                }
                else
                {
                    copy.Remove(field);
                }
            }
            return copy;
        }

        private static TierConfig CloneTierShallow(TierConfig src)
        {
            return new TierConfig
            {
                Id = src.Id, KeyId = src.KeyId, KeyLabel = src.KeyLabel, GroupName = src.GroupName,
                ModelType = src.ModelType, Name = src.Name, Provider = src.Provider, Dialect = src.Dialect,
                BaseUrl = src.BaseUrl, ApiKey = src.ApiKey, Model = src.Model, ApiVersion = src.ApiVersion,
                Enabled = src.Enabled, ContextLimit = src.ContextLimit, OutputLimit = src.OutputLimit,
                ThinkingEnabled = src.ThinkingEnabled, ThinkingBudget = src.ThinkingBudget,
                ReasoningEffort = src.ReasoningEffort, UseMaxCompletionTokens = src.UseMaxCompletionTokens,
                CustomHeadersJson = src.CustomHeadersJson, ExtraBodyJson = src.ExtraBodyJson,
                InputModalities = src.InputModalities, OutputModalities = src.OutputModalities, Suitability = src.Suitability
            };
        }

        private static bool TryLearnAndPatchFrom400(TierConfig tier, Dictionary<string, object> workReq, int status, string errMsg, out string healDetail)
        {
            healDetail = "";
            if ((status != 400 && status != 422) || tier == null || string.IsNullOrWhiteSpace(errMsg)) return false;
            string low = errMsg.ToLowerInvariant().Replace("\\u003c", "<").Replace("\\u003d", "=");
            string capKey = GetLearnedCapKey(tier);
            bool patched = false;

            LearnedModelCap rec = null;
            lock (_metricsLock)
            {
                if (!string.IsNullOrEmpty(capKey)) _learnedCaps.TryGetValue(capKey, out rec);
            }
            var newCap = rec ?? new LearnedModelCap();

            // 1. max_tokens / maxOutputTokens ceiling learning
            if ((low.Contains("max_tokens") || low.Contains("max_completion_tokens") || low.Contains("maxoutputtokens")) && !low.Contains("budget_tokens"))
            {
                int ceil = 0;
                var mLe = Regex.Match(low, @"(?:expected a value|must be|should be|value|max_tokens|max_completion_tokens|maxoutputtokens)?\s*<=\s*(\d+)|(?:less than or equal to|at most|no more than|cannot exceed|exceeds(?: the)? maximum(?: of)?)\s*[:=]?\s*(\d+)|maximum(?:\s+value|\s+allowed|\s+is|\s+of)?\s*[:=]?\s*(\d+)", RegexOptions.IgnoreCase);
                var mLt = Regex.Match(low, @"(?:expected a value|must be|should be|value)?\s*<\s*(\d+)", RegexOptions.IgnoreCase);
                if (mLe.Success)
                {
                    for (int g = 1; g < mLe.Groups.Count; g++)
                    {
                        int v;
                        if (mLe.Groups[g].Success && int.TryParse(mLe.Groups[g].Value, out v) && v >= 128) { ceil = v; break; }
                    }
                }
                else if (mLt.Success)
                {
                    for (int g = 1; g < mLt.Groups.Count; g++)
                    {
                        int v;
                        if (mLt.Groups[g].Success && int.TryParse(mLt.Groups[g].Value, out v) && v > 128) { ceil = v - 1; break; }
                    }
                }
                if (ceil >= 128 && (newCap.MaxTokensCap == 0 || ceil < newCap.MaxTokensCap))
                {
                    newCap.MaxTokensCap = ceil;
                    workReq["max_tokens"] = ceil;
                    if (workReq.ContainsKey("max_completion_tokens")) workReq["max_completion_tokens"] = ceil;
                    healDetail = "Clamped max_tokens<=" + ceil;
                    patched = true;
                }
            }

            // 2. Unsupported or invalid optional fields
            if (!patched)
            {
                bool looksParamRejection = low.Contains("unsupported") || low.Contains("unknown") || low.Contains("unrecognized") ||
                    low.Contains("extra inputs") || low.Contains("extra_forbidden") || low.Contains("not allowed") ||
                    low.Contains("does not support") || low.Contains("invalid") || low.Contains("not permitted");
                if (looksParamRejection)
                {
                    string[] candidates = new[] { "reasoning_effort", "parallel_tool_calls", "stream_options", "thinking", "top_p", "temperature", "response_format" };
                    foreach (string f in candidates)
                    {
                        if (low.Contains(f) && !newCap.StripFields.Contains(f))
                        {
                            newCap.StripFields.Add(f);
                            if (f == "thinking") newCap.ThinkingBudgetCap = -1;
                            healDetail = "Stripped unsupported param '" + f + "'";
                            patched = true;
                            break;
                        }
                    }
                }
            }

            if (patched && !string.IsNullOrEmpty(capKey))
            {
                newCap.LastReason = healDetail;
                newCap.UpdatedUtc = DateTime.UtcNow.ToString("o");
                lock (_metricsLock)
                {
                    _learnedCaps[capKey] = newCap;
                    SaveMetricsLocked();
                }
                RecordEvent("self_heal", tier.Id, tier.Name, healDetail + " after HTTP " + status, status);
            }
            return patched;
        }

        private static Dictionary<string, Dictionary<string, string>> BuildToolSchemaMap(Dictionary<string, object> oaiReq)
        {
            var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var tools = oaiReq != null ? JsonHelper.Arr(oaiReq, "tools") : null;
            if (tools == null) return map;
            foreach (var tObj in tools)
            {
                var td = tObj as Dictionary<string, object>;
                var fn = td != null ? JsonHelper.Dict(td, "function") : null;
                if (fn == null) continue;
                string name = JsonHelper.Str(fn, "name", "").Trim();
                if (string.IsNullOrEmpty(name)) continue;
                var propTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var parms = JsonHelper.Dict(fn, "parameters");
                var props = parms != null ? JsonHelper.Dict(parms, "properties") : null;
                if (props != null)
                {
                    foreach (var kv in props)
                    {
                        var pd = kv.Value as Dictionary<string, object>;
                        if (pd != null) propTypes[kv.Key] = JsonHelper.Str(pd, "type", "").Trim().ToLowerInvariant();
                    }
                }
                map[name] = propTypes;
            }
            return map;
        }

        private static string RepairToolArgumentsJson(string rawArgs, Dictionary<string, string> propTypes)
        {
            if (string.IsNullOrWhiteSpace(rawArgs)) return "{}";
            object parsed = JsonHelper.TryParseAny(rawArgs);
            if (parsed is string)
            {
                object inner = JsonHelper.TryParseAny((string)parsed);
                if (inner != null) parsed = inner;
            }
            var dict = parsed as Dictionary<string, object>;
            if (dict == null) return rawArgs;

            if (propTypes != null && propTypes.Count > 0)
            {
                var keys = new List<string>(dict.Keys);
                foreach (string k in keys)
                {
                    string expected;
                    if (!propTypes.TryGetValue(k, out expected)) continue;
                    object val = dict[k];
                    if (val is string && (expected == "object" || expected == "array"))
                    {
                        string sv = ((string)val).Trim();
                        if ((sv.StartsWith("{") && sv.EndsWith("}")) || (sv.StartsWith("[") && sv.EndsWith("]")))
                        {
                            object nested = JsonHelper.TryParseAny(sv);
                            if (nested != null) dict[k] = nested;
                        }
                    }
                }
            }
            return JsonHelper.Serialize(dict);
        }

        private static Dictionary<string, object> MakeOpenAiToolCall(string name, object argsObj, Dictionary<string, Dictionary<string, string>> schemas)
        {
            string argsRaw = argsObj is string ? (string)argsObj : JsonHelper.Serialize(argsObj ?? new Dictionary<string, object>());
            Dictionary<string, string> pt = null;
            if (schemas != null) schemas.TryGetValue(name, out pt);
            return new Dictionary<string, object>
            {
                { "id", "call_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                { "type", "function" },
                { "function", new Dictionary<string, object>
                {
                    { "name", name },
                    { "arguments", RepairToolArgumentsJson(argsRaw, pt) }
                }}
            };
        }

        private static bool TryRescueInlineToolCalls(string text, Dictionary<string, Dictionary<string, string>> schemas, out List<Dictionary<string, object>> rescued, out string cleanedText)
        {
            rescued = new List<Dictionary<string, object>>();
            cleanedText = text ?? "";
            if (string.IsNullOrWhiteSpace(text) || schemas == null || schemas.Count == 0) return false;

            string work = text;
            var mKimi = Regex.Matches(work, @"<\|tool_call_begin\|>\s*(?:functions\.)?([A-Za-z0-9_.\-]+)(?::\d+)?\s*<\|tool_call_argument_begin\|>\s*(\{[\s\S]*?\})\s*<\|tool_call_end\|>", RegexOptions.Singleline);
            if (mKimi.Count > 0)
            {
                foreach (Match m in mKimi)
                {
                    string nm = m.Groups[1].Value.Trim();
                    if (schemas.ContainsKey(nm)) rescued.Add(MakeOpenAiToolCall(nm, m.Groups[2].Value.Trim(), schemas));
                }
                if (rescued.Count > 0) { cleanedText = Regex.Replace(work, @"<\|tool_calls_section_begin\|>[\s\S]*?<\|tool_calls_section_end\|>", "").Trim(); return true; }
            }

            var mLlama = Regex.Matches(work, @"<function=([A-Za-z0-9_.\-]+)\s*>?(\{[\s\S]*?\})\s*</function>", RegexOptions.Singleline);
            if (mLlama.Count > 0)
            {
                foreach (Match m in mLlama)
                {
                    string nm = m.Groups[1].Value.Trim();
                    if (schemas.ContainsKey(nm)) rescued.Add(MakeOpenAiToolCall(nm, m.Groups[2].Value.Trim(), schemas));
                }
                if (rescued.Count > 0) { cleanedText = Regex.Replace(work, @"<function=[\s\S]*?</function>", "").Trim(); return true; }
            }

            var mQwen = Regex.Matches(work, @"<tool_call>\s*([\s\S]*?)\s*</tool_call>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (mQwen.Count > 0)
            {
                foreach (Match m in mQwen)
                {
                    var obj = JsonHelper.ParseDict(m.Groups[1].Value.Trim());
                    if (obj == null) continue;
                    string nm = JsonHelper.Str(obj, "name", "").Trim();
                    object args = obj.ContainsKey("arguments") ? obj["arguments"] : (obj.ContainsKey("parameters") ? obj["parameters"] : null);
                    if (!string.IsNullOrEmpty(nm) && schemas.ContainsKey(nm))
                        rescued.Add(MakeOpenAiToolCall(nm, args, schemas));
                }
                if (rescued.Count > 0) { cleanedText = Regex.Replace(work, @"<tool_call>[\s\S]*?</tool_call>", "", RegexOptions.IgnoreCase).Trim(); return true; }
            }

            var mInv = Regex.Matches(work, @"<invoke\s+name=""([^""]+)""\s*>([\s\S]*?)</invoke>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (mInv.Count > 0)
            {
                foreach (Match m in mInv)
                {
                    string nm = m.Groups[1].Value.Trim();
                    if (!schemas.ContainsKey(nm)) continue;
                    var args = new Dictionary<string, object>();
                    var pMatches = Regex.Matches(m.Groups[2].Value, @"<parameter\s+name=""([^""]+)""\s*>([\s\S]*?)</parameter>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    foreach (Match pm in pMatches)
                    {
                        string pv = pm.Groups[2].Value.Trim();
                        object parsedV = JsonHelper.TryParseAny(pv);
                        args[pm.Groups[1].Value.Trim()] = parsedV ?? pv;
                    }
                    rescued.Add(MakeOpenAiToolCall(nm, args, schemas));
                }
                if (rescued.Count > 0)
                {
                    cleanedText = Regex.Replace(work, @"<(?:function_calls|dots_function_call)>[\s\S]*?</(?:function_calls|dots_function_call)>|<invoke[\s\S]*?</invoke>", "", RegexOptions.IgnoreCase).Trim();
                    return true;
                }
            }

            var mFence = Regex.Match(work.Trim(), @"^(?:```(?:json)?\s*)?(\{[\s\S]*\})(?:\s*```)?$", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (mFence.Success)
            {
                var obj = JsonHelper.ParseDict(mFence.Groups[1].Value.Trim());
                if (obj != null)
                {
                    string nm = JsonHelper.Str(obj, "name", "").Trim();
                    if (!string.IsNullOrEmpty(nm) && schemas.ContainsKey(nm) && (obj.ContainsKey("arguments") || obj.ContainsKey("parameters")))
                    {
                        object args = obj.ContainsKey("arguments") ? obj["arguments"] : obj["parameters"];
                        rescued.Add(MakeOpenAiToolCall(nm, args, schemas));
                        cleanedText = "";
                        return true;
                    }
                }
            }
            return false;
        }

        private static string PostProcessOpenAiCompletion(string outJson, Dictionary<string, object> oaiReq)
        {
            if (string.IsNullOrWhiteSpace(outJson) || oaiReq == null) return outJson;
            var schemas = BuildToolSchemaMap(oaiReq);
            if (schemas.Count == 0) return outJson;

            var doc = JsonHelper.ParseDict(outJson);
            var choices = doc != null ? JsonHelper.Arr(doc, "choices") : null;
            if (choices == null || choices.Length == 0) return outJson;
            var c0 = choices[0] as Dictionary<string, object>;
            var msg = c0 != null ? JsonHelper.Dict(c0, "message") : null;
            if (msg == null) return outJson;

            bool changed = false;
            var tcArr = JsonHelper.Arr(msg, "tool_calls");
            if (tcArr != null && tcArr.Length > 0)
            {
                foreach (var tcObj in tcArr)
                {
                    var tc = tcObj as Dictionary<string, object>;
                    var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                    if (fn == null) continue;
                    string fnName = JsonHelper.Str(fn, "name", "");
                    string oldArgs = JsonHelper.Str(fn, "arguments", "{}");
                    Dictionary<string, string> pt = null;
                    schemas.TryGetValue(fnName, out pt);
                    string fixedArgs = RepairToolArgumentsJson(oldArgs, pt);
                    if (!string.Equals(fixedArgs, oldArgs, StringComparison.Ordinal))
                    {
                        fn["arguments"] = fixedArgs;
                        changed = true;
                    }
                }
            }
            else
            {
                string content = JsonHelper.Str(msg, "content", "");
                List<Dictionary<string, object>> rescued;
                string cleaned;
                if (TryRescueInlineToolCalls(content, schemas, out rescued, out cleaned) && rescued.Count > 0)
                {
                    msg["tool_calls"] = rescued.ToArray();
                    msg["content"] = string.IsNullOrEmpty(cleaned) ? null : (object)cleaned;
                    c0["finish_reason"] = "tool_calls";
                    changed = true;
                }
            }
            return changed ? JsonHelper.Serialize(doc) : outJson;
        }

        private static bool ExecuteNonStreamingTier(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, out int status, out string outJson, out string err)
        {
            status = 0;
            outJson = null;
            err = "";

            if (string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase))
            {
                return ExecuteOpenAiNonStream(tier, oaiReq, timeoutSec, outModelName, out status, out outJson, out err);
            }

            var cfg = GetConfigSnapshot();
            bool selfHeal = cfg != null && cfg.SelfHealingEnabled;
            Dictionary<string, object> workingReq = SanitizeOpenAiToolsInRequest(oaiReq, tier.Dialect == "gemini");

            for (int attempt = 0; attempt < (selfHeal ? 3 : 1); attempt++)
            {
                TierConfig effTier;
                var execReq = CloneWithLearnedCaps(tier, workingReq, out effTier);

                bool ok = false;
                try
                {
                    if (effTier.Dialect == "anthropic")
                        ok = ExecuteAnthropicNonStream(effTier, execReq, timeoutSec, outModelName, out status, out outJson, out err);
                    else if (effTier.Dialect == "gemini")
                        ok = ExecuteGeminiNonStream(effTier, execReq, timeoutSec, outModelName, out status, out outJson, out err);
                    else
                        ok = ExecuteOpenAiNonStream(effTier, execReq, timeoutSec, outModelName, out status, out outJson, out err);
                }
                finally
                {
                    int tid = Thread.CurrentThread.ManagedThreadId;
                    lock (_stateLock) { _threadActiveReq.Remove(tid); }
                }

                if (ok)
                {
                    if (!string.IsNullOrEmpty(outJson))
                        outJson = PostProcessOpenAiCompletion(outJson, oaiReq);
                    return true;
                }
                string healDetail;
                if (selfHeal && attempt < 2 && TryLearnAndPatchFrom400(tier, workingReq, status, err, out healDetail))
                {
                    Log("Self-healing retry [" + tier.Name + "]: " + healDetail);
                    SetThreadFreshSocket(true);
                    continue;
                }
                break;
            }
            return false;
        }

        private static bool ExecuteStreamingTier(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, Action<string> emitSse, Func<bool> hasCommitted, out int status, out string err)
        {
            status = 0;
            err = "";

            if (string.Equals(tier.Dialect, "freellmapi-bridge", StringComparison.OrdinalIgnoreCase))
            {
                return ExecuteOpenAiStream(tier, oaiReq, timeoutSec, outModelName, emitSse, hasCommitted, out status, out err);
            }

            var cfg = GetConfigSnapshot();
            bool selfHeal = cfg != null && cfg.SelfHealingEnabled;
            Dictionary<string, object> workingReq = SanitizeOpenAiToolsInRequest(oaiReq, tier.Dialect == "gemini");

            for (int attempt = 0; attempt < (selfHeal ? 3 : 1); attempt++)
            {
                TierConfig effTier;
                var execReq = CloneWithLearnedCaps(tier, workingReq, out effTier);

                bool ok = false;
                try
                {
                    if (effTier.Dialect == "anthropic")
                        ok = ExecuteAnthropicStream(effTier, execReq, timeoutSec, outModelName, emitSse, hasCommitted, out status, out err);
                    else if (effTier.Dialect == "gemini")
                        ok = ExecuteGeminiStream(effTier, execReq, timeoutSec, outModelName, emitSse, hasCommitted, out status, out err);
                    else
                        ok = ExecuteOpenAiStream(effTier, execReq, timeoutSec, outModelName, emitSse, hasCommitted, out status, out err);
                }
                finally
                {
                    int tid = Thread.CurrentThread.ManagedThreadId;
                    lock (_stateLock) { _threadActiveReq.Remove(tid); }
                }

                if (ok) return true;
                if (hasCommitted != null && hasCommitted()) return false;

                string healDetail;
                if (selfHeal && attempt < 2 && TryLearnAndPatchFrom400(tier, workingReq, status, err, out healDetail))
                {
                    Log("Self-healing stream retry [" + tier.Name + "]: " + healDetail);
                    SetThreadFreshSocket(true);
                    continue;
                }
                break;
            }
            return false;
        }

        private static HttpWebRequest BuildHttpRequest(string url, string method, TierConfig tier, byte[] bodyBytes, int timeoutSec)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            int headerTimeoutMs = Math.Max(15, timeoutSec) * 1000;
            req.Timeout = headerTimeoutMs;
            // Allow long-thinking models full configured timeout without cutting off silent reasoning pauses
            req.ReadWriteTimeout = Math.Max(30, timeoutSec) * 1000;
            bool forceFresh = false;
            int tid = Thread.CurrentThread.ManagedThreadId;
            lock (_stateLock)
            {
                _threadForceFreshSocket.TryGetValue(tid, out forceFresh);
                _threadActiveReq[tid] = req;
            }
            if (forceFresh)
            {
                req.KeepAlive = false;
                req.ConnectionGroupName = "retry_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            }
            else
            {
                req.KeepAlive = true;
            }
            req.Proxy = null;
            req.ContentType = "application/json; charset=utf-8";
            req.Accept = "application/json, text/event-stream";

            if (tier.Dialect == "anthropic")
            {
                if (!string.IsNullOrWhiteSpace(tier.ApiKey))
                    req.Headers["x-api-key"] = tier.ApiKey;
                req.Headers["anthropic-version"] = "2023-06-01";
            }
            else if (tier.Dialect != "gemini")
            {
                ApplyOpenAiAuth(req, tier);
            }

            if (!string.IsNullOrWhiteSpace(tier.CustomHeadersJson))
            {
                var hdrs = JsonHelper.ParseDict(tier.CustomHeadersJson);
                if (hdrs != null)
                {
                    foreach (var kv in hdrs)
                    {
                        try { req.Headers[kv.Key] = Convert.ToString(kv.Value); } catch { }
                    }
                }
            }

            if (bodyBytes != null)
            {
                req.ContentLength = bodyBytes.Length;
                using (var s = req.GetRequestStream()) s.Write(bodyBytes, 0, bodyBytes.Length);
            }
            return req;
        }

        private static void ReadWebException(WebException wex, out int status, out string err)
        {
            if (wex.Response is HttpWebResponse)
            {
                using (var r = (HttpWebResponse)wex.Response)
                using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)r.StatusCode;
                    string txt = sr.ReadToEnd();
                    int raSec = ParseRetryAfterSeconds(r.Headers, txt);
                    if (raSec > 0)
                    {
                        lock (_stateLock) { _threadRetryAfterSec[Thread.CurrentThread.ManagedThreadId] = raSec; }
                    }
                    if (txt.Length > 1200) txt = txt.Substring(0, 1200);
                    err = txt;
                    return;
                }
            }
            if (wex.Status == WebExceptionStatus.Timeout)
            {
                status = 504;
                err = "Upstream timeout: " + wex.Message;
                return;
            }
            status = 502;
            err = wex.Message;
        }

        // ==================== OPENAI / AZURE-OPENAI DIALECT ====================

        private static string ResolveOpenAiUrl(TierConfig tier)
        {
            string b = (tier.BaseUrl ?? "").TrimEnd('/');
            if (tier.Dialect == "azure-openai")
            {
                string ver = string.IsNullOrWhiteSpace(tier.ApiVersion) ? "2024-10-21" : tier.ApiVersion;
                if (b.IndexOf("/chat/completions", StringComparison.OrdinalIgnoreCase) >= 0) return b;
                return b + "/openai/deployments/" + Uri.EscapeDataString(tier.Model) + "/chat/completions?api-version=" + Uri.EscapeDataString(ver);
            }
            if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return b;
            return b + "/chat/completions";
        }

        private static Dictionary<string, object> BuildOpenAiPayload(TierConfig tier, Dictionary<string, object> src, bool stream)
        {
            var body = new Dictionary<string, object>();
            bool stripStreamOpts = src != null && JsonHelper.Bool(src, "_strip_stream_options", false);
            foreach (var kv in src)
            {
                string kl = (kv.Key ?? "").ToLowerInvariant();
                if (kl == "complexity" || kl == "preferred_model" || kl == "task" || kl == "request_type" || kl == "compress" || kl == "k" || kl == "fusion_models" || kl == "_strip_stream_options" || kl == "_disable_thinking" || kl == "_est_input_tokens" || kl == "prompt" || kl == "system" || kl == "attachments" || kl == "endpoint" || kl == "router" || kl == "slug")
                    continue;
                body[kv.Key] = kv.Value;
            }

            body["model"] = tier.Model;
            body["stream"] = stream;
            if (stream && !stripStreamOpts && !body.ContainsKey("stream_options"))
            {
                body["stream_options"] = new Dictionary<string, object> { { "include_usage", true } };
            }
            if (stripStreamOpts) body.Remove("stream_options");

            if (tier.UseMaxCompletionTokens)
            {
                if (body.ContainsKey("max_tokens") && !body.ContainsKey("max_completion_tokens"))
                    body["max_completion_tokens"] = body["max_tokens"];
                body.Remove("max_tokens");
            }

            if (!string.IsNullOrWhiteSpace(tier.ReasoningEffort) && !body.ContainsKey("reasoning_effort"))
            {
                body["reasoning_effort"] = tier.ReasoningEffort;
            }

            if (!string.IsNullOrWhiteSpace(tier.ExtraBodyJson))
            {
                var extra = JsonHelper.ParseDict(tier.ExtraBodyJson);
                if (extra != null)
                {
                    foreach (var kv in extra) body[kv.Key] = kv.Value;
                }
            }
            return body;
        }

        private static void ApplyOpenAiAuth(HttpWebRequest req, TierConfig tier)
        {
            if (tier.Dialect == "azure-openai")
            {
                if (!string.IsNullOrWhiteSpace(tier.ApiKey))
                    req.Headers["api-key"] = tier.ApiKey;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(tier.ApiKey))
                    req.Headers["Authorization"] = "Bearer " + tier.ApiKey;
                if (tier.Provider.Equals("openrouter", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(req.Headers["HTTP-Referer"]))
                        req.Headers["HTTP-Referer"] = "http://localhost";
                    if (string.IsNullOrEmpty(req.Headers["X-Title"]))
                        req.Headers["X-Title"] = "Portable-Agentic-Dev-Kit";
                }
            }
        }

        private static bool ExecuteOpenAiNonStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, out int status, out string outJson, out string err)
        {
            status = 0; outJson = null; err = "";
            string url = ResolveOpenAiUrl(tier);
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildOpenAiPayload(tier, oaiReq, false)));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                CaptureQuotaHeaders(tier, resp.Headers);
                status = (int)resp.StatusCode;
                string raw = sr.ReadToEnd();
                if (status < 200 || status >= 300) { err = raw; return false; }
                string fakeErr;
                if (IsFake200ErrorBody(raw, out fakeErr))
                {
                    err = fakeErr; status = 502; return false;
                }
                var doc = JsonHelper.ParseDict(raw);
                if (doc == null || doc.ContainsKey("error"))
                {
                    err = raw;
                    if (status == 200) status = 502;
                    return false;
                }
                doc["model"] = outModelName;
                outJson = JsonHelper.Serialize(doc);
                return true;
            }
        }

        private static bool ExecuteOpenAiStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, Action<string> emitSse, Func<bool> hasCommitted, out int status, out string err)
        {
            status = 0; err = "";
            string url = ResolveOpenAiUrl(tier);
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildOpenAiPayload(tier, oaiReq, true)));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                status = (int)resp.StatusCode;
                if (status < 200 || status >= 300)
                {
                    err = sr.ReadToEnd();
                    return false;
                }

                var schemas = BuildToolSchemaMap(oaiReq);
                bool canRescue = schemas.Count > 0;
                bool rescueDecided = !canRescue;
                var pendingChunks = new List<string>();
                var pendingText = new StringBuilder();
                bool sawRealOutput = false;
                bool sawDone = false;
                bool sawUsage = false;
                string lastFinishReason = "";
                int approxOutChars = 0;
                string streamId = "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                long streamCreated = UnixNow();

                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    string data = line.Substring(5).Trim();
                    if (data == "[DONE]") { sawDone = true; break; }
                    if (string.IsNullOrEmpty(data)) continue;

                    var chunk = JsonHelper.ParseDict(data);
                    if (chunk == null) continue;
                    if (chunk.ContainsKey("error") && chunk["error"] != null)
                    {
                        err = JsonHelper.Serialize(chunk["error"]);
                        if (status == 200) status = 502;
                        return false;
                    }
                    if (chunk.ContainsKey("usage") && chunk["usage"] != null) sawUsage = true;
                    chunk["model"] = outModelName;

                    var choices = JsonHelper.Arr(chunk, "choices");
                    var c0 = (choices != null && choices.Length > 0) ? choices[0] as Dictionary<string, object> : null;
                    var delta = c0 != null ? JsonHelper.Dict(c0, "delta") : null;
                    string dTxt = delta != null ? JsonHelper.Str(delta, "content", "") : "";
                    string dThink = delta != null ? JsonHelper.Str(delta, "reasoning_content", "") : "";
                    var dTc = delta != null ? JsonHelper.Arr(delta, "tool_calls") : null;
                    string fRsn = c0 != null ? JsonHelper.Str(c0, "finish_reason", "") : "";
                    if (!string.IsNullOrEmpty(dTxt)) approxOutChars += dTxt.Length;
                    if (!string.IsNullOrEmpty(dThink)) approxOutChars += dThink.Length;
                    if (!string.IsNullOrEmpty(fRsn)) lastFinishReason = fRsn;

                    if (!string.IsNullOrEmpty(dTxt) || !string.IsNullOrEmpty(dThink) || (dTc != null && dTc.Length > 0) || !string.IsNullOrEmpty(fRsn))
                        sawRealOutput = true;

                    if (!rescueDecided && canRescue)
                    {
                        if (dTc != null && dTc.Length > 0)
                        {
                            rescueDecided = true;
                            foreach (string pc in pendingChunks) emitSse(pc);
                            pendingChunks.Clear();
                            emitSse("data: " + JsonHelper.Serialize(chunk) + "\n\n");
                            continue;
                        }
                        if (!string.IsNullOrEmpty(dTxt)) pendingText.Append(dTxt);
                        string trimmedLead = pendingText.ToString().TrimStart();
                        bool maybeDialect = trimmedLead.Length == 0 ||
                            trimmedLead.StartsWith("<") || trimmedLead.StartsWith("`") || trimmedLead.StartsWith("{");
                        if (maybeDialect && pendingText.Length < 24576)
                        {
                            pendingChunks.Add("data: " + JsonHelper.Serialize(chunk) + "\n\n");
                            continue;
                        }
                        rescueDecided = true;
                        foreach (string pc in pendingChunks) emitSse(pc);
                        pendingChunks.Clear();
                    }

                    // Lazy commit guard: ignore pure empty role-only prelude chunks until meaningful output arrives.
                    if (!hasCommitted() && string.IsNullOrEmpty(dTxt) && string.IsNullOrEmpty(dThink) && (dTc == null || dTc.Length == 0) && string.IsNullOrEmpty(fRsn) && !chunk.ContainsKey("usage"))
                        continue;

                    emitSse("data: " + JsonHelper.Serialize(chunk) + "\n\n");
                }

                if (!rescueDecided && pendingChunks.Count > 0)
                {
                    List<Dictionary<string, object>> rescued; string cleaned;
                    if (TryRescueInlineToolCalls(pendingText.ToString(), schemas, out rescued, out cleaned) && rescued.Count > 0)
                    {
                        bool sRole = false;
                        if (!string.IsNullOrEmpty(cleaned)) EmitOpenAiDelta(emitSse, streamId, streamCreated, outModelName, ref sRole, cleaned, null, null, null, null);
                        for (int rIdx = 0; rIdx < rescued.Count; rIdx++)
                        {
                            rescued[rIdx]["index"] = rIdx;
                            EmitOpenAiDelta(emitSse, streamId, streamCreated, outModelName, ref sRole, null, null, new object[] { rescued[rIdx] }, null, null);
                        }
                        EmitOpenAiDelta(emitSse, streamId, streamCreated, outModelName, ref sRole, null, null, null, "tool_calls", null);
                        sawRealOutput = true;
                    }
                    else
                    {
                        foreach (string pc in pendingChunks) emitSse(pc);
                    }
                }

                if (!sawRealOutput && !hasCommitted())
                {
                    status = 502;
                    err = "Upstream closed stream without sending content or tool calls.";
                    return false;
                }
                if (!sawDone && string.IsNullOrEmpty(lastFinishReason) && !hasCommitted())
                {
                    status = 502;
                    err = "Upstream closed SSE stream abruptly before [DONE] or finish_reason.";
                    return false;
                }
                if (sawRealOutput && !sawUsage)
                {
                    int estPrompt = Math.Max(1, JsonHelper.Serialize(oaiReq.ContainsKey("messages") ? oaiReq["messages"] : "").Length / 4);
                    int estComp = Math.Max(1, approxOutChars / 4);
                    bool sRoleDone = true;
                    EmitOpenAiDelta(emitSse, streamId, streamCreated, outModelName, ref sRoleDone, null, null, null, null, new Dictionary<string, object>
                    {
                        { "prompt_tokens", estPrompt },
                        { "completion_tokens", estComp },
                        { "total_tokens", estPrompt + estComp },
                        { "estimated", true }
                    });
                }
                return true;
            }
        }

        // ==================== ANTHROPIC MESSAGES DIALECT ====================

        private static string ResolveAnthropicUrl(TierConfig tier)
        {
            string b = (tier.BaseUrl ?? "https://api.anthropic.com").TrimEnd('/');
            if (b.EndsWith("/v1/messages", StringComparison.OrdinalIgnoreCase)) return b;
            if (b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) return b + "/messages";
            return b + "/v1/messages";
        }

        private static Dictionary<string, object> BuildAnthropicPayload(TierConfig tier, Dictionary<string, object> oaiReq, bool stream)
        {
            var systemBlocks = new List<Dictionary<string, object>>();
            var antMessages = new List<Dictionary<string, object>>();

            var msgs = JsonHelper.Arr(oaiReq, "messages");
            if (msgs != null)
            {
                foreach (var mObj in msgs)
                {
                    var m = mObj as Dictionary<string, object>;
                    if (m == null) continue;
                    string role = JsonHelper.Str(m, "role", "user").ToLowerInvariant();
                    string textContent = ExtractTextContent(m.ContainsKey("content") ? m["content"] : null);

                    if (role == "system" || role == "developer")
                    {
                        if (!string.IsNullOrEmpty(textContent))
                            systemBlocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", textContent } });
                        continue;
                    }

                    if (role == "tool")
                    {
                        string toolCallId = JsonHelper.Str(m, "tool_call_id", "call_0");
                        var resultBlock = new Dictionary<string, object>
                        {
                            { "type", "tool_result" },
                            { "tool_use_id", toolCallId },
                            { "content", textContent ?? "" }
                        };
                        AppendAnthropicMessage(antMessages, "user", resultBlock);
                        continue;
                    }

                    if (role == "assistant")
                    {
                        var blocks = new List<object>();
                        var tcs = JsonHelper.Arr(m, "tool_calls");
                        if (tcs != null)
                        {
                            foreach (var tcObj in tcs)
                            {
                                var tc = tcObj as Dictionary<string, object>;
                                string tcId = tc != null ? JsonHelper.Str(tc, "id", "") : "";
                                var savedThinking = RestoreClaudeThinkingBlocks(tier, tcId);
                                if (savedThinking != null && savedThinking.Count > 0)
                                {
                                    foreach (var tb in savedThinking) blocks.Add(tb);
                                    break;
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(textContent))
                            blocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", textContent } });

                        if (tcs != null)
                        {
                            foreach (var tcObj in tcs)
                            {
                                var tc = tcObj as Dictionary<string, object>;
                                var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                                if (fn == null) continue;
                                string tcId = JsonHelper.Str(tc, "id", "call_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                                string fnName = JsonHelper.Str(fn, "name", "");
                                string argStr = JsonHelper.Str(fn, "arguments", "{}");
                                var inputObj = JsonHelper.TryParseAny(argStr) as Dictionary<string, object>;
                                if (inputObj == null) inputObj = new Dictionary<string, object>();
                                blocks.Add(new Dictionary<string, object>
                                {
                                    { "type", "tool_use" },
                                    { "id", tcId },
                                    { "name", fnName },
                                    { "input", inputObj }
                                });
                            }
                        }
                        if (blocks.Count == 0) blocks.Add(new Dictionary<string, object> { { "type", "text" }, { "text", "" } });
                        AppendAnthropicBlocks(antMessages, "assistant", blocks);
                        continue;
                    }

                    // user
                    var uBlocks = ExtractAnthropicUserBlocks(m.ContainsKey("content") ? m["content"] : null);
                    AppendAnthropicBlocks(antMessages, "user", uBlocks);
                }
            }

            if (systemBlocks.Count > 0)
            {
                systemBlocks[systemBlocks.Count - 1]["cache_control"] = new Dictionary<string, object> { { "type", "ephemeral" } };
            }

            int reqMax = JsonHelper.Int(oaiReq, "max_tokens", 0);
            if (reqMax <= 0) reqMax = JsonHelper.Int(oaiReq, "max_completion_tokens", 0);
            int maxTokens = reqMax > 0 ? Math.Min(reqMax, tier.OutputLimit) : Math.Min(16384, tier.OutputLimit);

            var payload = new Dictionary<string, object>
            {
                { "model", tier.Model },
                { "max_tokens", maxTokens },
                { "stream", stream },
                { "messages", antMessages.ToArray() }
            };
            if (systemBlocks.Count > 0) payload["system"] = systemBlocks.ToArray();

            if (JsonHelper.Bool(oaiReq, "_disable_thinking", false))
            {
                // Explicitly requested thinking disabled
            }
            else if (tier.ThinkingEnabled && tier.ThinkingBudget > 0)
            {
                int budget = Math.Min(tier.ThinkingBudget, Math.Max(1024, maxTokens - 1024));
                if (maxTokens <= 2048) maxTokens = Math.Max(4096, budget + 2048);
                payload["max_tokens"] = maxTokens;
                payload["thinking"] = new Dictionary<string, object> { { "type", "enabled" }, { "budget_tokens", budget } };
                payload["temperature"] = 1.0;
            }
            else if (oaiReq.ContainsKey("temperature") && oaiReq["temperature"] != null)
            {
                payload["temperature"] = oaiReq["temperature"];
            }

            var oaiTools = JsonHelper.Arr(oaiReq, "tools");
            if (oaiTools != null && oaiTools.Length > 0)
            {
                var antTools = new List<Dictionary<string, object>>();
                foreach (var tObj in oaiTools)
                {
                    var td = tObj as Dictionary<string, object>;
                    var fn = td != null ? JsonHelper.Dict(td, "function") : null;
                    if (fn == null) continue;
                    var rawSchema = JsonHelper.Dict(fn, "parameters") ?? new Dictionary<string, object> { { "type", "object" }, { "properties", new Dictionary<string, object>() } };
                    var schema = SanitizeToolSchemaDict(rawSchema, false, 0);
                    antTools.Add(new Dictionary<string, object>
                    {
                        { "name", JsonHelper.Str(fn, "name", "") },
                        { "description", JsonHelper.Str(fn, "description", "") },
                        { "input_schema", schema }
                    });
                }
                if (antTools.Count > 0)
                {
                    antTools[antTools.Count - 1]["cache_control"] = new Dictionary<string, object> { { "type", "ephemeral" } };
                    payload["tools"] = antTools.ToArray();
                }
            }

            return payload;
        }

        private static void AppendAnthropicMessage(List<Dictionary<string, object>> list, string role, Dictionary<string, object> block)
        {
            AppendAnthropicBlocks(list, role, new List<object> { block });
        }

        private static void AppendAnthropicBlocks(List<Dictionary<string, object>> list, string role, List<object> blocks)
        {
            if (blocks.Count == 0) return;
            if (list.Count > 0 && string.Equals(JsonHelper.Str(list[list.Count - 1], "role", ""), role, StringComparison.OrdinalIgnoreCase))
            {
                var existing = new List<object>((object[])list[list.Count - 1]["content"]);
                existing.AddRange(blocks);
                list[list.Count - 1]["content"] = existing.ToArray();
            }
            else
            {
                list.Add(new Dictionary<string, object>
                {
                    { "role", role },
                    { "content", blocks.ToArray() }
                });
            }
        }

        private static List<object> ExtractAnthropicUserBlocks(object contentObj)
        {
            var list = new List<object>();
            if (contentObj is string)
            {
                list.Add(new Dictionary<string, object> { { "type", "text" }, { "text", (string)contentObj } });
                return list;
            }
            var arr = contentObj as object[];
            if (arr == null && contentObj is ArrayList) arr = ((ArrayList)contentObj).ToArray();
            if (arr != null)
            {
                foreach (var p in arr)
                {
                    var pd = p as Dictionary<string, object>;
                    if (pd == null) continue;
                    string pt = JsonHelper.Str(pd, "type", "text");
                    if (pt == "text")
                        list.Add(new Dictionary<string, object> { { "type", "text" }, { "text", JsonHelper.Str(pd, "text", "") } });
                    else if (pt == "image_url")
                    {
                        var iu = JsonHelper.Dict(pd, "image_url");
                        string url = iu != null ? JsonHelper.Str(iu, "url", "") : JsonHelper.Str(pd, "url", "");
                        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        {
                            int commaIdx = url.IndexOf(',');
                            if (commaIdx > 5)
                            {
                                string meta = url.Substring(5, commaIdx - 5);
                                string b64 = url.Substring(commaIdx + 1);
                                string mediaType = meta.Split(';')[0];
                                list.Add(new Dictionary<string, object>
                                {
                                    { "type", "image" },
                                    { "source", new Dictionary<string, object> { { "type", "base64" }, { "media_type", string.IsNullOrEmpty(mediaType) ? "image/png" : mediaType }, { "data", b64 } } }
                                });
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(url))
                        {
                            list.Add(new Dictionary<string, object>
                            {
                                { "type", "image" },
                                { "source", new Dictionary<string, object> { { "type", "url" }, { "url", url } } }
                            });
                        }
                    }
                    else if (pt == "image" && pd.ContainsKey("source"))
                    {
                        list.Add(pd);
                    }
                }
            }
            if (list.Count == 0)
                list.Add(new Dictionary<string, object> { { "type", "text" }, { "text", ExtractTextContent(contentObj) } });
            return list;
        }

        private static bool ExecuteAnthropicNonStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, out int status, out string outJson, out string err)
        {
            status = 0; outJson = null; err = "";
            string url = ResolveAnthropicUrl(tier);
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildAnthropicPayload(tier, oaiReq, false)));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                CaptureQuotaHeaders(tier, resp.Headers);
                status = (int)resp.StatusCode;
                string raw = sr.ReadToEnd();
                if (status < 200 || status >= 300) { err = raw; return false; }
                string fakeErr;
                if (IsFake200ErrorBody(raw, out fakeErr))
                {
                    err = fakeErr; status = 502; return false;
                }
                var doc = JsonHelper.ParseDict(raw);
                if (doc == null || string.Equals(JsonHelper.Str(doc, "type", ""), "error", StringComparison.OrdinalIgnoreCase))
                {
                    err = raw; status = 502; return false;
                }

                var textSb = new StringBuilder();
                var thinkSb = new StringBuilder();
                var toolCalls = new List<object>();
                var signedThinkingBlocks = new List<Dictionary<string, object>>();
                var capturedToolIds = new List<string>();
                var blocks = JsonHelper.Arr(doc, "content");
                if (blocks != null)
                {
                    foreach (var bObj in blocks)
                    {
                        var b = bObj as Dictionary<string, object>;
                        if (b == null) continue;
                        string bt = JsonHelper.Str(b, "type", "");
                        if (bt == "text") textSb.Append(JsonHelper.Str(b, "text", ""));
                        else if (bt == "thinking")
                        {
                            string tTxt = JsonHelper.Str(b, "thinking", "");
                            thinkSb.Append(tTxt);
                            string sig = JsonHelper.Str(b, "signature", "");
                            if (!string.IsNullOrEmpty(sig))
                            {
                                signedThinkingBlocks.Add(new Dictionary<string, object>
                                {
                                    { "type", "thinking" },
                                    { "thinking", tTxt },
                                    { "signature", sig }
                                });
                            }
                        }
                        else if (bt == "redacted_thinking")
                        {
                            string rData = JsonHelper.Str(b, "data", "");
                            if (!string.IsNullOrEmpty(rData))
                            {
                                signedThinkingBlocks.Add(new Dictionary<string, object>
                                {
                                    { "type", "redacted_thinking" },
                                    { "data", rData }
                                });
                            }
                        }
                        else if (bt == "tool_use")
                        {
                            string tid = JsonHelper.Str(b, "id", "");
                            if (!string.IsNullOrEmpty(tid)) capturedToolIds.Add(tid);
                            toolCalls.Add(new Dictionary<string, object>
                            {
                                { "id", tid },
                                { "type", "function" },
                                { "function", new Dictionary<string, object>
                                {
                                    { "name", JsonHelper.Str(b, "name", "") },
                                    { "arguments", JsonHelper.Serialize(b.ContainsKey("input") ? b["input"] : new Dictionary<string, object>()) }
                                }}
                            });
                        }
                    }
                }
                if (capturedToolIds.Count > 0 && signedThinkingBlocks.Count > 0)
                    StoreClaudeThinkingBlocks(tier, capturedToolIds, signedThinkingBlocks);

                string stopReason = JsonHelper.Str(doc, "stop_reason", "end_turn");
                string finishReason = toolCalls.Count > 0 ? "tool_calls" : (stopReason == "max_tokens" ? "length" : "stop");

                var msg = new Dictionary<string, object>
                {
                    { "role", "assistant" },
                    { "content", textSb.Length > 0 ? (object)textSb.ToString() : null }
                };
                if (thinkSb.Length > 0) msg["reasoning_content"] = thinkSb.ToString();
                if (toolCalls.Count > 0) msg["tool_calls"] = toolCalls.ToArray();

                var oaiDoc = new Dictionary<string, object>
                {
                    { "id", JsonHelper.Str(doc, "id", "msg_" + Guid.NewGuid().ToString("N").Substring(0, 8)) },
                    { "object", "chat.completion" },
                    { "created", UnixNow() },
                    { "model", outModelName },
                    { "choices", new object[] {
                        new Dictionary<string, object>
                        {
                            { "index", 0 },
                            { "message", msg },
                            { "finish_reason", finishReason }
                        }
                    }}
                };
                outJson = JsonHelper.Serialize(oaiDoc);
                return true;
            }
        }

        private static bool ExecuteAnthropicStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, Action<string> emitSse, Func<bool> hasCommitted, out int status, out string err)
        {
            status = 0; err = "";
            string url = ResolveAnthropicUrl(tier);
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildAnthropicPayload(tier, oaiReq, true)));
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                CaptureQuotaHeaders(tier, resp.Headers);
                status = (int)resp.StatusCode;
                if (status < 200 || status >= 300) { err = sr.ReadToEnd(); return false; }

                string chatId = "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                long created = UnixNow();
                bool sentRole = false;
                bool sawToolUse = false;
                bool sawRealOutput = false;
                int toolIdxCounter = 0;
                var blockToToolIdx = new Dictionary<int, int>();
                var blockThinkingText = new Dictionary<int, StringBuilder>();
                var blockThinkingSig = new Dictionary<int, StringBuilder>();
                var streamThinkingBlocks = new List<Dictionary<string, object>>();
                var streamToolIds = new List<string>();
                string finishReason = "stop";
                string curEvent = "";

                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.StartsWith("event:", StringComparison.Ordinal))
                    {
                        curEvent = line.Substring(6).Trim();
                        continue;
                    }
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    string data = line.Substring(5).Trim();
                    if (string.IsNullOrEmpty(data)) continue;

                    var ev = JsonHelper.ParseDict(data);
                    if (ev == null) continue;
                    string evType = JsonHelper.Str(ev, "type", curEvent);

                    if (evType == "error")
                    {
                        err = JsonHelper.Serialize(ev.ContainsKey("error") ? ev["error"] : ev);
                        if (status == 200) status = 502;
                        return false;
                    }
                    if (evType == "message_start")
                    {
                        // Do NOT emit premature SSE delta on message_start so commit barrier waits for real output
                        var m = JsonHelper.Dict(ev, "message");
                        if (m != null && !string.IsNullOrEmpty(JsonHelper.Str(m, "id"))) chatId = JsonHelper.Str(m, "id");
                    }
                    else if (evType == "content_block_start")
                    {
                        int idx = JsonHelper.Int(ev, "index", 0);
                        var cb = JsonHelper.Dict(ev, "content_block");
                        string cbt = cb != null ? JsonHelper.Str(cb, "type", "") : "";
                        if (cbt == "thinking")
                        {
                            blockThinkingText[idx] = new StringBuilder(JsonHelper.Str(cb, "thinking", ""));
                            blockThinkingSig[idx] = new StringBuilder(JsonHelper.Str(cb, "signature", ""));
                        }
                        else if (cbt == "redacted_thinking")
                        {
                            string rData = JsonHelper.Str(cb, "data", "");
                            if (!string.IsNullOrEmpty(rData))
                            {
                                streamThinkingBlocks.Add(new Dictionary<string, object> { { "type", "redacted_thinking" }, { "data", rData } });
                            }
                        }
                        else if (cbt == "tool_use")
                        {
                            sawToolUse = true;
                            sawRealOutput = true;
                            string tid = JsonHelper.Str(cb, "id", "toolu_" + Guid.NewGuid().ToString("N").Substring(0, 12));
                            streamToolIds.Add(tid);
                            int tIdx = toolIdxCounter++;
                            blockToToolIdx[idx] = tIdx;
                            var tcArr = new object[]
                            {
                                new Dictionary<string, object>
                                {
                                    { "index", tIdx },
                                    { "id", tid },
                                    { "type", "function" },
                                    { "function", new Dictionary<string, object>
                                    {
                                        { "name", JsonHelper.Str(cb, "name", "") },
                                        { "arguments", "" }
                                    }}
                                }
                            };
                            EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, null, tcArr, null, null);
                        }
                    }
                    else if (evType == "content_block_delta")
                    {
                        int idx = JsonHelper.Int(ev, "index", 0);
                        var delta = JsonHelper.Dict(ev, "delta");
                        if (delta == null) continue;
                        string dt = JsonHelper.Str(delta, "type", "");
                        if (dt == "text_delta")
                        {
                            string tVal = JsonHelper.Str(delta, "text", "");
                            if (!string.IsNullOrEmpty(tVal)) sawRealOutput = true;
                            EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, tVal, null, null, null, null);
                        }
                        else if (dt == "thinking_delta")
                        {
                            string thVal = JsonHelper.Str(delta, "thinking", "");
                            if (!string.IsNullOrEmpty(thVal))
                            {
                                sawRealOutput = true;
                                if (!blockThinkingText.ContainsKey(idx)) blockThinkingText[idx] = new StringBuilder();
                                blockThinkingText[idx].Append(thVal);
                            }
                            EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, thVal, null, null, null);
                        }
                        else if (dt == "signature_delta")
                        {
                            string sgVal = JsonHelper.Str(delta, "signature", "");
                            if (!string.IsNullOrEmpty(sgVal))
                            {
                                if (!blockThinkingSig.ContainsKey(idx)) blockThinkingSig[idx] = new StringBuilder();
                                blockThinkingSig[idx].Append(sgVal);
                            }
                        }
                        else if (dt == "input_json_delta")
                        {
                            sawRealOutput = true;
                            int tIdx = blockToToolIdx.ContainsKey(idx) ? blockToToolIdx[idx] : 0;
                            var tcArr = new object[]
                            {
                                new Dictionary<string, object>
                                {
                                    { "index", tIdx },
                                    { "function", new Dictionary<string, object> { { "arguments", JsonHelper.Str(delta, "partial_json", "") } } }
                                }
                            };
                            EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, null, tcArr, null, null);
                        }
                    }
                    else if (evType == "content_block_stop")
                    {
                        int idx = JsonHelper.Int(ev, "index", 0);
                        if (blockThinkingSig.ContainsKey(idx) && blockThinkingSig[idx].Length > 0)
                        {
                            streamThinkingBlocks.Add(new Dictionary<string, object>
                            {
                                { "type", "thinking" },
                                { "thinking", blockThinkingText.ContainsKey(idx) ? blockThinkingText[idx].ToString() : "" },
                                { "signature", blockThinkingSig[idx].ToString() }
                            });
                        }
                    }
                    else if (evType == "message_delta")
                    {
                        var delta = JsonHelper.Dict(ev, "delta");
                        string srReason = delta != null ? JsonHelper.Str(delta, "stop_reason", "") : "";
                        if (sawToolUse || srReason == "tool_use") finishReason = "tool_calls";
                        else if (srReason == "max_tokens") finishReason = "length";
                        else finishReason = "stop";
                    }
                    else if (evType == "message_stop")
                    {
                        if (streamToolIds.Count > 0 && streamThinkingBlocks.Count > 0)
                            StoreClaudeThinkingBlocks(tier, streamToolIds, streamThinkingBlocks);
                        if (sawRealOutput)
                            EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, null, null, finishReason, null);
                    }
                }

                if (streamToolIds.Count > 0 && streamThinkingBlocks.Count > 0)
                    StoreClaudeThinkingBlocks(tier, streamToolIds, streamThinkingBlocks);

                if (!sawRealOutput && !hasCommitted())
                {
                    status = 502;
                    err = "Anthropic stream closed without content.";
                    return false;
                }
                return true;
            }
        }

        // ==================== GOOGLE GEMINI NATIVE DIALECT ====================

        private static string ResolveGeminiUrl(TierConfig tier, bool stream)
        {
            string b = (tier.BaseUrl ?? "https://generativelanguage.googleapis.com").TrimEnd('/');
            string action = stream ? "streamGenerateContent?alt=sse&key=" : "generateContent?key=";
            return b + "/v1beta/models/" + Uri.EscapeDataString(tier.Model) + ":" + action + Uri.EscapeDataString(tier.ApiKey);
        }

        private static Dictionary<string, object> BuildGeminiPayload(TierConfig tier, Dictionary<string, object> oaiReq)
        {
            var sysParts = new List<object>();
            var contents = new List<Dictionary<string, object>>();
            var callIdToName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var msgs = JsonHelper.Arr(oaiReq, "messages");
            if (msgs != null)
            {
                foreach (var mObj in msgs)
                {
                    var m = mObj as Dictionary<string, object>;
                    if (m == null) continue;
                    string role = JsonHelper.Str(m, "role", "user").ToLowerInvariant();
                    string txt = ExtractTextContent(m.ContainsKey("content") ? m["content"] : null);

                    if (role == "system" || role == "developer")
                    {
                        if (!string.IsNullOrEmpty(txt))
                            sysParts.Add(new Dictionary<string, object> { { "text", txt } });
                        continue;
                    }

                    if (role == "assistant")
                    {
                        var parts = new List<object>();
                        if (!string.IsNullOrEmpty(txt)) parts.Add(new Dictionary<string, object> { { "text", txt } });
                        var tcs = JsonHelper.Arr(m, "tool_calls");
                        if (tcs != null)
                        {
                            foreach (var tcObj in tcs)
                            {
                                var tc = tcObj as Dictionary<string, object>;
                                var fn = tc != null ? JsonHelper.Dict(tc, "function") : null;
                                if (fn == null) continue;
                                string tcId = JsonHelper.Str(tc, "id", "");
                                string fnName = JsonHelper.Str(fn, "name", "");
                                if (!string.IsNullOrEmpty(tcId)) callIdToName[tcId] = fnName;
                                var argsObj = JsonHelper.TryParseAny(JsonHelper.Str(fn, "arguments", "{}")) as Dictionary<string, object>;
                                if (argsObj == null) argsObj = new Dictionary<string, object>();
                                var fcPart = new Dictionary<string, object>
                                {
                                    { "functionCall", new Dictionary<string, object> { { "name", fnName }, { "args", argsObj } } }
                                };
                                string savedSig = null;
                                lock (_stateLock)
                                {
                                    ThoughtSigEntry tse;
                                    if (!string.IsNullOrEmpty(tcId) && _thoughtSigs.TryGetValue(tcId, out tse) && tse != null)
                                        savedSig = tse.Sig;
                                }
                                if (!string.IsNullOrEmpty(savedSig)) fcPart["thoughtSignature"] = savedSig;
                                else if (tier.ThinkingEnabled) fcPart["thoughtSignature"] = "context_engineering_is_the_way_to_go";
                                parts.Add(fcPart);
                            }
                        }
                        if (parts.Count > 0) AppendGeminiTurn(contents, "model", parts);
                        continue;
                    }

                    if (role == "tool")
                    {
                        string tcId = JsonHelper.Str(m, "tool_call_id", "");
                        string fnName = callIdToName.ContainsKey(tcId) ? callIdToName[tcId] : JsonHelper.Str(m, "name", "tool");
                        var part = new Dictionary<string, object>
                        {
                            { "functionResponse", new Dictionary<string, object>
                            {
                                { "name", fnName },
                                { "response", new Dictionary<string, object> { { "result", txt ?? "" } } }
                            }}
                        };
                        AppendGeminiTurn(contents, "user", new List<object> { part });
                        continue;
                    }

                    var uParts = GeminiUserParts(m.ContainsKey("content") ? m["content"] : null, txt);
                    AppendGeminiTurn(contents, "user", uParts);
                }
            }

            var genCfg = new Dictionary<string, object>();
            int reqMax = JsonHelper.Int(oaiReq, "max_tokens", 0);
            if (reqMax <= 0) reqMax = JsonHelper.Int(oaiReq, "max_completion_tokens", 0);
            genCfg["maxOutputTokens"] = reqMax > 0 ? Math.Min(reqMax, tier.OutputLimit) : Math.Min(32768, tier.OutputLimit);
            if (oaiReq.ContainsKey("temperature") && oaiReq["temperature"] != null)
                genCfg["temperature"] = oaiReq["temperature"];
            if (tier.ThinkingEnabled)
            {
                if (tier.ThinkingBudget <= 0)
                {
                    genCfg["thinkingConfig"] = new Dictionary<string, object>
                    {
                        { "thinkingBudget", 0 }
                    };
                }
                else
                {
                    int effBudget = (reqMax > 0 && tier.ThinkingBudget >= reqMax) ? Math.Max(0, reqMax / 2) : tier.ThinkingBudget;
                    genCfg["thinkingConfig"] = new Dictionary<string, object>
                    {
                        { "includeThoughts", true },
                        { "thinkingBudget", effBudget }
                    };
                }
            }

            var payload = new Dictionary<string, object>
            {
                { "contents", contents.ToArray() },
                { "generationConfig", genCfg }
            };
            if (sysParts.Count > 0)
            {
                bool isGemma = (tier.Model ?? "").IndexOf("gemma", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isGemma)
                {
                    var sysSb = new StringBuilder();
                    foreach (object sp in sysParts)
                    {
                        var sd = sp as Dictionary<string, object>;
                        if (sd != null)
                        {
                            if (sysSb.Length > 0) sysSb.Append("\n\n");
                            sysSb.Append(JsonHelper.Str(sd, "text", ""));
                        }
                    }
                    string sysBanner = "System instructions:\n" + sysSb.ToString() + "\n\n";
                    if (contents.Count > 0 && string.Equals(JsonHelper.Str(contents[0], "role", ""), "user", StringComparison.OrdinalIgnoreCase))
                    {
                        var curParts = new List<object>((object[])contents[0]["parts"]);
                        curParts.Insert(0, new Dictionary<string, object> { { "text", sysBanner } });
                        contents[0]["parts"] = curParts.ToArray();
                    }
                    else
                    {
                        contents.Insert(0, new Dictionary<string, object>
                        {
                            { "role", "user" },
                            { "parts", new object[] { new Dictionary<string, object> { { "text", sysBanner } } } }
                        });
                    }
                }
                else
                {
                    payload["systemInstruction"] = new Dictionary<string, object> { { "parts", sysParts.ToArray() } };
                }
            }

            var format = JsonHelper.Dict(oaiReq, "response_format");
            string formatType = format != null ? JsonHelper.Str(format, "type", "") : "";
            if (formatType == "json_object" || formatType == "json_schema")
            {
                genCfg["responseMimeType"] = "application/json";
                var wrapper = JsonHelper.Dict(format, "json_schema");
                var schema = wrapper != null ? JsonHelper.Dict(wrapper, "schema") : null;
                if (schema != null) genCfg["responseSchema"] = SanitizeGeminiSchema(schema);
            }

            var oaiTools = JsonHelper.Arr(oaiReq, "tools");
            if (oaiTools != null && oaiTools.Length > 0)
            {
                var decls = new List<Dictionary<string, object>>();
                foreach (var tObj in oaiTools)
                {
                    var td = tObj as Dictionary<string, object>;
                    var fn = td != null ? JsonHelper.Dict(td, "function") : null;
                    if (fn == null) continue;
                    var rawSchema = JsonHelper.Dict(fn, "parameters");
                    var cleanSchema = rawSchema != null ? SanitizeGeminiSchema(rawSchema) : new Dictionary<string, object> { { "type", "object" } };
                    decls.Add(new Dictionary<string, object>
                    {
                        { "name", JsonHelper.Str(fn, "name", "") },
                        { "description", JsonHelper.Str(fn, "description", "") },
                        { "parameters", cleanSchema }
                    });
                }
                if (decls.Count > 0)
                {
                    payload["tools"] = new object[] { new Dictionary<string, object> { { "functionDeclarations", decls.ToArray() } } };
                }
            }
            return payload;
        }

        // Text stays one part, as before. An image must travel inline: a web address would be dropped without a
        // word, and the model would answer about a picture it never saw, so it is refused instead.
        private static List<object> GeminiUserParts(object content, string text)
        {
            var parts = new List<object>();
            var arr = content as object[];
            if (arr == null && content is ArrayList) arr = ((ArrayList)content).ToArray();
            if (arr != null)
            {
                foreach (var item in arr)
                {
                    var part = item as Dictionary<string, object>;
                    if (part == null || JsonHelper.Str(part, "type", "") != "image_url") continue;
                    var image = JsonHelper.Dict(part, "image_url");
                    string url = image != null ? JsonHelper.Str(image, "url", "") : JsonHelper.Str(part, "image_url", "");
                    var match = Regex.Match(url, @"^data:(image/[\w.+-]+);base64,(.+)$", RegexOptions.Singleline);
                    if (!match.Success)
                        throw new InvalidDataException("Gemini needs images as base64 data: URLs, not web addresses.");
                    parts.Add(new Dictionary<string, object> { { "inline_data", new Dictionary<string, object>
                        { { "mime_type", match.Groups[1].Value }, { "data", match.Groups[2].Value } } } });
                }
            }
            if (parts.Count == 0 || !string.IsNullOrEmpty(text))
                parts.Insert(0, new Dictionary<string, object> { { "text", text ?? "" } });
            return parts;
        }

        private static void AppendGeminiTurn(List<Dictionary<string, object>> contents, string role, List<object> parts)
        {
            if (contents.Count > 0 && string.Equals(JsonHelper.Str(contents[contents.Count - 1], "role", ""), role, StringComparison.OrdinalIgnoreCase))
            {
                var existing = new List<object>((object[])contents[contents.Count - 1]["parts"]);
                existing.AddRange(parts);
                contents[contents.Count - 1]["parts"] = existing.ToArray();
            }
            else
            {
                contents.Add(new Dictionary<string, object> { { "role", role }, { "parts", parts.ToArray() } });
            }
        }

        private static Dictionary<string, object> SanitizeGeminiSchema(Dictionary<string, object> src)
        {
            return SanitizeToolSchemaDict(src, true, 0);
        }

        private static bool ExecuteGeminiNonStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, out int status, out string outJson, out string err)
        {
            status = 0; outJson = null; err = "";
            string url = ResolveGeminiUrl(tier, false);
            byte[] payload;
            try { payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildGeminiPayload(tier, oaiReq))); }
            catch (InvalidDataException bad) { status = 400; err = bad.Message; return false; }
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                CaptureQuotaHeaders(tier, resp.Headers);
                status = (int)resp.StatusCode;
                string raw = sr.ReadToEnd();
                if (status < 200 || status >= 300) { err = raw; return false; }
                string fakeErr;
                if (IsFake200ErrorBody(raw, out fakeErr))
                {
                    err = fakeErr; status = 502; return false;
                }
                var doc = JsonHelper.ParseDict(raw);
                if (doc == null || doc.ContainsKey("error")) { err = raw; status = 502; return false; }

                var textSb = new StringBuilder();
                var thinkSb = new StringBuilder();
                var toolCalls = new List<object>();
                string finishReason = "stop";

                var cands = JsonHelper.Arr(doc, "candidates");
                if (cands != null && cands.Length > 0)
                {
                    var c0 = cands[0] as Dictionary<string, object>;
                    var content = c0 != null ? JsonHelper.Dict(c0, "content") : null;
                    var parts = content != null ? JsonHelper.Arr(content, "parts") : null;
                    if (parts != null)
                    {
                        foreach (var pObj in parts)
                        {
                            var p = pObj as Dictionary<string, object>;
                            if (p == null) continue;
                            if (p.ContainsKey("text") && p["text"] != null)
                            {
                                if (JsonHelper.Bool(p, "thought", false)) thinkSb.Append(Convert.ToString(p["text"]));
                                else textSb.Append(Convert.ToString(p["text"]));
                            }
                            if (p.ContainsKey("functionCall") && p["functionCall"] is Dictionary<string, object>)
                            {
                                var fc = (Dictionary<string, object>)p["functionCall"];
                                string cid = "call_" + Guid.NewGuid().ToString("N").Substring(0, 12);
                                string tSig = JsonHelper.Str(p, "thoughtSignature", JsonHelper.Str(p, "thought_signature", ""));
                                if (!string.IsNullOrEmpty(tSig))
                                {
                                    lock (_stateLock) { _thoughtSigs[cid] = new ThoughtSigEntry { Sig = tSig, CreatedUtc = DateTime.UtcNow }; }
                                }
                                toolCalls.Add(new Dictionary<string, object>
                                {
                                    { "id", cid },
                                    { "type", "function" },
                                    { "function", new Dictionary<string, object>
                                    {
                                        { "name", JsonHelper.Str(fc, "name", "") },
                                        { "arguments", JsonHelper.Serialize(fc.ContainsKey("args") ? fc["args"] : new Dictionary<string, object>()) }
                                    }}
                                });
                            }
                        }
                    }
                    string gFinish = c0 != null ? JsonHelper.Str(c0, "finishReason", "") : "";
                    if (toolCalls.Count > 0) finishReason = "tool_calls";
                    else if (gFinish == "MAX_TOKENS") finishReason = "length";
                }

                var msg = new Dictionary<string, object>
                {
                    { "role", "assistant" },
                    { "content", textSb.Length > 0 ? (object)textSb.ToString() : null }
                };
                if (thinkSb.Length > 0) msg["reasoning_content"] = thinkSb.ToString();
                if (toolCalls.Count > 0) msg["tool_calls"] = toolCalls.ToArray();

                outJson = JsonHelper.Serialize(new Dictionary<string, object>
                {
                    { "id", "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8) },
                    { "object", "chat.completion" },
                    { "created", UnixNow() },
                    { "model", outModelName },
                    { "choices", new object[] {
                        new Dictionary<string, object> { { "index", 0 }, { "message", msg }, { "finish_reason", finishReason } }
                    }}
                });
                return true;
            }
        }

        private static bool ExecuteGeminiStream(TierConfig tier, Dictionary<string, object> oaiReq, int timeoutSec, string outModelName, Action<string> emitSse, Func<bool> hasCommitted, out int status, out string err)
        {
            status = 0; err = "";
            string url = ResolveGeminiUrl(tier, true);
            byte[] payload;
            try { payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(BuildGeminiPayload(tier, oaiReq))); }
            catch (InvalidDataException bad) { status = 400; err = bad.Message; return false; }
            var req = BuildHttpRequest(url, "POST", tier, payload, timeoutSec);

            HttpWebResponse resp = null;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException wex) { ReadWebException(wex, out status, out err); return false; }

            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                CaptureQuotaHeaders(tier, resp.Headers);
                status = (int)resp.StatusCode;
                if (status < 200 || status >= 300) { err = sr.ReadToEnd(); return false; }

                string chatId = "chatcmpl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                long created = UnixNow();
                bool sentRole = false;
                int toolIdx = 0;
                bool sawTool = false;
                string finishReason = "stop";

                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    string data = line.Substring(5).Trim();
                    if (string.IsNullOrEmpty(data) || data == "[DONE]") continue;
                    var doc = JsonHelper.ParseDict(data);
                    if (doc == null) continue;
                    if (doc.ContainsKey("error") && doc["error"] != null)
                    {
                        err = JsonHelper.Serialize(doc["error"]);
                        if (status == 200) status = 502;
                        return false;
                    }

                    var cands = JsonHelper.Arr(doc, "candidates");
                    if (cands == null || cands.Length == 0) continue;
                    var c0 = cands[0] as Dictionary<string, object>;
                    var content = c0 != null ? JsonHelper.Dict(c0, "content") : null;
                    var parts = content != null ? JsonHelper.Arr(content, "parts") : null;
                    if (parts != null)
                    {
                        foreach (var pObj in parts)
                        {
                            var p = pObj as Dictionary<string, object>;
                            if (p == null) continue;
                            if (p.ContainsKey("text") && p["text"] != null)
                            {
                                string txt = Convert.ToString(p["text"]);
                                if (JsonHelper.Bool(p, "thought", false))
                                    EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, txt, null, null, null);
                                else
                                    EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, txt, null, null, null, null);
                            }
                            if (p.ContainsKey("functionCall") && p["functionCall"] is Dictionary<string, object>)
                            {
                                sawTool = true;
                                var fc = (Dictionary<string, object>)p["functionCall"];
                                string cid = "call_" + Guid.NewGuid().ToString("N").Substring(0, 12);
                                string tSig = JsonHelper.Str(p, "thoughtSignature", JsonHelper.Str(p, "thought_signature", ""));
                                if (!string.IsNullOrEmpty(tSig))
                                {
                                    lock (_stateLock) { _thoughtSigs[cid] = new ThoughtSigEntry { Sig = tSig, CreatedUtc = DateTime.UtcNow }; }
                                }
                                var tcArr = new object[]
                                {
                                    new Dictionary<string, object>
                                    {
                                        { "index", toolIdx++ },
                                        { "id", cid },
                                        { "type", "function" },
                                        { "function", new Dictionary<string, object>
                                        {
                                            { "name", JsonHelper.Str(fc, "name", "") },
                                            { "arguments", JsonHelper.Serialize(fc.ContainsKey("args") ? fc["args"] : new Dictionary<string, object>()) }
                                        }}
                                    }
                                };
                                EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, null, tcArr, null, null);
                            }
                        }
                    }

                    string gFinish = c0 != null ? JsonHelper.Str(c0, "finishReason", "") : "";
                    if (!string.IsNullOrEmpty(gFinish))
                    {
                        if (sawTool) finishReason = "tool_calls";
                        else if (gFinish == "MAX_TOKENS") finishReason = "length";
                        else finishReason = "stop";
                    }
                }

                if (!hasCommitted())
                {
                    status = 502;
                    err = "Gemini stream closed without content.";
                    return false;
                }
                EmitOpenAiDelta(emitSse, chatId, created, outModelName, ref sentRole, null, null, null, finishReason, null);
                return true;
            }
        }

        // ==================== SHARED HELPERS ====================

        private static string ExtractTextContent(object contentObj)
        {
            if (contentObj == null) return "";
            if (contentObj is string) return (string)contentObj;
            var arr = contentObj as object[];
            if (arr == null && contentObj is ArrayList) arr = ((ArrayList)contentObj).ToArray();
            if (arr != null)
            {
                var sb = new StringBuilder();
                foreach (var item in arr)
                {
                    var d = item as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("text") && d["text"] != null)
                        sb.Append(Convert.ToString(d["text"]));
                }
                return sb.ToString();
            }
            return Convert.ToString(contentObj);
        }

        private static void EmitOpenAiDelta(Action<string> emitSse, string chatId, long created, string model, ref bool sentRole, string content, string reasoning, object[] toolCalls, string finishReason, object usage)
        {
            var delta = new Dictionary<string, object>();
            if (!sentRole)
            {
                delta["role"] = "assistant";
                sentRole = true;
            }
            if (content != null) delta["content"] = content;
            if (reasoning != null) delta["reasoning_content"] = reasoning;
            if (toolCalls != null) delta["tool_calls"] = toolCalls;

            var chunk = new Dictionary<string, object>
            {
                { "id", chatId },
                { "object", "chat.completion.chunk" },
                { "created", created },
                { "model", model },
                { "choices", new object[] {
                    new Dictionary<string, object>
                    {
                        { "index", 0 },
                        { "delta", delta },
                        { "finish_reason", finishReason }
                    }
                }}
            };
            if (usage != null) chunk["usage"] = usage;
            emitSse("data: " + JsonHelper.Serialize(chunk) + "\n\n");
        }

        private static Dictionary<string, object> OpenAiError(string message)
        {
            return new Dictionary<string, object>
            {
                { "error", new Dictionary<string, object> { { "message", message }, { "type", "cloud_router_error" } } }
            };
        }

        private static long UnixNow()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        }
    }
}
