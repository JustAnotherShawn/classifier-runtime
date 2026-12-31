"""Run the package's synthetic examples: python check.py."""
import json
import math
import unicodedata
from pathlib import Path

from jac import Classifier


def verify(actual, expected):
    def matches(a, e):
        if type(e) is dict:
            return type(a) is dict and all(k in a and matches(a[k], v) for k, v in e.items())
        if type(e) is list:
            return type(a) is list and len(a) == len(e) and all(matches(x, y) for x, y in zip(a, e))
        if type(e) is float:
            return type(a) in (float, int) and math.isclose(a, e, abs_tol=1e-6, rel_tol=0)
        return type(a) is type(e) and a == e

    for k in ("action", "payload", "review", "answers"):
        if k not in expected:
            return False
    for k in ("action", "mode", "flow_version", "rule_matched", "review", "intended_action", "payload", "intended_payload"):
        if k in expected and actual[k] != expected[k]:
            return False
    if len(actual["answers"]) != len(expected["answers"]):
        return False
    for left, right in zip(actual["answers"], expected["answers"]):
        if not matches(left, right):
            return False
    return True


if __name__ == "__main__":
    folder = Path(__file__).resolve().parent
    classifier = Classifier.load(folder / "model.json")
    checks = json.loads((folder / "checks.json").read_bytes())
    if not isinstance(checks, list) or not checks:
        raise ValueError("No package checks")
    for index, row in enumerate(checks, 1):
        if "expected_nfc" in row and unicodedata.normalize("NFC", row["text"]) != row["expected_nfc"]:
            print("Warning: this platform uses different Unicode NFC data. Test recent characters on your target.")
        result = classifier.run(row["text"], row.get("context", {}))
        if not verify(result, row["expected"]):
            raise ValueError("Check %d did not match" % index)
    print("%d checks passed" % len(checks))
