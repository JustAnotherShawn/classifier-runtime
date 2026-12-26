# Desk triage

Try routing a help request with one small offline model. The same message can suggest a different desk when you know how many people are affected.

| Message | Context | Suggested action |
| --- | --- | --- |
| The wireless network keeps dropping | None | `suggest_connectivity` |
| The wireless network keeps dropping | `{"impact":"shared"}` | `suggest_outage_review` |
| The monitor keeps flickering | None | `suggest_equipment` |
| My print job is stuck in the queue | `{"impact":"shared"}` | `suggest_printing` |
| I can't print over Wi-Fi | None | `ask_for_details` |
| I need a visitor badge | None | `outside_scope` |

The classifier first predicts a topic. An ordered rule checks for **both** a connectivity answer and shared impact before suggesting an outage review. Only supply that context if you know the problem affects multiple people.

The model uses `live` mode, so read `action` and `payload.display` directly. They are suggestions. Nothing creates a ticket, contacts a team or changes a device.

## Run the ten checks

Make an empty working folder. Copy [model.json](model.json) and [checks.json](checks.json) into it along with the files for one language below. Run that row's commands there. This keeps the original samples intact.

| Runtime folder | Files to copy | Check | Try a message |
| --- | --- | --- | --- |
| [Python](../../python/) | `jac.py`, `check.py`, `demo.py` | `python check.py` | `python demo.py "Do not restart the printer"` |
| [JavaScript](../../javascript/) | `jac.mjs`, `check.mjs`, `demo.mjs` | `node check.mjs` | `node demo.mjs "Do not restart the printer"` |
| [C#](../../csharp/) | `Jac.cs`, `Checks.cs`, `Example.csproj`, `Program.cs` | `dotnet run --project Example.csproj -- --check` | `dotnet run --project Example.csproj -- "Do not restart the printer"` |

The JavaScript browser demo also accepts this `model.json` through its file picker. The checks compare the same inputs and expected outputs across runtimes. Use a separate set of fresh requests to measure quality for your own desk.

## Try shared impact

Use a short script in the working folder. For C#, replace the contents of the working copy of `Program.cs` after running the checks. Each example prints `suggest_outage_review`.

### Python

```python
from jac import Classifier

desk = Classifier.load("model.json")
result = desk.run("The wireless network keeps dropping", {"impact": "shared"})
print(result["action"])
```

### JavaScript (Node.js, .mjs)

```js
import { readFile } from "node:fs/promises";
import { Classifier } from "./jac.mjs";

const desk = Classifier.parse(await readFile("model.json", "utf8"));
const result = desk.run("The wireless network keeps dropping", { impact: "shared" });
console.log(result.action);
```

### C# (.NET 8)

```csharp
using System;
using System.Collections.Generic;
using Jac.Portable;

var desk = Classifier.Load("model.json");
var facts = new Dictionary<string, object?> { ["impact"] = "shared" };
var result = desk.Run("The wireless network keeps dropping", facts);
Console.WriteLine(result.GetProperty("action").GetString());
```

## Read the result before acting

Open `answers[0].answer` for the outcome, choice and receipt.

- **Answer with a warning.** “Do not restart the printer” still identifies the printing topic. The result has `review: true` and `opposite_request` in `receipt.reasons`. Read the full request before using any suggestion. A warning can be missed or raised on harmless wording.
- **Clarify.** “I can't print over Wi-Fi” has two close matches. The receipt says `too_close`. Ask whether other devices can connect to Wi-Fi.
- **Refuse.** A visitor badge request matches the examples outside the desk's scope. An unfamiliar phrase can instead produce `weak_match`, and punctuation alone produces `no_features`.

## How the model was made

[training.flow.json](training.flow.json) contains the full synthetic teaching data and routing rules. It uses one Meaning Choice question called `topic`, with 15 examples each for equipment, connectivity and printing, plus ten examples for None of these. The model uses Standard review. To recreate the setup in Just Another Classifier, use those choices, examples and ordered rules, then choose Standard review when exporting a portable classifier. The runtimes need only the trained model to make predictions.

Keep private details out of teaching data. Someone with a model may be able to infer words, names, numbers or phrases from the examples. The training file here deliberately shows every example.
