// JAC portable classifier v1 and v2. .NET 8 or newer. No NuGet dependencies.
// Actions and payloads are returned as data and never executed.
// Treat models as sensitive. Words and phrases, including names and numbers, can
// sometimes be recovered from the file. Remove private details before teaching.
// Only selected Latin, Greek and Cyrillic capitals are folded. Ł and ł remain
// distinct. Only v2 composes message text to Unicode NFC.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Jac.Portable;

public sealed class Classifier
{
    const int MaxBytes = 32 * 1024 * 1024;
    const long MaxInteger = 9007199254740991;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly string[] Flags = { "weak_score", "close_scores", "limited_overlap" };
    readonly JsonElement flow;
    readonly Dictionary<string, JsonElement> actions = new(StringComparer.Ordinal);
    readonly Dictionary<string, Model> models = new(StringComparer.Ordinal);
    readonly double[] thresholds;
    readonly bool nfc;
    readonly record struct Term(double Idf, double[] Weights);
    sealed record Model(string?[] Labels, Dictionary<uint, Term> Index, double Floor, double Margin, bool[]? Warn, int[] Masks);
    sealed record Result(string Outcome, string? Choice, bool Review, object Receipt);

    public static Classifier Load(string path)
    {
        using var stream = File.OpenRead(path);
        Require(stream.Length <= MaxBytes, "model too large");
        var data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        return Decode(data);
    }

    public static Classifier Parse(string json)
    {
        try
        {
            Require(json != null && Utf8.GetByteCount(json) <= MaxBytes, "invalid model size");
            return Decode(Utf8.GetBytes(json!));
        }
        catch (EncoderFallbackException) { throw Invalid("invalid text encoding"); }
    }

