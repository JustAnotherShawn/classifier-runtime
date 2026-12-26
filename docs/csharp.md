# Classify a message with C#

Install the .NET 8 SDK with its targeting packs. The MIT-licensed Just Another Classifier runtime uses `System.Text.Json` and needs no extra packages.

## Try the starter

From the repository root, run these commands. The restore step uses only the current folder as a package source.

```sh
cd csharp
dotnet restore Example.csproj --source .
dotnet build Example.csproj --no-restore
dotnet run --project Example.csproj --no-build -- --check
dotnet run --project Example.csproj --no-build -- "Please send my invoice."
dotnet run --project Example.csproj --no-build -- "Please do not send my invoice."
```

The three checks should pass. Both messages select `accounts`. The second adds `opposite_request` to the receipt and sets `review` to `true`. The starter runs in Shadow mode, so `action` is `shadow_noop` and `intended_action` is `accounting`. Nothing sends an invoice.

## Use your own model

Add `Jac.cs` to your .NET 8 project. Supply the path to the trusted `model.json` from your export. Load it once and reuse the classifier.

```csharp
using System;
using Jac.Portable;

var model = Classifier.Load("model.json");
var result = model.Run("Please send my invoice.");
Console.WriteLine(result.GetProperty("action"));
Console.WriteLine(result.GetProperty("review"));
if (result.TryGetProperty("intended_action", out var intended))
    Console.WriteLine(intended);

foreach (var row in result.GetProperty("answers").EnumerateArray())
{
    var answer = row.GetProperty("answer");
    Console.WriteLine(answer.GetProperty("outcome"));
    Console.WriteLine(answer.GetProperty("choice"));
    Console.WriteLine(answer.GetProperty("receipt").GetProperty("reasons"));
}
```

`Run` returns a `JsonElement`. Its optional second argument is an `IReadOnlyDictionary<string, object?>` of text or numeric facts. Handle `refuse` and `clarify` separately from invalid input, which raises `InvalidDataException`.

Run each export's matching checks and test fresh messages before connecting the result to a real action. Model files may reveal words and phrases from teaching examples.
