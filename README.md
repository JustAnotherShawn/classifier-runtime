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

The Python, JavaScript and C# readers accept both `jac-classifier/1` and `jac-classifier/2`. The included examples still use version 1. Version 2 requires `"normalization": "NFC"` and treats equivalent composed and decomposed accents in messages alike. Version 1 preserves the original spelling behavior. Keep the format and normalization fields as exported.

JAC for Windows 0.1.16 allows up to **5,000 extra examples per exported question**, shared across its answers. These readers accept teaching counts up to 5,100 per answer, including up to 100 from the Flow. The ordinary **Improve** import still takes up to 1,000 rows. The 4 MiB argument limit and model size limits can reduce how many examples fit.

Use the reader bundled with your export or these updated readers. Readers from JAC 0.1.15 and earlier can reject a model with more than 600 examples for one answer. A newer model can still have the same format name. Keep a copy of your original export and compare runtime updates on held-out cases before replacing a working version.

- With Python, Node.js and the .NET 8 SDK installed, run `python tests/smoke.py` to compare all three readers on both formats and check the 5,100-example boundary. The tests use a temporary folder.
- Run `python tools/build_demo.py --check` to verify that `try.html` embeds the current JavaScript module and sample models. Omit `--check` to rebuild it.

The code and synthetic samples in this repository are [MIT licensed](LICENSE). For game AI trained on match logs, see [Game Brain runtimes](https://github.com/JustAnotherShawn/game-brain-runtime).
