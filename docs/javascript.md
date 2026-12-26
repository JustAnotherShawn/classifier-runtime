# Classify a message in JavaScript

The MIT-licensed Just Another Classifier runtime is an ES module. It works in a modern browser and in Node.js 18 or later without npm packages.

## Try the browser demo

From the repository root, serve the JavaScript folder locally. This example uses Python 3.

```sh
cd javascript
python -m http.server 8000 --bind 127.0.0.1
```

Open [the local demo](http://127.0.0.1:8000/demo.html), select `model.json` under **Model file**, and enter **Please send my invoice.** Choose **Classify**. Repeat with **Please do not send my invoice.**

Both select `accounts` in this starter. The second adds the `opposite_request` review flag. The demo displays the result without acting on it. Press Ctrl+C in the terminal to stop the server.

Use the file picker to try your own trusted export. Anyone who receives a browser model may recover words or phrases from its teaching data. Keep sensitive models on a server you control.

## Try Node.js

Run both commands in the `javascript` folder.

```sh
node check.mjs
node demo.mjs "Please send my invoice."
```

Save this example as `example.mjs` beside `jac.mjs`. Point the URL at your own exported file when ready.

```js
import { readFile } from "node:fs/promises";
import { Classifier } from "./jac.mjs";

const source = await readFile(new URL("./model.json", import.meta.url), "utf8");
const model = Classifier.parse(source);
const result = model.run("Please send my invoice.");
console.log(result.action, result.intended_action, result.review);
for (const { question, answer } of result.answers) {
  console.log(question, answer.outcome, answer.choice, answer.receipt.reasons);
}
```

For a browser file input, use `Classifier.parse(await file.text())` instead of the Node.js file reader. Load the model once. Pass optional named facts like `{ detail: "yes" }` as the second argument to `run`.

The starter returns `shadow_noop` with intended action `accounting`. Check for `refuse` and `clarify` before using a choice. Invalid input throws an error. Test each export with its matching checks and new messages.