    static Classifier Decode(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
            return new Classifier(doc.RootElement);
        }
        catch (JsonException) { throw Invalid("malformed JSON"); }
        catch (InvalidOperationException) { throw Invalid("invalid JSON value"); }
        catch (ArgumentException) { throw Invalid("invalid model value"); }
    }

    static InvalidDataException Invalid(string message) => new("JAC: " + message);
    static void Require(bool ok, string message = "invalid model")
    {
        if (!ok) throw Invalid(message);
    }

    static JsonElement Get(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var item) ? item : default;
    static bool Missing(JsonElement v) => v.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
    static void Fields(JsonElement v, string required, string optional = "")
    {
        Require(v.ValueKind == JsonValueKind.Object);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var must = required.Split(' ');
        var may = optional.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var field in v.EnumerateObject())
            Require(keys.Add(field.Name) && (must.Contains(field.Name) || may.Contains(field.Name)));
        Require(must.All(keys.Contains));
    }

    static JsonElement.ArrayEnumerator Items(JsonElement v, int min, int max)
    {
        Require(v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= min && v.GetArrayLength() <= max);
        return v.EnumerateArray();
    }

    static bool IsId(string s) => s.Length is > 0 and <= 64 &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    static bool Text(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > max || s.Contains('\0')) return false;
        try { return Utf8.GetByteCount(s) <= max; }
        catch (EncoderFallbackException) { return false; }
    }
    static string Str(JsonElement v)
    {
        Require(v.ValueKind == JsonValueKind.String);
        return v.GetString()!;
    }
    static string Id(JsonElement v)
    {
        var s = Str(v);
        Require(IsId(s), "invalid identifier");
        return s;
    }
    static double Number(JsonElement v)
    {
        Require(v.ValueKind == JsonValueKind.Number);
        Require(v.TryGetDouble(out var n) && double.IsFinite(n));
        return n;
    }
    static long Integer(JsonElement v, long min, long max)
    {
        double n = Number(v);
        Require(n >= min && n <= max && Math.Truncate(n) == n, "invalid integer");
        return (long)n;
    }
    static double Fraction(JsonElement v)
    {
        double n = Number(v);
        Require(n is >= 0 and <= 1);
        return n;
    }
    static object Scalar(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.String)
        {
            string s = Str(v);
            Require(Text(s, 1024));
            return s;
        }
        double n = Number(v);
        Require(Math.Abs(n) <= 1e100);
        return n;
    }

    // Count compact UTF-8 JSON, independently of indentation or ASCII escape style.
    static int Quoted(string s)
    {
        int size = Utf8.GetByteCount(s) + 2;
        foreach (char c in s)
            size += c switch { '"' or '\\' or '\b' or '\t' or '\n' or '\f' or '\r' => 1, < ' ' => 5, _ => 0 };
        return size;
    }
    // v2 counts shortest round-trip decimals. Use fixed notation down to
    // 1e-5, and unpadded exponents below that, like the exporting reader.
    static int NumberSize(double value)
    {
        if (Math.Truncate(value) == value)
            return ((long)value).ToString(CultureInfo.InvariantCulture).Length;
        string s = value.ToString("R", CultureInfo.InvariantCulture);
        int e = s.IndexOf('E');
        if (e < 0) return s.Length;
        int exp = int.Parse(s.AsSpan(e + 1), CultureInfo.InvariantCulture);
        if (exp == -5) return e + (s.Contains('.') ? 5 : 6);
        return e + 1 + exp.ToString(CultureInfo.InvariantCulture).Length;
    }
    int PayloadSize(JsonElement v, int depth = 0)
    {
        Require(depth <= 32, "action payload too deep");
        int size = 2, comma = 0;
        switch (v.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in v.EnumerateObject())
                {
                    Require(names.Add(item.Name), "duplicate JSON key");
                    size += Quoted(item.Name) + 1 + PayloadSize(item.Value, depth + 1) + comma;
                    comma = 1;
                }
                return size;
            case JsonValueKind.Array:
                foreach (var item in v.EnumerateArray())
                {
                    size += PayloadSize(item, depth + 1) + comma;
                    comma = 1;
                }
                return size;
            case JsonValueKind.String: return Quoted(Str(v));
            case JsonValueKind.Number:
                double value = Number(v);
                Require(Math.Abs(value) <= MaxInteger, "use text for large action numbers");
                if (nfc) return NumberSize(value);
                break;
        }
        return v.GetRawText().Length;
    }

    static void ValidateCondition(JsonElement item, Dictionary<string, string[]> available,
        ref int count, int depth = 0)
    {
        Require(++count <= 2048 && depth <= 16 && item.ValueKind == JsonValueKind.Object,
            "invalid predicate");
        var op = Str(Get(item, "op"));
        if (op is "all" or "any")
        {
            Fields(item, "op conditions");
            foreach (var sub in Items(Get(item, "conditions"), 1, 64))
                ValidateCondition(sub, available, ref count, depth + 1);
        }
        else if (op == "context_eq")
        {
            Fields(item, "op key value");
            Id(Get(item, "key"));
            Scalar(Get(item, "value"));
        }
        else if (op is "outcome" or "value_eq")
        {
            Fields(item, op == "outcome" ? "op question is" : "op question value");
            var id = Id(Get(item, "question"));
            Require(available.TryGetValue(id, out var options), "unknown or forward question reference");
            if (op == "outcome")
                Require(Str(Get(item, "is")) is "answer" or "refuse" or "clarify");
            else
                Require(options!.Contains(Str(Get(item, "value"))), "unknown predicate value");
        }
        else throw Invalid("unsupported predicate");
    }

    void ValidateGate(JsonElement gate)
    {
        if (Missing(gate)) return;
        Fields(gate, "fallback", "min_confidence on_refuse on_clarify on_no_confidence");
        Require(actions.ContainsKey(Id(Get(gate, "fallback"))));
        var low = Get(gate, "min_confidence");
        if (!Missing(low)) Fraction(low);
        foreach (var key in new[] { "on_no_confidence", "on_refuse", "on_clarify" })
            if (gate.TryGetProperty(key, out var policy)) Require(Str(policy) is "fallback" or "continue");
        Require(!Missing(low) || !Continues(gate, "no_confidence"));
    }
    static bool Continues(JsonElement gate, string key) =>
        gate.TryGetProperty("on_" + key, out var value) && Str(value) == "continue";

    Classifier(JsonElement data)
    {
        Fields(data, "format flow review models", "normalization");
        var format = Str(Get(data, "format"));
        Require(format is "jac-classifier/1" or "jac-classifier/2", "unknown classifier format");
        nfc = format == "jac-classifier/2";
        var form = Get(data, "normalization");
        Require(nfc ? form.ValueKind == JsonValueKind.String && form.GetString() == "NFC"
                    : form.ValueKind == JsonValueKind.Undefined, "invalid normalization");
        // Some .NET deployments disable Unicode normalization via invariant mode.
        if (nfc) Require("e\u0301".Normalize(NormalizationForm.FormC) == "\u00e9", "Unicode NFC support required");
        thresholds = Str(Get(data, "review")) switch
        {
            "minimal" => new[] { .34, .12, .35 },
            "standard" => new[] { .45, .20, .55 },
            "careful" => new[] { .60, .30, .75 },
            _ => throw Invalid("unknown review policy")
        };
        flow = Get(data, "flow").Clone();
        Fields(flow, "version mode stages rules actions default_action");
        Integer(Get(flow, "version"), 1, MaxInteger);
        Require(Str(Get(flow, "mode")) is "shadow" or "live");
        foreach (var action in Items(Get(flow, "actions"), 1, 64))
        {
            Fields(action, "name payload");
            var key = Id(Get(action, "name"));
            var payload = Get(action, "payload");
            Require(key != "shadow_noop" && actions.TryAdd(key, payload));
            Require(payload.ValueKind == JsonValueKind.Object, "invalid action payload");
            Require(PayloadSize(payload) <= 16384,
                nfc ? "action payload too large" : "invalid action payload");
        }
        Require(actions.ContainsKey(Id(Get(flow, "default_action"))));
        var stages = new HashSet<string>(StringComparer.Ordinal);
        var available = new Dictionary<string, string[]>(StringComparer.Ordinal);
        int nodes = 0;
        foreach (var stage in Items(Get(flow, "stages"), 1, 32))
        {
            Fields(stage, "id questions", "when");
            Require(stages.Add(Id(Get(stage, "id"))), "duplicate stage");
            var when = Get(stage, "when");
            if (!Missing(when)) ValidateCondition(when, available, ref nodes);
            foreach (var q in Items(Get(stage, "questions"), 1, 256))
            {
                Fields(q, "id kind options", "gate");
                var key = Id(Get(q, "id"));
                Require(Str(Get(q, "kind")) == "choice" && available.Count < 256);
                var opts = Items(Get(q, "options"), 2, 255).Select(Str).ToArray();
                Require(opts.All(v => Text(v, 1024)) && opts.Distinct().Count() == opts.Length);
                Require(available.TryAdd(key, opts), "duplicate question");
                ValidateGate(Get(q, "gate"));
            }
        }
        var rules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in Items(Get(flow, "rules"), 0, 256))
        {
            Fields(rule, "id action when");
            Require(rules.Add(Id(Get(rule, "id"))) && actions.ContainsKey(Id(Get(rule, "action"))));
            ValidateCondition(Get(rule, "when"), available, ref nodes);
        }
        var byId = Get(data, "models");
        Require(byId.ValueKind == JsonValueKind.Object);
        int cells = 0;
        foreach (var pair in byId.EnumerateObject())
        {
            Require(available.TryGetValue(pair.Name, out var opts) && !models.ContainsKey(pair.Name), "model set mismatch");
            var model = pair.Value;
            Fields(model, "labels terms floor margin", "opposition stop_mask");
            var labels = Items(Get(model, "labels"), opts!.Length, opts.Length + 1)
                .Select(x => Missing(x) ? null : Str(x)).ToArray();
            Require(opts.SequenceEqual(labels.Take(opts.Length)) &&
                (labels.Length == opts.Length || labels[^1] == null), "label mismatch");
            var terms = Get(model, "terms");
            var rows = Items(terms, 1, 200000);
            cells += terms.GetArrayLength() * labels.Length;
            Require(cells <= 4000000, "too many term weights");
            var index = new Dictionary<uint, Term>(terms.GetArrayLength());
            long previous = -1;
            foreach (var row in rows)
            {
                var values = Items(row, labels.Length + 2, labels.Length + 2);
                values.MoveNext();
                long code = Integer(values.Current, 0, uint.MaxValue);
                Require(code > previous, "unsorted or repeated term");
                previous = code;
                values.MoveNext();
                double idf = Integer(values.Current, 1, MaxInteger) / 100000.0;
                var weights = new double[labels.Length];
                int i = 0;
                while (values.MoveNext()) weights[i++] = Integer(values.Current, -MaxInteger, MaxInteger) / 100000.0;
                index.Add((uint)code, new Term(idf, weights));
            }
            // Older v1 files have no teaching counts. A cue then merits review.
            bool[]? warn = null;
            if (model.TryGetProperty("opposition", out var counts))
            {
                warn = new bool[labels.Length];
                int position = 0;
                foreach (var row in Items(counts, labels.Length, labels.Length))
                {
                    Items(row, 2, 2);
                    long total = Integer(row[1], 1, 5100);
                    long negative = Integer(row[0], 0, total);
                    warn[position++] = 5 * negative <= total;
                }
            }
            var masks = new int[labels.Length];
            if (model.TryGetProperty("stop_mask", out var maskRows))
            {
                int position = 0;
                foreach (var mask in Items(maskRows, labels.Length, labels.Length))
                    masks[position++] = (int)Integer(mask, 0, 8388607);
            }
            models.Add(pair.Name, new Model(labels, index, Fraction(Get(model, "floor")),
                Fraction(Get(model, "margin")), warn, masks));
        }
        Require(models.Count == available.Count, "missing question model");
    }


    // These are the format's code-point ranges, independent of locale and .NET casing.
    static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            int n = rune.Value;
            if (n is >= 65 and <= 90 or >= 192 and <= 214 or >= 216 and <= 222 or
                >= 1040 and <= 1071 or >= 913 and <= 929 or >= 931 and <= 939)
                n += 32;
            if (n is >= 48 and <= 57 or >= 97 and <= 122 ||
                n >= 192 && n is not (>= 8192 and <= 8303 or >= 12288 and <= 12351 or
                    65279 or 65292 or 65281 or 65311 or 65306 or 65307))
                word.Append(char.ConvertFromUtf32(n));
            else if (word.Length > 0)
            {
                yield return word.ToString();
                word.Clear();
            }
        }
        if (word.Length != 0) yield return word.ToString();
    }

    static KeyValuePair<uint, double>[] Features(string text)
    {
        var terms = new Dictionary<uint, double>();
        void Add(ReadOnlySpan<char> key, double weight)
        {
            uint code = 2166136261U;
            int bytes = Utf8.GetByteCount(key);
            Span<byte> buffer = bytes <= 64 ? stackalloc byte[bytes] : new byte[bytes];
            Utf8.GetBytes(key, buffer);
            foreach (byte b in buffer) code = unchecked((code ^ b) * 16777619U);
            terms[code] = terms.GetValueOrDefault(code) + weight;
        }
        string? previous = null;
        foreach (var word in Words(text))
        {
            Add("w/" + word, 2.0);
            if (previous != null) Add("b/" + previous + " " + word, 1.35);
            previous = word;
            string padded = "^" + word + "$";
            // Slice at scalar boundaries even when one character occupies two UTF-16 units.
            var starts = new List<int>();
            for (int i = 0; i < padded.Length; i += char.IsSurrogatePair(padded, i) ? 2 : 1)
                starts.Add(i);
            starts.Add(padded.Length);
            for (int size = 3; size <= 5; size++)
                for (int i = 0; i + size < starts.Count; i++)
                    Add("c/" + padded[starts[i]..starts[i + size]], 0.65);
        }
        return terms.OrderBy(t => t.Key).ToArray();
    }

    // Bit positions are part of the model format. Unknown legacy masks are zero.
    static readonly Dictionary<string, int> StopBits = (
        "stop quit revoke cancel forget scrap undo disable off nobody skip withhold " +
        "preserve halt cease withdraw suspend pause abort prevent block abandon discontinue"
    ).Split(' ').Select((word, index) => (word, bit: 1 << index))
        .ToDictionary(p => p.word, p => p.bit, StringComparer.Ordinal);

    readonly record struct Cue(bool Direct, bool Weak, int Stops);

    // Read English cues once per message. Each answer uses its own teaching.
    static Cue OppositeRequest(string text)
    {
        static bool Prefix(string s) => s is "" or "please" or "pls" or "kindly" or "but" or "and"
            or "so" or "just" or "instead" or "then" or "you";
        static bool Root(string s) => s is "don" or "doesn" or "didn" or "won" or "wouldn" or "can"
            or "shouldn" or "couldn" or "isn" or "aren" or "wasn" or "weren" or "hasn" or "haven"
            or "hadn" or "mustn" or "needn" or "shan" or "ain";
        string before = "", previous = "";
        int keepWindow = 0, noWindow = 0, stops = 0;
        bool weak = false;
        foreach (var word in Words(text))
        {
            var pair = (previous, word);
            if ((Prefix(previous) && word is "never" or "avoid" or "refrain")
                || (word == "no" && previous is "" or "please" or "pls" or "kindly")
                || (word == "dont" && previous is not ("i" or "we" or "they" or "still"))
                || (before is not ("i" or "we" or "they" or "still") && pair is ("do", "not") or ("don", "t"))
                || pair is ("hold", "off") or ("as", "is") or ("instead", "of") or ("rather", "than")
                    or ("no", "need") or ("no", "longer") or ("not", "want") or ("not", "wish")
                    or ("not", "asking") or ("never", "asked") or ("must", "never") or ("should", "never")
                    or ("under", "no") or ("dont", "want") or ("dont", "wish")
                    or ("rather", "not") or ("prefer", "not") or ("should", "stay") or ("must", "stay")
                    or ("never", "want") or ("never", "wish") or ("never", "need") or ("not", "need") or ("dont", "need")
                || (before == "don" && previous == "t" && word is "want" or "wish" or "need")
                || (before is "rather" or "prefer" && previous == "you" && word is "didn" or "didnt" or "wouldn" or "wouldnt")
                || (keepWindow > 0 && word is "alone" or "unchanged" or "intact" or "open" or "active"
                    or "enabled" or "untouched" or "same" or "existing" or "current" or "idle" or "stopped"
                    or "on" or "live" or "off" or "disabled" or "saved" or "private")
                || (noWindow > 0 && word is "needed" or "required"))
                return new Cue(true, false, 0);
            // The older "as is" and preservation cues are covered by the direct rules.
            if (word is "no" or "not" or "never" or "without" or "cannot" or "neither" or "nor" or "avoid" or "refrain"
                || word.EndsWith('t') && Root(word[..^1])
                || word == "t" && Root(previous))
                weak = true;
            stops |= StopBits.GetValueOrDefault(word);
            keepWindow = word is "leave" or "keep" or "stay" ? 6 : Math.Max(0, keepWindow - 1);
            noWindow = word == "no" ? 6 : Math.Max(0, noWindow - 1);
            before = previous;
            previous = word;
        }
        return new Cue(false, weak, stops);
    }

    double Display(double n) => nfc ? Math.Round(n * 1e7, MidpointRounding.ToEven) / 1e7 : Math.Round(n, 7);

    Result Score(Model model, KeyValuePair<uint, double>[] features, Cue cue)
    {
        var scores = new double[model.Labels.Length];
        int matches = 0;
        double norm = 0;
        foreach (var (key, count) in features)
        {
            if (!model.Index.TryGetValue(key, out var term)) continue;
            matches++;
            double u = count * term.Idf;
            norm += u * u;
            for (int i = 0; i < scores.Length; ++i) scores[i] += u * term.Weights[i];
        }
        if (norm > 0)
        {
            double length = Math.Sqrt(norm);
            for (int i = 0; i < scores.Length; ++i) scores[i] /= length;
        }
        // OrderByDescending is stable: the first label wins an exact tie.
        int[] top = Enumerable.Range(0, scores.Length).OrderByDescending(i => scores[i]).Take(2).ToArray();
        double best = scores[top[0]], gap = best - scores[top[1]];
        double coverage = features.Length == 0 ? 0 : (double)matches / features.Length;
        string outcome = "refuse", reason;
        if (matches == 0) reason = "no_features";
        else if (model.Labels[top[0]] == null) reason = "trained_none";
        else if (best < model.Floor) reason = "weak_match";
        else if (gap < model.Margin) { outcome = "clarify"; reason = "too_close"; }
        else { outcome = "answer"; reason = "selected"; }
        string? choice = outcome == "answer" ? model.Labels[top[0]] : null;
        var reasons = new List<string>();
        if (choice != null)
        {
            double[] measures = { best, gap, coverage };
            for (int i = 0; i < measures.Length; ++i)
                if (measures[i] < thresholds[i]) reasons.Add(Flags[i]);
            if (cue.Direct || (cue.Weak && (model.Warn == null || model.Warn[top[0]]))
                || (cue.Stops & ~model.Masks[top[0]]) != 0)
                reasons.Add("opposite_request");
        }
        return new Result(outcome, choice, reasons.Count > 0, new
        {
            reason, score = Display(best), margin = Display(gap),
            coverage = Display(coverage), reasons
        });
    }

    static Dictionary<string, object> Context(IReadOnlyDictionary<string, object?>? context)
    {
        var facts = new Dictionary<string, object>(StringComparer.Ordinal);
        if (context == null) return facts;
        Require(context.Count <= 64, "too many context keys");
        foreach (var (key, value) in context)
        {
            Require(IsId(key), "invalid context identifier");
            if (value is JsonElement element) facts.Add(key, Scalar(element));
            else if (value is string s && Text(s, 1024)) facts.Add(key, s);
            else if (value is double or float or decimal or int or long or uint or ulong or byte or sbyte or short or ushort)
            {
                double n = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                Require(Math.Abs(n) <= 1e100, "invalid context number");
                facts.Add(key, n);
            }
            else throw Invalid("invalid context value");
        }
        return facts;
    }

    // .NET can reject U+FFFE even though it is a Unicode scalar. It is an
    // NFC boundary. Preserve it and normalize adjacent text independently.
    internal static string Compose(string text)
    {
        try
        {
            return text.Contains('\ufffe')
                ? string.Join("\ufffe", text.Split('\ufffe').Select(s => s.Normalize(NormalizationForm.FormC)))
                : text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException) { throw Invalid("invalid input text"); }
    }

    /// <summary>
    /// Evaluate one message. Supply optional context facts as string or numeric values.
    /// The returned JsonElement owns its data and can outlive this classifier.
    /// </summary>
    public JsonElement Run(string text, IReadOnlyDictionary<string, object?>? context = null)
    {
        Require(Text(text, 65536), "invalid input text");
        var facts = Context(context);
        if (nfc) text = Compose(text);
        var features = Features(text);
        var cue = OppositeRequest(text);
        var results = new Dictionary<string, Result>(StringComparer.Ordinal);
        var answers = new List<object>();
        var stages = new List<object>();
        var gates = new List<object>();
        string? selected = null, ruleMatched = null;
        bool review = false;

        bool Matches(JsonElement test)
        {
            var op = Str(Get(test, "op"));
            if (op == "all") return Get(test, "conditions").EnumerateArray().All(Matches);
            if (op == "any") return Get(test, "conditions").EnumerateArray().Any(Matches);
            if (op == "context_eq")
                return facts.TryGetValue(Str(Get(test, "key")), out var actual) &&
                    actual.Equals(Scalar(Get(test, "value")));
            if (!results.TryGetValue(Str(Get(test, "question")), out var result)) return false;
            return op == "outcome" ? result.Outcome == Str(Get(test, "is")) :
                result.Outcome == "answer" && result.Choice == Str(Get(test, "value"));
        }

        foreach (var part in Get(flow, "stages").EnumerateArray())
        {
            var stage = Str(Get(part, "id"));
            var condition = Get(part, "when");
            if (!Missing(condition) && !Matches(condition))
            {
                stages.Add(new { stage, status = "skipped" });
                continue;
            }
            foreach (var q in Get(part, "questions").EnumerateArray())
            {
                string question = Str(Get(q, "id"));
                var result = Score(models[question], features, cue);
                results.Add(question, result);
                review |= result.Review;
                answers.Add(new
                {
                    stage, question,
                    answer = new
                    {
                        kind = "choice", outcome = result.Outcome, choice = result.Choice, value = result.Choice,
                        confidence = (double?)null, review = result.Review, receipt = result.Receipt
                    }
                });
                string status = "not_configured";
                string? fallback = null;
                double? minimum = null;
                var gate = Get(q, "gate");
                if (!Missing(gate))
                {
                    var low = Get(gate, "min_confidence");
                    if (!Missing(low)) minimum = Number(low);
                    if (result.Outcome == "answer" && minimum == null) status = "not_required";
                    else
                    {
                        string key = result.Outcome == "answer" ? "no_confidence" : result.Outcome;
                        bool bypass = Continues(gate, key);
                        status = key + (bypass ? "_bypass" : "_fallback");
                        if (!bypass) fallback = Str(Get(gate, "fallback"));
                    }
                }
                gates.Add(new { stage, question, status, confidence = (double?)null,
                    min_confidence = minimum, fallback_action = fallback });
                selected ??= fallback;
            }
            stages.Add(new { stage, status = "completed" });
            if (selected != null) break;
        }
        if (selected == null)
        {
            selected = Str(Get(flow, "default_action"));
            foreach (var rule in Get(flow, "rules").EnumerateArray())
            {
                if (!Matches(Get(rule, "when"))) continue;
                selected = Str(Get(rule, "action"));
                ruleMatched = Str(Get(rule, "id"));
                break;
            }
        }
        var mode = Str(Get(flow, "mode"));
        bool shadow = mode == "shadow";
        var payload = actions[selected];
        var output = new Dictionary<string, object?>
        {
            ["action"] = shadow ? "shadow_noop" : selected,
            ["payload"] = shadow ? new { } : payload,
            ["mode"] = mode, ["flow_version"] = Integer(Get(flow, "version"), 1, MaxInteger),
            ["rule_matched"] = ruleMatched, ["stages"] = stages,
            ["answers"] = answers, ["gates"] = gates, ["review"] = review
        };
        if (shadow)
        {
            output["intended_action"] = selected;
            output["intended_payload"] = payload;
        }
        return JsonSerializer.SerializeToElement(output);
    }
}
