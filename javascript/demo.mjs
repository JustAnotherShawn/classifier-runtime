// Run from the extracted folder: node demo.mjs "Your test message"
// A model can reveal teaching words and phrases, including names and numbers.
// Remove private details before teaching, then review before sharing the file.
import { readFile } from "node:fs/promises";
import { Classifier } from "./jac.mjs";

const model = Classifier.parse(await readFile(new URL("model.json", import.meta.url), "utf8"));
const text = process.argv.slice(2).join(" ");
if (!text) throw new Error("Provide a message after node demo.mjs");
console.log(JSON.stringify(model.run(text, {}), null, 2));
