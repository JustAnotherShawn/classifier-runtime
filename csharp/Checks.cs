// Run from the extracted folder: dotnet run --project Example.csproj -- --check
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Jac.Portable;

internal static class Checks
{
    static bool Same(JsonElement actual, JsonElement expected, bool receipt = false)
    {
        if (actual.ValueKind != expected.ValueKind) return false;
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                return (receipt || actual.EnumerateObject().Count() == expected.EnumerateObject().Count())
                    && expected.EnumerateObject().All(pair => actual.TryGetProperty(pair.Name, out var got)
                        && Same(got, pair.Value, receipt));
            case JsonValueKind.Array:
                return actual.GetArrayLength() == expected.GetArrayLength() &&
                    expected.EnumerateArray().Select((item, i) => Same(actual[i], item, receipt)).All(ok => ok);
            case JsonValueKind.String: return actual.GetString() == expected.GetString();
            case JsonValueKind.Number: return Math.Abs(actual.GetDouble() - expected.GetDouble()) <= (receipt ? 1e-6 : 0);
            default: return true; // true, false and null are distinct JsonValueKind values
        }
    }

    public static void Verify(Classifier model, string path)
    {
        using var input = JsonDocument.Parse(File.ReadAllBytes(path));
        int count = 0;
        foreach (var row in input.RootElement.EnumerateArray())
        {
            count++;
            var context = row.TryGetProperty("context", out var facts)
                ? facts.Deserialize<Dictionary<string, object?>>() : null;
            var text = row.GetProperty("text").GetString()!;
            if (row.TryGetProperty("expected_nfc", out var nfc) &&
                Classifier.Compose(text) != nfc.GetString())
                Console.WriteLine("Warning: this platform uses different Unicode NFC data. Test recent characters on your target.");
            var actual = model.Run(text, context);
            var expected = row.GetProperty("expected");
            foreach (var key in new[] { "action", "payload", "answers", "review" })
                if (!expected.TryGetProperty(key, out _)) throw new InvalidDataException($"Incomplete check {count}.");
            foreach (var key in new[] { "action", "payload", "intended_action", "intended_payload", "mode",
                "flow_version", "review", "rule_matched", "answers" })
                if (expected.TryGetProperty(key, out var value) && !Same(actual.GetProperty(key), value, key == "answers"))
                    throw new InvalidDataException($"Check {count} did not match.");
        }
        if (count == 0) throw new InvalidDataException("No package checks.");
        Console.WriteLine($"{count} checks passed");
    }
}
