# Classify a message with Python

Use Python 3.9 or later. The MIT-licensed runtime uses only the standard library. You can run the starter without installing Just Another Classifier.

## Try the starter

From the repository root, run these commands.

```sh
cd python
python -B check.py
python -B demo.py "Please send my invoice."
python -B demo.py "Please do not send my invoice."
```

The three packaged checks should pass. Both messages select `accounts`. The second also sets `review` to `true` and adds `opposite_request` to the receipt. The choice alone could lead you to do the opposite of what the sender asked.

## Use your own model

Keep `jac.py` beside your script. Point `Classifier.load` at the trusted `model.json` from your Just Another Classifier export. Load it once and reuse the classifier.

```python
from jac import Classifier

model = Classifier.load("model.json")
result = model.run("Please send my invoice.")
print(result["action"], result.get("intended_action"), result["review"])

for row in result["answers"]:
    answer = row["answer"]
    print(row["question"], answer["outcome"], answer["choice"])
    print(answer["receipt"]["reasons"])
```

With the starter, `action` is `shadow_noop` and `intended_action` is `accounting`. The runtime returns data and never runs the action. To exercise the starter's second stage, pass `{"detail": "yes"}` as the second argument to `run`.

Handle `answer`, `refuse` and `clarify` separately. Invalid input raises `ValueError`. Run the checks from your own export before testing representative messages that were kept out of teaching. Treat model files as sensitive because they can reveal words and phrases from the examples.
