// Run the package's synthetic examples: node check.mjs
import { readFile } from "node:fs/promises";
import { isDeepStrictEqual } from "node:util";
import { Classifier } from "./jac.mjs";

function matches(received, expected) {
  if (typeof expected === "number")
    return typeof received === "number" && Math.abs(received - expected) <= 1e-6;
  if (Array.isArray(expected))
    return Array.isArray(received) && received.length === expected.length &&
      expected.every((item, i) => matches(received[i], item));
  if (expected && typeof expected === "object")
    return !!received && typeof received === "object" &&
      Object.keys(expected).every(k => Object.hasOwn(received, k) && matches(received[k], expected[k]));
  return received === expected;
}

const load = name => readFile(new URL(name, import.meta.url), "utf8");
const model = Classifier.parse(await load("model.json"));
const checks = JSON.parse(await load("checks.json"));
if (!Array.isArray(checks) || !checks.length) throw new Error("No package checks");
for (const [index, { text, context, expected, expected_nfc }] of checks.entries()) {
  if (expected_nfc !== undefined && text.normalize("NFC") !== expected_nfc)
    console.log("Warning: this platform uses different Unicode NFC data. Test recent characters on your target.");
  const result = model.run(text, context);
  for (const key of ["action", "payload", "review", "answers"]) {
    if (!Object.hasOwn(expected, key)) throw new Error("Missing expected field for check " + (index + 1));
  }
  for (const key of ["action", "payload", "intended_action", "intended_payload", "mode", "flow_version", "review", "rule_matched"]) {
    if (Object.hasOwn(expected, key) && !isDeepStrictEqual(result[key], expected[key]))
      throw new Error("Check " + (index + 1) + " did not match");
  }
  if (!matches(result.answers, expected.answers)) throw new Error("Check " + (index + 1) + " did not match");
}
console.log(checks.length + " checks passed");
