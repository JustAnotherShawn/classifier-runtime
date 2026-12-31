# Teach an inbox classifier and run it offline

A customer writes, “I have the receipt. Where is my parcel?” The word *receipt* points to billing, but the customer wants a delivery update. Use cases like this to see whether your classifier follows the request.

In this exercise, you will teach a **one-question Flow** in Just Another Classifier, compare it with a smaller model on fresh messages, and export that model for your own software. The [repository demos](#read-a-real-receipt-from-the-repository-demo) use a different, two-stage Flow. You can run those without an account.

![The practice inbox routes billing to to_billing, delivery to to_delivery, and refusals or clarifications to manual_review. Shadow mode records the intended route.](images/inbox-routing.svg)

## 1. Teach two routes

Use an active trial or subscription for training and export. The examples below are fictional. When working with your own text, remove sensitive details first. Someone with the model can infer words, names, numbers and phrases from your examples. Draft tests can also appear in local History.

1. Open **Flows → New Flow**. Enter `inbox_lab` in **Flow name**. If that name is taken, choose an unused name and change `name` in the example to match.
2. Find **Support triage** and select **Use this template**. This creates a separate draft so you can practice without editing an existing Flow.
3. On that new Flow, open **JSON code**. Replace the **entire** template with the document below. It defines one Meaning Choice question, two rules and a fallback. The Flow uses Standard reading and Shadow mode.

```json
{
  "schema": "jac.flow/v1",
  "name": "inbox_lab",
  "version": 1,
  "mode": "shadow",
  "reading": "standard",
  "stages": [{
    "id": "inbox",
    "questions": [{
      "id": "team",
      "question": "Which team should handle this request?",
      "kind": "choice",
      "options": ["billing", "delivery"],
      "teaching": [
        {
          "label": "billing",
          "examples": [
            "Send me a copy of my invoice.",
            "Why was my card charged twice?",
            "The total on my bill is wrong.",
            "I need a receipt for my payment.",
            "How much do I still owe?"
          ]
        },
        {
          "label": "delivery",
          "examples": [
            "Where is my package?",
            "The courier missed my house.",
            "Can I track my shipment?",
            "My parcel has not arrived.",
            "When will my order reach me?"
          ]
        }
      ],
      "decline": [
        "What time do you open?",
        "I need to reset my password.",
        "Do you have this in blue?"
      ]
    }]
  }],
  "rules": [
    {
      "id": "bill",
      "when": {"op": "value_eq", "question": "team", "value": "billing"},
      "action": "to_billing"
    },
    {
      "id": "ship",
      "when": {"op": "value_eq", "question": "team", "value": "delivery"},
      "action": "to_delivery"
    }
  ],
  "actions": [
    {"name": "to_billing", "payload": {}},
    {"name": "to_delivery", "payload": {}},
    {"name": "manual_review", "payload": {}}
  ],
  "default_action": "manual_review"
}
```

Select **Validate document**, then **Save new version**. The app assigns the next version. Leave this Flow in Shadow mode. You can compare and export the saved draft without making it live.

The `decline` messages teach **None of these**. They give examples of requests outside both teams. To add your own wording later, open the question on **Canvas**, select **Edit teaching examples**, then **Apply examples** and **Save new version**.

## 2. Test with messages the model has never seen

Select **Export classifier**. In **Question to measure**, choose **inbox / team**. Check for **10** option examples and **3** examples of **None of these**. If the exporter reports skipped teaching, check for punctuation-only entries or repeated wording. Fix conflicting labels in the saved Flow.

Open **More ways to add tests**. Paste these lines into **Paste JSON lines** and select **Add rows**. Each line is one test. The expected label is your answer key. A JSON `null` means you expect a refusal.

```jsonl
{"text":"Could you email my latest invoice?","expected":"billing"}
{"text":"I see the same charge on my card twice.","expected":"billing"}
{"text":"Can you send the tracking number?","expected":"delivery"}
{"text":"My order is two days late.","expected":"delivery"}
{"text":"I have the receipt. Where is my parcel?","expected":"delivery"}
{"text":"Please do not track my order. I need a copy of the bill.","expected":"billing"}
{"text":"Are you open on Sunday?","expected":null}
{"text":"How do I change my login password?","expected":null}
```

For a single case, fill in **Test message** and **Expected answer**, then select **Add test**. Use 1 to 100 tests. Keep them separate from all teaching, even if you change capitalization or punctuation.

Leave **Worth reviewing** on **Standard** and choose **Train and compare**. Each classifier is scored against your labels. Under **Show test messages**, choose **Differences** first, then **Missed mistakes**. A message can fool both classifiers in the same way, so reading only their disagreements can hide errors.

## 3. Read the flags

![How to interpret the four combinations of a correct or wrong answer with or without a review flag.](images/review-outcomes.svg)

A flag asks for a second look. It leaves the answer and action unchanged. Here is how to read the three percentages.

- **Review precision** asks how many flags caught a wrong answer. If you review four flagged answers and find one mistake, precision is 1 of 4, or 25%.
- **Mistakes caught** asks how many wrong answers had a flag. If a second mistake slipped through, you caught 1 of 2, or 50%.
- **Unflagged answers correct** asks how often the model was right without a flag. If six answers had no flag and one of them was wrong, that is 5 of 6, or 83.3%.

These numbers illustrate the arithmetic. Use the counts from your run. Review figures cover portable answers only. A refusal is correct for `null`, a clarification is a separate outcome, and a skipped question is excluded from accuracy. Check **Answered after refusal** for messages where the portable model picked a team after the original classifier declined.

To improve a weak result, choose **Edit tests → Add reviewed teaching examples**. Enter **new** messages, select **Suggest labels**, correct each answer as needed and check **I reviewed this label**. These examples train only the portable model. Run the comparison again. Try **Fewer flags** or **More flags** on the same tests, then check your preferred setting on fresh messages.

In JAC for Windows 0.1.16, **Export classifier** accepts up to 5,000 extra examples shared across one question. Earlier versions allow 500. The ordinary **Improve** importer has its own 1,000-row limit. For a larger dataset, see [larger batches and agent-assisted drafts](https://github.com/JustAnotherShawn/classifier-helpers#larger-batches-and-agent-assisted-drafts). Keep your earlier test messages separate when preparing the new examples.

## 4. Write the package

1. In **Package settings**, choose a **Runtime** and an unused **Package name** such as `inbox-v1`. Select **Choose folder** or **Change folder**.
2. Select **Review files**. Check the destination, comparison and file list. Open **Review the rules and action payloads**. Labels, IDs, rules and action data are visible to anyone with the files. Keep private models on a server you control.
3. When the results and files look right, select **Approve and write package**. Use **Verify again** to check the files against the reviewed plan. Keep the whole package together, including `LICENSE.txt`. No minimum score forces your decision. If the model misses a request that matters, revise your teaching and compare again.

Use **Export Flow** only when you want to transfer a Flow to another copy of Just Another Classifier. For a standalone runtime, use **Export classifier**.

## 5. Run your own model

Open a terminal **inside the new package folder**. Use the commands for your chosen runtime below. Run the generated checks in `checks.json`, then try a held-out message with the adjacent `model.json`.

**[Python 3.9 or later](python.md)**

```sh
python -B check.py
python -B demo.py "I have the receipt. Where is my parcel?"
```

**[JavaScript with Node.js](javascript.md)**

```sh
node check.mjs
node demo.mjs "I have the receipt. Where is my parcel?"
```

To use a browser instead, serve the JavaScript package locally. With Python installed, run `python -m http.server 8000 --bind 127.0.0.1` in that folder. Open [the local demo](http://127.0.0.1:8000/demo.html), choose your `model.json` under **Model file**, enter a **Message** and select **Classify**. Stop the server with **Ctrl+C**.

**[C# with the .NET 8 SDK](csharp.md)**

```sh
dotnet restore Example.csproj --source .
dotnet build Example.csproj --no-restore
dotnet run --project Example.csproj --no-build -- --check
dotnet run --project Example.csproj --no-build -- "I have the receipt. Where is my parcel?"
```

Look at `answers[0].answer`. The expected choice here is `delivery`. If the model picked it, `intended_action` should be `to_delivery`. For a refusal or clarification, the fallback is `manual_review`. In Shadow mode, `action` stays `shadow_noop`. The runtime returns data. Your software decides what to do with it.

Passing the generated checks confirms that the runtime reproduced the packaged examples. Use fresh, labeled messages to measure accuracy.

## Read a real receipt from the repository demo

The included [Python](../python/), [JavaScript](../javascript/) and [C#](../csharp/) demos use `accounts` and `orders` with a conditional second question about priority. To see the receipt below, run the demo command from one of **those** folders with the message `Please do not send another invoice.`

![In the repository demo, “Please do not send another invoice.” selects accounts and flags opposite_request. Shadow mode returns shadow_noop with accounting as the intended action.](images/shadow-receipt.svg)

The first answer has `choice: "accounts"` and `review: true`. Its `receipt.reasons` includes `opposite_request`. The topic still belongs to accounts, but the customer is asking to **stop** something. No invoice is sent.

At every review level the classifier checks for English instructions such as “please do not”. A word like “stop” can also trigger a flag if it never appeared in the chosen option’s usable examples. This check can miss indirect requests and flag correct answers. Read the full message before taking a consequential action.
