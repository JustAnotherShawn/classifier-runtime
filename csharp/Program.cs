// Run from the extracted folder: dotnet run --project Example.csproj -- "Your test message"
// A model can reveal teaching words and phrases, including names and numbers.
// Remove private details before teaching, then review before sharing the file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Jac.Portable;

var model = Classifier.Load("model.json");
if (args.Length == 1 && args[0] == "--check")
{
    Checks.Verify(model, "checks.json");
    return;
}
var message = string.Join(" ", args);
if (args.Length == 0)
{
    Console.Write("Message: ");
    message = Console.ReadLine() ?? "";
}
// Supply a Dictionary<string, object?> of string or numeric facts if the Flow uses context.
var result = model.Run(message);
Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
