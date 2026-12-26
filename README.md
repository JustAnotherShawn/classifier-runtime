# Text classifier runtimes for Just Another Classifier

Run the same small text model in **Python, JavaScript or C#**. It reads a message, picks a topic or asks for clarification, and returns a receipt showing what deserves a second look. Everything runs locally on the CPU.

**[Download the examples and runtimes](https://github.com/JustAnotherShawn/classifier-runtime/archive/refs/heads/main.zip)** · [Train your own model](docs/train-in-jac.md) · [Get Just Another Classifier](https://apps.microsoft.com/detail/9N4BHV8RNJ9K)

## Try it in a minute

Extract the ZIP and open **`try.html`** in a modern browser. Both example models and the real JavaScript runtime are inside that file. No server, account or internet connection is needed after download.

1. In **Customer inbox**, switch between **Send** and **Do not send**. Both messages are about invoices. Only the second triggers a review.
2. In **Help desk**, select **Network** and check **Several people are affected**. The topic stays the same while the rule changes the suggested route.
3. Enter your own message. Open **See the full JSON result** to inspect the receipt, any skipped questions and the route.

![The offline demo classifies “Please do not send my invoice” as accounts, flags a possible opposite request and returns shadow_noop.](docs/images/offline-demo.png)

## Pick a language

The three starter folders contain identical `model.json` files. Each includes a runtime, a demo and checks you can run before integrating it. Use the guide for your language or run a command from the repository root.

| Guide | Runtime | Try it |
| --- | --- | --- |
| [Python 3.9+](docs/python.md) | [jac.py](python/jac.py) | `python python/demo.py "Please send my invoice."` |
| [Node.js 18+](docs/javascript.md) | [jac.mjs](javascript/jac.mjs) | `node javascript/demo.mjs "Please do not send my invoice."` |
| [Browser](docs/javascript.md#try-the-browser-demo) | [ES module](javascript/jac.mjs) | Open `try.html` for the samples. Use [the file picker demo](javascript/demo.html) on a local server for your own model. |
| [C# with .NET 8](docs/csharp.md) | [Jac.cs](csharp/Jac.cs) | `cd csharp`, then `dotnet run --project Example.csproj -- "Please send my invoice."` |

For a second project, [desk triage](examples/desk-triage/) includes the teaching examples, a trained model and ten checks. Try a printer fault, a shared network outage or a request that belongs somewhere else.

## Read a receipt before you act

The inbox starter runs in Shadow mode. Try the following messages with it.

| Message | First answer | Review | Intended action |
| --- | --- | --- | --- |
| Please send my invoice. | `accounts` | No | `accounting` |
| Please do not send my invoice. | `accounts` | Yes, `opposite_request` | `accounting` |
| Can you send my receipt? | `clarify` | No named answer | `queue` |

The topic alone cannot tell you whether to send an invoice. Check the outcome, review flag and full message. A flag does **not** change the answer or prevent an action. It can miss mistakes or flag a correct answer. Scores are not probabilities.

In Shadow mode, `action` is `shadow_noop` and `intended_action` shows the proposed route. In Live mode, `action` and `payload` describe the route. The runtimes never execute it. Your software decides what to do next. Keep human confirmation for consequential decisions.

## Make it yours

[Follow the illustrated walkthrough](docs/train-in-jac.md) to teach a Meaning Choice question, compare the full and portable classifiers on messages you kept aside, then export from [Just Another Classifier for Windows](https://neuraframestudio.com/just-another-classifier.html#portable). The export feature is included with an active trial or subscription from version 0.1.12. Your exported model is yours to use, change and ship, including after the subscription ends.

**Before sharing**, remove private details from the examples and export again. Someone with a model may be able to infer words, names, numbers and phrases from the teaching text. Labels, rules and action data are also included. Use only trusted models. Files you send to a browser can be inspected by its users.

## Compatibility and checks

These runtimes read `jac-classifier/1` from Just Another Classifier 0.1.12. Keep a copy of your original export. Try runtime updates separately and compare them on your own held-out cases before replacing a working version.

- With Python, Node.js and the .NET 8 SDK installed, run `python tests/smoke.py` to compare the three starters in a temporary folder.
- Run `python tools/build_demo.py --check` to verify that `try.html` embeds the current JavaScript module and sample models. Omit `--check` to rebuild it.

The code and synthetic samples in this repository are [MIT licensed](LICENSE). For game AI trained on match logs, see [Game Brain runtimes](https://github.com/JustAnotherShawn/game-brain-runtime).
